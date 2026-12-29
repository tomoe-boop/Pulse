using System.Runtime.InteropServices;

namespace Pulse;

// AMD ADL SDK, Sample/Overdrive8 and include/adl_{defines,structures}.h.
// Use the adapter index from LibreHardwareMonitor's /gpu-amd/<ADL index>.
internal sealed class AmdTuning : IDisposable
{
    const string Library = "atiadlxx.dll";
    const int Count = 77, Mode = 36;
    const int Manual = 3, HasModes = 1 << 16;
    delegate nint Alloc(int bytes);
    static readonly Alloc Allocate = Marshal.AllocHGlobal;
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Main_Control_Create(Alloc allocate, int connected, out nint context);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Main_Control_Destroy(nint context);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Overdrive_Caps(nint context,int index,out int supported,out int enabled,out int version);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Overdrive8_Init_SettingX2_Get(nint context,int index,out int capabilities,out int count,out nint table);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Overdrive8_Current_SettingX2_Get(nint context,int index,out int count,out nint table);
    [DllImport(Library), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Overdrive8_Setting_Set(nint context,int index,[In] int[] request,[Out] int[] result);

    nint context;
    int index, capabilities;
    static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException($"AMD Overdrive 8 — ошибка драйвера ({status}).");
    }
    static int[] Copy(int status,int count,nint data,int width)
    {
        try
        {
            Check(status);
            if (data == 0 || count is < 1 or > Count) throw new InvalidOperationException("Неизвестная версия AMD Overdrive.");
            int[] values = new int[count * width];
            Marshal.Copy(data,values,0,values.Length);
            return values;
        }
        finally { if (data != 0) Marshal.FreeHGlobal(data); }
    }
    int[] Current()
    {
        int status = ADL2_Overdrive8_Current_SettingX2_Get(context,index,out var count,out var table);
        var values = Copy(status,count,table,1);
        if ((capabilities & HasModes) != 0 && (values.Length <= Mode || values[Mode] != Manual))
            throw new InvalidOperationException("Сначала выберите ручной режим в AMD Software.");
        return values;
    }

    internal void Discover(string identifier,List<HardwareKnob> knobs,Dictionary<string,string> reasons)
    {
        try
        {
            if (!identifier.StartsWith("/gpu-amd/") || !int.TryParse(identifier[9..],out index) || index < 0)
                throw new InvalidOperationException("Не определён индекс видеокарты AMD.");
            Check(ADL2_Main_Control_Create(Allocate,1,out context));
            Check(ADL2_Overdrive_Caps(context,index,out int supported,out int enabled,out int version));
            if (supported != 1 || enabled != 1 || version != 8)
                throw new InvalidOperationException("Драйвер не предоставляет AMD Overdrive 8.");
            int status = ADL2_Overdrive8_Init_SettingX2_Get(context,index,out capabilities,out var count,out var table);
            var ranges = Copy(status,count,table,4);
            var initial = Current();
            void Probe(string id,string label,string unit,int slot,int flag,int pair = -1)
            {
                if (slot >= count || slot >= initial.Length || (capabilities & (1<<flag)) == 0 ||
                    ranges[slot*4] != (1<<flag)) return;
                int min = ranges[slot*4+1], max = ranges[slot*4+2];
                if (pair >= 0 && pair < count && pair < initial.Length && ranges[pair*4] == ranges[slot*4])
                    min = Math.Max(min,initial[pair]);
                else pair = -1;
                void Write(int n)
                {
                    var now = Current();
                    if (n < min || n > max || (pair >= 0 && n < now[pair]))
                        throw new InvalidOperationException("Значение вне диапазона AMD.");
                    // ADLOD8SetSetting: count, then { value, requested, reset } for each setting.
                    var request = new int[1+3*Count];
                    request[0] = Count;
                    if (pair >= 0)
                    {
                        request[1+3*pair] = now[pair];
                        request[2+3*pair] = 1;
                    }
                    request[1+3*slot] = n;
                    request[2+3*slot] = 1;
                    Check(ADL2_Overdrive8_Setting_Set(context,index,request,new int[1+Count]));
                }
                knobs.Add(new(id,label,unit,min,max,1,"AMD Overdrive 8",()=>Current()[slot],Write,()=>Write(initial[slot])));
            }
            Probe("gpuCore","Максимум ядра","МГц",0,0,1);
            Probe("gpuMemory","Максимум памяти","МГц",8,2,34);
            Probe("gpuTempLimit","Цель охлаждения","°C",12,6);
            Probe("gpuVoltage","Лимит напряжения","В",46,21);
            if (!knobs.Any(k=>k.Id=="gpuVoltage"))
                Probe("gpuVoltage","Смещение напряжения","В",37,17);
        }
        catch (Exception ex)
        {
            string error = ex is InvalidOperationException ? ex.Message : "AMD Overdrive 8 недоступен.";
            foreach (var id in new[]{"gpuCore","gpuMemory","gpuTempLimit","gpuVoltage"}) reasons[id] = error;
        }
    }

    public void Dispose()
    {
        if (context == 0) return;
        ADL2_Main_Control_Destroy(context);
        context = 0;
    }
}
