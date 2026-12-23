using System.Buffers.Binary;
using System.IO;
using System.Threading;

namespace MusicBall;

public readonly record struct Note(double Start, double End, int Pitch, int Velocity, int Channel = 0, int Program = -1);

public sealed record Score(Note[] Notes, double Duration)
{
    // Standard MIDI marker messages retain clip joins without writing local
    // source paths or personal filenames to a shared score.
    public Clip[]? Markers {get;init;}
    static ReadOnlySpan<byte> MarkerPrefix=>"MusicBallClip:"u8;
    const int MaxSeconds = 3600;
    const int MaxNotes = 200_000;
    const double MinTail = .08;

    // Order keeps simultaneous events stable, including pedal changes and re-articulations.
    readonly record struct MidiEvent(long Tick, int Order, int Track, int Status, int A, int B, int Program, int Port=0);
    MidiClock? OriginalClock {get;init;}

    // Sequencer-specific tag (non-commercial ID, "MBP", version 1) + channel and pitch.
    // The instrument itself always comes from a standard MIDI program change.
    static ReadOnlySpan<byte> LocalProgramTag => [0x7D, (byte)'M', (byte)'B', (byte)'P', 1];

    // Drag-and-drop only probes the signature. Full structural validation
    // remains in Read, with cancellation and the normal resource limits.
    public static bool HasMidiHeader(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, bufferSize:1);
            Span<byte> header = stackalloc byte[12];
            var data = header[..file.ReadAtLeast(header, header.Length, throwOnEndOfStream:false)];
            return data.StartsWith("MThd"u8) || IsRmid(data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                                  or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    static bool IsRmid(ReadOnlySpan<byte> data) => data.Length>=12 &&
        data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("RMID"u8);

    // A RIFF MIDI file stores the complete SMF in its little-endian
    // "data" chunk. Optional INFO and display chunks may precede it.
    static ReadOnlySpan<byte> Unwrap(ReadOnlySpan<byte> bytes, CancellationToken ct)
    {
        if (!IsRmid(bytes)) return bytes;
        int size=BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        if (size<4 || size>bytes.Length-8) throw Corrupt();
        var rest=bytes.Slice(12,size-4);
        while(rest.Length>=8)
        {
            ct.ThrowIfCancellationRequested();
            int length=BinaryPrimitives.ReadInt32LittleEndian(rest[4..]);
            if ((uint)length>(uint)(rest.Length-8)) throw Corrupt();
            if(rest.StartsWith("data"u8)) return rest.Slice(8,length);
            int skip=8+length+(length&1);
            if (skip>rest.Length) throw Corrupt();
            rest=rest[skip..];
        }
        throw Corrupt();
    }

    public static Score Read(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!File.Exists(path)) throw new FileNotFoundException("找不到 MIDI 文件，请检查文件路径。", path);
        using var file = File.OpenRead(path);
        if (file.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("MIDI 文件超过 32 MB，请先分段。");
        byte[] bytes = GC.AllocateUninitializedArray<byte>((int)file.Length);
        for (int p = 0; p < bytes.Length;)
        {
            ct.ThrowIfCancellationRequested();
            int n = file.Read(bytes, p, Math.Min(65536, bytes.Length - p));
            if (n == 0) throw Corrupt();
            p += n;
        }
        var reader = new MidiReader(Unwrap(bytes,ct));
        if (!reader.Take(4).SequenceEqual("MThd"u8))
            throw new InvalidDataException("无法识别 MIDI 文件，请选择标准的 .mid、.midi 或 .rmi 文件。");
        var header = new MidiReader(reader.Chunk());
        int format = header.Word(), tracks = header.Word(), division = header.Word();
        if (format > 1)
            throw new InvalidDataException("请将 MIDI 文件另存为标准格式 0 或 1 后再导入。");
        if (tracks == 0 || (format == 0 && tracks != 1) || division == 0) throw Corrupt();

        var events = new List<MidiEvent>();
        long lastTick = 0;
        for (int track = 0; track < tracks;)
        {
            ct.ThrowIfCancellationRequested();
            bool isTrack = reader.Take(4).SequenceEqual("MTrk"u8);
            var chunk = reader.Chunk();
            if (!isTrack) continue; // The standard allows extra, unrecognized chunks.
            long tail = ReadTrack(new MidiReader(chunk), track++, events, ct);
            lastTick = Math.Max(lastTick, tail);
        }
        ct.ThrowIfCancellationRequested();
        events.Sort((x, y) => x.Tick != y.Tick ? x.Tick.CompareTo(y.Tick) : x.Order.CompareTo(y.Order));
        return BuildScore(events, division, lastTick, ct);
    }

    static long ReadTrack(MidiReader r, int track, List<MidiEvent> events, CancellationToken ct)
    {
        int running = 0, port = 0;
        long tick = 0;
        var programs = new int[16];
        (int Channel, int Pitch) pending = (-1, -1);
        while (!r.Empty)
        {
            ct.ThrowIfCancellationRequested();
            int delta = r.Variable();
            tick += delta;
            var marked = pending;
            pending = (-1, -1); // Only the very next note-on at this tick can be marked.
            int status = r.Peek() >= 0x80 ? r.Byte() : running;
            if (status == 0) throw Corrupt();
            running = status < 0xF0 ? status : 0;
            int a, b, localProgram = -1;
            if (status == 0xFF)
            {
                int type = r.Byte();
                var data = r.Take(r.Variable());
                if (type == 0x2F)
                {
                    if (data.Length != 0) throw Corrupt();
                    break;
                }
                if (type == 0x7F && data.Length == LocalProgramTag.Length + 2 && data.StartsWith(LocalProgramTag))
                    pending = (data[^2], data[^1]);
                if (type==0x21 && data.Length==1) port=data[0];
                if(type==6 && data.Length==MarkerPrefix.Length+1 && data.StartsWith(MarkerPrefix)
                    && data[^1] is >=48 and <=52 && events.Count<1_000_000)
                    events.Add(new(tick,events.Count,track,-1,data[^1]-48,0,-1));
                if (type != 0x51) continue;
                if (data.Length != 3) throw Corrupt();
                a = data[0] << 16 | data[1] << 8 | data[2];
                if (a == 0) throw Corrupt();
                b = 0;
            }
            else if (status is 0xF0 or 0xF7)
            {
                r.Take(r.Variable());
                continue;
            }
            else
            {
                if (status >= 0xF0) throw Corrupt();
                int kind = status >> 4;
                a = r.Byte();
                b = kind is 12 or 13 ? 0 : r.Byte();
                if (a >= 128 || b >= 128) throw Corrupt();
                int channel = status & 15;
                if (kind == 12) programs[channel] = a;
                if (kind == 9 && channel != 9 && delta == 0 && marked == (channel, a))
                    localProgram = programs[channel];
                if (kind != 8 && kind != 9 && !(kind == 11 && a is 64 or 66 or 120 or 121 or >= 123))
                    continue;
            }
            if (events.Count >= 1_000_000)
                throw new InvalidDataException("MIDI 事件过多，请先分段。");
            events.Add(new(tick, events.Count, track, status, a, b, localProgram, port));
        }
        return tick;
    }

    // Accumulate integer microseconds * PPQ across tempo changes. Rounding
    // each prior segment to seconds would drift on long automated ramps.
    // SMPTE -29 uses the exact rational 30000/1001 frame rate.
    sealed class MidiClock
    {
        public readonly record struct Point(long Tick,long Units,int Step);
        public readonly List<Point> Points=[];
        public readonly int Division;
        public readonly long? EndTick;
        public bool Smpte => (Division & 0x8000)!=0;
        readonly long denominator;
        public MidiClock(int division,long? endTick=null)
        {
            Division=division;
            EndTick=endTick;
            int step=500_000;
            denominator=1_000_000L*division;
            if (Smpte)
            {
                int frames=256-(division>>8), ticksPerFrame=division&255;
                if (frames is not (24 or 25 or 29 or 30) || ticksPerFrame==0) throw Corrupt();
                denominator=(frames==29?30000:frames)*ticksPerFrame;
                step=frames==29?1001:1;
            }
            Points.Add(new(0,0,step));
        }
        long Units(long tick)
        {
            var p=Points[^1];
            Int128 value=p.Units+(Int128)(tick-p.Tick)*p.Step;
            if (value>(MaxSeconds+1)*denominator)
                throw new InvalidDataException("MIDI 时长超过 1 小时，请先分段。");
            return (long)value;
        }
        public double Seconds(long tick) => Units(tick)/(double)denominator;
        public void Tempo(long tick,int tempo)
        {
            if (Smpte || tempo==Points[^1].Step) return;
            Point p=new(tick,Units(tick),tempo);
            if (tick==Points[^1].Tick) Points[^1]=p;
            else Points.Add(p);
        }
        public long Tick(double seconds)
        {
            double value=seconds*denominator;
            int lo=0,hi=Points.Count;
            while(lo+1<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(Points[mid].Units<=value) lo=mid;
                else hi=mid;
            }
            var p=Points[lo];
            return p.Tick+(long)Math.Round((value-p.Units)/p.Step);
        }
    }
    static Score BuildScore(List<MidiEvent> events, int division, long lastTick, CancellationToken ct)
    {
        var clock=new MidiClock(division,lastTick);
        var notes = new List<Note>();
        var channels = new Dictionary<int,ChannelState>();
        void Finish(int index, double time)
        {
            var note = notes[index];
            notes[index] = note with { End = time > note.Start ? time : note.Start + MinTail };
        }
        void Release(ChannelState state,int i,double time)
        {
            if(i<state.SostenutoAt)state.Latched.Add(i);
            else if(state.Pedal)state.Held.Add(i);
            else Finish(i,time);
        }
        void Flush(List<int> held,double time)
        {
            foreach(int i in held)Finish(i,time);
            held.Clear();
        }
        var markers=new List<(double Time,int Color)>();
        foreach (var e in events)
        {
            ct.ThrowIfCancellationRequested();
            double time = clock.Seconds(e.Tick);
            if(e.Status==-1)
            {
                if(markers.Count<20000 && (markers.Count==0 || time>markers[^1].Time))markers.Add((time,e.A));
                continue;
            }
            if (e.Status == 0xFF)
            {
                clock.Tempo(e.Tick,e.A);
                continue;
            }
            int channel = e.Status & 15;
            int address=e.Port*16+channel;
            if (!channels.TryGetValue(address,out var state)) channels.Add(address,state=new());
            if ((e.Status >> 4) == 9 && e.B != 0)
            {
                if (notes.Count >= MaxNotes)
                    throw new InvalidDataException("MIDI 音符超过 20 万个，请先分段。");
                state.Press(e.Track,e.A,notes.Count);
                notes.Add(new(time, 0, e.A, e.B, channel, e.Program));
            }
            else if ((e.Status >> 4) is 8 or 9)
            {
                int i=state.Lift(e.Track,e.A);
                if(i>=0)Release(state,i,time);
            }
            else
            {
                // All Sound Off bypasses the pedal. All Notes Off respects it.
                if (e.A == 64)
                {
                    state.Pedal=e.B>=64;
                    if(!state.Pedal)Flush(state.Held,time);
                }
                if (e.A == 66)
                {
                    // The note index is monotonic. Only key releases from
                    // before this boundary can join the sostenuto latch.
                    if (e.B>=64)
                    {
                        if(state.SostenutoAt<0)state.SostenutoAt=notes.Count;
                        continue;
                    }
                    state.SostenutoAt=-1;
                    if(state.Pedal)
                    {
                        state.Held.AddRange(state.Latched);
                        state.Latched.Clear();
                    }
                    else Flush(state.Latched,time);
                }
                if (e.A is 120 or 121)
                {
                    if(e.A==121){state.Pedal=false;state.SostenutoAt=-1;}
                    Flush(state.Held,time);
                    Flush(state.Latched,time);
                }
                if (e.A == 120 || e.A >= 123)
                {
                    foreach (var queue in state.Down.Values)
                    foreach (int i in queue)
                    {
                        if(e.A==120)Finish(i,time);
                        else Release(state,i,time);
                    }
                    state.Clear();
                }
            }
        }
        if (notes.Count == 0) throw new InvalidDataException("MIDI 文件中没有可播放的音符。");
        double duration = clock.Seconds(lastTick);
        // Allow re-import of a short final note whose display tail crosses the one-hour limit.
        if (Math.Max(duration, notes[^1].Start + MinTail) > MaxSeconds + MinTail + 1e-7)
            throw new InvalidDataException("MIDI 时长超过 1 小时，请先分段。");
        for (int i = 0; i < notes.Count; i++)
            if (notes[i].End == 0) Finish(i, duration);
        duration=Math.Max(duration,notes[^1].Start+MinTail);
        Clip[]? clips=null;
        if(markers.Count>0 && markers[0].Time==0 && markers[^1].Time<duration)
        {
            string[] titles=["原曲","双排快弹","导入素材","乐句","调整片段"];
            clips=markers.Select((m,i)=>new Clip(m.Time,i+1<markers.Count?markers[i+1].Time:duration,titles[m.Color],m.Color)).ToArray();
        }
        return new(notes.ToArray(),duration) {Markers=clips,OriginalClock=clock};
    }

    sealed class ChannelState
    {
        // Same-pitch stacks are paired FIFO within the original track.
        // A release on a different track may still address the same port,
        // channel and pitch. Keep a merged queue for that case.
        public readonly Dictionary<(int Track, int Pitch), Queue<int>> Down = new();
        readonly Dictionary<int,Queue<(int Track,int Id)>> byPitch = new();
        public readonly List<int> Held = new();
        public bool Pedal;
        public readonly List<int> Latched = new();
        public int SostenutoAt=-1;

        public void Press(int track,int pitch,int index)
        {
            if(!Down.TryGetValue((track,pitch),out var q))Down.Add((track,pitch),q=new());
            q.Enqueue(index);
            if(!byPitch.TryGetValue(pitch,out var merged))byPitch.Add(pitch,merged=new());
            merged.Enqueue((track,index));
        }
        public int Lift(int track,int pitch)
        {
            if(!byPitch.TryGetValue(pitch,out var merged))return -1;
            if(!Down.ContainsKey((track,pitch)))track=merged.Peek().Track;
            var queue=Down[(track,pitch)];
            int i=queue.Dequeue();
            if(queue.Count==0)Down.Remove((track,pitch));
            while(merged.TryPeek(out var item))
            {
                if(Down.TryGetValue((item.Track,pitch),out var q) && q.Peek()==item.Id)break;
                merged.Dequeue();
            }
            if(merged.Count==0)byPitch.Remove(pitch);
            return i;
        }
        public void Clear(){Down.Clear();byPitch.Clear();}
    }

    public void Write(string path, int program, double start = 0, double? end = null)
    {
        double stop = end ?? Duration;
        if (!double.IsFinite(start + stop) || start < 0 || start >= stop || stop - start > MaxSeconds + MinTail + 1e-7)
            throw new ArgumentException("请选择有效的 MIDI 导出区间，最长 1 小时。");
        if ((uint)program > 127) throw new ArgumentException("MIDI 乐器编号应为 0 到 127。");

        // Direct, complete MIDI imports retain their source tempo map or
        // SMPTE clock. Edited and cropped music uses 60,000 ticks/second
        // so both milliseconds and 30/60 fps frame boundaries are exact.
        var clock=start==0 && stop==Duration && OriginalClock!=null?OriginalClock:new MidiClock(30000);
        long Tick(double t) => clock.Tick(t-start);
        var events = new List<(long Tick, bool On, int Order, int Channel, int Pitch, int Velocity, int Program)>();
        var busy = new long[16, 128];
        var soundingUntil = new long[16];
        var programs = new int[16];
        foreach (var note in Notes.OrderBy(n => n.Start))
        {
            if (note.End <= start || note.Start >= stop) continue;
            if (events.Count >= MaxNotes * 2)
                throw new InvalidDataException("MIDI 音符超过 20 万个，请先分段。");
            if (note.Start - start > MaxSeconds + 1e-7)
                throw new InvalidDataException("MIDI 时长超过 1 小时，请先分段。");
            int ch = note.Channel, pitch = note.Pitch;
            if (!double.IsFinite(note.Start + note.End) || note.End <= note.Start ||
                (uint)ch > 15 || (uint)pitch > 127 || note.Velocity is < 1 or > 127 || note.Program is < -1 or > 127)
                throw new InvalidDataException("乐谱中有无效的音符，请重新导入。");
            long on = Tick(Math.Max(start, note.Start));
            long off = Math.Max(on + 1, Tick(Math.Min(stop, note.End)));
            // Keep unisons and simultaneous instruments separate. Never repurpose the drum channel.
            if (ch != 9)
            {
                int voice = note.Program < 0 ? program : note.Program;
                if (busy[ch, pitch] > on || (soundingUntil[ch] > on && programs[ch] != voice))
                {
                    // Prefer a matching chord, then an idle channel. At capacity, avoid unisons first.
                    int best = -1;
                    for (int c = 0; c < 16; c++)
                    {
                        if (c == 9 || busy[c, pitch] > on) continue;
                        if (soundingUntil[c] > on && programs[c] == voice) { best = c; break; }
                        if (best < 0 || soundingUntil[c] < soundingUntil[best]) best = c;
                    }
                    if (best >= 0) ch = best;
                }
                programs[ch] = voice;
                soundingUntil[ch] = Math.Max(soundingUntil[ch], off);
                busy[ch, pitch] = Math.Max(busy[ch, pitch], off);
            }
            events.Add((on, true, events.Count, ch, pitch, note.Velocity, note.Program));
            events.Add((off, false, events.Count, ch, pitch, 0, -1));
        }
        if (events.Count == 0) throw new InvalidDataException("选段中没有可导出的 MIDI 音符。");
        if(Markers!=null)
            foreach(var clip in Markers)
                if(clip.End>start && clip.Start<stop && Tick(Math.Max(start,clip.Start))<Tick(stop))
                    events.Add((Tick(Math.Max(start,clip.Start)),false,events.Count,-1,0,0,Math.Clamp(clip.Color,0,4)));
        events.Sort(); // Note-off before note-on at a shared boundary, then source order.

        using var midi = new MemoryStream();
        midi.Write("MThd"u8);
        midi.Write([0, 0, 0, 6, 0, 0, 0, 1, (byte)(clock.Division >> 8), (byte)clock.Division]);
        midi.Write("MTrk"u8);
        midi.Write([0, 0, 0, 0]);
        int trackStart = (int)midi.Position;
        Array.Fill(programs, -1);
        long previous = 0;
        int nextTempo=clock.Smpte?clock.Points.Count:0;
        void Advance(long tick)
        {
            // After pruning non-note messages a gap may exceed the maximum
            // four-byte delta. Empty text events keep it legal in SMF.
            const int maxDelta=0x0fffffff;
            while (tick-previous>maxDelta)
            {
                WriteVariable(midi,maxDelta);
                midi.Write([0xff,0x01,0]);
                previous+=maxDelta;
            }
            WriteVariable(midi,(int)(tick-previous));
            previous=tick;
        }
        void WriteTempos(long until)
        {
            while(nextTempo<clock.Points.Count && clock.Points[nextTempo].Tick<=until)
            {
                var p=clock.Points[nextTempo++];
                Advance(p.Tick);
                midi.Write([0xff,0x51,3,(byte)(p.Step>>16),(byte)(p.Step>>8),(byte)p.Step]);
            }
        }
        foreach (var e in events)
        {
            WriteTempos(e.Tick);
            Advance(e.Tick);
            if(e.Channel==-1)
            {
                midi.Write([0xff,0x06,(byte)(MarkerPrefix.Length+1)]);
                midi.Write(MarkerPrefix);midi.WriteByte((byte)(48+e.Program));
                continue;
            }
            if (e.On && e.Channel != 9)
            {
                int voice = e.Program < 0 ? program : e.Program;
                if (programs[e.Channel] != voice)
                {
                    midi.Write([(byte)(0xC0 | e.Channel), (byte)voice, 0]);
                    programs[e.Channel] = voice;
                }
                // Mark even overrides equal to the current default so future edits preserve them.
                if (e.Program >= 0)
                {
                    midi.Write([0xFF, 0x7F, (byte)(LocalProgramTag.Length + 2)]);
                    midi.Write(LocalProgramTag);
                    midi.Write([(byte)e.Channel, (byte)e.Pitch, 0]);
                }
            }
            midi.Write([(byte)((e.On ? 0x90 : 0x80) | e.Channel), (byte)e.Pitch, (byte)e.Velocity]);
        }
        // Preserve the physical EOT tick. The 80 ms display tail added on
        // read may fall between ticks and must not grow on each export.
        long finalTick=Math.Max(clock.EndTick??Tick(stop),previous);
        WriteTempos(finalTick);
        Advance(finalTick);
        midi.Write([0xFF, 0x2F, 0]);
        var bytes = midi.GetBuffer().AsSpan(0, (int)midi.Length);
        BinaryPrimitives.WriteInt32BigEndian(bytes[(trackStart - 4)..], bytes.Length - trackStart);

        path = Path.GetFullPath(path);
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $".musicball-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    static void WriteVariable(Stream output, int value)
    {
        Span<byte> data = stackalloc byte[4];
        int i = 3;
        data[i] = (byte)(value & 127);
        while ((value >>= 7) > 0) data[--i] = (byte)(0x80 | (value & 127));
        output.Write(data[i..]);
    }

    static InvalidDataException Corrupt() => new("MIDI 文件不完整或事件格式错误，请检查原文件。");

    ref struct MidiReader(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> remaining = data;
        public bool Empty => remaining.IsEmpty;
        public int Peek() => Empty ? throw Corrupt() : remaining[0];
        public int Byte() => Take(1)[0];
        public int Word() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));
        public ReadOnlySpan<byte> Chunk() => Take(BinaryPrimitives.ReadInt32BigEndian(Take(4)));
        public ReadOnlySpan<byte> Take(int count)
        {
            if ((uint)count > (uint)remaining.Length) throw Corrupt();
            var result = remaining[..count];
            remaining = remaining[count..];
            return result;
        }
        public int Variable()
        {
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                int b = Byte();
                value = (value << 7) | (b & 127);
                if (b < 128) return value;
            }
            throw Corrupt();
        }
    }
}
