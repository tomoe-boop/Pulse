using Pulse;

internal sealed class MonitoringChecks : ISensorSource
{
    internal static void Run()
    {
        var device = new MonitoringChecks();
        int frames = 0;
        using var cancel = new CancellationTokenSource();
        using var ready = new ManualResetEventSlim();
        using var applied = new ManualResetEventSlim();
        using var recovered = new ManualResetEventSlim();
        var service = new MonitoringService(_=>Interlocked.Increment(ref frames),state=>
        {
            ready.Set();
            if (state.Active) applied.Set();
            if (!state.success && !state.Active) recovered.Set();
        },()=>device);
        service.SetRate(5000);
        service.Hide(true);
        var worker = Task.Run(()=>service.Run(cancel.Token));
        try
        {
            Ensure(ready.Wait(5000) && frames==0,"Hidden discovery does not render");
            service.Hide(false);
            Ensure(SpinWait.SpinUntil(()=>Volatile.Read(ref frames)>0,3000),"Resume immediately");
            service.Submit("""{"gpuCore":25}""");
            Ensure(applied.Wait(3000) && device.clock==25,"Set test clock");
            int delivered = frames;
            service.Hide(true);
            service.Pause(true);
            Ensure(recovered.Wait(3500) && device.clock==0 && device.guards==1,"Driver failure during hidden safety tick resets GPU");
            Ensure(frames==delivered,"No hidden frames");
            service.Hide(false);
            service.Pause(false);
            Ensure(SpinWait.SpinUntil(()=>Volatile.Read(ref frames)>delivered,3000),"Restart after failed read");
            Console.WriteLine("Monitor pause, background protection and recovery OK");
        }
        finally
        {
            cancel.Cancel();
            Ensure(worker.Wait(5000) && device.closed,"Clean shutdown");
        }
    }

    static void Ensure(bool condition,string message)
    {
        if (!condition) throw new Exception(message);
    }
    int clock, guards;
    bool closed;
    public HardwareTuning? Tuning { get; private set; }
    public void Open() => Tuning = new HardwareTuning([
        new("gpuCore","Test","МГц",-200,200,1,"test",()=>clock,n=>clock=n,()=>clock=0)
    ],new(),_=>true);
    public void Resume() { }
    public object Read(bool safetyOnly = false)
    {
        if (safetyOnly) { guards++; throw new IOException("Test driver disconnected"); }
        return new { };
    }
    public void Dispose() => closed = true;
}
