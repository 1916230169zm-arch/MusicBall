using System.Numerics;
using V=System.Numerics.Vector3;
using Q=System.Numerics.Quaternion;

namespace MusicBall;

internal sealed partial class StageRenderer
{
    // The plane through rest is the contact surface. Keep the crowns of
    // the central threads tangent to the sphere throughout compression.
    void Trampoline(Vector3 rest,float radius,float sag,float energy,int lane)
    {
        V y=V.UnitY;
        float rx=lane==2?165:125,rz=lane==2?112:103;
        float tension=Math.Clamp(sag/(radius*1.45f),0,1);
        float nx=rx-21-4*tension,nz=rz-21-4*tension;
        float hem=.12f*sag;
        V pad=lane switch
        {
            0=>new(.13f,.27f,.69f),
            1=>new(.76f,.36f,.12f),
            _=>new(.79f,.31f,.46f)
        };
        V trim=lane switch
        {
            0=>new(.16f,.68f,1),
            1=>new(1,.64f,.19f),
            _=>new(1,.53f,.74f)
        };
        V nylon=new(.086f,.11f,.18f);
        V warp=V.Lerp(nylon,pad,.23f),weft=V.Lerp(nylon,trim,.31f);
        const float thread=.88f;
        void Cord(V a,V b,float r,V color,int mat=Paint,float light=0,float overlap=.4f)
        {
            V d=b-a;
            float length=d.Length();
            d/=length;
            Q q=Q.Normalize(new Q(d.Z,0,-d.X,1+d.Y));
            Add(2,(a+b)*.5f,new(2*r,length+overlap,2*r),q,mat,color,light,trim);
        }

        // Two chromed cantilevers carry the hoop. The brace mounts sit
        // outside the pocket of the bed at its deepest deflection.
        for(int s=-1;s<=1;s+=2)
        {
            V edge=rest+new V(s*rx*.809017f,0,rz*.587785f);
            V front=edge-y*12;
            V basePin=new(front.X,rest.Y-94,15);
            Anchor(front,3.55f);
            Anchor(basePin,3.05f);
            Rod(basePin,front,2.9f);
            Rod(front,edge,4.3f,Black);
            Rod(front-V.UnitZ*(rz*1.17557f),edge-V.UnitZ*(rz*1.17557f),4.3f,Black);
            Rod(front-V.UnitZ*15,front,5.2f,Black);
            Orb(front,5.6f,Steel,chrome,Q.Identity);
        }

        // A padded hoop, a chrome lower bead, and a flush light strip.
        // Each tensioner stretches toward the moving hem of the bed.
        const int sides=40;
        V ring=default,lip=default,edgeLight=default,binding=default;
        for(int i=0;i<=sides;i++)
        {
            var (sn,cs)=MathF.SinCos(MathF.Tau*(i%sides)/sides);
            V normal=V.Normalize(new V(cs/rx,0,sn/rz));
            V p=rest+new V(rx*cs,0,rz*sn);
            V q=p+normal*4.2f-y*4.8f;
            V l=p+normal*6.45f+y*1.3f;
            V b=rest+new V(nx*cs,-hem-thread,nz*sn);
            if(i>0)
            {
                Cord(ring,p,6.65f,pad,Paint,energy*.59f,1.35f);
                Rod(lip,q,2.35f,Steel,.65f);
                Cord(edgeLight,l,1.2f,trim*.79f,Lamp,energy);
                Cord(binding,b,2.1f,nylon,Paint,energy*.32f,.55f);
                if(i%2==0)
                {
                    Rod(b,p,1.08f);
                    Rod(V.Lerp(b,p,.19f),V.Lerp(b,p,.58f),2.1f,Black);
                }
                if(i%5==0) Orb(p+y*5.6f,1.85f,Steel,chrome,Q.Identity);
            }
            ring=p;lip=q;edgeLight=l;binding=b;
        }

        // Both families of elastic cords sample the same elliptical bowl.
        // Endpoints lie on the moving binding. Even subdivisions put a
        // vertex at the point of maximum displacement on every strand.
        V Point(float x,float z)
        {
            // A small flat contact patch keeps the first straight span on
            // either side of the centre from cutting into the marble.
            float bowl=MathF.Max(0,(9*(x*x+z*z)-1)/8);
            return rest+new V(nx*x,(sag-hem)*bowl-sag-thread,nz*z);
        }
        void Weave(bool alongX,int halfCount,int spans)
        {
            for(int i=1-halfCount;i<halfCount;i++)
            {
                float u=(float)i/halfCount;
                float half=MathF.Sqrt(1-u*u);
                V last=default;
                for(int j=0;j<=spans;j++)
                {
                    float v=half*(2f*j/spans-1);
                    V next=alongX?Point(v,u):Point(u,v);
                    if(j!=0)
                        Cord(last,next,alongX?thread*.91f:thread,alongX?weft:warp,
                            Paint,energy*.62f*(1-u*u),.65f);
                    last=next;
                }
            }
        }
        Weave(true,6,10);
        Weave(false,9,6);
    }
}
