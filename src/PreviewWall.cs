using SkiaSharp;
using System.Windows.Threading;

namespace MusicBall;

// WPF owns front. A worker owns the decoder and hands completed frames
// through staging. Seek requests coalesce so a fast drag cannot enqueue
// hundreds of ffmpeg processes or block the audio callback.
internal sealed class PreviewWall : IDisposable
{
    readonly WallMedia media;
    readonly int w,h;
    readonly Dispatcher dispatcher;
    readonly Action<PreviewWall,Exception?> refresh;
    readonly CancellationTokenSource stop=new();
    readonly object sync=new();
    readonly AutoResetEvent request=new(false);
    readonly SKBitmap front,staging;
    long pending=-1,available=-1,displayed=-1;
    bool closed,notified;

    public PreviewWall(WallMedia source,int width,int height,Dispatcher dispatcher,Action<PreviewWall,Exception?> refresh)
    {
        media=source;w=width;h=height;
        this.dispatcher=dispatcher;this.refresh=refresh;
        front=new(w,h,SKColorType.Bgra8888,SKAlphaType.Opaque);
        front.Erase(new SKColor(14,17,32));
        staging=new(w,h,SKColorType.Bgra8888,SKAlphaType.Opaque);
        _=Task.Run(Decode);
    }
    public bool Matches(WallMedia other,int width,int height)=>w==width && h==height &&
        media.FileName==other.FileName && media.Contain==other.Contain && media.Anchor==other.Anchor &&
        media.Fps==other.Fps && media.Frames==other.Frames;

    static unsafe void Copy(SKBitmap src,SKBitmap dst)
    {
        Buffer.MemoryCopy((void*)src.GetPixels(),(void*)dst.GetPixels(),dst.ByteCount,src.ByteCount);
        dst.NotifyPixelsChanged();
    }
    public SKBitmap Get(long index)
    {
        lock(sync)
        {
            if(!failed && available>=0 && displayed!=available)
            {
                Copy(staging,front);displayed=available;
            }
            if(index!=pending)
            {
                pending=index;
                if(!closed && !failed)request.Set();
            }
        }
        return front;
    }
    void Post(Exception? failure)
    {
        dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(()=>{
            lock(sync){if(closed)return;notified=false;}
            refresh(this,failure);
        }));
    }
    void Decode()
    {
        try
        {
            using var decoder=new WallDecoder(media,w,h,stop.Token);
            while(true)
            {
                request.WaitOne();
                long index;
                lock(sync)
                {
                    if(closed)break;
                    index=pending;
                    if(index==available)continue;
                }
                var bmp=decoder.Get(index);
                lock(sync)
                {
                    if(closed)break;
                    Copy(bmp,staging);available=index;
                    if(!notified){notified=true;Post(null);}
                }
            }
        }
        catch(Exception e)
        {
            lock(sync)if(!closed)Post(e);
        }
        finally
        {
            lock(sync)
            {
                staging.Dispose();
                if(closed){request.Dispose();stop.Dispose();}
                else failed=true;
            }
        }
    }
    bool failed;
    public void Dispose()
    {
        lock(sync)
        {
            if(closed)return;
            closed=true;
            stop.Cancel();request.Set();front.Dispose();
            if(failed){request.Dispose();stop.Dispose();}
        }
    }
}
