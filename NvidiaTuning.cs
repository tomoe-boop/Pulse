using System.Runtime.InteropServices;
using System.Text;

namespace Pulse;

// Used exclusively on the sensor thread. The NVML handle outlives the controls until Close().
// ABI: https://github.com/NVIDIA/go-nvml/blob/main/pkg/nvml/nvml.h
internal static class NvidiaTuning
{
    static Session? session;

    internal static void Discover(string gpuName, bool canMonitorFans, List<HardwareKnob> knobs, Dictionary<string, string> reasons)
    {
        const string core = "gpuCore", memory = "gpuMemory", temperature = "gpuTempLimit";
        if (!OperatingSystem.IsWindows() || !gpuName.Trim().StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase))
        {
            reasons[core] = reasons[memory] = reasons[temperature] = reasons["gpuVoltage"] =
                "Для выбранной видеокарты нет совместимого интерфейса NVIDIA NVML.";
            return;
        }

        reasons["gpuVoltage"] = "NVIDIA NVML не поддерживает прямую установку напряжения.";
        if (session != null) throw new InvalidOperationException("Сеанс NVML уже запущен.");
        var nv = new Session();
        try
        {
            nv.Open(gpuName);
            session = nv;
        }
        catch (Exception ex)
        {
            nv.Dispose();
            reasons[core] = reasons[memory] = reasons[temperature] = ex.Message;
            return;
        }

        void Probe(string id, Func<HardwareKnob> discover)
        {
            try
            {
                knobs.Add(discover());
                reasons.Remove(id);
            }
            catch (Exception ex) { reasons[id] = ex.Message; }
        }

        // Keep the sensor-based fallback only if NVML cannot query the control API.
        if (canMonitorFans)
        {
            try
            {
                var fan = nv.Fans();
                knobs.RemoveAll(k => k.Id == "gpuFan");
                if (fan != null) knobs.Add(fan);
                else reasons["gpuFan"] = "Кулерами уже управляет другая программа.";
            }
            catch (InvalidOperationException) { }
        }
        Probe(core, () => nv.Clock(core, "Смещение частоты ядра", ClockDomain.Graphics));
        Probe(memory, () => nv.Clock(memory, "Смещение частоты памяти", ClockDomain.Memory));
        Probe("gpuPowerLimit", nv.PowerLimit);
        Probe(temperature, () => nv.Temperature(temperature));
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

    // Deliberately omit shutdown, slowdown, GPU_MAX and memory protection thresholds.
    enum Acoustic { Min = 4, Current = 5, Max = 6 }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Lifecycle();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Count(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Handle(uint index, out nint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    delegate int Name(nint device, [Out] StringBuilder name, uint length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ClockInfo(nint device, ref ClockOffset info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetOffset(nint device, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetBounds(nint device, out int min, out int max);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetOffset(nint device, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetTemp(nint device, Acoustic threshold, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetTemp(nint device, Acoustic threshold, ref int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NumFans(nint device, out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int FanInfo(nint device, uint fan, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetFan(nint device, uint fan, uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ResetFan(nint device, uint fan);

    readonly record struct Setting(int Min, int Max, int Current);

    sealed class Session : IDisposable
    {
        nint library, device;
        Lifecycle? shutdown;

        T? Find<T>(string name) where T : Delegate =>
            NativeLibrary.TryGetExport(library, name, out var address)
                ? Marshal.GetDelegateForFunctionPointer<T>(address) : null;

        T Require<T>(string name) where T : Delegate =>
            Find<T>(name) ?? throw new InvalidOperationException("Эта версия NVIDIA NVML не поддерживает функцию " + name + ".");

        internal void Open(string gpuName)
        {
            string path = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            if (!Path.IsPathFullyQualified(path) || !NativeLibrary.TryLoad(path, out library))
                throw new InvalidOperationException("Не удалось загрузить nvml.dll из System32. Проверьте драйвер NVIDIA.");

            var release = Require<Lifecycle>("nvmlShutdown");
            Check(Require<Lifecycle>("nvmlInit_v2")());
            shutdown = release; // Only balance our own successful initialization.
            Check(Require<Count>("nvmlDeviceGetCount_v2")(out uint count));
            var handle = Require<Handle>("nvmlDeviceGetHandleByIndex_v2");
            var name = Require<Name>("nvmlDeviceGetName");
            for (uint i = 0; i < count; i++)
            {
                Check(handle(i, out var candidate));
                var text = new StringBuilder(96); // NVML_DEVICE_NAME_V2_BUFFER_SIZE
                Check(name(candidate, text, (uint)text.Capacity));
                var model = text.ToString().Trim();
                if (!model.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase)) model = "NVIDIA " + model;
                if (!string.Equals(model, gpuName.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                if (device != 0) throw new InvalidOperationException("Найдено несколько одноимённых видеокарт NVIDIA. Выбор неоднозначен.");
                device = candidate;
            }
            if (device == 0) throw new InvalidOperationException("NVML не удалось сопоставить выбранную видеокарту.");
        }

        public void Dispose()
        {
            if (library == 0) return;
            device = 0;
            try { shutdown?.Invoke(); }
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
                if (value != now.Current) set(value);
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
                    Check(get(device, ref info));
                    return new Setting(info.Min, info.Max, info.Offset);
                }
                void Write(int value)
                {
                    var info = Request();
                    info.Offset = value;
                    Check(set(device, ref info));
                }
                try { return Control(id, label, "МГц", "NVIDIA NVML · P0", Read, Write); }
                catch (InvalidOperationException) when (Find<GetOffset>(domain == ClockDomain.Graphics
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
                Check(bounds(device, out int min, out int max));
                Check(offset(device, out int current));
                return new Setting(min, max, current);
            }, value => Check(change(device, value)));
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
                Check(bounds(device,out int low,out int high));
                Check(get(device,out int now));
                if (low <= 0 || high < low || now <= 0 || now % 1000 != 0)
                    throw new InvalidOperationException("Нет точного диапазона мощности в ваттах.");
                return new(checked(low+999)/1000,high/1000,now/1000);
            }
            return Control("gpuPowerLimit","Лимит мощности","Вт","NVIDIA NVML",Read,
                watts=>Check(set(device,checked(watts*1000))));
        }

        internal HardwareKnob? Fans()
        {
            Check(Require<NumFans>("nvmlDeviceGetNumFans")(device,out uint count));
            if (count is 0 or > 16) throw new InvalidOperationException();
            var policy = Require<FanInfo>("nvmlDeviceGetFanControlPolicy_v2");
            var target = Require<FanInfo>("nvmlDeviceGetTargetFanSpeed");
            var set = Require<SetFan>("nvmlDeviceSetFanSpeed_v2");
            var reset = Require<ResetFan>("nvmlDeviceSetDefaultFanSpeed_v2");
            Check(Require<GetBounds>("nvmlDeviceGetMinMaxFanSpeed")(device,out int min,out int max));
            int auto = Math.Max(50,min)-1;
            if (auto >= max || max > 100) throw new InvalidOperationException();

            int Read()
            {
                int? value = null;
                for (uint i = 0; i < count; ++i)
                {
                    Check(policy(device,i,out var mode));
                    Check(target(device,i,out var speed));
                    int n = mode == 0 ? auto : (int)speed;
                    if (mode > 1 || mode == 1 && n <= auto || value != null && value != n)
                        throw new InvalidOperationException("Проверьте режимы всех кулеров в драйвере.");
                    value = n;
                }
                return value!.Value;
            }
            for (uint i = 0; i < count; ++i)
            {
                Check(policy(device,i,out var mode));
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
                        Check(target(device,i,out var speed));
                        automaticFloor = Math.Max(automaticFloor,speed);
                    }
                }
                if (n < automaticFloor) throw new InvalidOperationException("Нельзя снизить автоматическую скорость.");
                for (uint i = 0; i < count; ++i) Check(set(device,i,(uint)n));
            }
            void Restore()
            {
                int error = 0;
                for (uint i = 0; i < count; ++i)
                {
                    int result = reset(device,i);
                    if (result != 0) error = result;
                }
                Check(error);
            }
            return new("gpuFan","Кулеры GPU","%",auto,max,1,"NVIDIA NVML",Read,Write,Restore,true);
        }

        internal HardwareKnob Temperature(string id)
        {
            var get = Require<GetTemp>("nvmlDeviceGetTemperatureThreshold");
            var set = Require<SetTemp>("nvmlDeviceSetTemperatureThreshold");
            int Read(Acoustic type)
            {
                Check(get(device, type, out uint value));
                if (value is 0 or > 127) throw new InvalidOperationException("NVML не сообщил допустимую целевую температуру.");
                return (int)value;
            }
            return Control(id, "Целевая температура", "°C", "NVIDIA NVML · Acoustic", () =>
                new Setting(Read(Acoustic.Min), Read(Acoustic.Max), Read(Acoustic.Current)),
                value => Check(set(device, Acoustic.Current, ref value)));
        }
    }

    static void Check(int code)
    {
        if (code == 0) return;
        string message = code switch
        {
            1 => "библиотека не инициализирована",
            2 => "драйвер отклонил параметр или режим работы",
            3 => "эта видеокарта или драйвер не поддерживает операцию",
            4 => "недостаточно прав. Перезапустите Pulse от имени администратора",
            6 or 28 => "устройство не найдено",
            7 => "недостаточный размер буфера",
            8 => "ошибка питания видеокарты",
            9 => "драйвер NVIDIA не загружен",
            10 => "истекло время ожидания ответа",
            12 or 13 or 26 => "функция недоступна в этой версии драйвера",
            15 => "связь с видеокартой потеряна",
            16 => "видеокарте требуется перезапуск",
            18 or 25 => "несовместимая версия библиотеки или драйвера",
            19 => "видеокарта занята",
            20 or 23 => "недостаточно ресурсов",
            21 => "данные недоступны",
            24 => "частота не поддерживается",
            27 or 29 => "устройство не готово",
            _ => "ошибка драйвера NVIDIA"
        };
        throw new InvalidOperationException($"NVML ({code}) — {message}.");
    }
}
