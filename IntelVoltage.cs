using System.Reflection;
using System.ServiceModel;

namespace Pulse;

// XTU's local contract is version dependent. Use the installed, signed contract
// types and fail closed if the service cannot identify and validate the setting.
internal static class IntelVoltage
{
    const string Pipe = "net.pipe://localhost/ExtremeTuningUtility/Tuning";
    const string Incompatible = "Эта версия службы Intel XTU несовместима с Pulse.";
    static string? ServiceFolder()=>VendorVoltage.Roots.SelectMany(root=>new[]{"Drivers","Service","Client",""}
            .Select(dir=>Path.Combine(root,@"Intel\Intel(R) Extreme Tuning Utility",dir)))
            .FirstOrDefault(dir=>File.Exists(Path.Combine(dir,"XtuCommon.dll")) && File.Exists(Path.Combine(dir,"XtuInterface.dll")));
    internal static bool HasService()=>ServiceFolder()!=null || CpuPackage.InstalledApp(true)!=null;
    internal static HardwareKnob Connect(Func<bool> safe)
    {
        var path=ServiceFolder();
        if(path==null)
            throw new InvalidOperationException("Не найдены компоненты службы Intel XTU. Доступна ручная настройка в утилите.");
        var common=Path.Combine(path,"XtuCommon.dll");
        var api=Path.Combine(path,"XtuInterface.dll");
        VendorVoltage.Verify(common,true);
        VendorVoltage.Verify(api,true);
        var shared = Assembly.LoadFrom(common);
        var contract = Assembly.LoadFrom(api).GetType("IronCity.Core.IXtuTuning",true)!;
        var factoryType=typeof(ChannelFactory<>).MakeGenericType(contract);

        T Invoke<T>(Func<Func<string,object?[],object?>,T> action)
        {
            var limit=TimeSpan.FromSeconds(2);
            var binding=new NetNamedPipeBinding {
                OpenTimeout=limit, SendTimeout=limit, ReceiveTimeout=limit,
                MaxReceivedMessageSize=4*1024*1024, MaxBufferSize=4*1024*1024
            };
            var factory=(ChannelFactory)Activator.CreateInstance(factoryType,binding,new EndpointAddress(Pipe))!;
            ICommunicationObject? channel=null;
            try
            {
                channel=(ICommunicationObject)factoryType.GetMethod("CreateChannel",Type.EmptyTypes)!.Invoke(factory,null)!;
                object? Call(string name,object?[] args)
                {
                    var method=contract.GetInterfaces().Append(contract).SelectMany(t=>t.GetMethods())
                        .SingleOrDefault(m=>m.Name==name && m.GetParameters().Length==args.Length);
                    return (method??throw new InvalidOperationException(Incompatible)).Invoke(channel,args);
                }
                if (Call("Connect",[]) is not true) throw new InvalidOperationException("Служба XTU отклонила подключение.");
                return action(Call);
            }
            catch (TargetInvocationException) { throw new InvalidOperationException("Служба Intel XTU отклонила запрос или недоступна."); }
            finally { channel?.Abort(); factory.Abort(); }
        }

        var proposal=contract.Assembly.GetType("IronCity.Core.XtuTuningProposal",true)!;
        var token=shared.GetType("IronCity.Common.SdkClientToken",true)!;
        var constants=shared.GetType("IronCity.Common.ControlIdHelper")?.GetFields(BindingFlags.Static|BindingFlags.Public);
        var label=constants?.SingleOrDefault(f=>f.IsLiteral && f.GetRawConstantValue() is uint id && id==XtuOffset.OffsetId)?.Name;
        return XtuOffset.Bind(proposal,token,label??"",action=>Invoke(action),safe);
    }
}
