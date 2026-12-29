using System.Collections;

namespace Pulse;

internal static class XtuOffset
{
    internal const uint OffsetId = 34;
    const string Incompatible = "Служба XTU не предоставила параметры Core Voltage Offset.";
    internal delegate object Session(Func<Func<string,object?[],object?>,object> operation);

    internal static HardwareKnob Bind(Type proposalType, Type token, string label, Session session, Func<bool> safe)
    {
        (decimal current, decimal[] supported,string name) Read(Func<string,object?[],object?> call)
        {
            call("RefreshActiveValuesFromHardwareAccess",[]);
            object c=call("GetControl",[OffsetId])??throw new InvalidOperationException(Incompatible);
            string name=Property(c,"Name") as string ?? Property(c,"DisplayName") as string ?? "";
            if (name.Length==0) name=label;
            if (call("GetDoRestoreUserValuesOnBoot",[]) is not false)
                throw new InvalidOperationException("XTU настроен на восстановление при загрузке. Изменение сеанса недоступно.");
            if (Property(c,"ReadOnly") is not false || Property(c,"Enabled") is not true)
                throw new InvalidOperationException("XTU заблокировал изменение напряжения. Pulse не отключает защиту процессора.");
            if (Property(c,"SupportedValues") is not IEnumerable<decimal> values || Property(c,"ActiveValue") is not decimal current)
                throw new InvalidOperationException(Incompatible);
            return (current,values.ToArray(),name);
        }
        decimal? observed=null;
        int observedScale=0;
        return VoltageControls.Intel(()=>{
            var row=((decimal current, decimal[] supported,string name))session(call=>Read(call));
            observed=row.current;
            observedScale=VoltageControls.IntelScale(row.name,row.supported);
            return row;
        },value=>session(call=>{
            var row=Read(call);
            int scale=VoltageControls.IntelScale(row.name,row.supported);
            if (observedScale!=scale || row.current!=observed || !row.supported.Contains(value))
                throw new InvalidOperationException("Настройки XTU изменились вне Pulse.");
            var proposal=Activator.CreateInstance(proposalType)!;
            proposalType.GetProperty("Id")!.SetValue(proposal,OffsetId);
            proposalType.GetProperty("Value")!.SetValue(proposal,value);
            var list=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(proposalType))!;
            list.Add(proposal);
            var client=token.GetProperty("Default")?.GetValue(null)??token.GetField("Default")?.GetValue(null)
                ??throw new InvalidOperationException(Incompatible);
            object?[] args=[list,client,null,false,false];
            bool committed=false;
            try
            {
                var result=call("ProposeChange",args);
                if (!Success(result)||args[3] is not false || args[2] is not IList changes || changes.Count!=1 ||
                    (Property(changes[0],"Id")??Property(changes[0],"ControlId")) is not uint id || id!=OffsetId ||
                    (Property(changes[0],"Value")??Property(changes[0],"ProposedValue")) is not decimal proposed || proposed!=value)
                    throw new InvalidOperationException("XTU не подтвердил отдельное изменение смещения без перезагрузки.");
                if (!safe() && value<row.current) throw new InvalidOperationException("Нет свежей безопасной температуры ЦП.");
                committed=Success(call("ApplyChanges",[false,1,client]));
                if (!committed) throw new InvalidOperationException("Служба XTU отказала в применении.");
                return true;
            }
            finally { if (!committed) call("DiscardChanges",[client,null]); }
        }),safe);
    }

    static object? Property(object? obj,string name) => obj?.GetType().GetProperty(name)?.GetValue(obj)
        ?? obj?.GetType().GetField(name)?.GetValue(obj);
    static bool Success(object? result) => Property(result,"GeneralCode")?.ToString()=="Success";
}
