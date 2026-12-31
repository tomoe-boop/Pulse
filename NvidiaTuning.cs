using System.Runtime.InteropServices;
using System.Text;
using static Pulse.NvidiaThermal;

namespace Pulse;

// Used exclusively on the sensor thread. The NVML handle outlives the controls until Close().
// ABI: https://github.com/NVIDIA/go-nvml/blob/main/pkg/nvml/nvml.h
internal static class NvidiaTuning
{
    static Session? session;

    internal static bool Match(string model,string selected,bool alreadyMatched)
    {
        static string Normalize(string s) => s.Trim().StartsWith("NVIDIA ",StringComparison.OrdinalIgnoreCase)
            ? s.Trim()[7..].Trim() : s.Trim();
        if (Normalize(model).Length==0 ||
            !string.Equals(Normalize(model),Normalize(selected),StringComparison.OrdinalIgnoreCase)) return false;
        if (alreadyMatched) throw new InvalidOperationException("Найдено несколько одноимённых видеокарт NVIDIA. Выбор неоднозначен.");
        return true;
    }

    internal static double? CoreVoltage(IEnumerable<Reading> gpuRows)
    {
        foreach (var name in new[] { "GPU Core Voltage", "GPU Voltage", "GPU Core" })
            foreach (var row in gpuRows)
                if (row.kind=="Voltage" && row.name.Trim().Equals(name,StringComparison.OrdinalIgnoreCase)
                    && row.value is >0 and <3) return row.value;
        return null;
    }

    internal static Snapshot? Sample(double? voltage) => session?.Sample(voltage);

    internal static void Discover(string gpuName, bool canMonitorFans, List<HardwareKnob> knobs, Dictionary<string, string> reasons)
    {
        const string core = "gpuCore", memory = "gpuMemory", temperature = "gpuTempLimit";
        if (!OperatingSystem.IsWindows())
        {
            reasons[core] = reasons[memory] = reasons[temperature] = reasons["gpuVoltage"] =
                "Для выбранной видеокарты нет совместимого интерфейса NVIDIA NVML.";
            return;
        }

        reasons["gpuVoltage"] = "Только показания датчика. Прямая установка напряжения через публичные NVML и NVAPI недоступна.";
        if (session != null) throw new InvalidOperationException("Сеанс NVML уже запущен.");
        var nv = new Session();
        try
        {
            nv.Open(gpuName);
            session = nv;
        }
        catch (Exception ex)
        {
            nv.Log(ex.Message);
            if (ex is NvError { Code: 4 or 15 or 16 or 17 })
            {
                knobs.RemoveAll(k=>k.Id=="gpuFan");
                reasons["gpuFan"]=ex.Message;
            }
            nv.Dispose();
            reasons[core] = reasons[memory] = reasons[temperature] = reasons["gpuPowerLimit"] = ex.Message;
            return;
        }

        HardwareKnob Guard(HardwareKnob knob)
        {
            // Do not retry denied operations via a different API. Keep restore
            // available to the transaction manager if other changes need rollback.
            string? refused=null;
            void Write(int value)
            {
                try { knob.Write(value); }
                catch (NvError ex) when (ex.Code is 3 or 4 or 13 or 15 or 16 or 26)
                {
                    refused=ex.Message;
                    throw;
                }
            }
            return knob with { Write=Write, Blocked=()=>refused ?? knob.Blocked?.Invoke() };
        }

        void Probe(string id, Func<HardwareKnob> discover)
        {
            try
            {
                var knob=discover();
                knobs.Add(Guard(knob));
                nv.Log($"{id} candidate {knob.Min}..{knob.Max} source={knob.Source}");
                reasons.Remove(id);
            }
            catch (Exception ex) { nv.Log($"{id}: {ex.Message}"); reasons[id] = ex.Message; }
        }

        // Keep the sensor-based fallback only if NVML cannot query the control API.
        if (canMonitorFans)
        {
            try
            {
                var fan = nv.Fans();
                knobs.RemoveAll(k => k.Id == "gpuFan");
                if (fan != null) knobs.Add(Guard(fan));
                else reasons["gpuFan"] = "Кулерами уже управляет другая программа.";
            }
            catch (InvalidOperationException ex)
            {
                nv.Log("gpuFan: "+ex.Message);
                if (ex is not NvError { Code: 3 or 13 or 26 })
                {
                    knobs.RemoveAll(k => k.Id=="gpuFan");
                    reasons["gpuFan"]=ex.Message;
                }
            }
        }
        Probe(core, () => nv.Clock(core, "Смещение частоты ядра", ClockDomain.Graphics));
        Probe(memory, () => nv.Clock(memory, "Смещение частоты памяти", ClockDomain.Memory));
        Probe("gpuPowerLimit", nv.PowerLimit);
        Probe(temperature, nv.Thermal.Discover);
    }

    internal static void Close()
    {
        session?.Dispose();
        session = null;
    }

    // nvmlClockOffset_v1_t, all six fields are 32-bit even on Windows x64.
    enum ClockDomain { Graphics = 0, Memory = 2 }
    [StructLayout(LayoutKind.Sequential)]
    struct ClockOffset
    {
        public uint Version;
        public ClockDomain Type;
        public int Pstate, Offset, Min, Max;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    delegate int VersionString([Out] StringBuilder version,uint length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nint ErrorString(int code);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Lifecycle();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Count(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Handle(uint index, out nint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    delegate int Name(nint device, [Out] StringBuilder name, uint length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ClockInfo(nint device, ref ClockOffset info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetOffset(nint device, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetBounds(nint device, out int min, out int max);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetOffset(nint device, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NumFans(nint device, out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int FanInfo(nint device, uint fan, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetFan(nint device, uint fan, uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ResetFan(nint device, uint fan);

    readonly record struct Setting(int Min, int Max, int Current);

    sealed class Session : IDisposable
    {
        nint library, device;
        Lifecycle? shutdown;
        ErrorString? describe;
        string? driver;
        internal NvidiaThermal Thermal { get; private set; } = null!;
        Snapshot? snapshot;
        bool? hasVoltage;
        long nextSample;
        readonly Dictionary<string,long> recent = [];

        internal void Log(string message)
        {
            long now=Environment.TickCount64;
            if (recent.TryGetValue(message,out long prior) && now-prior<60000) return;
            if (recent.Count>=256) recent.Clear();
            recent[message]=now;
            try
            {
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PulseMonitor");
                Directory.CreateDirectory(folder);
                string file=Path.Combine(folder,"nvidia.log");
                if (File.Exists(file) && new FileInfo(file).Length>512*1024)
                    File.Move(file,file+".1",true);
                File.AppendAllText(file,$"{DateTime.UtcNow:O} {message.ReplaceLineEndings(" ")}{Environment.NewLine}");
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        internal Snapshot Sample(double? voltage)
        {
            if (hasVoltage!=voltage.HasValue)
            {
                hasVoltage=voltage.HasValue;
                Log($"LHM core voltage sensor available={hasVoltage} direct voltage control=false");
            }
            if (snapshot==null || Thermal.Changed || Environment.TickCount64>=nextSample)
            {
                var reading=Thermal.Sample(driver);
                if (reading!=snapshot) Log($"thermal {reading}");
                snapshot=reading;
                nextSample=Environment.TickCount64+5000;
            }
            return snapshot;
        }

        void Check(int code,string operation)
        {
            if (code==0) return;
            var detail=describe==null ? null : Marshal.PtrToStringAnsi(describe(code));
            var error=new NvError(code,operation);
            Log($"{error.Message} {detail}");
            throw error;
        }

        T? Find<T>(string name) where T : Delegate =>
            NativeLibrary.TryGetExport(library, name, out var address)
                ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;

        T Require<T>(string name) where T : Delegate =>
            Find<T>(name) ?? throw new NvError(13,name);

        internal void Open(string gpuName)
        {
            Log($"discover model={gpuName}");
            foreach (string path in new[] {
                Path.Combine(Environment.SystemDirectory,"nvml.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvml.dll") })
            {
                if (!Path.IsPathFullyQualified(path) || !NativeLibrary.TryLoad(path,out library)) continue;
                Log($"loaded {path}");
                break;
            }
            if (library==0) throw new NvError(12,"nvml.dll");
            describe=Find<ErrorString>("nvmlErrorString");
            var release = Require<Lifecycle>("nvmlShutdown");
            Check(Require<Lifecycle>("nvmlInit_v2")(), "nvmlInit_v2");
            shutdown = release; // Only balance our own successful initialization.
            Log("nvmlInit_v2 OK");
            string? Version(string api)
            {
                var read=Find<VersionString>(api);
                if (read==null) { Log(api+" missing"); return null; }
                var text=new StringBuilder(96);
                try { Check(read(text,(uint)text.Capacity),api); }
                catch (NvError) { return null; }
                Log($"{api}={text}");
                return text.ToString();
            }
            driver=Version("nvmlSystemGetDriverVersion");
            Version("nvmlSystemGetNVMLVersion");
            Check(Require<Count>("nvmlDeviceGetCount_v2")(out uint count), "nvmlDeviceGetCount_v2");
            Log($"devices={count}");
            var handle = Require<Handle>("nvmlDeviceGetHandleByIndex_v2");
            var name = Require<Name>("nvmlDeviceGetName");
            for (uint i = 0; i < count; i++)
            {
                Check(handle(i, out var candidate),$"nvmlDeviceGetHandleByIndex_v2({i})");
                var text = new StringBuilder(96); // NVML_DEVICE_NAME_V2_BUFFER_SIZE
                Check(name(candidate, text, (uint)text.Capacity),$"nvmlDeviceGetName({i})");
                var model = text.ToString().Trim();
                Log($"device={i} name={model}");
                if (!Match(model,gpuName,device!=0)) continue;
                device = candidate;
                Log($"matched index={i}");
            }
            if (device == 0) throw new InvalidOperationException("NVML не удалось сопоставить выбранную видеокарту.");
            int? architecture=null;
            if (Find<GetOffset>("nvmlDeviceGetArchitecture") is { } arch)
            {
                try
                {
                    Check(arch(device,out var number),"nvmlDeviceGetArchitecture");
                    if (number>0) architecture=number;
                    Log($"architecture={number}");
                }
                catch (NvError) { /* Optional, probe fields when architecture is unknown. */ }
            }
            var get=Find<GetTemp>("nvmlDeviceGetTemperatureThreshold");
            var set=Find<SetTemp>("nvmlDeviceSetTemperatureThreshold");
            var fields=Find<GetFields>("nvmlDeviceGetFieldValues");
            Log($"temperature getter={get!=null} setter={set!=null} fields={fields!=null}");
            Thermal=new(device,get,set,architecture is <8 ? null : fields,Check,Log);
        }

        public void Dispose()
        {
            if (library == 0) return;
            device = 0;
            try { if (shutdown!=null) Check(shutdown(),"nvmlShutdown"); }
            catch (NvError) { /* logged, always unload */ }
            finally
            {
                shutdown = null;
                NativeLibrary.Free(library);
                library = 0;
            }
        }

        HardwareKnob Control(string id, string label, string unit, string source, Func<Setting> query, Action<int> set)
        {
            Setting Read()
            {
                if (device == 0) throw new InvalidOperationException("Сеанс NVML завершён.");
                var s = query();
                if (s.Min >= s.Max || s.Current < s.Min || s.Current > s.Max || (long)s.Max - s.Min > int.MaxValue)
                    throw new InvalidOperationException("Драйвер NVIDIA не сообщил допустимый диапазон регулировки.");
                return s;
            }

            var start = Read();
            void Write(int value)
            {
                // Check the current driver constraints again immediately before the single write.
                var now = Read();
                if (value < now.Min || value > now.Max || value < start.Min || value > start.Max)
                    throw new InvalidOperationException("Значение вне диапазона, разрешённого драйвером NVIDIA.");
                if (value == now.Current) return;
                Log($"{id} request {now.Current} -> {value}");
                set(value);
                var actual=Read().Current;
                Log($"{id} readback={actual}");
                if (actual!=value) throw new InvalidOperationException($"NVML · запрошено {value}, получено {actual} {unit}.");
            }

            return new HardwareKnob(id, label, unit, start.Min, start.Max, 1, source,
                () => Read().Current, Write, () => Write(start.Current));
        }

        internal HardwareKnob Clock(string id, string label, ClockDomain domain)
        {
            var get = Find<ClockInfo>("nvmlDeviceGetClockOffsets");
            var set = Find<ClockInfo>("nvmlDeviceSetClockOffsets");
            if (get != null && set != null)
            {
                ClockOffset Request() => new()
                {
                    Version = (1u << 24) | (uint)Marshal.SizeOf<ClockOffset>(),
                    Type = domain, Pstate = 0 // NVML_PSTATE_0 (maximum performance)
                };
                Setting Read()
                {
                    var info = Request();
                    Check(get(device, ref info), $"nvmlDeviceGetClockOffsets({domain})");
                    return new Setting(info.Min, info.Max, info.Offset);
                }
                void Write(int value)
                {
                    var info = Request();
                    info.Offset = value;
                    Check(set(device, ref info), $"nvmlDeviceSetClockOffsets({domain})");
                }
                try { return Control(id, label, "МГц", "NVIDIA NVML · P0", Read, Write); }
                catch (NvError ex) when (ex.Code is (3 or 13 or 26) && Find<GetOffset>(domain == ClockDomain.Graphics
                    ? "nvmlDeviceGetGpcClkVfOffset" : "nvmlDeviceGetMemClkVfOffset") != null)
                {
                    // Some drivers export the P-state API but only implement legacy offsets on this GPU.
                }
            }

            // Pre-v1 drivers expose separate VF functions. Do not mix getters and setters across APIs.
            var type = domain == ClockDomain.Graphics ? "GpcClk" : "MemClk";
            var offset = Require<GetOffset>("nvmlDeviceGet" + type + "VfOffset");
            var bounds = Require<GetBounds>("nvmlDeviceGet" + type + "MinMaxVfOffset");
            var change = Require<SetOffset>("nvmlDeviceSet" + type + "VfOffset");
            return Control(id, label, "МГц", "NVIDIA NVML · VF", () =>
            {
                Check(bounds(device, out int min, out int max), $"nvmlDeviceGet{type}MinMaxVfOffset");
                Check(offset(device, out int current), $"nvmlDeviceGet{type}VfOffset");
                return new Setting(min, max, current);
            }, value => Check(change(device, value), $"nvmlDeviceSet{type}VfOffset"));
        }

        internal HardwareKnob PowerLimit()
        {
            // NVML uses unsigned milliwatts. Only expose exact whole-watt settings
            // when the original value can be restored without any rounding.
            var bounds = Require<GetBounds>("nvmlDeviceGetPowerManagementLimitConstraints");
            var get = Require<GetOffset>("nvmlDeviceGetPowerManagementLimit");
            var set = Require<SetOffset>("nvmlDeviceSetPowerManagementLimit");
            Setting Read()
            {
                Check(bounds(device,out int low,out int high), "nvmlDeviceGetPowerManagementLimitConstraints");
                Check(get(device,out int now), "nvmlDeviceGetPowerManagementLimit");
                if (low <= 0 || high < low || now <= 0 || now % 1000 != 0)
                    throw new InvalidOperationException("Нет точного диапазона мощности в ваттах.");
                return new(checked(low+999)/1000,high/1000,now/1000);
            }
            return Control("gpuPowerLimit","Лимит мощности","Вт","NVIDIA NVML",Read,
                watts=>Check(set(device,checked(watts*1000)), "nvmlDeviceSetPowerManagementLimit"));
        }

        internal HardwareKnob? Fans()
        {
            Check(Require<NumFans>("nvmlDeviceGetNumFans")(device,out uint count), "nvmlDeviceGetNumFans");
            if (count is 0 or > 16) throw new InvalidOperationException($"NVML · fans={count}");
            var policy = Require<FanInfo>("nvmlDeviceGetFanControlPolicy_v2");
            var target = Require<FanInfo>("nvmlDeviceGetTargetFanSpeed");
            var set = Require<SetFan>("nvmlDeviceSetFanSpeed_v2");
            var reset = Require<ResetFan>("nvmlDeviceSetDefaultFanSpeed_v2");
            Check(Require<GetBounds>("nvmlDeviceGetMinMaxFanSpeed")(device,out int min,out int max), "nvmlDeviceGetMinMaxFanSpeed");
            int auto = Math.Max(50,min)-1;
            if (min<0 || auto >= max || max > 100) throw new InvalidOperationException($"NVML · fan range={min}..{max}");

            int Read()
            {
                int? value = null;
                for (uint i = 0; i < count; ++i)
                {
                    Check(policy(device,i,out var mode), $"nvmlDeviceGetFanControlPolicy_v2({i})");
                    Check(target(device,i,out var speed), $"nvmlDeviceGetTargetFanSpeed({i})");
                    int n = mode == 0 ? auto : (int)speed;
                    if (mode > 1 || mode == 1 && n <= auto || value != null && value != n)
                        throw new InvalidOperationException("Проверьте режимы всех кулеров в драйвере.");
                    value = n;
                }
                return value!.Value;
            }
            for (uint i = 0; i < count; ++i)
            {
                Check(policy(device,i,out var mode), $"nvmlDeviceGetFanControlPolicy_v2({i})");
                if (mode != 0) return null;
            }
            Read();
            uint automaticFloor = 0;
            void Write(int n)
            {
                if (n <= auto || n > max) throw new InvalidOperationException("Неверная скорость.");
                if (Read() == auto)
                {
                    automaticFloor = 0;
                    for (uint i = 0; i < count; ++i)
                    {
                        Check(target(device,i,out var speed), $"nvmlDeviceGetTargetFanSpeed({i})");
                        automaticFloor = Math.Max(automaticFloor,speed);
                    }
                }
                if (n < automaticFloor) throw new InvalidOperationException("Нельзя снизить автоматическую скорость.");
                for (uint i = 0; i < count; ++i) Check(set(device,i,(uint)n), $"nvmlDeviceSetFanSpeed_v2({i})");
            }
            void Restore()
            {
                int error = 0;
                for (uint i = 0; i < count; ++i)
                {
                    int result = reset(device,i);
                    if (result != 0)
                    {
                        Log($"nvmlDeviceSetDefaultFanSpeed_v2({i}) NVML ({result})");
                        error = result;
                    }
                }
                Check(error, "nvmlDeviceSetDefaultFanSpeed_v2");
            }
            return new("gpuFan","Кулеры GPU","%",auto,max,1,"NVIDIA NVML",Read,Write,Restore,true);
        }

    }

    internal sealed class NvError(int code,string operation)
        : InvalidOperationException($"{operation} · NVML ({code}) — {Reason(code)}.")
    {
        internal int Code { get; } = code;
    }

    internal static string Reason(int code) => code switch
    {
        0 => "NVML_SUCCESS",
        1 => "библиотека не инициализирована",
        2 => "драйвер отклонил параметр или режим работы",
        3 => "эта видеокарта или драйвер не поддерживает операцию",
        4 => "драйвер отказал в доступе",
        5 => "NVML_ERROR_ALREADY_INITIALIZED",
        6 or 28 => "устройство не найдено",
        7 => "недостаточный размер буфера",
        8 => "ошибка питания видеокарты",
        9 => "драйвер NVIDIA не загружен",
        10 => "истекло время ожидания ответа",
        11 => "NVML_ERROR_IRQ_ISSUE",
        12 => "NVML_ERROR_LIBRARY_NOT_FOUND",
        13 => "функция недоступна в этой версии драйвера",
        14 => "NVML_ERROR_CORRUPTED_INFOROM",
        15 => "связь с видеокартой потеряна",
        16 => "видеокарте требуется перезапуск",
        17 => "NVML_ERROR_OPERATING_SYSTEM",
        18 => "несовместимая версия библиотеки или драйвера",
        19 => "видеокарта занята",
        20 => "NVML_ERROR_MEMORY",
        21 => "данные недоступны",
        22 => "NVML_ERROR_VGPU_ECC_NOT_SUPPORTED",
        23 => "недостаточно ресурсов",
        24 => "частота не поддерживается",
        25 => "NVML_ERROR_ARGUMENT_VERSION_MISMATCH",
        26 => "NVML_ERROR_DEPRECATED",
        27 => "устройство не готово",
        29 => "NVML_ERROR_INVALID_STATE",
        30 => "NVML_ERROR_RESET_TYPE_NOT_SUPPORTED",
        999 => "NVML_ERROR_UNKNOWN",
        _ => "ошибка драйвера NVIDIA"
    };
}
