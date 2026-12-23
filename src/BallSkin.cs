using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace MusicBall;

public sealed class BallSkin
{
    const int Side=256;
    static readonly SKImageInfo Tile=new(Side,Side,SKColorType.Bgra8888,SKAlphaType.Premul);

    // The selection owns the decoded pixels even if the file moves. Each
    // preview or export opens its own bitmap over the same immutable frames.
    public string Normal {get;}
    readonly byte[][] pixels;
    readonly long[] ends;

    BallSkin(string path,byte[][] pixels,long[] ends)
    {
        Normal=path;
        this.pixels=pixels;
        this.ends=ends;
    }

    internal BallFrames Open()=>new(Tile,pixels,ends);

    public byte[] Thumbnail()
    {
        using var frames=Open();
        using var png=frames.At(0).Encode(SKEncodedImageFormat.Png,100);
        return png.ToArray();
    }

    public static BallSkin Create(string normal)
    {
        if(string.IsNullOrWhiteSpace(normal))throw new InvalidDataException("请先选择小球图片。");
        var info=new FileInfo(normal);
        if(!info.Exists)throw new FileNotFoundException($"找不到小球图片“{info.Name}”，请重新选择。",normal);
        using var file=info.OpenRead();
        if(file.Length==0)throw new InvalidDataException("小球文件为空，请重新选择。");
        if(file.Length>32*1024*1024)throw new InvalidDataException("小球图片过大，请选择不超过 32 MB 的文件。");
        using var data=SKData.Create(file);
        using var codec=SKCodec.Create(data);
        if(codec==null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg
            or SKEncodedImageFormat.Gif or SKEncodedImageFormat.Webp))
            throw new InvalidDataException("无法读取小球，请选择有效的 PNG、JPG、GIF 或 WebP 图片。");

        // Some still-image decoders report zero animation frames.
        int w=codec.Info.Width,h=codec.Info.Height,count=Math.Max(1,codec.FrameCount);
        long area=(long)w*h;
        if(w<=0 || h<=0 || area>32_000_000)
            throw new InvalidDataException("小球分辨率过大，请先缩小到 3200 万像素以内。");
        if(count>240 || area*count>240_000_000)
            throw new InvalidDataException("小球动图过大，请缩短至 240 帧以内或降低分辨率（总计不超过 2.4 亿像素）。");

        using var frame=new SKBitmap(w,h,Tile.ColorType,Tile.AlphaType);
        using var tile=new SKBitmap(Tile);
        using var canvas=new SKCanvas(tile);
        using var paint=new SKPaint { FilterQuality=SKFilterQuality.Medium,BlendMode=SKBlendMode.Src };
        int side=Math.Min(w,h);
        var crop=SKRect.Create((w-side)*.5f,(h-side)*.5f,side,side);
        var target=SKRect.Create(-Side/2,-Side/2,Side,Side);
        canvas.Translate(Side/2,Side/2);
        Orient(canvas,codec.EncodedOrigin);

        var frames=count>1?codec.FrameInfo:[];
        if(count>1 && frames.Length!=count)
            throw new InvalidDataException("小球动图的帧信息不完整，请重新选择。");
        var pixels=new byte[count][];
        var ends=new long[count];
        long elapsed=0;
        int prior=-1;
        byte[]? backup=null;
        for(int i=0;i<count;i++)
        {
            var f=count>1?frames[i]:default;
            // Skia applies the preceding disposal rectangle. A RestorePrevious
            // frame must never become the base of the following delta frame.
            bool restore=f.DisposalMethod==SKCodecAnimationDisposalMethod.RestorePrevious && prior>=0;
            if(restore)
            {
                backup??=new byte[frame.ByteCount];
                Marshal.Copy(frame.GetPixels(),backup,0,backup.Length);
            }
            int from=f.RequiredFrame>=0 && prior>=f.RequiredFrame?prior:-1;
            if(from<0)frame.Erase(SKColors.Transparent);
            var result=codec.GetPixels(frame.Info,frame.GetPixels(),new SKCodecOptions(i,from));
            if(result!=SKCodecResult.Success)
                throw new InvalidDataException($"小球的第 {i+1} 帧无法解码，请检查图片是否完整。");
            frame.NotifyPixelsChanged();
            canvas.DrawBitmap(frame,crop,target,paint);
            pixels[i]=tile.Bytes;
            elapsed+=f.Duration>0?f.Duration:100;
            ends[i]=elapsed;
            if(restore)Marshal.Copy(backup!,0,frame.GetPixels(),frame.ByteCount);
            else prior=f.DisposalMethod==SKCodecAnimationDisposalMethod.RestorePrevious?-1:i;
        }
        return new(info.FullName,pixels,ends);
    }

    // Apply the camera's EXIF orientation around the centre of the square.
    static void Orient(SKCanvas canvas,SKEncodedOrigin origin)
    {
        switch(origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1,1);break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180);break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1,-1);break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90);canvas.Scale(1,-1);break;
            case SKEncodedOrigin.RightTop: canvas.RotateDegrees(90);break;
            case SKEncodedOrigin.RightBottom: canvas.RotateDegrees(90);canvas.Scale(-1,1);break;
            case SKEncodedOrigin.LeftBottom: canvas.RotateDegrees(-90);break;
        }
    }
}

internal sealed class BallFrames(SKImageInfo tile,byte[][] pixels,long[] ends) : IDisposable
{
    readonly SKBitmap bitmap=new(tile);
    int current=-1;

    // Borrowed until the next At() on this instance. Use song time so a seek
    // or a change of output frame rate always lands on the same source frame.
    public SKBitmap At(double seconds)
    {
        ObjectDisposedException.ThrowIf(bitmap.Handle==IntPtr.Zero,this);
        int index=0;
        double time=seconds*1000;
        if(ends.Length>1 && time>0 && double.IsFinite(time))
        {
            long ms=(long)((time+1e-6)%ends[^1]);
            index=Array.BinarySearch(ends,ms+1);
            if(index<0)index=~index;
        }
        if(index!=current)
        {
            Marshal.Copy(pixels[index],0,bitmap.GetPixels(),bitmap.ByteCount);
            bitmap.NotifyPixelsChanged();
            current=index;
        }
        return bitmap;
    }

    public void Dispose()=>bitmap.Dispose();
}
