using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.IO;
using System.Reflection;
using static System.Math;

namespace MusicBall;

// The shared piano roll is decoded once. Both arrangements retain seconds from
// the source PCM, including leading rests, without quantizing to a fixed beat.
public sealed record Transcription(Score Melody, Score Poly)
{
    const int Keys=88, Window=43844, Margin=15, Step=172-2*Margin;
    const double Frame=256.0/22050;
    readonly record struct Event(double Time,double End,int Key,double Quality,double Volume);
    static InferenceSession Open()
    {
        using var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("MusicBall.Pitch")
            ?? throw new IOException("找不到音高识别模型。");
        var data=new byte[resource.Length];
        resource.ReadExactly(data);
        using var options=new SessionOptions { IntraOpNumThreads=2, InterOpNumThreads=1 };
        return new InferenceSession(data,options);
    }

    public static Transcription FromPcm(float[] pcm, Analysis analysis, CancellationToken ct, Action<double>? report)
    {
        int frames=(pcm.Length+511)/512;
        var levels=new float[frames*Keys];
        var attacks=new float[levels.Length];
        using(var session=Open())
        {
            var input=new float[Window];
            var tensor=new DenseTensor<float>(input,new[]{1,Window,1});
            var feed=new[]{NamedOnnxValue.CreateFromTensor("serving_default_input_2:0",tensor)};
            string[] outputs=["StatefulPartitionedCall:1","StatefulPartitionedCall:2"];
            for(int offset=0;offset<frames;offset+=Step)
            {
                ct.ThrowIfCancellationRequested();
                // The crop is an integral number of 256-sample hops so even
                // very long songs retain the same alignment as the first bar.
                int first=(offset-Margin)*512;
                double sum=0;
                for(int j=0;j<Window;j++)
                {
                    int k=first+2*j;
                    float v=(uint)k>=(uint)pcm.Length ? 0 :
                        k<3 || k>=pcm.Length-3 ? pcm[k] :
                        .5f*pcm[k]+.28125f*(pcm[k-1]+pcm[k+1])-.03125f*(pcm[k-3]+pcm[k+3]);
                    input[j]=v;
                    sum+=v*v;
                }
                if(sum>.0000001)
                {
                    using var result=session.Run(feed,outputs);
                    int set=0;
                    foreach(var r in result)
                    {
                        var values=(DenseTensor<float>)r.AsTensor<float>();
                        int len=Min(Step,frames-offset)*Keys;
                        var dest=set++==0?levels:attacks;
                        values.Buffer.Span.Slice(Margin*Keys,len).CopyTo(dest.AsSpan(offset*Keys,len));
                    }
                }
                report?.Invoke(.88*Min(frames,offset+Step)/frames);
            }
        }

        var edges=analysis.SelectHits(1);
        var times=edges.Select(h=>h.Time).ToArray();
        var picks=new List<Event>();
        int Nearest(double t)
        {
            if(times.Length==0) return -1;
            int a=Array.BinarySearch(times,t);
            if(a>=0) return a;
            a=~a;
            if(a>0 && (a==times.Length || t-times[a-1] < times[a]-t)) a--;
            return Abs(times[a]-t)<.033 ? a : -1;
        }
        for(int key=0;key<Keys;key++)
        {
            ct.ThrowIfCancellationRequested();
            float Level(int f)=>f>=0 && f<frames?levels[f*Keys+key]:0;
            float Onset(int f)=>f>=0 && f<frames?attacks[f*Keys+key]:0;
            // A fresh attack on the same key is a distinct note, even with
            // sustain. Infer an attack from a clear rising edge for softer notes.
            int prev=-100;
            var starts=new List<(int F,double At,double Peak,double Q,int Edge)>();
            for(int f=0;f<frames;f++)
            {
                double onset=Onset(f);
                bool impulse=onset>=.41 && onset>Onset(f-1) && onset>=Onset(f+1);
                bool rise=Level(f)>=.39 && Level(f-1)<.39 && Level(f-4)<.24;
                if((!impulse && !rise) || f-prev<4) continue;
                double peak=0,mean=0;
                for(int j=0;j<7;j++) {double v=Level(f+j); peak=Max(peak,v); mean+=v/7;}
                double clock=f*Frame+.003;
                int edge=Nearest(clock);
                double at=edge>=0?times[edge]:Max(0,clock-(impulse?0:.009));
                if(at>=analysis.Duration || starts.Count>0 && at-starts[^1].At<(edge<0?.11:.036)) continue;
                double riseBy=peak-Level(f-3);
                if(peak<.32 || mean<.205 || !impulse && (peak<.51 || riseBy<.28)) continue;
                if(riseBy<.17 && Level(f-3)>.21)
                {
                    // The onset head can also light up keys still decaying
                    // under a new chord. Require fresh energy on this key.
                    double before=Band(pcm,at-.055,key+21);
                    double after=Band(pcm,at+.003,key+21);
                    if(after<before*1.13 || onset<.48 || edge<0 && after<before*2.8) continue;
                }
                if(edge<0 && starts.Count>0 && Band(pcm,at+.003,key+21)<Band(pcm,at-.055,key+21)*1.6) continue;
                if(edge<0 && !impulse && Onset(f-1)<.23 && peak<.62) continue;
                double q=peak*.58+onset*.36+Max(0,riseBy)*.12+(edge>=0?.045:0);
                if(q<.41) continue;
                starts.Add((f,at,peak,q,edge));prev=f;
            }
            for(int j=0;j<starts.Count;j++)
            {
                var e=starts[j];
                int end=e.F+3, limit=j+1<starts.Count ? starts[j+1].F : frames;
                int low=0;
                for(;end<limit;end++) {
                    low=Level(end)<.25 ? low+1:0;
                    if(low>=4) {end-=3; break;}
                }
                double off=Min(analysis.Duration, Max(e.At+.040,end*Frame));
                if(j+1<starts.Count) off=Min(off,starts[j+1].At);
                if(off-e.At<.032 || off-e.At<.066 && e.Q<.54) continue;
                var power=e.Edge<0?e.Peak:edges[e.Edge].Strength;
                picks.Add(new(e.At,off,key+21,e.Q,.60*e.Peak+.40*power));
            }
        }
        // Fast, bell-like runs sometimes span only four model frames.
        // Recover the dominant pitch at isolated transients using a local
        // frequency estimate and reject non-tonal percussion/noise.
        var ordered=picks.OrderBy(p=>p.Time).ToArray();
        int idx=0;
        for(int i=0;i<edges.Length;i++)
        {
            if((i&127)==0) ct.ThrowIfCancellationRequested();
            double at=times[i];
            while(idx<ordered.Length && ordered[idx].Time<at-.025) idx++;
            if(idx<ordered.Length && ordered[idx].Time<=at+.025) continue;
            double len=(i+1<times.Length?times[i+1]:analysis.Duration)-at;
            if(len<.032 || edges[i].Strength<.14) continue;
            var (pitch,purity)=Dominant(pcm,at,len);
            if(pitch<23 || pitch>108) continue;
            if(len<.11 && edges[i].Strength>.42)
            {
                // For short rolls the previous note's ring can still be the
                // loudest partial. Prefer newly active bins in the onset head.
                int around=(int)Round(at/Frame);
                double best=.20; int key=pitch;
                for(int p=0;p<Keys;p++)
                {
                    double peak=0,on=0;
                    for(int f=Max(0,around-1);f<Min(frames,around+5);f++)
                    {
                        if(f<=around+1) on=Max(on,attacks[f*Keys+p]);
                        peak=Max(peak,levels[f*Keys+p]);
                    }
                    double change=peak-levels[Max(0,around-3)*Keys+p];
                    double q=peak*.65+on*.38+change*.48;
                    if(peak>.18 && q>best) {best=q;key=p+21;}
                }
                if(best>.39 && purity>.16)
                {
                    picks.Add(new(at,at+len,key,best,edges[i].Strength));
                    continue;
                }
            }
            if(purity<.40) continue;
            int k=pitch-21, center=(int)(at/Frame);
            float local=0;
            for(int f=center;f<Min(frames,center+6);f++) local=Max(local,levels[f*Keys+k]);
            if(local<.16 && purity<.78) continue;
            if(local<.35 && edges[i].Strength<.30 && len>.14) continue;
            int last=center+4;
            while(last<frames && levels[last*Keys+k]>.23f) last++;
            double dur=Min(len,Max(.09,(last-center)*Frame));
            picks.Add(new(at,Min(analysis.Duration,at+dur),pitch,.46+.19*purity,edges[i].Strength));
        }
        RecoverRolls(pcm,edges,picks,analysis.Duration,ct);
        RefinePercussive(pcm,edges,picks,analysis.Duration,ct);
        report?.Invoke(.96);
        ct.ThrowIfCancellationRequested();
        return Arrange(picks,analysis.Duration);
    }

    // Use the physical attacks as timing anchors when one pitched, struck
    // instrument dominates. This corrects reverb retriggers and octave errors
    // caused by strong metallic partials without forcing mixed songs to a grid.
    static void RefinePercussive(float[] pcm,Hit[] edges,List<Event> notes,double duration,CancellationToken ct)
    {
        if(edges.Length<6 || notes.Count<4) return;
        var byTime=notes.GroupBy(n=>n.Time).ToDictionary(g=>g.Key,g=>g.OrderByDescending(n=>n.Quality).ToArray());
        int matched=0, tonal=0, fourth=0,total=0;
        var measured=new List<(Hit Edge,int Pitch,double Purity,double Length)>();
        var roots=new List<int>();
        for(int i=0;i<edges.Length;i++)
        {
            if(i%128==0) ct.ThrowIfCancellationRequested();
            var hit=edges[i]; double len=(i+1<edges.Length?edges[i+1].Time:duration)-hit.Time;
            if(len<.082 || i>0 && hit.Time-edges[i-1].Time<.075) continue;
            total++;
            if(hit.Strength<.45) continue;
            var (key,purity)=Dominant(pcm,hit.Time,.054);
            if(purity<.31 || key<36 || key>108) continue;
            tonal++;
            measured.Add((hit,key,purity,len));
            if(!byTime.TryGetValue(hit.Time,out var voices)) continue;
            int diff=key-voices[0].Key;
            if(Abs(diff)>1 && Abs(diff-24)>1) continue;
            matched++;
            if(diff>20) fourth++;
            roots.Add(voices[0].Key);
        }
        if(total<5 || tonal<total*.65 || matched<total*.57) return;
        roots.Sort();
        int median=roots[roots.Count/2];
        bool metal=fourth>=Max(3,matched*.10);
        var real=edges.Select(e=>e.Time).ToHashSet();
        var preceding=new Dictionary<int,double>();
        var fixedNotes=new List<Event>();
        foreach(var e in notes.OrderBy(p=>p.Time))
        {
            if(!real.Contains(e.Time) && (Abs(e.Key-median)>19 ||
                preceding.TryGetValue(e.Key,out double last) && e.Time-last<.75)) continue;
            preceding[e.Key]=e.Time;
            fixedNotes.Add(e);
        }
        var corrections=new Dictionary<double,int>();
        foreach(var (edge,k,p,l) in measured)
        {
            int key=metal && k>median+13?k-24:k;
            double t=edge.Time;
            if(!byTime.TryGetValue(t,out var old))
            {
                if(p>.35)fixedNotes.Add(new(t,t+Min(.4,l),key,.68,edge.Strength));
                continue;
            }
            if(metal && old.Length==1 && old[0].Key>median+12 && Abs(old[0].Key-key)>=19)
                corrections[t]=key;
        }
        notes.Clear();
        foreach(var e in fixedNotes)notes.Add(corrections.TryGetValue(e.Time,out int pitch)? e with{Key=pitch}:e);
    }

    // A fast chromatic run can consist mostly of transients. Estimate its
    // direction from the measured partials, keeping *only* observed attacks.
    static void RecoverRolls(float[] pcm, Hit[] edges,List<Event> picks,double duration,CancellationToken ct)
    {
        for(int i=0;i<edges.Length;)
        {
            ct.ThrowIfCancellationRequested();
            int j=i+1;
            while(j<edges.Length && edges[j].Time-edges[j-1].Time<.074 && edges[j].Strength>.35) j++;
            int start=i,n=j-i; i=j;
            if(n<6 || n>90) continue;
            int heard=picks.Where(p=>p.Time>=edges[start].Time-.022 && p.Time<=edges[j-1].Time+.022)
                .Select(p=>p.Time).Distinct().Count();
            if(heard>=n) continue;
            var dominant=new int[n];
            for(int p=0;p<n;p++)
            {
                double dt=p==n-1 ? edges[j-1].Time-edges[j-2].Time : edges[start+p+1].Time-edges[start+p].Time;
                (int key,double purity)=Dominant(pcm,edges[start+p].Time,dt);
                dominant[p]=purity>.14?key:-100;
            }
            int best=0, origin=0, direction=0;
            foreach(int sign in new[]{1,-1})
            for(int p=0;p<n;p++)
            {
                int root=dominant[p]-sign*p;
                if(root<21 || root>109) continue;
                int fit=0;
                for(int k=0;k<n;k++) if(dominant[k]==root+sign*k) fit+=2;
                    else if(Abs(dominant[k]-root-sign*k)==1) fit++;
                if(fit>best) {best=fit;origin=root;direction=sign;}
            }
            if(best<1.23*n) continue;
            // Bright metallic instruments often have a dominant fourth
            // harmonic. Check that the lower register also has real energy.
            int evidence=0;
            for(int k=0;k<n;k++)
            {
                double t=edges[start+k].Time+.003;
                int top=origin+direction*k;
                if(top>=70 && Band(pcm,t,top-24)>.038*Band(pcm,t,top)) evidence++;
            }
            if(evidence>=n*.52) origin-=24;
            if(Min(origin,origin+direction*(n-1))<21 || Max(origin,origin+direction*(n-1))>108) continue;
            double from=edges[start].Time, to=edges[j-1].Time;
            picks.RemoveAll(p=>p.Time>=from-.022 && p.Time<to+.025);
            for(int k=0;k<n;k++)
            {
                var hit=edges[start+k];
                double stop=k<n-1?edges[start+k+1].Time:Min(duration,hit.Time+.25);
                picks.Add(new(hit.Time,stop,origin+direction*k,.8,hit.Strength));
            }
        }
    }

    static double Band(float[] pcm,double start,int key)
    {
        double a=Tau*440*Pow(2,(key-69)/12.0)/44100, re=0,im=0;
        double x=1,y=0,cos=Cos(a),sin=Sin(a);
        int first=(int)(start*44100);
        for(int j=0;j<2160;j++)
        {
            int k=first+j;
            double v=(uint)k<(uint)pcm.Length ? pcm[k]*(1-Abs(j-1080)/1080.0):0;
            re+=x*v;im+=y*v;
            (x,y)=(x*cos-y*sin,x*sin+y*cos);
        }
        return re*re+im*im;
    }

    // Search a small, windowed block at the transient. Parabolic peak
    // interpolation avoids semitone errors on quiet, nearly sinusoidal tones.
    static (int Key,double Purity) Dominant(float[] pcm,double time,double duration)
    {
        const int size=4096;
        int start=(int)(time*44100)+110;
        int length=Min(Min((int)(duration*44100)-140,size),pcm.Length-start);
        if(length<500) return (0,0);
        var spectrum=new NAudio.Dsp.Complex[size];
        for(int j=0;j<length;j++) spectrum[j].X=(float)(pcm[start+j]*(.5-.5*Cos(Tau*j/length)));
        NAudio.Dsp.FastFourierTransform.FFT(true,12,spectrum);
        double Power(int i)=>spectrum[i].X*spectrum[i].X+spectrum[i].Y*spectrum[i].Y;
        int best=5;
        double energy=0;
        for(int i=1;i<size/2;i++)
        {
            energy+=Power(i);
            if(i is >5 and <395 && Power(i)>Power(best)) best=i;
        }
        double a=Power(best-1),b=Power(best),c=Power(best+1);
        if(energy<1e-10 || b<=a || b<=c) return (0,0);
        double delta=.5*(c-a)/(2*b-c-a);
        double hz=(best+delta)*44100/size;
        return ((int)Round(69+12*Log2(hz/440)), Min(1,b*1.50*size/(energy*length)));
    }

    static Transcription Arrange(List<Event> events,double duration)
    {
        var sorted=events.OrderBy(n=>n.Time).ToArray();
        var full=new List<Note>();
        var lead=new List<Note>();
        var last=new Dictionary<int,int>();
        Note Make(Event n,double at)=>new(at,n.End,n.Key,Clamp((int)Round(27+91*n.Volume),25,120));
        for(int i=0;i<sorted.Length;)
        {
            int j=i+1;
            while(j<sorted.Length && sorted[j].Time-sorted[i].Time<.024) j++;
            var voices=sorted[i..j].OrderByDescending(n=>n.Quality).ToArray();
            double at=voices[0].Time;
            var selected=new List<Event>();
            foreach(var n in voices)
            {
                if(n.End<=at || n.Quality<voices[0].Quality*.52) continue;
                if(selected.Any(v=>v.Key==n.Key || Abs(v.Key-n.Key)==1 && n.Quality<v.Quality*.78 ||
                    n.Key>v.Key && (n.Key-v.Key is 12 or 19 or 24) && n.Quality<v.Quality*.79)) continue;
                if(last.TryGetValue(n.Key,out int old))
                {
                    if(at-full[old].Start<.028) continue;
                    if(full[old].End>at) full[old]=full[old] with{End=at};
                }
                last[n.Key]=full.Count;
                full.Add(Make(n,at));
                selected.Add(n);
            }
            if(selected.Count>0)
            {
                int prior=lead.Count==0 ? 69:lead[^1].Pitch;
                var melody=selected.MaxBy(n=>n.Quality+.007*Min(83,n.Key)-.006*Abs(prior-n.Key)-(n.Key<47?.17:0));
                if(lead.Count==0 || at-lead[^1].Start>.026)
                {
                    if(lead.Count>0 && lead[^1].End>at) lead[^1]=lead[^1] with{End=at};
                    lead.Add(Make(melody,at));
                }
            }
            i=j;
        }
        return new(new(lead.ToArray(),duration),new(full.ToArray(),duration));
    }
}
