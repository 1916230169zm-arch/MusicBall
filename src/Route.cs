using SkiaSharp;
using static System.Math;

namespace MusicBall;

public record Settings(double Density = .5, double Speed = 1, int Theme = 0, int Seed = 15,
                       string Caption = "听歌识曲", double Offset = 0, bool EarlyColor = false,
                       int Stage = 0, string Words = "", double Zoom=1, bool CatchBall=true, int Wall=0,
                       int PianoCamera=0, int Rain=1,WallMedia? Background=null,BallSkin? Ball=null)
{
    public bool Wide=>Stage==4;
    public int Backdrop=>Background!=null?7:Wall!=0?Wall:Stage switch {3=>1,5=>4,_=>0};
}
public readonly record struct Leg(double Start, double End, double X, double Y,
                                    int Dx, int Dy, int ReflectX, double Strength, double Velocity)
{
    public double X2 => X + Dx * Velocity * (End - Start);
    public double Y2 => Y + Dy * Velocity * (End - Start);
    public SKPoint At(double t) => new((float)(X + Dx * Velocity * Max(0,t - Start)), (float)(Y + Dy * Velocity * Max(0,t - Start)));
    public SKRect Bounds => new((float)Min(X, X2), (float)Min(Y, Y2), (float)Max(X, X2), (float)Max(Y, Y2));
}

// Plan in world space. Distances between the reflectors encode real note intervals.
public sealed class Route
{
    public readonly Leg[] Legs;
    public readonly Score? Music;
    public readonly Reflector[] Pads;
    internal readonly StagePath? Machine;
    internal readonly PitchDeck? Deck;
    internal readonly bool Orbit;
    internal readonly int Seed;
    internal double Contact(int i)=>Orbit?OrbitStage.Contact(this,i):
        Deck!=null?Deck.Contact(i):Machine!=null?Machine.Contact(i):Pads[i].Contact(Legs[i]);
    public readonly double Duration, Velocity;
    internal readonly double Launch;
    readonly bool star;
    readonly double openingX, openingEnd;
    public int Count => Legs.Length - 1;
    readonly Note[] notes = [];
    readonly int[]? starts;
    internal readonly bool[] Rolls;
    internal bool Scored => starts != null;
    internal ReadOnlySpan<Note> Chord(int i) => starts==null
        ? default : notes.AsSpan(starts[i], starts[i+1]-starts[i]);

    // Segment is the number of turns through t, including any turn exactly at t.
    // Convert the two exclusive bounds to note offsets, including chord voices.
    public int CountIn(double begin, double end)
    {
        if (end<=begin) return 0;
        int first=Segment(BitDecrement(begin)), last=Segment(BitDecrement(end));
        return starts==null ? last-first : starts[last]-starts[first];
    }

    private readonly Dictionary<(int, int),List<int>> cells = new();
    const int CellSize = 800;
    static int Cell(double x) => (int)Floor(x / CellSize);

    public Route(Analysis analysis, Settings cfg, Score? score=null)
    {
        Music=score;
        Seed=cfg.Seed;
        Orbit=cfg.Stage==0 && cfg.Theme==4;
        Duration = score?.Duration ?? analysis.Duration;
        star = cfg.Theme==3;
        Velocity = (star ? 463 : 520) * cfg.Speed;
        Hit[] hits;
        if(score==null)
        {
            hits = analysis.SelectHits(cfg.Density)
               .Select(h => new Hit(h.Time+cfg.Offset, h.Strength)).Where(h => h.Time >= 0 && h.Time < Duration).ToArray();
        }
        else
        {
            // Only identical starts share a turn. Keep every voice, including
            // unisons on different tracks and notes at time zero.
            notes=score.Notes;
            var indices=new List<int>();
            var turns=new List<Hit>();
            for(int i=0; i<notes.Length;)
            {
                indices.Add(i);
                double time=notes[i].Start;
                int peak=0;
                do { peak=Max(peak,notes[i++].Velocity); }
                while(i<notes.Length && notes[i].Start==time);
                turns.Add(new(time,peak/127.0));
            }
            indices.Add(notes.Length);
            starts=indices.ToArray();
            hits=turns.ToArray();
        }
        Rolls=starts==null ? new bool[hits.Length] : RollIntro.FindRuns(notes,starts);
        // Approach the first pad over the last part of the lead-in. A long
        // silence never leaves the ball touching an unplayed reflector.
        Launch=hits.Length==0 ? Duration : Max(0,hits[0].Time-.18);
        Legs = new Leg[hits.Length+1];
        if(cfg.Stage!=0 || Orbit)
        {
            Pads=[];
            for(int n=0;n<Legs.Length;n++)
                Legs[n]=new Leg(n==0?0:hits[n-1].Time,n==hits.Length?Duration:hits[n].Time,
                    0,0,0,0,n==hits.Length?-1:1,n==hits.Length?0:hits[n].Strength,0);
            if(cfg.Stage is 4 or 5)Deck=new PitchDeck(this,cfg);
            else if(!Orbit)Machine=new StagePath(this,cfg);
            return;
        }
        Pads = new Reflector[hits.Length];
        Random random = new(cfg.Seed);
        int dx = random.Next(2)*2-1, dy = random.Next(2)*2-1, axis = random.Next(2);
        if(star) { dx=-dx; dy=-dy; }
        if(Rolls.Length>0 && Rolls[0])
        {
            dx=1;
            int last=0;
            while(last+1<hits.Length && Rolls[last+1]) last++;
            openingEnd=hits[last].Time;
            // Give the opening roll room on screen. The ordinary camera
            // catches up before the last hit even at its maximum lag.
            openingX=Clamp((openingEnd-Launch)*Velocity-183,0,180);
        }
        int[] preferred = new int[hits.Length];
        double change = 1 + random.NextDouble() * 1.1;
        for (var i = 0; i < hits.Length; i++)
        {
            if (hits[i].Time > change && (i < 1 || hits[i].Time-hits[i-1].Time > .13))
            {
                axis = 1-axis;
                change = hits[i].Time+.78+random.NextDouble()*1.7;
            }
            preferred[i] = axis;
        }
        double x=0, y=0, t=Launch;
        Leg[] possible = new Leg[5];
        for (int i=0; i<=hits.Length; i++)
        {
            double end = i==hits.Length ? Duration : hits[i].Time;
            var leg = new Leg(t, end, x, y, dx, dy, -1, i==hits.Length ? 0 : hits[i].Strength,
                hits.Length==0 ? 0 : Velocity);
            if (i < hits.Length)
            {
                int pick = 0;
                double best = double.PositiveInfinity;
                void Search(int k, Leg last, int first, double cost)
                {
                    if (k == possible.Length || i+k == hits.Length)
                    {
                        if (cost < best) { best=cost; pick=first; }
                        return;
                    }
                    int j=i+k;
                    double until = j+1<hits.Length ? hits[j+1].Time : Duration;
                    double clearance=star ? 45 : 60;
                    // The first star impact after a long leg can turn into a
                    // roll. Only the following close impacts hold that axis.
                    bool rapid = (last.End-last.Start)*Velocity < clearance ||
                                 (!star && (until-last.End)*Velocity < clearance);
                    int prior = k==0 ? (i==0 ? preferred[i] : Legs[i-1].ReflectX) : possible[k-1].ReflectX;
                    // Alternating reflection axes curls the star into compact
                    // loops. The overlap cost still vetoes a closed circuit.
                    int want=star ? 1-prior : preferred[j];
                    if(rapid) want=prior;
                    // Steer into an open horizontal lane before a chromatic
                    // roll. Approach from the right if the path would cross
                    // itself. Every hit in the lane reverses only Y.
                    bool entering=!Rolls[j] && j+1<hits.Length && Rolls[j+1];
                    if(entering) want=last.Dx<0 ? 1 : 0;
                    if(Rolls[j]) want=0;
                    // Very short MIDI intervals form a continuous zigzag. Holding
                    // the axis prevents the planner from folding a run onto itself.
                    int choices=Rolls[j] || (Scored && rapid && !entering) ? 1 : 2;
                    if(k==0 && choices==1) { pick=want; return; }
                    for (int n=0; n<choices; n++)
                    {
                        int flip = want ^ n;
                        var test = new Leg(last.End, until, last.X2, last.Y2, flip==1?-last.Dx:last.Dx,
                                flip==1?last.Dy:-last.Dy, flip, 0, Velocity);
                        double c = cost + n*(entering ? 30 : rapid ? 65 : star ? 4 : 2) + (flip==prior ? 0 : .3);
                        if(star && flip!=preferred[j]) c+=.08;
                        if (c>=best) continue;
                        for(int r=0;r<k-1;r++) c+=Overlap(test,possible[r]);
                        if (k>=1) c+=Overlap(test,leg);
                        for(int r=i-1; r>=Max(0,i-45) && c<best; r--) c+=Overlap(test,Legs[r]);
                        if (c>=best) continue;
                        possible[k]=test;
                        Search(k+1,test,k==0 ? flip : first,c);
                    }
                }
                Search(0,leg,0,0);
                leg=leg with { ReflectX=pick };
                Pads[i]=Reflector.Place(leg,star);
                if(pick==1) dx=-dx; else dy=-dy;
            }
            Legs[i]=leg;
            x=leg.X2; y=leg.Y2; t=end;
            Index(leg,i);
        }
        for(int i=0;i<Count;i++)
        {
            double gap=i>=2?Legs[i].End-Legs[i-2].End:double.PositiveInfinity;
            if(i+2<Count)gap=Min(gap,Legs[i+2].End-Legs[i].End);
            float width=Clamp((float)(Velocity*gap)-4,Scored&&!Rolls[i]?Scene.R-4:10,star?40:46);
            Pads[i]=Pads[i] with {HalfLength=width/2};
        }
    }

    // Distance between axis-aligned segments after a 45 degree coordinate change.
    static double Overlap(Leg p, Leg q)
    {
        double u = (p.X+p.X2+p.Y+p.Y2-q.X-q.X2-q.Y-q.Y2)*.5;
        double v = (p.X+p.X2-p.Y-p.Y2-q.X-q.X2+q.Y+q.Y2)*.5;
        double a=p.Velocity*(p.End-p.Start), b=q.Velocity*(q.End-q.Start);
        double du=Max(0,Abs(u)-(p.Dx==p.Dy?a:0)-(q.Dx==q.Dy?b:0));
        double dv=Max(0,Abs(v)-(p.Dx!=p.Dy?a:0)-(q.Dx!=q.Dy?b:0));
        var d2=(du*du+dv*dv)*.5;
        if(d2>140*140) return 0;
        if(d2>75*75) return (140*140-d2)/39000;
        return (d2<49*49 ? 250 : 1)+(75-Sqrt(d2))*.21;
    }

    void Index(Leg l, int i)
    {
        // Subdivide long diagonals only for culling, never for timing.
        int steps = 1+(int)((l.End-l.Start)*l.Velocity/CellSize);
        for(int j=0;j<steps;j++)
        {
            SKPoint a=l.At(l.Start+(l.End-l.Start)*j/steps), b=l.At(l.Start+(l.End-l.Start)*(j+1)/steps);
            for(int x=Cell(Min(a.X,b.X)); x<=Cell(Max(a.X,b.X)); x++)
            for(int y=Cell(Min(a.Y,b.Y)); y<=Cell(Max(a.Y,b.Y)); y++)
            {
                if(!cells.TryGetValue((x,y),out var bucket)) cells[(x,y)]=bucket=new();
                if(bucket.Count==0 || bucket[^1]!=i) bucket.Add(i);
            }
        }
    }

    public void Visible(SKRect rect, HashSet<int> seen, List<int> indices)
    {
        indices.Clear(); seen.Clear();
        for(int x=Cell(rect.Left); x<=Cell(rect.Right); x++)
        for(int y=Cell(rect.Top); y<=Cell(rect.Bottom); y++)
            if(cells.TryGetValue((x,y),out var bucket))
                foreach(int i in bucket)
                    if(seen.Add(i) && (rect.IntersectsWith(Legs[i].Bounds) ||
                        (i==0 && rect.Contains((float)Legs[i].X,(float)Legs[i].Y)))) indices.Add(i);
        indices.Sort();
    }

    public int Segment(double t)
    {
        int lo=0,hi=Count;
        while(lo<hi)
        {
            int mid=(lo+hi)/2;
            if(Legs[mid].End<=t) lo=mid+1;
            else hi=mid;
        }
        return lo;
    }

    public SKPoint Position(double t) => Legs[Segment(t)].At(t);
    public SKPoint Camera(double t)
    {
        // A damped follow rig integrated over a small local time window.
        // There is no mutable camera state, so seeking never changes the shot.
        var ball=Position(t);
        if(t<=Launch) return new((float)openingX,ball.Y);
        double x=0,y=0,sum=0;
        for (int i=-16; i<=16; i++)
        {
            double lag=star ? .021*i-.118 : .036*i-.285;
            var p=Position(Clamp(t+lag*520/Velocity,0,Duration));
            double w=17-Abs(i);
            x+=p.X*w; y+=p.Y*w; sum+=w;
        }
        // Start following smoothly from the stationary first frame.
        double amount=Launch==0 && !star ? 1 : Min(1,(t-Launch)*Velocity/90);
        double cx=ball.X+amount*Clamp(x/sum-ball.X,-183,183);
        if(t<openingEnd) cx=Max(openingX,cx);
        return new((float)cx,(float)(ball.Y+amount*Clamp(y/sum-ball.Y,-235,235)));
    }
}
