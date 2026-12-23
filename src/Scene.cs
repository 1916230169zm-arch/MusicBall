using SkiaSharp;
using static System.Math;

namespace MusicBall;

public sealed class Scene : IDisposable
{
    public const float W=720, H=1280, R=22.5f;
    public readonly Route Plan;
    public readonly Settings Config;
    readonly double step;
    readonly SKPath? star;
    readonly SKPaint ink = new() { IsAntialias = true };
    readonly SKPaint space = new();
    readonly SKPaint words = new() { IsAntialias=true, TextSize=51, Color=new(31,31,39) };
    readonly SKTypeface typeface;
    readonly SKPath tip=new();
    readonly SKBitmap tile;
    readonly SKShader shader;
    readonly List<int> visible=new();
    readonly HashSet<int> unique=new();
    readonly SKColor[] wheel=new SKColor[1440];
    readonly SKColor[] pads;
    readonly SKColor abyss, core;
    readonly double turn;
    readonly double hue=.016;
    readonly Keys[]? keys;
    readonly StageRenderer? stage;
    readonly OrbitStage? orbit;
    readonly BallPainter? avatar;
    readonly WallPaper? paper;
    WallDecoder? decoder;
    internal CancellationToken StopToken {get;init;}
    static SKColor Hex(uint v)=>new(0xff000000u | v);
    static SKColor Mix(SKColor a,SKColor b, double f) => new(
        (byte)(a.Red*(1-f)+b.Red*f),(byte)(a.Green*(1-f)+b.Green*f),(byte)(a.Blue*(1-f)+b.Blue*f));
    public Scene(Route plan, Settings cfg)
    {
        Plan=plan; Config=cfg;
        if(cfg.Ball!=null && cfg.Stage<=3) avatar=new BallPainter(cfg.Ball);
        if(plan.Machine!=null || plan.Deck!=null) stage=new StageRenderer(plan,cfg);
        else if(plan.Orbit)orbit=new OrbitStage(plan,cfg);
        else if(plan.Scored) keys=PlaceKeys(plan);
        if(stage==null && cfg.Background==null && (cfg.Wall!=0 || plan.Orbit))paper=new WallPaper(cfg.Wall==0?4:cfg.Wall);
        var theme=Config.Theme;
        if(theme==3)
        {
            star=new SKPath();
            star.MoveTo(R,0);
            for(int j=1;j<10;j++)
            {
                double r=j%2==0 ? R : R*.51;
                star.LineTo((float)(r*Cos(j*PI/5)),(float)(r*Sin(j*PI/5)));
            }
            star.Close();
        }
        step=star==null ? 10.7 : 5.5;
        uint[] swatches = theme switch
        {
            1 => [0x6effc4,0x2eeaff,0x3898ff,0x9372ff,0xa6edff,0x4effe1],
            2 => [0xffbd59,0xff7052,0xff407f,0xe456ff,0xffacdc,0xffe185],
            3 => [0x6623ff,0xf932d4,0xff3247,0xff9b24,0xffef31,0x3dff82,0x19ffdd,0x36cfff,0x5366ff],
            _ => [0xff435e,0xff8734,0xffe94a,0x74ff67,0x2cfacc,0x30bfff,0x4661ff,0x914dff,0xff39db,0xff356c]
        };
        for (int i=0;i<wheel.Length;i++)
        {
            double idx = i*swatches.Length/(double)wheel.Length;
            wheel[i]=Mix(Hex(swatches[(int)idx]),Hex(swatches[((int)idx+1)%swatches.Length]),idx-(int)idx);
        }
        pads=theme==0 ? [Hex(0xffca27),Hex(0xef4261),Hex(0x97a6ff),Hex(0x46ee90),Hex(0xff8733),Hex(0xf965de),Hex(0x54c5ff)] :
            Enumerable.Range(0,7).Select(i=>wheel[i*199]).ToArray();
        abyss=Hex(theme switch { 1=>0x020911, 2=>0x100514, 3=>0, _=>0x020207 });
        core=Hex(theme switch { 1=>0x04111c, 2=>0x18081e, 3=>0, _=>0x04030c });
        var field=Hex(theme switch { 1=>0x112c3c, 2=>0x33203b, 3=>0x505153, _=>0x222339 });
        if(paper!=null)core=paper.Core;
        int size=star==null && stage==null && paper==null && cfg.Background==null ? 800 : 1;
        tile=new SKBitmap(size,size,SKColorType.Bgra8888,SKAlphaType.Opaque);
        using(var canvas=new SKCanvas(tile))
        {
            canvas.Clear(field);
            var random=new Random(513);
            for(int i=0;size>1 && i<3900;i++)
            {
                float x=random.NextSingle()*800,y=random.NextSingle()*800;
                float f=random.NextSingle();
                Fill(Mix(new(171,185,255),SKColors.White,random.NextDouble()).WithAlpha((byte)(32+125*Pow(f,4))));
                canvas.DrawCircle(x,y,.36f+f*.84f,ink);
                if(i%203==0)
                {
                    Fill(new(210,220,255,52));
                    canvas.DrawRect(x-.6f,y-3,1.2f,6,ink);
                    canvas.DrawRect(x-3,y-.6f,6,1.2f,ink);
                }
            }
        }
        shader=SKShader.CreateBitmap(tile,SKShaderTileMode.Repeat,SKShaderTileMode.Repeat);
        space.Shader=shader;
        typeface=SKTypeface.FromFamilyName("Microsoft YaHei",SKFontStyle.Bold) ?? SKTypeface.Default;
        words.Typeface=typeface;
        turn=1.0/(star==null ? 8.85*520 : 940);
        int roll=Array.IndexOf(plan.Rolls,true);
        if(theme==0 && roll>=0)
        {
            double phase=(plan.Legs[roll].End-plan.Launch)*plan.Velocity*turn;
            hue=.315+Math.Ceiling(phase)-phase;
        }
        tip.MoveTo(88,260); tip.LineTo(81,302); tip.LineTo(129,257);tip.Close();
    }
    void Fill(SKColor color) {ink.Style=SKPaintStyle.Fill;ink.Color=color;}
    SKColor Tint(double dist) => wheel[(int)(Abs(dist*turn+hue)%1*wheel.Length)];
    SKColor PadColor(int i)=>pads[(int)(((uint)(i+43)*2654435761u>>13)%(uint)pads.Length)];
    SKColor Pitch(Note note)=>wheel[(note.Pitch*113+note.Channel*23)%wheel.Length];
    SKColor StrikeColor(int i)=>keys==null ? PadColor(i) : Pitch(Plan.Chord(i)[0]);
    float PadLength(int i)=>Plan.Pads[i].HalfLength*2;

    // A very fast roll can return to the same wall within a ball radius.
    // Give its notes separate keys in one bank without quantizing their starts.
    // The first key meets the main ball. The others have their own rebound.
    readonly record struct Keys(float X,float Y,float Width,int Offset,int Count,int Columns,float Step);
    static Keys[] PlaceKeys(Route plan)
    {
        var result=new Keys[plan.Count];
        var legs=plan.Legs;
        for(int i=0;i<result.Length;i++)
        {
            if(result[i].Width!=0) continue;
            var l=legs[i];
            double Distance(int j)=>Abs(legs[j].End-l.End)*plan.Velocity;
            int last=i, count=plan.Chord(i).Length;
            // Short runs retain their reflection axis, alternating the two walls.
            while(!plan.Rolls[i] && last+2<result.Length && !plan.Rolls[last+2] && Distance(last+2)<R)
            {
                last+=2;
                count+=plan.Chord(last).Length;
            }
            double space=208;
            if(i>=2) space=Min(space,Distance(i-2));
            if(last+2<result.Length) space=Min(space,Distance(last+2));
            float width=(float)Max(R,space)-4;
            int extra=count-1;
            int cols=Clamp((int)Max(width/36,Sqrt(extra*width/90)),1,Max(1,extra));
            int rows=Max(1,(extra+cols-1)/cols);
            float step=Min(36,Min(width/cols,90f/rows));
            int offset=0;
            for(int j=i;j<=last;j+=2)
            {
                result[j]=new((float)l.X2,(float)l.Y2,Min(46,width),offset,count,cols,step);
                offset+=plan.Chord(j).Length;
            }
        }
        return result;
    }

    public void SetRange(double begin,double end)=>stage?.SetRange(begin,end);
    public double Finish=>stage?.Finish??Plan.Duration;
    int decodedWidth,decodedHeight;
    public void Frame(IntPtr buffer, int width,int height,double time,double intro=0,SKBitmap? wall=null)
    {
        if(Config.Background is { } source && wall==null)
        {
            if(decoder==null || width!=decodedWidth || height!=decodedHeight)
            {
                decoder?.Dispose();
                decoder=new WallDecoder(source,width,height,StopToken);
                decodedWidth=width;decodedHeight=height;
            }
            wall=decoder.Get(source.FrameAt(time-intro));
        }
        if(stage!=null)
        {
            time=Clamp(time,0,Finish);
            stage.Render(buffer,width,height,time,wall);
            using var overlay=SKSurface.Create(new SKImageInfo(width,height,SKColorType.Bgra8888,SKAlphaType.Premul),buffer,width*4);
            overlay.Canvas.Save();
            overlay.Canvas.Scale(width/(Config.Wide?H:W),height/(Config.Wide?W:H));
            stage.Labels(overlay.Canvas,words,time);
            if(avatar!=null)stage.DrawFaces(overlay.Canvas,avatar,time-intro);
            if(!Config.Wide)Caption(overlay.Canvas,time,intro);
            overlay.Canvas.Restore();
            return;
        }
        using var surface=SKSurface.Create(new SKImageInfo(width,height,SKColorType.Bgra8888,SKAlphaType.Premul),buffer,width*4);
        DrawPlanar(surface.Canvas,width,height,time,intro,wall);
    }

    public void Draw(SKCanvas g,int width,int height,double time,double intro=0)
    {
        if(stage!=null || Config.Background!=null)
        {
            using var image=new SKBitmap(width,height,SKColorType.Bgra8888,SKAlphaType.Opaque);
            Frame(image.GetPixels(),width,height,time,intro);
            image.NotifyPixelsChanged();
            g.DrawBitmap(image,0,0);
            return;
        }
        DrawPlanar(g,width,height,time,intro,null);
    }

    void DrawPlanar(SKCanvas g,int width,int height,double time,double intro,SKBitmap? wall)
    {
        var plan=Plan;
        var legs=plan.Legs;
        time=Clamp(time,0,plan.Duration);
        if(wall!=null)
        {
            g.DrawBitmap(wall,new SKRect(0,0,width,height));
            byte dim=(byte)Round(255*Clamp(1-(Config.Background?.Light??1),0,1));
            if(dim!=0)g.DrawColor(new SKColor(0,0,0,dim),SKBlendMode.SrcOver);
        }
        if(orbit!=null)
        {
            g.Save();
            g.Scale(width/W,height/H);
            paper?.Draw(g,new SKPoint(360,640),time);
            orbit.Draw(g,time,avatar,intro);
            Caption(g,time,intro);
            g.Restore();
            return;
        }
        int current=plan.Segment(time);
        var ball=plan.Position(time);
        var cam=plan.Camera(time);
        var view=SKRect.Create(cam.X-W/2-235,cam.Y-H/2-235,W+470,H+470);
        plan.Visible(view,unique,visible);
        if(wall==null)g.Clear(abyss);
        g.Save();
        g.Scale(width/W,height/H);
        paper?.Draw(g,cam,time);
        g.Save();
        g.Translate(W/2-cam.X,H/2-cam.Y);
        if(wall==null)foreach(int i in visible)
        {
            var leg=legs[i];
            var rect=leg.Bounds;
            // Extend some of the rooms beyond the line of travel. The fast
            // passages stay narrow so both rows of pads remain easy to read.
            if(rect.Width>63)
            {
                uint pattern=(uint)((i+Config.Seed)*2654435761u);
                var margin=70+(pattern>>21)%128;
                if((pattern&3)==0) rect.Left-=margin;
                if((pattern&3)==1) rect.Top-=margin;
                if((pattern&3)==2) rect.Right+=margin;
                if((pattern&3)==3) rect.Bottom+=margin;
            }
            // Leave a strip of the theme behind both rows so unlit black
            // pads stay distinct even in the black space outside the route.
            bool lane=i>0 && i<plan.Count && plan.Rolls[i-1] && plan.Rolls[i];
            rect.Inflate(R+1,R+(lane ? 13 : 1));
            if(paper!=null)paper.Room(g,rect);
            else g.DrawRect(rect,space);
        }
        foreach(int i in visible)
        {
            if(i>current || time<=plan.Launch) break;
            var l=legs[i];
            if(l.Velocity==0) continue;
            double min=Max(0,Max(l.Dx>0 ? view.Left-l.X:l.X-view.Right,l.Dy>0?view.Top-l.Y:l.Y-view.Bottom));
            double max=Min((Min(time,l.End)-l.Start)*l.Velocity,
                Min(l.Dx>0?view.Right-l.X:l.X-view.Left,l.Dy>0?view.Bottom-l.Y:l.Y-view.Top));
            double origin=(l.Start-plan.Launch)*l.Velocity;
            // Continuous world-space spacing keeps the trail still after each bounce.
            double first=Ceiling((origin+min)/step)*step-origin;
            for(double s=first;s<=max;s+=step)
            {
                float x=(float)(l.X+l.Dx*s),y=(float)(l.Y+l.Dy*s);
                var c=Tint(s+origin);
                if(star!=null)
                {
                    double age=time-l.Start-s/l.Velocity;
                    DrawStar(g,x,y,i,s,core,Mix(c,core,Min(.57,age*.135)));
                    continue;
                }
                Fill(c);
                g.DrawCircle(x,y,R,ink);
                Fill(core);
                g.DrawCircle(x,y,R-1.85f,ink);
            }
        }
        foreach(int i in visible)
        {
            if (i>=current) break;
            if(keys!=null && keys[i].Offset!=0) continue;
            var l=legs[i];
            double elapsed=time-l.End;
            if(elapsed<0) continue;
            bool side=l.ReflectX==1;
            var pad=plan.Pads[i];
            DrawSlot(g,pad,SKColors.Black);
            float kick=(float)(Sin(Min(1,elapsed/.115)*PI)*(1.6+6*l.Strength));
            float x=(float)pad.X+(side?l.Dx*kick:0);
            float y=(float)pad.Y+(!side?l.Dy*kick:0);
            var c=StrikeColor(i);
            float length=PadLength(i);
            float thickness=pad.Thickness;
            float w=side?thickness:length,h=side?length:thickness;
            var rt=SKRect.Create(x-w/2,y-h/2,w,h);
            Fill(c.WithAlpha(46));
            g.DrawRoundRect(SKRect.Inflate(rt,2.5f,2.5f),4,4,ink);
            Fill(Mix(c,SKColors.White,Max(0,1-elapsed*8)*(keys==null && star==null ? 1 : .52)));
            g.DrawRoundRect(rt,2,2,ink);
            Fill(new(255,255,255,170));
            float shine=Min(32,length-4);
            g.DrawRect(rt.Left+1.2f,rt.Top+1.1f,side?2:shine,side?shine:2,ink);
            if(elapsed<.66)
            {
                float power=keys==null ? (float)l.Strength : plan.Chord(i)[0].Velocity/127f;
                Burst(g,x,y,i,side?l.Dx:0,side?0:l.Dy,(float)elapsed,power,length/(star==null ? 46 : 40));
                if(keys!=null && elapsed<.16)
                {
                    float phase=(float)(elapsed/.16);
                    ink.Style=SKPaintStyle.Stroke;ink.StrokeWidth=1.4f+2*power;
                    ink.Color=c.WithAlpha((byte)((1-phase)*(48+148*power)));
                    g.DrawCircle((float)l.X2,(float)l.Y2,R+(20+40*power)*phase,ink);
                }
            }
        }
        var color=Tint(Max(0,time-plan.Launch)*plan.Velocity);
        for (int j=5; j>=1; j--)
        {
            Fill(color.WithAlpha((byte)(5+(5-j)*3)));
            g.DrawCircle(ball,R+4*j,ink);
        }
        if(keys!=null && time>=plan.Launch)
        {
            int end=plan.Segment(time+.13);
            for(int i=plan.Segment(time-.44);i<end;i++)
                if(keys[i].Count>1) DrawKeys(g,i,time-legs[i].End);
        }
        // Unplayed pads mask nearby halos and sparks. Only the armed pad
        // can take on its note color, and only when pre-lighting is enabled.
        foreach(int i in visible)
        {
            if(i<current || i==plan.Count || keys!=null && keys[i].Offset!=0) continue;
            double until=legs[i].End-time;
            var tint=Config.EarlyColor && i==current && until<.24
                ? Mix(SKColors.Black,StrikeColor(i),(70+105*(1-until/.24))/255)
                : SKColors.Black;
            DrawSlot(g,plan.Pads[i],tint);
        }
        if(star!=null)
        {
            var l=legs[current];
            DrawStar(g,ball.X,ball.Y,current,(time-l.Start)*l.Velocity,color,SKColors.White);
        }
        Fill(SKColors.White);
        g.DrawCircle(ball,star==null ? R+.2f : 5.6f,ink);
        avatar?.Draw(g,ball,R,time-intro,current>0?time-legs[current-1].End:99);
        g.Restore();
        Caption(g,time,intro);
        g.Restore();
    }
    void Caption(SKCanvas g,double time,double intro)
    {
        if(time-intro<3.85 && !string.IsNullOrWhiteSpace(Config.Caption))
        {
            var a=(byte)(Clamp((3.85-time+intro)*5,0,1)*255);
            words.TextSize=51;
            float tw=words.MeasureText(Config.Caption);
            if(tw>544) { words.TextSize=51*544/tw; tw=words.MeasureText(Config.Caption); }
            using var opacity=new SKPaint {Color=SKColors.White.WithAlpha(a)}; int layer=g.SaveLayer(opacity);
            using var bubble=SKShader.CreateLinearGradient(new SKPoint(0,166),new SKPoint(0,270),
                [SKColors.White,new SKColor(216,216,224)],null,SKShaderTileMode.Clamp);
            Fill(SKColors.White);
            ink.Shader=bubble;
            g.DrawPath(tip,ink);
            g.DrawRoundRect(43,166,tw+58,102,45,45,ink);
            ink.Shader=null;
            words.Color=Hex(0x24232b);
            g.DrawText(Config.Caption,72,217-(words.FontMetrics.Ascent+words.FontMetrics.Descent)*.5f,words);
            g.RestoreToCount(layer);
        }
    }

    // Turn between contacts, keeping one tip exactly on each reflecting wall.
    void DrawStar(SKCanvas g,float x,float y,int i,double distance,SKColor fill,SKColor edge)
    {
        static int Bearing(Leg l)=>l.ReflectX==1 ? (l.Dx>0?0:36) : (l.Dy>0?18:54);
        var l=Plan.Legs[i];
        int from=i>0 ? Bearing(Plan.Legs[i-1]) : Bearing(l);
        int to=i<Plan.Count ? Bearing(l) : from;
        double length=l.Velocity*(l.End-l.Start);
        double angle=length<=0 ? to : from+((to-from+72)%72+72*Floor(length/620))*distance/length;
        g.Save();
        g.Translate(x,y);
        g.RotateDegrees((float)angle);
        Fill(fill);
        g.DrawPath(star!,ink);
        ink.Color=edge;
        ink.Style=SKPaintStyle.Stroke;
        ink.StrokeWidth=edge==SKColors.White ? 1.7f : 1.2f;
        ink.StrokeJoin=SKStrokeJoin.Round;
        g.DrawPath(star!,ink);
        g.Restore();
    }

    void DrawSlot(SKCanvas g,Reflector pad,SKColor color)
    {
        float w=pad.Vertical ? pad.Thickness : pad.HalfLength*2;
        float h=pad.Vertical ? pad.HalfLength*2 : pad.Thickness;
        Fill(color);
        g.DrawRoundRect((float)pad.X-w/2,(float)pad.Y-h/2,w,h,1,1,ink);
    }

    void DrawKeys(SKCanvas g,int i,double elapsed)
    {
        var k=keys![i];
        var l=Plan.Legs[i];
        bool side=l.ReflectX==1;
        int nx=side?l.Dx:0, ny=side?0:l.Dy;
        var chord=Plan.Chord(i);
        // Approach, contact, then a short return flight. Every phase depends
        // only on song time, including the first frame after seeking.
        bool hit=elapsed>=0;
        float age=(float)elapsed;
        float travel=hit ? Min(1,age/.22f) : -age/.13f;
        float alpha=Clamp(1-travel*travel,0,1);
        float flash=Max(0,1-age*8);
        float glow=hit ? Clamp((.44f-age)*5,0,1) : .22f*alpha;
        float d=k.Step;
        for(int j=k.Offset==0 ? 1 : 0;j<chord.Length;j++)
        {
            int index=k.Offset+j-1;
            int row=index/k.Columns;
            int columns=Min(k.Columns,k.Count-1-row*k.Columns);
            float along=(index%k.Columns-(columns-1)*.5f)*d;
            float depth=42+(row+.92f)*d;
            float x=k.X+nx*depth+ny*along, y=k.Y+ny*depth+nx*along;
            var note=chord[j];
            float power=note.Velocity/127f;
            var c=Pitch(note);
            float length=(.61f+.21f*power)*d, thick=.16f*d;
            if(hit && age<.32f)
                Burst(g,x,y,i*397+index, nx,ny,age*2,power,d/105);
            float w=side?thick:length,h=side?length:thick;
            var pad=SKRect.Create(x-w/2,y-h/2,w,h);
            if(hit || Config.EarlyColor)
            {
                Fill(c.WithAlpha((byte)(glow*70)));
                g.DrawRoundRect(SKRect.Inflate(pad,d*.058f,d*.058f),3,3,ink);
                Fill(Mix(c,SKColors.White,hit ? .49f*flash : 0).WithAlpha((byte)(255*glow)));
            }
            else Fill(SKColors.Black);
            g.DrawRoundRect(pad,2,2,ink);
            if(alpha<=0) continue;
            float radius=d*(.204f+.078f*power);
            float gap=thick/2+radius+d*.26f*travel*(2-travel);
            float bx=x-nx*gap, by=y-ny*gap;
            if(hit || Config.EarlyColor)
            {
                Fill(c.WithAlpha((byte)(alpha*72)));
                g.DrawCircle(bx,by,radius*1.3f,ink);
            }
            Fill(SKColors.White.WithAlpha((byte)(alpha*255)));
            g.DrawCircle(bx,by,radius,ink);
        }
    }

    static float Noise(ref uint x)
    {
        x^=x<<13; x^=x>>17; x^=x<<5; return (x>>8)/16777216f;
    }
    void Burst(SKCanvas g,float x,float y,int i,int nx,int ny,float age,float power,float scale=1)
    {
        uint key=(uint)(i+7)*747796405u;
        int n=Max(1,(int)((10+power*44)*scale));
        for(int j=0;j<n;j++)
        {
            float t=age/(.32f+Noise(ref key)*.34f);
            float v=(66+Noise(ref key)*122)*(power*.88f+.42f);
            float spread=Noise(ref key)*2-1;
            var c=wheel[(int)(Noise(ref key)*wheel.Length)];
            float radius=(1.9f+Noise(ref key)*3.25f)*(1-t)*MathF.Sqrt(scale);
            if(t>=1) continue;
            float d=(8+v*t*(1.35f-.62f*t))*scale;
            float px=x+nx*d+ny*d*spread*.77f;
            float py=y+ny*d+nx*d*spread*.77f+35*t*t*scale;
            if(star!=null)
            {
                // Fine sparks radiate from the point of contact. Keep each
                // particle's direction fixed while its flight slows down.
                float angle=spread*MathF.PI;
                float r=(5+v*(.07f+t*(3.6f-1.8f*t)))*scale;
                px=x+r*MathF.Cos(angle);
                py=y+r*MathF.Sin(angle);
                radius*=.58f;
            }
            Fill(c.WithAlpha((byte)(255*(1-t*t))));
            if (j%4==1) g.DrawRect(px-radius,py-radius,2*radius,2*radius,ink);
            else g.DrawCircle(px,py,radius,ink);
            if(j%5==2)
            {
                Fill(SKColors.White.WithAlpha((byte)(215*(1-t))));
                g.DrawCircle(px-radius*.27f,py-radius*.32f,radius*.5f,ink);
            }
        }
    }

    public void Dispose()
    {
        decoder?.Dispose();avatar?.Dispose();
        space.Dispose(); shader.Dispose(); tile.Dispose(); tip.Dispose();
        paper?.Dispose();orbit?.Dispose();
        star?.Dispose();
        ink.Dispose(); words.Dispose(); typeface.Dispose();
    }
}
