#include "scene_probe.h"
#include "photo_mode.h"
#include <MinHook.h>
#include <intrin.h>
#include <cstring>
#include <iterator>
#include <mutex>

// Static analysis (DiRT.exe 1.2, Codemasters Neon), confirmed or refuted by this probe:
//   View::Draw              0x44AEB0  thiscall(view, a, b, c), ret 0xC; vtable slot +8. The main
//                                     view's vtable is 0xAAA418, the rear-view mirror's 0xAAA298.
//                                     Sets the FOV (0x44A4E0), then calls RenderWithCamera with
//                                     camera = [[view+0x24]+0x54], then shadows (0x4205C0) or
//                                     0x44AAC0 + 0x44A380.
//   View::RenderWithCamera  0x44A290  thiscall(view, camera, b, c), ret 0xC: renderer [view+0x28]
//                                     target [view+0x68], begin camera, nodes, view vtable +0x14
//                                     (0x4289C0: culling and the pass nodes), end camera.
//   Camera::UpdateViewMatrices 0x424680 thiscall(camera): view +0x150 = inverse(world +0x80),
//                                     view-projection +0x190 = view x projection (+0x110).
//   Camera::UpdateProjection   0x9CE230 thiscall(camera): projection +0x110 from fov/aspect/near/far.
namespace dirt1vr::probe {
namespace {

constexpr build::Site kDraw[build::Count] = {{0x44AEB0, "55 56 8b f1 33 c0 39 46 70 57 0f 84"}};
constexpr build::Site kRenderWithCamera[build::Count] = {{0x44A290, "56 8b f1 80 7e 4c 00 74 76 8b 46 68"}};
constexpr build::Site kUpdateView[build::Count] = {{0x424680, "55 8b ec 83 e4 f0 b8 01 00 00 00 83"}};
constexpr build::Site kUpdateProjection[build::Count] = {{0x9CE230, "55 8b ec 83 e4 f0 83 ec 6c 56 8b f1"}};
constexpr uintptr_t kMainViewVtable = 0xAAA418;
constexpr uintptr_t kCameraVtable = 0xB11950;

using ThisCall3 = uint32_t(__fastcall*)(void* self, void* edx, uint32_t a, uint32_t b, uint32_t c);
using ThisCall0 = uint32_t(__fastcall*)(void* self, void* edx);
ThisCall3 realDraw{}, realRender{};
ThisCall0 realUpdateView{}, realUpdateProjection{};
bool installed = false;

enum Fn { kFnDraw, kFnRender, kFnUpdateView, kFnUpdateProjection, kFnCount };
const char* const kFnNames[kFnCount] = {"View::Draw", "View::RenderWithCamera", "Camera::UpdateViewMatrices",
                                        "Camera::UpdateProjection"};

// One distinct call: function, object class, call site, thread, and whether it ran inside the main
// view's RenderWithCamera.
struct CallSite {
    int fn;
    uintptr_t vtable;
    uintptr_t from;
    DWORD thread;
    bool insideMain;
    unsigned total, window;
};
std::mutex lock;
CallSite sites[96];
unsigned siteCount = 0;
unsigned frames = 0, windowFrames = 0;
DWORD presentThread = 0;

thread_local int mainDepth = 0;     // inside the main view's RenderWithCamera
thread_local int mainDrawDepth = 0; // inside the main view's Draw, recording render targets
unsigned mainDraws = 0, mainRenders = 0, cameraChanges = 0;
bool recordTargets = false;
unsigned targetSets = 0;

uintptr_t VtableOf(const void* object) {
    __try {
        return object ? *static_cast<const uintptr_t*>(object) : 0;
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return 1;
    }
}

void Record(int fn, const void* self, void* from, uint32_t a = 0, uint32_t b = 0, uint32_t c = 0) {
    const uintptr_t vtable = VtableOf(self);
    const DWORD thread = GetCurrentThreadId();
    const bool inside = mainDepth > 0;
    std::lock_guard guard(lock);
    for(unsigned i = 0; i < siteCount; ++i) {
        CallSite& s = sites[i];
        if(s.fn == fn && s.vtable == vtable && s.from == uintptr_t(from) && s.thread == thread && s.insideMain == inside) {
            ++s.total;
            ++s.window;
            return;
        }
    }
    if(siteCount == std::size(sites)) return;
    sites[siteCount++] = {fn, vtable, uintptr_t(from), thread, inside, 1, 1};
    Log("probe: new call %s this %p (vtable %08x) from %08x thread %lu%s, args %08x %08x %08x (frame %u, present thread %lu)",
        kFnNames[fn], self, unsigned(vtable), unsigned(uintptr_t(from)), thread, inside ? " inside the main render" : "", a, b,
        c, frames, presentThread);
}

void DescribeSurface(IDirect3DDevice9* device, IDirect3DSurface9* surface, char (&text)[96]) {
    if(!surface) {
        strcpy_s(text, "null");
        return;
    }
    D3DSURFACE_DESC desc{};
    surface->GetDesc(&desc);
    IDirect3DSurface9* back{};
    const bool isBack = device && SUCCEEDED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back)) && back == surface;
    if(back) back->Release();
    sprintf_s(text, "%p %ux%u fmt %d ms %d%s", static_cast<void*>(surface), desc.Width, desc.Height, desc.Format,
              desc.MultiSampleType, isBack ? " (back buffer)" : "");
}

void LogCurrentTarget(const char* when) {
    IDirect3DDevice9* device = ObservedDevice();
    if(!device) return;
    IDirect3DSurface9* target{};
    device->GetRenderTarget(0, &target);
    char text[96];
    DescribeSurface(device, target, text);
    if(target) target->Release();
    D3DVIEWPORT9 vp{};
    device->GetViewport(&vp);
    Log("probe: main draw %u %s: target %s, viewport %lu,%lu %lux%lu z %.2f-%.2f", mainDraws, when, text, vp.X, vp.Y, vp.Width,
        vp.Height, vp.MinZ, vp.MaxZ);
}

void LogCamera(const char* when, const BYTE* camera) {
    const auto f = reinterpret_cast<const float*>(camera);
    auto at = [&](unsigned offset) { return f + offset / 4; };
    const float* world = at(0x80);
    const float* projection = at(0x110);
    const float* view = at(0x150);
    Log("probe: camera %p (vtable %08x%s) %s: persp %u fov %.4f rad aspect %.4f near %.4f far %.1f", camera,
        unsigned(VtableOf(camera)), VtableOf(camera) == kCameraVtable ? ", camera node" : ", NOT the camera node", when,
        camera[0xE0], *at(0xE4), *at(0xF0), *at(0xE8), *at(0xEC));
    for(int r = 0; r < 4; ++r)
        Log("probe:   world[%d] %9.4f %9.4f %9.4f %9.4f   proj[%d] %9.4f %9.4f %9.4f %9.4f   view[%d] %9.4f %9.4f %9.4f %9.4f", r,
            world[r * 4], world[r * 4 + 1], world[r * 4 + 2], world[r * 4 + 3], r, projection[r * 4], projection[r * 4 + 1],
            projection[r * 4 + 2], projection[r * 4 + 3], r, view[r * 4], view[r * 4 + 1], view[r * 4 + 2], view[r * 4 + 3]);
}

uint32_t __fastcall HookDraw(void* view, void*, uint32_t a, uint32_t b, uint32_t c) {
    Record(kFnDraw, view, _ReturnAddress(), a, b, c);
    const bool main = VtableOf(view) == kMainViewVtable;
    if(!main) return realDraw(view, nullptr, a, b, c);
    const unsigned number = ++mainDraws;
    const bool record = number <= 3 || number % 1800 == 0;
    if(record) {
        LogCurrentTarget("entry");
        recordTargets = true;
        targetSets = 0;
        ++mainDrawDepth;
    }
    const uint32_t result = realDraw(view, nullptr, a, b, c);
    if(record) {
        --mainDrawDepth;
        recordTargets = false;
        LogCurrentTarget("exit");
        Log("probe: main draw %u set %u render targets; returned %08x", number, targetSets, result);
        LogFlush();
    }
    return result;
}

uint32_t __fastcall HookRender(void* view, void*, uint32_t camera, uint32_t b, uint32_t c) {
    Record(kFnRender, view, _ReturnAddress(), camera, b, c);
    if(VtableOf(view) != kMainViewVtable || !camera) return realRender(view, nullptr, camera, b, c);
    const auto node = reinterpret_cast<BYTE*>(camera);
    const unsigned number = ++mainRenders;
    // The camera the static analysis expects: [[view + 0x24] + 0x54] (CameraPlugin's main camera).
    const auto plugin = *reinterpret_cast<BYTE* const*>(static_cast<BYTE*>(view) + 0x24);
    const uint32_t expected = plugin ? *reinterpret_cast<const uint32_t*>(plugin + 0x54) : 0;
    BYTE before[0x150];
    memcpy(before, node + 0x80, sizeof before);
    if(number <= 2 || number % 600 == 0) {
        Log("probe: main render %u: camera %08x, [[view+0x24]+0x54] %08x, args %08x %08x, frame %u", number, camera, expected, b, c,
            frames);
        LogCamera("before the main render", node);
    }
    ++mainDepth;
    const uint32_t result = realRender(view, nullptr, camera, b, c);
    --mainDepth;
    if(memcmp(before, node + 0x80, sizeof before) != 0) {
        if(++cameraChanges <= 10 || cameraChanges % 600 == 0) {
            char rows[160]{};
            int used = 0;
            for(unsigned row = 0; row < sizeof before / 16; ++row)
                if(memcmp(before + row * 16, node + 0x80 + row * 16, 16) != 0)
                    used += sprintf_s(rows + used, sizeof rows - used, " +%X", 0x80 + row * 16);
            Log("probe: the camera's matrices changed during main render %u (%u so far), rows:%s", number, cameraChanges, rows);
            LogCamera("after the main render", node);
        }
    }
    return result;
}

uint32_t __fastcall HookUpdateView(void* camera, void*) {
    Record(kFnUpdateView, camera, _ReturnAddress(), 0, 0, 0);
    return realUpdateView(camera, nullptr);
}

uint32_t __fastcall HookUpdateProjection(void* camera, void*) {
    Record(kFnUpdateProjection, camera, _ReturnAddress(), 0, 0, 0);
    return realUpdateProjection(camera, nullptr);
}

template <class T> bool HookSite(const build::Site* site, const char* name, void* detour, T* original) {
    if(!site || !build::Matches(*site)) {
        Log("probe: %s: the game's bytes at %08x are not as expected; not hooked", name, site ? unsigned(site->at) : 0u);
        return false;
    }
    const auto target = reinterpret_cast<void*>(site->at);
    MH_STATUS status = MH_CreateHook(target, detour, reinterpret_cast<void**>(original));
    if(status == MH_OK) status = MH_EnableHook(target);
    Log("probe: %s hook at %08x: %s", name, unsigned(site->at), MH_StatusToString(status));
    return status == MH_OK;
}

} // namespace

bool Active() noexcept { return installed; }

void Install() noexcept {
    if(!GetConfig().probe || !GetHost().supported) return;
    if(photo::Hooks()) { // diagnostic logging on a monitor session: Photo Mode and DLSS 5 hook the same game functions
        Log("probe: off (Photo Mode and DLSS 5 use the camera and render hooks)");
        return;
    }
    bool ok = HookSite(ForBuild(kDraw), "View::Draw", reinterpret_cast<void*>(&HookDraw), &realDraw);
    ok &= HookSite(ForBuild(kRenderWithCamera), "View::RenderWithCamera", reinterpret_cast<void*>(&HookRender), &realRender);
    ok &= HookSite(ForBuild(kUpdateView), "Camera::UpdateViewMatrices", reinterpret_cast<void*>(&HookUpdateView),
                   &realUpdateView);
    ok &= HookSite(ForBuild(kUpdateProjection), "Camera::UpdateProjection", reinterpret_cast<void*>(&HookUpdateProjection),
                   &realUpdateProjection);
    installed = true;
    Log("probe: installed (%s)", ok ? "all hooks" : "some hooks missing");
}

void OnSetRenderTarget(IDirect3DDevice9* device, DWORD index, IDirect3DSurface9* surface, void* caller) noexcept {
    if(!recordTargets || mainDrawDepth <= 0) return;
    ++targetSets;
    char text[96];
    DescribeSurface(device, surface, text);
    Log("probe:   SetRenderTarget(%lu, %s) from %08x%s", index, text, unsigned(uintptr_t(caller)),
        mainDepth > 0 ? " inside RenderWithCamera" : "");
}

void OnPresent(IDirect3DDevice9*) noexcept {
    if(!installed) return;
    presentThread = GetCurrentThreadId();
    ++frames;
    ++windowFrames;
    if(frames % 600 != 0) return;
    std::lock_guard guard(lock);
    Log("probe: calls per frame over the last %u frames (frame %u, %u main draws in all):", windowFrames, frames, mainDraws);
    for(unsigned i = 0; i < siteCount; ++i) {
        CallSite& s = sites[i];
        if(!s.window) continue;
        Log("probe:   %.2f/frame %s vtable %08x from %08x thread %lu%s (total %u)", double(s.window) / windowFrames, kFnNames[s.fn],
            unsigned(s.vtable), unsigned(s.from), s.thread, s.insideMain ? " inside main" : "", s.total);
        s.window = 0;
    }
    windowFrames = 0;
    LogFlush();
}

} // namespace dirt1vr::probe
