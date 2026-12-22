// Included once by openxr_fps_overlay.cpp. Only a RenderX client opts into this per-process UI.
#include "xrfg/gpu_stage_timing.hpp"
#include <bit>
#include <vector>
#pragma comment(lib,"gdi32.lib")
namespace xrfg::renderx {
struct Options { int mask{}, zh{}, x{}, y{}, opacity{100}, size{100}; };
static std::mutex lock;
static Options options;
static std::atomic<unsigned> paints{};
static Options get() { std::scoped_lock guard(lock); return options; }
extern "C" __declspec(dllexport) int OFXR_RenderXMeterV7(int mask,int zh,int x,int y,int opacity,int size) noexcept {
    if(mask<0||mask>4095||x < -600||x>600||y < -300||y>600||opacity<0||opacity>100||size<60||size>150)return -1;
    std::scoped_lock guard(lock);
    options={mask,zh,x,y,opacity,size};
    return int(paints.load());
}
extern "C" __declspec(dllexport) int OFXR_RenderXMeterV6(int mask,int zh,int x,int y) noexcept {
    return OFXR_RenderXMeterV7(mask,zh,x,y,100,100);
}
extern "C" __declspec(dllexport) int OFXR_RenderXScaleV6(int scale,uint64_t expected,uint64_t* revision) noexcept {
    try {
        if(scale==0){
            const auto s=autonomous::snapshot();
            return s.revision==expected ? s.desired.native_scale : -2;
        }
        if(scale<25||scale>100||!expected||!revision)return -1;
        return autonomous::request_edit_at([](autonomous::Settings& e,const void* p){
            e.native_scale=*static_cast<const int*>(p);
        }, &scale,expected,revision);
    } catch(...){return 0;}
}
// Frame-generation multiplier of the active generation view (OFXR keeps one per backend).
// 0 queries: (dlssg_max_multiplier << 8) | requested multiplier, -2 when the revision moved.
// 2..4 sets it with OFXR's own encoding: DLSS-G 3X is triple_frame_gen, 4X frame_multiplier 4;
// the other routes store the multiplier directly. Auto is switched off.
extern "C" __declspec(dllexport) int OFXR_RenderXMultiplierV10(int multiplier,uint64_t expected,uint64_t* revision) noexcept {
    try {
        if(multiplier==0){
            const auto s=autonomous::snapshot();
            if(s.revision!=expected)return -2;
            const int max=int(std::min(s.runtime.dlssg_max_multiplier,15U));
            return (max<<8)|std::clamp(autonomous::generation_multiplier(s.desired),1,15);
        }
        if(multiplier<2||multiplier>4||!expected||!revision)return -1;
        return autonomous::request_edit_at([](autonomous::Settings& e,const void* p){
            const int m=*static_cast<const int*>(p);
            e.auto_multiplier=false;
            if(e.frame_generation==2){e.triple_frame_gen=m>=3;e.frame_multiplier=m==4?4:2;}
            else e.frame_multiplier=m;
        }, &multiplier,expected,revision);
    } catch(...){return 0;}
}
struct Drawing {
    HDC dc=CreateCompatibleDC(nullptr);
    HBITMAP bitmap{};
    HFONT font{};
    void* bits{};
    ~Drawing(){if(dc)DeleteDC(dc);if(bitmap)DeleteObject(bitmap);if(font)DeleteObject(font);}
};
static auto draw(const autonomous::Snapshot& s,uint64_t now,bool bgra,bool linear,unsigned& rows,unsigned& width){
    const auto o=get();
    width=1024;
    auto fallback=[&]{width=1024;return rasterize_elliott_meter(s,now,bgra,linear,&rows);};
    if(!o.mask)return fallback();
    const int count=std::popcount(unsigned(o.mask)), cols=count>6?2:1;
    width=512*cols;
    rows=86+68*((count+cols-1)/cols);
    Drawing d;
    BITMAPINFO info{};
    auto& h=info.bmiHeader;h.biSize=sizeof(h);h.biWidth=1024;h.biHeight=-512;h.biPlanes=1;h.biBitCount=32;
    if(!d.dc)return fallback();
    d.bitmap=CreateDIBSection(d.dc,&info,DIB_RGB_COLORS,&d.bits,nullptr,0);
    d.font=CreateFontW(-35,0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,0,0,ANTIALIASED_QUALITY,0,L"Microsoft YaHei");
    if(!d.bitmap||!d.font||!d.bits)return fallback();
    SelectObject(d.dc,d.bitmap);SelectObject(d.dc,d.font);SetBkMode(d.dc,TRANSPARENT);
    // GDI writes a coverage mask. Color and premultiply in linear light for the OpenXR Quad.
    const COLORREF white=RGB(255,255,255);
    bool highlight[12]{};
    RECT panel{0,0,int(width),int(rows)};
    SetDCBrushColor(d.dc,RGB(0,0,0));FillRect(d.dc,&panel,(HBRUSH)GetStockObject(DC_BRUSH));
    auto write=[&](const std::wstring& str,int x,int y,int end,COLORREF color,bool right=false){
        RECT r{x,y,end,y+60};SetTextColor(d.dc,color);
        DrawTextW(d.dc,str.c_str(),-1,&r,DT_VCENTER|DT_SINGLELINE|DT_NOPREFIX|(right?DT_RIGHT:DT_LEFT));
    };
    write(L"RenderX",30,10,460,RGB(255,255,255));
    RECT rule{30,77,int(width)-30,79};
    SetDCBrushColor(d.dc,white);FillRect(d.dc,&rule,(HBRUSH)GetStockObject(DC_BRUSH));
    const wchar_t* cn[]={L"游戏帧率",L"输出帧率",L"插帧方式",L"DLSS NR",L"生成帧率",L"头显刷新率",L"显卡负载",L"显存占用",L"处理器负载",L"插帧耗时",L"NR 耗时",L"提交延迟"};
    const wchar_t* en[]={L"Game",L"Output",L"Method",L"DLSS NR",L"Generated",L"Headset Hz",L"GPU usage",L"VRAM",L"CPU usage",L"FG time",L"NR time",L"Delivery"};
    const auto& r=s.runtime;const auto& m=r.telemetry;
    const bool live=s.connected&&m.updated_ms&&now>=m.updated_ms&&now-m.updated_ms<2000;
    auto number=[](bool valid,double v,const wchar_t* format)->std::wstring {
        if(!valid||!std::isfinite(v)||v<0)return L"—";
        wchar_t buf[48]{};swprintf_s(buf,format,v);return buf;
    };
    auto rate=[&](double v){return number(live&&m.rates_valid,v,L"%.0f FPS");};
    auto usage=[&](const auto& u){return number(s.connected&&u.valid&&now>=u.updated_ms&&now-u.updated_ms<3000,u.percent,L"%.0f%%");};
    namespace t=gpu_stage_timing;
    auto stage=[&](bool on,const auto& tick,const auto& ms){return number(on&&t::fresh(tick.load(),now),ms.load(),L"%.1f ms");};
    const auto& a=s.desired;
    const std::wstring off=o.zh?L"关闭":L"Off";
    std::wstring method=a.frame_generation==2?L"DLSS FG":a.frame_generation==3?L"Hybrid":L"Other";
    if(!a.enabled)method=off;
    else if(!live||r.frame_multiplier<2)method=L"—";
    else method+=L" "+std::to_wstring(r.frame_multiplier)+L"×";
    const std::wstring model=a.nr_preset>0&&a.nr_preset<=3?std::wstring(o.zh?L"模型 ":L"Model ")+wchar_t(L'A'+a.nr_preset-1):L"Auto";
    std::wstring values[]={rate(m.game_fps),rate(m.output_fps),method,!a.nr_enabled?off:r.nr_running?model:L"—",
        rate(m.generated_fps),number(live,m.display_hz,L"%.0f Hz"),usage(r.gpu_usage),
        number(s.connected&&r.video_memory.updated_ms&&r.video_memory.budget_bytes,r.video_memory.used_bytes/1073741824.,L"%.1f GB"),
        usage(r.cpu_usage),stage(a.enabled,t::fg_tick,t::fg_ms),stage(r.nr_running,t::nr_tick,t::nr_ms),
        number(live&&m.stages_valid,m.delivery_time_ms,L"%.1f ms")};
    int n=0;
    for(int i=0;i<12;i++)if(o.mask&(1<<i)){
        int x=(n%cols)*512,y=85+(n/cols)*68;
        write(o.zh?cn[i]:en[i],x+30,y,x+270,white);
        highlight[n]=i<2;write(values[i],x+270,y,x+482,white,true);++n;
    }
    GdiFlush();
    std::vector<uint32_t> out(1024*512);
    auto decode=[](double v){v/=255.;return v<=.04045?v/12.92:std::pow((v+.055)/1.055,2.4);};
    auto encode=[linear](double v){
        if(!linear)v=v<=.0031308?12.92*v:1.055*std::pow(v,1./2.4)-.055;
        return unsigned(std::clamp(v,0.,1.)*255.+.5);
    };
    constexpr unsigned palette[][3]={{255,255,255},{210,213,220},{151,229,221},{88,113,139}};
    uint32_t lut[4][256];
    for(int k=0;k<4;k++)for(int i=0;i<256;i++){
        double fg=i/255., bg=(1.-fg)*o.opacity/100.;
        auto channel=[&](int c,int base){return encode(fg*decode(palette[k][c])+bg*decode(base));};
        unsigned r8=channel(0,34),g8=channel(1,49),b8=channel(2,80);
        lut[k][i]=(unsigned((fg+bg)*255.+.5)<<24)|(g8<<8)|(bgra?(r8<<16)|b8:(b8<<16)|r8);
    }
    for(unsigned y=0;y<rows;y++)for(unsigned x=0;x<width;x++){
        int dx=std::max(0,16-int(std::min(x,width-1-x))),dy=std::max(0,16-int(std::min(y,rows-1-y)));
        if(dx*dx+dy*dy>256)continue;
        auto v=static_cast<uint32_t*>(d.bits)[1024*y+x];
        const unsigned slot=y<85?0:std::min(11u,((y-85)/68)*cols+x/512);
        int ink=y<76?0:y<85?3:x%512<270?1:highlight[slot]?2:0;
        out[1024*y+x]=lut[ink][v&255];
    }
    return out;
}
}
