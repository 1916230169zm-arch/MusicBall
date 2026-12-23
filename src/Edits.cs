namespace MusicBall;

// All edits work on unscaled note velocities. Master force is applied only
// at the output of the editor, so returning it to 100% is lossless.
public enum InsertMode { Insert, Overlay, Replace }
public sealed record Edit(Score Music,double From,double To,string Label)
{
    public Clip[]? Clips {get;init;}
}

public static class Edits
{
    internal static int FirstAtOrAfter(Note[] keys,double t)
    {
        int lo=0,hi=keys.Length;
        while(lo<hi)
        {
            int i=(lo+hi)/2;
            if(keys[i].Start<t) lo=i+1; else hi=i;
        }
        return lo;
    }

    // UI times are displayed with ten fractional digits. Restore the exact
    // boundary of a nearby beat instead of splitting it into a micro-note.
    internal static double Snap(Score score,double t)
    {
        if(!double.IsFinite(t)) throw new ArgumentException("请输入有效的时间。");
        if(t>score.Duration-1e-9 && t<=score.Duration+1e-7) return score.Duration;
        if(Math.Abs(t)<1e-9) return 0;
        var keys=score.Notes;
        int lo=FirstAtOrAfter(keys,t);
        if(lo>0 && (lo==keys.Length || t-keys[lo-1].Start<keys[lo].Start-t)) lo--;
        return lo<keys.Length && Math.Abs(keys[lo].Start-t)<1e-9?keys[lo].Start:t;
    }

    internal static Score CheckedScore(Note[] notes,double length)
    {
        if(notes.Length==0) throw new ArgumentException("请至少保留一个发声的音符。");
        if(notes.Length>200_000) throw new ArgumentException("编辑后超过 20 万个音符，请缩短片段。");
        // Score.Read allows an 80 ms tail, but Score.Write limits the last attack to one hour.
        if(!double.IsFinite(length) || length<=0 || length>3600.08+1e-7 || notes[^1].Start>3600+1e-7)
            throw new ArgumentException("编辑后的总时长不能超过 1 小时，请缩短片段。");
        return new(notes,length);
    }
    public static Score Power(Score score,double factor)
    {
        if(factor==1) return score;
        return new(score.Notes.Select(n=>Scale(n,factor)).ToArray(),score.Duration);
    }
    static Note Scale(Note n,double factor)=>n with{Velocity=Math.Clamp((int)Math.Round(n.Velocity*factor),1,127)};

    // -2 leaves each instrument intact, -1 follows the master instrument.
    static Note Adjust(Note n,double factor,int program,int transpose)
    {
        var updated=Scale(n,factor);
        if(n.Channel==9) return updated;
        return updated with { Program=program==-2?n.Program:program, Pitch=Math.Clamp(n.Pitch+transpose,0,127) };
    }

    public static Edit Region(Score score,double from,double to,double factor,int program,int transpose)
    {
        from=Snap(score,from);to=Snap(score,to);
        if(from<0 || to>score.Duration || from>=to) throw new ArgumentException("请检查选段起止时间。");
        var keys=score.Notes.ToArray();
        int count=0;
        for(int i=0;i<keys.Length;i++)
        {
            if(keys[i].Start<from || keys[i].Start>=to)continue;
            keys[i]=Adjust(keys[i],factor,program,transpose);
            count++;
        }
        if(count==0) throw new ArgumentException("这段时间内没有碰撞点，请扩大选段。");
        return new(new(keys,score.Duration),from,to,$"调整了 {count} 个音符");
    }

    public static Edit Add(Score score,Score clip,double at,double until,InsertMode mode,
        double factor,int program,int transpose,string label)
        =>Add(score,clip,at,until,mode,factor,program,transpose,label,t=>Snap(score,t));

    internal static Edit Add(Score score,Score clip,double at,double until,InsertMode mode,
        double factor,int program,int transpose,string label,Func<double,double> snap)
    {
        at=snap(at);
        if(mode==InsertMode.Replace) until=snap(until);
        if(!Enum.IsDefined(mode) || at<0 || at>score.Duration || clip.Notes.Length==0 ||
            !double.IsFinite(clip.Duration) || clip.Duration<=0)
            throw new ArgumentException("请检查插入位置和乐句。");
        if(mode==InsertMode.Replace && (until<=at || until>score.Duration))
            throw new ArgumentException("请先选定要替换的一段。");
        double cut=mode==InsertMode.Replace?until:at;
        double end=at+clip.Duration;
        if(mode==InsertMode.Overlay) end=snap(end);
        if(end<=at) throw new ArgumentException("插入的片段太短，请扩大选段。");
        double ShiftTime(double time)=>end+(time-cut);
        double length=mode==InsertMode.Overlay?Math.Max(score.Duration,end):ShiftTime(score.Duration);
        var notes=new List<Note>(score.Notes.Length+clip.Notes.Length);
        foreach(var n in score.Notes)
        {
            if(mode==InsertMode.Overlay) notes.Add(n);
            else if(n.Start<at) notes.Add(n.End>at ? n with {End=at}:n);
            else if(n.Start>=cut) notes.Add(n with{Start=ShiftTime(n.Start),End=ShiftTime(n.End)});
        }
        foreach(var n in clip.Notes)
        {
            var v=Adjust(n,factor,program,transpose);
            double start=at+v.Start, stop=Math.Min(at+v.End,end);
            if(mode==InsertMode.Overlay)
            {
                // Route groups chords by exact onset. Align e.g. 0.1 + 0.2 with 0.3.
                double snapped=snap(start);
                if(snapped>=at && snapped<stop) start=snapped;
            }
            if(start<at || stop<=start) throw new ArgumentException("插入的片段中有无效的音符，请重新选段。");
            notes.Add(v with{Start=start,End=stop});
        }
        return new(CheckedScore(notes.OrderBy(n=>n.Start).ToArray(),length),at,end,label);
    }

    public static Score Excerpt(Score music,double from,double to)
    {
        from=Snap(music,from);to=Snap(music,to);
        if(from<0 || from>=to || to>music.Duration) throw new ArgumentException("片段的起止时间无效。");
        var notes=music.Notes.Where(n=>n.Start>=from && n.Start<to)
            .Select(n=>n with{Start=n.Start-from,End=Math.Min(to,n.End)-from}).ToArray();
        if(notes.Length==0) throw new ArgumentException("选段中没有可用音符。");
        return new(notes,to-from);
    }
}
