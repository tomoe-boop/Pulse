using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;

namespace Pulse;

internal sealed record LoadOptions(string Mode, int Threads, int Seconds, int Cycles, int Amount, bool Percent)
{
    internal bool Ram => Mode=="ram";
    internal bool Valid => Mode is "fft" or "mixed" or "ram" && Threads>=1 && Threads<=Environment.ProcessorCount
        && Seconds is >=1 and <=1800 && Cycles is >=1 and <=50 && (!Ram || (Amount>=1 && (!Percent || Amount<=90)));

    internal long Bytes(long free)
    {
        if (!Ram) return 0;
        long mib=Percent ? free*Amount/100 : Amount;
        // Leave headroom for Windows even when the machine is already under pressure.
        if (mib<1 || mib>free-512 || mib>free*9/10) return 0;
        return mib*1024*1024;
    }
}

internal sealed record HeatSample(double? Cpu, double? Ram, long Stamp)
{
    internal string? Unsafe(bool memory, bool hadRam)
    {
        if (Environment.TickCount64-Stamp>3500) return "cpuStale";
        if (Cpu is not >0) return "cpuMissing";
        if (Cpu>=85) return "cpuHot";
        if (memory && Ram>=65) return "ramHot";
        if (memory && hadRam && Ram is not >0) return "ramLost";
        return null;
    }
}

// One guard per run, including sensors that first appear after startup.
internal sealed class HeatGuard(bool memory)
{
    bool hadRam;
    internal string? Check(HeatSample sample)
    {
        hadRam |= sample.Ram>0;
        return sample.Unsafe(memory,hadRam);
    }
}

internal sealed class NativeStress(LoadOptions options,long bytes,Func<string?> guard,Action<object> report)
{
    readonly CancellationTokenSource cancel=new();
    readonly Stopwatch clock=new();
    readonly ConcurrentQueue<string> errors=new();
    readonly long[] positions=new long[options.Threads];
    long count,work;
    string? reason;
    internal CancellationToken Token => cancel.Token;
    internal long Errors => Interlocked.Read(ref count);
    internal string[] Log => errors.ToArray();
    readonly long[] changedBits=new long[64];
    internal string[] Report()
    {
        var lines=new List<string>{
            $"Pulse | {DateTimeOffset.Now:O} | {options.Mode}",
            $"Status={reason??"done"}  Elapsed={clock.Elapsed}  Threads={options.Threads}  Errors={Errors}",
            options.Ram ? $"MiB={bytes/1048576}  Requested cycles={options.Cycles}" :
                $"Backend={CpuStress.Backend}  Requested seconds={options.Seconds}",
            $"Average={Interlocked.Read(ref work)/1e9/Math.Max(.001,clock.Elapsed.TotalSeconds):F3} {(options.Ram?"GB/s":"GFLOPS")}"
        };
        if(options.Ram){
            lines.Add("Offsets are relative to the test buffer. They do not identify a DIMM.");
            for(int i=0;i<64;i++) if(changedBits[i]>0) lines.Add($"Bit {i} (LSB=0) = {changedBits[i]}");
        }
        else if(options.Mode=="fft") lines.Add("Heat workload only. No mixed-mode result verification.");
        lines.AddRange(Log);
        return lines.ToArray();
    }
    internal void Add(long amount) => Interlocked.Add(ref work,amount);
    internal void Progress(int worker,long cycle,int pattern) =>
        Volatile.Write(ref positions[worker],(cycle-1)*RamStress.Steps + pattern+1);

    internal void Mismatch(int worker,long cycle,string pattern,long offset,ulong expected,ulong actual)
    {
        long n=Interlocked.Increment(ref count);
        // Keep counting during an error storm without exhausting system memory.
        ulong delta=expected^actual;
        if(options.Ram)
            for(ulong bits=delta;bits!=0;bits&=bits-1)
                Interlocked.Increment(ref changedBits[System.Numerics.BitOperations.TrailingZeroCount(bits)]);
        if (n>4096) return;
        errors.Enqueue($"#{n} t={clock.ElapsedMilliseconds}ms worker={worker+1} cycle={cycle} {pattern} " +
            $"{(options.Ram?"offset":"seed")}=0x{offset:X} expected=0x{expected:X16} actual=0x{actual:X16} xor=0x{delta:X16}");
        if (n==4096) errors.Enqueue("Log limit reached (4096). Counter remains active.");
    }

    internal void Stop(string why)
    {
        Interlocked.CompareExchange(ref reason,why,null);
        cancel.Cancel();
    }

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern nuint SetThreadAffinityMask(IntPtr thread,nuint mask);
    [DllImport("kernel32.dll")] static extern bool GetProcessAffinityMask(IntPtr process,out nuint allowed,out nuint system);
    static void Bind(int index)
    {
        if(!OperatingSystem.IsWindows() || Environment.ProcessorCount>64) return;
        if(!GetProcessAffinityMask(new IntPtr(-1),out var allowed,out _)) return;
        for(int i=0;i<64;i++)
        {
            nuint bit=(nuint)1<<i;
            if((allowed&bit)!=0 && index--==0)
            {
                SetThreadAffinityMask(GetCurrentThread(),bit);
                return;
            }
        }
    }

    void Worker(int index,nint ptr)
    {
        try
        {
            if(!options.Ram)
            {
                Bind(index);
                Thread.CurrentThread.Priority=ThreadPriority.AboveNormal;
            }
            else Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;
            if(options.Ram) RamStress.Run(this,index,ptr,bytes,options.Threads,options.Cycles);
            else if(options.Mode=="fft") CpuStress.Run(this,index);
            else CpuStress.Mixed(this,index);
        }
        catch(OperationCanceledException) when(Token.IsCancellationRequested) { }
        catch(Exception ex) { Debug.WriteLine(ex); Stop("failure"); }
    }

    void Publish(bool final)
    {
        long min=long.MaxValue;
        for(int i=0;i<positions.Length;i++) min=Math.Min(min,Volatile.Read(ref positions[i]));
        long step=Math.Max(0,min-1);
        double elapsed=clock.Elapsed.TotalSeconds;
        string status=final ? reason??"done" : "running";
        report(new { type="load-state", mode=options.Mode,status,elapsed, cycle=1+step/RamStress.Steps,
            pattern=options.Ram?RamStress.Name((int)(step%RamStress.Steps)):options.Mode,
            progress=options.Ram ? (final && reason==null?1:step/(double)(options.Cycles*RamStress.Steps)) :
                Math.Min(1,elapsed/options.Seconds), bytes, backend=CpuStress.Backend,
            speed=Interlocked.Read(ref work)/1e9/Math.Max(.001,elapsed), errors=Errors,
            last=Errors==0?null:errors.LastOrDefault(), final });
    }

    // Runs on a separate coordinator thread. No WebView or sensor UI thread
    // is required to stop work or to release the allocation.
    internal unsafe void Execute()
    {
        var workers=new List<Thread>(options.Threads);
        void* data=null;
        clock.Start();
        try
        {
            if(!options.Valid || (options.Ram && bytes<options.Threads*16L)) throw new ArgumentException();
            Token.ThrowIfCancellationRequested();
            if(guard() is string early) { Stop(early);return; }
            Token.ThrowIfCancellationRequested();
            if(options.Ram) data=NativeMemory.Alloc(checked((nuint)bytes));
            nint ptr=(nint)data;
            for(int i=0;i<options.Threads;i++)
            {
                Token.ThrowIfCancellationRequested();
                int index=i;
                var worker=new Thread(()=>Worker(index,ptr)){IsBackground=true,Name="Pulse "+options.Mode+" "+index};
                worker.Start();
                workers.Add(worker);
            }
            long next=0;
            while(!Token.IsCancellationRequested && workers.Any(t=>t.IsAlive))
            {
                if(guard() is string problem) { Stop(problem); break; }
                long now=clock.ElapsedMilliseconds;
                if(now>=options.Seconds*1000L) { Stop(options.Ram?"limit":"done");break; }
                if(now>=next) { Publish(false); next+=500; }
                Token.WaitHandle.WaitOne(50);
            }
        }
        catch(OperationCanceledException) when(Token.IsCancellationRequested) { }
        catch(OutOfMemoryException) { Stop("memory"); }
        catch(Exception ex) { Debug.WriteLine(ex); Stop("failure"); }
        finally
        {
            cancel.Cancel();
            foreach(var worker in workers) worker.Join();
            NativeMemory.Free(data);
            clock.Stop();
            Publish(true);
        }
    }
}
