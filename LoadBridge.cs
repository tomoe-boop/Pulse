using System.Text;
using System.Text.Json;

namespace Pulse;

sealed partial class Dashboard
{
    volatile HeatSample heat = new(null,null,0);
    NativeStress? load;
    Task? loadTask;
    long lastContact;
    string[] lastLog=[];
    bool monitorPaused;

    void LoadMessage(object message)
    {
        if (!exiting) browser?.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    }

    void LoadLimits() => LoadMessage(new { type="load-limits", threads=Environment.ProcessorCount,
        free=MemoryCleaner.AvailableMiB(), backend=CpuStress.Backend });

    void SaveLoadLog()
    {
        if (load!=null || lastLog.Length==0) return;
        using var dialog = new SaveFileDialog { Filter="Pulse log|*.txt",FileName=$"Pulse-{DateTime.Now:yyyyMMdd-HHmmss}.txt" };
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        try { File.WriteAllLines(dialog.FileName,lastLog,Encoding.UTF8); }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"Pulse"); }
    }

    void BeginLoad(string json)
    {
        if(load!=null || exiting) return;
        void Reject(string status) => LoadMessage(new { type="load-state",final=true,status });
        LoadOptions? options;
        try { options=JsonSerializer.Deserialize<LoadOptions>(json,JsonSerializerOptions.Web); }
        catch(JsonException) { Reject("invalid");return; }
        if(options is not { Valid:true } || !stressPage || background || monitorPaused || pending || cleaning)
        { Reject("invalid");return; }
        var initial=heat;
        bool hadRam=initial.Ram>0;
        long bytes=options.Bytes((long)(MemoryCleaner.AvailableMiB()??0));
        if(options.Ram && bytes==0) { Reject("memory");return; }
        if(initial.Unsafe(options.Ram,hadRam) is string problem && problem!="cpuStale")
        { Reject(problem);return; }
        long requestedAt=Environment.TickCount64;
        monitor.Refresh();
        Interlocked.Exchange(ref lastContact,Environment.TickCount64);
        string? Check()
        {
            if(Environment.TickCount64-Interlocked.Read(ref lastContact)>4000) return "disconnected";
            if(options.Ram && MemoryCleaner.AvailableMiB() is null or <256) return "memory";
            return heat.Unsafe(options.Ram,hadRam);
        }

        void Dispatch(object state)
        {
            if(stop.IsCancellationRequested) return;
            try { BeginInvoke(()=>LoadMessage(state)); }
            catch(InvalidOperationException) { /* Closing the window cancels the coordinator. */ }
        }
        var job=new NativeStress(options,bytes,Check,Dispatch);
        load=job;
        lastLog=[];
        // Capture the final log and release the UI lock before a new start.
        loadTask=Task.Factory.StartNew(()=>
        {
            try
            {
                // Wait off the UI thread for a poll started after confirmation.
                // Execute handles cancellation and reports the final state.
                while(heat.Stamp<=requestedAt && Environment.TickCount64-requestedAt<2500)
                    if(job.Token.WaitHandle.WaitOne(25)) break;
                var fresh=heat;
                if(fresh.Stamp<=requestedAt) job.Stop("cpuStale");
                else if(fresh.Unsafe(options.Ram,hadRam) is string fault) job.Stop(fault);
                hadRam |= fresh.Ram>0;
                job.Execute();
            }
            finally
            {
                if(!stop.IsCancellationRequested)
                {
                    try { BeginInvoke(()=>
                    {
                        lastLog=job.Log;
                        load=null;
                        LoadLimits();
                    }); }
                    catch(InvalidOperationException) { }
                }
            }
        },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }
}
