using LibreHardwareMonitor.Hardware;

namespace Pulse;

internal static class FanTuning
{
    static IEnumerable<ISensor> Controls(IHardware device) =>
        device.Sensors.Where(s => s.SensorType == SensorType.Control && s.Control != null)
            .Concat(device.SubHardware.SelectMany(Controls));

    internal static void Discover(IEnumerable<IHardware> hardware, IHardware? gpu,
        List<HardwareKnob> knobs, Dictionary<string,string> reasons, Func<string,bool> safe)
    {
        var board = hardware.Where(h => h.HardwareType == HardwareType.Motherboard).SelectMany(Controls).ToArray();
        static string Name(ISensor s) => s.Name.ToUpperInvariant().Replace("_","").Replace(" ","").Replace("#","");
        if (gpu != null)
            Add("gpuFan","Кулеры GPU", Controls(gpu).Where(s => System.Text.RegularExpressions.Regex.IsMatch(Name(s),"^GPUFAN[0-9]*$")).ToArray());
        Add("cpuFan","Кулер ЦП", board.Where(s => Name(s) is "CPUFAN" or "CPUFAN1").ToArray());
        Add("ramFan","Обдув ОЗУ", board.Where(s => Name(s) is "DIMMFAN" or "DRAMFAN" or "RAMFAN" or "MEMORYFAN").ToArray());

        void Add(string id,string label,ISensor[] sensors)
        {
            if (sensors.Length == 0 || (id != "gpuFan" && sensors.Length != 1)) return;
            if (!safe(id))
            {
                reasons[id] = "Нужны показания температуры ниже порога защиты.";
                return;
            }
            if (sensors.Any(s => s.Value is not (>= 0 and <= 100) || s.Control.ControlMode == ControlMode.Software)) return;
            int min = Math.Max(50,(int)Math.Ceiling(sensors.Max(s => s.Control.MinSoftwareValue)));
            int max = Math.Min(100,(int)Math.Floor(sensors.Min(s => s.Control.MaxSoftwareValue)));
            if (min >= max) return;

            // Reserve the first slider position for firmware control. Never send it as a percentage.
            int auto = min - 1;
            int target = auto;
            int automaticFloor = min;
            void Update()
            {
                foreach (var owner in sensors.Select(s => s.Hardware).Distinct()) owner.Update();
            }
            int Read()
            {
                Update();
                if (target == auto && sensors.All(s => s.Control.ControlMode != ControlMode.Software)) return auto;
                // SoftwareValue is only a cached request. Check each PWM reading after an update.
                if (sensors.All(s => s.Control.ControlMode == ControlMode.Software &&
                    s.Value is float n && Math.Abs(n-target) <= 1)) return target;
                throw new InvalidOperationException("Скорость кулеров не подтверждена датчиком.");
            }
            void Write(int n)
            {
                Update();
                if (n < min || n > max || !safe(id) || sensors.Any(s => s.Value is not (>= 0 and <= 100)))
                    throw new InvalidOperationException("Проверьте температуру и текущую скорость.");
                if (target == auto)
                    automaticFloor = (int)Math.Ceiling(sensors.Max(s => s.Value!.Value));
                if (n < automaticFloor)
                    throw new InvalidOperationException("Проверьте температуру и текущую скорость. Снижать автоматическую скорость нельзя.");
                foreach (var s in sensors) s.Control.SetSoftware(n);
                target = n;
            }
            void Restore()
            {
                List<Exception> errors = [];
                foreach (var s in sensors)
                    try { s.Control.SetDefault(); }
                    catch (Exception ex) { errors.Add(ex); }
                if (errors.Count != 0) throw new AggregateException(errors);
                target = auto;
            }
            knobs.Add(new(id,label,"%",auto,max,1,"LibreHardwareMonitor · PWM",Read,Write,Restore,true));
        }
    }
}
