namespace Pulse;

internal static unsafe class RamStress
{
    internal const int Steps=132;
    const ulong Seed=0x2545F4914F6CDD1D;
    const int Chunk=8192;

    internal static string Name(int step) => step switch {
        <64=>"ones", <128=>"zeros", 128 or 129=>"checker",130=>"random",_=>"copy" };

    static ulong Next(ref ulong state)
    {
        state ^= state<<13;
        state ^= state>>7;
        return state ^= state<<17;
    }

    internal static void Run(NativeStress job,int id,nint buffer,long bytes,int threads,int cycles, Action<int>? beforeVerify=null)
    {
        // Split in pairs of words so both halves always have the same size.
        long pairs=bytes/16;
        long start=pairs*id/threads, half=pairs*(id+1)/threads-start;
        ulong* p=(ulong*)buffer+start*2;
        for(int cycle=1;cycle<=cycles;cycle++)
        {
            for(int step=0;step<Steps;step++)
            {
                job.Progress(id,cycle,step);
                bool copy=step==131, random=step>=130;
                ulong word=step switch {
                    <64=>1UL<<step, <128=>~(1UL<<(step-64)), 128=>0x5555555555555555UL,
                    129=>0xAAAAAAAAAAAAAAAAUL, _=>0 };
                ulong seed=Seed^(ulong)start^((ulong)cycle<<32)^(uint)step;
                ulong state=seed;
                long length=copy?half:half*2;
                for(long i=0;i<length;)
                {
                    job.Token.ThrowIfCancellationRequested();
                    long size=Math.Min(Chunk,length-i); long end=i+size;
                    for(;i<end;i++) p[i]=random?Next(ref state):word;
                    job.Add(size*8);
                }
                if(copy)
                {
                    for(long i=0;i<half;i+=Chunk)
                    {
                        job.Token.ThrowIfCancellationRequested();
                        long size=Math.Min(Chunk,half-i)*8;
                        Buffer.MemoryCopy(p+i,p+half+i,size,size);
                        job.Add(size*2);
                    }
                    Thread.Sleep(5);
                }
                beforeVerify?.Invoke(step);
                Thread.MemoryBarrier();
                for(int part=0;part<(copy?2:1);part++)
                {
                    state=seed;
                    long offset=part*length;
                    for(long i=0;i<length;)
                    {
                        job.Token.ThrowIfCancellationRequested();
                        long size=Math.Min(Chunk,length-i);
                        long end=i+size;
                        for(;i<end;i++)
                        {
                            ulong expected=random?Next(ref state):word;
                            ulong actual=Volatile.Read(ref p[offset+i]);
                            if(expected!=actual) job.Mismatch(id,cycle,Name(step),(2*start+offset+i)*8,expected,actual);
                        }
                        job.Add(size*8);
                    }
                }
            }
        }
    }
}
