using System.Globalization;
using System.Text.RegularExpressions;

namespace Pulse;

// Setpoints and offsets are not measured Vcore. Never initialize a writer from a sensor.
internal static class VoltageControls
{
    internal static HardwareKnob Amd(Func<string[], string> run, Func<bool> safe)
    {
        string Query(params string[] args)
        {
            string s = run(args);
            if (string.IsNullOrWhiteSpace(s) || Regex.IsMatch(s, @"(?i)fail|error|invalid|disabled|not supported|unsupported|denied|restart|deprecated|usage"))
                throw new InvalidOperationException("Ryzen Master CLI отклонил запрос. Проверьте драйвер, режим и ограничения BIOS.");
            return s;
        }

        string Mode()
        {
            var modes=Regex.Matches(Query("GetCurrentOCMode"),
                @"(?i)\A\s*(?:GetCurrentOCMode[. :\t=]*)?(Manual|PBO) Mode\.?\s*\z");
            if(modes.Count!=1) throw new InvalidOperationException("Нужен режим Manual для P0 или PBO с активным Curve Optimizer All Cores.");
            return modes[0].Groups[1].Value.ToUpperInvariant();
        }
        // Never translate PSM steps into volts. Per-core values cannot be restored
        // with one all-core command, so reject ambiguous and disabled states.
        if(Mode()=="PBO")
        {
            int ReadCurve()
            {
                if(Mode()!="PBO") throw new InvalidOperationException("Режим PBO изменился.");
                string raw=Query("GetCurveOptimizerStatus");
                var match=Regex.Match(raw,@"(?i)\A\s*(?:GetCurveOptimizerStatus[. :\t=]*)?All Core Mode,\s*PSM Offset Value\s*:\s*(-?\d{1,2})\s*\z");
                if(!match.Success || !int.TryParse(match.Groups[1].Value,out int n) || n is < -30 or > 0)
                    throw new InvalidOperationException("Не подтверждён общий сдвиг Curve Optimizer для всех ядер.");
                return n;
            }
            int start=ReadCurve(),low=Math.Max(-30,start-5);
            void WriteCurve(int value)
            {
                if(value<low || value>start || Mode()!="PBO" || (value!=start&&!safe()))
                    throw new InvalidOperationException("Изменение Curve Optimizer недоступно.");
                Query("SetCurveOptimizerForAllCores",value.ToString(CultureInfo.InvariantCulture));
            }
            return new("cpuVoltage","Curve Optimizer · все ядра","PSM",low,start,1,
                "AMD Ryzen Master CLI · PBO",ReadCurve,WriteCurve,()=>WriteCurve(start));
        }

        int Read()
        {
            if (Mode()!="MANUAL") throw new InvalidOperationException("Режим P0 изменился.");
            var matches = Regex.Matches(Query("GetCurrentVoltage","0"),
                @"(?i)\A\s*(?:GetCurrentVoltage[. :\t=]*)?([01][.,]\d{1,6})\s*V\s*\z");
            if (matches.Count != 1)
                throw new InvalidOperationException("Нет однозначного значения напряжения P0 от Ryzen Master.");
            int uv = (int)(decimal.Parse(matches[0].Groups[1].Value.Replace(',','.'),CultureInfo.InvariantCulture)*1000000m);
            if (uv is < 800000 or > 1350000 || uv % 6250 != 0)
                throw new InvalidOperationException("Неподдерживаемое значение или шаг P0.");
            return uv;
        }

        int initial = Read();
        if (Read() != initial) throw new InvalidOperationException("Напряжение P0 меняется автоматически.");
        int min = Math.Max(800000,initial-25000);
        void Write(int uv)
        {
            if (uv < min || uv > initial || uv % 6250 != 0 || (uv != initial && !safe()))
                throw new InvalidOperationException("Недопустимый запрос P0 или устарели данные температуры.");
            Query("SetCurrentVoltage","0",(uv/1000000m).ToString("0.00000",CultureInfo.InvariantCulture));
        }
        return new("cpuVoltage","Напряжение ЦП · P0","мкВ",min,initial,6250,
            "AMD Ryzen Master CLI · Manual",Read,Write,()=>Write(initial));
    }

    // XTU versions can describe offsets in volts or millivolts. Require an explicit
    // core control identity and a discrete signed range. Reject ambiguous scales.
    internal static int IntelScale(string name, decimal[] values)
    {
        string key = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", "");
        if (key is not ("corevoltageoffset" or "cpucorevoltageoffset" or "processorcorevoltageoffset" or "iacorevoltageoffset"))
            throw new InvalidOperationException("XTU не подтвердил параметр Core Voltage Offset.");
        if (!values.Contains(0m) || !values.Any(x=>x<0))
            throw new InvalidOperationException("XTU не разрешает отрицательное смещение.");
        var min = values.Min();
        if (min is >= -1m and <= -0.001m && values.Any(x=>x is >= -0.010m and <0 && decimal.IsInteger(x*1000m))) return 1000;
        if (min is >= -1000m and <= -2m && values.All(decimal.IsInteger) && values.Any(x=>x is >= -10m and <0m)) return 1;
        throw new InvalidOperationException("Не удалось определить единицы смещения XTU.");
    }

    internal static HardwareKnob Intel(Func<(decimal current, decimal[] supported, string name)> query,
        Action<decimal> set, Func<bool> safe)
    {
        var info = query();
        int scale = IntelScale(info.name,info.supported);
        int Offset(decimal value)
        {
            decimal mv = value*scale;
            if (mv is < -150 or > 0 || !decimal.IsInteger(mv))
                throw new InvalidOperationException("Исходное смещение XTU вне диапазона Pulse.");
            return (int)mv;
        }
        int initial = Offset(info.current), min = initial;
        if(!info.supported.Contains(info.current)) throw new InvalidOperationException("Диапазон XTU изменился.");
        int step=new[]{5,1,2,10}.FirstOrDefault(d=>info.supported.Contains((initial-d)/(decimal)scale));
        if(step==0) throw new InvalidOperationException("Нет допустимого диапазона изменения напряжения.");
        while (min-step>=Math.Max(initial-25,-150) && info.supported.Contains((min-step)/(decimal)scale)) min-=step;
        int Read()
        {
            var next = query();
            if (IntelScale(next.name,next.supported) != scale || !next.supported.Contains(next.current))
                throw new InvalidOperationException("Диапазон XTU изменился.");
            return Offset(next.current);
        }
        void Write(int mv)
        {
            if (mv < min || mv > initial || (initial-mv)%step != 0 || (mv != initial && !safe()))
                throw new InvalidOperationException("Смещение вне диапазона или устарели данные температуры.");
            set((decimal)mv/scale);
        }
        return new("cpuVoltage","Смещение ядра ЦП","мВ",min,initial,step,"Intel XTU · Core Voltage Offset",
            Read,Write,()=>Write(initial));
    }
}
