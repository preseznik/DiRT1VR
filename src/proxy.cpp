#include "common.h"
#include "vr_screen.h"
#include "stereo.h"
#include "scene_probe.h"
#include <MinHook.h>
#include <d3d9on12.h>
#include <filesystem>
#include <mutex>

// DiRT1VR d3d9.dll proxy. Every export of the 32-bit system d3d9.dll is forwarded; only
// Direct3DCreate9 is intercepted. Without DIRT1VR_ACTIVE=1 that call goes straight to Windows.
// The structure follows rFactor1VR's proxy (src/proxy.cpp there).

namespace dirt1vr::direct_start { bool Requested() noexcept; void Install() noexcept; }
#ifdef DIRT1VR_TEST_HOOKS
namespace dirt1vr::test_pad { void Install() noexcept; }
namespace dirt1vr::fe_watch { void Install() noexcept; }
#endif

namespace dirt1vr::window_pause { void Install() noexcept; }
namespace dirt1vr::eye_resolution { void Install() noexcept; }
namespace dirt1vr::input { bool Install() noexcept; bool InstallPad() noexcept; }
namespace dirt1vr::cockpit_start { void Install() noexcept; }
namespace dirt1vr::crash_watch { void Install() noexcept; }
namespace dirt1vr::startup_movies { void Install() noexcept; }
namespace dirt1vr::osd_parts { void Install() noexcept; }
namespace dirt1vr::post_blur { void Install() noexcept; }
namespace dirt1vr::pause_photo { void Install() noexcept; }
namespace dirt1vr::pad_rumble { void Install() noexcept; }
namespace dirt1vr::photo { void Install() noexcept; bool Requested() noexcept; bool Hooks() noexcept; }
namespace dirt1vr::ffb_scale { void Install() noexcept; }
namespace dirt1vr::gearbox { void Install() noexcept; }
namespace dirt1vr::background_play { void Install() noexcept; }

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
    using namespace dirt1vr;
    if(GetConfig().vr) vr::Shutdown();
    Log("DiRT quits (exit code %u)", code);
    LogFlush();
    // On the monitor with D3D9On12 (DLSS 5) the modules' teardown at exit could wait on the GPU like
    // the shutdown below: the game's work is done and saved by now, so the process ends here.
    if(!GetConfig().vr) TerminateProcess(GetCurrentProcess(), code);
    realExitProcess(code);
}

// Monitor sessions on D3D9On12 (DLSS 5): DiRT's own shutdown never finished there. Its main thread
// released a texture while the render thread was parked, and D3D9On12 waited for the GPU forever.
// When the game starts to shut down (App::Shutdown at 0x4047D0, after the main loop has ended and
// everything worth keeping has been saved), a watchdog ends the process if it is still running 5 s later.
using AppShutdownFn = void(__fastcall*)(void*, void*);
static AppShutdownFn realAppShutdown{};
static void __fastcall HookAppShutdown(void* self, void* edx) {
    dirt1vr::Log("DiRT shuts down; it is ended in 5 s if it is still running then (D3D9On12 on the monitor)");
    dirt1vr::LogFlush();
    if(HANDLE thread = CreateThread(nullptr, 0, [](void*) -> DWORD {
           Sleep(5000);
           dirt1vr::Log("DiRT did not finish shutting down in 5 s: ending it");
           dirt1vr::LogFlush();
           TerminateProcess(GetCurrentProcess(), 0);
           return 0;
       }, nullptr, 0, nullptr))
        CloseHandle(thread);
    realAppShutdown(self, edx);
}

// Logs the first access violations (first chance: the game may handle some itself) with the
// registers and the stack's likely return addresses into DiRT.exe, so a crash can be traced
// without a debugger. It never handles the exception.
static LONG CALLBACK LogAccessViolation(EXCEPTION_POINTERS* info) {
    static volatile LONG logged = 0;
    const EXCEPTION_RECORD* record = info->ExceptionRecord;
    if(record->ExceptionCode != EXCEPTION_ACCESS_VIOLATION || InterlockedIncrement(&logged) > 4) return EXCEPTION_CONTINUE_SEARCH;
    const CONTEXT* c = info->ContextRecord;
    const auto& host = dirt1vr::GetHost();
    dirt1vr::Log("access violation at %08lx (%s %08x): eax %08lx ebx %08lx ecx %08lx edx %08lx esi %08lx edi %08lx ebp %08lx esp %08lx",
                 c->Eip, record->ExceptionInformation[0] ? "writing" : "reading", unsigned(record->ExceptionInformation[1]), c->Eax,
                 c->Ebx, c->Ecx, c->Edx, c->Esi, c->Edi, c->Ebp, c->Esp);
    char text[1024]{};
    int used = 0, found = 0;
    __try {
        auto stack = reinterpret_cast<const uintptr_t*>(c->Esp);
        for(int i = 0; i < 1024 && found < 24; ++i) {
            const uintptr_t value = stack[i];
            if(value >= host.textBegin && value < host.textEnd) {
                used += sprintf_s(text + used, sizeof text - used, " +%X:%08x", unsigned(i * 4), unsigned(value));
                ++found;
            }
        }
    } __except(EXCEPTION_EXECUTE_HANDLER) {
    }
    dirt1vr::Log("  stack code addresses:%s", text);
    dirt1vr::LogFlush();
    return EXCEPTION_CONTINUE_SEARCH;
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
    {
        const auto base = reinterpret_cast<const BYTE*>(host.imageBase);
        const auto nt = reinterpret_cast<const IMAGE_NT_HEADERS32*>(base + reinterpret_cast<const IMAGE_DOS_HEADER*>(base)->e_lfanew);
        MEMORYSTATUSEX memory{sizeof memory};
        GlobalMemoryStatusEx(&memory);
        Log("address space: %s, %llu MB for the game", (nt->FileHeader.Characteristics & IMAGE_FILE_LARGE_ADDRESS_AWARE) ? "large address aware" : "2 GB",
            memory.ullTotalVirtual >> 20);
    }
    Log("config vr=%d on12=%d eye %u%% recenter key %02x mods %u screen %.2f m ahead, %.2f m wide, log=%ls", config.vr,
        config.on12, config.eyePercent, config.recenterKey, config.recenterMods, config.screenDistance, config.screenWidth,
        config.logDir);
    AddVectoredExceptionHandler(0, &LogAccessViolation);
    const MH_STATUS status = MH_Initialize();
    if(status != MH_OK && status != MH_ERROR_ALREADY_INITIALIZED) Log("MinHook init failed: %d", status);
    if(host.isGame) crash_watch::Install();
    if(config.vr || config.on12) {
        void* target = reinterpret_cast<void*>(GetProcAddress(GetModuleHandleW(L"kernel32.dll"), "ExitProcess"));
        MH_STATUS hook = MH_CreateHook(target, reinterpret_cast<void*>(&HookExitProcess), reinterpret_cast<void**>(&realExitProcess));
        if(hook == MH_OK) hook = MH_EnableHook(target);
        Log("ExitProcess hook for the %s shutdown: %s", config.vr ? "VR" : "D3D9On12", MH_StatusToString(hook));
    }
    if(!host.isGame) {
        Log("not DiRT.exe: observing D3D9 only");
        return;
    }
    if(!host.supported) {
        Log("DiRT.exe build not recognised: no game hooks (the virtual screen still works)");
    }
    if(host.supported && config.on12 && !config.vr) {
        void* shutdown = reinterpret_cast<void*>(0x4047D0);
        MH_STATUS hook = MH_CreateHook(shutdown, reinterpret_cast<void*>(&HookAppShutdown), reinterpret_cast<void**>(&realAppShutdown));
        if(hook == MH_OK) hook = MH_EnableHook(shutdown);
        Log("shutdown watch (D3D9On12 on the monitor): %s", MH_StatusToString(hook));
    }
#ifdef DIRT1VR_TEST_HOOKS
    test_pad::Install();
    fe_watch::Install();
#endif
    photo::Install(); // before the input hooks and stereo, which ask whether it is on
    if(GetConfig().vr || direct_start::Requested() || photo::Hooks()) input::Install(); // the settings panel's keys stay away from the game; the direct start's go to it
    if(GetConfig().vr || photo::Hooks()) input::InstallPad(); // and its controller buttons
    probe::Install();
    window_pause::Install();
    cockpit_start::Install();
    startup_movies::Install();
    direct_start::Install();
    osd_parts::Install();
    post_blur::Install();
    pause_photo::Install(); // after photo::Install
    pad_rumble::Install();
    ffb_scale::Install();
    gearbox::Install();
    background_play::Install();
    eye_resolution::Install();
    stereo::Install();
    LogFlush();
}

#ifdef DIRT1VR_TEST_HOOKS
// Test only: DIRT1VR_APITRACE=<apitrace's 32-bit wrappers\d3d9.dll> puts apitrace between the game
// and the device (TRACE_FILE names the trace). apitrace's Direct3DCreate9 calls Windows'
// Direct3DCreate9, which is hooked for that one call to hand it the D3D9On12 object made above,
// so the game's calls are traced and the mod's VR work below them goes on as usual.
static IDirect3D9* traceInner{};
using Create9Fn = IDirect3D9*(WINAPI*)(UINT);
static Create9Fn realCreate9ForTrace{};
static IDirect3D9* WINAPI HookCreate9ForTrace(UINT sdkVersion) {
    if(IDirect3D9* inner = std::exchange(traceInner, nullptr)) return inner;
    return realCreate9ForTrace(sdkVersion);
}
static IDirect3D9* TraceWrap(IDirect3D9* d3d, UINT sdkVersion) {
    wchar_t path[MAX_PATH]{};
    if(!d3d || !GetEnvironmentVariableW(L"DIRT1VR_APITRACE", path, MAX_PATH)) return d3d;
    const HMODULE wrapper = LoadLibraryW(path);
    const auto wrapperCreate = wrapper ? reinterpret_cast<Create9Fn>(GetProcAddress(wrapper, "Direct3DCreate9")) : nullptr;
    void* target = reinterpret_cast<void*>(RealProc("Direct3DCreate9"));
    MH_Initialize();
    static const bool hooked = MH_CreateHook(target, reinterpret_cast<void*>(&HookCreate9ForTrace), reinterpret_cast<void**>(&realCreate9ForTrace)) == MH_OK;
    if(!wrapperCreate || !hooked || MH_EnableHook(target) != MH_OK) {
        dirt1vr::Log("apitrace: could not load or hook (%p); not traced", static_cast<void*>(wrapper));
        return d3d;
    }
    traceInner = d3d;
    IDirect3D9* traced = wrapperCreate(sdkVersion);
    MH_DisableHook(target);
    if(!traced || traceInner) { // not taken: keep the untraced object
        traceInner = nullptr;
        dirt1vr::Log("apitrace: the wrapper did not take the device; not traced");
        return d3d;
    }
    dirt1vr::Log("apitrace: tracing the game's D3D9 calls (%p over %p)", static_cast<void*>(traced), static_cast<void*>(d3d));
    return traced;
}
#endif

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
    d3d = ObserveDirect3D(d3d, config.on12);
#ifdef DIRT1VR_TEST_HOOKS
    d3d = TraceWrap(d3d, sdkVersion);
#endif
    return d3d;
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
