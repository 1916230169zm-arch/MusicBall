using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace MusicBall;

public sealed class WaveView : FrameworkElement
{
    public float[]? Peaks;
    public Route? Route;
    public Edit? Mark;
    static readonly SolidColorBrush Highlight=Make(0xD2F0E9), Accent=Make(0x129576);
    Score? music;
    StreamGeometry? roll;
    Size cache;
    public Score? Music {get=>music;set{if(music!=value)roll=null; music=value;InvalidateVisual();}}
    void DrawMusic(DrawingContext dc,Score score,double w,double h)
    {
        if(roll==null || cache!=RenderSize)
        {
            cache=RenderSize;
            roll=new StreamGeometry {FillRule=FillRule.Nonzero};
            int max=score.Notes.Max(n=>n.Pitch),min=score.Notes.Min(n=>n.Pitch);
            using(var pen=roll.Open())
            {
                foreach(var n in score.Notes)
                {
                    double left=w*n.Start/score.Duration,right=Math.Max(left+1.7,w*n.End/score.Duration-.5);
                    double y=6+(h-18)*(max-n.Pitch+1)/(max-min+2);
                    double tall=1+n.Velocity/75.0;
                    pen.BeginFigure(new Point(left,y-tall),true,true);
                    pen.LineTo(new Point(right,y-tall),false,false);
                    pen.LineTo(new Point(right,y+tall),false,false);
                    pen.LineTo(new Point(left,y+tall),false,false);
                }
            }
            roll.Freeze();
        }
        dc.DrawGeometry(Off,null,roll);
        void Section(double start,double end,Brush color)
        {
            if(end<=start) return;
            dc.PushClip(new RectangleGeometry(new Rect(start*w,0,(end-start)*w,h)));
            dc.DrawGeometry(color,null,roll);dc.Pop();
        }
        Section(From,Math.Min(To,At),Played);
        Section(Math.Max(At,From),To,Next);
    }
    public double At, From=0, To=1;
    static SolidColorBrush Make(uint rgb)
    {
        var b=new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb)); b.Freeze(); return b;
    }
    static readonly SolidColorBrush Played=Make(0x485AD9), Next=Make(0x9CAFF4), Off=Make(0xCDD3E3), CursorColor=Make(0x293AB8);
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
        if(Peaks==null || w<1 || h<1) return;
        if(Mark!=null)
        {
            double x=w*Mark.From/Mark.Music.Duration;
            double len=Math.Max(2,w*(Mark.To-Mark.From)/Mark.Music.Duration);
            dc.DrawRoundedRectangle(Highlight,null,new Rect(x,0,len,h),3,3);
            dc.DrawRectangle(Accent,null,new Rect(x,h-2,len,2));
        }
        if(music!=null) DrawMusic(dc,music,w,h);
        else {
        int n=Math.Max(1,(int)(w/3.6));
        double pitch=w/n;
        for(int i=0;i<n;i++)
        {
            double p=0, sum=0;
            for(int j=i*Peaks.Length/n;j<(i+1)*Peaks.Length/n;j++)
            {
                double sample=Peaks[j]*Peaks[j];
                p=Math.Max(p,sample);
                sum+=sample;
            }
            double y=Math.Max(3,(p*.6+.4*sum/((i+1)*Peaks.Length/n-i*Peaks.Length/n))*(h-15)),x=i/(double)n;
            dc.DrawRoundedRectangle(x<From || x>To ? Off : x<At?Played:Next,null,new Rect(i*pitch,(h-7-y)/2,pitch*.65,y),1.4,1.4);
        }
        }
        if(Route!=null)
        {
            double last=-10;
            foreach(var note in Route.Legs)
            {
                double pos=note.End/Route.Duration;
                if(note.ReflectX<0 || pos<From || pos>To || pos*w-last<2.5) continue;
                last=pos*w;
                double length=2+note.Strength*4;
                dc.DrawRectangle(pos<At?Played:Next,null,new Rect(last-.65,h-length,1.3,length));
            }
        }
        if(From>0) dc.DrawRectangle(Played,null,new Rect(From*w,0,1,h));
        if(To<1) dc.DrawRectangle(Played,null,new Rect(To*w,0,1,h));
        dc.DrawRoundedRectangle(CursorColor,null,new Rect(At*w-1,0,2,h),1,1);
        dc.DrawEllipse(CursorColor,null,new Point(At*w,2),3.5,3.5);
    }
}

internal static class Thumbnails
{
    public static ImageBrush Roll()
    {
        using var b=new SKBitmap(824,216,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c=new SKCanvas(b);
        using var ink=new SKPaint { IsAntialias=true };
        c.Clear(new SKColor(23,22,42));
        var rng=new Random(715);
        for(int i=0;i<700;i++){
            ink.Color=new SKColor(180,176,235,(byte)rng.Next(20,95));
            c.DrawCircle(rng.Next(824),rng.Next(216),rng.NextSingle()*1.5f,ink);
        }
        ink.Color=new SKColor(6,5,16);c.DrawRect(0,66,824,88,ink);
        for(int i=0;i<26;i++)
        {
            float x=22+i*31, y=i%2==0?91:129;
            var color=SKColor.FromHsv((310+i*67)%360,71,98);
            ink.Color=color;
            c.DrawRoundRect(x-21,i%2==0?58:153,45,7,2,2,ink);
            for(int j=0;j<3;j++)
            {
                if(i==25 && j>0)break;
                float u=x+10.3f*j,v=y+(i%2==0?1:-1)*12.67f*j;
                ink.Color=SKColor.FromHsv(262-i*4.8f,78,100);
                c.DrawCircle(u,v,24,ink);
                ink.Color=new SKColor(4,4,9);c.DrawCircle(u,v,21.5f,ink);
            }
        }
        ink.Color=SKColors.White;c.DrawCircle(797,129,24,ink);
        var bitmap=BitmapSource.Create(b.Width,b.Height,96,96,PixelFormats.Pbgra32,null,b.GetPixels(),b.ByteCount,b.RowBytes);
        bitmap.Freeze();var brush=new ImageBrush(bitmap){Stretch=Stretch.Fill};brush.Freeze();return brush;
    }
    public static ImageBrush Palette(int theme)
    {
        using var b=new SKBitmap(390,180,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c=new SKCanvas(b);
        using var pen=new SKPaint {IsAntialias=true};
        uint[] colors=theme switch {
            1=>[0x438eff,0x65a6ff,0x58faff,0x57ffae],
            2=>[0xf063fc,0xff5484,0xff8668,0xffdc5d],
            _=>[0x47fbd9,0x4384ff,0xb644ff,0xff5495,0xffc756]
        };
        c.Clear(new SKColor(0xff000000u | theme switch {1=>0x102f3eu,2=>0x361932u,3=>0x46484bu,_=>0x201f3du}));
        var rng=new Random(3);
        for(int i=0;i<370;i++) {
            pen.Color=new SKColor(208,220,255,(byte)rng.Next(15,152));
            c.DrawCircle(rng.Next(390),rng.Next(180),rng.NextSingle()*1.9f,pen);
        }
        using var star=new SKPath();
        for(int j=0;j<10;j++) {
            double a=j*Math.PI/5-Math.PI/2;
            float r=j%2==0?27:14;
            var p=new SKPoint((float)Math.Cos(a)*r,(float)Math.Sin(a)*r);
            if(j==0) star.MoveTo(p);else star.LineTo(p);
        }
        star.Close();
        for(int i=0;i<=54;i++)
        {
            float x=-30+i*6.32f;
            float y=135-Math.Abs(x-137)*.64f;
            if(x>265)y=53+(x-265)*.65f;
            double p=i/54.001*(colors.Length-1);int k=(int)p;
            SKColor a=new(colors[k]|0xff000000u), z=new(colors[k+1]|0xff000000u);
            p-=k;
            pen.Color=new SKColor((byte)(a.Red*(1-p)+z.Red*p),(byte)(a.Green*(1-p)+z.Green*p),(byte)(a.Blue*(1-p)+z.Blue*p));
            if(theme==3) {
                c.Save(); c.Translate(x,y);c.DrawPath(star,pen);c.Scale(.79f,.79f);
                pen.Color=i==54?SKColors.White:new SKColor(6,6,16);c.DrawPath(star,pen);
                c.Restore();
                continue;
            }
            c.DrawCircle(x,y,23,pen);
            pen.Color=i==54?SKColors.White:new SKColor(6,6,16);
            c.DrawCircle(x,y,i==54?23:20.5f,pen);
        }
        pen.Color=new SKColor(240,202,104);
        c.DrawRoundRect(115,160,44,6,2,2,pen);
        pen.Color=new SKColor(255,115,191);
        c.DrawRoundRect(244,21,44,6,2,2,pen);
        var bitmap=BitmapSource.Create(b.Width,b.Height,96,96,PixelFormats.Pbgra32,null,b.GetPixels(),b.ByteCount,b.RowBytes);
        bitmap.Freeze();
        var brush=new ImageBrush(bitmap) { Stretch=Stretch.UniformToFill };
        brush.Freeze();return brush;
    }
}
