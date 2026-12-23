using SkiaSharp;
using System.Runtime.CompilerServices;
using static System.Math;

namespace MusicBall;

// A circular piano in instrument-local coordinates. The image and the audio
// stream share one immutable score of landings, including simultaneous notes.
internal sealed class OrbitStage : IDisposable
{
    const int Keys=72;
    const float Face=226, Radius=17.5f, Satellite=8;
    static readonly SKPoint Origin=new(0,0);
    static readonly SKPoint[] Direction=Enumerable.Range(0,Keys)
        .Select(i=>Polar(Tau*i/Keys,1)).ToArray();
    static readonly SKColor White=SKColors.White;
    static readonly SKColor[] Spectrum=Palette();
    static readonly ConditionalWeakTable<Route,Chart> Scores=new();
    static Chart For(Route route)=>Scores.GetValue(route,static r=>new Chart(r));
    static SKPoint Polar(double a,double r)=>new((float)(Cos(a)*r),(float)(Sin(a)*r));
    static SKPoint Point(int key,float r)=>Scale(Direction[key],r);
    static SKPoint Scale(SKPoint p,float s)=>new(p.X*s,p.Y*s);
    static SKPoint Between(SKPoint a,SKPoint b,double u)=>
        new((float)(a.X+(b.X-a.X)*u),(float)(a.Y+(b.Y-a.Y)*u));
    static SKColor Hex(uint v)=>new(v|0xff000000u);
    static SKColor Alpha(SKColor c,double a)=>c.WithAlpha((byte)Clamp(a*255,0,255));
    static SKColor Mix(SKColor a,SKColor b,double u)=>new(
        (byte)(a.Red+(b.Red-a.Red)*u),(byte)(a.Green+(b.Green-a.Green)*u),(byte)(a.Blue+(b.Blue-a.Blue)*u));
    static SKColor[] Palette()
    {
        uint[] prism=[0xa18bff,0xf076ff,0xff6898,0xffb166,0xffed87,0x70ffbf,0x4ff3ef,0x56bbff,0x7772ff,0xa18bff];
        return Enumerable.Range(0,Keys).Select(i=>Mix(Hex(prism[i/8]),Hex(prism[i/8+1]),(i%8)/8.0)).ToArray();
    }

    readonly record struct Strike(int Group,float Strength);
    readonly record struct Flight(SKPoint From,int Key,double Start,double End,float Size)
    {
        public SKPoint To=>Point(Key,Face-Size);
        public SKPoint At(double t)=>t>=End?To:t<=Start?From:Between(From,To,(t-Start)/(End-Start));
        public bool Touches()
        {
            // Sweep the ball against the finite tangent face. Consecutive
            // primary keys are distinct, so the segment approaches from inside.
            var a=From;var b=To;var n=Direction[Key];
            double start=(double)n.X*a.X+(double)n.Y*a.Y;
            double speed=n.X*((double)b.X-a.X)+n.Y*((double)b.Y-a.Y);
            if(speed<=0 || Start>End)return false;
            double u=(Face-Size-start)/speed;
            if(Abs(u-1)*speed>1e-4)return false;
            double x=a.X+(b.X-a.X)*u,y=a.Y+(b.Y-a.Y)*u;
            return Abs(x*n.Y-y*n.X)<=6.5;
        }
    }

    sealed class Chart
    {
        public readonly int[] First;
        public readonly Flight[] Notes;
        public readonly List<Strike>[] Presses=Enumerable.Range(0,Keys).Select(_=>new List<Strike>()).ToArray();
        public readonly double Lead;
        public Chart(Route plan)
        {
            First=new int[plan.Count+1];
            for(int i=0;i<plan.Count;i++)
                First[i+1]=First[i]+Max(1,plan.Chord(i).Length);
            Notes=new Flight[First[^1]];
            double rate=Clamp(plan.Velocity/520,.65,1.5);
            Lead=.36/Sqrt(rate);
            var random=new Random(plan.Seed);
            int key=random.Next(Keys),sign=random.Next(2)*2-1;
            int[] occupied=new int[Keys];
            for(int i=0;i<plan.Count;i++)
            {
                var chord=plan.Chord(i);
                int pitch=chord.IsEmpty?60:chord[0].Pitch;
                var leg=plan.Legs[i];
                double end=leg.End,dt=leg.End-leg.Start;
                // Choose a chord length proportional to the available flight
                // time. Keep fast trills local and let held notes cross the disc.
                if(i>0)
                {
                    double distance=dt*rate*(905+10*(pitch%12)+176*leg.Strength);
                    int slots=(int)Round(Keys/PI*Asin(Min(.975,distance/(2*(Face-Radius)))));
                    slots=Clamp(slots,1,30)+(slots>=10?random.Next(-3,4):0);
                    if(dt>.33 && random.Next(5)==0)sign=-sign;
                    key=(key+sign*slots+Keys)%Keys;
                }
                bool rest=i==0 || dt>Lead*2+.14;
                SKPoint from=rest?Origin:Notes[First[i-1]].To;
                for(int v=0;v<First[i+1]-First[i];v++)
                {
                    int slot=key;
                    if(v>0)
                    {
                        int delta=chord[v].Pitch-pitch;
                        slot=(key+delta*5+v*11+Keys*10)%Keys;
                        if(v<Keys)while(occupied[slot]==i+1)slot=(slot+1)%Keys;
                    }
                    occupied[slot]=i+1;
                    double start=v>0?end-.235/Sqrt(rate):rest?end-Lead:leg.Start;
                    Notes[First[i]+v]=new(v==0?from:Origin,slot,Max(0,start),end,v==0?Radius:Satellite);
                    double force=chord.IsEmpty?leg.Strength:chord[v].Velocity/127.0;
                    Presses[slot].Add(new(i,(float)Clamp(force,0,1)));
                }
            }
        }
        public Flight Main(int group)=>Notes[First[group]];
        public SKPoint Position(Route plan,double t,int next)
        {
            if(next<plan.Count && Main(next).Start<=t)return Main(next).At(t);
            if(next==0)return Origin;
            var previous=Main(next-1);
            double u=Clamp((t-previous.End)/Lead,0,1);
            return Scale(previous.To,(float)((1-u)*(1-u)));
        }
    }

    public static double Contact(Route plan,int group)
    {
        var score=For(plan);
        for(int j=score.First[group];j<score.First[group+1];j++)
            if(!score.Notes[j].Touches())return double.PositiveInfinity;
        return plan.Legs[group].End;
    }

    readonly Route route;
    readonly Chart chart;
    readonly Settings settings;
    readonly SKPaint ink=new(){IsAntialias=true,StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round};
    readonly SKShader glass;
    readonly SKShader rim;
    readonly SKShader bead;
    readonly SKShader keyShade;
    readonly SKShader[] radiance;
    readonly double phase;
    readonly SKPath flare=new();

    public OrbitStage(Route plan,Settings cfg)
    {
        route=plan;chart=For(plan);settings=cfg;
        phase=(uint)cfg.Seed*.73%Tau;
        glass=SKShader.CreateRadialGradient(new(-38,-61),366,
            [Hex(0x151d42).WithAlpha(206),Hex(0x090f26).WithAlpha(232),Hex(0x171934).WithAlpha(250),Hex(0x080c1d)],
            [0,.49f,.79f,1],SKShaderTileMode.Clamp);
        rim=SKShader.CreateSweepGradient(Origin,[..Spectrum,Spectrum[0]],null);
        bead=SKShader.CreateRadialGradient(new(-.33f,-.44f),1.46f,
            [White,Hex(0xf6feff),Hex(0x9bdeff),Hex(0x91a4f6),White],
            [0,.32f,.59f,.79f,1],SKShaderTileMode.Clamp);
        keyShade=SKShader.CreateLinearGradient(new(Face,0),new(Face+46,0),
            [Hex(0x8896bd),Hex(0x566788),Hex(0x343e65),Hex(0x181e38)],
            [0,.12f,.67f,1],SKShaderTileMode.Clamp);
        radiance=Spectrum.Select(c=>SKShader.CreateRadialGradient(Origin,1,
            [Mix(c,White,.23),Alpha(c,.62),Alpha(c,.16),Alpha(c,0)],
            [0,.2f,.57f,1],SKShaderTileMode.Clamp)).ToArray();
        for(int i=0;i<8;i++)
        {
            var p=Polar(i*PI/4,i%2==0?1:.21);
            if(i==0)flare.MoveTo(p);else flare.LineTo(p);
        }
        flare.Close();
    }

    void Fill(SKColor color)
    {
        ink.Style=SKPaintStyle.Fill;ink.Color=color;
    }
    void Stroke(SKColor color,float width)
    {
        ink.Style=SKPaintStyle.Stroke;ink.StrokeWidth=width;ink.Color=color;
    }
    void Ring(SKCanvas c,float r,SKColor color,float width)
    {
        Stroke(color,width);c.DrawCircle(Origin,r,ink);
    }
    void Halo(SKCanvas c,SKPoint p,int key,float r,double alpha)
    {
        if(alpha<.005 || r<=0)return;
        c.Save();c.Translate(p.X,p.Y);c.Scale(r);
        Fill(Alpha(White,alpha));
        ink.Shader=radiance[key];
        c.DrawCircle(Origin,1,ink);
        ink.Shader=null;
        c.Restore();
    }
    void Spark(SKCanvas c,SKPoint p,float size,double a,double opacity,SKColor color)
    {
        c.Save();c.Translate(p.X,p.Y);c.RotateRadians((float)a);c.Scale(size);
        Fill(Alpha(color,opacity));c.DrawPath(flare,ink);c.Restore();
    }
    void Pearl(SKCanvas c,SKPoint p,float radius,int k,double light)
    {
        Halo(c,p,k,radius*4,.75*light);
        c.Save();c.Translate(p.X,p.Y);c.Scale(radius);
        Fill(Alpha(White,light));ink.Shader=bead;c.DrawCircle(Origin,1,ink);ink.Shader=null;
        Fill(Alpha(Spectrum[k],.28*light));c.DrawCircle(Origin,1,ink);
        Fill(Alpha(White,light));c.DrawCircle(-.24f,-.33f,.46f,ink);
        Ring(c,.965f,Alpha(White,.83*light),.07f);
        c.Restore();
    }
    void Planetarium(SKCanvas c,double t,double flow)
    {
        // Two counter-rotating satellites on inclined elliptical orbits.
        for(int i=0;i<2;i++)
        {
            int k=i==0?54:12;
            var col=Spectrum[k];
            c.Save();c.RotateDegrees(i==0?-24:27);
            float w=i==0?241:212,h=i==0?485:426;
            double a=phase+(i==0?1:-1)*flow*.36+i*1.7;
            Stroke(new(10,19,46,111),3.5f);
            c.DrawOval(0,0,w,h,ink);
            Stroke(Alpha(Mix(col,White,.34),.79),1.45f);
            c.DrawOval(0,0,w,h,ink);
            for(int d=1;d<=21;d++)
            {
                double u=a-(i==0?1:-1)*d*.025;
                Fill(Alpha(col,(1-d/22.0)*.74));
                c.DrawCircle((float)Cos(u)*w,(float)Sin(u)*h,2.2f-d*.068f,ink);
            }
            Pearl(c,new((float)Cos(a)*w,(float)Sin(a)*h),i==0?8:6,k,.98);
            c.Restore();
        }
        for(int i=0;i<64;i++)
        {
            double a=i*2.4+phase+flow*.008;
            var p=Polar(a,302+(i*107)%242);
            if(Abs(p.X)>349)continue;
            var twinkle=.5+.5*Sin(i*2.39+t*1.7);
            if(i%11==0)Spark(c,p,(float)(4+twinkle*5),a,.5+.49*twinkle,White);
            else
            {
                Fill(Alpha(White,.22+twinkle*.57));
                c.DrawCircle(p,1+(i%4)*.29f,ink);
            }
        }
    }
    void Dial(SKCanvas c,double t,double flow,float pulse)
    {
        Halo(c,new(0,-178),54,252,.21+pulse*.07);
        Halo(c,new(0,182),12,267,.25+pulse*.07);
        Fill(White);ink.Shader=glass;c.DrawCircle(Origin,282,ink);ink.Shader=null;
        Ring(c,282,Hex(0x090d21),6);
        Ring(c,278,Hex(0x526685),1.2f);
        Ring(c,223,Hex(0x7b8fad),1.2f);
        Ring(c,217,Hex(0x9dcff9).WithAlpha(69),1);
        Ring(c,204,Hex(0x7189cb).WithAlpha(31),.9f);
        c.Save();c.RotateRadians((float)(flow*.093));
        ink.Shader=rim;
        Ring(c,283,Alpha(White,.46),4);
        Ring(c,284,Alpha(White,.95),1);
        Ring(c,273,Alpha(White,.55),2);
        Ring(c,211,Alpha(White,.34),1.4f);
        ink.Shader=null;
        for(int i=0;i<Keys;i++)
        {
            float r=291+(i%6==0?10:i%3==0?5:2);
            var color=Mix(Spectrum[i],White,.48);
            Stroke(Alpha(color,i%6==0?.94:.52),i%6==0?2.5f:1.15f);
            c.DrawLine(Point(i,291),Point(i,r),ink);
            if(i%18==0)Spark(c,Point(i,307),5,0,.93,White);
        }
        c.Restore();
        c.Save();c.RotateRadians((float)(phase-flow*.17));
        for(int i=0;i<4;i++)
        {
            float r=312+(i%2)*5;
            var rect=new SKRect(-r,-r,r,r);
            Stroke(Alpha(Spectrum[i*18],.73),1.55f);
            c.DrawArc(rect,i*90,43+16*pulse,false,ink);
            var p=Point(i*18,r);
            Halo(c,p,i*18,18,.68);
            Fill(White);c.DrawCircle(p,2.8f,ink);
        }
        c.Restore();
        // A faint spiral of stardust behind the trajectories.
        for(int j=0;j<103;j++)
        {
            double a=phase+flow*.071+j*2.4;
            var p=Polar(a,Sqrt(j/103.0)*198);
            double blink=.5+.5*Sin(t*1.97+j*2.31);
            Fill(Alpha(Hex(0xa0dafa),.18+.34*blink));
            c.DrawCircle(p,.62f+(j%3)*.37f,ink);
        }
    }

    void DrawKey(SKCanvas c,int index,double time)
    {
        var list=chart.Presses[index];
        int lo=0,hi=list.Count;
        while(lo<hi)
        {
            int mid=(lo+hi)/2;
            if(route.Legs[list[mid].Group].End<=time)lo=mid+1;else hi=mid;
        }
        var last=lo>0?list[lo-1]:default;
        double age=lo>0?time-route.Legs[last.Group].End:double.PositiveInfinity;
        float strength=last.Strength;
        double pre=0;
        if(settings.EarlyColor && lo<list.Count)
            pre=Max(0,1-(route.Legs[list[lo].Group].End-time)/.18)*.63;
        bool black=index%12 is 1 or 3 or 6 or 8 or 10;
        double light=Max(pre,Exp(-age*1.03)*(.61+.55*strength));
        float kick=age<.19?(float)(Sin(age/.19*PI)*(4+10*strength)):0;
        float length=(black?30:42)+kick;
        float half=black?6.65f:7.35f;
        var color=Spectrum[index];
        c.Save();c.RotateDegrees(index*(360f/Keys));
        if(light>.015)Halo(c,new(Face+9,0),index,74,.53*light);
        Fill(Hex(0x060a18));c.DrawRoundRect(Face-1,-half-1,length+3,half*2+2,3,3,ink);
        Fill(White);ink.Shader=keyShade;
        c.DrawRoundRect(Face,-half,length,half*2,3.2f,3.2f,ink);ink.Shader=null;
        if(black)
        {
            Fill(new(5,11,27,168));
            c.DrawRoundRect(Face,-half,length,half*2,3.2f,3.2f,ink);
        }
        if(light>.004)
        {
            Fill(Alpha(color,Min(1,light*1.34)));
            c.DrawRoundRect(Face,-half,length,half*2,3.2f,3.2f,ink);
            Fill(Alpha(White,.17*light+.65*Exp(-age*15)));
            c.DrawRoundRect(Face,-half,length*.91f,half*2,3.2f,3.2f,ink);
        }
        Fill(Alpha(White,(black?.24:.48)+light*.42));
        c.DrawRoundRect(Face+1,-half+1,2.2f,half*2-2,1,1,ink);
        Fill(Alpha(White,.21+.2*light));
        c.DrawRoundRect(Face+4,-half+1,length-7,1.3f,.6f,.6f,ink);
        c.Restore();
    }
    void Resonance(SKCanvas c,int slot,double age,float power,bool primary)
    {
        double u=age/.61;
        if(u<0 || u>=1)return;
        var color=Spectrum[slot];
        double fade=(1-u)*(1-u)*(.53+.47*power);
        float r=(float)(11+(1-Pow(1-u,2))*(64+power*64));
        var at=Point(slot,Face);
        Halo(c,at,slot,(primary?109:84)*(1-(float)u*.26f),fade*.71);
        RingAt(c,at,r,Alpha(color,.87*fade),1.6f);
        if(primary)
        {
            RingAt(c,at,r*.75f,Alpha(White,.55*fade),1);
            Spark(c,at,(float)(24*fade),u*1.38,fade,White);
            Ring(c,285+r*.37f,Alpha(color,.29*fade),1.2f);
        }
        var a=slot*Tau/Keys;
        int pieces=primary?18:7;
        for(int i=0;i<pieces;i++)
        {
            double angle=a+Sin(i*12.6+slot*3.7)*.34+(i*2.4%3.36)-1.68;
            double d=((i*43+slot*11)%73+41)*(1-Pow(1-u,3))*(1+power*.52);
            var p=at+Polar(angle,d);
            if(i%5==0)Spark(c,p,(float)(fade*5.8+1.5),a+u*3,fade,Mix(color,White,.66));
            else
            {
                Stroke(Alpha(i%3==0?White:color,fade),i%2==0?2.5f:1.4f);
                c.DrawLine(p,p+Polar(angle,(i%4+1)*2*fade),ink);
            }
        }
    }
    void RingAt(SKCanvas c,SKPoint p,float r,SKColor color,float width)
    {
        Stroke(color,width);c.DrawCircle(p,r,ink);
    }

    void Voices(SKCanvas c,double time,int current)
    {
        // Limit cosmetic work per video frame on very dense piano rolls;
        // the contact stream always validates every note in every voice.
        int budget=72;
        for(int i=current-1;i>=0 && budget>0;i--)
        {
            double age=time-route.Legs[i].End;
            if(age>=.61)break;
            for(int j=chart.First[i];j<chart.First[i+1] && budget>0;j++,budget--)
            {
                int key=chart.Notes[j].Key;
                float power=(float)route.Legs[i].Strength;
                if(j==chart.First[i] || age<.4)
                    Resonance(c,key,age,power,j==chart.First[i]);
                if(j>chart.First[i] && age<.195)
                {
                    double u=age/.195;
                    var p=Scale(chart.Notes[j].To,(float)(1-.79*u));
                    Pearl(c,p,Satellite*(float)(1-u),key,1-u);
                }
            }
        }
        int remaining=72;
        for(int i=current;i<route.Count && i<current+90 && remaining>0;i++)
        {
            if(route.Legs[i].End-time>.31)break;
            for(int j=chart.First[i]+1;j<chart.First[i+1] && remaining>0;j++,remaining--)
            {
                var flight=chart.Notes[j];
                if(time<=flight.Start)continue;
                double show=Min(1,(time-flight.Start)*18);
                var point=flight.At(time);
                var color=Spectrum[flight.Key];
                Stroke(Alpha(color,.37*show),3);
                c.DrawLine(flight.At(time-.052),point,ink);
                Stroke(Alpha(White,.81*show),1.5f);
                c.DrawLine(flight.At(time-.036),point,ink);
                Pearl(c,point,Satellite,flight.Key,show);
            }
        }
    }

    void Comet(SKCanvas c,double time,int current,double flow)
    {
        int slot=current>0?chart.Main(current-1).Key:(int)(flow*12)%Keys;
        var head=chart.Position(route,time,current);
        var point=head;
        double trail=.34/Clamp(route.Velocity/520,.65,1.5);
        int leg=current,bends=0;
        // Sample backwards on the score and explicitly include each bend.
        // No accumulated pixels or timer history are involved in a seek.
        for(int i=1;i<=42;i++)
        {
            double at=time-i*trail/42;
            if(at<=0)break;
            float v=1-i/43f;
            int k=(slot+i/2)%Keys;
            var color=Spectrum[k];
            while(leg>0 && route.Legs[leg-1].End>at)
            {
                // On an extremely dense roll, only the newest visible
                // corners belong to the tail. Keep seek and redraw bounded.
                if(++bends>18)break;
                var bend=chart.Main(--leg).To;
                Ribbon(c,point,bend,color,v);point=bend;
            }
            if(bends>18)break;
            var p=chart.Position(route,at,leg);
            if(p==point)continue;
            Ribbon(c,point,p,color,v);
            if(i%4==0)
            {
                var dir=p-point;float speed=dir.Length;
                if(speed>1)
                {
                    var d=new SKPoint(-dir.Y/speed,dir.X/speed);
                    var offset=p+Scale(d,(float)(Sin(flow*9+i*.47)*(14+7*v)));
                    Fill(Alpha(color,.86*v));
                    c.DrawCircle(offset,v*3.8f,ink);
                }
            }
            point=p;
        }
        Halo(c,head,slot,85,.59);
        Pearl(c,head,Radius,slot,1);
        Spark(c,head+new SKPoint(-5,-7),8,flow*.84,.98,White);
    }
    void Ribbon(SKCanvas c,SKPoint a,SKPoint b,SKColor color,float v)
    {
        Stroke(Alpha(color,.13*v),40*v+1);c.DrawLine(a,b,ink);
        Stroke(Alpha(color,.35*v),21*v+1);c.DrawLine(a,b,ink);
        Stroke(Alpha(color,.93*v),11*v+.4f);c.DrawLine(a,b,ink);
        Stroke(Alpha(White,.85*v*v),4*v+.4f);c.DrawLine(a,b,ink);
    }
    public void Draw(SKCanvas g,double time,BallPainter? avatar=null,double intro=0)
    {
        time=Clamp(time,0,route.Duration);
        int current=route.Segment(time);
        double flow=time*route.Velocity/520;
        float pulse=current>0?(float)(Exp(-(time-route.Legs[current-1].End)*6)*route.Legs[current-1].Strength):0;
        g.Save();g.Translate(360,640);
        Planetarium(g,time,flow);
        Dial(g,time,flow,pulse);
        for(int i=0;i<Keys;i++)DrawKey(g,i,time);
        Voices(g,time,current);
        Comet(g,time,current,flow);
        avatar?.Draw(g,chart.Position(route,time,current),Radius,time-intro,
            current>0?time-route.Legs[current-1].End:99);
        g.Restore();
    }
    public void Dispose()
    {
        ink.Dispose();glass.Dispose();rim.Dispose();bead.Dispose();keyShade.Dispose();
        foreach(var shader in radiance)shader.Dispose();
        flare.Dispose();
    }
}
