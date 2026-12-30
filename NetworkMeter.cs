using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Pulse;

internal sealed class NetworkMeter
{
    internal readonly record struct Sample(string Id,string Name,bool Physical,bool Routed,ulong Received,ulong Sent,long Stamp);
    internal readonly record struct Reading(double? Down,double? Up,string Adapter);
    readonly Dictionary<string,Sample> previous=new();
    public void Reset()=>previous.Clear();

    // MIB_IF_ROW2, Windows SDK netioapi.h (x64).
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct Row
    {
        public ulong Luid;
        public uint Index;
        public Guid Guid;
        public fixed char Alias[257], Description[257];
        public uint AddressLength;
        public fixed byte Address[32], Permanent[32];
        public uint Mtu, Type, Tunnel, Media, Medium, Access, Direction;
        public byte Flags;
        public uint Status, Admin, Connection;
        public Guid Network;
        public uint ConnectionType;
        public ulong TxSpeed, RxSpeed, Received;
        public fixed ulong InputCounters[8];
        public ulong Sent;
        public fixed ulong OutputCounters[8];
    }
    [DllImport("iphlpapi.dll")] static extern uint ConvertInterfaceGuidToLuid(ref Guid guid,out ulong luid);
    [DllImport("iphlpapi.dll")] static extern uint GetIfEntry2(ref Row row);

    public Reading Read()
    {
        var samples=new List<Sample>();
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if(nic.OperationalStatus!=OperationalStatus.Up ||
                nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            try
            {
                var row=new Row();
                if(!Guid.TryParse(nic.Id,out var id) || ConvertInterfaceGuidToLuid(ref id,out row.Luid)!=0 ||
                   GetIfEntry2(ref row)!=0 || row.Status!=1 || (row.Flags&0xfa)!=0) continue;
                bool physical=(row.Flags&1)!=0;
                long stamp=Stopwatch.GetTimestamp();
                bool routed=!physical && nic.GetIPProperties().GatewayAddresses.Count>0;
                samples.Add(new(nic.Id,nic.Name,physical,routed,row.Received,row.Sent,stamp));
            }
            catch(NetworkInformationException) { }
        }
        return Measure(samples,Stopwatch.Frequency);
    }

    internal Reading Measure(List<Sample> samples,long frequency)
    {
        // Count at one layer only. In a VM the routed virtual NIC may be the only interface.
        bool hardware=samples.Any(s=>s.Physical);
        var selected=samples.Where(s=>hardware?s.Physical:s.Routed).ToArray();
        double down=0,up=0;
        bool measured=false;
        foreach(var s in selected)
        {
            if(!previous.TryGetValue(s.Id,out var old) || old.Physical!=s.Physical ||
               s.Received<old.Received || s.Sent<old.Sent) continue;
            double seconds=(s.Stamp-old.Stamp)/(double)frequency;
            if(seconds<=0 || seconds>12) continue;
            down+=(s.Received-old.Received)*8e-6/seconds;
            up+=(s.Sent-old.Sent)*8e-6/seconds;
            measured=true;
        }
        previous.Clear();
        foreach(var s in selected) previous[s.Id]=s;
        return new(measured?down:null,measured?up:null,string.Join(" + ",selected.Select(s=>s.Name)));
    }
}
