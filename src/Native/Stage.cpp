#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <memory>
#include <vector>

// Generated from Stage.hlsl at build time. The DLL needs no shader files or
// runtime shader compiler, and the first preview frame can draw immediately.
#include "MeshVS.h"
#include "LightVS.h"
#include "PenumbraVS.h"
#include "GlowVS.h"
#include "WallPS.h"
#include "PenumbraPS.h"
#include "SurfacePS.h"
#include "GlowPS.h"
#include "ResolveVS.h"
#include "ResolvePS.h"
#include "BrightPS.h"
#include "HorizontalPS.h"
#include "VerticalPS.h"
#include "FilmPS.h"
#include "KeyMirrorVS.h"
#include "PanelMirrorVS.h"
#include "MirrorPS.h"
#include "PianoPS.h"

namespace {
using Microsoft::WRL::ComPtr;
using u32 = std::uint32_t;
constexpr float pi = 3.141592653589793f;
constexpr DXGI_FORMAT bgra = DXGI_FORMAT_B8G8R8A8_UNORM;

void check(HRESULT hr) { if (FAILED(hr)) throw hr; }

struct Vec {
    float x, y, z;
    Vec operator+(Vec b) const { return {x+b.x,y+b.y,z+b.z}; }
    Vec operator-(Vec b) const { return {x-b.x,y-b.y,z-b.z}; }
    Vec operator*(float b) const { return {x*b,y*b,z*b}; }
    float dot(Vec b) const { return x*b.x + y*b.y + z*b.z; }
    Vec cross(Vec b) const { return {y*b.z-z*b.y,z*b.x-x*b.z,x*b.y-y*b.x}; }
};
struct V4 {
    Vec v;
    float w;
    Vec rotate(Vec p) const { return p + v.cross(v.cross(p) + p*w)*2; }
};
struct Instance {
    V4 center, extent, rotation, color, accent;
    float cut[4];                     // dx,dz of the two tube joint planes
};
static_assert(offsetof(Instance,cut) == 20*sizeof(float));
constexpr int maxLights=16;
struct Frame {
    V4 eye, right, up, forward;
    float viewport[4];
    V4 ball[4], light[4];
    V4 strike[maxLights], pulse[maxLights];
    float bloom[4];
    float media[4]; // gain, aspect, half-widths of the title and counter
};
static_assert(sizeof(Frame) == (15+maxLights*2)*16);

// Splat all 88 lights into two 1-D irradiance bands. Even a full keyboard
// chord then costs just two interpolations on the polished fallboard.
struct PianoStrip {
    static constexpr int columns=192;
    V4 zone[columns], wash[columns];
    void illuminate(float x,float width,Vec color,float power) {
        float center=x*(columns/1280.f)+columns*.5f;
        float narrow=1.f/((5.5f+.53f*width)*(columns/1280.f));
        constexpr float wide=(1280.f/columns)/48;
        for (int j=std::max(0,static_cast<int>(center)-19);j<std::min(columns,static_cast<int>(center)+21);++j) {
            float a=(j-center)*narrow, b=(j-center)*wide;
            zone[j].v=zone[j].v+color*(power*std::exp2(-a*a));
            wash[j].v=wash[j].v+color*(power*std::exp2(-b*b));
        }
    }
};

struct Vertex { Vec p, normal; };
struct Mesh { u32 first, count; };
enum Shape { Box, Dot, Sphere, Rod, Cylinder, Sleeve, Bead, Fleck, Letter, Shapes };
enum Layer { Wall, Solid, Neon, Crystal, Glass, Tube, Layers };

struct Geometry {
    std::vector<Vertex> vertices;
    std::vector<u32> indices;
    Mesh ranges[Shapes]{};

    // Every primitive is a set of regular surface patches with outward
    // counterclockwise winding. A patch may include coincident cap vertices.
    template<class F> void patch(int columns, int rows, F make) {
        u32 start = static_cast<u32>(vertices.size());
        for (int y=0; y<=rows; ++y) for (int x=0; x<=columns; ++x) {
            vertices.push_back(make(x,y));
            if (x==columns || y==rows) continue;
            u32 a = start + y*(columns+1) + x;
            u32 b = a + columns + 1;
            indices.insert(indices.end(), {a,a+1,b, b,a+1,b+1});
        }
    }
    template<class F> void build(Shape shape, F make) {
        auto& m = ranges[shape];
        m.first = static_cast<u32>(indices.size());
        make();
        m.count = static_cast<u32>(indices.size())-m.first;
    }
    void box() {
        constexpr Vec axes[] = {{1,0,0},{0,1,0},{0,0,1}};
        for (int k=0; k<3; ++k) for (float sign : {-1.f,1.f}) {
            Vec n = axes[k]*sign;
            Vec u = axes[(k+1)%3], v = n.cross(u);
            patch(9,9,[&](int x,int y) {
                float sx = x<=4 ? -1.f : 1.f, sy = y<=4 ? -1.f : 1.f;
                float tx = .25f*(x<=4 ? x-4 : x-5), ty = .25f*(y<=4 ? y-4 : y-5);
                Vec d = n + u*tx + v*ty;
                return Vertex{n + u*sx + v*sy, d*(1.f/std::sqrt(d.dot(d)))};
            });
        }
    }
    void sphere(int count) {
        patch(count,count/2,[=](int x,int y) {
            float a = 2*pi*x/count, b = 2*pi*y/count;
            Vec n = {std::cos(a)*std::sin(b),std::cos(b),std::sin(a)*std::sin(b)};
            return Vertex{n,n};
        });
    }
    void cylinder(int count, bool hollow) {
        patch(count,hollow?1:9,[=](int x,int y) {
            float a = 2*pi*x/count;
            Vec radial{std::cos(a),0,std::sin(a)};
            if (hollow) return Vertex{radial+Vec{0,y==0?1.f:-1.f,0},radial};
            float direction = y<=4 ? 1.f : -1.f;
            int step = y<=4 ? y : 9-y;
            Vec axis{0,direction,0};
            if (!step) return Vertex{axis,axis};
            float t = (step-1)*pi/6;
            return Vertex{axis+radial, axis*std::cos(t)+radial*std::sin(t)};
        });
    }
    Geometry() {
        build(Box,[&]{box();});
        build(Dot,[&]{sphere(20);});
        build(Sphere,[&]{sphere(64);});
        build(Rod,[&]{cylinder(16,false);});
        build(Cylinder,[&]{cylinder(36,false);});
        build(Sleeve,[&]{cylinder(72,true);});
        // The rain can have thousands of simultaneously visible notes.
        // Their small screen footprints do not require 4,096 triangles.
        build(Bead,[&]{sphere(16);});
        build(Fleck,[&]{sphere(10);});
        build(Letter,[&]{
            constexpr Vec axes[]={{1,0,0},{0,1,0},{0,0,1}};
            for (int k=0;k<3;++k) for (float sign : {-1.f,1.f}) {
                Vec n=axes[k]*sign, u=axes[(k+1)%3], v=n.cross(u);
                patch(1,1,[&](int x,int y) {
                    return Vertex{n + u*(2.f*x-1) + v*(2.f*y-1), n};
                });
            }
        });
    }
};

struct Group { u32 first, count; };
struct Span { u32 first, end; };
using Groups = std::array<Group, Layers*Shapes>;
using Spans = std::array<Span, Layers>;

// Shared end points can arrive in either order. Bisect the angle between
// adjacent tangents and cut both tubes in the same world-space plane.
void miter(Instance* data, u32 count) {
    struct Joint { Vec p, outward; u32 index; int end; };
    std::vector<Joint> open;
    auto cut = [data](Joint j, Vec normal) {
        auto& item = data[j.index];
        V4 inverse{item.rotation.v*(-1),item.rotation.w};
        Vec n = inverse.rotate(normal);
        if (std::abs(n.y)<.01f) return;
        item.cut[2*j.end] = -n.x/n.y;
        item.cut[2*j.end+1] = -n.z/n.y;
        item.accent.w -= j.end ? 2.f : 1.f;
    };
    for (u32 i=0; i<count; ++i) {
        auto& item = data[i];
        item.accent.w = 3.f;           // bit 0: exposed top, bit 1: exposed bottom
        Vec axis = item.rotation.rotate({0,1,0});
        for (int end=0; end<2; ++end) {
            Vec dir = axis * (end ? -1.f : 1.f);
            Joint j{item.center.v + dir*(item.extent.v.y*.5f), dir, i, end};
            auto match = std::find_if(open.begin(),open.end(),[&](Joint a) {
                Vec d = a.p-j.p;
                return a.index!=i && d.dot(d)<.25f;
            });
            if (match==open.end()) {
                open.push_back(j);
            } else {
                Vec normal = j.outward - match->outward;
                cut(j,normal);
                cut(*match,normal);
                *match = open.back();
                open.pop_back();
            }
        }
    }
}

struct Target {
    u32 width=0, height=0, smallW=0, smallH=0;
    ComPtr<ID3D11Texture2D> color, resolved, film, staging;
    ComPtr<ID3D11ShaderResourceView> scene, samples;
    ComPtr<ID3D11RenderTargetView> output, resolvedRtv, filmRtv;
    ComPtr<ID3D11RenderTargetView> blurRtv[2];
    ComPtr<ID3D11ShaderResourceView> blurInput[2];
    ComPtr<ID3D11DepthStencilView> depth;
    u32 mirrorW=0,mirrorH=0;
    ComPtr<ID3D11DepthStencilView> mirrorDepth;
    ComPtr<ID3D11RenderTargetView> mirrorRtv[2];
    ComPtr<ID3D11ShaderResourceView> reflection[2];
};
struct Stage {
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<ID3D11VertexShader> mesh, light, penumbra, halo, resolveVS;
    ComPtr<ID3D11PixelShader> wall, surface, attenuate, glow, resolvePS;
    ComPtr<ID3D11PixelShader> bright, horizontal, vertical, film;
    ComPtr<ID3D11VertexShader> mirrorVS[2];
    ComPtr<ID3D11PixelShader> reflectionPS, recitalPS;
    ComPtr<ID3D11InputLayout> geometry, quad;
    ComPtr<ID3D11Buffer> vb, ib, instances, frame, strip;
    ComPtr<ID3D11RasterizerState> faces, both;
    ComPtr<ID3D11BlendState> multiply, add;
    ComPtr<ID3D11DepthStencilState> skipDepth, testDepth;
    ComPtr<ID3D11SamplerState> pcf, linear;
    ComPtr<ID3D11DepthStencilView> lightDepth;
    ComPtr<ID3D11ShaderResourceView> shadow;
    ComPtr<ID3D11Texture2D> background;
    ComPtr<ID3D11ShaderResourceView> wallpaper;
    u32 mediaWidth=0,mediaHeight=0;
    std::array<Mesh,Shapes> meshes{};
    Groups groups{};
    Spans spans{};
    std::array<std::vector<Instance>,Layers*Shapes> buckets;
    std::vector<Instance> packed;
    Target target;
    bool piano=false;
    bool software=false;
    u32 capacity=0, sampleCount=1, shadowWidth=1536, shadowHeight=2304;

    ComPtr<ID3D11Buffer> buffer(u32 size,u32 bind,const void* src=nullptr) {
        D3D11_BUFFER_DESC desc{};
        desc.ByteWidth=size;
        desc.BindFlags=bind;
        desc.Usage=src ? D3D11_USAGE_IMMUTABLE : D3D11_USAGE_DYNAMIC;
        desc.CPUAccessFlags=src ? 0 : D3D11_CPU_ACCESS_WRITE;
        D3D11_SUBRESOURCE_DATA data{src,0,0};
        ComPtr<ID3D11Buffer> result;
        check(device->CreateBuffer(&desc,src ? &data : nullptr,&result));
        return result;
    }
    void upload(ID3D11Buffer* dest,const void* data,size_t bytes) {
        D3D11_MAPPED_SUBRESOURCE m{};
        check(ctx->Map(dest,0,D3D11_MAP_WRITE_DISCARD,0,&m));
        std::memcpy(m.pData,data,bytes);
        ctx->Unmap(dest,0);
    }
    ComPtr<ID3D11Texture2D> texture(u32 w,u32 h,DXGI_FORMAT format,u32 samples,u32 bind) {
        D3D11_TEXTURE2D_DESC d{};
        d.Width=w; d.Height=h; d.MipLevels=d.ArraySize=1;
        d.Format=format; d.SampleDesc.Count=samples;
        d.Usage=bind ? D3D11_USAGE_DEFAULT : D3D11_USAGE_STAGING;
        d.CPUAccessFlags=bind ? 0 : D3D11_CPU_ACCESS_READ;
        d.BindFlags=bind;
        ComPtr<ID3D11Texture2D> result;
        check(device->CreateTexture2D(&d,nullptr,&result));
        return result;
    }
    // Video can be decoded at a different resolution from the render target.
    // Keep one upload texture per handle, including across preview resizes.
    void uploadBackground(const void* pixels,u32 w,u32 h) {
        if (w!=mediaWidth || h!=mediaHeight) {
            auto image=texture(w,h,bgra,1,D3D11_BIND_SHADER_RESOURCE);
            ComPtr<ID3D11ShaderResourceView> view;
            check(device->CreateShaderResourceView(image.Get(),nullptr,&view));
            background=std::move(image);
            wallpaper=std::move(view);
            mediaWidth=w; mediaHeight=h;
        }
        ctx->UpdateSubresource(background.Get(),0,nullptr,pixels,w*4,0);
    }
    void resize(u32 w,u32 h) {
        if (target.width==w && target.height==h) return;
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        target = {};
        Target t;
        t.width=w;
        t.height=h;
        t.smallW=(w+3)/4;
        t.smallH=(h+3)/4;
        constexpr u32 colorFlags=D3D11_BIND_RENDER_TARGET|D3D11_BIND_SHADER_RESOURCE;
        t.color=texture(w,h,bgra,sampleCount,colorFlags);
        t.resolved=texture(w,h,bgra,1,colorFlags);
        t.film=texture(w,h,bgra,1,D3D11_BIND_RENDER_TARGET);
        t.staging=texture(w,h,bgra,1,0);
        auto z=texture(w,h,DXGI_FORMAT_D32_FLOAT,sampleCount,D3D11_BIND_DEPTH_STENCIL);
        check(device->CreateRenderTargetView(t.color.Get(),nullptr,&t.output));
        check(device->CreateDepthStencilView(z.Get(),nullptr,&t.depth));
        check(device->CreateShaderResourceView(t.resolved.Get(),nullptr,&t.scene));
        check(device->CreateShaderResourceView(t.color.Get(),nullptr,&t.samples));
        check(device->CreateRenderTargetView(t.resolved.Get(),nullptr,&t.resolvedRtv));
        check(device->CreateRenderTargetView(t.film.Get(),nullptr,&t.filmRtv));
        for (int j=0; j<2; ++j) {
            auto blur=texture(t.smallW,t.smallH,DXGI_FORMAT_R16G16B16A16_FLOAT,1,colorFlags);
            check(device->CreateShaderResourceView(blur.Get(),nullptr,&t.blurInput[j]));
            check(device->CreateRenderTargetView(blur.Get(),nullptr,&t.blurRtv[j]));
        }
        target=std::move(t);
    }
    void makeShadow() {
        auto z=texture(shadowWidth,shadowHeight,DXGI_FORMAT_R16_TYPELESS,1,
                       D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_DEPTH_STENCIL);
        D3D11_DEPTH_STENCIL_VIEW_DESC d{};
        d.Format=DXGI_FORMAT_D16_UNORM;
        d.ViewDimension=D3D11_DSV_DIMENSION_TEXTURE2D;
        D3D11_SHADER_RESOURCE_VIEW_DESC s{};
        s.Format=DXGI_FORMAT_R16_UNORM;
        s.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D;
        s.Texture2D.MipLevels=1;
        check(device->CreateDepthStencilView(z.Get(),&d,&lightDepth));
        check(device->CreateShaderResourceView(z.Get(),&s,&shadow));
    }
    // Real, live planar reflections. Only the piano allocates these targets.
    // The same geometry and instance transforms are used for all three views.
    void makeMirrors() {
        if (target.mirrorDepth) return;
        auto& t=target;
        t.mirrorW=std::min(t.width,software ? 512u : 1536u);
        t.mirrorH=std::max(1u,(t.mirrorW*9+8)/16);
        auto z=texture(t.mirrorW,t.mirrorH,DXGI_FORMAT_D32_FLOAT,1,D3D11_BIND_DEPTH_STENCIL);
        check(device->CreateDepthStencilView(z.Get(),nullptr,&t.mirrorDepth));
        for (int k=0;k<2;++k) {
            auto image=texture(t.mirrorW,t.mirrorH,bgra,1,D3D11_BIND_RENDER_TARGET|D3D11_BIND_SHADER_RESOURCE);
            check(device->CreateRenderTargetView(image.Get(),nullptr,&t.mirrorRtv[k]));
            check(device->CreateShaderResourceView(image.Get(),nullptr,&t.reflection[k]));
        }
    }
    void makeMeshes() {
        Geometry g;
        vb=buffer(static_cast<u32>(g.vertices.size()*sizeof(Vertex)),D3D11_BIND_VERTEX_BUFFER,g.vertices.data());
        ib=buffer(static_cast<u32>(g.indices.size()*sizeof(u32)),D3D11_BIND_INDEX_BUFFER,g.indices.data());
        std::copy_n(g.ranges,Shapes,meshes.begin());
        frame=buffer(sizeof(Frame),D3D11_BIND_CONSTANT_BUFFER);
        strip=buffer(sizeof(PianoStrip),D3D11_BIND_CONSTANT_BUFFER);
        constexpr auto vec3=DXGI_FORMAT_R32G32B32_FLOAT;
        constexpr auto vec4=DXGI_FORMAT_R32G32B32A32_FLOAT;
        constexpr auto vertex=D3D11_INPUT_PER_VERTEX_DATA;
        constexpr auto item=D3D11_INPUT_PER_INSTANCE_DATA;
        D3D11_INPUT_ELEMENT_DESC layout[] = {
            {"POSITION",0,vec3,0,0,vertex,0}, {"NORMAL",0,vec3,0,12,vertex,0},
            {"CENTER",0,vec4,1,0,item,1}, {"EXTENT",0,vec4,1,16,item,1},
            {"ROTATION",0,vec4,1,32,item,1}, {"COLOR",0,vec4,1,48,item,1},
            {"COLOR",1,vec4,1,64,item,1}, {"MITER",0,vec4,1,80,item,1}
        };
        check(device->CreateInputLayout(layout,8,MeshVS,sizeof(MeshVS),&geometry));
        check(device->CreateInputLayout(layout+2,6,PenumbraVS,sizeof(PenumbraVS),&quad));
        check(device->CreateVertexShader(MeshVS,sizeof(MeshVS),nullptr,&mesh));
        check(device->CreateVertexShader(LightVS,sizeof(LightVS),nullptr,&light));
        check(device->CreateVertexShader(PenumbraVS,sizeof(PenumbraVS),nullptr,&penumbra));
        check(device->CreateVertexShader(GlowVS,sizeof(GlowVS),nullptr,&halo));
        check(device->CreatePixelShader(SurfacePS,sizeof(SurfacePS),nullptr,&surface));
        check(device->CreatePixelShader(WallPS,sizeof(WallPS),nullptr,&wall));
        check(device->CreatePixelShader(PenumbraPS,sizeof(PenumbraPS),nullptr,&attenuate));
        check(device->CreatePixelShader(GlowPS,sizeof(GlowPS),nullptr,&glow));
        check(device->CreateVertexShader(ResolveVS,sizeof(ResolveVS),nullptr,&resolveVS));
        check(device->CreatePixelShader(ResolvePS,sizeof(ResolvePS),nullptr,&resolvePS));
        check(device->CreatePixelShader(BrightPS,sizeof(BrightPS),nullptr,&bright));
        check(device->CreatePixelShader(HorizontalPS,sizeof(HorizontalPS),nullptr,&horizontal));
        check(device->CreatePixelShader(VerticalPS,sizeof(VerticalPS),nullptr,&vertical));
        check(device->CreatePixelShader(FilmPS,sizeof(FilmPS),nullptr,&film));
        check(device->CreateVertexShader(KeyMirrorVS,sizeof(KeyMirrorVS),nullptr,&mirrorVS[0]));
        check(device->CreateVertexShader(PanelMirrorVS,sizeof(PanelMirrorVS),nullptr,&mirrorVS[1]));
        check(device->CreatePixelShader(MirrorPS,sizeof(MirrorPS),nullptr,&reflectionPS));
        check(device->CreatePixelShader(PianoPS,sizeof(PianoPS),nullptr,&recitalPS));
    }
    void makeStates() {
        D3D11_RASTERIZER_DESC raster{};
        raster.FillMode=D3D11_FILL_SOLID;
        raster.CullMode=D3D11_CULL_BACK;
        raster.FrontCounterClockwise=TRUE;
        raster.MultisampleEnable=TRUE;
        raster.DepthClipEnable=TRUE;
        check(device->CreateRasterizerState(&raster,&faces));
        raster.CullMode=D3D11_CULL_NONE;
        check(device->CreateRasterizerState(&raster,&both));

        D3D11_BLEND_DESC blend{};
        auto& t=blend.RenderTarget[0];
        t.BlendEnable=TRUE;
        t.SrcBlend=D3D11_BLEND_DEST_COLOR; t.DestBlend=D3D11_BLEND_ZERO;
        t.SrcBlendAlpha=D3D11_BLEND_ZERO; t.DestBlendAlpha=D3D11_BLEND_ONE;
        t.BlendOp=t.BlendOpAlpha=D3D11_BLEND_OP_ADD;
        t.RenderTargetWriteMask=D3D11_COLOR_WRITE_ENABLE_ALL;
        check(device->CreateBlendState(&blend,&multiply));
        t.SrcBlend=t.DestBlend=D3D11_BLEND_ONE;
        check(device->CreateBlendState(&blend,&add));

        D3D11_DEPTH_STENCIL_DESC depth{};
        depth.DepthFunc=D3D11_COMPARISON_LESS_EQUAL;
        depth.DepthWriteMask=D3D11_DEPTH_WRITE_MASK_ZERO;
        check(device->CreateDepthStencilState(&depth,&skipDepth));
        depth.DepthEnable=TRUE;
        check(device->CreateDepthStencilState(&depth,&testDepth));

        D3D11_SAMPLER_DESC sampler{};
        sampler.AddressU=sampler.AddressV=sampler.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
        sampler.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        sampler.ComparisonFunc=D3D11_COMPARISON_LESS_EQUAL;
        sampler.MaxLOD=D3D11_FLOAT32_MAX;
        check(device->CreateSamplerState(&sampler,&linear));
        sampler.Filter=D3D11_FILTER_COMPARISON_MIN_MAG_LINEAR_MIP_POINT;
        check(device->CreateSamplerState(&sampler,&pcf));
    }
    explicit Stage(D3D_DRIVER_TYPE driver) {
        constexpr D3D_FEATURE_LEVEL version=D3D_FEATURE_LEVEL_11_0;
        check(D3D11CreateDevice(nullptr,driver,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
              &version,1,D3D11_SDK_VERSION,&device,nullptr,&ctx));
        bool warp=driver==D3D_DRIVER_TYPE_WARP;
        software=warp;
        if (warp) {shadowWidth/=2; shadowHeight/=2;}
        for (u32 samples=warp?2u:4u; samples>1; samples/=2) {
            u32 color=0,depth=0;
            if (SUCCEEDED(device->CheckMultisampleQualityLevels(bgra,samples,&color)) && color &&
                SUCCEEDED(device->CheckMultisampleQualityLevels(DXGI_FORMAT_D32_FLOAT,samples,&depth)) && depth) {
                sampleCount=samples;
                break;
            }
        }
        makeShadow();
        makeMeshes();
        makeStates();
    }
    void prepare(const float* camera,const float* objects,u32 count,float brightness) {
        Frame f{};
        std::memcpy(&f,camera,sizeof(float)*16);
        if (brightness>=0) {
            f.forward.w=7;
            f.media[0]=brightness;
            f.media[1]=static_cast<float>(mediaWidth)/mediaHeight;
        }
        f.viewport[0]=1.f/target.width;
        f.viewport[1]=1.f/target.height;
        f.bloom[0]=1.f/target.smallW;
        f.bloom[1]=1.f/target.smallH;
        Vec center=f.eye.v + f.forward.v*(-f.eye.v.z/std::min(-.1f,f.forward.v.z));
        f.viewport[2]=center.x; f.viewport[3]=center.y;
        const bool recital=f.right.w==4;
        piano=recital;
        PianoStrip keys{};
        const bool lamps=recital || f.right.w==3;
        const int limit=lamps ? maxLights : 4;
        int strikes=0;
        u32 balls=0;
        for (auto& list:buckets) list.clear();
        for (u32 i=0;i<count;++i) {
            Instance item{};
            std::memcpy(&item,objects+20*i,20*sizeof(float));
            Vec d=item.extent.v;
            if (d.x<=0 || d.y<=0 || d.z<=0) continue;
            float mat=item.extent.w;
            if (recital && brightness>=0) {
                if (mat==18) f.media[2]=std::max(f.media[2],std::abs(item.center.v.x)+d.x*.5f);
                // Only the LED digits on the fallboard need a clear band.
                // Bright particles near the keys share their material.
                if (mat==6 && item.center.w==1 && d.x<6 && std::abs(item.center.v.z-171.25f)<.1f)
                    f.media[3]=std::max(f.media[3],std::abs(item.center.v.x)+d.x*.5f);
            }
            if (recital && mat==8 && d.x>=2000 && d.y>=2000)
                f.bloom[3]=item.center.v.z+d.z*.5f;
            Layer layer=mat==8 ? Wall : mat==5 ? Neon : mat==7 ? Crystal :
                (mat==4 || mat==10) ? Glass : mat==9 ? Tube : Solid;
            Shape shape=Box;
            if (layer==Tube) shape=Sleeve;
            else if (recital && mat==18 && item.center.w==0) shape=Letter;
            else if (recital && item.center.w==1 && d.x<8) shape=Fleck;
            else if (recital && item.center.w==1 && mat==14) shape=Bead;
            else if (item.center.w==1) shape=d.x<19 ? Dot : Sphere;
            else if (item.center.w==2) shape=d.x<10 ? Rod : Cylinder;
            if ((layer==Glass || layer==Neon) && balls<4) {
                f.ball[balls]={item.center.v,.5f*d.x};
                f.light[balls]={item.accent.v,item.color.w};
                ++balls;
            }
            // The glowing keys still illuminate the wall after contact.
            // Skip accent strips and particles, and keep the strongest
            // attacks when an arrangement lights the whole keyboard.
            bool key=lamps ? (mat==6 && d.x>=6 && d.y>=3 && d.z>=8) : (mat==0 || mat==1 || mat==7);
            // On white keys count only the wide front section, not the
            // separate narrow shoulder reaching between the sharps.
            if (recital && d.y>18 && item.center.v.z<276) key=false;
            if (shape==Box && key && item.color.w>.008f) {
                if(recital)keys.illuminate(item.center.v.x,d.x,item.accent.v,item.color.w);
                int dimmest=0;
                if (strikes<limit) dimmest=strikes++;
                else for (int j=1;j<limit;++j)
                    if (f.pulse[j].w<f.pulse[dimmest].w) dimmest=j;
                if (item.color.w>f.pulse[dimmest].w) {
                    Vec source=item.center.v;
                    if (recital) source=source-item.rotation.rotate({0,0,d.z*.33f});
                    f.strike[dimmest]={source,d.x};
                    f.pulse[dimmest]={item.accent.v,item.color.w};
                }
            }
            buckets[layer*Shapes+shape].push_back(item);
        }
        f.bloom[2]=static_cast<float>(strikes);
        upload(frame.Get(),&f,sizeof(f));
        if(recital)upload(strip.Get(),&keys,sizeof(keys));
        packed.clear();
        packed.reserve(count);
        for (int layer=0; layer<Layers; ++layer) {
            spans[layer].first=static_cast<u32>(packed.size());
            for (int shape=0;shape<Shapes;++shape) {
                int index=layer*Shapes+shape;
                auto& list=buckets[index];
                groups[index]={static_cast<u32>(packed.size()),static_cast<u32>(list.size())};
                packed.insert(packed.end(),list.begin(),list.end());
            }
            spans[layer].end=static_cast<u32>(packed.size());
        }
        Span tubes=spans[Tube];
        if (tubes.first<tubes.end) miter(packed.data()+tubes.first,tubes.end-tubes.first);
        if (capacity<count || !instances) {
            u32 next=std::max<u32>(256,count+count/2);
            instances=buffer(next*static_cast<u32>(sizeof(Instance)),D3D11_BIND_VERTEX_BUFFER);
            capacity=next;
        }
        if (!packed.empty()) upload(instances.Get(),packed.data(),packed.size()*sizeof(Instance));
    }
    void viewport(u32 width,u32 height) {
        D3D11_VIEWPORT v{0,0,static_cast<float>(width),static_cast<float>(height),0,1};
        ctx->RSSetViewports(1,&v);
    }
    void draw(Layer layer) {
        for (int k=0; k<Shapes; ++k) {
            const auto& g=groups[layer*Shapes+k];
            const auto& m=meshes[k];
            if (g.count) ctx->DrawIndexedInstanced(m.count,g.count,m.first,0,g.first);
        }
    }
    void overlay(ID3D11VertexShader* vs,ID3D11PixelShader* ps,ID3D11BlendState* blending,
                 ID3D11DepthStencilState* depth,u32 first,u32 end,u32 verts) {
        if (first==end) return;
        ctx->RSSetState(both.Get());
        ctx->IASetInputLayout(quad.Get());
        ctx->OMSetBlendState(blending,nullptr,~0u);
        ctx->OMSetDepthStencilState(depth,0);
        ctx->VSSetShader(vs,nullptr,0);
        ctx->PSSetShader(ps,nullptr,0);
        ctx->DrawInstanced(verts,end-first,0,first);
        ctx->OMSetDepthStencilState(nullptr,0);
        ctx->OMSetBlendState(nullptr,nullptr,~0u);
        ctx->RSSetState(faces.Get());
        ctx->IASetInputLayout(geometry.Get());
        ctx->VSSetShader(mesh.Get(),nullptr,0);
        ctx->PSSetShader(surface.Get(),nullptr,0);
    }
    void resolve() {
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        ID3D11ShaderResourceView* empty=nullptr;
        ctx->PSSetShaderResources(1,1,&empty);
        if (sampleCount==1) {
            ctx->CopyResource(target.resolved.Get(),target.color.Get());
            return;
        }
        ctx->OMSetRenderTargets(1,target.resolvedRtv.GetAddressOf(),nullptr);
        ctx->PSSetShaderResources(2,1,target.samples.GetAddressOf());
        ctx->IASetInputLayout(nullptr);
        ctx->RSSetState(both.Get());
        ctx->VSSetShader(resolveVS.Get(),nullptr,0);
        ctx->PSSetShader(resolvePS.Get(),nullptr,0);
        ctx->Draw(3,0);
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        ctx->PSSetShaderResources(2,1,&empty);
        ctx->IASetInputLayout(geometry.Get());
        ctx->RSSetState(faces.Get());
        ctx->VSSetShader(mesh.Get(),nullptr,0);
        ctx->PSSetShader(surface.Get(),nullptr,0);
    }
    // Only emissive surfaces and glints contribute to the bloom buffer.
    // Two separable passes at quarter resolution keep full-size reads cheap.
    void develop() {
        ctx->IASetInputLayout(nullptr);
        ctx->RSSetState(both.Get());
        ctx->VSSetShader(resolveVS.Get(),nullptr,0);
        ctx->PSSetShaderResources(1,1,target.scene.GetAddressOf());
        auto pass=[this](ID3D11RenderTargetView* output, ID3D11PixelShader* ps,
                         ID3D11ShaderResourceView* input) {
            ctx->OMSetRenderTargets(1,&output,nullptr);
            ctx->PSSetShaderResources(3,1,&input);
            ctx->PSSetShader(ps,nullptr,0);
            ctx->Draw(3,0);
            input=nullptr;
            ctx->PSSetShaderResources(3,1,&input);
        };
        viewport(target.smallW,target.smallH);
        pass(target.blurRtv[0].Get(),bright.Get(),nullptr);
        pass(target.blurRtv[1].Get(),horizontal.Get(),target.blurInput[0].Get());
        pass(target.blurRtv[0].Get(),vertical.Get(),target.blurInput[1].Get());
        viewport(target.width,target.height);
        pass(target.filmRtv.Get(),film.Get(),target.blurInput[0].Get());
        ctx->OMSetRenderTargets(0,nullptr,nullptr);
        ID3D11ShaderResourceView* empty=nullptr;
        ctx->PSSetShaderResources(1,1,&empty);
    }
    void render(bool customWall) {
        ID3D11Buffer* buffers[]={vb.Get(),instances.Get()};
        u32 strides[]={sizeof(Vertex),sizeof(Instance)}, offsets[]={0,0};
        ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ctx->IASetIndexBuffer(ib.Get(),DXGI_FORMAT_R32_UINT,0);
        ctx->IASetVertexBuffers(0,2,buffers,strides,offsets);
        ctx->IASetInputLayout(geometry.Get());
        ctx->VSSetConstantBuffers(0,1,frame.GetAddressOf());
        ctx->PSSetConstantBuffers(0,1,frame.GetAddressOf());
        ID3D11ShaderResourceView* empty=nullptr;
        ctx->PSSetShaderResources(0,1,&empty);
        ctx->OMSetRenderTargets(0,nullptr,lightDepth.Get());
        ctx->RSSetState(faces.Get());
        viewport(shadowWidth,shadowHeight);
        ctx->ClearDepthStencilView(lightDepth.Get(),D3D11_CLEAR_DEPTH,1,0);
        ctx->VSSetShader(light.Get(),nullptr,0);
        ctx->PSSetShader(nullptr,nullptr,0);
        draw(Solid);
        draw(Neon);
        draw(Crystal);

        if (piano) {
            makeMirrors();
            viewport(target.mirrorW,target.mirrorH);
            ctx->RSSetState(both.Get());
            ctx->PSSetShader(reflectionPS.Get(),nullptr,0);
            const float emptyMirror[4]={0,0,0,0};
            for (int k=0;k<2;++k) {
                ctx->OMSetRenderTargets(1,target.mirrorRtv[k].GetAddressOf(),target.mirrorDepth.Get());
                ctx->ClearDepthStencilView(target.mirrorDepth.Get(),D3D11_CLEAR_DEPTH,1,0);
                ctx->ClearRenderTargetView(target.mirrorRtv[k].Get(),emptyMirror);
                ctx->VSSetShader(mirrorVS[k].Get(),nullptr,0);
                draw(Solid);
            }
            ctx->RSSetState(faces.Get());
        }
        viewport(target.width,target.height);
        ctx->OMSetRenderTargets(1,target.output.GetAddressOf(),target.depth.Get());
        constexpr float clear[]={.7f,.72f,.77f,0};
        ctx->ClearRenderTargetView(target.output.Get(),clear);
        ctx->ClearDepthStencilView(target.depth.Get(),D3D11_CLEAR_DEPTH,1,0);
        ID3D11SamplerState* samplers[]={pcf.Get(),linear.Get()};
        ctx->PSSetSamplers(0,2,samplers);
        if (customWall) ctx->PSSetShaderResources(6,1,wallpaper.GetAddressOf());
        ctx->VSSetShader(mesh.Get(),nullptr,0);
        ctx->PSSetShader(wall.Get(),nullptr,0);
        draw(Wall);
        overlay(penumbra.Get(),attenuate.Get(),multiply.Get(),skipDepth.Get(),
                spans[Solid].first,spans[Glass].end,30);

        ctx->PSSetShaderResources(0,1,shadow.GetAddressOf());
        if (piano) {
            ctx->PSSetConstantBuffers(1,1,strip.GetAddressOf());
            ID3D11ShaderResourceView* planes[]={target.reflection[0].Get(), target.reflection[1].Get()};
            ctx->PSSetShaderResources(4,2,planes);
        }
        ctx->PSSetShader(piano ? recitalPS.Get() : surface.Get(),nullptr,0);
        draw(Solid);
        if (customWall) ctx->PSSetShaderResources(6,1,&empty);
        if (piano) {
            ctx->PSSetShaderResources(4,1,&empty);
            ctx->PSSetShaderResources(5,1,&empty);
            ctx->PSSetShader(surface.Get(),nullptr,0);
        }
        draw(Neon);
        // Each transmissive layer reads a separate snapshot, never the active
        // render target. A foreground tube can therefore reveal the ball.
        for (Layer layer:{Crystal,Glass,Tube}) {
            if (spans[layer].first==spans[layer].end) continue;
            resolve();
            ctx->OMSetRenderTargets(1,target.output.GetAddressOf(),target.depth.Get());
            ctx->PSSetShaderResources(1,1,target.scene.GetAddressOf());
            draw(layer);
        }
        overlay(halo.Get(),glow.Get(),add.Get(),testDepth.Get(),spans[Neon].first,spans[Neon].end,6);
        resolve();
        develop();
    }
    void readback(void* pixels) {
        ctx->CopyResource(target.staging.Get(),target.film.Get());
        D3D11_MAPPED_SUBRESOURCE m{};
        check(ctx->Map(target.staging.Get(),0,D3D11_MAP_READ,0,&m));
        size_t row=4ull*target.width;
        if (m.RowPitch==row) std::memcpy(pixels,m.pData,row*target.height);
        else for (size_t y=0;y<target.height;++y)
            std::memcpy(static_cast<BYTE*>(pixels)+y*row,static_cast<const BYTE*>(m.pData)+y*m.RowPitch,row);
        ctx->Unmap(target.staging.Get(),0);
    }
};
} // namespace

// C ABI. All resources belong to one handle. Callers serialize access to a
// handle, but can transfer it between threads, or render on multiple handles.
extern "C" __declspec(dllexport) void* StageCreate() noexcept {
    for (auto driver:{D3D_DRIVER_TYPE_HARDWARE,D3D_DRIVER_TYPE_WARP}) {
        try { return new Stage(driver); } catch (...) {}
    }
    return nullptr;
}
extern "C" __declspec(dllexport) void StageDestroy(void* handle) noexcept {
    delete static_cast<Stage*>(handle);
}
static int drawFrame(void* handle,void* pixels,int width,int height,const float* camera,
                     const float* objects,int count,const void* source,int w,int h,float brightness) noexcept {
    if (!handle || !pixels || !camera || count<0 || count>100000 || (count && !objects) ||
        width<1 || height<1 || width>16384 || height>16384) return -1;
    try {
        auto& stage=*static_cast<Stage*>(handle);
        stage.resize(width,height);
        if (source) stage.uploadBackground(source,w,h);
        stage.prepare(camera,objects,count,brightness);
        stage.render(source!=nullptr);
        stage.readback(pixels);
        return 0;
    } catch (HRESULT hr) { return static_cast<int>(hr); }
      catch (...) { return -2; }
}
extern "C" __declspec(dllexport) int StageDraw(void* handle,void* pixels,int width,int height,
                                               const float* camera,const float* objects,int count) noexcept {
    return drawFrame(handle,pixels,width,height,camera,objects,count,nullptr,0,0,-1);
}
// Source rows are tightly packed, top-down BGRA8. The caller may reuse or
// dispose of the buffer as soon as this function returns.
extern "C" __declspec(dllexport) int StageDrawWall(void* handle,void* pixels,int width,int height,
    const float* camera,const float* objects,int count,const void* source,int w,int h,float brightness) noexcept {
    if (!source || w<1 || h<1 || w>16384 || h>16384 || !std::isfinite(brightness)) return -1;
    return drawFrame(handle,pixels,width,height,camera,objects,count,source,w,h,
                     std::clamp(brightness,0.f,1.f));
}
