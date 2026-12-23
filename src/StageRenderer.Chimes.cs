using System.Numerics;
using static System.Math;
using V=System.Numerics.Vector3;
using Q=System.Numerics.Quaternion;

namespace MusicBall;

internal sealed partial class StageRenderer
{
    void Chimes(double time)
    {
        var gold=new V(.96f,.665f,.265f);
        var aged=new V(.53f,.278f,.095f);
        void Filament(V a,V b,float r,V c,int mat=Black)
        {
            V d=b-a;
            float len=d.Length();
            if(len<.001f)return;
            d/=len;
            var q=d.Y<-.99999f?new Q(1,0,0,0):Q.Normalize(new Q(d.Z,0,-d.X,1+d.Y));
            Add(2,(a+b)*.5f,new(2*r,len+.42f,2*r),q,mat,c);
        }
        // A suspended brass mobile with two floating bows. Each tube
        // swings from its own pivot after its clapper strikes the rim.
        for(int row=0;row<2;row++)
        {
            V Crown(float x)=>new(x,406-row*348+57*MathF.Cos(x*.0097f+row*.58f),146);
            var previous=Crown(-289);
            for(int i=1;i<=36;i++)
            {
                var next=Crown(-289+578*i/36f);
                Filament(previous,next,4.2f,gold);
                Filament(previous-V.UnitY*11,next-V.UnitY*11,1.45f,brass,Steel);
                previous=next;
            }
            for(int side=-1;side<=1;side+=2)
            {
                var end=Crown(side*289);
                Orb(end,9,Black,gold,Q.Identity);
                var anchor=Crown(side*213);
                Anchor(anchor,3);
                Orb(anchor,7.2f,Steel,brass,Q.Identity);
                if(row==0)Filament(anchor,new(142*side,790,131),1.4f,brass);
                else Filament(anchor,Crown(side*289)+V.UnitY*365,1.3f,brass);
            }
            for(int j=0;j<8;j++)
            {
                int k=j+row*8;
                var slot=deck!.Keys[k].Top;
                V pivot=Crown(slot.X)-new V(0,11,0);
                var tint=VoiceColor(k);
                var (level,_,age)=ActionAt(k,time);
                float kick=age>1.62?0:(float)(.15*Sin(age*15.4)*Exp(-age*2.06));
                if(approaching[k]>=0)kick*=Min(1,(float)(deck.Drops[approaching[k]].At-time)*14);
                var q=Q.CreateFromYawPitchRoll(0,kick,kick*(k%2==0?.68f:-.68f));
                V P(float h,float z=0)=>pivot+V.Transform(new V(0,-h,z),q);
                float len=pivot.Y-slot.Y;
                float start=Max(26,len*.23f);
                void Ring(float h,float depth,float radius,V c,int mat,float light=0)=>
                    Add(2,P(h,9.5f),new(2*radius,depth,2*radius),q,mat,c,light,tint);
                Orb(pivot,5.7f,Black,brass,Q.Identity);
                Filament(pivot,P(start,9.5f),1.3f,aged);
                Orb(P(start-7,9.5f),6,Steel,brass,q);
                var metal=V.Lerp(tint,ivory,.42f);
                Ring((start+len)*.5f,len-start,13.8f,metal,Paint,level);
                Ring(start,9,15.6f,brass,Black);
                Ring(start+8,3.4f,15.4f,brass,Steel);
                Ring(start+18,2.5f,14,tint*.85f,Lamp,level);
                Ring(len-22,3,14.4f,brass,Black);
                Ring(len-13,13,16.2f,metal,Paint,level);
                Ring(len-6,8,18.6f,gold,Black);
                Ring(len,6,21.5f,level>.06f?V.Lerp(tint,V.One,.39f):brass,level>.06f?Lamp:Black,level);
                Ring(len+3,2.3f,21.5f,brass,Steel);
                Filament(P(len+3,9.5f),P(len+26,9.5f),1.25f,brass);
                Orb(P(len+26,9.5f),6.9f,level>.05f?Lamp:Steel,level>.05f?tint:brass,q,level,tint);
                var leaf=Q.Normalize(q*Q.CreateFromAxisAngle(V.UnitZ,.7854f));
                Box(P(len+43,9.5f),new(12,12,3),leaf,Black,brass,level,tint);
                if(age>=0 && age<.47)
                    for(int m=0;m<11;m++)
                    {
                        double a=m*2*PI/11;
                        float r=(float)(16+age*173);
                        var pt=slot+new V(r*(float)Cos(a),r*(float)Sin(a)-(float)(age*age*222),18);
                        Orb(pt,(float)(2.7*(1-age/.47)),Lamp,V.Lerp(tint,V.One,.41f),q);
                    }
            }
        }
        // Small illuminated beads hanging from the lower bow.
        for(int i=-5;i<=5;i++)
        {
            float x=i*46;
            float y=-405+Abs(i)*11;
            var a=new V(x,y,85);
            if(i<5)Filament(a,new(x+46,-405+Abs(i+1)*11,85),1.28f,gold);
            if(Abs(i)==5)Anchor(a,2);
            var b=a-new V(0,41+27*MathF.Cos(i*1.5f),0);
            Filament(a,b,1.03f,brass);
            Orb(b,4.6f,Lamp,new(1,.73f,.36f),Q.Identity);
            Box(b-V.UnitY*15,new(13,13,3),Q.CreateFromAxisAngle(V.UnitZ,.7854f),Black,brass);
        }
    }
}
