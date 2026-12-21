// RenderX guide publisher: hands motion vectors and depth to the OFXR fork's provider API V5
// (OFXR_PublishD3D11GuidesV5) on Unity's render thread.
//
// Modes. Camera (P7.1): RxGuidesCamera selects it; the render event is issued from a command buffer while the VR
// camera's MSAA depth buffer is still bound (CameraEvent.AfterForwardAlpha), takes that buffer from the output merger,
// resolves it to single-sample depth and derives camera motion vectors from it (CameraGuides.hlsl), both in the
// orientation of the swapchain image OpenComposite submits, and publishes them. A depth buffer without a shader view
// is first copied whole into a sampleable texture of the same layout. Synthetic (P7.0 plumbing test): RxGuidesSetup registers
// two caller textures that are published as they are.
//
// Threads: RxGuidesSetup/RxGuidesCamera/RxGuidesFrame/RxGuidesSample/RxGuidesStatus run on Unity's main thread; the
// render event runs on the render thread, which owns the D3D11 immediate context. Per-frame parameters travel in a
// ring indexed by the event id; the main thread never runs more than a few frames ahead of the render thread.
// Ownership: registered textures are AddRef'd here and released by the retire event after OFXR drained its copies.
// Every registration (RxGuidesSetup/RxGuidesCamera) gets a new generation; the retire event id carries the generation
// it was issued for (RxGuidesRetireId), and a retire that arrives after a newer registration is ignored, so pausing and
// resuming quickly cannot release the resumed registration. The camera mode's outputs, shaders and context state are created and released on the render thread.
// OFXR owns its own copies; nothing of OFXR's is retained here.
// Unity state: the compute pass runs in a private device context state (SwapDeviceContextState), so none of Unity's
// bindings are touched. Failure: every result is counted; rendering is never changed, so a failure only means OFXR
// keeps its optical flow fallback. A missing OFXR layer (no export) counts as not loaded.
#include <windows.h>
#include <d3d11_1.h>
#include <d3d12.h>
#include <wrl/client.h>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <mutex>
#include "xrfg/provider_api.hpp"  // OFXR fork, pinned by scripts/Build-Ofxr.ps1
#include "CameraGuidesMs.h"       // compiled by scripts/Build-Guides.ps1
#include "CameraGuidesSs.h"

using Microsoft::WRL::ComPtr;

namespace {
constexpr int kRing = 256;
constexpr std::uint64_t kStream = 0x5258475549444553ull;  // "RXGUIDES"
constexpr int kGridX = 16, kGridY = 8;                    // 8x8 points per eye

struct Frame {
    float dt, near_plane, far_plane;
    int reset;
    float reproj[32];  // two row-major 4x4, left eye first
};
Frame ring[kRing]{};

struct Constants {
    float reproj[32];
    std::uint32_t eyeWidth, height, samples, flip;
};

std::mutex lock;  // guards registration between the main thread and the render thread
int mode = 0;     // 0 none, 1 synthetic, 2 camera
int generation = 0;  // registration generation, guarded by lock; retire ids are -1 - (generation & 0x3fffffff)
bool needReset = true;  // a frame was skipped or failed: the next publication starts a new history
ID3D11Texture2D* motion = nullptr;  // synthetic inputs
ID3D11Texture2D* depth = nullptr;
int flip = 1;
ComPtr<ID3D11DeviceContext> unityContext;  // camera mode: Unity's immediate context, found through a texture of its device
OFXR_D3D11GuidePublicationV5 shape{};

// Render-thread GPU timing ring: disjoint + three timestamps per frame, read without stalling.
struct Timing {
    ComPtr<ID3D11Query> disjoint, t0, tc, t1, t2;   // tc: after the depth copy
    bool issued = false;
};
constexpr int kTimings = 6;
Timing* currentTiming = nullptr;  // render thread: the slot of the frame in progress

// Camera GPU time (P7.6d measurement): render events kCameraBegin (before forward opaque) and kCameraEnd (after
// everything) bracket the VR camera's rendering with timestamps, our pass included. Render thread only.
constexpr int kCameraBegin = 1000, kCameraEnd = 1001;
struct CameraTiming {
    ComPtr<ID3D11Query> disjoint, begin, end;
    bool open = false, issued = false;
};
CameraTiming cameraTimings[kTimings];
int cameraTimingNext = 0;
double cameraEma = 0;
std::atomic<unsigned> cameraUs{0};
ComPtr<ID3D11Device> cameraDevice;
ComPtr<ID3D11DeviceContext> cameraContext;

void cameraTimingEvent(int id) {
    if (!unityContext) return;
    if (!cameraContext) {
        cameraContext = unityContext;
        cameraContext->GetDevice(cameraDevice.GetAddressOf());
    }
    for (auto& t : cameraTimings) {
        if (!t.issued) continue;
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT dj{};
        UINT64 a = 0, b = 0;
        if (cameraContext->GetData(t.disjoint.Get(), &dj, sizeof(dj), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK ||
            cameraContext->GetData(t.begin.Get(), &a, sizeof(a), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK ||
            cameraContext->GetData(t.end.Get(), &b, sizeof(b), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK) continue;
        t.issued = false;
        if (dj.Disjoint || !dj.Frequency || b < a) continue;
        const double us = (b - a) * 1e6 / dj.Frequency;
        cameraEma = cameraEma ? cameraEma * 0.95 + us * 0.05 : us;
        cameraUs = static_cast<unsigned>(cameraEma);
    }
    if (id == kCameraBegin) {
        CameraTiming& t = cameraTimings[cameraTimingNext];
        if (t.issued || t.open) return;
        if (!t.disjoint) {
            D3D11_QUERY_DESC d{D3D11_QUERY_TIMESTAMP_DISJOINT, 0}, ts{D3D11_QUERY_TIMESTAMP, 0};
            if (FAILED(cameraDevice->CreateQuery(&d, t.disjoint.GetAddressOf())) || FAILED(cameraDevice->CreateQuery(&ts, t.begin.GetAddressOf())) ||
                FAILED(cameraDevice->CreateQuery(&ts, t.end.GetAddressOf()))) { t = CameraTiming{}; return; }
        }
        cameraContext->Begin(t.disjoint.Get());
        cameraContext->End(t.begin.Get());
        t.open = true;
        return;
    }
    CameraTiming& t = cameraTimings[cameraTimingNext];
    if (!t.open) return;
    cameraContext->End(t.end.Get());
    cameraContext->End(t.disjoint.Get());
    t.open = false;
    t.issued = true;
    cameraTimingNext = (cameraTimingNext + 1) % kTimings;
}

// Render-thread camera resources.
struct Camera {
    Timing timings[kTimings];
    int timingNext = 0;
    double passEma = 0, publishEma = 0, copyEma = 0;
    ComPtr<ID3D11Device1> device;
    ComPtr<ID3D11DeviceContext1> context;
    ComPtr<ID3DDeviceContextState> state;
    ComPtr<ID3D11ComputeShader> ms, ss;
    ComPtr<ID3D11Buffer> constants;
    ComPtr<ID3D11Texture2D> boundSource, readable;   // readable: sampleable copy when the source has no shader view
    ComPtr<ID3D11ShaderResourceView> sourceView;
    ComPtr<ID3D11Texture2D> depthOut, motionOut;
    ComPtr<ID3D11UnorderedAccessView> depthUav, motionUav;
    ComPtr<ID3D11Texture2D> depthStage, motionStage;
    UINT width = 0, height = 0, samples = 1;
    bool resized = true;
} cam;

using Publish = int (*)(const OFXR_D3D11GuidePublicationV5*, std::uint64_t*) noexcept;
using Retire = void (*)(std::uint64_t) noexcept;
using Status = int (*)(OFXR_D3D11GuideStatusV5*) noexcept;
using Statistics = int (*)(OFXR_DlssGuideStatisticsV2*) noexcept;

std::atomic<long long> events{0}, published{0}, notLoaded{0}, notReady{0}, disabled{0}, invalid{0}, failed{0};
std::atomic<int> lastResult{0};
std::atomic<unsigned long long> lastPublication{0};
std::atomic<unsigned> sourceFormat{0}, sourceSamples{0}, sourceBind{0}, sourceWidth{0}, sourceHeight{0};
std::atomic<unsigned> lastHresult{0};
std::atomic<int> step{0}, faults{0};
std::atomic<int> modeNow{0}, stopReason{0};     // mode as seen by the render thread; why it last went to 0 (result code)
std::atomic<long long> consecutiveFailures{0}, staleRetires{0}, idle{0};
long long idleStreak = 0;  // render thread
std::atomic<unsigned> eventThread{0}, registerThread{0};  // threads that ran the last render event and registration
std::atomic<unsigned long long> lastPublishMs{0};  // GetTickCount64 of the last successful publication
// GPU time of the camera pass (depth copy + compute) and of OFXR's D3D11 copies in V5, EMA in microseconds.
std::atomic<unsigned> passUs{0}, publishUs{0}, copyUs{0};  // camera pass progress marker and caught access faults

// Grid readback for verification: the main thread raises sampleRequest; the render thread copies the grid into
// staging textures and maps them a few events later without waiting.
std::atomic<int> sampleRequest{0};
int sampleHandled = 0;
bool samplePending = false;
long long sampleFrame = 0;
std::mutex sampleLock;
float sampleMotion[kGridY][kGridX][2]{};
float sampleDepth[kGridY][kGridX]{};
int sampleSeq = 0;
int sampleSlotPending = -1, sampleSlot = -1;  // frame slot (event id) the grid was copied in

// ---- depth SRV hook (P7.6d) ----
// Unity creates the VR camera's MSAA depth buffer with a depth-stencil binding only, so the camera pass had to copy
// the whole buffer (about 580 MB per frame at 5864x3100 4x, 0.77 ms) before it could read it. With the hook installed
// (RxGuidesInstallDepthHook, before the eye textures exist), CreateTexture2D on Unity's device adds a shader-resource
// binding to multisampled typeless depth textures without one, of the eye texture's size only
// (RxGuidesSetDepthHookSize); the camera pass then reads the buffer in place. Only
// that flag changes; if the driver refuses the changed description the original one is created instead. The vtable
// slot is shared by every device of the class, so the hook passes anything else straight through. Bypass: not
// installing it (-renderxNoDepthHook); depth buffers created before installation keep the copy path.
using CreateTexture2DFn = HRESULT(STDMETHODCALLTYPE*)(ID3D11Device*, const D3D11_TEXTURE2D_DESC*, const D3D11_SUBRESOURCE_DATA*,
    ID3D11Texture2D**);
CreateTexture2DFn originalCreateTexture2D = nullptr;
ID3D11Device* hookDevice = nullptr;
std::atomic<long long> depthHooked{0}, depthHookRefused{0}, depthSeen{0};
std::atomic<unsigned> lastDepthWidth{0}, lastDepthHeight{0}, lastDepthBind{0};
std::atomic<unsigned> hookWidth{0}, hookHeight{0};   // only depth buffers of this size (the double-wide eye) are changed

HRESULT STDMETHODCALLTYPE hookedCreateTexture2D(ID3D11Device* self, const D3D11_TEXTURE2D_DESC* desc,
    const D3D11_SUBRESOURCE_DATA* init, ID3D11Texture2D** out) {
    if (self == hookDevice && desc && (desc->BindFlags & D3D11_BIND_DEPTH_STENCIL) && desc->SampleDesc.Count > 1) {
        ++depthSeen;
        lastDepthWidth = desc->Width; lastDepthHeight = desc->Height; lastDepthBind = desc->BindFlags;
        const DXGI_FORMAT f = desc->Format;
        const bool typelessDepth = f == DXGI_FORMAT_R32G8X24_TYPELESS || f == DXGI_FORMAT_R24G8_TYPELESS || f == DXGI_FORMAT_R32_TYPELESS ||
            f == DXGI_FORMAT_R16_TYPELESS;
        if (typelessDepth && !(desc->BindFlags & D3D11_BIND_SHADER_RESOURCE) && desc->Width == hookWidth && desc->Height == hookHeight) {
            D3D11_TEXTURE2D_DESC changed = *desc;
            changed.BindFlags |= D3D11_BIND_SHADER_RESOURCE;
            const HRESULT hr = originalCreateTexture2D(self, &changed, init, out);
            if (SUCCEEDED(hr)) { ++depthHooked; lastDepthBind = changed.BindFlags; return hr; }
            ++depthHookRefused;
        }
    }
    return originalCreateTexture2D(self, desc, init, out);
}

HMODULE layer() { return GetModuleHandleW(L"XR_APILAYER_XRFrameBridge_diagnostic.dll"); }

template <typename T> T resolve(const char* name) {
    HMODULE m = layer();
    return m ? reinterpret_cast<T>(GetProcAddress(m, name)) : nullptr;
}

void releaseRegistered() {
    if (motion) motion->Release();
    if (depth) depth->Release();
    motion = depth = nullptr;
    mode = 0;
    modeNow = 0;
}

// Render thread, under lock: camera publication stops until the next registration.
void stopCamera(int reason) {
    mode = 0;
    modeNow = 0;
    stopReason = reason;
}

int retireIdFor(int g) { return -1 - (g & 0x3fffffff); }

float half(std::uint16_t h) {
    const std::uint32_t sign = (h >> 15) & 1, exponent = (h >> 10) & 31, mantissa = h & 1023;
    float v;
    if (exponent == 0) v = std::ldexp(static_cast<float>(mantissa), -24);
    else if (exponent == 31) v = mantissa ? NAN : INFINITY;
    else v = std::ldexp(static_cast<float>(mantissa | 1024), static_cast<int>(exponent) - 25);
    return sign ? -v : v;
}

DXGI_FORMAT typeless(DXGI_FORMAT f) {
    switch (f) {
        case DXGI_FORMAT_D24_UNORM_S8_UINT: case DXGI_FORMAT_R24G8_TYPELESS: return DXGI_FORMAT_R24G8_TYPELESS;
        case DXGI_FORMAT_D32_FLOAT: case DXGI_FORMAT_R32_TYPELESS: return DXGI_FORMAT_R32_TYPELESS;
        case DXGI_FORMAT_D32_FLOAT_S8X24_UINT: case DXGI_FORMAT_R32G8X24_TYPELESS: return DXGI_FORMAT_R32G8X24_TYPELESS;
        case DXGI_FORMAT_D16_UNORM: case DXGI_FORMAT_R16_TYPELESS: return DXGI_FORMAT_R16_TYPELESS;
        default: return DXGI_FORMAT_UNKNOWN;
    }
}

DXGI_FORMAT depthView(DXGI_FORMAT f) {
    switch (f) {
        case DXGI_FORMAT_R24G8_TYPELESS: return DXGI_FORMAT_R24_UNORM_X8_TYPELESS;
        case DXGI_FORMAT_R32_TYPELESS: return DXGI_FORMAT_R32_FLOAT;
        case DXGI_FORMAT_R32G8X24_TYPELESS: return DXGI_FORMAT_R32_FLOAT_X8X24_TYPELESS;
        case DXGI_FORMAT_R16_TYPELESS: return DXGI_FORMAT_R16_UNORM;
        default: return DXGI_FORMAT_UNKNOWN;
    }
}

HRESULT texture(UINT w, UINT h, DXGI_FORMAT f, UINT bind, D3D11_USAGE usage, UINT cpu, ComPtr<ID3D11Texture2D>& out) {
    D3D11_TEXTURE2D_DESC d{};
    d.Width = w; d.Height = h; d.MipLevels = 1; d.ArraySize = 1; d.Format = f; d.SampleDesc.Count = 1;
    d.Usage = usage; d.BindFlags = bind; d.CPUAccessFlags = cpu;
    return cam.device->CreateTexture2D(&d, nullptr, out.ReleaseAndGetAddressOf());
}

// Render thread. Builds or rebuilds what the camera pass needs for this source. Returns a failure code for status.
int prepareCamera(ID3D11Texture2D* src) {
    D3D11_TEXTURE2D_DESC d{};
    src->GetDesc(&d);
    sourceFormat = d.Format; sourceSamples = d.SampleDesc.Count; sourceBind = d.BindFlags;
    sourceWidth = d.Width; sourceHeight = d.Height;
    if (!cam.device) {
        ComPtr<ID3D11Device> device;
        src->GetDevice(device.GetAddressOf());
        if (FAILED(device.As(&cam.device))) return -110;
        cam.device->GetImmediateContext1(cam.context.GetAddressOf());
        D3D_FEATURE_LEVEL level = cam.device->GetFeatureLevel();
        HRESULT hr = cam.device->CreateDeviceContextState(cam.device->GetCreationFlags() & D3D11_CREATE_DEVICE_SINGLETHREADED, &level, 1, D3D11_SDK_VERSION, __uuidof(ID3D11Device), nullptr,
            cam.state.GetAddressOf());
        if (FAILED(hr)) { lastHresult = hr; return -111; }
        hr = cam.device->CreateComputeShader(g_camera_guides_ms, sizeof(g_camera_guides_ms), nullptr, cam.ms.GetAddressOf());
        if (SUCCEEDED(hr)) hr = cam.device->CreateComputeShader(g_camera_guides_ss, sizeof(g_camera_guides_ss), nullptr, cam.ss.GetAddressOf());
        D3D11_BUFFER_DESC b{};
        b.ByteWidth = (sizeof(Constants) + 15) & ~15u; b.Usage = D3D11_USAGE_DYNAMIC;
        b.BindFlags = D3D11_BIND_CONSTANT_BUFFER; b.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
        if (SUCCEEDED(hr)) hr = cam.device->CreateBuffer(&b, nullptr, cam.constants.GetAddressOf());
        if (FAILED(hr)) { lastHresult = hr; cam = Camera{}; return -112; }
    }
    if (cam.boundSource.Get() != src) {
        const DXGI_FORMAT family = typeless(d.Format);
        if (family == DXGI_FORMAT_UNKNOWN || d.ArraySize != 1 || d.MipLevels != 1 || d.Width % 2) return -113;
        ID3D11Texture2D* read = src;
        cam.readable.Reset();
        if (!(d.BindFlags & D3D11_BIND_SHADER_RESOURCE) || d.Format != family) {
            D3D11_TEXTURE2D_DESC c = d;
            c.Format = family; c.BindFlags = D3D11_BIND_SHADER_RESOURCE; c.Usage = D3D11_USAGE_DEFAULT;
            c.CPUAccessFlags = 0; c.MiscFlags = 0;
            HRESULT hr = cam.device->CreateTexture2D(&c, nullptr, cam.readable.GetAddressOf());
            if (FAILED(hr)) { lastHresult = hr; return -116; }
            read = cam.readable.Get();
        }
        D3D11_SHADER_RESOURCE_VIEW_DESC v{};
        v.Format = depthView(family);
        if (d.SampleDesc.Count > 1) v.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DMS;
        else { v.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D; v.Texture2D.MipLevels = 1; }
        HRESULT hr = cam.device->CreateShaderResourceView(read, &v, cam.sourceView.ReleaseAndGetAddressOf());
        if (FAILED(hr)) { lastHresult = hr; cam.boundSource.Reset(); cam.readable.Reset(); return -114; }
        cam.boundSource = src;
        cam.samples = d.SampleDesc.Count;
    }
    if (cam.width != d.Width || cam.height != d.Height) {
        cam.width = d.Width; cam.height = d.Height;
        HRESULT hr = texture(d.Width, d.Height, DXGI_FORMAT_R32_FLOAT, D3D11_BIND_UNORDERED_ACCESS | D3D11_BIND_SHADER_RESOURCE,
            D3D11_USAGE_DEFAULT, 0, cam.depthOut);
        if (SUCCEEDED(hr)) hr = texture(d.Width, d.Height, DXGI_FORMAT_R16G16_FLOAT, D3D11_BIND_UNORDERED_ACCESS | D3D11_BIND_SHADER_RESOURCE,
            D3D11_USAGE_DEFAULT, 0, cam.motionOut);
        if (SUCCEEDED(hr)) hr = cam.device->CreateUnorderedAccessView(cam.depthOut.Get(), nullptr, cam.depthUav.ReleaseAndGetAddressOf());
        if (SUCCEEDED(hr)) hr = cam.device->CreateUnorderedAccessView(cam.motionOut.Get(), nullptr, cam.motionUav.ReleaseAndGetAddressOf());
        if (SUCCEEDED(hr)) hr = texture(kGridX, kGridY, DXGI_FORMAT_R32_FLOAT, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ, cam.depthStage);
        if (SUCCEEDED(hr)) hr = texture(kGridX, kGridY, DXGI_FORMAT_R16G16_FLOAT, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ, cam.motionStage);
        if (FAILED(hr)) { lastHresult = hr; cam.width = cam.height = 0; return -115; }
        cam.resized = true;
        samplePending = false;
    }
    return 0;
}

// Returns 0, or a failure code when this frame must not be published (its constants could not be written: the
// motion would pair this depth with the previous frame's matrices).
int runCamera(const Frame& f, int flipRows) {
    step = 10;
    D3D11_MAPPED_SUBRESOURCE m{};
    const HRESULT mapped = cam.context->Map(cam.constants.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &m);
    if (FAILED(mapped)) { lastHresult = mapped; return -121; }
    Constants c{};
    std::memcpy(c.reproj, f.reproj, sizeof(c.reproj));
    c.eyeWidth = cam.width / 2; c.height = cam.height; c.samples = cam.samples; c.flip = flipRows ? 1u : 0u;
    std::memcpy(m.pData, &c, sizeof(c));
    cam.context->Unmap(cam.constants.Get(), 0);
    step = 11;
    if (cam.readable) cam.context->CopyResource(cam.readable.Get(), cam.boundSource.Get());
    if (currentTiming) cam.context->End(currentTiming->tc.Get());
    step = 12;
    ComPtr<ID3DDeviceContextState> unity;
    cam.context->SwapDeviceContextState(cam.state.Get(), unity.GetAddressOf());
    step = 13;
    ID3D11ShaderResourceView* srv = cam.sourceView.Get();
    ID3D11UnorderedAccessView* uavs[2] = {cam.depthUav.Get(), cam.motionUav.Get()};
    ID3D11Buffer* cb = cam.constants.Get();
    cam.context->CSSetShader(cam.samples > 1 ? cam.ms.Get() : cam.ss.Get(), nullptr, 0);
    cam.context->CSSetConstantBuffers(0, 1, &cb);
    cam.context->CSSetShaderResources(0, 1, &srv);
    cam.context->CSSetUnorderedAccessViews(0, 2, uavs, nullptr);
    step = 14;
    cam.context->Dispatch((cam.width + 7) / 8, (cam.height + 7) / 8, 1);
    step = 15;
    ID3D11ShaderResourceView* noSrv = nullptr;
    ID3D11UnorderedAccessView* noUav[2] = {};
    cam.context->CSSetShaderResources(0, 1, &noSrv);
    cam.context->CSSetUnorderedAccessViews(0, 2, noUav, nullptr);
    cam.context->SwapDeviceContextState(unity.Get(), nullptr);
    step = 16;
    return 0;
}

// The camera pass touches Unity's context; an access fault there must not take VaM down. SEH cannot share a frame
// with C++ unwinding, so the guarded call is a plain function. A fault stops camera publication (mode reset).
int guardedPrepare(ID3D11Texture2D* src) {
    __try { return prepareCamera(src); } __except (EXCEPTION_EXECUTE_HANDLER) { ++faults; return -119; }
}
int guardedRun(const Frame* f, int flipRows) {
    __try { return runCamera(*f, flipRows); } __except (EXCEPTION_EXECUTE_HANDLER) { ++faults; return -120; }
}

void pollTimings() {
    for (auto& t : cam.timings) {
        if (!t.issued) continue;
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT dj{};
        if (cam.context->GetData(t.disjoint.Get(), &dj, sizeof(dj), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK) continue;
        UINT64 a = 0, b = 0, c = 0, m = 0;
        if (cam.context->GetData(t.t0.Get(), &a, sizeof(a), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK ||
            cam.context->GetData(t.t1.Get(), &b, sizeof(b), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK ||
            cam.context->GetData(t.t2.Get(), &c, sizeof(c), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK ||
            cam.context->GetData(t.tc.Get(), &m, sizeof(m), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK) continue;
        t.issued = false;
        if (dj.Disjoint || !dj.Frequency || b < a || c < b) continue;
        const double pass = (b - a) * 1e6 / dj.Frequency, pub = (c - b) * 1e6 / dj.Frequency;
        cam.passEma = cam.passEma ? cam.passEma * 0.95 + pass * 0.05 : pass;
        cam.publishEma = cam.publishEma ? cam.publishEma * 0.95 + pub * 0.05 : pub;
        if (m >= a && m <= b) {
            const double copy = (m - a) * 1e6 / dj.Frequency;
            cam.copyEma = cam.copyEma ? cam.copyEma * 0.95 + copy * 0.05 : copy;
            copyUs = static_cast<unsigned>(cam.copyEma);
        }
        passUs = static_cast<unsigned>(cam.passEma);
        publishUs = static_cast<unsigned>(cam.publishEma);
    }
}

// Returns the timing slot to fill this frame, or nullptr when all are still in flight.
Timing* beginTiming() {
    if (!cam.device) return nullptr;
    pollTimings();
    Timing& t = cam.timings[cam.timingNext];
    if (t.issued) return nullptr;
    if (!t.disjoint) {
        D3D11_QUERY_DESC d{D3D11_QUERY_TIMESTAMP_DISJOINT, 0}, ts{D3D11_QUERY_TIMESTAMP, 0};
        if (FAILED(cam.device->CreateQuery(&d, t.disjoint.GetAddressOf())) || FAILED(cam.device->CreateQuery(&ts, t.t0.GetAddressOf())) ||
            FAILED(cam.device->CreateQuery(&ts, t.t1.GetAddressOf())) || FAILED(cam.device->CreateQuery(&ts, t.t2.GetAddressOf())) ||
            FAILED(cam.device->CreateQuery(&ts, t.tc.GetAddressOf()))) {
            t = Timing{};
            return nullptr;
        }
    }
    cam.timingNext = (cam.timingNext + 1) % kTimings;
    cam.context->Begin(t.disjoint.Get());
    cam.context->End(t.t0.Get());
    return &t;
}

void sampleGrid(int id) {
    if (!cam.motionStage) return;
    if (samplePending && events - sampleFrame >= 2) {
        D3D11_MAPPED_SUBRESOURCE mm{}, dm{};
        if (cam.context->Map(cam.motionStage.Get(), 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &mm) == S_OK) {
            if (cam.context->Map(cam.depthStage.Get(), 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &dm) == S_OK) {
                std::lock_guard<std::mutex> guard(sampleLock);
                for (int y = 0; y < kGridY; ++y) {
                    auto* mrow = reinterpret_cast<const std::uint16_t*>(static_cast<const char*>(mm.pData) + y * mm.RowPitch);
                    auto* drow = reinterpret_cast<const float*>(static_cast<const char*>(dm.pData) + y * dm.RowPitch);
                    for (int x = 0; x < kGridX; ++x) {
                        sampleMotion[y][x][0] = half(mrow[2 * x]);
                        sampleMotion[y][x][1] = half(mrow[2 * x + 1]);
                        sampleDepth[y][x] = drow[x];
                    }
                }
                ++sampleSeq;
                sampleSlot = sampleSlotPending;
                samplePending = false;
                cam.context->Unmap(cam.depthStage.Get(), 0);
            }
            cam.context->Unmap(cam.motionStage.Get(), 0);
        }
    }
    const int request = sampleRequest.load();
    if (!samplePending && request != sampleHandled) {
        sampleHandled = request;
        const UINT eyeW = cam.width / 2;
        for (int y = 0; y < kGridY; ++y)
            for (int x = 0; x < kGridX; ++x) {
                const UINT eye = x / 8, ex = x % 8;
                const UINT px = eye * eyeW + (2 * ex + 1) * eyeW / 16, py = (2 * y + 1) * cam.height / (2 * kGridY);
                D3D11_BOX box{px, py, 0, px + 1, py + 1, 1};
                cam.context->CopySubresourceRegion(cam.motionStage.Get(), 0, x, y, 0, cam.motionOut.Get(), 0, &box);
                cam.context->CopySubresourceRegion(cam.depthStage.Get(), 0, x, y, 0, cam.depthOut.Get(), 0, &box);
            }
        samplePending = true;
        sampleFrame = events;
        sampleSlotPending = id;
    }
}

void count(int r, std::uint64_t publication) {
    lastResult = r;
    switch (r) {
        case OFXR_GUIDES_PUBLISHED: ++published; lastPublication = publication; break;
        case OFXR_GUIDES_NOT_READY: ++notReady; break;
        case OFXR_GUIDES_DISABLED: ++disabled; break;
        case OFXR_GUIDES_INVALID: ++invalid; break;
        default: ++failed; break;
    }
}

// A skipped or failed frame: counted, and the next publication resets OFXR's history.
void skip(int code) {
    ++invalid;
    lastResult = code;
    ++consecutiveFailures;
    needReset = true;
}

void __stdcall onEvent(int id) {
    eventThread = GetCurrentThreadId();
    if (id == kCameraBegin || id == kCameraEnd) {
        std::lock_guard<std::mutex> guard(lock);
        cameraTimingEvent(id);
        return;
    }
    if (id < 0) {
        std::lock_guard<std::mutex> guard(lock);
        if (id != retireIdFor(generation)) { ++staleRetires; return; }  // a newer registration owns the stream now
        if (auto retire = resolve<Retire>("OFXR_RetireD3D11GuideStreamV5")) retire(kStream);
        releaseRegistered();
        unityContext.Reset();
        cam = Camera{};
        for (auto& t : cameraTimings) t = CameraTiming{};
        cameraContext.Reset();
        cameraDevice.Reset();
        samplePending = false;
        needReset = true;
        return;
    }
    ++events;
    auto publish = resolve<Publish>("OFXR_PublishD3D11GuidesV5");
    // No consumer: without the OFXR layer, or while OFXR declines guides (-3, no generator asks for them, e.g. frame
    // generation off), the camera pass is skipped and only one frame in 30 (about 1 s) probes again. The next
    // publication after skipped frames resets OFXR's history.
    if (!publish) { ++notLoaded; lastResult = -100; needReset = true; return; }
    if (lastResult == OFXR_GUIDES_DISABLED && ++idleStreak % 30 != 0) { ++idle; needReset = true; return; }
    const Frame& f = ring[static_cast<unsigned>(id) % kRing];
    OFXR_D3D11GuidePublicationV5 p{};
    Timing* timing = nullptr;
    {
        std::lock_guard<std::mutex> guard(lock);
        if (mode == 1) {
            p = shape;
            p.motion_vectors = motion;
            p.depth = depth;
        } else if (mode == 2) {
            // The camera's depth buffer as bound right now (single-pass stereo: the double-wide one).
            ComPtr<ID3D11DepthStencilView> dsv;
            ComPtr<ID3D11Resource> bound;
            ComPtr<ID3D11Texture2D> source;
            if (!unityContext) { skip(-117); return; }
            unityContext->OMGetRenderTargets(0, nullptr, dsv.GetAddressOf());
            if (dsv) dsv->GetResource(bound.GetAddressOf());
            if (!bound || FAILED(bound.As(&source))) { skip(-118); return; }
            step = 1;
            const int prepared = guardedPrepare(source.Get());
            if (prepared) { skip(prepared); if (prepared == -119) stopCamera(prepared); return; }
            step = 2;
            timing = beginTiming();
            currentTiming = timing;
            if (const int ran = guardedRun(&f, flip)) {
                skip(ran);
                if (ran == -120) stopCamera(ran);   // access fault: stop; a Map failure (-121) only skips this frame
                if (timing) { cam.context->End(timing->t1.Get()); cam.context->End(timing->t2.Get()); cam.context->End(timing->disjoint.Get()); timing->issued = true; }
                return;
            }
            if (timing) cam.context->End(timing->t1.Get());
            step = 3;
            sampleGrid(id);
            step = 4;
            p.stream = kStream;
            p.motion_vectors = cam.motionOut.Get();
            p.depth = cam.depthOut.Get();
            p.output_width = p.motion_width = p.depth_width = cam.width;
            p.output_height = p.motion_height = p.depth_height = cam.height;
            p.depth_inverted = 1;
        } else { skip(-101); return; }
    }
    const bool resetHistory = needReset;
    const auto closeTiming = [&] {
        if (!timing) return;
        cam.context->End(timing->t2.Get());
        cam.context->End(timing->disjoint.Get());
        timing->issued = true;
    };
    p.frame_time_delta_ms = f.dt;
    p.camera_near = f.near_plane;
    p.camera_far = f.far_plane;
    p.reset = f.reset || resetHistory || (mode == 2 && cam.resized);
    std::uint64_t publication = 0;
    const int r = publish(&p, &publication);
    closeTiming();
    if (r == OFXR_GUIDES_PUBLISHED) {
        cam.resized = false;
        needReset = false;
        consecutiveFailures = 0;
        lastPublishMs = GetTickCount64();
    } else {
        ++consecutiveFailures;
        needReset = true;
    }
    count(r, publication);
}
}  // namespace

struct RxGuideStatus {
    long long events, published, notLoaded, notReady, disabled, invalid, failed;
    int lastResult, layerVersion;
    unsigned long long lastPublication;
    // OFXR's V5 intake counters (valid when intakeValid) and its guide registry statistics (valid when registryValid).
    int intakeValid, registryValid;
    unsigned long long intakeCalls, intakePublished, intakeFailed, intakeTransports;
    int intakeLastResult;
    unsigned intakeLastHresult;
    unsigned long long regPublished, regDepth, regInvalid, regSnapshotFailures, regResolveCalls, regMissing, regStale,
        regQueueMismatches, regMatched, regTemporal, regInvalidRejections, regUsed;
    unsigned regStatus;
    // Camera mode: the depth buffer as found, and the last D3D failure.
    unsigned sourceFormat, sourceSamples, sourceBind, sourceWidth, sourceHeight, lastHresult;
    int step, faults;
    unsigned passUs, publishUs;
    // Health: current mode (0 stopped), why it last stopped, failures since the last publication, milliseconds since
    // the last publication (-1 none yet), retire events ignored as stale, registration generation, injected fault.
    int mode, stopReason;
    long long consecutiveFailures, sinceLastPublishMs, staleRetires;
    int generation, inject;
    unsigned eventThread, registerThread;
    long long idle;  // frames skipped while OFXR had no consumer
    unsigned copyUs; // GPU time of the depth copy alone (part of passUs)
    // Depth SRV hook: installed, MSAA depth textures seen, given a shader binding, refused; the last one seen.
    int depthHookInstalled;
    long long depthSeen, depthHooked, depthHookRefused;
    unsigned lastDepthWidth, lastDepthHeight, lastDepthBind;
    unsigned cameraUs;  // VR camera GPU time from before forward opaque to after everything (our pass included)
};

extern "C" __declspec(dllexport) int __cdecl RxGuidesSetup(void* motionTexture, void* depthTexture, unsigned outputWidth,
    unsigned outputHeight, int depthInverted) {
    if (!motionTexture || !outputWidth || !outputHeight) return 0;
    auto* m = static_cast<ID3D11Texture2D*>(motionTexture);
    auto* d = static_cast<ID3D11Texture2D*>(depthTexture);
    D3D11_TEXTURE2D_DESC md{}, dd{};
    m->GetDesc(&md);
    if (d) d->GetDesc(&dd);
    std::lock_guard<std::mutex> guard(lock);
    releaseRegistered();
    m->AddRef();
    if (d) d->AddRef();
    motion = m;
    depth = d;
    shape = OFXR_D3D11GuidePublicationV5{};
    shape.stream = kStream;
    shape.output_width = outputWidth;
    shape.output_height = outputHeight;
    shape.motion_width = md.Width;
    shape.motion_height = md.Height;
    shape.depth_width = d ? dd.Width : 0;
    shape.depth_height = d ? dd.Height : 0;
    shape.depth_inverted = depthInverted;
    mode = 1;
    modeNow = 1;
    ++generation;
    needReset = true;
    return 1;
}

// deviceTexture: any texture of Unity's D3D11 device (GetNativeTexturePtr), to find its immediate context.
// flipRows: 1 when the swapchain image is Unity's texture upside down (the OpenComposite patch).
extern "C" __declspec(dllexport) int __cdecl RxGuidesCamera(void* deviceTexture, int flipRows) {
    if (!deviceTexture) return 0;
    ComPtr<ID3D11Resource> r;
    if (FAILED(static_cast<IUnknown*>(deviceTexture)->QueryInterface(IID_PPV_ARGS(r.GetAddressOf())))) return 0;
    ComPtr<ID3D11Device> device;
    r->GetDevice(device.GetAddressOf());
    if (!device) return 0;
    std::lock_guard<std::mutex> guard(lock);
    releaseRegistered();
    unityContext.Reset();
    device->GetImmediateContext(unityContext.GetAddressOf());
    registerThread = GetCurrentThreadId();
    flip = flipRows;
    mode = 2;
    modeNow = 2;
    stopReason = 0;
    ++generation;
    needReset = true;
    return 1;
}

// deviceTexture: any texture of Unity's D3D11 device. Installs the depth SRV hook once (main thread, before VR
// starts rendering). Returns 1 when installed (now or earlier), 0 otherwise.
// Size of the depth buffers the hook changes (the double-wide eye texture); updated when the eye size changes.
extern "C" __declspec(dllexport) void __cdecl RxGuidesSetDepthHookSize(int width, int height) {
    hookWidth = static_cast<unsigned>(width);
    hookHeight = static_cast<unsigned>(height);
}

extern "C" __declspec(dllexport) int __cdecl RxGuidesInstallDepthHook(void* deviceTexture) {
    if (originalCreateTexture2D) return 1;
    if (!deviceTexture) return 0;
    ComPtr<ID3D11Resource> r;
    if (FAILED(static_cast<IUnknown*>(deviceTexture)->QueryInterface(IID_PPV_ARGS(r.GetAddressOf())))) return 0;
    ComPtr<ID3D11Device> device;
    r->GetDevice(device.GetAddressOf());
    if (!device) return 0;
    void** vtable = *reinterpret_cast<void***>(device.Get());
    constexpr int kCreateTexture2D = 5;  // IUnknown (3), CreateBuffer, CreateTexture1D, CreateTexture2D
    DWORD old = 0;
    if (!VirtualProtect(&vtable[kCreateTexture2D], sizeof(void*), PAGE_EXECUTE_READWRITE, &old)) return 0;
    hookDevice = device.Get();   // Unity's device lives as long as the process; no reference kept
    originalCreateTexture2D = reinterpret_cast<CreateTexture2DFn>(vtable[kCreateTexture2D]);
    vtable[kCreateTexture2D] = reinterpret_cast<void*>(&hookedCreateTexture2D);
    VirtualProtect(&vtable[kCreateTexture2D], sizeof(void*), old, &old);
    FlushInstructionCache(GetCurrentProcess(), &vtable[kCreateTexture2D], sizeof(void*));
    return 1;
}

extern "C" __declspec(dllexport) void __cdecl RxGuidesFrame(int slot, float dtMs, float nearPlane, float farPlane, int reset,
    const float* reproj) {
    Frame& f = ring[static_cast<unsigned>(slot) % kRing];
    f.dt = dtMs; f.near_plane = nearPlane; f.far_plane = farPlane; f.reset = reset;
    if (reproj) std::memcpy(f.reproj, reproj, sizeof(f.reproj));
    else std::memset(f.reproj, 0, sizeof(f.reproj));
}

extern "C" __declspec(dllexport) void* __cdecl RxGuidesEvent() { return reinterpret_cast<void*>(&onEvent); }

// The retire event id for the current registration; issue it with GL.IssuePluginEvent right after deciding to stop.
extern "C" __declspec(dllexport) int __cdecl RxGuidesRetireId() {
    std::lock_guard<std::mutex> guard(lock);
    return retireIdFor(generation);
}

extern "C" __declspec(dllexport) void __cdecl RxGuidesSample() { ++sampleRequest; }

// motionOut: kGridY*kGridX*2 floats (x, y per point), depthOut: kGridY*kGridX floats; rows top to bottom in swapchain
// orientation, columns 0-7 left eye, 8-15 right eye. Returns the sample sequence (0 = none yet).
extern "C" __declspec(dllexport) int __cdecl RxGuidesSamples(float* motionOut, float* depthOut) {
    std::lock_guard<std::mutex> guard(sampleLock);
    if (motionOut) std::memcpy(motionOut, sampleMotion, sizeof(sampleMotion));
    if (depthOut) std::memcpy(depthOut, sampleDepth, sizeof(sampleDepth));
    return sampleSeq;
}

// Frame slot (the id RxGuidesFrame was given) of the last completed grid sample, -1 none.
extern "C" __declspec(dllexport) int __cdecl RxGuidesSampleSlot() {
    std::lock_guard<std::mutex> guard(sampleLock);
    return sampleSlot;
}

extern "C" __declspec(dllexport) int __cdecl RxGuidesStatus(RxGuideStatus* out) {
    if (!out) return 0;
    RxGuideStatus s{};
    s.events = events; s.published = published; s.notLoaded = notLoaded; s.notReady = notReady;
    s.disabled = disabled; s.invalid = invalid; s.failed = failed;
    s.lastResult = lastResult; s.lastPublication = lastPublication;
    s.sourceFormat = sourceFormat; s.sourceSamples = sourceSamples; s.sourceBind = sourceBind;
    s.sourceWidth = sourceWidth; s.sourceHeight = sourceHeight; s.lastHresult = lastHresult;
    s.step = step; s.faults = faults; s.passUs = passUs; s.publishUs = publishUs;
    s.mode = modeNow; s.stopReason = stopReason; s.consecutiveFailures = consecutiveFailures; s.staleRetires = staleRetires;
    const unsigned long long last = lastPublishMs;
    s.sinceLastPublishMs = last ? static_cast<long long>(GetTickCount64() - last) : -1;
    {
        std::lock_guard<std::mutex> guard(lock);
        s.generation = generation;
    }
    s.eventThread = eventThread; s.registerThread = registerThread; s.idle = idle; s.copyUs = copyUs;
    s.depthHookInstalled = originalCreateTexture2D ? 1 : 0; s.depthSeen = depthSeen; s.depthHooked = depthHooked;
    s.depthHookRefused = depthHookRefused; s.lastDepthWidth = lastDepthWidth; s.lastDepthHeight = lastDepthHeight; s.lastDepthBind = lastDepthBind;
    s.cameraUs = cameraUs;
    if (auto version = resolve<std::uint32_t (*)() noexcept>("OFXR_GetProviderApiVersionV5")) s.layerVersion = static_cast<int>(version());
    if (auto status = resolve<Status>("OFXR_GetD3D11GuideStatusV5")) {
        OFXR_D3D11GuideStatusV5 v{};
        if (status(&v)) {
            s.intakeValid = 1; s.intakeCalls = v.calls; s.intakePublished = v.published; s.intakeFailed = v.failed;
            s.intakeTransports = v.transports; s.intakeLastResult = v.last_result; s.intakeLastHresult = v.last_hresult;
        }
    }
    if (auto stats = resolve<Statistics>("OFXR_GetDlssGuideStatisticsV2")) {
        OFXR_DlssGuideStatisticsV2 v{};
        if (stats(&v)) {
            s.registryValid = 1;
            s.regPublished = v.published; s.regDepth = v.depth_publications; s.regInvalid = v.invalid_publications;
            s.regSnapshotFailures = v.snapshot_failures; s.regResolveCalls = v.resolve_calls;
            s.regMissing = v.resolve_missing_streams; s.regStale = v.resolve_stale_pairs;
            s.regQueueMismatches = v.resolve_queue_mismatches; s.regMatched = v.matched;
            s.regTemporal = v.temporal_rejections; s.regInvalidRejections = v.invalid_rejections; s.regUsed = v.used;
            s.regStatus = v.status;
        }
    }
    *out = s;
    return 1;
}
