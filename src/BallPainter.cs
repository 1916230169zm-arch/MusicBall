using SkiaSharp;
using static System.Math;

namespace MusicBall;

// Use the projected contact sphere as the lens. The image stays upright
// while the glass rim, highlights and the underlying mesh keep moving.
internal sealed class BallPainter : IDisposable
{
    readonly BallFrames frames;
    readonly SKPaint pen=new(){IsAntialias=true,StrokeJoin=SKStrokeJoin.Round,StrokeCap=SKStrokeCap.Round};
    readonly SKPaint texture=new(){IsAntialias=true,FilterQuality=SKFilterQuality.High};
    readonly SKBitmap mapped=new(256,256,SKColorType.Bgra8888,SKAlphaType.Premul);
    readonly SKPath disk=new();
    readonly SKShader shade;
    static readonly int[] map=Lens();
    static readonly SKColor plum=new(91,32,136),snow=new(181,249,255);
    public BallPainter(BallSkin skin)
    {
        frames=skin.Open();
        disk.AddCircle(0,0,98);
        shade=SKShader.CreateRadialGradient(new SKPoint(-13,-19),120,
            [new(255,255,255,18),SKColors.Transparent,new(29,4,61,46),new(18,1,46,158)],
            [0,.48f,.74f,1],SKShaderTileMode.Clamp);
    }

    static int[] Lens()
    {
        // Central texels are magnified, edges curve away into the glass.
        var lut=new int[256*256];
        for(int j=0;j<256;j++)for(int i=0;i<256;i++)
        {
            double x=i-127.5,y=j-127.5,r=Min(1,(x*x+y*y)/16384);
            double s=.895+.055*r+.05*r*r;
            lut[j*256+i]=(int)(128+x*s)+256*(int)(128+y*s);
        }
        return lut;
    }
    unsafe void MapFrame(SKBitmap source)
    {
        var src=(int*)source.GetPixels();
        var dst=(int*)mapped.GetPixels();
        for(int i=0;i<map.Length;i++)dst[i]=src[map[i]];
        mapped.NotifyPixelsChanged();
    }
    static SKColor Fade(SKColor c,double amount)=>c.WithAlpha((byte)(Clamp(amount,0,1)*255));
    void Fill(SKColor color){pen.Style=SKPaintStyle.Fill;pen.Color=color;}
    void Line(SKColor color,float width){pen.Style=SKPaintStyle.Stroke;pen.StrokeWidth=width;pen.Color=color;}
    void Glitter(SKCanvas c,float x,float y,float size,SKColor color)
    {
        if(size<.5f)return;
        using var shape=new SKPath();
        shape.MoveTo(x,y-size);
        shape.QuadTo(x,y,x+size*.73f,y);
        shape.QuadTo(x,y,x,y+size);
        shape.QuadTo(x,y,x-size*.73f,y);
        shape.QuadTo(x,y,x,y-size);shape.Close();
        Fill(color);c.DrawPath(shape,pen);
    }

    internal void Draw(SKCanvas c,SKPoint center,float radius,double seconds,double hitAge,int lane=2)
    {
        if(!float.IsFinite(radius) || radius<1)return;
        double tick=Max(0,seconds);
        float beat=hitAge>=0?(float)Exp(-hitAge*13):0;
        MapFrame(frames.At(tick));
        c.Save();c.Translate(center.X,center.Y);c.Scale(radius/100);
        if(beat>.04f)
        {
            Line(Fade(snow,.7*beat),3);
            c.DrawCircle(0,0,101+45*(1-beat),pen);
        }
        Fill(plum);c.DrawCircle(0,0,99,pen);
        c.Save();c.ClipPath(disk,SKClipOperation.Intersect,true);
        c.Save();c.RotateDegrees((float)(4*Sin(tick*3.6+lane)+3*beat*Cos(7*tick)));
        float r=100+3*beat;
        c.DrawBitmap(mapped,new SKRect(-r,-r,r,r),texture);
        c.Restore();
        Fill(SKColors.White);pen.Shader=shade;c.DrawCircle(0,0,100,pen);pen.Shader=null;
        c.Restore();
        Line(new SKColor(244,164,255),4);c.DrawCircle(0,0,98,pen);
        Line(Fade(SKColors.White,.93),4.8f);
        float theta=(float)(13*Sin(tick*2.3));
        c.DrawArc(new SKRect(-95,-95,95,95),193+theta,64,false,pen);
        Line(Fade(snow,.81),3.2f);
        c.DrawArc(new SKRect(-95,-95,95,95),13+theta,42,false,pen);
        Glitter(c,-69,-62,12+beat*9,SKColors.White);
        c.Restore();
    }
    public void Dispose()
    {
        frames.Dispose();mapped.Dispose();pen.Dispose();texture.Dispose();
        disk.Dispose();shade.Dispose();
    }
}
