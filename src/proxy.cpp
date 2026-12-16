#include "common.h"
#include "vr_screen.h"
#include "stereo.h"
#include <MinHook.h>
#include <d3d9on12.h>
#include <filesystem>
#include <mutex>

// DiRT1VR d3d9.dll proxy. Every export of the 32-bit system d3d9.dll is forwarded; only
// Direct3DCreate9 is intercepted. Without DIRT1VR_ACTIVE=1 that call goes straight to Windows.
// The structure follows rFactor1VR's proxy (src/proxy.cpp there).

static HMODULE RealModule() {
    // Resolved by absolute path only, never from the game folder, outside the loader lock.
    static HMODULE real = [] {
        wchar_t system[MAX_PATH]{};
        const UINT length = GetSystemDirectoryW(system, MAX_PATH);
        if(!length || length >= MAX_PATH) return HMODULE{};
        return LoadLibraryExW((std::filesystem::path(system) / L"d3d9.dll").c_str(), nullptr,
                              LOAD_LIBRARY_SEARCH_SYSTEM32);
    }();
    return real;
}

static FARPROC RealProc(const char* name) {
    const HMODULE real = RealModule();
    FARPROC proc = real ? GetProcAddress(real, name) : nullptr;
    if(!proc) __fastfail(FAST_FAIL_FATAL_APP_EXIT);
    return proc;
}

static FARPROC RealOrdinal(unsigned short ordinal) {
    const HMODULE real = RealModule();
    FARPROC proc = real ? GetProcAddress(real, MAKEINTRESOURCEA(ordinal)) : nullptr;
    if(!proc) __fastfail(FAST_FAIL_FATAL_APP_EXIT);
    return proc;
}

using ExitProcessFn = void(WINAPI*)(UINT);
static ExitProcessFn realExitProcess{};
static void WINAPI HookExitProcess(UINT code) {
    dirt1vr::vr::Shutdown();
    dirt1vr::LogFlush();
    realExitProcess(code);
}

// Runs once, on the game's thread, at its first Direct3DCreate9 call.
static void OnGameCodeReady() {
    using namespace dirt1vr;
    const Config& config = GetConfig();
    const Host& host = GetHost();
    Log("DiRT1VR renderer (d3d9.dll), built " __DATE__ " " __TIME__);
    Log("host %ls game=%d supported=%d (%s) sha256=%s image %08x-%08x text %08x-%08x", host.path, host.isGame,
        host.supported, host.supported ? build::kKnownBuilds[host.build].name : "unknown build", host.sha256,
        unsigned(host.imageBase), unsigned(host.imageEnd), unsigned(host.textBegin), unsigned(host.textEnd));
    Log("config vr=%d on12=%d eye %u%% recenter key %02x mods %u screen %.2f m ahead, %.2f m wide, log=%ls", config.vr,
        config.on12, config.eyePercent, config.recenterKey, config.recenterMods, config.screenDistance, config.screenWidth,
        config.logDir);
    const MH_STATUS status = MH_Initialize();
    if(status != MH_OK && status != MH_ERROR_ALREADY_INITIALIZED) Log("MinHook init failed: %d", status);
    if(config.vr) {
        void* target = reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"kernel32.dll"), "ExitProcess"));
        MH_STATUS hook = MH_CreateHook(target, reinterpret_cast<void*>(&HookExitProcess), reinterpret_cast<void**>(&realExitProcess));
        if(hook == MH_OK) hook = MH_EnableHook(target);
        Log("ExitProcess hook for the VR shutdown: %s", MH_StatusToString(hook));
    }
    if(!host.isGame) {
        Log("not DiRT.exe: observing D3D9 only");
        return;
    }
    if(!host.supported) {
        Log("DiRT.exe build not recognised: no game hooks (the virtual screen still works)");
    }
    stereo::Install();
    LogFlush();
}

extern "C" IDirect3D9* WINAPI ProxyDirect3DCreate9(UINT sdkVersion) {
    using namespace dirt1vr;
    using Create9 = IDirect3D9*(WINAPI*)(UINT);
    const Config& config = GetConfig();
    if(!config.active) return reinterpret_cast<Create9>(RealProc("Direct3DCreate9"))(sdkVersion);
    static std::once_flag once;
    std::call_once(once, OnGameCodeReady);
    IDirect3D9* d3d = nullptr;
    if(config.on12) {
        // D3D9On12. With DIRT1VR_VR it runs on the D3D12 device and queue of the VR module, so the
        // game's surfaces can be unwrapped as D3D12 resources on that device.
        D3D9ON12_ARGS args{};
        args.Enable9On12 = TRUE;
        IUnknown* device12 = nullptr;
        IUnknown* queue12 = nullptr;
        if(config.vr && vr::Prepare(&device12, &queue12)) {
            args.pD3D12Device = device12;
            args.ppD3D12Queues[0] = queue12;
            args.NumQueues = 1;
        }
        const auto create = reinterpret_cast<PFN_Direct3DCreate9On12>(GetProcAddress(RealModule(), "Direct3DCreate9On12"));
        if(create) d3d = create(sdkVersion, &args, 1);
        Log("Direct3DCreate9On12(sdk %u, %s device) -> %p", sdkVersion, device12 ? "VR" : "own", static_cast<void*>(d3d));
        if(device12) device12->Release(); // D3D9On12 and the VR module keep their own references
        if(queue12) queue12->Release();
        if(!d3d) Log("D3D9On12 unavailable; falling back to the normal D3D9 runtime");
    }
    if(!d3d) {
        d3d = reinterpret_cast<Create9>(RealProc("Direct3DCreate9"))(sdkVersion);
        Log("Direct3DCreate9(sdk %u) -> %p", sdkVersion, static_cast<void*>(d3d));
    }
    return ObserveDirect3D(d3d, config.on12);
}

extern "C" BOOL __cdecl DIRT1VRGetStatus(DIRT1VRStatus* status, UINT size) {
    if(!status || size != sizeof(DIRT1VRStatus)) return FALSE;
    const auto& c = dirt1vr::GetCounters();
    *status = {};
    status->active = dirt1vr::GetConfig().active;
    status->supportedHost = status->active && dirt1vr::GetHost().supported;
    status->on12 = static_cast<uint32_t>(c.on12Active);
    status->direct3dCreates = static_cast<uint32_t>(c.direct3dCreates);
    status->deviceCreates = static_cast<uint32_t>(c.deviceCreates);
    status->presents = static_cast<uint32_t>(c.presents);
    status->resets = static_cast<uint32_t>(c.resets);
    return TRUE;
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if(reason == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(instance);
    return TRUE;
}

#include "forwarders.inc"
