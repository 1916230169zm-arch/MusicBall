using System.Numerics;
using static System.Math;
using V=System.Numerics.Vector3;

namespace MusicBall;

// A separate striker per MIDI note. Chords share a timestamp but never
// collapse into one ball. The displayed counter and audio use the same groups.
internal sealed class PitchDeck
{
    internal readonly record struct Key(V Top,float Width,float Depth,bool Black);
    internal readonly record struct Drop(int Id,int Voice,int Key,int Pitch,double At,double Hold,float Strength,float Radius);
    public readonly Route Plan;
    public readonly Key[] Keys;
    public readonly Drop[] Drops;
    public readonly int[] Offsets;
    public readonly bool Piano;
    public readonly double Approach;
    public readonly double Travel, Release;
    public readonly double[] SameAfter;
    public const float Step=21.6f;
    public const float MarbleRadius=6;
    public const double MinSpacing=.093;
    public readonly double ExitTime;
    const double FlightIn=2.70;
    readonly double[] stamps=[];
    readonly int[][] streams=[];
    readonly float[] lanes=[];
    readonly double gravity;

    public PitchDeck(Route plan,Settings cfg)
    {
        Plan=plan;Piano=cfg.Wide;
        Keys=Piano?Keyboard():Bells();
        gravity=3260*cfg.Speed*cfg.Speed;
        Travel=cfg.Speed;
        ExitTime=1.36;
        Approach=Piano?4.2/Travel:Sqrt(1740/gravity);
        Release=Piano?ExitTime/Travel:1.18;
        var all=new List<Drop>();
        Offsets=new int[plan.Count+1];
        int[] scale=[0,2,4,7,9,12,14,16,19,21,24,26];
        for(int g=0;g<plan.Count;g++)
        {
            Offsets[g]=all.Count;
            var leg=plan.Legs[g];
            var notes=plan.Chord(g);
            for(int j=0;j<Max(1,notes.Length);j++)
            {
                // Raw rhythm tracks have onsets but no pitches. Show a
                // deterministic scale there, without claiming transcription.
                int pitch=notes.IsEmpty?48+scale[(int)(((uint)cfg.Seed+(uint)g*2654435761u)%12)]:notes[j].Pitch;
                int midi=pitch;
                while(midi<21)midi+=12;
                while(midi>108)midi-=12;
                int key=Piano?midi-21:(pitch+12)%Keys.Length;
                float power=(float)(notes.IsEmpty?leg.Strength:notes[j].Velocity/127.0);
                double hold=notes.IsEmpty?.11:Clamp(notes[j].End-notes[j].Start,.06,1.1);
                all.Add(new(g,j,key,pitch,leg.End,hold,power,Piano?MarbleRadius:12f));
            }
        }
        Offsets[plan.Count]=all.Count;
        Drops=all.ToArray();
        SameAfter=[];
        if(Piano)
        {
            // The radius stays constant even in fast passages. Give every
            // key a disjoint channel through the entire fall AND rebound.
            // Ten 12.2 gaps and two 14.6 gaps span exactly seven naturals.
            // Each channel lands on the flat part of its actual keycap.
            lanes=new float[Keys.Length];
            double x=-549.4;
            for(int k=0;k<lanes.Length;k++)
            {
                if(k>0)x+=!Keys[k].Black && !Keys[k-1].Black?14.6:12.2;
                lanes[k]=(float)x;
            }
            SameAfter=new double[Drops.Length];
            stamps=new double[Drops.Length];
            Array.Fill(SameAfter,double.PositiveInfinity);
            var lists=Enumerable.Range(0,Keys.Length).Select(_=>new List<int>()).ToArray();
            for(int i=0;i<Drops.Length;i++)
            {
                var line=lists[Drops[i].Key];
                if(line.Count>0)
                {
                    int prev=line[^1];
                    double gap=Drops[i].At-Drops[prev].At;
                    // Unisons have just one visible point of contact. The
                    // note array and event offsets keep every sounding voice.
                    SameAfter[prev]=gap==0?0:Max(gap*Travel,MinSpacing);
                    stamps[i]=stamps[prev]+SameAfter[prev];
                    if(gap==0)line.RemoveAt(line.Count-1);
                }
                line.Add(i);
            }
            streams=lists.Select(x=>x.ToArray()).ToArray();
        }
    }

    // A single continuous clock for each key preserves ordering even when
    // two attacks are much closer together than one diameter of travel.
    public double Clock(int key,double time)
    {
        var list=streams[key];
        int a=0,b=list.Length;
        while(a<b)
        {
            int mid=(a+b)>>1;
            if(Drops[list[mid]].At<=time)a=mid+1;else b=mid;
        }
        if(a==0)return list.Length==0?0:(time-Drops[list[0]].At)*Travel;
        int j=list[a-1];
        double rate=a==list.Length?Travel:SameAfter[j]/(Drops[list[a]].At-Drops[j].At);
        return stamps[j]+(time-Drops[j].At)*rate;
    }

    public double Stamp(int index)=>stamps[index];

    public V PianoPosition(int k,double phase)
    {
        var key=Keys[k];
        float y=key.Top.Y+MarbleRadius;
        if(phase<=0)
        {
            double remaining=Min(1,-phase/FlightIn);
            double lead=Max(0,-phase-FlightIn)*(864*.85/FlightIn);
            return new(lanes[k],(float)(y+864*remaining*(1.15-.15*remaining)+lead),key.Top.Z);
        }
        // Push outwards first. The two ranks share a downstream arc only
        // after the ball has travelled beyond the front edge of the piano.
        const double reach=612;
        double z=key.Top.Z+phase*reach;
        double height=y+phase*((key.Black?125:94)-515*phase);
        if(key.Black && z>350)
        {
            double u=(z-315)/reach;
            double blend=Clamp((z-350)/124,0,1);
            height+=(MarbleRadius+u*(94-515*u)-height)*blend*blend*(3-2*blend);
        }
        // Deflect the whole stream gently beyond the lip, so it reads
        // as passing IN FRONT of the keybed. The entire row follows a
        // common curve, and rolls along the floor if still in frame.
        double drift=Clamp((z-476)/375,0,1);
        double shift=29*drift*drift*(3-2*drift);
        return new(lanes[k]+(float)shift,Max(-423+MarbleRadius,(float)height),(float)z);
    }

    static Key[] Keyboard()
    {
        var result=new Key[88];
        int whites=0;
        for(int p=21;p<=108;p++)
        {
            bool sharp=p%12 is 1 or 3 or 6 or 8 or 10;
            if(sharp)
            {
                float shift=p%12 is 1 or 6 ? -1.66f : p%12 is 3 or 10 ? 1.66f : 0;
                result[p-21]=new(new((whites-26)*Step+shift,15,260),12.6f,98,true);
            }
            else result[p-21]=new(new((whites++-25.5f)*Step,0,315),Step-.93f,156,false);
        }
        return result;
    }
    static Key[] Bells()
    {
        var keys=new Key[16];
        for(int i=0;i<keys.Length;i++)
        {
            int row=i/8;
            double x=(i%8-3.5)*74;
            double y=165-row*339+61*Cos(x*.011+row*.8);
            keys[i]=new(new((float)x,(float)y,177),43,43,false);
        }
        return keys;
    }

    public V Position(in Drop d,double time)
    {
        var key=Keys[d.Key];
        double age=time-d.At;
        if(Piano)
        {
            int index=Offsets[d.Id]+d.Voice;
            return PianoPosition(d.Key,Clock(d.Key,time)-stamps[index]);
        }
        // Pendants are struck on the viewer-facing rim. The incoming
        // marble approaches in depth; gravity pulls it down after rebound.
        double u=age/Approach;
        double depth=key.Top.Z+d.Radius;
        if(age<=0)
        {
            return new((float)(key.Top.X*(1-.36*u*u)),(float)(key.Top.Y+89*u-850*u*u),
                (float)(depth-u*196));
        }
        return new((float)(key.Top.X+age*86*Sin(d.Pitch)),
            (float)(key.Top.Y+age*(119-1500*age)),(float)(depth+age*290));
    }
    public double Contact(int group)
    {
        for(int i=Offsets[group];i<Offsets[group+1];i++)
        {
            ref readonly var d=ref Drops[i];
            var delta=Position(d,d.At)-Keys[d.Key].Top;
            var away=Position(d,d.At-.001)-Keys[d.Key].Top;
            float along=Piano?delta.Y:delta.Z;
            float previous=Piano?away.Y:away.Z;
            if(Abs(along-d.Radius)>.0001 || previous<=along || Abs(delta.X)>Keys[d.Key].Width*.5f ||
               Abs(Piano?delta.Z:delta.Y)>Keys[d.Key].Depth*.5f)return double.PositiveInfinity;
        }
        return Plan.Legs[group].End;
    }
}
