using System.Runtime.InteropServices;
using NAudio.Wave;

namespace MusicBall;

// A pad's plane is its inner face, not its center. Both the drawing and
// the collision solver refer to the same surface and the same ball radius.
public readonly record struct Reflector(bool Vertical, int Normal, double Face, double Tangent, float Thickness,float HalfLength=23)
{
    public double X => Vertical ? Face + Normal*Thickness*.5 : Tangent;
    public double Y => Vertical ? Tangent : Face + Normal*Thickness*.5;
    internal static Reflector Place(Leg leg,bool star)
    {
        bool v=leg.ReflectX==1;
        int normal=v?leg.Dx:leg.Dy;
        double plane=(v?leg.X2:leg.Y2)+normal*Scene.R;
        return new(v,normal,plane,v?leg.Y2:leg.X2,star?7:9);
    }

    // Swept circle versus one-sided pad. The next pad is armed only by
    // rebounding from this one. Other parts of the trail are scenery.
    internal double Contact(Leg flight)
    {
        double speed=(Vertical?flight.Dx:flight.Dy)*Normal*flight.Velocity;
        if(speed<=0) return double.PositiveInfinity;
        double gap=(Face-(Vertical?flight.X:flight.Y))*Normal-Scene.R;
        if(gap < -1e-6) return double.PositiveInfinity;
        double travel=Math.Max(0,gap)/speed;
        double across=Vertical?flight.Y+flight.Dy*flight.Velocity*travel:
                               flight.X+flight.Dx*flight.Velocity*travel;
        if(Math.Abs(across-Tangent)>HalfLength+1e-6 || flight.Start+travel>flight.End+1e-8)
            return double.PositiveInfinity;
        // Use the exact endpoint after confirming geometric contact. This
        // avoids sample rounding differences on long, large-coordinate paths.
        return Math.Abs(flight.End-flight.Start-travel)<1e-8 ? flight.End : flight.Start+travel;
    }
}

// Simulation and sound share one sample clock. No timer, rendered music file,
// MIDI note-on schedule or UI thread callback can start a synthesizer voice.
public sealed class ImpactStream : IWaveProvider
{
    public WaveFormat WaveFormat {get;}=new(Track.Rate,16,2);
    Route route;
    Route? replacement;
    readonly Synth mixer;
    readonly double from,until;
    int cursor, index;
    int nextSample;
    public int Length {get;}
    public int Strikes {get;private set;}
    public int Confirmed=>Volatile.Read(ref confirmed);
    int confirmed;
    // Camera/path/velocity edits preserve the strike order and time base.
    // Adopt them between blocks, keeping currently ringing voices intact.
    internal void Replan(Route updated)=>Volatile.Write(ref replacement,updated);
    public ImpactStream(Route plan,Synth prepared,double start,double end)
    {
        if(!plan.Scored || end<=start || start<0) throw new ArgumentException("请选择有音符的有效播放区间。");
        route=plan;from=start;until=end;
        mixer=prepared.Fork();
        Length=Math.Max(1,(int)Math.Ceiling((end-start)*Track.Rate-1e-7));
        index=confirmed=plan.Segment(Math.BitDecrement(start));
        Arm();
    }
    void Arm()
    {
        nextSample=int.MaxValue;
        if(index==route.Count) return;
        double contact=route.Contact(index);
        if(contact>=until || contact<from) return;
        nextSample=(int)Math.Ceiling((contact-from)*Track.Rate-1e-7);
    }
    void Contact()
    {
        foreach(var n in route.Chord(index))
        {
            mixer.Strike(n);
            Strikes++;
        }
        Volatile.Write(ref confirmed,++index);
        Arm();
    }
    public int Read(byte[] buffer,int offset,int count)
    {
        if(Interlocked.Exchange(ref replacement,null) is { } pending && pending.Count==route.Count)
        {
            route=pending;
            Arm();
        }
        int limit=Math.Min(Length,cursor+count/4);
        int total=limit-cursor;
        if(total<=0) return 0;
        var pcm=MemoryMarshal.Cast<byte,short>(buffer.AsSpan(offset,total*4));
        while(cursor<limit)
        {
            while(nextSample<=cursor) Contact();
            int stop=Math.Min(nextSample,limit);
            int size=(stop-cursor)*2;
            mixer.Read(pcm[..size]);
            pcm=pcm[size..];
            cursor=stop;
        }
        // A cut can land after a hit but before the next sample. Confirm the
        // contact without playing it early or adding audio beyond the cut.
        if(cursor==Length) while(nextSample<=cursor) Contact();
        // Avoid a hard cut if the selection ends in a ringing chord.
        int fade=Math.Min(220,Length/6),left=Length-cursor;
        if(fade>0 && left<fade)
        {
            var tail=MemoryMarshal.Cast<byte,short>(buffer.AsSpan(offset,total*4));
            for(int j=1;j<=Math.Min(total,fade-left);j++)
            {
                double level=(left+j-1)/(double)fade;
                tail[^(j*2)]=(short)(tail[^(j*2)]*level);
                tail[^(j*2-1)]=(short)(tail[^(j*2-1)]*level);
            }
        }
        return total*4;
    }
    internal void WriteWav(string path,Action<double> report,CancellationToken ct)
    {
        using var output=new WaveFileWriter(path,WaveFormat);
        var block=new byte[16384];
        int last=0;
        while(cursor<Length)
        {
            ct.ThrowIfCancellationRequested();
            int read=Read(block,0,block.Length);
            output.Write(block,0,read);
            int percent=(int)(cursor*100L/Length);
            if(percent!=last){last=percent;report(percent/100.0);}
        }
    }
}
