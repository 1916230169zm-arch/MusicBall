// Coordinates are in design pixels. +Z points away from the back wall.
cbuffer Frame : register(b0)
{
    float4 eye, right, up, forward;
    float4 viewport;         // 1/w, 1/h, centre of the light's orthographic frustum
    float4 ball[4];          // centre.xyz, radius
    float4 lightTint[4];     // radiance, impact
    float4 strike[16];       // key light position.xyz, width
    float4 pulse[16];        // reflected colour and strength
    float4 bloom;            // inverse dimensions of the reduced image, key light count
    float4 media;            // gain, aspect, half-widths of the title and counter
};
cbuffer PianoStrip : register(b1)
{
    float4 zone[192];
    float4 washBand[192];
};
Texture2D<float> lightDepth : register(t0);
Texture2D<float4> behind : register(t1);
Texture2D<float4> wallpaper : register(t6);
SamplerComparisonState pcf : register(s0);
SamplerState linearClamp : register(s1);

struct Instance
{
    float4 center : CENTER;
    float4 extent : EXTENT;
    float4 rot : ROTATION;
    float4 color : COLOR0;
    float4 accent : COLOR1;
    float4 cut : MITER;
};
struct Vertex
{
    float3 unit : POSITION;
    float3 normal : NORMAL;
};
float3 rotateBy(float4 q, float3 p) { return p + 2 * cross(q.xyz, cross(q.xyz,p) + q.w*p); }
// right.w selects the instrument and format, forward.w selects a separate
// wall finish. The piano has the same design pixel scale in landscape.
bool recital() { return right.w==4; }
// Piano frames carry pixels per world unit in eye.w. Older hosts send
// a perspective focal length in the thousands through the same ABI.
bool orthographic() { return recital() && eye.w<10; }
float3 viewDirection(float3 p) { return orthographic() ? -forward.xyz : normalize(eye.xyz-p); }
bool nocturne() { return right.w==3; }
bool paleWall() { return forward.w==2 || forward.w==5; }
bool customWall() { return forward.w==7 && media.y>0; }
float3 wallImage(float2 uv) { return wallpaper.SampleLevel(linearClamp,uv,0).rgb*media.x; }
float2 gate() { return recital() ? float2(1280,720) : float2(720,1280); }
float2 shadowBox() { return recital() ? float2(1250,860) : float2(768,1152); }
float4 project(float3 p)
{
    float3 d = p - eye.xyz;
    float z = dot(d,forward.xyz);
    float2 xy = float2(dot(d,right.xyz), dot(d,up.xyz))*eye.w/(gate()*.5);
    if (orthographic()) return float4(xy, (z-2)/7998.0, 1);
    return float4(xy, (z-2)*(8000.0/7998.0), z);
}
float2 texcoord(float3 p)
{
    float4 h = project(p);
    return .5 + float2(.5,-.5)*h.xy/max(1,h.w);
}
float2 slope() { return right.w < 1.5 || recital() ? float2(-.17,.695) : float2(.58,.61); }
float2 onWall(float3 p) { return p.xy - p.z*slope(); }
float band(float t, float width, float feather) { return 1-smoothstep(width-feather,width+feather,abs(t)); }
float square(float x) { return x*x; }
float gauss(float2 v) { return exp2(-dot(v,v)); }
float peak(float3 c) { return max(c.r,max(c.g,c.b)); }

// The frame moves vertically with the music. up.w is the origin of this
// frame on the wall, wrapped at 3840 units. All world lighting repeats
// continuously across the wrap, including the projected window dividers.
float windowLight(float2 wall)
{
    float y = wall.y + up.w;
    bool day = right.w < 1.5;
    float x = day ? wall.x : -wall.x;
    float coordinate = y + (day ? 1.31 : 1.51)*x;
    float d = (frac((coordinate + (day ? 92 : -48))/1280 + .5)-.5)*1280;
    float panes = band(d,457,133)*(1-.63*band(d+107,54,78)-.42*band(d-182,35,61));
    float transom = (frac((y-.88*x-520)/1920+.5)-.5)*1920;
    float edge = 1-smoothstep(30,780,x);
    return panes*(1-.56*band(transom,48,86))*(.5+.5*edge);
}
float4 lightClip(float3 p)
{
    return float4((onWall(p) - viewport.zw)/shadowBox(), (896-p.z)/(recital()?1696:1024), 1);
}

// The same vertex buffers serve different aspect ratios. Radius is measured in
// world units, so the bevel remains circular even on a long, thin piano key.
float3 localPoint(Vertex v, Instance i)
{
    float3 r = .5*i.extent.xyz;
    if (i.center.w == 1) return r*v.unit;
    if (i.extent.w == 9) {
        float3 p = r*v.unit;
        p.y += dot(p.xz, p.y > 0 ? i.cut.xy : i.cut.zw);
        return p;
    }
    float k = min(r.x,min(r.y,r.z));
    float fillet = i.center.w == 2 ? min(k*.26, .8) : min(k*.25,2.4);
    if (i.extent.w == 8) fillet = 0;
    if (i.extent.w == 18) fillet = 0;
    if (i.extent.w == 12 || i.extent.w == 13 || (recital() && i.extent.w == 6))
        fillet=min(k*.16,1.17);
    float3 p=v.unit*(r-fillet)+v.normal*fillet;
    // The front and shoulder of a natural meet flush. Chamfer only the
    // exposed ends, never the two touching cross sections of the same key.
    if(recital() && (i.extent.w==12 || i.extent.w==6) && r.y>9 && r.z>17) {
        bool join=r.z<40 ? v.unit.z<0 : v.unit.z>0;
        if(join) {
            p.z=r.z*v.unit.z;
            float2 slopeXY=v.normal.xy;
            p.xy=v.unit.xy*(r.xy-fillet)+fillet*slopeXY/max(.001,length(slopeXY));
        }
    }
    return p;
}
struct Interpolants
{
    float4 pos : SV_Position;
    sample float3 world : TEXCOORD0;
    sample float3 normal : TEXCOORD1;
    sample float3 local : TEXCOORD2;
    nointerpolation float4 base : COLOR0;
    nointerpolation float4 accent : COLOR1;
    nointerpolation float4 extent : TEXCOORD3;
};
Interpolants MeshVS(Vertex v, Instance i)
{
    Interpolants o;
    o.local = localPoint(v,i);
    o.world = rotateBy(i.rot,o.local)+i.center.xyz;
    float3 n = v.normal;
    if (i.center.w == 1) n = normalize(n/max(i.extent.xyz,.001));
    o.normal = rotateBy(i.rot,n);
    if(recital() && (i.extent.w==12 || i.extent.w==6) && i.extent.y>18 && i.extent.z>34 &&
        (i.extent.z<80 ? v.unit.z<0 : v.unit.z>0) && abs(n.y)>.01)
        o.normal=rotateBy(i.rot,normalize(float3(n.xy,0)));
    o.pos = project(o.world);
    o.base = i.color;
    o.accent = i.accent;
    if (i.extent.w == 1) o.accent.w = i.center.x*.167+i.extent.x*3.7;
    if (i.extent.w == 17) o.accent.w = i.center.x*.239+i.center.z*.796;
    o.extent = i.extent;
    return o;
}
float4 LightVS(Vertex v, Instance i) : SV_Position
{
    // The counter and printed name are flush with the case.
    if (recital() && (i.extent.w==18 || (i.extent.w==6 && i.center.w==1)))
        return float4(-2,-2,0,1);
    return lightClip(rotateBy(i.rot,localPoint(v,i))+i.center.xyz);
}

float2 quad(uint id)
{
    const float2 corners[6] = {float2(-1,1),float2(1,1),float2(-1,-1),float2(-1,-1),float2(1,1),float2(1,-1)};
    return corners[id%6];
}
float area(float2 a, float2 b) { return abs(a.x*b.y - a.y*b.x); }
struct Shadow
{
    float4 pos : SV_Position;
    float2 delta : TEXCOORD0;
    nointerpolation float4 kernel : TEXCOORD1;
    nointerpolation float3 tint : COLOR;
};

// Project the support of each mesh onto the wall, then convolve its second
// moments with a finite area light. Long supports are integrated in four
// sections so their shadows sharpen continuously near the wall fasteners.
Shadow PenumbraVS(Instance i, uint id : SV_VertexID)
{
    Shadow o = (Shadow)0;
    float3 r = .5*i.extent.xyz;
    float3 x = rotateBy(i.rot,float3(r.x,0,0));
    float3 y = rotateBy(i.rot,float3(0,r.y,0));
    float3 z = rotateBy(i.rot,float3(0,0,r.z));
    float3 mid = i.center.xyz;
    if(recital())mid.z-=bloom.w;
    bool rod = i.center.w == 2;
    bool marble = i.center.w == 1;
    uint section = id / 6;
    // Sliding keys disappear into the wall. Only their exposed length
    // blocks a light in front of the wall. Ignore tiny luminous particles.
    bool litKey=(nocturne() || recital()) && !rod && !marble && r.y>=1.5 && r.z>=4;
    if ((i.extent.w==6 && !litKey) || mid.z+abs(x.z)+abs(y.z)+abs(z.z)<=0 ||
        (recital() && (i.extent.w==14 || i.extent.w==17 || i.extent.w==18))) {
        o.pos = float4(-2,-2,0,1);
        return o;
    }
    if (!rod && !marble && abs(z.z)>.999*r.z && mid.z<abs(z.z)) {
        float exposed = max(0,mid.z+abs(z.z));
        mid.z = exposed*.5;
        z *= exposed/(2*abs(z.z));
    }
    bool bounce = section == 4;
    if (bounce) {
        if (rod || mid.z<16) {
            o.pos = float4(-2,-2,0,1);
            return o;
        }
    } else if (rod && abs(y.z) > 12) {
        mid += y*(section*.5-.75);
        y *= .25;
    } else if (section > 0) {
        o.pos = float4(-2,-2,0,1);
        return o;
    }
    float2 a = onWall(x), b = onWall(y), c = onWall(z);
    float surface = 4*(area(a,b)+area(b,c)+area(c,a));
    float2 diag = (a*a+b*b+c*c)/3;
    float crossXY = (a.x*a.y+b.x*b.y+c.x*c.y)/3;
    if (marble) {
        surface = 3.14159*max(area(a,b),max(area(b,c),area(c,a)));
        diag = .25*r.x*r.x*(1+slope()*slope());
        crossXY = .25*r.x*r.x*slope().x*slope().y;
    }
    if (rod) surface *= .86;
    float daylight = windowLight(onWall(mid));
    float blur = 1.35+max(mid.z,0)*(right.w<1.5 ? .131 : .171)*(1-.21*daylight);
    if (bounce) blur = 8+max(0,mid.z)*.29;
    float2 streak = slope()*max(mid.z,0)*(bounce ? .1 : .269);
    diag += blur*blur + streak*streak;
    crossXY += streak.x*streak.y;
    float det = max(.001,diag.x*diag.y-crossXY*crossXY);
    float strength = lerp(.277,right.w<1.5 ? .17 : .179,saturate((mid.z-4)/42));
    strength *= .95+.50*daylight;
    if (bounce) strength = .114;
    if (i.extent.w==4 || i.extent.w==10) strength *= .27;
    if (i.extent.w==7 || i.extent.w==6) strength *= .73;
    o.kernel = float4(diag.y,-2*crossXY,diag.x,min(surface*sqrt(det)*.159155,det*1.38)*strength)/det;
    o.delta = quad(id)*sqrt(diag)*3.1;
    float2 origin = bounce ? mid.xy + mid.z*float2(slope().x*.32,-.18) : onWall(mid);
    o.pos = project(float3(origin+o.delta,recital()?bloom.w:0));
    o.tint = right.w < 1.5 ? float3(1,.927,.751) : float3(1,.968,.77);
    return o;
}
float4 PenumbraPS(Shadow i) : SV_Target
{
    float d = dot(i.kernel.xyz, i.delta.xxy*i.delta.xyy);
    return float4(1-i.tint*i.kernel.w*max(0,exp2(-.72135*d)-.008),1);
}

float hash(float2 p)
{
    float3 f = frac(p.xyx*float3(.1031,.1030,.0973));
    f += dot(f,f.yzx+33.33);
    return frac((f.x+f.y)*f.z);
}
float valueNoise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f*f*(3-2*f);
    float t = lerp(hash(cell), hash(cell+float2(1,0)), f.x);
    float b = lerp(hash(cell+float2(0,1)), hash(cell+1), f.x);
    return lerp(t,b,f.y);
}
// Interpolate wrapped lattice corners, so all of the material detail, not
// just the window lighting, survives rebasing the camera by 3840 units.
float tileNoise(float2 w,float2 count)
{
    float2 p=w*(count/3840);
    float2 f=frac(p);
    f=f*f*(3-2*f);
    float x=floor(p.x), y=floor(p.y);
    y-=count.y*floor(y/count.y);
    float next=y>=count.y-1 ? 0 : y+1;
    float a=lerp(hash(float2(x,y)),hash(float2(x+1,y)),f.x);
    float b=lerp(hash(float2(x,next)),hash(float2(x+1,next)),f.x);
    return lerp(a,b,f.y);
}
float clouds(float2 w)
{
    // Arrange broad scalloped masses with short wisps at their edges.
    float2 p=w+float2(1037,277);
    p.y+=.37*p.x;
    float warp=tileNoise(p,float2(9,16))-.5;
    p+=float2(128,72)*warp;
    return .54*tileNoise(p,float2(11,19))+
           .25*tileNoise(p,float2(22,38))+
           .127*tileNoise(p,float2(44,76))+
           .058*tileNoise(p,float2(88,152))+
           .025*tileNoise(p,float2(176,304));
}
float3 skyWall(float2 w,float2 uv)
{
    float3 c=lerp(float3(.248,.555,.853),float3(.664,.856,.944),uv.y);
    c+=float3(.145,.103,.035)*gauss((uv-float2(.22,.23))*float2(2.5,3.1));
    float n=clouds(w);
    float silhouette=smoothstep(.435,.678,n);
    float lining=smoothstep(.466,.551,n)*(1-smoothstep(.59,.743,n));
    float3 cloud=float3(.818,.902,.993)-float3(.22,.17,.09)*smoothstep(.6,.791,n);
    return lerp(c,cloud,silhouette*.86)+float3(.107,.098,.064)*lining;
}
float3 woodWall(float2 w)
{
    float plank=floor((w.x+76)/171);
    float seam=abs(frac((w.x+76)/171+.5)-.5)*171;
    w.y+=hash(float2(plank,9))*1850;
    w.x+=plank*63;
    float swell=tileNoise(w,float2(31,5));
    float warp=tileNoise(w,float2(86,8));
    w.x+=swell*19+warp*7;
    float late=tileNoise(w,float2(142,8));
    float fibre=tileNoise(w,float2(760,26));
    float pores=tileNoise(w,float2(1160,108));
    float rings=sin(w.x*.271+late*5.1+.54*fibre);
    float dye=hash(float2(2,plank));
    float tone=.19+.29*swell+.143*late+.12*fibre+.07*pores+.16*dye+.063*rings;
    float3 c=lerp(float3(.288,.139,.093),float3(.882,.625,.348),tone);
    c*=1-.37*(1-smoothstep(.41,2.3,seam));
    return c+.05*band(seam-2.5,.33,.8);
}
float stars(float2 w,float period,float offset)
{
    float2 p=w/(3840/period)+offset;
    float2 cell=floor(p);
    cell.y-=period*floor(cell.y/period);
    float intensity=hash(cell+18.5);
    float2 center=.17+.66*float2(hash(cell-9.5),hash(cell+11.7));
    float2 d=(frac(p)-center)*(3840/period);
    float2 size=float2(.86,1.02)+.58*intensity;
    return smoothstep(.5,.99,intensity)*(gauss(d/size)+.15*gauss(d/(size*3.3)));
}
float3 polarWall(float2 w,float2 uv)
{
    float3 c=lerp(float3(.046,.074,.156),float3(.121,.052,.219),uv.y);
    float x=w.x;
    float stroke=w.y+x*.27+136*sin(x*.0053)+41*sin(x*.0117);
    float y=(frac(stroke/1280+.665)-.5)*1280;
    float glow=(tileNoise(w,float2(69,9))-.5)*.15+.94;
    float ribs=.49+.29*tileNoise(w,float2(210,10))+.22*tileNoise(w,float2(40,5));
    float3 curtain=lerp(float3(.038,.581,.489),float3(.26,.127,.633),.5+.5*cos(x*.009+stroke*6.283185/1280));
    float veil=exp2(-square(y/(y>0 ? 230 : 43)));
    float edge=exp2(-square(y/20));
    c+=curtain*(.64*veil+.12*edge)*glow*ribs;
    float left=(frac((w.y-.53*x+65*sin(.009*x))/960+.5)-.5)*960;
    c+=float3(.143,.072,.218)*exp2(-square(left/163));
    c+=float3(.55,.754,.971)*(.79*stars(w,76,4)+.43*stars(w,124,13));
    return c;
}
float3 stoneWall(float2 w)
{
    w.y+=.633*w.x;
    float shoulder=tileNoise(w+133,float2(7,9));
    w+=float2(176,273)*shoulder;
    float fine=tileNoise(w,float2(93,117));
    float warp=tileNoise(w,float2(27,31));
    float cloud=tileNoise(w+255,float2(17,16));
    float edge=abs(tileNoise(w+float2(102*warp,136*warp+22*fine),float2(11,13))-.56);
    float vein=1-smoothstep(.004,.019,edge);
    float mist=1-smoothstep(.011,.127,edge);
    float3 c=float3(.931,.905,.85)+float3(.107,.116,.146)*(cloud-.5);
    c-=float3(.095,.114,.121)*mist*(.5+warp);
    c-=float3(.162,.188,.192)*vein*warp;
    c+=float3(.118,.045,-.008)*band(edge-.026,.004,.009)*smoothstep(.42,.64,fine);
    return c;
}
float4 WallPS(Interpolants i) : SV_Target
{
    float2 uv = i.pos.xy*viewport.xy;
    float3 dx = right.xyz*(uv.x-.5)*gate().x;
    float3 dy = up.xyz*(.5-uv.y)*gate().y;
    float3 origin = eye.xyz;
    float3 ray = forward.xyz*eye.w + dx + dy;
    if (orthographic()) {
        origin += (dx+dy)/eye.w;
        ray = forward.xyz;
    }
    float2 p = origin.xy-ray.xy*((origin.z-(recital()?bloom.w:0))/min(-.1,ray.z));
    float2 w = p + float2(0,up.w);
    bool day = right.w < 1.5;
    float shaft = windowLight(p);
    float warmth = .5+.5*cos(6.283185*(w.y/3840+w.x*.00044));
    float3 c;
    float finish=forward.w;
    float daylight=(.856+.158*shaft-.082*uv.y);
    if (customWall()) {
        // One projection for the whole wall, independent of camera motion,
        // panel boundaries and the resolution used by the video decoder.
        c=wallImage(uv);
    } else if (finish==1) {
        c=float3(.064,.084,.099)+.013*shaft;
        c+=float3(.034,.043,.049)*gauss((uv-float2(.38,.34))*float2(2.34,2.48));
        c+=.013*(tileNoise(w,float2(15,20))-.5);
    } else if (finish==2) {
        c=skyWall(w,uv)*(.955+.052*shaft);
    } else if (finish==3) {
        c=woodWall(w)*daylight+float3(.162,.122,.079)*shaft;
    } else if (finish==4) {
        c=polarWall(w,uv);
    } else if (finish==5) {
        c=stoneWall(w)*daylight+float3(.048,.041,.034)*shaft;
    } else if (day && finish==0) {
        // A frosted-blue ambient fill counterbalances the broad amber sun.
        c = i.base.rgb*lerp(float3(.638,.783,.932),float3(.975,.878,.826),uv.x);
        c *= 1.016-.164*uv.y;
        c += float3(.181,.152,.098)*shaft*(.86+.14*warmth);
        c += float3(.146,.113,.086)*gauss((uv-float2(.62,.17))*float2(1.38,2.41));
        c += float3(.032,.094,.105)*gauss((uv-float2(.18,.79))*float2(2.63,3.74));
    } else {
        // The rose glass instrument sits in a deeper, cool evening room.
        float3 base=finish==6 ? float3(.433,.505,.618) : i.base.rgb;
        c = base*lerp(float3(.548,.836,.978),float3(.971,.765,.898),uv.x);
        c *= 1.008-.29*uv.y;
        c += shaft*float3(.133,.15,.169)*(.92+.08*warmth);
        c += float3(.199,.119,.103)*gauss((uv-float2(.845,.12))*float2(1.96,2.76));
        c += float3(.008,.097,.139)*gauss((uv-float2(.07,.63))*float2(2.42,3.17));
    }
    // Thin panel joints catch light along just one lip.
    if (!customWall() && min(i.extent.x,i.extent.y)<12) {
        c *= .635;
        c += .073*shaft;
    }
    [unroll] for (int k=0; k<4; ++k) {
        if (ball[k].w<=0) break;
        float3 b = ball[k].xyz;
        float depth = max(25,b.z);
        float2 nearBall = (p-b.xy+float2(0,.24)*depth)/(35+.41*depth);
        float spill = gauss(nearBall);
        float hit = lightTint[k].w;
        if (nocturne()) {
            c += spill*(.138+.066*hit)*lightTint[k].rgb;
            c += .071*gauss(nearBall*.50)*float3(.72,.62,1);
        } else if (day) {
            c += spill*(.086+.115*hit)*lightTint[k].rgb;
        } else {
            // Concentrated light emerging on the far side of the marble.
            float2 caustic = (p-onWall(b))/(ball[k].w*float2(.79,.53));
            caustic.y += .31*caustic.x;
            float focus = gauss(caustic)*(.08+.113*shaft);
            float arc = exp2(-square((length(caustic)-.89)*3.6))*saturate(-caustic.y);
            c += float3(.64,.91,1)*(.063*spill+focus+.078*arc);
        }
    }
    float3 spill=0;
    [loop] for (int j=0;j<(int)bloom.z;++j) {
        float2 delta = p - (strike[j].xy - strike[j].z*slope()*(nocturne() ? .08 : .29));
        if (recital()) {
            float falloff=gauss(delta/float2(42,142));
            spill+=.273*pulse[j].rgb*pulse[j].w*falloff;
        } else if (nocturne()) {
            float2 q=delta/(float2(.92,.87)*strike[j].w+38);
            spill+=pulse[j].rgb*pulse[j].w*(.153*gauss(q)+.063*gauss(q*.48));
        } else {
            float falloff = gauss(delta/(float2(.92,.74)*strike[j].w+28));
            c+=.20*pulse[j].rgb*pulse[j].w*falloff;
        }
    }
    c+=spill*(1-.66*c)/(1+1.28*spill);
    float grain = customWall() ? 0 : (hash(floor(i.pos.xy))-.5)*.012;
    return float4(c+grain,0);
}

// Percentage-closer filtering for mutual shadows between 3D parts. Contact
// hardening uses a small blocker search and a wider comparison filter.
float visibility(float3 p, float3 n)
{
    float4 shadow = lightClip(p+n*1.05);
    float2 uv = shadow.xy*float2(.5,-.5)+.5;
    float depth = shadow.z-.0008;
    const float2 taps[16] = {
        float2(.13,.08),float2(-.29,.15),float2(.23,-.33),float2(.08,.48),
        float2(-.48,-.23),float2(.54,-.01),float2(-.37,.55),float2(-.18,-.65),
        float2(.61,.42),float2(-.77,.13),float2(.48,-.65),float2(.14,.83),
        float2(-.7,-.52),float2(.91,-.22),float2(-.45,.84),float2(-.26,-.95)
    };
    float2 scale = .5/shadowBox();
    float sum = 0;
    float num = 0;
    [unroll] for (int j=0;j<8;++j) {
        float blocker = lightDepth.SampleLevel(linearClamp,uv + taps[j]*scale*9,0);
        if (blocker < depth) {
            sum += depth-blocker;
            num += 1;
        }
    }
    float radius = 1.2 + min(10, sum*124/max(1,num));
    float shade = 0;
    [unroll] for (int k=0;k<16;++k) {
        shade += lightDepth.SampleCmpLevelZero(pcf,uv+taps[k]*scale*radius,depth);
    }
    float result=shade/16;
    if(recital()) {
        // A broad softbox gives a close hard contact shadow on the key,
        // while high notes cast only faint colour onto the case.
        float distance=sum*1696/max(1,num);
        result=lerp(result,1,.755*smoothstep(14,106,distance));
    }
    return result;
}

float lobe(float3 direction, float3 axis, float power) { return pow(saturate(dot(direction,axis)),power); }

// Directional studio lighting. The dark flags and long rectangular lights
// remain stationary in world space while the viewer or object rotates.
float3 studio(float3 r, float rough)
{
    float y = r.y+.08*r.x;
    float horizon = smoothstep(-.14-rough,.12+rough,y);
    float3 c = lerp(float3(.108,.085,.095),float3(.42,.49,.615),horizon);
    c *= 1-.87*band(y+.045,.154,.022+rough*.5);
    c += float3(.38,.335,.266)*band(y+.59,.19,.045+rough);
    float pane = band(r.x+.25*r.z,.43,.026+rough) * band(y-.69,.265,.023+rough);
    float strip = band(.72*r.x+.69*r.z+.18*r.y,.106,.016+rough)*smoothstep(-.3,0,y);
    float lamp = band(r.y+.24*r.z-.45,.075,.023+rough);
    float divider = band(r.x+.25*r.z+.095,.024,.008+rough)+.64*band(y-.69,.018,.009+rough);
    c += pane*(1-.45*divider)*float3(1.26,1.17,1.04) + strip*float3(1.22,1.32,1.42);
    c += lamp*float3(1.02,1,.97);
    c += float3(.88,.86,.84)*band(.79*r.x-.61*r.z,.137,.035+rough)*band(y+.57,.25,.046+rough);
    c += float3(.52,.61,.75)*lobe(r,normalize(float3(-.05,-.5,-.86)),9);
    return c;
}
float3 walnut(float3 p, float3 base, float seed)
{
    // Cut growth rings across the entire volume, so grain flows over
    // bevels and the exposed end grain follows the angle of the cut.
    float2 s = float2(p.x+.13*p.z,p.z-.76*p.y+seed);
    float broad = valueNoise(s*float2(.023,.044));
    float warp = 3.8*broad+.56*valueNoise(s*float2(.037,.159));
    float2 grain = float2(s.x*.031,s.y*.198+warp*.78);
    float fibre = valueNoise(grain);
    float pores = valueNoise(grain*float2(1.55,3.94));
    float rings = sin(grain.y*3.1+fibre*1.8);
    float tone = saturate(.17+.44*broad+.34*fibre+.16*pores+.108*rings);
    float3 dark = base*float3(.624,.514,.431);
    float3 honey = base*float3(1.147,1.063,1.013);
    return lerp(dark,honey,tone);
}
float3 ballLighting(float3 p, float3 n, float3 r, float3 c, float gloss)
{
    [unroll] for (int k=0;k<4;++k) {
        if (ball[k].w <= 0) break;
        float3 d = ball[k].xyz-p;
        float dist = max(.01,length(d));
        d /= dist;
        float ratio = saturate(ball[k].w/dist);
        float incidence = saturate(dot(n,d));
        float reflected = smoothstep(1-ratio*ratio*.95-gloss,1,dot(r,d));
        float a = ratio*ratio;
        float close = saturate((ratio-.66)*2.94);
        c *= 1-(.32*a+.31*close)*incidence;
        float amount = right.w<1.5 || nocturne() ? 1 : .34;
        c += lightTint[k].rgb * a * (.27*incidence+.63*reflected) * (amount+.43*lightTint[k].w);
    }
    float3 added=0;
    [loop] for (int j=0;j<(int)bloom.z;++j) {
        float3 delta = strike[j].xyz-p;
        float inv = rsqrt(max(1,dot(delta,delta)));
        float3 dir = delta*inv;
        float spec = smoothstep(.76,1,dot(dir,r));
        float fill = .22*saturate(dot(dir,n))+.48*spec;
        if (nocturne()) {
            added+=pulse[j].rgb*pulse[j].w*(fill+.087)*saturate(square(80*inv));
        } else if (recital()) {
            // The wash spreads from the key into the fallboard. Limit
            // its range in Z so that it cannot leak into falling beads.
            float height=saturate(-delta.y/131);
            float2 distanceToKey=delta.xy/float2(22+24*height,94);
            float wash=gauss(distanceToKey)*saturate(1-abs(delta.z)*.004)*(.16+.56*saturate(n.z));
            added+=pulse[j].rgb*pulse[j].w*(fill*saturate(square(24*inv))+wash);
        } else {
            c += pulse[j].rgb*pulse[j].w*fill*saturate(square(53*inv));
        }
    }
    return c+added/(1+added*.92);
}
float3 marbleGlass(Interpolants i, float3 n, float3 v, float3 r, float fresnel)
{
    // Follow the ray through both interfaces of the actual sphere. The
    // resolved opaque layer supplies the refracted image at the exit ray.
    float radius = .5*i.extent.x;
    float3 inside = refract(-v,n,1/1.48);
    float3 exitPoint = i.world - 2*radius*dot(n,inside)*inside;
    float3 exitN = normalize(i.world-n*radius-exitPoint);
    float3 ray = refract(inside,exitN,1.48);
    float2 uv = texcoord(exitPoint + ray * min(265,max(0,exitPoint.z)/max(.12,-ray.z)));
    float2 offset = (uv - i.pos.xy*viewport.xy)*.018;
    float3 transmitted = behind.SampleLevel(linearClamp,uv,0).rgb;
    transmitted.r = behind.SampleLevel(linearClamp,uv+offset,0).r;
    transmitted.b = behind.SampleLevel(linearClamp,uv-offset,0).b;
    float3 tint = lerp(float3(.985,.995,1),i.base.rgb,.06);
    float edge = 1-saturate(dot(n,v));
    float3 c = transmitted*tint*(.968-.39*edge*edge);
    float3 env = studio(r,.016);
    c = lerp(c,env,.031+.43*fresnel);
    // The soft box, its frame and the circular lamp occupy only a small
    // solid angle. Most of the glass remains transmissive, even on impact.
    float pane = band(r.x+.14,.56,.05) * band(r.y-.876,.122,.026) * smoothstep(-.18,.18,r.z);
    float frame = band(r.x+.10,.016,.009) + band(r.x-.23,.009,.007);
    float spot = smoothstep(.926,.968,dot(r,normalize(float3(.60,.59,.54))));
    float caustic = smoothstep(.773,.96,dot(r,normalize(float3(-.68,-.70,.027))));
    c += float3(.98,.99,1)*(pane*(.32-.21*frame)+spot*.52+caustic*.32);
    // Dense glass reflects the warm ceiling and cool floor at grazing angles.
    float2 screenN = float2(dot(n,right.xyz),dot(n,up.xyz));
    float3 rimColor = lerp(float3(.46,.84,1),float3(1,.816,.643),saturate(.5+.82*screenN.x));
    float crescent = band(length(screenN+float2(.064,.157)),.723,.052);
    float pool = (1-crescent)*saturate(.11-screenN.y)*smoothstep(.54,.84,length(screenN));
    c += .39*pool*rimColor + rimColor*(.66*smoothstep(.662,.914,edge)+.092*edge);
    c += .136*pow(saturate(-n.y),3)*tint;
    return c + i.accent.rgb*i.base.a*(.036+.39*edge*edge);
}
float4 SurfacePS(Interpolants i) : SV_Target
{
    float mat = i.extent.w;
    float3 n = normalize(i.normal);
    float3 v = viewDirection(i.world);
    float3 r = reflect(-v,n);
    float nv = saturate(dot(n,v));
    float rim = 1-nv;
    float fresnel = rim*rim*rim*rim*rim;
    float3 base = i.base.rgb;
    float3 accent = i.accent.rgb;
    float hit = i.base.a;
    if (mat == 4 || mat == 10) {
        float3 glass = marbleGlass(i,n,v,r,fresnel);
        if (mat==10) {
            float y=abs(i.local.y)*2/i.extent.y;
            float stripe=band(y,.171,.021);
            float scatter=exp2(-square(y/.5));
            float3 tinted=glass*float3(.78,.356,.714)+float3(.066,.004,.05);
            tinted+=accent*(.21*scatter+.135*rim+.034+.075*hit);
            float3 light=accent*(.89+.15*nv)+float3(.237,.313,.361)+.1*hit;
            tinted=lerp(tinted,light,stripe);
            tinted+=float3(.21,.19,.25)*band(rim-.775,.021,.05);
            tinted+=.19*band(y-.152,.014,.022);
            return float4(tinted,.91*stripe+.13*scatter+.086*rim);
        }
        return float4(glass,.54*smoothstep(.79,1.11,peak(glass))+.26*hit*rim);
    }
    if (mat == 9) {
        float2 uv = i.pos.xy*viewport.xy + float2(dot(n,right.xyz),-dot(n,up.xyz)) * float2(.006,.003);
        float4 scene = behind.SampleLevel(linearClamp,uv,0);
        float3 c = lerp(scene.rgb,base,.057+.26*rim*rim);
        float3 reflection = studio(r,.046);
        c += (.032+.24*rim*rim)*reflection + base*(.014+.43*fresnel);
        float ends = i.accent.w;
        float dist = min(ends==1 || ends==3 ? .5*i.extent.y-i.local.y : 1000,
                         ends>=2 ? .5*i.extent.y+i.local.y : 1000);
        c += (1-smoothstep(.5,2.7,abs(dist)))*(.17*base+.18*reflection);
        return float4(c,.8*scene.a+.24*smoothstep(.91,1.17,peak(c)));
    }
    float3 key = normalize(float3(slope(),1));
    float3 fill = normalize(float3(-.78,.72,-.12));
    float3 back = normalize(float3(.75,.67,-.76));
    float shadow = visibility(i.world,n);
    float diffuse = saturate(dot(n,key));
    float3 studioLight = studio(r,.043);
    float sunlight = windowLight(onWall(i.world));
    float3 warm = float3(1.074,.979,.824);
    float3 cool = float3(.745,.887,1.119);
    float3 lightMix = lerp(cool,warm,.2+.65*sunlight);
    float emission = 0;
    float3 c;
    if (mat == 2 || mat == 3) {
        float3 metal = lerp(base,1,mat==2 ? .43 : .02);
        c = studioLight*metal*(.673+.21*shadow);
        c += (.033+.071*diffuse)*metal;
        c += shadow*.81*lobe(r,key,52)+.74*lobe(r,fill,24)+.56*lobe(r,back,32);
        c *= (.71 + .26*shadow)*lerp(1,lightMix,.56);
        c = ballLighting(i.world,n,r,c,.04);
        emission = .32*smoothstep(.9,1.4,peak(c));
    } else if (mat == 5) {
        float y = abs(i.local.y)*2/i.extent.y;
        float seam = band(y,.27,.014);
        float stripe = band(y,.209,.019);
        float3 paint = base*(.36+.56*diffuse+.13*shadow+.27*n.y);
        c = paint + studioLight*(.149+.51*fresnel);
        c += .133*cool*pow(rim,2.4) + .119*accent*max(0,-n.y);
        c += shadow*.57*lobe(r,key,88)*warm + .33*lobe(r,back,32)*cool;
        c += .12*sunlight*diffuse*lightMix;
        c *= 1-.72*seam;
        c += .51*band(y-.267,.013,.015)*(.185+studioLight);
        c += accent*(.217*exp(-abs(y-.20)*10)+.053*hit);
        float3 lamp = accent*(.83+.25*nv+.09*diffuse) + .071+.139*hit+.138*lobe(r,key,22);
        c = lerp(c,lamp,stripe);
        c += .357*band(y-.187,.015,.016);
        emission = saturate(stripe*(.87+.25*hit)+.11*smoothstep(.91,1.14,peak(c)));
    } else if (mat == 6) {
        if (nocturne() || recital()) {
            float amount=saturate(hit);
            c=base*(.89+.17*nv)+.064*studioLight+accent*amount*.19;
            c+=.1*rim+.036*sunlight;
            if (nocturne()) {
                // Keep the translucent side face distinguishable from
                // the emissive upper surface, even against a pale sky.
                float side=smoothstep(.75,.96,abs(n.z));
                float3 gap=.5*i.extent.xyz-abs(i.local);
                float edge=max(min(gap.x,gap.y),min(gap.z,max(gap.x,gap.y)));
                float bevel=1-smoothstep(.4,1.47,edge);
                c*=1-.22*side-.17*bevel;
                c+=.12*bevel*studioLight;
                if (paleWall()) c*=.786+.126*accent;
            }
            emission=.26+.74*amount;
        } else {
            c = base*(1.06+.2*nv)+.13*studioLight+accent*hit*.48;
            emission = 1;
        }
    } else {
        bool wood = mat == 1;
        if (wood) base = walnut(i.local,base,i.accent.w);
        float3 clearance = .5*i.extent.xyz-abs(i.local);
        float edge = max(min(clearance.x,clearance.y),min(clearance.z,max(clearance.x,clearance.y)));
        float bevel = 1-smoothstep(.55,1.66,edge);
        float3 part = i.local/max(i.extent.xyz,.001)*2;
        float wash = smoothstep(-1.4,.9,.65*part.x+.79*part.z);
        float lacquer = band(.79*part.x+.65*part.z-.52,.093,.222);
        float3 light = float3(.435,.469,.561) + .104*n.y + .12*saturate(dot(n,fill));
        light += shadow*(.093+(.283+.252*sunlight)*diffuse)*warm;
        float3 env = studio(r,wood ? .28 : .136);
        c = base*light*(.924+.132*wash) + env*(wood ? .037+.139*fresnel : .044+.215*fresnel);
        c += .14*lobe(r,fill,30) + .24*lobe(r,back,42) + shadow*(wood ? .084 : .38)*lobe(r,key,48);
        c += lacquer*(.035+.062*sunlight)*lightMix;
        if (mat==0 && nocturne()) {
            c=c*.39+bevel*studioLight*.08;
        } else if (mat==0 && recital()) {
            // White lacquer, black sharps and glossy falling beads all
            // derive their tint from the instrument, without the blue trim.
            float3 enamel=base*(.541+.093*n.y+.365*diffuse*shadow);
            float3 reflectance=env*(.056+.19*fresnel);
            c=enamel*lerp(1,lightMix,.28)+reflectance;
            c+=.19*lobe(r,fill,24)+shadow*.28*lobe(r,key,65);
            c+=.093*bevel*studioLight;
        } else if (mat == 0) {
            // A narrow polished nickel edge around blue enamel.
            float3 nickel = (.215+studioLight*.59+.29*diffuse)*float3(.716,.861,1);
            c = lerp(c,nickel,.83*bevel);
            c *= 1-.23*band(edge-2.12,.26,.45);
            c += float3(.011,.071,.158)*wash;
        }
        if (wood) {
            c += warm*(.127*bevel+.038*wash+.044*sunlight)*(.27+env);
            c *= 1-.132*band(edge-2.3,.31,.52);
        }
        if (mat == 7) {
            float2 offset = float2(dot(n,right.xyz),-dot(n,up.xyz))*float2(.009,.005);
            float3 scene = behind.SampleLevel(linearClamp,i.pos.xy*viewport.xy+offset,0).rgb;
            c = lerp(scene*lerp(1,base,.53),base,.39+.29*nv);
            c *= (.692+.21*shadow+.076*diffuse+.067*sunlight+.056*wash)*float3(1,.888,.93);
            c += studioLight*(.063+.162*rim*rim)+.093*rim;
            c += (.067+.12*sunlight)*lacquer*float3(1,.86,.78);
            c += bevel*float3(1,.794,.724)*(.244+.119*studioLight);
            c += .181*float3(1,.613,.493)*band(edge-2.73,.44,.88);
            c += lobe(r,fill,35)*.54 + lobe(r,key,57)*.52;
        }
        c = ballLighting(i.world,n,r,c,wood ? .32 : .15);
        c += (.09+.34*bevel)*accent*hit;
        emission = .24*smoothstep(.904,1.21,peak(c))+.67*hit;
    }
    return float4(c+hit*(.17*accent+.035),emission);
}

// The keyboard and polished fallboard are separate mirrors. Reflecting
// each vertex before projecting avoids screen-space smears along occlusions
// and lets the key tops reflect the actual moving marbles and LED digits.
Texture2D<float4> keyMirror : register(t4);
Texture2D<float4> panelMirror : register(t5);
struct MirrorFragment {
    float4 pos : SV_Position;
    float clip : SV_ClipDistance0;
    float3 normal : NORMAL0;
    nointerpolation float3 pigment : COLOR0;
};
MirrorFragment mirrored(Vertex v,Instance i,bool isKey)
{
    MirrorFragment o;
    float3 p=rotateBy(i.rot,localPoint(v,i))+i.center.xyz;
    float mat=i.extent.w;
    // Exclude the receiving surface itself, including its bevel.
    o.clip=isKey ? p.y-.07 : p.z-172;
    if (!isKey && (mat==18 || (mat==6 && i.center.w==1)))o.clip=-1;
    if (isKey) p.y=-p.y; else p.z=338-p.z;
    o.pos=project(p);
    o.normal=rotateBy(i.rot,v.normal);
    float3 c=i.color.rgb;
    if (mat==6) c=lerp(c,i.accent.rgb,.29)*1.26+.065;
    else if (mat==14) c=lerp(c,i.accent.rgb,.20)*1.13;
    else if (mat==18 && customWall()) c=float3(.97,.95,.90);
    else if (mat==13 || mat==18) c*=.23;
    else if (mat==17) c*=.68;
    else c*=.704;
    o.pigment=c;
    return o;
}
MirrorFragment KeyMirrorVS(Vertex v,Instance i) { return mirrored(v,i,true); }
MirrorFragment PanelMirrorVS(Vertex v,Instance i) { return mirrored(v,i,false); }
float4 MirrorPS(MirrorFragment i) : SV_Target
{
    return float4(i.pigment*(.926+.074*i.normal.y),1);
}
float3 pianoPanels(float3 r)
{
    // Photographic flags, long overhead softboxes and the brighter
    // narrow ledge between them, fixed in the room as the camera travels.
    float3 c=studio(r,.045)*.54;
    float ceiling=band(r.y+.48*r.z-.13,.122,.038)*band(r.x,.78,.095);
    float slat=band(r.x+.15*r.y-.25*r.z,.128,.042)*band(r.z+.32,.53,.089);
    float thin=band(r.y-.23*r.x+.51*r.z-.048,.023,.014);
    c+=ceiling*float3(1.24,1.11,.83)+slat*float3(.73,.82,1)+thin*float3(1,.95,.89);
    return c;
}
float3 pianoWash(float3 p,bool plate)
{
    float column=clamp((p.x-.033*p.y)*.15+96,0,190.999);
    int i=(int)column;
    float3 nearKey=lerp(zone[i].rgb,zone[i+1].rgb,frac(column));
    float3 glow=lerp(washBand[i].rgb,washBand[i+1].rgb,frac(column));
    float v=max(p.y,0);
    float reach=plate?1:gauss(float2((p.z-247)*.011,p.y*.013));
    float3 c=reach*(1.28*nearKey*exp2(-square(v/74))+.32*glow*exp2(-square(v/108)));
    return (plate?1.06:.52)*c/(1+.94*c);
}
// The polished case is slightly rougher than the key tops. A broad
// anisotropic lobe keeps moving reflections continuous at small sizes.
float4 reflectedPanel(float2 tc)
{
    float2 d=float2(1.49,1.93)/gate();
    float2 x=float2(d.x,0), y=float2(0,d.y), s=float2(-d.x,d.y);
    float4 image=panelMirror.SampleLevel(linearClamp,tc,0)*.22;
    image+=.115*(panelMirror.SampleLevel(linearClamp,tc+x,0)+panelMirror.SampleLevel(linearClamp,tc-x,0)
               +panelMirror.SampleLevel(linearClamp,tc+y,0)+panelMirror.SampleLevel(linearClamp,tc-y,0));
    image+=.08*(panelMirror.SampleLevel(linearClamp,tc+d,0)+panelMirror.SampleLevel(linearClamp,tc-d,0)
              +panelMirror.SampleLevel(linearClamp,tc+s,0)+panelMirror.SampleLevel(linearClamp,tc-s,0));
    return image;
}
float4 reflectedKeys(float2 tc)
{
    float2 x=float2(.69,0)/gate(), y=float2(0,.91)/gate();
    float4 image=keyMirror.SampleLevel(linearClamp,tc,0)*.4;
    return image+.15*(keyMirror.SampleLevel(linearClamp,tc+x,0)+keyMirror.SampleLevel(linearClamp,tc-x,0)
                    + keyMirror.SampleLevel(linearClamp,tc+y,0)+keyMirror.SampleLevel(linearClamp,tc-y,0));
}
float keyOcclusion(float3 p)
{
    // C#, D#, F#, G# and A# cast tight shadows on neighbouring naturals.
    // A0 is the leftmost key, signed offsets follow the simulated sharps.
    float seam=round(p.x/21.6)+26;
    float slot=seam-7*floor(seam/7);
    if(seam<=0 || seam>=52 || slot==2 || slot==5)return 1;
    float offset=(slot==1 || slot==4)?1.66:(slot==3 || slot==6)?-1.66:0;
    float2 delta=max(0,abs(p.xz-float2((seam-26)*21.6+offset,227))-float2(6.3,49));
    return 1-.32*exp2(-.32*length(delta));
}
// When the case fills the shot, keep the picture visible on its front face.
// Both the central widescreen crop and the softer peripheral wash preserve
// the source aspect. Feather their edges without stretching the picture.
float3 fallboardImage(Interpolants i)
{
    float2 p=float2(i.local.x,-i.local.y);
    float2 ratio=float2(1,media.y);
    float2 uv=.5+p*ratio/(i.extent.y*max(2.38,media.y));
    float2 wide=.5+p*ratio/max(i.extent.x,i.extent.y*media.y);
    float2 d=.023*ratio;
    float3 wash=.25*(wallImage(wide+d)+wallImage(wide-d)+
                     wallImage(wide+float2(d.x,-d.y))+wallImage(wide+float2(-d.x,d.y)));
    float3 c=lerp(wash*.45,wallImage(uv),band(uv.x-.5,.46,.04));
    // Shade only under the actual inlays so even a white video frame leaves
    // the inscription and the running note count legible.
    float title=media.z>0 ? band(p.x,media.z+20,20)*band(i.world.y-139,40,12) : 0;
    float counter=media.w>0 ? band(p.x,media.w+18,18)*band(i.world.y-(media.z>0?64:96),33,12) : 0;
    return c*(1-.70*max(title,counter));
}
float4 PianoPS(Interpolants i) : SV_Target
{
    float mat=i.extent.w;
    float3 n=normalize(i.normal);
    float3 p=i.world;
    float3 v=viewDirection(p);
    float3 r=reflect(-v,n);
    float3 color=i.base.rgb;
    float nv=saturate(dot(n,v));
    float rim=1-nv;
    float fresnel=rim*rim*rim*rim*rim;
    float3 amber=float3(1.11,.98,.832);
    float3 ice=float3(.78,.92,1.08);
    float3 key=normalize(float3(-.24,.89,.65));
    float3 fill=normalize(float3(.76,.42,-.35));
    float3 top=normalize(float3(.22,.83,-.73));
    float3 clear=pianoPanels(r);
    float hit=saturate(i.base.a);
    if(mat==18) {
        if(customWall()) return float4(.97,.95,.90,0);
        return float4(.614*color+.024*saturate(n.y)+.008*clear,0);
    }
    if(mat==14) {
        // Coloured resin with a translucent crescent below a glossy coat.
        float3 base=max(color*.95,.05+i.accent.rgb*.735);
        float shine=.385+.52*saturate(dot(n,key))+.208*saturate(dot(n,fill));
        float3 tint=base*(shine+.174*hit);
        float hero=i.accent.w>0?saturate(i.accent.w):1;
        float3 edge=lerp(amber,ice,.5+.5*n.x);
        float3 spec=.98*amber*lobe(r,key,46)+.664*ice*lobe(r,top,22);
        float inner=gauss(float2(n.x+.25,n.y+.56)*float2(1.45,2.89));
        float3 c=tint+inner*base*.32+.24*edge*rim*rim;
        c+=spec+clear*(.049+.27*fresnel)+.285*base*lobe(r,fill,14);
        c*=.75+.25*hero;
        return float4(c,.043+.139*hero+.34*hit+.31*saturate(peak(spec)));
    }
    // Tiny emitters are the LED dots. The thin cap of a black key and
    // the front lip of a natural must follow their parent's light decay.
    if(mat==6 && i.extent.x<6)
        return float4(color*1.23+.112+.073*clear,1);
    float vis=visibility(p,n);
    float3 gap=.5*i.extent.xyz-abs(i.local);
    float edge=max(min(gap.x,gap.y),min(gap.z,max(gap.x,gap.y)));
    float curve=1-smoothstep(.52,2.12,edge);
    float lit=saturate(dot(n,key));
    float3 diff=(.285+.119*n.y)*ice+(.094+.237*lit)*vis*amber;
    diff+=.146*saturate(dot(n,fill))*ice+.048*amber;
    float glow=0;
    float3 c=0;
    if(mat==2 || mat==3) {
        c=lerp(color,1,mat==2?.56:.04)*(.155+.61*clear+.12*lit)*(.73+.27*vis);
    } else if(mat==17 || mat==1) {
        // Quarter-sawn walnut boards with pore highlights and a satin finish.
        float3 local=i.local;
        float2 uv=local.xz+float2(0,i.accent.w);
        float knots=valueNoise(uv*float2(.006,.037));
        float a=uv.y+knots*3.7+.77*sin(uv.x*.031);
        float pore=valueNoise(float2(uv.x*.047,a*1.17));
        float banding=.5+.5*cos(a*2.89+knots*6.8+pore*4);
        float run=valueNoise(float2(uv.x*.013,a*.257));
        float dye=hash(float2(floor(i.accent.w),7.43));
        float f=.56+.42*run+.23*knots+.18*banding+.148*pore+.27*dye;
        float3 oak=lerp(float3(.389,.223,.139),color,.37);
        float3 reflection=clear*(.033+.071*fresnel)*(.752+.433*banding);
        float ao=.62+.38*smoothstep(100,575,p.z+.12*p.x);
        float2 caster=float2(abs(p.x),p.z);
        ao*=1-.64*gauss((caster-float2(519,270))/float2(46,57));
        ao*=1-.64*gauss((caster-float2(490,-252))/float2(49,58));
        ao*=1-.49*gauss((p.xz-float2(0,219))/float2(126,84));
        c=oak*f*diff+reflection;
        c*=ao*(1-.524*curve);
        c+=.062*curve*clear*(.63+.33*vis);
    } else if(mat==15) {
        // The hue belongs to the metal, including its specular lobe.
        float3 metal=lerp(float3(1,.717,.347),color,.29);
        float strip=band(r.x+.193*r.y-.21,.072,.028);
        c=metal*(.105+.157*lit+.53*clear+.51*lobe(r,fill,64)+.88*lobe(r,key,47)+.28*strip);
        c=c/(1+.296*c);
        c*=(.673+.31*vis);
        c+=.085*curve*metal+.021*ice;
        glow=.259*smoothstep(.85,1.36,peak(c));
    } else if(mat==12 || mat==13 || mat==6) {
        bool sharp=mat==13 || (mat==6 && i.extent.y<18 && p.z<277);
        float above=smoothstep(.69,.98,n.y);
        float occlusion=.69+.31*smoothstep(178,248,p.z);
        float seam=1-smoothstep(.2,1.92,gap.x);
        float3 enamel=sharp ? color*.69+.033 : lerp(float3(.94,.925,.889),color,.59);
        c=enamel*diff*occlusion*(1-.173*seam);
        c+=clear*((sharp?.079:.025)+.078*fresnel+.086*curve);
        if (sharp) {
            float rimLine=band(gap.x-.76,.24,.33)*above;
            c+=rimLine*(.067*ice+.063*clear);
            c*=.76+.24*smoothstep(0,15,p.y);
        } else c*=keyOcclusion(p);
        c+=.0125*ice*saturate(n.y);
        c+=.129*ice*lobe(r,top,50)+.178*amber*lobe(r,key,66);
        c+=pianoWash(p,false);
        if(above>.01) {
            // Reproject the pressed surface back to the rest plane. The
            // broad planes use the same pixel, while a moving key slides
            // its reflected image smoothly as its nose goes down.
            float2 tc=texcoord(p+v*(-p.y/max(.08,v.y)));
            float4 image=reflectedKeys(tc);
            float gloss=(sharp?.054:.166)+.31*fresnel;
            c+=above*(image.rgb-image.a*c)*gloss;
            c+=above*saturate(image.rgb-.76)*.49;
        }
        if(mat==6) {
            float3 tint=i.accent.rgb;
            float3 core=lerp(tint,float3(1,.985,.924),.344);
            float3 phosphor=(.737+.57*above)*core+.098*clear+.059*curve;
            c=lerp(c,phosphor,saturate(hit*2.03));
            c+=tint*hit*.203+.115*lobe(r,top,43);
            glow=.313+.965*hit;
        } else glow=.23*smoothstep(.89,1.27,peak(c));
    } else {
        bool plate=mat==16;
        float dry=clamp(.91+.084*n.y+.089*vis,.7,1.08);
        float3 pigment=lerp(color,color*float3(1.014,.991,.947),.53);
        c=pigment*diff*dry;
        float headroom=1-smoothstep(120,224,p.y);
        if(plate) {
            float recess=(.696+.304*smoothstep(12,99,p.y))*(.668+.332*headroom);
            float falloff=gauss(float2(.00103*p.x,.0025*(p.y-95)));
            c*=recess*(.799+.213*falloff);
            if(customWall())
                c=lerp(c,fallboardImage(i)*(.83+.17*vis),smoothstep(.88,1,n.z));
            float4 image=reflectedPanel(i.pos.xy*viewport.xy);
            c+=smoothstep(.88,1,n.z)*(image.rgb-image.a*c)*(.078+.084*fresnel);
        } else {
            c*=.77+.23*smoothstep(-395,72,p.y);
        }
        float gleam=.24*lobe(r,key,74)+.13*lobe(r,top,41);
        c+=clear*(.038+.145*fresnel+.073*curve)+gleam*ice;
        c+=.043*gauss(float2((p.x-380)*.0035,p.y*.0034))*amber;
        c+=pianoWash(p,plate);
        glow=.047*smoothstep(.69,.96,peak(c));
    }
    return float4(c,glow);
}

struct Halo
{
    float4 pos : SV_Position;
    float2 delta : TEXCOORD0;
    nointerpolation float4 tint : COLOR;
};
Halo GlowVS(Instance i, uint id : SV_VertexID)
{
    Halo o;
    float radius = .5*i.extent.x;
    o.delta = quad(id)*2.4;
    float3 p = i.center.xyz + radius*(right.xyz*o.delta.x + up.xyz*o.delta.y - forward.xyz*.55);
    o.pos = project(p);
    o.tint = float4(i.accent.rgb,.049+.062*i.color.a);
    return o;
}
float4 GlowPS(Halo i) : SV_Target
{
    float d = length(i.delta);
    return float4(i.tint.rgb*i.tint.a*exp2(-3.5*abs(d-.94)),1);
}

// A full-screen triangle resolves all samples in a fixed order. This avoids
// driver-dependent rounding of partially covered edges on repeated seeks.
Texture2DMS<float4> samples : register(t2);
float4 ResolveVS(uint id : SV_VertexID) : SV_Position
{
    return float4((id&1)*4.-1.,(id&2)*2.-1.,0,1);
}
float4 ResolvePS(float4 p : SV_Position) : SV_Target
{
    uint width, height, count;
    samples.GetDimensions(width,height,count);
    float4 color = 0;
    for (uint k=0; k<count; ++k) color += samples.Load(int2(p.xy),k);
    return color/count;
}

// Intermediate alpha holds the emitted fraction. It is never used as
// opacity; the final frame consumed by both Skia and ffmpeg is opaque.
Texture2D<float4> glowImage : register(t3);
float3 emitted(float2 uv)
{
    float4 p = behind.SampleLevel(linearClamp,uv,0);
    return p.rgb*p.rgb*p.a;
}
float4 BrightPS(float4 p : SV_Position) : SV_Target
{
    float2 uv = p.xy*bloom.xy;
    float2 a = viewport.xy, b = float2(a.x,-a.y);
    return float4(.25*(emitted(uv+a)+emitted(uv-a)+emitted(uv+b)+emitted(uv-b)),1);
}
float4 blurAxis(float2 uv,float2 stepUV)
{
    float3 c = glowImage.SampleLevel(linearClamp,uv,0).rgb*.17;
    [unroll] for (int j=1; j<=4; ++j) {
        const float weights[4] = {.151,.125,.093,.046};
        float2 d = stepUV*j;
        c += weights[j-1]*(glowImage.SampleLevel(linearClamp,uv+d,0).rgb
            +glowImage.SampleLevel(linearClamp,uv-d,0).rgb);
    }
    return float4(c,1);
}
float4 HorizontalPS(float4 p : SV_Position) : SV_Target
{
    return blurAxis(p.xy*bloom.xy,float2(5.4/gate().x,0));
}
float4 VerticalPS(float4 p : SV_Position) : SV_Target
{
    return blurAxis(p.xy*bloom.xy,float2(0,5.4/gate().y));
}
float4 FilmPS(float4 p : SV_Position) : SV_Target
{
    float2 uv = p.xy*viewport.xy;
    float3 c = behind.Load(int3(p.xy,0)).rgb;
    float3 halo = glowImage.SampleLevel(linearClamp,uv,0).rgb;
    float2 off = (uv-.5)*(recital() ? float2(1.79,1.44) : float2(1.44,1.79));
    float vignette = saturate(dot(off,off));
    c += ((nocturne() ? 1.035 : recital() ? 1.14 : .87)-.45*c)*halo;
    c *= 1-vignette*vignette*float3(.163,.142,.101);
    // Shoulder above 80% grey protects reflected highlights and coloured
    // keys when several attacks occur in the same frame.
    float3 high = max(0,c-.80);
    c = c-high+high/(1+3.81*high);
    return float4(c,1);
}
