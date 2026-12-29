using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Pulse;

// Independent workloads, not implementations of the commercial tools.
internal static class CpuStress
{
    internal static string Backend => Avx2.IsSupported && Avx.IsSupported
        ? Fma.IsSupported ? "AVX2 + FMA" : "AVX2" : "Vector<T>";

    // Batched 2x2 complex rotations. A 64 KiB working set per worker stays
    // cache resident. Normalized rotations keep the operands finite.
    static void Rotate(Span<double> a, double c, double s)
    {
        int half = a.Length/2;
        if (Avx2.IsSupported && Avx.IsSupported)
        {
            var cos = Vector256.Create(c);
            var sin = Vector256.Create(s);
            ref double first = ref a[0];
            for (int i=0; i<half; i+=4)
            {
                var x = Vector256.LoadUnsafe(ref first,(nuint)i);
                var y = Vector256.LoadUnsafe(ref first,(nuint)(i+half));
                var xs = Avx.Multiply(x,sin);
                var ys = Avx.Multiply(y,sin);
                var u = Fma.IsSupported ? Fma.MultiplySubtract(x,cos,ys) : Avx.Subtract(Avx.Multiply(x,cos),ys);
                var v = Fma.IsSupported ? Fma.MultiplyAdd(y,cos,xs) : Avx.Add(Avx.Multiply(y,cos),xs);
                u.StoreUnsafe(ref first,(nuint)i);
                v.StoreUnsafe(ref first,(nuint)(i+half));
            }
        }
        else
        {
            for (int i=0; i<half; i+=Vector<double>.Count)
            {
                var x = new Vector<double>(a[i..]);
                var y = new Vector<double>(a[(i+half)..]);
                (x*c - y*s).CopyTo(a[i..]);
                (y*c + x*s).CopyTo(a[(i+half)..]);
            }
        }
    }

    // An actual radix-2 FFT. Separate real/imaginary planes share the cache
    // buffer with the matrix kernel. Twiddle factors are recomputed each pass.
    static void Fft(Span<double> a)
    {
        int n = a.Length/2;
        for (int i=1,j=0; i<n; i++)
        {
            int bit = n>>1;
            for (; (j&bit)!=0; bit>>=1) j^=bit;
            j ^= bit;
            if (i>=j) continue;
            (a[i],a[j])=(a[j],a[i]);
            (a[n+i],a[n+j])=(a[n+j],a[n+i]);
        }
        for (int m=1; m<n; m*=2)
            for (int k=0; k<m; k++)
            {
                var (sin,cos) = Math.SinCos(-Math.PI*k/m);
                for (int i=k; i<n; i+=2*m)
                {
                    int j=i+m;
                    double re=a[j]*cos-a[n+j]*sin, im=a[j]*sin+a[n+j]*cos;
                    a[j]=a[i]-re; a[n+j]=a[n+i]-im;
                    a[i]+=re; a[n+i]+=im;
                }
            }
    }

    internal static void Run(NativeStress job, int worker)
    {
        var a = new double[8192];
        for (int i=0;i<a.Length;i++) a[i]=Math.Sin((worker+1)*.01+i);
        long cycle=0, rest=Environment.TickCount64;
        while (!job.Token.IsCancellationRequested)
        {
            // Even on a fully occupied CPU, let normal-priority sensor/UI
            // threads and cancellation run on every Windows processor.
            if (Environment.TickCount64-rest>=24) { Thread.Sleep(1);rest=Environment.TickCount64; }
            job.Progress(worker,++cycle,0);
            for (int j=0;j<64;j++)
            {
                job.Token.ThrowIfCancellationRequested();
                var (sin,cos)=Math.SinCos((cycle+j)*.001);
                Rotate(a,cos,sin);
            }
            Fft(a);
            for(int i=0;i<a.Length;i++) a[i]*=1.0/64;
            if (!double.IsFinite(a[0])) throw new ArithmeticException();
            // Count vector FLOPs, butterflies and normalization only.
            job.Add(64L*4096*6 + 12*2048*10 + a.Length);
        }
    }

    static uint Step(uint x) => (x&1)==0 ? (x>>1)^0x9E3779B9u : unchecked(1664525u*x+1013904223u);

    // Independent scalar oracle for 32 rounds of integer branches and exact
    // floating-point vector multiply/adds. Inputs vary between iterations.
    static ulong Oracle(uint seed)
    {
        uint result=0;
        for (uint lane=0;lane<8;lane++)
        {
            uint x=seed+lane;
            for(int i=0;i<32;i++) x=Step(x);
            result=unchecked(result*16777619u^x);
        }
        return ((ulong)result<<32) | (seed+32*3);
    }

    static ulong MixedBatch(uint seed)
    {
        Span<uint> lanes=stackalloc uint[8];
        if (Avx2.IsSupported && Avx.IsSupported)
        {
            var x=Avx2.Add(Vector256.Create(seed),Vector256.Create(0u,1,2,3,4,5,6,7));
            var fp=Vector256.Create((double)seed);
            for (int j=0;j<32;j++)
            {
                var even=Avx2.Xor(Avx2.ShiftRightLogical(x,1),Vector256.Create(0x9E3779B9u));
                var odd=Avx2.Add(Avx2.MultiplyLow(x,Vector256.Create(1664525u)),Vector256.Create(1013904223u));
                var mask=Avx2.CompareEqual(Avx2.And(x,Vector256.Create(1u)),Vector256<uint>.Zero);
                x=Avx2.Or(Avx2.And(mask,even),Avx2.AndNot(mask,odd));
                fp=Avx.Add(Avx.Multiply(fp,Vector256.Create(-1d)),Vector256.Create(-3d));
                fp=Avx.Multiply(fp,Vector256.Create(-1d));
            }
            x.CopyTo(lanes);
            for(int i=0;i<4;i++) if(fp.GetElement(i)!=seed+96) return ulong.MaxValue;
        }
        else
        {
            var fp=new Vector<double>(seed);
            for(int k=0;k<8;k++) lanes[k]=seed+(uint)k;
            for(int j=0;j<32;j++)
            {
                for(int k=0;k<8;k++) lanes[k]=Step(lanes[k]);
                fp=(fp*(-1d)-new Vector<double>(3))*(-1d);
            }
            if (!Vector.EqualsAll(fp,new Vector<double>(seed+96))) return ulong.MaxValue;
        }
        uint result=0;
        foreach(uint lane in lanes) result=unchecked(result*16777619u^lane);
        return ((ulong)result<<32)|(seed+96);
    }

    internal static void Mixed(NativeStress job,int worker)
    {
        var reference=new ulong[4096];
        for(uint i=0;i<reference.Length;i++) reference[i]=Oracle(i);
        long cycle=0, rest=Environment.TickCount64;
        uint state=(uint)worker+1;
        while(!job.Token.IsCancellationRequested)
        {
            // Even on a fully occupied CPU, let normal-priority sensor/UI
            // threads and cancellation run on every Windows processor.
            if (Environment.TickCount64-rest>=24) { Thread.Sleep(1);rest=Environment.TickCount64; }
            job.Progress(worker,++cycle,0);
            for(int i=0;i<4096;i++)
            {
                if ((i&127)==0) job.Token.ThrowIfCancellationRequested();
                state=Step(state);
                uint seed=(state+(uint)i)&4095;
                ulong actual=MixedBatch(seed);
                if (actual!=reference[seed]) job.Mismatch(worker,cycle,"mixed",seed,reference[seed],actual);
            }
            job.Add(4096L*32*3*(Avx2.IsSupported ? 4 : Vector<double>.Count));
        }
    }
}
