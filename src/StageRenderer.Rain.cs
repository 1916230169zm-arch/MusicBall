using SkiaSharp;
using static System.Math;
using Q=System.Numerics.Quaternion;
using V=System.Numerics.Vector3;

namespace MusicBall;

internal sealed partial class StageRenderer
{
    // Camera samples depend only on musical time. Look ahead over the next
    // phrase so the lens can widen before a chord spreads across the keyboard.
    readonly record struct Shot(double Pan,double Width,double Rate);
    readonly Dictionary<int,Shot> shots=[];
    Shot Measure(int frame)
    {
        if(shots.TryGetValue(frame,out var shot))return shot;
        var d=deck!;
        double time=frame*.25;
        int first=d.Offsets[Clamp(d.Plan.Segment(time-1.5),firstGroup,stopGroup)];
        int last=d.Offsets[Clamp(d.Plan.Segment(time+2.0),firstGroup,stopGroup)];
        double total=0,sum=0;
        float low=560,high=-560;
        for(int j=first;j<last;j++)
        {
            ref readonly var note=ref d.Drops[j];
            double dt=note.At-time-.25;
            double w=Max(0,1-dt*dt/3.0625);
            float x=d.Keys[note.Key].Top.X;
            total+=w*w; sum+=x*w*w;
            low=Min(low,x);high=Max(high,x);
        }
        double pan=Clamp((.57*sum/(total+.25)+.215*(low+high))*.86,-350,350);
        return shots[frame]=new(pan,Max(0,high-low),total/1.87);
    }
    static double Ramp(double v) {v=Clamp(v,0,1);return v*v*(3-2*v);}

    float roll;
    V StageCamera(double t,out V position,out float lens)
    {
        double phase=.001*(cfg.Seed%6283),x=0,tilt,bank,power,range,level=22;
        double secs=t-begin;
        if(cfg.PianoCamera is 2 or 3)
        {
            bool top=cfg.PianoCamera==2;
            tilt=top?56.5+1.8*Sin(.25*t+phase):26;
            bank=top?2.8*Sin(.28*t+phase):0;
            range=top?1890:1980;power=top?1.015:.99;
            level=top?18:6;
        }
        else
        {
            double width=0,rate=0,total=0;
            int middle=(int)Floor(t*4);
            for(int j=middle-5;j<=middle+6;j++)
            {
                double dt=j*.25-t;
                double weight=Max(0,1-dt*dt/2.25);
                weight*=weight;
                var next=Measure(j);
                x+=weight*next.Pan;width+=weight*next.Width;
                rate+=weight*next.Rate;total+=weight;
            }
            x/=total;width/=total;rate/=total;
            double busy=Max(Ramp((rate-12)/62),Ramp((width-465)/504));
            double sweep=Sin(.284*t+phase+1.26)+.165*Sin(.61*t+phase);
            double breathe=Cos(.456*t+phase);
            if(cfg.PianoCamera==1)
            {
                bank=18+4*Sin(t*.32+phase);
                if((cfg.Seed&1)==0)bank=-bank;
                tilt=34+6*Cos(.325*t+phase);
                power=2.14+.12*breathe;range=1240;level=30;
            }
            else
            {
                double opening=1-Ramp((secs-.55)/4.85);
                bank=(10*sweep+6*opening)*(1-.85*busy);
                tilt=32+4.6*Sin(.366*t+phase)+17*busy+6*opening;
                double close=Clamp(2.03-width*.00069,1.30,1.95);
                power=(close+.113*breathe+.68*opening)*(1-busy)+busy*1.015;
                range=1490+busy*410-245*opening;
                x*=1-busy;
                level=32-12*busy;
                if(letters.Count>0)
                {
                    // Keep the nameplate inside the opening shot.
                    x*=1-.73*opening;
                    power=Min(power,2.23);
                    level+=16*opening;
                }
            }
        }
        tilt*=PI/180;
        roll=(float)(bank*PI/180);
        V focus=new((float)x,(float)level,246);
        position=focus+new V(0,(float)Sin(tilt),(float)Cos(tilt))*(float)range;
        lens=(float)(range*power*cfg.Zoom);
        return focus;
    }

    // A trail occupies only the space left before the next strike on
    // the same key. Its length is determined once per note, not by a
    // per-frame collision filter, so beads never flicker or change size.
    int TrailCount=>cfg.Rain==0?0:cfg.Rain==2?11:4;
    double Spacing=>cfg.Rain==2?PitchDeck.MinSpacing:.117;
    double TrailLength=>TrailCount*Spacing;
    readonly double[] streamTime=new double[88];
    readonly bool[] sampledStream=new bool[88];

    void PianoDrop(int index,in PitchDeck.Drop note,double t)
    {
        var field=deck!;
        if(field.SameAfter[index]==0)return;
        int k=note.Key;
        if(!sampledStream[k])
        {
            streamTime[k]=field.Clock(k,t);
            sampledStream[k]=true;
        }
        double phase=streamTime[k]-field.Stamp(index);
        double spacing=Spacing;
        if(phase < -field.Approach*field.Travel || phase>field.ExitTime+TrailLength)return;
        double age=t-note.At;
        float energy=age<0?0f:(float)(Exp(-age*10)*note.Strength);
        V tint=VoiceColor(k);
        for(int bead=0;bead<=TrailCount;bead++)
        {
            double delay=bead*spacing;
            if(bead>0 && delay+PitchDeck.MinSpacing>field.SameAfter[index]+1e-8)break;
            double u=phase-delay;
            if(u < -field.Approach*field.Travel)break;
            if(u>field.ExitTime)continue;
            V at=field.PianoPosition(k,u);
            // Only the sounding striker touches the key. The train clears
            // the contact surface without vanishing or crossing the cap.
            if(bead!=0 && Abs(u)<.16)
                at.Y+=2.4f*(float)Ramp(1-Abs(u)/.16);
            SKPoint point=Project(at,out float zoom);
            float extent=PitchDeck.MarbleRadius*zoom+3;
            if(point.X < -extent || point.X>1280+extent ||
               point.Y < -extent || point.Y>720+extent)continue;
            float strength=bead==0?1f:.78f;
            Orb(at,PitchDeck.MarbleRadius,14,tint,Q.Identity,energy*strength,tint);
            // Piano bead highlights use accent.w for the reflected glint.
            objects[used-1]=objects[used-1] with {Light=new(tint,strength)};
        }
    }
    void FinishRain()=>Array.Clear(sampledStream);
}
