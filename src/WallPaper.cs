using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace MusicBall;

// Periodic maps are generated only once per material. Keep only managed
// pixels in the cache; a preview and an export can use different canvases.
internal sealed class WallPaper : IDisposable
{
    const int W=768,H=1024;
    const float Pixel=1.5f;
    static readonly Lazy<int[]>[] Maps=Enumerable.Range(1,6)
        .Select(kind=>new Lazy<int[]>(()=>Build(kind))).ToArray();
    static readonly float[] RandomField=MakeField();
    readonly SKBitmap tile;
    readonly SKShader texture;
    readonly SKColorFilter tone;
    readonly SKPaint wall,room;
    readonly float parallax,drift;
    SKMatrix projection;
    float originX,originY;
    public SKColor Core {get;}

    public WallPaper(int index)
    {
        // The path is a slightly lighter or darker exposure of the same
        // material. Repeated rooms must not compound the tint at crossings.
        (uint inside,uint wash,parallax,drift)=index switch
        {
            1=>(0xff090c16u,0x1fbfd3f0u,.098f,0f),
            2=>(0xff071a36u,0x3517365du,.077f,-4f),
            3=>(0xff250f0bu,0x33452012u,.30f,0f),
            4=>(0xff090721u,0x2baccbf9u,.068f,3f),
            5=>(0xff211a27u,0x39563c37u,.24f,0f),
            6=>(0xff0a1424u,0x34162443u,.28f,0f),
            _=>throw new ArgumentOutOfRangeException(nameof(index))
        };
        Core=new SKColor(inside);
        var map=Maps[index-1].Value;
        tile=new SKBitmap(W,H,SKColorType.Bgra8888,SKAlphaType.Opaque);
        Marshal.Copy(map,0,tile.GetPixels(),map.Length);
        tile.NotifyPixelsChanged();
        tile.SetImmutable();
        texture=SKShader.CreateBitmap(tile,SKShaderTileMode.Repeat,SKShaderTileMode.Repeat);
        tone=SKColorFilter.CreateBlendMode(new SKColor(wash),SKBlendMode.SrcOver);
        wall=new SKPaint {Shader=texture,FilterQuality=SKFilterQuality.Low};
        room=new SKPaint {Shader=texture,ColorFilter=tone,FilterQuality=SKFilterQuality.Low};
    }

    public void Draw(SKCanvas g,SKPoint cam,double time)
    {
        // Reduce in double precision before converting to Skia coordinates.
        // All motion is a function of position and time, including on seek.
        float x=(float)(((double)cam.X*parallax+drift*time)/(double)Pixel%W)+W*.5f-360/Pixel;
        float y=(float)((double)cam.Y*parallax/Pixel%H)+H*.5f-640/Pixel;
        originX=cam.X-360-x*Pixel;
        originY=cam.Y-640-y*Pixel;
        g.Save();
        g.Scale(Pixel,Pixel);
        g.Translate(-x,-y);
        projection=g.TotalMatrix;
        g.DrawRect(x,y,720/Pixel,1280/Pixel,wall);
        g.Restore();
    }

    public void Room(SKCanvas g,SKRect rect)
    {
        // Reuse the exact texture matrix from Draw, even very far from
        // world zero. This also prevents a moving seam between rooms.
        g.Save();
        g.SetMatrix(projection);
        g.DrawRect((rect.Left-originX)/Pixel,(rect.Top-originY)/Pixel,
            rect.Width/Pixel,rect.Height/Pixel,room);
        g.Restore();
    }

    public void Dispose()
    {
        room.Dispose();wall.Dispose();tone.Dispose();texture.Dispose();tile.Dispose();
    }

    static float[] MakeField()
    {
        var random=new Random(309427);
        var field=new float[65536];
        for(int i=0;i<field.Length;i++)field[i]=2*random.NextSingle()-1;
        return field;
    }
    static float Curve(float v)=>v*v*(3-2*v);
    static float Smooth(float a,float b,float v)=>Curve(Math.Clamp((v-a)/(b-a),0,1));
    static float Wrap(float v)=>v-Floor(v+.5f);
    static float Bell(float d)=>Exp(-d*d);
    static float Glow(float u,float v,float x,float y,float w,float h)
        =>Bell(Wrap(u-x)/w)*Bell(Wrap(v-y)/h);

    // Both repetition counts are powers of two, including those used by
    // the finer octaves and domain warps. The two tile edges meet smoothly.
    [MethodImpl(MethodImplOptions.AggressiveInlining|MethodImplOptions.AggressiveOptimization)]
    static float Noise(float u,float v,int nx,int ny,int seed=0)
    {
        float x=u*nx,y=v*ny;
        int i=(int)Floor(x),j=(int)Floor(y);
        float fx=Curve(x-i),fy=Curve(y-j);
        int l=i&(nx-1),r=(i+1)&(nx-1);
        int t=(j&(ny-1))*257+seed,b=((j+1)&(ny-1))*257+seed;
        float a=RandomField[(t+l)&65535],c=RandomField[(b+l)&65535];
        float top=a+(RandomField[(t+r)&65535]-a)*fx;
        return top+(c+(RandomField[(b+r)&65535]-c)*fx-top)*fy;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static float Mist(float u,float v,int seed)=>
        .53f*Noise(u,v,4,8,seed)+.265f*Noise(u,v,8,16,seed+379)+
        .126f*Noise(u,v,16,32,seed+2021)+.059f*Noise(u,v,32,64,seed+716)+
        .027f*Noise(u,v,64,128,seed+101);

    static int[] Build(int kind)
    {
        int[] pixels=new int[W*H];
        Parallel.For(0,H,new ParallelOptions{MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount/2,1,8)},y=>
        {
            float v=(y+.5f)/H;
            for(int x=0;x<W;x++)
            {
                float u=(x+.5f)/W;
                V rgb=kind switch
                {
                    1=>Theatre(u,v),2=>Sky(u,v),3=>Wood(u,v),
                    4=>Aurora(u,v),5=>Marble(u,v),_=>Panels(u,v)
                };
                // A tiny fixed dither softens colour bands without temporal noise.
                float grain=RandomField[((y*W+x)*29+y*47)&65535];
                rgb=V.Clamp(rgb+new V(grain*1.35f+.5f),V.Zero,new V(255));
                pixels[y*W+x]=unchecked((int)0xff000000)|((int)rgb.X<<16)|((int)rgb.Y<<8)|(int)rgb.Z;
            }
        });
        if(kind==4)ScatterStars(pixels);
        return pixels;
    }

    // Each pixel kernel only runs during its first use. Compile it directly
    // at the optimised tier rather than waiting for tiered JIT promotion.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static V Theatre(float u,float v)
    {
        float d=Wrap(u+v-.985f);
        float window=.63f*Bell(d/.15f)+.44f*Bell((d+.17f)/.05f)+.29f*Bell((d-.14f)/.025f);
        float warmth=Glow(u,v,.74f,.29f,.24f,.17f);
        return new V(20,24,34)+new V(27,36,52)*window*(.75f+.23f*Noise(u,v,4,4))+
            new V(42,28,16)*warmth+new V(6,19,28)*Glow(u,v,.27f,.72f,.22f,.25f);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static V Sky(float u,float v)
    {
        float height=.5f-.5f*Cos(Tau*(v-.132f));
        V sky=V.Lerp(new V(38,93,175),new V(129,204,243),height);
        float x=u+.06f*Noise(u,v,4,8,5164);
        float y=v+.024f*Noise(u,v,8,16,133);
        float billow=Mist(x,y,73);
        float under=Mist(x+.012f,y-.032f,73);
        float detail=Abs(Noise(x,y,32,64,237))+.38f*Abs(Noise(x,y,64,128,331));
        float edge=billow+.18f*height+.09f*Noise(u,v,2,4,2384)-.054f*detail;
        float amount=Smooth(.004f,.33f,edge);
        float rim=Smooth(-.24f,.19f,billow-under-.04f*detail);
        V cloud=V.Lerp(new V(154,187,225),new V(255,249,237),rim);
        sky=V.Lerp(sky,cloud,.92f*amount);
        sky+=new V(25,20,11)*(Noise(u+v,v,16,2,934)+1)*.4f;
        return sky+new V(92,64,26)*Glow(u,v,.65f,.242f,.25f,.15f);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static V Wood(float u,float v)
    {
        float board=8*v+.23f,row=Floor(board);
        float seam=Wrap(board);
        float hue=Noise(0,row/8,1,8,314);
        u+=hue*.37f;
        float bend=Noise(u,v,2,8,752)+.38f*Noise(u,v,4,16,16);
        float knot=0;
        if(row is 1 or 4 or 6)
        {
            float dx=Wrap(u-.48f)/.128f,dy=(board-row-.48f)*3.73f;
            float radius=Sqrt(dx*dx+dy*dy);
            bend+=1.63f*Bell(radius);
            knot=Bell(radius*3.38f)+.4f*Bell((radius-.47f)/.054f);
        }
        float rings=68*v+3.5f*bend+.45f*Noise(u,v,4,64,6);
        float growth=Smooth(-.12f,1,Sin(Tau*rings))*(.53f+.45f*Noise(u,v,4,64,27));
        float pores=Noise(u,v,8,512,2010);
        float fibers=.45f*pores+.25f*Noise(u,v,16,256,995)+.30f*Noise(u,v+.018f*bend,4,128,63);
        V oak=new V(146,78,37)+new V(25,18,10)*hue+new V(15,13,9)*bend+
            new V(34,24,15)*fibers-new V(35,21,10)*growth-new V(71,46,25)*knot;
        oak+=new V(38,36,23)*(.5f+.5f*Cos(Tau*(u+v-hue*.37f)));
        oak+=new V(1,.8f,.5f)*(31*Bell((seam-.012f)/.008f)-64*Bell(seam/.009f));
        return oak;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static V Aurora(float u,float v)
    {
        float angle=Tau*u;
        float d=Wrap(v-.43f-.114f*Sin(angle+.96f)-.045f*Sin(3*angle-.42f)-.031f*Noise(u,v,8,8));
        float streak=u+.18f*Sin(Tau*v);
        float ray=.91f+.16f*Noise(streak,v,128,4,555)+.26f*Noise(streak,v,32,4,170);
        float green=Bell(d/(d<0?.13f:.035f))*ray;
        float purple=Bell(Wrap(d-.205f-.082f*Cos(2*angle))/.096f);
        return new V(9,11,37)+new V(9,27,53)*(.55f+.48f*Noise(u,v,4,4))+
            new V(28,145,117)*green*(.67f+.24f*Sin(angle))+
            new V(98,39,146)*purple*(.55f-.42f*Sin(angle))+
            new V(12,13,29)*(Mist(u,v,748)+.83f);
    }

    static void ScatterStars(int[] pixels)
    {
        var rng=new Random(19077);
        for(int i=0;i<1730;i++)
        {
            int x=rng.Next(W),y=rng.Next(H);
            float m=rng.NextSingle();
            int reach=m>.989f?6:m>.928f?2:1;
            for(int dy=-reach;dy<=reach;dy++)
            for(int dx=-reach;dx<=reach;dx++)
            {
                int p=((y+dy+H)%H)*W+(x+dx+W)%W;
                int old=pixels[p];
                float r2=dx*dx+dy*dy;
                float star=Exp(-r2/(.33f+m*.52f))*(.15f+.82f*m*m);
                if(reach==6)star+=.15f*Exp(-r2*.10f)+((dx==0 || dy==0)?.25f*Exp(-r2*.055f):0);
                int r=Math.Min(255,((old>>16)&255)+(int)(star*206));
                int g=Math.Min(255,((old>>8)&255)+(int)(star*226));
                int b=Math.Min(255,(old&255)+(int)(star*255));
                pixels[p]=unchecked((int)0xff000000)|(r<<16)|(g<<8)|b;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static V Marble(float u,float v)
    {
        float warp=Mist(u,v,2207);
        float stone=Mist(u+warp*.078f,v+warp*.035f,17);
        float d=Wrap(u+v+.14f+warp*.28f+stone*.07f);
        float branch=Wrap(u-v+.25f+stone*.23f+warp*.08f);
        float thread=Bell(d/.0028f);
        float quartz=Bell(d/.026f)+.66f*Bell(branch/.019f);
        float gold=thread*Smooth(-.25f,.22f,stone)+.5f*Bell(branch/.002f);
        return new V(232,222,207)+new V(19,20,18)*stone+new V(10,14,17)*warp-
            new V(25,23,21)*quartz-new V(45,69,85)*gold+
            new V(16,16,15)*Bell((d+.006f)/.006f);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static V Panels(float u,float v)
    {
        float x=Wrap(u*2+.36f),y=Wrap(v*2-.34f);
        V lacquer=new V(79,101,142)+new V(58,53,47)*(.5f+.5f*Sin(Tau*(u-v)))+
            new V(24,19,15)*Glow(u,v,.72f,.28f,.19f,.25f);
        float bevel=Bell((x-.006f)/.0034f)+Bell((y-.005f)/.0025f);
        float join=Max(Bell(x/.004f),Bell(y/.0033f));
        lacquer=V.Lerp(lacquer+new V(31,32,33)*bevel,new V(17,23,38),join);
        float sx=(Abs(x)-.034f)*384,sy=(Abs(y)-.026f)*512;
        float dist=Sqrt(sx*sx+sy*sy);
        if(dist<3.6f)
            lacquer=V.Lerp(lacquer,new V(31,39,61)+new V(101,108,119)*Bell((dist-1.9f)/.85f),
                1-Smooth(2.5f,3.6f,dist));
        return lacquer;
    }
}
