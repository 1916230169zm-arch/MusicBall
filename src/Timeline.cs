namespace MusicBall;

public sealed record Clip(double Start,double End,string Name,int Color)
{
    public double Duration=>End-Start;
}

// Clips partition the whole score, including rests. A cut is only a marker:
// moving or removing material is what actually breaks a sustained note.
public sealed record Timeline(Score Music,Clip[] Clips)
{
    public static Timeline Open(Score score,Edit? last,string name)
    {
        Edits.CheckedScore(score.Notes,score.Duration);
        if(last?.Music==score && last.Clips is { Length:>0 } saved)
            return new(score,[..saved]);
        if(score.Markers is {Length:>0} markers)return new(score,[..markers]);
        return new(score,[new(0,score.Duration,name,0)]);
    }

    Clip At(int index)=> (uint)index<(uint)Clips.Length ? Clips[index] :
        throw new ArgumentException("请先选中一个片段。");

    double Snap(double time)
    {
        // Overlay also resolves each incoming note against cuts in silent passages.
        int lo=0,hi=Clips.Length;
        while(lo<hi)
        {
            int i=(lo+hi)/2;
            if(Math.Abs(Clips[i].End-time)<1e-9) return Clips[i].End;
            if(Clips[i].End<time) lo=i+1; else hi=i;
        }
        return Edits.Snap(Music,time);
    }

    public Timeline Split(double at)
    {
        at=Snap(at);
        int i=Array.FindIndex(Clips,c=>c.Start<at && at<c.End);
        if(i<0) throw new ArgumentException("请把播放头移到片段内部再分割。");
        var c=Clips[i];
        var parts=Clips.ToList();
        parts[i]=c with {End=at};
        parts.Insert(i+1,c with {Start=at});
        return new(Music,parts.ToArray());
    }

    public Timeline Join(int left)
    {
        var a=At(left);
        if(left+1>=Clips.Length) throw new ArgumentException("右侧没有可拼接的片段。");
        var b=Clips[left+1];
        var parts=Clips.ToList();
        parts[left]=a with {End=b.End,Name=a.Name==b.Name?a.Name:"拼接片段",Color=a.Color==b.Color?a.Color:0};
        parts.RemoveAt(left+1);
        return new(Music,parts.ToArray());
    }

    public Timeline Move(int index,int targetGap)
    {
        var c=At(index);
        if((uint)targetGap>(uint)Clips.Length) throw new ArgumentException("请拖到片段之间或时间线两端。");
        if(targetGap>index) targetGap--;
        if(targetGap==index) return this;
        var parts=Clips.ToList();
        parts.RemoveAt(index);
        parts.Insert(targetGap,c);
        return Arrange(parts,Music.Duration);
    }

    public Timeline Delete(int index)
    {
        var c=At(index);
        var parts=Clips.ToList();
        parts.RemoveAt(index);
        return Arrange(parts,Music.Duration-c.Duration);
    }

    public Timeline Duplicate(int index)
    {
        var c=At(index);
        var parts=Clips.ToList();
        parts.Insert(index+1,c);
        return Arrange(parts,Music.Duration+c.Duration);
    }

    public Timeline Trim(int index,double from,double to)
    {
        var c=At(index);
        from=Snap(from);
        to=Snap(to);
        if(from<c.Start || to>c.End || from>=to)
            throw new ArgumentException("修剪范围须在所选片段内，结束时间须晚于开始时间。");
        if(from==c.Start && to==c.End) return this;
        var parts=Clips.ToList();
        parts[index]=c with {Start=from,End=to};
        return Arrange(parts,Music.Duration-c.Duration+(to-from));
    }

    // Each run of adjacent source clips is copied together. Map the markers
    // and the notes through the same translation, including at exact seams.
    Timeline Arrange(List<Clip> parts,double duration)
    {
        var notes=new List<Note>(Music.Notes.Length);
        double cursor=0;
        for(int first=0;first<parts.Count;)
        {
            int last=first;
            while(last+1<parts.Count && parts[last].End==parts[last+1].Start) last++;
            double from=parts[first].Start,to=parts[last].End;
            double Shift(double t)=>t==to && last==parts.Count-1 ? duration :
                cursor==from ? t : cursor+(t-from);

            var keys=Music.Notes;
            for(int i=Edits.FirstAtOrAfter(keys,from);i<keys.Length && keys[i].Start<to;i++)
            {
                var n=keys[i];
                notes.Add(n with {Start=Shift(n.Start),End=Shift(Math.Min(n.End,to))});
            }
            for(int j=first;j<=last;j++)
            {
                var c=parts[j];
                parts[j]=c with {Start=Shift(c.Start),End=Shift(c.End)};
            }
            cursor=parts[last].End;
            first=last+1;
        }
        return new(Edits.CheckedScore(notes.ToArray(),duration),parts.ToArray());
    }

    public Timeline Insert(double at,double until,Score clip,InsertMode mode,double factor,int program,
        int transpose,string label,int color)
    {
        var edit=Edits.Add(Music,clip,at,until,mode,factor,program,transpose,label,Snap);
        if(mode==InsertMode.Overlay)
            return new(edit.Music,Mark(edit.From,edit.To,label,color));

        var parts=new List<Clip>();
        foreach(var c in Clips)
            if(c.Start<edit.From) parts.Add(c with {End=Math.Min(c.End,edit.From)});
        parts.Add(new(edit.From,edit.To,label,color));
        double cut=mode==InsertMode.Replace ? Snap(until) : edit.From;
        double Shift(double t)=>edit.To+(t-cut);
        foreach(var c in Clips)
            if(c.End>cut) parts.Add(c with {Start=Shift(Math.Max(c.Start,cut)),End=Shift(c.End)});
        return new(edit.Music,parts.ToArray());
    }

    public Timeline Adjust(double from,double to,double factor,int program,int transpose)
    {
        var edit=Edits.Region(Music,Snap(from),Snap(to),factor,program,transpose);
        return new(edit.Music,Mark(edit.From,edit.To,null,4));
    }

    // Overlays and local effects keep all existing cuts inside the marked range.
    Clip[] Mark(double from,double to,string? label,int color)
    {
        var parts=new List<Clip>();
        foreach(var c in Clips)
        {
            if(c.End<=from || c.Start>=to) {parts.Add(c);continue;}
            if(c.Start<from) parts.Add(c with {End=from});
            parts.Add(new(Math.Max(c.Start,from),Math.Min(c.End,to),label??c.Name,color));
            if(c.End>to) parts.Add(c with {Start=to});
        }
        if(to>Music.Duration)
        {
            if(from==Music.Duration) parts.Add(new(from,to,label!,color));
            else parts[^1]=parts[^1] with {End=to};
        }
        return parts.ToArray();
    }
}
