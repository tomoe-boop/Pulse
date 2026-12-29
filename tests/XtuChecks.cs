using Pulse;

internal static class XtuChecks
{
    public sealed class Proposal
    {
        public uint Id {get;set;}
        public decimal Value {get;set;}
        public static object Default {get;}=new();
    }
    internal static void Run()
    {
        decimal current=0, pending=0;
        int writes=0, discarded=0;
        bool locked=true, reboot=false, clamped=false, persistent=false;
        object? Call(string key, object?[] args)
        {
            switch(key)
            {
                case "GetDoRestoreUserValuesOnBoot": return persistent;
                case "RefreshActiveValuesFromHardwareAccess": return null;
                case "GetControl" when args is [34u]:
                    return new { Name="Core Voltage Offset", ReadOnly=locked, Enabled=true, ActiveValue=current,
                        SupportedValues=new decimal[]{0,-5,-10,-15,-20,-25} };
                case "ProposeChange" when args[0] is List<Proposal> proposals:
                    var p=proposals.Single();
                    if (p.Id!=34 || p.Value>0 || p.Value< -25) throw new Exception("Invalid control");
                    pending=p.Value;
                    args[2]=new[]{new Proposal{Id=p.Id,Value=clamped?-15:p.Value}};
                    args[3]=reboot;
                    return new {GeneralCode="Success"};
                case "DiscardChanges": discarded++; pending=current; return null;
                case "ApplyChanges" when args is [false,1,_]:
                    current=pending; writes++; return new {GeneralCode="Success"};
                default: throw new Exception("Unexpected XTU call "+key);
            }
        }
        var tuning=new HardwareTuning([],new(),_=>true)
        {
            VoltageProbe=()=>XtuOffset.Bind(typeof(Proposal),typeof(Proposal),"",op=>op(Call),()=>true)
        };
        if (tuning.ConnectVoltage().success) throw new Exception("XTU lock ignored");
        locked=false; persistent=true;
        if (tuning.ConnectVoltage().success) throw new Exception("Persistent mode accepted");
        persistent=false;
        if (!tuning.ConnectVoltage().success) throw new Exception("XTU probe failed");
        const string lower="""{"cpuVoltage":-5}""";
        reboot=true;
        if (tuning.Apply(lower).success) throw new Exception("Reboot required");
        reboot=false; clamped=true;
        if (tuning.Apply(lower).success||writes!=0||discarded!=2) throw new Exception("Modified proposal");
        clamped=false;
        if (!tuning.Apply(lower).success || current!=-5 || !tuning.Verify().success ||
            !tuning.Reset().success || current!=0 || writes!=2) throw new Exception("XTU readback/restore");
        Console.WriteLine("Simulated XTU proposal, rejection and rollback passed");
    }
}
