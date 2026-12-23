using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;
using static System.Math;
using V=System.Numerics.Vector3;
using Q=System.Numerics.Quaternion;

namespace MusicBall;

// All geometry is evaluated at the requested song time. No animation state
// survives a seek. Both the WPF preview and the encoder call this same path.
internal sealed partial class StageRenderer
{
    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Mesh(Vector4 Center,Vector4 Size,Q Rotation,Vector4 Tint,Vector4 Light);
    Mesh[] objects=new Mesh[4096];
    Landing[] endings=[];
    double cut,begin,focusOnBed;
    public double Finish {get;private set;}
    readonly Vector4[] camera=new Vector4[4];
    readonly StagePath path;
    readonly PitchDeck? deck;
    readonly Settings cfg;
    readonly string[]? words;
    readonly List<Key3> titles=[];
    int used;
    double altitude;
    V eye,right,up,forward;
    float focal;
    readonly (SKPoint Pos,float Radius,double Hit,int Lane)[] faces=new (SKPoint,float,double,int)[2];
    int faceCount;
    const int Paint=0,Wood=1,Steel=2,Black=3,Glass=4,Band=5,Lamp=6,Rose=7,Wall=8,Tube=9;
    static readonly V chrome=new(.86f,.88f,.95f),steel=new(.32f,.34f,.39f);
    static readonly V pink=new(1,.04f,.93f),green=new(.25f,1,.055f);
    static readonly uint[] candy=[0xffcedb,0xffedac,0xabfff1,0xd8baff,0xa4ddff,0xffabc1,0xcff39e];

    // Share one serialized device across live parameter changes. A locked
    // render includes the readback, so exporting cannot invalidate a frame.
    static class Device
    {
        static readonly object gate=new();
        static IntPtr device;
        static Device()
        {
            NativeLibrary.SetDllImportResolver(typeof(Device).Assembly,(name,_,_)=>name=="BallStage"?
                NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory,"tools","BallStage.dll")):IntPtr.Zero);
            AppDomain.CurrentDomain.ProcessExit+=(_,_)=>{lock(gate) Reset();};
        }
        [DllImport("BallStage")] static extern IntPtr StageCreate();
        [DllImport("BallStage")] static extern void StageDestroy(IntPtr p);
        [DllImport("BallStage")] static extern unsafe int StageDraw(IntPtr p,IntPtr data,int w,int h,Vector4* view,Mesh* scene,int count);
        [DllImport("BallStage")] static extern unsafe int StageDrawWall(IntPtr p,IntPtr data,int w,int h,Vector4* view,Mesh* scene,int count,IntPtr pixels,int bw,int bh,float brightness);
        static void Reset()
        {
            if(device!=IntPtr.Zero) StageDestroy(device);
            device=IntPtr.Zero;
        }
        public static unsafe void Draw(IntPtr buffer,int width,int height,Vector4[] view,Mesh[] list,int count,SKBitmap? wall,float light)
        {
            lock(gate)
            {
                if(device==IntPtr.Zero)device=StageCreate();
                if(device==IntPtr.Zero)throw new InvalidOperationException("无法启动 Direct3D 11，请检查显卡驱动。");
                int result;
                fixed(Vector4* v=view)fixed(Mesh* m=list)
                    result=wall==null?StageDraw(device,buffer,width,height,v,m,count):
                        StageDrawWall(device,buffer,width,height,v,m,count,wall.GetPixels(),wall.Width,wall.Height,light);
                GC.KeepAlive(wall);
                if(result!=0)
                {
                    Reset();
                    throw new InvalidOperationException($"无法绘制 3D 画面（{result}）。");
                }
            }
        }
    }

    public StageRenderer(Route route,Settings settings)
    {
        path=route.Machine!;
        deck=route.Deck;
        cfg=settings;
        if(cfg.Wide)PrepareInscription();
        SetRange(0,route.Duration);
        if(!string.IsNullOrWhiteSpace(cfg.Words))
            words=LyricMap.Align(cfg.Words,route.Legs.Take(route.Count).Select(x=>x.End).ToArray());
    }

    void Add(int shape,V p,V size,Q q,int material,V color,float hit=0,V light=default)
    {
        if(used==objects.Length)Array.Resize(ref objects,objects.Length*2);
        objects[used++]=new(new(p,shape),new(size,material),q,new(color,hit),new(light,0));
    }
    void Box(V p,V size,Q q,int material,V color,float hit=0,V light=default)
        =>Add(0,p,size,q,material,color,hit,light);
    void Orb(V p,float radius,int material,V color,Q q,float hit=0,V light=default)
        =>Add(1,p,new(2*radius),q,material,color,hit,light);
    void Rod(V a,V b,float radius,int mat=Steel,float extra=.35f)
    {
        var d=b-a;float len=d.Length();
        if(len<.001f)return;
        d/=len;
        var q=d.Y<-.99999f?new Q(1,0,0,0):Q.Normalize(new Q(d.Z,0,-d.X,1+d.Y));
        Add(2,(a+b)*.5f,new(radius*2,len+extra,radius*2),q,mat,mat==Black?steel:chrome);
    }
    void Anchor(V end,float width=2.3f)
    {
        V wall=new(end.X,end.Y,2);
        Rod(wall,end,width);
        Rod(wall,wall+V.UnitZ*5,width*2.8f,Black);
        Orb(wall+V.UnitZ*5,width*2.12f,Steel,chrome,Q.Identity);
    }
    public void SetRange(double start,double end)
    {
        if(cut==end && begin==start && (deck!=null || endings.Length>0))return;
        cut=end;begin=start;
        if(deck!=null){SetPerformanceRange();return;}
        endings=path.Lines.Select(line=>new Landing(line,end)).ToArray();
        if(!endings.Any(e=>e.Count>0 && e.Start>=begin))
        {
            double release=Max(begin,end-(cfg.CatchBall?1.5:1.04));
            endings=path.Lines.Select((line,i)=>new Landing(line,path.Style==1?i:2,release)).ToArray();
        }
        Finish=cut;focusOnBed=double.NegativeInfinity;
        foreach(var landing in endings)
        {
            if(!landing.Silent && (landing.Count==0 || landing.Start<start))continue;
            Finish=Max(Finish,cfg.CatchBall?landing.Stop+1.06:landing.Start+1.04);
            focusOnBed=Max(focusOnBed,landing.Start);
        }
    }
    float Strike(Key3 k,double t)
    {
        double age=t-k.Time;
        if(cfg.Stage==3 && age>=0)return (float)((.76+.24*k.Force)*Exp(-age*.195));
        return (float)(age>=0 ? Exp(-age*9)*(.48+.52*k.Force):
            cfg.EarlyColor && age>-.24 ? (age+.24)*2.7 : 0);
    }

    void Key(Key3 k,double time,double slide)
    {
        float w=(float)k.Width,depth=(float)k.Depth,h=k.Lane==2?13:12;
        V n=k.Normal.Local(0),along=new(n.Y,-n.X,0);
        Q q=Q.CreateFromAxisAngle(V.UnitZ,(float)k.Angle);
        double dt=time-k.Time;
        float energy=Strike(k,time);
        float move=dt>0 && dt<.126?(float)(5.2*Sin(PI*dt/.126)*k.Force):0;
        V top=k.Face.Local(altitude)-n*move-V.UnitZ*(float)slide;
        V basePoint=top-n*h;
        int material=k.Lane==0?Paint:k.Lane==1?Wood:Rose;
        V color=k.Lane==0?new(.275f,.438f,.925f):k.Lane==1?new(.79f,.53f,.375f):new(1,.63f,.68f);
        V accent=k.Lane==0?new(.52f,.81f,1):k.Lane==1?new(1,.84f,.46f):new(1,.69f,.86f);
        bool neon=cfg.Stage==3;
        if(neon)
        {
            double hue=k.Group*.095+k.Pitch*.017+(cfg.Seed%10000)*.0031;
            accent=Spectrum((float)(hue-Floor(hue)));
            color=V.Lerp(new(.046f,.045f,.064f),V.Lerp(accent,V.One,.44f),Min(1,energy*1.24f));
            material=energy>.015f?Lamp:Paint;
        }
        // Mechanical wall brackets and capped pins, mounted below the
        // reflecting face so the marble does not hit a decorative piece.
        float span=w*.306f;
        V crossbar=basePoint-n*21-V.UnitZ*18;
        crossbar.Z=Max(12,crossbar.Z);
        Rod(crossbar-along*span,crossbar+along*span,2.2f,Black);
        for(int sign=-1;sign<=1;sign+=2)
        {
            V pin=basePoint+along*(sign*span)-V.UnitZ*18;
            pin.Z=crossbar.Z;
            V joint=crossbar+along*(sign*span);
            Anchor(joint);
            Rod(joint,pin,2.15f);
            Rod(pin-n*4,pin,4.6f,Black);
            Orb(joint,3.2f,Steel,chrome,Q.Identity);
            if(k.Lane==2 && !neon)
                Rod(pin+n*(h-.4f),pin+n*(h+.75f),3.9f);
        }
        Box(top-n*(h*.5f),new(w,h,depth),q,material,color,energy,accent);
        if(w>19 && !neon)
        {
            var lip=top-n*(h*.60f)+V.UnitZ*(depth*.5f);
            Box(lip,new(w*.84f,2.45f,1.2f),q,Steel,chrome*.57f,energy,accent);
            if(energy>.012f) Box(lip+V.UnitZ*.8f,new(w*.81f,1.8f,1),q,Lamp,accent*energy,energy,accent);
        }
        if(!neon && dt>=0 && dt<.215 && k.Force>.33 && k.Width>=28)
        {
            float u=(float)dt;
            for(int i=0;i<6;i++)
            {
                float s=(i%2==0?-1:1);
                float speed=(152+((k.Group*23+i*47)%137))*(float)(k.Force+.46);
                float sep=s*(w*.32f+speed*u);
                V mote=top+along*sep+n*(2+speed*.9f*u-710*u*u)+V.UnitZ*(15+i*5+u*110);
                Orb(mote,(1-u/.215f)*(1.65f+i%3),Lamp,accent,Q.Identity,energy,accent);
            }
        }
        // A separate hammer on the back edge for each additional voice.
        int extra=Min(k.Voices-1,12);
        for(int i=0;i<extra;i++)
        {
            float d=Min(5,w*.43f/extra);
            V p=top+along*((i-(extra-1)*.5f)*(2*d+.2f))+V.UnitZ*(depth*.5f-d-2);
            float u=(float)Clamp(Abs(dt)*9,0,1);
            float fade=(float)Max(0,1-slide/14);
            if(fade>0)Orb(p+n*((d+5*u*(2-u))*fade),d*fade,Steel,chrome,Q.Identity,energy,accent);
        }
        if(words!=null && (path.Style==2 || k.Lane==0 || !titles.Any(x=>x.Group==k.Group))
            && !string.IsNullOrEmpty(words[k.Group])) titles.Add(k);
    }

    // Two circular tracks cradle the sphere. The tangent determines the
    // local rail normal, and the separation sets the exact rolling height.
    void Guide(Key3 k)
    {
        var f=k.Incoming;
        float r=(float)StagePath.RadiusFor(k.Lane),half=r*.42f;
        float drop=MathF.Sqrt((r+2.4f)*(r+2.4f)-half*half);
        int count=k.Tube || f.Shelf?22:14;
        V prev=default,prevCenter=default;
        for(int i=0;i<=count;i++)
        {
            double u=f.Entry+(f.Leave-f.Entry)*i/count;
            V p=f.At(u).Local(altitude);
            V v=f.Tangent(u).Local(0);
            V n=V.Normalize(new V(-v.Y,v.X,0));
            if(n.Y<0)n=-n;
            V point=p-n*drop;
            V side=V.UnitZ*half;
            if(i>0)
            {
                Rod(prev-side,point-side,2.4f);
                Rod(prev+side,point+side,2.4f);
                if(k.Tube && i>2 && i<=count-3) Rod(prevCenter,p,r+10,Tube,0);
            }
            if(i%4==1 || i==count)
            {
                V basePoint=point-n*3;
                Rod(basePoint-side,basePoint+side,1.7f,Black);
                if(i%8==5 || f.Shelf)Anchor(basePoint-side,1.65f);
            }
            prev=point;prevCenter=p;
        }
    }

    void WallPanels()
    {
        float wallZ=cfg.Wide?-515:0;
        Box(new(0,0,wallZ-15),new(4800,5200,30),Q.Identity,Wall,cfg.Stage is 1 or 4?
            new(.761f,.764f,.814f):new(.433f,.505f,.618f));
        if(cfg.Backdrop!=6 && (cfg.Backdrop!=0 || cfg.Stage!=2))return;
        V seam=new(.126f,.154f,.209f);
        for(int i=-2;i<=2;i++)Box(new(250+i*722,0,wallZ+.25f),new(3.5f,4000,.6f),Q.Identity,Wall,seam);
        for(int i=-2;i<=2;i++)Box(new(0,(float)(i*960-IEEERemainder(altitude,960)+195),wallZ+.24f),new(3200,4,.6f),Q.Identity,Wall,seam);
    }

    public void Render(IntPtr buffer,int width,int height,double t,SKBitmap? wall)
    {
        used=0;faceCount=0;titles.Clear();
        if(deck!=null)
        {
            Concert(t);
            Device.Draw(buffer,width,height,camera,objects,used,wall,(float)(cfg.Background?.Light??1));
            return;
        }
        var focus=endings[0].Silent?new Place(0,0,136):path.Focus(t,cut);
        if(double.IsFinite(focusOnBed))
        {
            double u=Clamp((t-focusOnBed+.18)/.92,0,1);
            focus=focus with {Y=focus.Y-(cfg.CatchBall?193:111)*u*u*(3-2*u)};
        }
        altitude=focus.Y;
        V center=focus.Local(altitude);
        eye=center+new V((float)(-65+Sin(t*.36)*155),(float)(384+Sin(t*.24)*60),1400);
        forward=V.Normalize(center-eye);
        right=V.Normalize(V.Cross(forward,V.UnitY));
        up=V.Cross(right,forward);
        focal=(float)(1450*cfg.Zoom);
        camera[0]=new(eye,focal);camera[1]=new(right,path.Style);
        camera[2]=new(up,(float)IEEERemainder(altitude,3840));camera[3]=new(forward,cfg.Backdrop);
        WallPanels();
        foreach(var landing in endings)
        {
            var line=landing.Line;
            var keys=line.Keys;
            if(!landing.Silent && (landing.Count==0 || landing.Start<begin))continue;
            int next=line.Next(t);
            for(int j=Max(line.FirstBelow(altitude+1180),next-54);j<Min(landing.Count,next+54);j++)
            {
                var key=keys[j];
                if(key.Rail && key.Incoming.A.Y>altitude-1050)Guide(key);
                if(key.Center.Y<altitude-1050)break;
                Key(key,t,landing.Retraction(j,t));
            }
            int lane=landing.Lane;
            V pos=landing.At(t,cfg.CatchBall,out var spin,out var sag,out var pulse).Local(altitude);
            var bed=landing.Bed.Local(altitude);
            if(cfg.CatchBall && Abs(bed.Y)<1250)
                Trampoline(bed,(float)landing.Radius,(float)sag,(float)pulse,lane);
            if(Abs(pos.Y)>1350)continue;
            var rot=Q.CreateFromYawPitchRoll((float)(Sin(spin)*.41),(float)(Cos(spin*.72)*.53),(float)(spin*(lane==0?1:-1)));
            int prev=Min(landing.Count,next)-1;
            float impact=prev<0?0:Strike(keys[prev],t);
            if(cfg.Ball!=null && faceCount<faces.Length)
            {
                var xy=Project(pos,out float scale);
                faces[faceCount++]=(xy,(float)landing.Radius*scale,prev<0?99:t-keys[prev].Time,lane);
            }
            Orb(pos,(float)StagePath.RadiusFor(lane),cfg.Stage==3?10:lane==2?Glass:Band,
                lane==0?new(.105f,.015f,.216f):lane==1?new(.106f,.091f,.157f):chrome,
                rot,impact,cfg.Stage==3?new(1,.074f,.66f):lane==0?pink:lane==1?green:new(.58f,.84f,1));
        }
        Device.Draw(buffer,width,height,camera,objects,used,wall,(float)(cfg.Background?.Light??1));
    }

    public void DrawFaces(SKCanvas g,BallPainter painter,double elapsed)
    {
        for(int i=0;i<faceCount;i++)
        {
            var f=faces[i];
            painter.Draw(g,f.Pos,f.Radius,elapsed,f.Hit,f.Lane);
        }
    }
    SKPoint Project(V p,out float zoom)
    {
        V diff=p-eye;
        zoom=cfg.Wide?focal:focal/V.Dot(diff,forward);
        return new((cfg.Wide?640:360)+zoom*V.Dot(diff,right),(cfg.Wide?360:640)-zoom*V.Dot(diff,up));
    }
    public void Labels(SKCanvas canvas,SKPaint pen,double time)
    {
        if(deck!=null){ConcertLabels(canvas,pen,time);return;}
        if(words==null)return;
        // Hold each label on its own key. Clip lettering behind the
        // rolling marble rather than moving the word out of its way.
        canvas.Save();
        using var mask=new SKPath();
        foreach(var landing in endings)
        {
            if(landing.Count==0 || landing.Start<begin)continue;
            var p=landing.At(time,cfg.CatchBall,out _,out _,out _).Local(altitude);
            if(Abs(p.Y)>1350)continue;
            var point=Project(p,out float scale);
            float r=(float)landing.Radius*scale;
            mask.AddCircle(point.X,point.Y,r+.8f);
        }
        canvas.ClipPath(mask,SKClipOperation.Difference,true);
        pen.TextAlign=SKTextAlign.Center;
        foreach(var key in titles)
        {
            string text=words[key.Group];
            var p=Project(key.Center.Local(altitude)+key.Normal.Local(0)*9,out float scale);
            if(p.Y< -75 || p.Y>1355)continue;
            var color=new SKColor(0xff000000u|candy[key.Group%candy.Length]);
            float hit=Strike(key,time);
            pen.TextSize=(path.Style!=1?39:31)*scale*(1+.15f*hit);
            float width=pen.MeasureText(text);
            float maxWidth=path.Style!=1?124:92;
            if(width>maxWidth) {pen.TextSize*=maxWidth/width;width=maxWidth;}
            float x=Clamp(p.X,width*.5f+7,713-width*.5f),y=p.Y-5*hit;
            float baseline=y-(pen.FontMetrics.Ascent+pen.FontMetrics.Descent)*.5f;
            pen.Color=new(13,18,49,121);canvas.DrawText(text,x+1,baseline+3,pen);
            pen.Style=SKPaintStyle.Stroke;pen.StrokeWidth=2;pen.StrokeJoin=SKStrokeJoin.Round;
            pen.Color=new(27,30,56,165);canvas.DrawText(text,x,baseline,pen);
            pen.Style=SKPaintStyle.Fill;
            pen.Color=hit>.3f?SKColors.White:color;
            canvas.DrawText(text,x,baseline,pen);
        }
        pen.TextAlign=SKTextAlign.Left;
        canvas.Restore();
    }
}
