using System.Numerics;
using System.Text.RegularExpressions;

namespace Pulse;

// Fixed CPU profiles. No addresses, command IDs, topology or method names come
// from profiles or the WebView. An unknown processor keeps the vendor path.
internal static class EmbeddedVoltage
{
    internal const string Incompatible="Не подтверждена поддержка регулировки процессором или прошивкой.";
    internal const string Changed="Настройки изменились вне Pulse. Повторите проверку после перезапуска.";
    internal static int Vermeer(string name,int family,int model)
    {
        if(family!=0x19 || model is not (0x20 or 0x21)) return 0;
        var sku=Regex.Match(name,@"(?i)\bRyzen\s+[57]\s+(5600X?|5700X|5800X)\b");
        return !sku.Success ? 0 : sku.Groups[1].Value.StartsWith("56")?6:8;
    }

    internal static bool IntelDesktop(string name,int family,int model) => family==6 && model switch
    {
        0x9e=>Regex.IsMatch(name,@"(?i)\bi[3579][ -](?:8350|8600|8700|8086|9350|9600|9700|9900)K(?:F|S)?\b"),
        0xa5=>Regex.IsMatch(name,@"(?i)\bi[579][ -](?:10600|10700|10850|10900)K(?:F|S)?\b"),
        _=>false
    };

    internal static uint[] Slots(int cores,uint fuse1,uint fuse2,uint disabled)
    {
        // Vermeer single CCD only. Use physical slots, including harvested dies.
        uint down=(fuse1>>30)|((fuse2&63)<<2);
        if(cores is not (6 or 8) || down!=0xfe || disabled==uint.MaxValue ||
           BitOperations.PopCount(~disabled&255)!=cores) throw new InvalidOperationException("Топология ядер отличается от профиля Vermeer с одним CCD.");
        return Enumerable.Range(0,8).Where(i=>(disabled&(1u<<i))==0).Select(i=>(uint)i<<20).ToArray();
    }

    internal static int Uniform(uint[] slots,Func<uint,uint> read)
    {
        int? first=null;
        foreach(uint slot in slots)
        {
            uint raw=read(slot);
            int value=unchecked((short)raw);
            if((slot!=0 && raw==slot) || (raw>0xffff && raw!=unchecked((uint)value)) || value is < -30 or > 30)
                throw new InvalidOperationException("SMU не подтвердил чтение сдвига ядра.");
            if(first.HasValue && first!=value)
                throw new InvalidOperationException("Сдвиги ядер различаются. Общая регулировка отключена.");
            first=value;
        }
        return first??throw new InvalidOperationException(Incompatible);
    }

    // Only decrease from a stable, readable baseline. Compare the last value
    // under the hardware lock before every write (including a restore).
    internal static HardwareKnob Bind(bool amd,Func<int> read,Action<int,int> change,Func<bool> safe)
    {
        int baseline=read(),known=baseline;
        if(read()!=baseline) throw new InvalidOperationException(Changed);
        if(amd ? baseline is <= -30 or >0 : baseline!=0)
            throw new InvalidOperationException(amd ? $"AMD · PSM {baseline} · required −29…0" :
                $"Intel · {baseline*1000m/1024:F3} mV · required 0 mV");
        int min=amd ? Math.Max(-30,baseline-5) : -20;
        void Set(int target)
        {
            if(target<min || target>baseline || (target!=baseline && !safe()))
                throw new InvalidOperationException(Incompatible);
            int before=known;
            try { change(before,target); }
            catch
            {
                // Transport failures can arrive after the write. Only permit
                // rollback of a value we actually requested.
                try { if(read()==target) known=target; } catch { }
                throw;
            }
            known=target;
            int observed=read();
            if(observed==before) known=before;
            if(observed!=target) throw new InvalidOperationException("Процессор не подтвердил изменение.");
        }
        return new("cpuVoltage",amd?"Curve Optimizer · все ядра":"Смещение ядра ЦП",amd?"PSM":"1/1024 V",
            min,baseline,1,amd?"Pulse · PawnIO · Vermeer":"Pulse · PawnIO · Intel Core",
            read,Set,()=>Set(baseline));
    }
}
