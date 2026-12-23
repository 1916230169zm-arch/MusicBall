using System.Numerics;
using static System.Math;

namespace MusicBall;

// World coordinates are in the same units as the 720-wide film gate. Y is
// upwards, Z comes out of the wall. Keep world Y in double on long tracks.
internal readonly record struct Place(double X,double Y,double Z)
{
    public Vector3 Local(double floor)=>new((float)X,(float)(Y-floor),(float)Z);
    public static Place operator +(Place a,Place b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    public static Place operator -(Place a,Place b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    public static Place operator *(Place a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    public double Dot(Place q)=>X*q.X+Y*q.Y+Z*q.Z;
}

// One gravity for the whole instrument. World scale is about 450 units/m.
// Music determines available time. It never changes gravitational acceleration.
internal readonly record struct Flight(double Start,double Stop,Place A,Place B,bool OnTrack=false,bool Shelf=false)
{
    public const double G=4400;
    public double Duration=>Stop-Start;
    double FreeTime=>Shelf?Min(Duration*.245,Sqrt((A.Y-B.Y)/G)):OnTrack?Min(.255,Duration*.29):Duration;
    public double Entry=>FreeTime/Duration;
    public double Leave=>1-Entry;
    public double Rise=>G*FreeTime*FreeTime/8;
    public Place Arc=>new(0,.5*G*Duration*Duration,0);
    public double U(double t)=>Clamp((t-Start)/Duration,0,1);
    // A curved guide catches the ball from below and then releases it.
    // Each joint preserves velocity. During a long rest the low section
    // becomes straight so the ball cannot be launched out of the camera.
    (double Lift,double Speed) Height(double u)
    {
        if(Shelf)
        {
            // Roll down a short transition onto a straight run. The
            // horizontal exit releases the marble into free fall at rest in Y.
            double a0=FreeTime,b0=Min(.125,(Duration-2*a0)*.34);
            double t=u*Duration,drop=A.Y-B.Y,h=.5*G*a0*a0-drop;
            double launch=(h+.5*G*a0*(a0+b0))/(a0+.5*b0);
            double y,vy;
            if(t<=a0){y=t*(launch-.5*G*t);vy=launch-G*t;}
            else if(t<a0+b0)
            {
                double left=a0+b0-t;
                vy=(launch-G*a0)*left/b0;y=h-.5*left*vy;
            }
            else
            {
                double free=Max(0,t-(Duration-a0));
                vy=-G*free;y=h+.5*vy*free;
            }
            return (y+drop*u,vy+drop/Duration);
        }
        double dt=Duration,elapsed=dt*Min(u,1-u);
        double a=FreeTime,v=G*a*.5,sign=u<=.5?1:-1;
        if(elapsed<=a)return (.5*G*elapsed*(a-elapsed),sign*(v-G*elapsed));
        double b=Min(.15,dt*.5-a),s=Min(b,elapsed-a);
        return (-v*s*(1-s/(2*b)),-sign*v*(1-s/b));
    }
    public Place At(double u)
    {
        if(u==1)return B;
        var p=A+(B-A)*u;
        return p with {Y=p.Y+Height(u).Lift};
    }
    public Place Tangent(double u)
    {
        var d=B-A;
        return d with {Y=d.Y+Height(u).Speed*Duration};
    }
}

internal sealed class Key3
{
    public int Group, Lane, Voices, Pitch;
    public double Time, Force, Width, Depth;
    public bool Rail, Tube;
    public double Retract;
    public Place Center, Face, Normal;
    public Flight Incoming;
    public double Angle=>Atan2(-Normal.X,Normal.Y);
    public double Slide(double time)
    {
        if(Retract==0)return 0;
        double u=Clamp((time-Time)/Retract,0,1);
        return (Face.Z-2)*u*u*(3-2*u);
    }

    public double Clearance(Place p)
    {
        Place d=p-Face;
        double u=Max(0,Abs(d.X*Normal.Y-d.Y*Normal.X)-Width*.5);
        double v=Max(0,Abs(d.Dot(Normal)+6.5)-6.5);
        double w=Max(0,Abs(d.Z)-Depth*.5);
        return Sqrt(u*u+v*v+w*w);
    }

    public bool Touches()
    {
        var p=Incoming;
        double radius=StagePath.RadiusFor(Lane);
        // Swept sphere meets the finite tilted face from above. Solve in
        // reverse from the landing point to avoid cancellation at u=1.
        var end=p.At(1);
        double c=(end-Face).Dot(Normal)-radius;
        double b=-p.Tangent(1).Dot(Normal);
        double a=-p.Arc.Dot(Normal);
        if(b<=0 || Abs(c)>1e-6 || b*b<4*a*c) return false;
        double back=-2*c/(b+Sqrt(Max(0,b*b-4*a*c)));
        // The fractional root can lose precision on a very short flight
        // far down a long route. Keep the absolute error below one ns.
        if(Abs(back)>1e-6 && Abs(back)*p.Duration>1e-9) return false;
        var offset=p.At(1-back)-Face;
        return Abs(offset.X*Normal.Y-offset.Y*Normal.X)<=Width/2+1e-6 && Abs(offset.Z)<=Depth/2+1e-6;
    }
}

internal sealed class Line3
{
    public readonly Key3[] Keys;
    public readonly Flight Exit;
    readonly Place home;
    public Line3(List<Key3> keys,int lane,bool neon=false)
    {
        Keys=keys.ToArray();
        home=new(lane==2?0:lane==0?-155:155,0,130);
        if(Keys.Length==0) return;
        double radius=StagePath.RadiusFor(lane);
        for(int j=0;j<Keys.Length;j++)
        {
            var k=Keys[j];
            var b=k.Center;
            if(j==0)
            {
                // A note at zero is a drop already in progress at frame 0.
                double dt=Clamp(k.Time,.12,.71);
                var a=b+new Place(-b.X*dt*.32,.5*Flight.G*dt*dt,0);
                k.Incoming=new(k.Time-dt,k.Time,a,b);
            }
            else
            {
                var prev=Keys[j-1];
                var a=prev.Center;
                double dt=k.Time-prev.Time, span=a.Y-b.Y;
                double dx=b.X-a.X;
                int section=(j+lane*2)%9;
                k.Rail=dt>.62 || (dt>.39 && Abs(dx)>(lane==2?160:108) && section is 1 or 5);
                k.Tube=!neon && k.Rail && lane==2 && Abs(dx)>174 && (section==5 || dt>.75);
                bool shelf=neon && dt>.515 && Abs(dx)>134 && (section%3!=0 || dt>1);
                k.Rail|=shelf;
                k.Incoming=new(prev.Time,k.Time,a,b,k.Rail,shelf);
            }
        }
        var last=Keys[^1];
        Exit=Landing.Launch(last);
        for(int j=0;j<Keys.Length;j++)
        {
            var k=Keys[j];
            var vin=k.Incoming.Tangent(1);
            var vout=(j+1<Keys.Length?Keys[j+1].Incoming:Exit).Tangent(0);
            // A normal bisecting the approaching and departing velocities
            // gives the correct reflection direction for each inclined key.
            double incoming=Atan2(vin.X,-vin.Y);
            double outgoing=Atan2(vout.X,vout.Y);
            double tilt=Clamp((outgoing-incoming)*.5,-1.54,1.54);
            tilt=Clamp(tilt,-PI*.5-incoming+.001,PI*.5-incoming-.001);
            k.Normal=new(Sin(tilt),Cos(tilt),0);
            k.Face=k.Center-k.Normal*radius;
            double SpaceTo(Key3 neighbor)
            {
                var dist=k.Center-neighbor.Center;
                return Sqrt(dist.Dot(dist));
            }
            double gap=Min(j>0?SpaceTo(Keys[j-1]):300,j+1<Keys.Length?SpaceTo(Keys[j+1]):300);
            k.Width=Clamp((lane==2?79:65)+(k.Pitch%6-2)*2.4,9,Max(9,gap*.73));
            k.Depth=lane==2?108:90;
        }
        // At a tight turn the ball can come back through an older key.
        // Only retract keys that would obstruct a later arc. Their posts
        // telescope into the wall after the strike, never before it.
        for(int j=0;j<Keys.Length;j++)
        {
            Flight arc=j+1<Keys.Length?Keys[j+1].Incoming:Exit;
            double ceiling=arc.A.Y+arc.Rise+radius+112;
            for(int i=j;i>=0 && i>j-45 && Keys[i].Center.Y<ceiling;i--)
            {
                var key=Keys[i];
                if(key.Retract>0)continue;
                for(int s=1;s<=96;s++)
                {
                    double u=s/96.0;
                    var p=arc.At(u);
                    var fixture=p-key.Face;
                    bool blocked=Abs(fixture.X*key.Normal.Y-fixture.Y*key.Normal.X)<key.Width*.34+radius &&
                        fixture.Z<radius+key.Depth*.5 && fixture.Dot(key.Normal)<-10 &&
                        fixture.Dot(key.Normal)>-radius-42;
                    if(!blocked && key.Clearance(p)>=radius+(i<j?1:-.001))continue;
                    key.Retract=Max(1e-9,Min(.12,(arc.Start-key.Time+(arc.Stop-arc.Start)*u)*.85));
                    break;
                }
            }
        }
    }

    public int Next(double t)
    {
        int lo=0,hi=Keys.Length;
        while(lo<hi)
        {
            int mid=(lo+hi)/2;
            if(Keys[mid].Time<=t)lo=mid+1;else hi=mid;
        }
        return lo;
    }
    public int FirstBelow(double top)
    {
        int l=0,h=Keys.Length;
        while(l<h)
        {
            int m=(l+h)/2;
            if(Keys[m].Center.Y>top)l=m+1;else h=m;
        }
        return l;
    }
    public Place At(double t,out double spin)
    {
        int n=Next(t);
        var arc=n==Keys.Length?Exit:Keys[n].Incoming;
        spin=5.35*t;
        if(Keys.Length==0)return home;
        var u=arc.U(t);
        return arc.At(u);
    }
}

internal sealed class StagePath
{
    public readonly Line3[] Lines;
    public readonly int Style;
    readonly Key3?[] main,paired;
    readonly double duration;
    public static double RadiusFor(int lane)=>lane==2?42:31;
    public StagePath(Route route,Settings cfg)
    {
        Style=cfg.Stage;duration=route.Duration;
        int total=route.Count;
        main=new Key3?[total];paired=new Key3?[total];
        bool twin=Style==1;
        var rng=new Random(cfg.Seed);
        var lanes=new[]{new List<Key3>(),new List<Key3>()};
        double y=0;
        int alternate=0;
        double phase=rng.NextDouble()*2*PI;
        for(int i=0;i<total;i++)
        {
            var leg=route.Legs[i];double time=leg.End;
            var chord=route.Chord(i);
            if(i>0)
            {
                double dt=time-leg.Start;
                // A bounded scrolling speed, including very short ornaments.
                // Pulses over a phrase alter the scenery, never the beat.
                double speed=302*cfg.Speed*(1+.10*Sin(1.52*time+phase));
                y-=Min(430,dt*speed);
            }
            int count=Max(1,chord.Length);
            int players=twin && count>=2?2:1;
            for(int j=0;j<players;j++)
            {
                int side=players==2?j:twin?alternate:0;
                var lane=lanes[side];
                int pitch=chord.IsEmpty?56+i%16:chord[j].Pitch;
                if(players>1)
                    for(int m=0;m<chord.Length;m++)pitch=j==0?Max(pitch,chord[m].Pitch):Min(pitch,chord[m].Pitch);
                double center=twin?(side==0?-143:143):0;
                double level=y+(twin?(side==0?43:-43):0);
                double reach=twin?82:199;
                int q=lane.Count;
                double sidePhase=phase+side*1.5;
                double x=center+reach*.68*Sin(sidePhase+.7);
                if(q>0)
                {
                    var previous=lane[^1];
                    double dt=time-previous.Time;
                    double local=previous.Center.X-center;
                    double direction=q==1?(local>0?-1:1):Sign(previous.Center.X-lane[^2].Center.X);
                    if(direction==0)direction=side==0?1:-1;
                    double v=(twin?448:530)*Sqrt(cfg.Speed)*(1+.115*Sin(time*2.05+sidePhase));
                    double step=Min(dt*v,reach*1.89);
                    if(Abs(local+direction*step)>reach || (dt>.18 && Abs(local)>.43*reach && direction*local>0))
                        direction=-direction;
                    double room=reach-direction*local;
                    if(room<step*.67 && room<reach){direction=-direction;room=reach-direction*local;}
                    x=previous.Center.X+direction*Min(step,room*(.91+.088*rng.NextDouble()));
                }
                double z=136+Sin(sidePhase+time*1.25)*12;
                var key=new Key3
                {
                    Center=new(x,level,z),
                    Group=i, Lane=twin?side:2,Time=time,Pitch=pitch,
                    Force=Clamp(leg.Strength,0,1),Voices=players==1?count:(j==0?(count+1)/2:count/2)
                };
                if(j==0)main[i]=key;else paired[i]=key;
                lane.Add(key);
            }
            if(twin)alternate=1-alternate;
        }
        Lines=twin ? [new(lanes[0],0),new(lanes[1],1)] : [new(lanes[0],2,Style==3)];
    }

    public double Contact(int group)
    {
        var key=main[group]!;
        if(!key.Touches() || paired[group] is { } second && !second.Touches())return double.PositiveInfinity;
        return key.Time;
    }

    public Place Focus(double time)=>Focus(time,duration);

    // Follow a smooth baseline through the keys, not the bouncing ball.
    // Keeping the camera out of the ballistic motion makes gravity legible.
    public Place Focus(double time,double end)
    {
        double x=0,y=0,n=0;
        foreach(var line in Lines)
        {
            var keys=line.Keys;
            int count=line.Next(BitDecrement(end));
            if(count==0)continue;
            for(int j=-15;j<=15;j++)
            {
                double t=Min(end,time+.055+j*.035);
                int index=Min(count,line.Next(t));
                Place p;
                if(index==0)p=keys[0].Center;
                else if(index==count)p=keys[count-1].Center;
                else
                {
                    var arc=keys[index].Incoming;
                    p=arc.A+(arc.B-arc.A)*arc.U(t);
                }
                double weight=1+Cos(j*PI/16);
                x+=p.X*weight;y+=p.Y*weight;n+=weight;
            }
        }
        return n==0?new(0,0,136):new(Clamp(x/n*.18,-18,18),y/n-38,136);
    }
}

// An ending starts with the last performed strike in the selected interval.
// The bed's damped compression and the ball use the very same displacement.
internal sealed class Landing
{
    public readonly Line3 Line;
    public readonly int Count,Lane;
    public readonly Flight Drop;
    public readonly Place Bed;
    public readonly double Radius;
    public readonly bool Silent;
    public double Start=>Drop.Start;
    public double Stop=>Drop.Stop;
    public double Retraction(int index,double t)
    {
        Key3 k=Line.Keys[index];
        double slide=k.Slide(t);
        if(Count==Line.Keys.Length || index<Count-8 || t<=Start)return slide;
        // A trim can change the exit direction. Clear the final bank
        // after the last impact, without moving the preceding notes.
        double d=Clamp((t-Start)/.10,0,1);
        return Max(slide,(k.Face.Z-2)*d*d*(3-2*d));
    }
    public Landing(Line3 line,double end)
    {
        Line=line;Count=line.Next(BitDecrement(end));
        if(Count==0)return;
        var last=line.Keys[Count-1];Lane=last.Lane;
        Radius=StagePath.RadiusFor(Lane);
        Drop=Launch(last);
        Bed=Drop.B-new Place(0,Radius,0);
    }
    // A trimmed rest has no last key. Release the marbles from rest
    // without fabricating a musical attack or borrowing a later note.
    public Landing(Line3 line,int lane,double start)
    {
        Line=line;Silent=true;Lane=lane;Radius=StagePath.RadiusFor(lane);
        double x=lane==2?0:lane==0?-150:150;
        var a=new Place(x,235,150);
        var b=new Place(x,-208,150);
        Drop=new(start,start+Sqrt(2*(a.Y-b.Y)/Flight.G),a,b);
        Bed=b-new Place(0,Radius,0);
    }
    public static Flight Launch(Key3 last)
    {
        double x=last.Lane==2?0:last.Lane==0?-150:150;
        double v=505+last.Force*129;
        double height=292+(last.Lane==0?62:0);
        double dt=(v+Sqrt(v*v+2*Flight.G*height))/Flight.G;
        var target=new Place(x,last.Center.Y-height,150);
        return new(last.Time,last.Time+dt,last.Center,target);
    }
    public Place At(double time,bool catchBall,out double spin,out double sag,out double energy)
    {
        spin=5.35*time;sag=energy=0;
        if(Silent && time<Start){spin=Start*5.35;return Drop.A;}
        if(!Silent && (Count==0 || time<Start))return Line.At(time,out spin);
        if(time<=Stop)return Drop.At(Drop.U(time));
        double elapsed=time-Stop;
        var velocity=Drop.Tangent(1)*(1/Drop.Duration);
        if(!catchBall)return Drop.B+velocity*elapsed-new Place(0,.5*Flight.G*elapsed*elapsed,0);
        spin=5.35*(Stop+.18*(1-Exp(-elapsed/.18)));
        double speed=-velocity.Y;
        for(int n=0;n<3;n++)
        {
            double contact=n==0?.145:.114;
            double restitution=n==0?.38:n==1?.29:.07;
            double omega=PI/contact;
            double damping=-Log(restitution)/contact;
            energy=Clamp(speed/1600,0,1)*Exp(-elapsed*6);
            if(elapsed<contact)
            {
                sag=speed/omega*Sin(elapsed*omega)*Exp(-damping*elapsed);
                return Drop.B-new Place(0,sag,0);
            }
            elapsed-=contact;
            speed*=restitution;
            double rebound=2*speed/Flight.G;
            if(elapsed<rebound)return Drop.B+new Place(0,elapsed*(speed-.5*Flight.G*elapsed),0);
            elapsed-=rebound;
        }
        energy=0;
        return Drop.B;
    }
}
