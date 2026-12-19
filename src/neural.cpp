#include "neural.h"
#include "neural_bridge.h"
#include "common.h"
#include <d3d9on12.h>
#include <d3d11_4.h>
#include <d3d12.h>
#include <dxgi1_4.h>
#include <wrl/client.h>
#include <algorithm>
#include <cmath>
#include <cstring>
#include <filesystem>
#include <memory>
#include <mutex>
#include <string>

// DLSS 5 Neural Rendering, ported from DiRT2VR (src/photo_neural.cpp, src/live_neural.cpp). DiRT 1
// draws with Direct3D 9, so for these sessions the game runs on D3D9On12 (as in VR) and each
// processed frame goes:
//   D3D9 picture -StretchRect-> BGRA texture -unwrap, D3D12 copy-> shared texture
//   -> (D3D11, shared fence) the helper's keyed-mutex textures -> x64 helper -> back the same way.
namespace dirt1vr::neural {
namespace {
using Microsoft::WRL::ComPtr;

std::mutex settingsLock;
int EnvironmentNumber(const wchar_t* name, int fallback) {
    wchar_t value[16]{};
    const DWORD length = GetEnvironmentVariableW(name, value, 16);
    return length && length < 16 ? _wtoi(value) : fallback;
}
bridge::NeuralSettings settings = bridge::Clamped({
    EnvironmentNumber(L"DIRT1VR_NEURAL_STYLE", 1), EnvironmentNumber(L"DIRT1VR_NEURAL_PASSES", 1),
    EnvironmentNumber(L"DIRT1VR_NEURAL_STRENGTH", 100) / 100.f, EnvironmentNumber(L"DIRT1VR_NEURAL_TONE", 100) / 100.f,
    EnvironmentNumber(L"DIRT1VR_NEURAL_DETAIL", 100) / 100.f, EnvironmentNumber(L"DIRT1VR_NEURAL_MIX", 100) / 100.f,
    EnvironmentNumber(L"DIRT1VR_NEURAL_RESOLUTION", 100), EnvironmentNumber(L"DIRT1VR_NEURAL_FOVEATION", 0)});
// Photo Mode tolerates slow frames; live frames wait at most this long for the previous result.
constexpr DWORD kWaitMilliseconds = 250;

std::wstring Environment(const wchar_t* name) {
    wchar_t value[1024]{};
    const DWORD length = GetEnvironmentVariableW(name, value, DWORD(std::size(value)));
    return length && length < std::size(value) ? std::wstring(value) : std::wstring{};
}
bool IsFile(const std::filesystem::path& path) {
    const DWORD a = GetFileAttributesW(path.c_str());
    return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
}
struct Paths {
    std::wstring runtime, helper;
    bool valid{}, live{};
};
const Paths& Configuration() {
    static const Paths paths = [] {
        Paths p{Environment(L"DIRT1VR_NEURAL_RUNTIME"), Environment(L"DIRT1VR_NEURAL_HELPER")};
        if(p.runtime.empty() && p.helper.empty()) return p;
        p.valid = !GetConfig().vr && GetConfig().on12 && std::filesystem::path(p.runtime).is_absolute() &&
                  std::filesystem::path(p.helper).is_absolute() && IsFile(std::filesystem::path(p.runtime) / L"nvngx_dlssnr.dll") &&
                  IsFile(p.helper) && IsFile(std::filesystem::path(p.helper).parent_path() / L"nvngx.dll_dirt1vr.dll");
        p.live = p.valid && EnvironmentNumber(L"DIRT1VR_NEURAL_LIVE", 0) == 1;
        Log("neural rendering: configured=%d (%s) live=%d runtime=%ls helper=%ls", p.valid,
            GetConfig().vr ? "not in VR" : !GetConfig().on12 ? "needs D3D9On12" : "monitor", p.live, p.runtime.c_str(), p.helper.c_str());
        return p;
    }();
    return paths;
}

std::unique_ptr<DesktopBridge> helper;
DesktopBridge& Helper() {
    const Paths& paths = Configuration();
    if(!helper) {
        std::wstring arguments = L"\"" + paths.runtime + L"\"";
        if(GetConfig().logDir[0]) arguments += L" \"" + std::wstring(GetConfig().logDir) + L"\\neural-helper.log\"";
        helper = std::make_unique<DesktopBridge>(paths.helper, [](const char* message) { Log("neural rendering: %s", message); },
                                                 kWaitMilliseconds, L"--neural", arguments);
    }
    helper->Neural(Settings());
    return *helper;
}

// The D3D9On12 / D3D12 / D3D11 path for one picture size.
struct Gpu {
    bool failed{};
    ComPtr<IDirect3DDevice9On12> on12;
    ComPtr<ID3D12Device> d3d12;
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<ID3D12CommandAllocator> allocators[2];
    ComPtr<ID3D12GraphicsCommandList> list;
    ComPtr<ID3D12Fence> fence12;
    ComPtr<ID3D11Device5> d3d11;
    ComPtr<ID3D11DeviceContext4> context;
    ComPtr<ID3D11Fence> fence11;
    HANDLE event{};
    UINT64 value{};
    // Per size (the D3D9 ones go with a device reset).
    UINT width{}, height{};
    ComPtr<IDirect3DTexture9> image;
    ComPtr<IDirect3DSurface9> imageSurface, still;
    ComPtr<ID3D12Resource> shared12;
    ComPtr<ID3D11Texture2D> shared11;

    bool Fail(const char* step, HRESULT hr) {
        Log("neural rendering: %s failed (%08lx); the game's own picture from now on", step, hr);
        failed = true;
        return false;
    }
    void WaitIdle() {
        if(fence12 && value && fence12->GetCompletedValue() < value && SUCCEEDED(fence12->SetEventOnCompletion(value, event)))
            WaitForSingleObject(event, 2000);
    }

    bool Start(IDirect3DDevice9* device) {
        HRESULT hr = device->QueryInterface(IID_PPV_ARGS(&on12));
        if(FAILED(hr)) return Fail("D3D9On12 (the game's device)", hr);
        if(FAILED(hr = on12->GetD3D12Device(IID_PPV_ARGS(&d3d12)))) return Fail("D3D12 device", hr);
        D3D12_COMMAND_QUEUE_DESC queueDesc{};
        queueDesc.Type = D3D12_COMMAND_LIST_TYPE_DIRECT;
        if(FAILED(hr = d3d12->CreateCommandQueue(&queueDesc, IID_PPV_ARGS(&queue)))) return Fail("queue", hr);
        for(auto& allocator : allocators)
            if(FAILED(hr = d3d12->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&allocator)))) return Fail("allocator", hr);
        if(FAILED(hr = d3d12->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, allocators[0].Get(), nullptr, IID_PPV_ARGS(&list))) ||
           FAILED(hr = list->Close()))
            return Fail("command list", hr);
        if(FAILED(hr = d3d12->CreateFence(0, D3D12_FENCE_FLAG_SHARED, IID_PPV_ARGS(&fence12)))) return Fail("fence", hr);
        event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        ComPtr<IDXGIFactory4> factory;
        ComPtr<IDXGIAdapter1> adapter;
        if(FAILED(hr = CreateDXGIFactory1(IID_PPV_ARGS(&factory))) ||
           FAILED(hr = factory->EnumAdapterByLuid(d3d12->GetAdapterLuid(), IID_PPV_ARGS(&adapter))))
            return Fail("the game's adapter", hr);
        const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0};
        ComPtr<ID3D11Device> device11;
        ComPtr<ID3D11DeviceContext> context11;
        if(FAILED(hr = D3D11CreateDevice(adapter.Get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels, 2,
                                         D3D11_SDK_VERSION, &device11, nullptr, &context11)) ||
           FAILED(hr = device11.As(&d3d11)) || FAILED(hr = context11.As(&context)))
            return Fail("D3D11 device", hr);
        HANDLE handle{};
        if(FAILED(hr = d3d12->CreateSharedHandle(fence12.Get(), nullptr, GENERIC_ALL, nullptr, &handle))) return Fail("share fence", hr);
        hr = d3d11->OpenSharedFence(handle, IID_PPV_ARGS(&fence11));
        CloseHandle(handle);
        if(FAILED(hr)) return Fail("open shared fence", hr);
        Log("neural rendering: D3D9On12 -> D3D12 -> D3D11 path ready");
        return true;
    }

    void ReleaseSize() {
        WaitIdle();
        image.Reset();
        imageSurface.Reset();
        still.Reset();
        shared11.Reset();
        shared12.Reset();
        width = height = 0;
    }

    bool Size(IDirect3DDevice9* device, UINT w, UINT h) {
        if(w == width && h == height && image) return true;
        ReleaseSize();
        HRESULT hr = device->CreateTexture(w, h, 1, D3DUSAGE_RENDERTARGET, D3DFMT_A8R8G8B8, D3DPOOL_DEFAULT, &image, nullptr);
        if(FAILED(hr) || FAILED(hr = image->GetSurfaceLevel(0, &imageSurface))) return Fail("picture texture", hr);
        D3D12_HEAP_PROPERTIES heap{};
        heap.Type = D3D12_HEAP_TYPE_DEFAULT;
        D3D12_RESOURCE_DESC desc{};
        desc.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
        desc.Width = w;
        desc.Height = h;
        desc.DepthOrArraySize = 1;
        desc.MipLevels = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.SampleDesc.Count = 1;
        desc.Flags = D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET;
        if(FAILED(hr = d3d12->CreateCommittedResource(&heap, D3D12_HEAP_FLAG_SHARED, &desc, D3D12_RESOURCE_STATE_COMMON, nullptr,
                                                       IID_PPV_ARGS(&shared12))))
            return Fail("shared texture", hr);
        HANDLE handle{};
        if(FAILED(hr = d3d12->CreateSharedHandle(shared12.Get(), nullptr, GENERIC_ALL, nullptr, &handle))) return Fail("share texture", hr);
        hr = d3d11->OpenSharedResource1(handle, IID_PPV_ARGS(&shared11));
        CloseHandle(handle);
        if(FAILED(hr)) return Fail("open shared texture", hr);
        width = w;
        height = h;
        Log("neural rendering: pictures of %ux%u", w, h);
        return true;
    }

    // One copy on the D3D12 queue between the game's picture and the shared texture.
    bool Copy(ID3D12Resource* game, bool toShared, int slot) {
        HRESULT hr = allocators[slot]->Reset();
        if(SUCCEEDED(hr)) hr = list->Reset(allocators[slot].Get(), nullptr);
        if(FAILED(hr)) return Fail("record a copy", hr);
        ID3D12Resource* from = toShared ? game : shared12.Get();
        ID3D12Resource* to = toShared ? shared12.Get() : game;
        D3D12_RESOURCE_BARRIER barriers[2]{};
        barriers[0].Transition = {from, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, D3D12_RESOURCE_STATE_COMMON, D3D12_RESOURCE_STATE_COPY_SOURCE};
        barriers[1].Transition = {to, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, D3D12_RESOURCE_STATE_COMMON, D3D12_RESOURCE_STATE_COPY_DEST};
        list->ResourceBarrier(2, barriers);
        D3D12_TEXTURE_COPY_LOCATION destination{to, D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX, {}};
        D3D12_TEXTURE_COPY_LOCATION source{from, D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX, {}};
        const D3D12_BOX box{0, 0, 0, width, height, 1};
        list->CopyTextureRegion(&destination, 0, 0, 0, &source, &box);
        for(auto& barrier : barriers) std::swap(barrier.Transition.StateBefore, barrier.Transition.StateAfter);
        list->ResourceBarrier(2, barriers);
        if(FAILED(hr = list->Close())) return Fail("close a copy", hr);
        ID3D12CommandList* lists[] = {list.Get()};
        queue->ExecuteCommandLists(1, lists);
        return SUCCEEDED(hr = queue->Signal(fence12.Get(), ++value)) || Fail("signal", hr);
    }

    // The surface's picture through the helper; true when it was replaced by a result.
    bool Process(IDirect3DDevice9* device, IDirect3DSurface9* surface, bool pipelined) {
        if(failed) return false;
        if(!on12 && !Start(device)) return false;
        D3DSURFACE_DESC desc{};
        if(FAILED(surface->GetDesc(&desc)) || !Size(device, desc.Width, desc.Height)) return false;
        WaitIdle(); // the allocators are reused every frame
        HRESULT hr = device->StretchRect(surface, nullptr, imageSurface.Get(), nullptr, D3DTEXF_NONE);
        if(FAILED(hr)) return Fail("read the picture", hr);
        ComPtr<ID3D12Resource> game;
        if(FAILED(hr = on12->UnwrapUnderlyingResource(image.Get(), queue.Get(), IID_PPV_ARGS(&game)))) return Fail("unwrap the picture", hr);
        bool ok = Copy(game.Get(), true, 0);
        bool replaced = false;
        if(ok) {
            context->Wait(fence11.Get(), value);
            DesktopBridge& bridge = Helper();
            replaced = pipelined ? bridge.TransferPipelined(shared11.Get()) : bridge.Transfer(shared11.Get());
            context->Signal(fence11.Get(), ++value);
            context->Flush();
            queue->Wait(fence12.Get(), value);
            if(replaced) ok = Copy(game.Get(), false, 1);
        }
        ID3D12Fence* fences[] = {fence12.Get()};
        UINT64 done = value;
        on12->ReturnUnderlyingResource(image.Get(), 1, &done, fences);
        if(!ok || !replaced) return false;
        if(FAILED(hr = device->StretchRect(imageSurface.Get(), nullptr, surface, nullptr, D3DTEXF_NONE))) return Fail("write the picture", hr);
        return true;
    }
};
Gpu gpu;

// The last processed Photo Mode picture and what it was made from.
uint64_t stillKey{}, lastKey{};
bridge::NeuralSettings stillSettings{};
bool stillValid{}, stillSettled{};
bool Same(const bridge::NeuralSettings& a, const bridge::NeuralSettings& b) { return !std::memcmp(&a, &b, sizeof a); }

ULONGLONG lastLive = 0;
uint64_t liveFrames = 0, liveApplied = 0;
} // namespace

void Install() noexcept { Configuration(); }
bool Configured() noexcept { return Configuration().valid; }
bool LiveRequested() noexcept { return Configuration().live; }

bridge::NeuralSettings Settings() noexcept {
    std::lock_guard guard(settingsLock);
    return settings;
}

void SetSettings(const bridge::NeuralSettings& value) noexcept {
    std::lock_guard guard(settingsLock);
    settings = bridge::Clamped(value);
    Log("neural rendering: style=%d passes=%d strength=%.2f tone=%.2f detail=%.2f mix=%.2f resolution=%d foveation=%d", settings.style,
        settings.passes, settings.intensity, settings.tone, settings.structure, settings.mix, settings.resolution, settings.foveation);
}

void Describe(Option option, const wchar_t*& label, wchar_t (&value)[32], bool& dim) noexcept {
    const bridge::NeuralSettings s = Settings();
    const bool foveated = s.foveation > 0 && s.resolution < 100;
    dim = false;
    switch(option) {
    case Option::Style: label = L"Style"; wcscpy_s(value, s.style == 2 ? L"Cinematic" : s.style == 0 ? L"Standard" : L"Natural"); break;
    case Option::Strength: label = L"Strength"; swprintf_s(value, L"%.0f%%", s.intensity * 100); break;
    case Option::Tone: label = L"Local tone"; swprintf_s(value, L"%.0f%%", s.tone * 100); break;
    case Option::Detail: label = L"Local detail"; swprintf_s(value, L"%.0f%%", s.structure * 100); break;
    case Option::Passes: label = L"Passes"; swprintf_s(value, L"%d", s.passes); break;
    case Option::Mix: label = L"Mix with original"; swprintf_s(value, L"%.0f%%", s.mix * 100); break;
    case Option::Resolution: label = foveated ? L"Edge resolution" : L"Resolution"; swprintf_s(value, L"%d%%", s.resolution); break;
    case Option::Foveation:
        label = L"Foveated centre";
        if(s.foveation) swprintf_s(value, L"%d%%", s.foveation);
        else wcscpy_s(value, L"Off");
        dim = s.resolution >= 100; // only matters when the rest of the picture is reduced
        break;
    default: label = L""; value[0] = 0; break;
    }
}

void Adjust(Option option, int direction) noexcept {
    bridge::NeuralSettings s = Settings();
    const auto step = [&](float& v, float low, float high) { v = std::clamp(std::round((v + .1f * direction) * 10) / 10, low, high); };
    switch(option) {
    case Option::Style: {
        constexpr int order[]{1, 0, 2}; // Natural, Standard, Cinematic
        int at = 0;
        for(int i = 0; i < 3; ++i)
            if(order[i] == s.style) at = i;
        s.style = order[(at + direction + 3) % 3];
        break;
    }
    case Option::Strength: step(s.intensity, 0, 2); break;
    case Option::Tone: step(s.tone, 0, 2); break;
    case Option::Detail: step(s.structure, 0, 2); break;
    case Option::Passes: s.passes = std::clamp(s.passes + direction, 1, 3); break;
    case Option::Mix: step(s.mix, 0, 1); break;
    case Option::Resolution: s.resolution = std::clamp(s.resolution + 10 * direction, 50, 100); break;
    case Option::Foveation:
        s.foveation = s.foveation == 0 ? (direction > 0 ? 30 : 0) : s.foveation == 30 && direction < 0 ? 0 : std::clamp(s.foveation + 10 * direction, 30, 80);
        break;
    default: break;
    }
    SetSettings(s);
}

State ApplyStill(IDirect3DDevice9* device, uint64_t sceneKey) noexcept {
    if(!Configured()) return State::Failed;
    if(gpu.failed || (helper && helper->Disabled())) return State::Failed;
    IDirect3DSurface9* back{};
    if(!device || FAILED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back))) return State::Failed;
    const bridge::NeuralSettings now = Settings();
    // The picture shown can be one camera step behind the key, so only a result made after the
    // camera had already stopped for a frame is reused.
    const bool settled = sceneKey == lastKey;
    lastKey = sceneKey;
    State state = State::Starting;
    D3DSURFACE_DESC desc{};
    back->GetDesc(&desc);
    if(stillValid && stillSettled && settled && stillKey == sceneKey && Same(stillSettings, now) && gpu.still && desc.Width == gpu.width &&
       desc.Height == gpu.height && SUCCEEDED(device->StretchRect(gpu.still.Get(), nullptr, back, nullptr, D3DTEXF_NONE))) {
        state = State::On; // an unchanged view: the same picture again
    } else if(gpu.Process(device, back, false)) {
        if(!gpu.still) device->CreateRenderTarget(gpu.width, gpu.height, D3DFMT_A8R8G8B8, D3DMULTISAMPLE_NONE, 0, FALSE, &gpu.still, nullptr);
        stillValid = gpu.still && SUCCEEDED(device->StretchRect(gpu.imageSurface.Get(), nullptr, gpu.still.Get(), nullptr, D3DTEXF_NONE));
        stillKey = sceneKey;
        stillSettings = now;
        stillSettled = settled;
        state = State::On;
    } else if(gpu.failed || (helper && helper->Disabled())) {
        state = State::Failed;
    } else if(helper && helper->Completed()) {
        state = State::On;
    }
    back->Release();
    return state;
}

void ForgetStill() noexcept { stillValid = false; }

bool ApplyLive(IDirect3DDevice9* device) noexcept {
    if(!LiveRequested() || !device || gpu.failed || (helper && helper->Disabled())) return false;
    IDirect3DSurface9* target{};
    if(FAILED(device->GetRenderTarget(0, &target)) || !target) return false;
    D3DSURFACE_DESC desc{};
    target->GetDesc(&desc);
    static bool told = false;
    if(!told) {
        told = true;
        Log("neural rendering: while driving, the scene before the race HUD (%ux%u, format %d)", desc.Width, desc.Height, int(desc.Format));
    }
    bool applied = false;
    if(desc.Format == D3DFMT_X8R8G8B8 || desc.Format == D3DFMT_A8R8G8B8) applied = gpu.Process(device, target, true);
    target->Release();
    ++liveFrames;
    if(applied) {
        ++liveApplied;
        lastLive = GetTickCount64();
    }
    if(liveFrames % 600 == 0) Log("neural rendering: while driving, %llu frames, %llu processed", liveFrames, liveApplied);
    return applied;
}

State LiveState() noexcept {
    if(!LiveRequested()) return State::Off;
    if(gpu.failed || (helper && helper->Disabled())) return State::Failed;
    return GetTickCount64() - lastLive < 1500 ? State::On : State::Starting;
}

void OnReset() noexcept {
    stillValid = false;
    gpu.ReleaseSize();
}

} // namespace dirt1vr::neural
