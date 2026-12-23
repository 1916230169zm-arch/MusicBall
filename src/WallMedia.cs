using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace MusicBall;

// This value is immutable. No decoder, open handle or playback clock is
// shared between a saved export, a timeline draft and the live display.
public sealed record WallMedia(string FileName,int Fps,long Frames,double Light=.7,
    bool Contain=false,bool Loop=true,double InPoint=0,double Anchor=.5)
{
    public bool Movie=>Fps>0;
    public double Duration=>Movie?Frames/(double)Fps:0;
    public static bool Picture(string file)=>Path.GetExtension(file).ToLowerInvariant() is
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" or ".tiff" or ".tif" or ".avif";
    public static bool Accepts(string file)=>Picture(file) || Path.GetExtension(file).ToLowerInvariant() is
        ".mp4" or ".mov" or ".mkv" or ".webm" or ".avi" or ".m4v" or ".wmv" or ".gif" or ".mpg" or ".mpeg";
    public long FrameAt(double elapsed)
    {
        if(!Movie)return 0;
        long first=Math.Clamp((long)Math.Floor(InPoint*Fps+1e-6),0,Frames-1);
        long next=(long)Math.Floor(Math.Max(0,elapsed)*Fps+1e-6);
        return first+(Loop?next%(Frames-first):Math.Min(next,Frames-first-1));
    }

    internal static ProcessStartInfo Command(string logLevel)
    {
        string ffmpeg=Path.Combine(AppContext.BaseDirectory,"tools","ffmpeg.exe");
        if(!File.Exists(ffmpeg))throw new FileNotFoundException("请保留工具目录中的 ffmpeg.exe。");
        return new ProcessStartInfo(ffmpeg) {
            UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8,
            ArgumentList={"-hide_banner","-nostdin","-loglevel",logLevel,"-nostats",
                "-filter_threads","2","-threads","3","-protocol_whitelist","file"}
        };
    }
    internal static void Stop(Process p)
    {
        try{if(!p.HasExited)p.Kill();}
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception) when(p.HasExited){}
    }
    static void CheckPath(string file)
    {
        if(!Accepts(file))throw new InvalidDataException("背景请选择本地图片或视频文件。");
        if(!File.Exists(file))throw new FileNotFoundException("找不到背景文件，请重新选择。",file);
    }
    // Probe an actual decoded video frame, never a music file's cover.
    // This is also run before replacing a user's valid previous background.
    public static async Task<WallMedia> OpenAsync(string file,CancellationToken token)
    {
        CheckPath(file);
        file=Path.GetFullPath(file);
        var info=Command("info");
        foreach(string s in new[]{"-i",file,"-map","0:V:0","-an","-sn","-dn","-frames:v","1",
            "-vf","scale=16:16","-pix_fmt","bgra","-f","rawvideo","pipe:1"})info.ArgumentList.Add(s);
        using var p=Process.Start(info)??throw new IOException("无法检查背景文件。");
        using var reg=token.Register(()=>Stop(p));
        var diagnostic=p.StandardError.ReadToEndAsync();
        using var frame=new MemoryStream();
        await p.StandardOutput.BaseStream.CopyToAsync(frame,token).ConfigureAwait(false);
        await p.WaitForExitAsync(token).ConfigureAwait(false);
        string detail=await diagnostic.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if(p.ExitCode!=0 || frame.Length<1024)throw new InvalidDataException("这份素材没有可解码的图像。请换用 JPG、PNG 或本地视频。");
        if(Picture(file))return new(file,0,1);
        var dur=Regex.Match(detail,@"(?m)^\s*Duration: (\d+):(\d+):(\d+(?:\.\d+)?)");
        if(!dur.Success)throw new InvalidDataException("未能读取背景视频时长，请先另存为 MP4。");
        double seconds=double.Parse(dur.Groups[1].Value,CultureInfo.InvariantCulture)*3600+
            double.Parse(dur.Groups[2].Value,CultureInfo.InvariantCulture)*60+
            double.Parse(dur.Groups[3].Value,CultureInfo.InvariantCulture);
        var rate=Regex.Match(detail,@"(?m)^\s*Stream #0:\d+[^\r\n]*Video:[^\r\n]*?([0-9.]+) fps");
        int fps=rate.Success && double.TryParse(rate.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double hz)
            && hz>31?60:30;
        return new(file,fps,Math.Max(1,(long)Math.Round(seconds*fps)));
    }
}

// A seek starts ffmpeg once. Ordinary forward playback and export reuse
// its pipe, keeping memory bounded even for a multi-hour background.
internal sealed class WallDecoder : IDisposable
{
    readonly WallMedia media;
    readonly int width,height;
    readonly CancellationToken cancel;
    Process? process;
    Task<string>? error;
    CancellationTokenRegistration stopper;
    long next,served=-1,knownEnd=long.MaxValue;
    public readonly SKBitmap Frame;
    public WallDecoder(WallMedia media,int width,int height,CancellationToken token)
    {
        this.media=media;this.width=width;this.height=height;cancel=token;
        Frame=new(width,height,SKColorType.Bgra8888,SKAlphaType.Opaque);
    }
    void Close()
    {
        if(process==null)return;
        stopper.Dispose();
        WallMedia.Stop(process);
        process.WaitForExit();
        process.Dispose();
        process=null;
    }
    void Seek(long at)
    {
        Close();cancel.ThrowIfCancellationRequested();
        if(!File.Exists(media.FileName))throw new FileNotFoundException("背景素材已被移动，请重新选择。");
        var si=WallMedia.Command("error");
        if(at>0)
        {
            si.ArgumentList.Add("-ss");
            si.ArgumentList.Add((at/(double)media.Fps).ToString("0.########",CultureInfo.InvariantCulture));
        }
        string a=Math.Clamp(media.Anchor,0,1).ToString("0.####",CultureInfo.InvariantCulture);
        string filter=media.Movie?$"fps={media.Fps}:start_time=0:round=near:eof_action=pass,":"";
        filter+=media.Contain?
            $"scale={width}:{height}:force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=0x070912":
            $"scale={width}:{height}:force_original_aspect_ratio=increase:force_divisible_by=2:reset_sar=1,crop={width}:{height}:(iw-ow)*{a}:(ih-oh)*{a}";
        foreach(string s in new[]{"-i",media.FileName,"-map","0:V:0","-an","-sn","-dn","-vf",filter,
            "-pix_fmt","bgra","-threads","1","-f","rawvideo","pipe:1"})si.ArgumentList.Add(s);
        cancel.ThrowIfCancellationRequested();
        var p=Process.Start(si)??throw new IOException("无法启动背景视频解码器。");
        process=p;
        error=p.StandardError.ReadToEndAsync();
        stopper=cancel.Register(()=>WallMedia.Stop(p));
        next=at;
    }

    unsafe bool ReadFrame()
    {
        var bytes=new Span<byte>((void*)Frame.GetPixels(),Frame.ByteCount);
        var input=process!.StandardOutput.BaseStream;
        int n=0;
        while(n<bytes.Length)
        {
            cancel.ThrowIfCancellationRequested();
            int got=input.Read(bytes[n..]);
            if(got==0)
            {
                cancel.ThrowIfCancellationRequested();
                process.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if(process.ExitCode!=0 || n!=0)
                    throw new InvalidDataException("背景解码中断。"+error!.GetAwaiter().GetResult().Trim());
                return false;
            }
            n+=got;
        }
        Frame.NotifyPixelsChanged();return true;
    }
    public SKBitmap Get(long requested)
    {
        cancel.ThrowIfCancellationRequested();
        long target=Math.Min(requested,knownEnd);
        if(served==target)return Frame;
        if(process==null || target<next || target-next>24)Seek(target);
        while(next<=target)
        {
            if(!ReadFrame())
            {
                // A container may end a few frames after its video stream.
                // Hold the last picture across that small padded interval.
                if(served==next-1 && served>=0){knownEnd=served;Close();return Frame;}
                if(target==0)throw new InvalidDataException("背景中没有可读取的画面。");
                // A seek past a short video stream must never return uninitialised pixels.
                Seek(Math.Max(0,target-Math.Max(2,media.Fps)));
                if(!ReadFrame())
                {
                    Seek(0);
                    if(!ReadFrame())throw new InvalidDataException("背景中没有可读取的画面。");
                    knownEnd=0;
                }
            }
            served=next++;
            if(knownEnd==0)break;
        }
        if(!media.Movie)Close();
        return Frame;
    }
    public void Dispose(){Close();Frame.Dispose();}
}
