using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace MusicBall;

public enum Arrangement { Original, Melody, Full }

// The original audio stays available for explicit backing-track playback.
// Instrument playback has no rendered audio file: it opens an ImpactStream.
public sealed class Track : IDisposable
{
    public const int Rate=44100;
    public readonly string? Source;
    readonly string raw;
    Analysis? analysis;
    Transcription? transcription;
    Synth? prepared;
    readonly Dictionary<Arrangement,List<Edit>> history=new();
    readonly Dictionary<Arrangement,Edit> baseline=new();
    List<Edit>? History=>history.GetValueOrDefault(Mode);
    public bool CanUndo=>History?.Count>0;
    public Edit? LastEdit=>History?.LastOrDefault()??baseline.GetValueOrDefault(Mode);
    public Score? BaseScore=>LastEdit?.Music??(Mode==Arrangement.Original ? null :
        Mode==Arrangement.Full ? transcription?.Poly : transcription?.Melody);
    public double Power {get;private set;}=1;
    public bool UseSource {get;set;}
    public bool CanBack=>!Native && LastEdit==null;
    public bool CollisionAudio=>Notes!=null && !(CanBack && UseSource);
    public string WavePath=>!CollisionAudio?raw:throw new InvalidOperationException("撞击发声不使用预录音轨。");
    public Analysis Data {get;private set;}=null!;
    public double Duration=>Data.Duration;
    public string Name=>Source==null?"星屑八音盒":Path.GetFileNameWithoutExtension(Source);
    public Score? Notes {get;private set;}
    public Arrangement Mode {get;private set;}
    public int Program {get;private set;}
    public bool Native {get;}
    public static bool IsMidi(string path)=>
        Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi" or ".rmi" || Score.HasMidiHeader(path);
    static string Temp()=>Path.Combine(Path.GetTempPath(), $"musicball-{Guid.NewGuid():N}.wav");

    Track(string? source)
    {
        Source=source;
        Native=source!=null && IsMidi(source);
        raw=Temp();
    }
    public static async Task<Track> LoadAsync(string? source,CancellationToken ct,
        Arrangement mode=Arrangement.Original,int program=10, Action<double>? progress=null)
    {
        var track=new Track(source);
        try
        {
            if(track.Native)
            {
                var score=await Task.Run(()=>Score.Read(source!,ct),ct).ConfigureAwait(false);
                track.transcription=new(score,score);
                await track.ChangeAsync(Arrangement.Full,program,ct,progress).ConfigureAwait(false);
                return track;
            }
            if(source!=null) await Media.DecodeAsync(source,track.raw,ct).ConfigureAwait(false);
            progress?.Invoke(.06);
            await Task.Run(()=>
            {
                var written=new List<Note>();
                var buffer=source==null ? Analysis.CreateDemo(Rate,written) : track.ReadMono(ct);
                if(source==null)
                {
                    var all=written.OrderBy(n=>n.Start).ToArray();
                    var tune=all.Where(n=>n.Channel==0).ToArray();
                    double length=buffer.Length/(double)Rate;
                    track.transcription=new(new(tune,length),new(all,length));
                    using WaveFileWriter file=new(track.raw,new WaveFormat(Rate,16,2));
                    short[] samples=new short[buffer.Length*2];
                    for(int i=0;i<buffer.Length;i++)
                        samples[2*i]=samples[2*i+1]=(short)(Math.Clamp(buffer[i],-1f,1f)*32767);
                    byte[] bytes=MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
                    file.Write(bytes,0,bytes.Length);
                }
                track.analysis=track.Data=Analysis.Analyze(buffer,Rate,ct);
                progress?.Invoke(.16);
                if(mode!=Arrangement.Original && source!=null) track.Transcribe(buffer,ct,v=>progress?.Invoke(.16+v*.66));
            },ct).ConfigureAwait(false);
            track.Program=program;
            if(mode!=Arrangement.Original && track.transcription!.Poly.Notes.Length!=0)
                await track.ChangeAsync(mode,program,ct,v=>progress?.Invoke(.82+v*.18)).ConfigureAwait(false);
            progress?.Invoke(1);
            return track;
        }
        catch {track.Dispose(); throw;}
    }

    float[] ReadMono(CancellationToken ct)
    {
        using var reader=new WaveFileReader(raw);
        if(reader.Length<4) throw new InvalidDataException("找不到可播放的音轨。");
        var buffer=GC.AllocateUninitializedArray<float>(checked((int)(reader.Length/4)));
        byte[] bytes=new byte[65536];
        int offset=0,n;
        double left=0,right=0,energy=0;
        while((n=reader.Read(bytes,0,bytes.Length))>0)
        {
            ct.ThrowIfCancellationRequested();
            var s=MemoryMarshal.Cast<byte,short>(bytes.AsSpan(0,n));
            for(int i=0;i<s.Length-1;i+=2)
            {
                int l=s[i],r=s[i+1];
                left+=(double)l*l; right+=(double)r*r; energy+=(l+r)*(double)(l+r);
                buffer[offset++]=(l+r)/65536f;
            }
        }
        if(energy<(left+right)*.05)
        {
            reader.Position=0; offset=0;
            while((n=reader.Read(bytes,0,bytes.Length))>0)
            {
                ct.ThrowIfCancellationRequested();
                var s=MemoryMarshal.Cast<byte,short>(bytes.AsSpan(0,n));
                for(int i=left>=right?0:1;i<s.Length;i+=2) buffer[offset++]=s[i]/32768f;
            }
        }
        return buffer;
    }

    void Transcribe(float[] pcm,CancellationToken token,Action<double>? report)
    {
        transcription=Transcription.FromPcm(pcm,analysis!,token,report);
    }

    public Task ChangeAsync(Arrangement mode,int program,CancellationToken ct,Action<double>? progress=null)
    {
        return Task.Run(()=>
        {
            if(Native) mode=Arrangement.Full;
            Score? chosen=null;
            Synth? instrument=null;
            if(mode!=Arrangement.Original)
            {
                if(transcription==null) Transcribe(ReadMono(ct),ct,p=>progress?.Invoke(p*.8));
                chosen=history.GetValueOrDefault(mode)?.LastOrDefault()?.Music ?? baseline.GetValueOrDefault(mode)?.Music ??
                    (mode==Arrangement.Full?transcription!.Poly:transcription!.Melody);
                if(chosen.Notes.Length==0) throw new InvalidDataException("未识别出有明确音高的音符，请使用原声模式或更换音乐。");
                instrument=new Synth(chosen,program,ct);
            }
            ct.ThrowIfCancellationRequested();
            Mode=mode;Program=program;
            SetMusic(chosen,instrument);
            progress?.Invoke(1);
        },ct);
    }

    void SetMusic(Score? music,Synth? bank)
    {
        prepared=bank;
        if(!CanBack) UseSource=false;
        Data=music==null?analysis! : analysis!=null && analysis.Duration==music.Duration ? analysis:Analysis.ForScore(music);
        Notes=music==null?null:Edits.Power(music,Power);
    }

    public void SetPower(double factor)
    {
        Power=Math.Clamp(factor,.2,1.8);
        if(BaseScore is { } music) Notes=Edits.Power(music,Power);
    }

    // A null edit undoes the last transaction. No visible state is touched
    // until the new instruments have been prepared successfully.
    public async Task CommitAsync(Edit? edit,CancellationToken ct)
    {
        if(BaseScore==null) throw new InvalidOperationException("请切到 MIDI 演奏模式。");
        if(!history.TryGetValue(Mode,out var list)) history[Mode]=list=new();
        if(edit==null && list.Count==0) return;
        var next=edit?.Music??(list.Count>=2?list[^2].Music:baseline.GetValueOrDefault(Mode)?.Music ??
            (Mode==Arrangement.Full?transcription!.Poly:transcription!.Melody));
        var bank=await Task.Run(()=>new Synth(next,Program,ct),ct);
        ct.ThrowIfCancellationRequested();
        if(edit==null)list.RemoveAt(list.Count-1);
        else
        {
            list.Add(edit);
            if(list.Count>24) {baseline[Mode]=list[0];list.RemoveAt(0);}
        }
        SetMusic(next,bank);
    }

    public ImpactStream OpenImpacts(Route plan,double from,double until)
    {
        if(!CollisionAudio || prepared==null || !ReferenceEquals(plan.Music,Notes))
            throw new InvalidOperationException("当前乐谱与碰撞路线不匹配。");
        return new ImpactStream(plan,prepared,from,until);
    }

    internal Track PreviewTrack(Score music)
    {
        var view=new Track(null){Program=Program,Mode=Arrangement.Full,Power=Power};
        var bank=ReferenceEquals(music,BaseScore) && prepared!=null ? prepared : new Synth(music,Program,CancellationToken.None);
        view.SetMusic(music,bank);
        return view;
    }

    public void SaveScore(string path,double start,double end)
    {
        CheckDestination(path);
        if(Notes==null) throw new InvalidOperationException("请先切换到主旋律或多声部模式。");
        var markers=LastEdit?.Clips??BaseScore?.Markers;
        var score=Notes with {Markers=markers};
        if(start==0 && end>=score.Duration) score.Write(path,Program);
        else
        {
            var slice=Edits.Excerpt(score,start,end);
            var parts=markers?.Where(c=>c.End>start && c.Start<end)
                .Select(c=>c with {Start=Math.Max(0,c.Start-start),End=Math.Min(end,c.End)-start}).ToArray();
            (slice with {Markers=parts}).Write(path,Program);
        }
    }

    void CheckDestination(string path)
    {
        if(Source!=null && Path.GetFullPath(Source).Equals(Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase))
            throw new IOException("请另存为新文件，保留原始素材。");
    }

    public async Task RenderAsync(string destination, Route plan, Settings cfg, int width, int fps,
        double start, double end, Action<double> progress, CancellationToken ct)
    {
        CheckDestination(destination);
        int height=width*16/9;
        if(cfg.Wide)(width,height)=(height,width);
        if(cfg.Background is { } wall && string.Equals(Path.GetFullPath(destination),
            Path.GetFullPath(wall.FileName),StringComparison.OrdinalIgnoreCase))
            throw new IOException("请选择新的导出文件名，保留背景素材。");
        using var scene=new Scene(plan,cfg){StopToken=ct};
        scene.SetRange(start,end);
        double tail=cfg.Stage==0?0:Math.Max(0,scene.Finish-end);
        // Never advance the scene to a future collision for frame rounding.
        // The pre-lighting preference changes only the unplayed pad's color.
        double FrameTime(double t)=>tail>0?t:Math.Min(Math.BitDecrement(end),t);
        string? bounce=null;
        try
        {
            // FFmpeg needs a seekable soundtrack. Simulate precisely the selected
            // passage (no attacks or tails from before its first collision).
            if(CollisionAudio)
            {
                bounce=Temp();
                await Task.Run(()=>{
                    var simulation=OpenImpacts(plan,start,end);
                    simulation.WriteWav(bounce,p=>progress(.09*p),ct);
                    if(simulation.Strikes!=plan.CountIn(start,end))
                        throw new InvalidDataException("短板与弹球未能全部接触，请重新规划路线。");
                },ct).ConfigureAwait(false);
            }
            double origin=bounce==null?0:start;
            await Media.EncodeAsync(bounce??raw,destination,width,height,fps,start-origin,end-start,
                (ptr,t)=>scene.Frame(ptr,width,height,FrameTime(t+origin),start),
                p=>progress(bounce==null?p:.09+.91*p),ct,tail).ConfigureAwait(false);
        }
        finally {if(bounce!=null)DeleteTemp(bounce);}
    }
    static void DeleteTemp(string wav)
    {
        try {File.Delete(wav);} catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
    public void Dispose() {prepared=null; DeleteTemp(raw);}
}
