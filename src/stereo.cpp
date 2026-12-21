#include "stereo.h"
#include "desktop_mirror.h"
#include "vr_screen.h"
#include "photo_mode.h"
#include <MinHook.h>
#include <cctype>
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <intrin.h>

// Per-eye stereo for DiRT 1.2 (Codemasters Neon), confirmed at runtime with the probe
// (scene_probe.cpp, xr-sim, Chula Vista in a CORR Pro 4):
//   - The render thread draws the world once per frame through the main view's View::Draw
//     (0x44AEB0, thiscall(view, a, b, c), ret 0xC; main view vtable 0xAAA418, called from 0x44A4A7).
//     It renders into a 1280x720 fp16 target, then shadow maps (1024x1024 R32F), the MSAA world
//     target, the HDR/bloom chain, and ends by writing the post-processed image into the back
//     buffer. The race HUD is drawn inside it too: it shows in both eye images.
//   - The camera is the camera node [[view+0x24]+0x54] (vtable 0xB11950), passed to
//     View::RenderWithCamera (0x44A290). Its matrices do not change while the world is drawn.
//     Layout (row vectors, right-handed, -Z ahead, metres): world +0x80, fov in degrees (vertical)
//     +0xE4, near/far +0xE8/+0xEC, aspect +0xF0, projection +0x110 (OpenGL-style depth:
//     m22 -(f+n)/(f-n), m23 -1, m32 -2fn/(f-n)), view = inverse(world) +0x150, view x projection +0x190.
//   - Camera::UpdateViewMatrices (0x424680, thiscall(camera)) rebuilds view and view x projection
//     from world and projection; Camera::UpdateProjection (0x9CE230, thiscall(camera)) rebuilds the
//     projection from fov/aspect/near/far. View::Draw calls the latter twice (0x44A4E0, before and
//     after the world).
//
// Per eye, View::Draw runs in full with the camera moved to the eye and given the eye's own
// asymmetric field of view, and its result (the post-processed back buffer, HUD included) is
// copied into the eye's image. The camera is restored when both eyes are drawn. This costs a full
// scene and post pass per eye, and the eye image has the back buffer's resolution, stretched to the
// eye: the headset's eye size is offered to the game as a display mode for that (device_hooks.cpp).
// The race HUD is held back from the eyes and drawn once into its own image (DrawHud).
// Measured on xr-sim: 90 stereo frames a second with 2064x2208 eyes (RTX 4080 SUPER).
#ifdef DIRT1VR_TEST_HOOKS
namespace dirt1vr::camera_watch {
unsigned Frame() noexcept;
void Begin(const BYTE* camera, int eye) noexcept;
void End() noexcept;
void Report() noexcept;
}
#endif

namespace dirt1vr::stereo {
namespace {

constexpr build::Site kDraw[build::Count] = {{0x44AEB0, "55 56 8b f1 33 c0 39 46 70 57 0f 84"}};
constexpr build::Site kUpdateView[build::Count] = {{0x424680, "55 8b ec 83 e4 f0 b8 01 00 00 00 83"}};
constexpr build::Site kUpdateProjection[build::Count] = {{0x9CE230, "55 8b ec 83 e4 f0 83 ec 6c 56 8b f1"}};
// WaitOnSyncObjects(objects, count, timeout, waitAll, index), stdcall: waits on the handles of
// engine sync objects (each object's vtable slot 3 returns its handle); throws on a timeout.
// PluginManager::Render(plugin) (thiscall, ret 4): the plugin's render stage (vtable +0x1C) when
// it is running. The overlay pass 0x428790 calls it for OSDPlugin, the race HUD, at 0x4287EA.
constexpr build::Site kRenderPlugin[build::Count] = {{0x70C000, "8b 4c 24 04 83 79 4c 03 75 07 8b 01 8b 50 1c ff d2"}};
constexpr uintptr_t kOsdRenderReturn = 0x4287EF;
// FERenderer::Render (thiscall on [FERenderPlugin+0x54], no arguments): the front end's screens
// (pause, start and results menus in a race), called by the same overlay pass at 0x42881F. In the
// eye passes it would be drawn into both eyes alike (flat, at no depth, through the scene), so it
// goes into the HUD's image with the race HUD.
constexpr build::Site kFeRender[build::Count] = {{0x492BB0, "56 8b f1 80 7e 59 00 74 39"}};
constexpr uintptr_t kFeRenderReturn = 0x428824;
constexpr build::Site kWait[build::Count] = {{0x8E88E0, "55 8b ec 51 53 8b 5d 0c 56 57 8d 04 9d 00 00 00 00"}};
// Shadows::Render(frame, camera, viewData, scene) (thiscall on [view+0x2C], ret 0x10), called by
// View::Draw at 0x44AF6B after the main RenderWithCamera: fits the sun's cascades (three 1024x1024
// R32F maps) to the camera's frustum (its view x projection +0x190, fov +0xE4, aspect +0xF0) and
// draws them.
constexpr build::Site kShadows[build::Count] = {{0x4205C0, "53 8b dc 83 ec 08 83 e4 f0 83 c4 04 55 8b 6b 04"}};
// CarManager::SelectLods(viewProjection, fov, far, a, b) (thiscall, ret 0x14), called with a
// camera's +0x190, +0xE4 and +0xEC (0x8593D0, 0x8520D0): for each car (slots [mgr+0x690+i*4]) it
// tests the bounding box against the frustum planes of viewProjection; a car outside them gets the
// far distance as its LOD metric (the lowest detail), the others distance / field of view. Then
// budgets per LOD level are handed out nearest first and written to [mgr+0xAA4+i*4].
constexpr build::Site kSelectLods[build::Count] = {{0x840AC0, "55 8b ec 83 e4 f0 81 ec 44 03 00 00 8b 45 08"}};
// CarManager::ApplyLods (thiscall, no arguments): gives each car its level [mgr+0xAA4+i*4] (the
// player's car its best unless +0xD10), called at the end of SelectLods (0x841443) and by the
// update thread's copy of a selection (0x8593F7). Its levels are after the per-level budgets: the
// table allows few cars the better levels, so in a pack the nearest few take turns at them.
constexpr build::Site kApplyLods[build::Count] = {{0x825020, "51 53 8b d9 8b 43 38 56 33 f6 85 c0 89 44 24 08"}};
// CarModel's view test (vtable 0xAE7230 slot +0x28; thiscall(scene, context), ret 8): shows the
// car's model when its bounds (+0x80) are inside the context's frustum (+0x30), hides it otherwise.
constexpr build::Site kCarViewTest[build::Count] = {{0x780C70, "53 56 8b f1 57 8b 7c 24 14 8d 86 80 00 00 00"}};
// InCarCharacterModelNode's visit in a pass (vtable slot +0x28, thiscall(a, context), ret 8): in
// the main pass (0x400) it puts the character's model (level +0x154 of the 5 at +0x140) into the
// draw list only when its bounds (+0x80) are inside the context's frustum (+0x30), the game's
// forward view: a co-driver you turn your head to was left to the car's coarse interior.
// The scene walk of a pass (thiscall(scene, callback), ret 8; the pass is `this`: its camera +0x24,
// kind +0x28): it copies the camera's projection (+0x110) and view x projection (+0x190) into the
// pass (+0x70, +0x30) and visits the scene's nodes. The race camera's main pass (0x400) is walked
// once, before the eye passes, and what it leaves out the eyes do not draw. Nodes test their bounds
// against the pass's frustum (cars and the in-car characters had their own fix) or against the
// camera's view x projection (vtable 0xAE7508's visit, 0x786510): trackside objects (a shelter by
// a light pole) vanished while still in an eye when the head turned from the game's forward view.
constexpr build::Site kPassWalk[build::Count] = {{0x9C76A0, "55 8b ec 83 e4 f0 51 53 56 8b f1 8b 46 24 8b 4d"}};
constexpr build::Site kCharacterVisit[build::Count] = {{0x6EEFA0, "56 8b f1 80 7e 3e 00 75 08"}};
// InCarCharacters' detail choice (thiscall(view), ret 4): ranks the characters (list +0xC8..+0xCC,
// the player's driver +0xF4 and co-driver +0xF8; confirmed in a rally raid: hiding +0xF8 empties the right seat) by size on screen and hands out levels 0-4
// from a per-level budget (+0x290 + set * 0x14, set +0x380), then sets each (0x6EAA60).
constexpr build::Site kCharacterLods[build::Count] = {{0x6FB210, "55 8b ec 83 e4 f0 81 ec 44 01 00 00 53 56 57"}};
constexpr uintptr_t kCharacterSetLevel = 0x6EAA60; // thiscall(level), ret 4
#ifdef DIRT1VR_TEST_HOOKS
// Test builds: a geometry node's visit in a pass (vtable 0xB11DD8 slot +0x28; thiscall(a, context),
// ret 8): when enabled (+0x3E) it hands its renderable (+0xE0) to the pass's draw list.
constexpr build::Site kGeometryVisit[build::Count] = {{0x9D4AA0, "56 8b f1 80 7e 3e 00 74 3e e8"}};
#endif
// Inside Shadows::Render, after the three cascades are fitted and drawn (loop 0x421FE0..0x422430):
// it copies the camera's world, view, fov and aspect (0x42244B) to build the receiver's matrices
// (view space -> each cascade) for the main pass. Those must be the eye's.
constexpr build::Site kShadowReceivers[build::Count] = {{0x42244B, "8b 43 0c 0f 28 80 80 00 00 00"}};
// Shadows::DrawCascade (thiscall, 8 arguments, ret 0x20; 0 = done), called once per cascade at
// 0x422415 in that loop: sets the cascade's 1024x1024 target and draws the shadow casters into it.
// With the cascades fitted to the same camera in both eyes, the second eye uses the maps the first
// one drew (DIRT1VR_SHADOWS_ONCE, on by default).
constexpr build::Site kShadowCascade[build::Count] = {{0x41F0A0, "55 8b ec 83 e4 f0 83 ec 74 53 56 8b f1 83 7e 08 00"}};
// The scene's own culling, outside the eye passes: once a frame, before View::Draw, the scene
// manager picks the trackside objects (buildings, trees, tyre walls, crowds; the track's static
// scene) to draw this frame with the frustum of the game's camera, which looks ahead of the car:
// in VR whatever is beside or behind the car was missing when the head turned. Three functions
// build those frusta, thiscall(scene, context, out) ret 8, the camera at [context+0x24] (its fov,
// aspect, near and view): 0x7D8810 (called by the scene's prepare 0x7E3EB0), 0x7DEFF0 (same) and
// 0x7DFF90 (0x7E46F0); for the race's main camera they run outside the eye passes (an in-car
// mirror's camera is culled inside the first eye's pass and keeps its own). Each gets a cull camera turned with the head (the last frame's head pose)
// and wide enough for both eyes plus a margin for the head's turn in one frame
// (DIRT1VR_CULL_HEAD=0 keeps the game's).
constexpr build::Site kCullFrustum[3][build::Count] = {
    {{0x7D8810, "55 8b ec 83 e4 f0 81 ec 84 01 00 00 53 56 57 8b"}},
    {{0x7DEFF0, "55 8b ec 83 e4 f0 81 ec 68 01 00 00 56 57 8b 7d"}},
    {{0x7DFF90, "55 8b ec 83 e4 f0 81 ec 68 01 00 00 56 57 8b 7d"}},
};
constexpr unsigned kCullMarginDegrees = 12;
constexpr uintptr_t kMainViewVtable = 0xAAA418;
constexpr uintptr_t kCameraVtable = 0xB11950;
constexpr unsigned kWorld = 0x80, kFov = 0xE4, kAspect = 0xF0, kProjection = 0x110, kSavedBegin = 0x80, kSavedEnd = 0x1D0;

using ThisCall3 = uint32_t(__fastcall*)(void* self, void* edx, uint32_t a, uint32_t b, uint32_t c);
using ThisCall0 = uint32_t(__fastcall*)(void* self, void* edx);
using WaitFn = uint32_t(__stdcall*)(void** objects, uint32_t count, uint32_t timeout, uint32_t waitAll, uint32_t* index);
ThisCall3 realDraw{};
ThisCall0 realUpdateView{}, realUpdateProjection{};
WaitFn realWait{};
using ShadowsFn = uint32_t(__fastcall*)(void* self, void* edx, uint32_t frame, BYTE* camera, uint32_t data, uint32_t scene);
ShadowsFn realShadows{};
using CascadeFn = uint32_t(__fastcall*)(void* self, void* edx, uint32_t, uint32_t, uint32_t, uint32_t, uint32_t, uint32_t, uint32_t, uint32_t);
CascadeFn realCascade{};
unsigned cascadesSkipped = 0;
double shadowMs[2]{}; // time in Shadows::Render per eye, summed over the timing window
// The camera the shadow cascades are fitted to in the eye passes: the game's own camera (not head
// tracked), its field of view widened to cover both eyes. Built once per frame in HookDraw.
BYTE shadowCamera[kSavedEnd - kSavedBegin];
bool shadowCameraValid = false;
unsigned shadowFits = 0;
using SelectLodsFn = uint32_t(__fastcall*)(void* self, void* edx, const float* viewProjection, float fov, float farPlane, uint32_t a,
                                          uint32_t b);
SelectLodsFn realSelectLods{};
using ApplyLodsFn = void(__fastcall*)(void* self, void* edx);
ApplyLodsFn realApplyLods{};
using CarViewTestFn = uint32_t(__fastcall*)(void* self, void* edx, void* scene, BYTE* context);
CarViewTestFn realCarViewTest{};
using PassWalkFn = uint32_t(__fastcall*)(BYTE* pass, void* edx, void* scene, void* callback);
PassWalkFn realPassWalk{};
CarViewTestFn realCharacterVisit{};
using CharacterLodsFn = uint32_t(__fastcall*)(void* self, void* edx, void* view);
CharacterLodsFn realCharacterLods{};
ULONGLONG lastStereoTick = 0;   // GetTickCount64 of the last frame drawn per eye
unsigned lodWidened = 0;
BYTE* cullCamera{};        // the race's main camera of the last stereo frame (the scene's culling)
void* carManager{};        // the race's CarManager, from its SelectLods calls
using RenderPluginFn = uint32_t(__fastcall*)(void* manager, void* edx, void* plugin);
RenderPluginFn realRenderPlugin{};
void* hudManager{};        // the HUD held back from the eyes this frame (null: none)
void* hudPlugin{};
ThisCall0 realFeRender{};
void* feRenderer{};        // the front end held back from the eyes this frame (null: none)
unsigned hudFrames = 0, hudFailures = 0;
DWORD drawThread = 0;      // the thread running the eye pass
uintptr_t skippedWaits[16]{};

int eye = -1;              // eye being drawn, -1 outside the eye pass
BYTE* camera{};            // the main camera during the eye pass
vr::Eye eyes[2];
float eyeWorld[16]{};      // the current eye's camera world matrix
IDirect3DSurface9* resolved{}; // back-buffer-sized copy of the back buffer (it is multisampled)
D3DSURFACE_DESC resolvedDesc{};
unsigned stereoFrames = 0, failedCopies = 0;

void MultiplyRows(const float* a, const float* b, float* out) {
    for(int r = 0; r < 4; ++r)
        for(int c = 0; c < 4; ++c)
            out[r * 4 + c] = a[r * 4] * b[c] + a[r * 4 + 1] * b[4 + c] + a[r * 4 + 2] * b[8 + c] + a[r * 4 + 3] * b[12 + c];
}

BYTE* MainCamera(void* view) {
    const auto plugin = *reinterpret_cast<BYTE* const*>(static_cast<BYTE*>(view) + 0x24);
    if(!plugin) return nullptr;
    const auto node = *reinterpret_cast<BYTE* const*>(plugin + 0x54);
    return node && *reinterpret_cast<const uintptr_t*>(node) == kCameraVtable ? node : nullptr;
}

// The eye's field of view in the x/y terms of the camera's projection (row vectors, -Z ahead:
// x_ndc = (x * m00 + z * m20) / -z). Depth terms stay the game's.
void ApplyEyeProjection(BYTE* node) {
    const vr::Eye& e = eyes[eye];
    auto m = reinterpret_cast<float*>(node + kProjection);
    m[0] = 2 / (e.tanRight - e.tanLeft);
    m[5] = 2 / (e.tanUp - e.tanDown);
    m[8] = (e.tanRight + e.tanLeft) / (e.tanRight - e.tanLeft);
    m[9] = (e.tanUp + e.tanDown) / (e.tanUp - e.tanDown);
    // The cockpit's near plane (DIRT1VR_NEAR_CM): DiRT draws the car's interior with the camera's
    // near plane at 9.5 cm (the world at 20 cm); leaning toward a pillar or the door in VR cuts
    // into it. A closer plane for that pass only, in the projection's depth terms (OpenGL-style).
    const float nearPlane = *reinterpret_cast<const float*>(node + 0xE8), farPlane = *reinterpret_cast<const float*>(node + 0xEC);
    const float want = GetConfig().nearCm / 100.0f;
    if(want > 0 && nearPlane <= 0.15f && want < nearPlane && farPlane > nearPlane) {
        m[10] = -(farPlane + want) / (farPlane - want);
        m[14] = -2 * farPlane * want / (farPlane - want);
        static unsigned logged = 0;
        if(logged++ == 0) Log("stereo: the cockpit's near plane at %.1f cm (DiRT's %.1f cm)", want * 100, nearPlane * 100);
    }
}

bool inShadows = false;   // the shadow fit is running with shadowCamera in the main camera

bool flatPhoto = false;     // a frame drawn flat from Photo Mode's camera (no HUD, no menus)
float flatPhotoWorld[16]{}; // its camera's world


uint32_t __fastcall HookUpdateView(void* self, void*) {
    if(eye >= 0 && !inShadows && self == camera) memcpy(camera + kWorld, eyeWorld, sizeof eyeWorld); // in case the game rewrote it
    else if(flatPhoto && !inShadows && self == camera) memcpy(camera + kWorld, flatPhotoWorld, sizeof flatPhotoWorld);
    return realUpdateView(self, nullptr);
}

float flatPhotoFov = 0; // the field of view of a frame drawn flat from Photo Mode

// Photo Mode's shadows. DiRT fits its shadow cascades to the camera's view each frame, so with the
// free camera turning or moving every shadow crawled and changed with the view. In Photo Mode they
// are fitted to a held camera instead: the free camera's pose when it was last refitted, its view
// widened by kPhotoFitMargin degrees, refitted only when the free camera has turned more than the
// margin's half or moved more than kPhotoFitMove metres. Between refits the shadows hold still.
constexpr float kPhotoFitMargin = 24, kPhotoFitMove = 1.5f;
float photoFitWorld[16]{};
bool photoFitValid = false;
unsigned photoRefits = 0;
BYTE photoShadowCamera[kSavedEnd - kSavedBegin];
bool photoShadowValid = false; // flat: photoShadowCamera holds this frame's fit camera

const float* PhotoFitWorld(const float (&world)[16]) {
    bool refit = !photoFitValid;
    if(!refit) {
        float moved = 0, dot = 0;
        for(int i = 0; i < 3; ++i) {
            const float d = world[12 + i] - photoFitWorld[12 + i];
            moved += d * d;
            dot += world[8 + i] * photoFitWorld[8 + i];
        }
        const float lenA = std::sqrt(world[8] * world[8] + world[9] * world[9] + world[10] * world[10]);
        const float lenB = std::sqrt(photoFitWorld[8] * photoFitWorld[8] + photoFitWorld[9] * photoFitWorld[9] + photoFitWorld[10] * photoFitWorld[10]);
        const float cosine = lenA > 0 && lenB > 0 ? dot / (lenA * lenB) : -1;
        refit = moved > kPhotoFitMove * kPhotoFitMove || cosine < std::cos(kPhotoFitMargin * 0.5f * 3.14159265f / 180);
    }
    if(refit) {
        memcpy(photoFitWorld, world, sizeof photoFitWorld);
        if(photoFitValid && ++photoRefits <= 3) Log("stereo: Photo Mode's shadows refitted to the moved camera");
        if(!photoFitValid) Log("stereo: Photo Mode's shadows held still (refitted after a turn of %.0f deg or %.1f m)", kPhotoFitMargin * 0.5f, kPhotoFitMove);
        photoFitValid = true;
    }
    return photoFitWorld;
}
float PhotoFitFov(float fov) { return (std::min)(fov + kPhotoFitMargin, 150.f); }

uint32_t __fastcall HookUpdateProjection(void* self, void*) {
    // DiRT sets the camera's field of view again while it draws: Photo Mode's stays.
    if(flatPhoto && !inShadows && self == camera) *reinterpret_cast<float*>(camera + kFov) = flatPhotoFov;
    const uint32_t result = realUpdateProjection(self, nullptr);
    if(flatPhoto && !inShadows && self == camera) HookUpdateView(camera, nullptr);
    if(eye >= 0 && !inShadows && self == camera) {
        ApplyEyeProjection(camera);
        HookUpdateView(camera, nullptr); // view x projection with the eye's projection
    }
    return result;
}

// The second eye draws the frame again, and some of the engine's render plugins (CameraPlugin's
// render stage 0x432D60, for one) wait on a job that is signalled once per frame: the first eye
// consumed it, so the second would wait forever. In the second eye pass a wait on the render thread
// only takes what is already signalled.
uint32_t __stdcall HookWait(void** objects, uint32_t count, uint32_t timeout, uint32_t waitAll, uint32_t* index) {
    if(eye < 1 || GetCurrentThreadId() != drawThread || !count || count > MAXIMUM_WAIT_OBJECTS)
        return realWait(objects, count, timeout, waitAll, index);
    HANDLE handles[MAXIMUM_WAIT_OBJECTS];
    for(uint32_t i = 0; i < count; ++i) {
        void* object = objects[i];
        const auto handleOf = reinterpret_cast<HANDLE(__fastcall*)(void*, void*)>((*static_cast<void***>(object))[3]);
        handles[i] = handleOf(object, nullptr);
    }
    const BOOL all = (waitAll & 0xFF) != 0;
    const DWORD result = WaitForMultipleObjects(count, handles, all, 0);
    if(result == WAIT_TIMEOUT) {
        const auto caller = reinterpret_cast<uintptr_t>(_ReturnAddress());
        for(auto& seen : skippedWaits) {
            if(seen == caller) break;
            if(!seen) {
                seen = caller;
                Log("stereo: second eye skips a once-per-frame wait (called from %08x, %u objects)", unsigned(caller), count);
                break;
            }
        }
    }
    if(!all && index) *index = result < WAIT_OBJECT_0 + count ? result - WAIT_OBJECT_0 : 0;
    return 0;
}

// In the eye passes the shadow cascades are fitted to shadowCamera instead of the eye: the same
// maps in both eyes, holding still when the head turns. The eye's camera is put back afterwards.
BYTE eyeCamera[kSavedEnd - kSavedBegin]; // the eye's camera while shadowCamera stands in for it
void* realShadowReceivers{};

// Called at 0x42244B (ShadowReceiverStub): the cascades are fitted and drawn; the receivers are
// computed from the camera, so the eye's goes back in.
void __stdcall OnShadowReceivers() {
    if(!inShadows || GetCurrentThreadId() != drawThread) return;
    memcpy(camera + kSavedBegin, eyeCamera, sizeof eyeCamera);
    inShadows = false;
}

__declspec(naked) void ShadowReceiverStub() {
    __asm {
        pushad
        pushfd
        call OnShadowReceivers
        popfd
        popad
        jmp dword ptr [realShadowReceivers]
    }
}

// The second eye pass keeps the first eye's shadow maps: the cascades are fitted to the same camera.
uint32_t __fastcall HookCascade(void* self, void*, uint32_t a, uint32_t b, uint32_t c, uint32_t d, uint32_t e, uint32_t f, uint32_t g,
                                uint32_t h) {
    if(eye == 1 && inShadows && GetCurrentThreadId() == drawThread) {
        if(++cascadesSkipped == 1) Log("stereo: the second eye uses the first eye's shadow maps (DIRT1VR_SHADOWS_ONCE=0 draws them per eye)");
        return 0;
    }
    return realCascade(self, nullptr, a, b, c, d, e, f, g, h);
}

uint32_t __fastcall HookShadows(void* self, void*, uint32_t frame, BYTE* node, uint32_t data, uint32_t scene) {
    if(flatPhoto && photoShadowValid && node == camera && realShadowReceivers && GetCurrentThreadId() == drawThread) {
        memcpy(eyeCamera, camera + kSavedBegin, sizeof eyeCamera);
        memcpy(camera + kSavedBegin, photoShadowCamera, sizeof photoShadowCamera);
        inShadows = true;
        const uint32_t result = realShadows(self, nullptr, frame, node, data, scene);
        if(inShadows) memcpy(camera + kSavedBegin, eyeCamera, sizeof eyeCamera); // the receivers' hook did not run
        inShadows = false;
        return result;
    }
    if(eye < 0 || node != camera || !shadowCameraValid || !realShadowReceivers || GetCurrentThreadId() != drawThread)
        return realShadows(self, nullptr, frame, node, data, scene);
    memcpy(eyeCamera, camera + kSavedBegin, sizeof eyeCamera);
    memcpy(camera + kSavedBegin, shadowCamera, sizeof shadowCamera);
    inShadows = true;
    LARGE_INTEGER start, end, frequency;
    QueryPerformanceCounter(&start);
    const uint32_t result = realShadows(self, nullptr, frame, node, data, scene);
    QueryPerformanceCounter(&end);
    QueryPerformanceFrequency(&frequency);
    if(eye == 0 || eye == 1) shadowMs[eye] += double(end.QuadPart - start.QuadPart) * 1000.0 / double(frequency.QuadPart);
    inShadows = false;
    memcpy(camera + kSavedBegin, eyeCamera, sizeof eyeCamera);
    if(++shadowFits == 1) Log("stereo: shadows fitted to the game camera (fov %.1f deg, aspect %.3f), not the eyes",
                              *reinterpret_cast<const float*>(shadowCamera + kFov - kSavedBegin),
                              *reinterpret_cast<const float*>(shadowCamera + kAspect - kSavedBegin));
    return result;
}

// The game's camera with a symmetric field of view wide enough for both eyes, for the shadow fit.
void BuildShadowCamera() {
    shadowCameraValid = false;
    if(!realShadows) return;
    float tanX = 0, tanY = 0;
    for(const vr::Eye& e : eyes) {
        tanX = (std::max)({tanX, std::fabs(e.tanLeft), std::fabs(e.tanRight)});
        tanY = (std::max)({tanY, std::fabs(e.tanUp), std::fabs(e.tanDown)});
    }
    if(tanX <= 0 || tanY <= 0) return;
    auto fov = reinterpret_cast<float*>(camera + kFov);
    auto aspect = reinterpret_cast<float*>(camera + kAspect);
    const float gameFov = *fov, gameAspect = *aspect;
    // Never narrower than the game's own view.
    const float gameTanY = std::tan(gameFov * 0.5f * 3.14159265f / 180);
    tanY = (std::max)(tanY, gameTanY);
    tanX = (std::max)(tanX, gameTanY * gameAspect);
    *fov = 2 * std::atan(tanY) * 180 / 3.14159265f;
    *aspect = tanX / tanY;
    realUpdateProjection(camera, nullptr); // eye is -1: the game's projection for the new fov/aspect
    realUpdateView(camera, nullptr);
    memcpy(shadowCamera, camera + kSavedBegin, sizeof shadowCamera);
    *fov = gameFov;
    *aspect = gameAspect;
    shadowCameraValid = true;
}

// ---- which camera the race shows ----
// The player's car is the car manager's first slot (it always gets the best detail). A car keeps
// its world matrix at +0x40 (rows right, up, forward, position) and its local bounding box at
// +0xC0 (minimum) and +0xD0 (maximum), as CarManager::SelectLods reads them. The camera counts as
// in the car (cockpit, dashboard, bonnet, bumper: stereo) when it is inside that box grown by
// kCarMargin; chase cameras (4 m and more behind), trackside flybys and replay cameras are outside
// (flat screen, unless DIRT1VR_STEREO_OUTSIDE=1).
constexpr float kCarMargin = 0.25f;
enum class View { Unknown, InCar, Outside };
View shownView = View::Unknown, candidateView = View::Unknown;
unsigned candidateFrames = 0;

View Classify(const BYTE* node, float (&local)[3], float (&extent)[6]) {
    const auto* manager = static_cast<const BYTE*>(carManager);
    if(!manager) return View::Unknown;
    __try {
        if(*reinterpret_cast<const int*>(manager + 0x38) < 1) return View::Unknown;
        const auto* car = *reinterpret_cast<const BYTE* const*>(manager + 0x690);
        if(!car) return View::Unknown;
        const auto* world = reinterpret_cast<const float*>(car + 0x40);
        const auto* cameraPosition = reinterpret_cast<const float*>(node + kWorld + 48);
        const float d[3] = {cameraPosition[0] - world[12], cameraPosition[1] - world[13], cameraPosition[2] - world[14]};
        for(int axis = 0; axis < 3; ++axis) {
            const float* row = world + axis * 4;
            const float length = std::sqrt(row[0] * row[0] + row[1] * row[1] + row[2] * row[2]);
            local[axis] = length > 0 ? (d[0] * row[0] + d[1] * row[1] + d[2] * row[2]) / length : 0;
        }
        const auto* low = reinterpret_cast<const float*>(car + 0xC0);
        const auto* high = reinterpret_cast<const float*>(car + 0xD0);
        bool boxValid = true;
        for(int axis = 0; axis < 3; ++axis) {
            extent[axis] = low[axis];
            extent[3 + axis] = high[axis];
            boxValid = boxValid && std::isfinite(low[axis]) && std::isfinite(high[axis]) && low[axis] < high[axis] &&
                       high[axis] - low[axis] < 15;
        }
        if(!boxValid) { // a car-sized box around its origin
            const float fallback[6] = {-1.2f, -0.5f, -2.6f, 1.2f, 2.0f, 2.6f};
            memcpy(extent, fallback, sizeof extent);
        }
        for(int axis = 0; axis < 3; ++axis)
            if(local[axis] < extent[axis] - kCarMargin || local[axis] > extent[3 + axis] + kCarMargin) return View::Outside;
        return View::InCar;
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return View::Unknown;
    }
}

// Steady cockpit (DIRT1VR_STEADY_COCKPIT, on by default): in the car, the game camera's pose
// relative to the player's car is averaged over about a second, so the head-cam's body and head
// movement, G-force lean and shake (cameras.xml bodyInertia, headInertia, ...) no longer move the
// eyes inside the car; the headset alone does. Camera changes and looks (a jump of 30 cm or
// a turn of more than 30 degrees) take the new pose at once.
bool PlayerCarWorld(float (&world)[16]) {
    const auto* manager = static_cast<const BYTE*>(carManager);
    if(!manager) return false;
    __try {
        if(*reinterpret_cast<const int*>(manager + 0x38) < 1) return false;
        const auto* car = *reinterpret_cast<const BYTE* const*>(manager + 0x690);
        if(!car) return false;
        memcpy(world, car + 0x40, sizeof world);
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
    for(float v : world)
        if(!std::isfinite(v)) return false;
    return true;
}

// Rows 0-2 made orthonormal (row 2 kept, then row 1, then row 0), each keeping its direction.
void Orthonormalize(float* m) {
    auto dot = [&](int a, int b) { return m[a * 4] * m[b * 4] + m[a * 4 + 1] * m[b * 4 + 1] + m[a * 4 + 2] * m[b * 4 + 2]; };
    auto scale = [&](int a) {
        const float length = std::sqrt(dot(a, a));
        for(int i = 0; i < 3; ++i) m[a * 4 + i] /= length > 1e-6f ? length : 1;
    };
    auto remove = [&](int a, int b) {
        const float d = dot(a, b);
        for(int i = 0; i < 3; ++i) m[a * 4 + i] -= d * m[b * 4 + i];
    };
    scale(2);
    remove(1, 2);
    scale(1);
    remove(0, 2);
    remove(0, 1);
    scale(0);
}

void SteadyCockpit(float (&head)[16]) {
    static float smooth[16]{};
    static bool have = false;
    static LARGE_INTEGER last{}, frequency{};
    static unsigned logged = 0;
    float car[16];
    if(!PlayerCarWorld(car)) {
        have = false;
        return;
    }
    float rigid[16];
    memcpy(rigid, car, sizeof rigid);
    Orthonormalize(rigid);
    float inverse[16]{}; // of the rigid car pose (row vectors: rotation transposed, then the position)
    for(int r = 0; r < 3; ++r)
        for(int c = 0; c < 3; ++c) inverse[r * 4 + c] = rigid[c * 4 + r];
    for(int c = 0; c < 3; ++c) inverse[12 + c] = -(car[12] * rigid[c * 4] + car[13] * rigid[c * 4 + 1] + car[14] * rigid[c * 4 + 2]);
    inverse[15] = 1;
    float local[16];
    MultiplyRows(head, inverse, local);
    LARGE_INTEGER now;
    QueryPerformanceCounter(&now);
    if(!frequency.QuadPart) QueryPerformanceFrequency(&frequency);
    const double dt = have ? double(now.QuadPart - last.QuadPart) / double(frequency.QuadPart) : 1e9;
    last = now;
    const float move[3] = {local[12] - smooth[12], local[13] - smooth[13], local[14] - smooth[14]};
    const float turn = local[8] * smooth[8] + local[9] * smooth[9] + local[10] * smooth[10]; // cos of the angle between the back rows
    if(!have || dt > 0.5 || std::sqrt(move[0] * move[0] + move[1] * move[1] + move[2] * move[2]) > 0.3f || turn < 0.866f) {
        if(have && logged < 10 && dt <= 0.5) {
            ++logged;
            Log("steady cockpit: the camera moved in the car (%.2f m, %.0f degrees): taken as it is", std::sqrt(move[0] * move[0] + move[1] * move[1] + move[2] * move[2]),
                std::acos((std::max)(-1.0f, (std::min)(1.0f, turn))) * 57.2958f);
        }
        memcpy(smooth, local, sizeof smooth);
        have = true;
    } else {
        const float a = float(1 - std::exp(-dt / 1.0));
        for(int i = 0; i < 15; ++i)
            if(i % 4 != 3) smooth[i] += (local[i] - smooth[i]) * a;
        Orthonormalize(smooth);
    }
    { // how much movement the game made in the car, and how much was taken out, every 600 frames
        static float most = 0, mostTurn = 0;
        static unsigned frames = 0;
        const float d[3] = {local[12] - smooth[12], local[13] - smooth[13], local[14] - smooth[14]};
        most = (std::max)(most, std::sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]));
        const float c = local[8] * smooth[8] + local[9] * smooth[9] + local[10] * smooth[10];
        mostTurn = (std::max)(mostTurn, std::acos((std::max)(-1.0f, (std::min)(1.0f, c))) * 57.2958f);
        if(++frames == 600) {
            Log("steady cockpit: the game moved the camera in the car by up to %.1f cm and %.1f degrees in the last 600 frames; the eyes stayed with the car",
                most * 100, mostTurn);
            frames = 0;
            most = mostTurn = 0;
        }
    }
    float steady[16];
    MultiplyRows(smooth, rigid, steady);
    for(int i = 0; i < 12; ++i)
        if(i % 4 != 3) head[i] = steady[i]; // keep the rows' scale terms as the game had them
    // position: the averaged seat in the car's current pose
    head[12] = smooth[12] * rigid[0] + smooth[13] * rigid[4] + smooth[14] * rigid[8] + car[12];
    head[13] = smooth[12] * rigid[1] + smooth[13] * rigid[5] + smooth[14] * rigid[9] + car[13];
    head[14] = smooth[12] * rigid[2] + smooth[13] * rigid[6] + smooth[14] * rigid[10] + car[14];
    static bool once = false;
    if(!once) {
        once = true;
        Log("steady cockpit: on (the cockpit camera follows the car body; DIRT1VR_STEADY_COCKPIT=0 turns it off)");
    }
}

// The player car's id, its folder under cars\ ("sil"): the car's data path, "neon:/data/cars/<id>",
// in one of the entries of the car's resource list (car + 0xE0; the entry's +4 points to it; found
// on xr-sim for 1.21, at a different place per car). Refreshed about once a second.
char carId[16]{};
double lastEyePassMs = 0;
unsigned carIdAge = 0;

void UpdateCarId() {
    if(carIdAge++ % 60 != 0) return;
    char id[16]{};
    const auto* manager = static_cast<const BYTE*>(carManager);
    constexpr char kPrefix[] = "neon:/data/cars/";
    if(manager) {
        __try {
            const auto* car = *reinterpret_cast<const BYTE* const*>(manager + 0x690);
            const auto* list = car ? *reinterpret_cast<const BYTE* const*>(car + 0xE0) : nullptr;
            for(int at = 0; list && at < 0x400 && !id[0]; at += 4) {
                const auto* entry = *reinterpret_cast<const BYTE* const*>(list + at);
                if(reinterpret_cast<uintptr_t>(entry) < 0x10000 || IsBadReadPtr(entry, 8)) continue;
                const char* path = *reinterpret_cast<const char* const*>(entry + 4);
                if(reinterpret_cast<uintptr_t>(path) < 0x10000 || IsBadReadPtr(path, 32) || strncmp(path, kPrefix, sizeof kPrefix - 1) != 0) continue;
                const char* name = path + sizeof kPrefix - 1;
                size_t n = 0;
                while(n < sizeof id - 1 && (isalnum(static_cast<unsigned char>(name[n])) || name[n] == '_')) ++n;
                if(n > 0 && (name[n] == 0 || name[n] == '/')) memcpy(id, name, n);
            }
        } __except(EXCEPTION_EXECUTE_HANDLER) {
            id[0] = 0;
        }
    }
    if(strcmp(id, carId) != 0) {
        Log("stereo: player car %s", id[0] ? id : "(none)");
        strcpy_s(carId, id);
    }
}

// Whether this frame may be drawn per eye: in the car always, outside it only with
// DIRT1VR_STEREO_OUTSIDE. A change of camera takes effect after it held for 30 frames (a flyby passing the car stays flat).
bool StereoView(const BYTE* node) {
    float local[3]{}, extent[6]{};
    const View view = Classify(node, local, extent);
    if(view != candidateView) {
        candidateView = view;
        candidateFrames = 0;
    }
    if(view != shownView && ++candidateFrames >= 30) {
        shownView = view;
        Log("stereo: camera %s (%.2f right, %.2f up, %.2f ahead of the car; car box %.2f..%.2f, %.2f..%.2f, %.2f..%.2f)%s",
            view == View::InCar ? "in the car" : view == View::Outside ? "outside the car" : "not known (no car)", local[0], local[1],
            local[2], extent[0], extent[3], extent[1], extent[4], extent[2], extent[5],
            view == View::InCar || GetConfig().stereoOutside ? ": per eye" : ": flat screen");
    }
    return shownView == View::InCar || GetConfig().stereoOutside;
}

bool IsCameraNode(const BYTE* node) {
    __try {
        return *reinterpret_cast<const uintptr_t*>(node) == kCameraVtable;
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
}

// While VR draws the race per eye the player can look anywhere, so no car may be culled to the
// lowest detail for being outside the game's forward view: the frustum the LOD selection tests is
// replaced by a box around the camera reaching its far plane, which every car is inside. Distance
// still sets the detail.
// The detail each car got (0 best) and its distance from the camera, when it changes, at most every 2 s.
// The car detail table of the camera's view set (+0xD04, chosen by the camera code): the metric at
// which each level starts (+0xC04 + set * 0x20, 8 floats) and how many cars may have each level
// (+0xB04 + set * 0x20, 8 ints; SelectLods gives a car the next coarser level when its own is
// used up). Logged once per set.
void LogCarTable(const void* self) {
    static int loggedSet = -1;
    const BYTE* manager = static_cast<const BYTE*>(self);
    const int set = *reinterpret_cast<const int*>(manager + 0xD04);
    if(set == loggedSet || set < 0 || set > 64) return;
    loggedSet = set;
    const float* start = reinterpret_cast<const float*>(manager + 0xC04 + set * 0x20);
    const int* count = reinterpret_cast<const int*>(manager + 0xB04 + set * 0x20);
    Log("stereo: car detail table, view set %d: level starts %.1f %.1f %.1f %.1f %.1f %.1f %.1f %.1f; cars per level %d %d %d %d %d %d %d %d; forced level %d",
        set, start[0], start[1], start[2], start[3], start[4], start[5], start[6], start[7],
        count[0], count[1], count[2], count[3], count[4], count[5], count[6], count[7], *reinterpret_cast<const int*>(manager + 0xB00));
    char line[256]{};
    int length = 0;
    const int cars = (std::min)(*reinterpret_cast<const int*>(manager + 0x38), 11);
    for(int i = 0; i < cars && length < 220; ++i) {
        const BYTE* car = *reinterpret_cast<BYTE* const*>(manager + 0x690 + i * 4);
        if(!car) { length += sprintf_s(line + length, sizeof line - length, " -"); continue; }
        unsigned meshes = 0;
        for(int level = 0; level < 8; ++level)
            if(*reinterpret_cast<void* const*>(car + 0xE0 + level * 4)) meshes |= 1u << level;
        length += sprintf_s(line + length, sizeof line - length, " %d-%d/%02x", *reinterpret_cast<const int*>(car + 0x1E4), *reinterpret_cast<const int*>(car + 0x1E0), meshes);
    }
    Log("stereo: car models (best-worst level / levels with a mesh):%s", line);
}

void LogCarLevels(void* self) {
    LogCarTable(self);
    {
        static char logged[64];
        static ULONGLONG loggedAt = 0;
        const BYTE* manager = static_cast<const BYTE*>(self);
        const int cars = (std::min)(*reinterpret_cast<const int*>(manager + 0x38), 11);
        char line[400]{}, levels[64]{};
        int length = 0, levelLength = 0;
        const float* from = reinterpret_cast<const float*>(manager + 0xA90); // the camera, for the distances
        for(int i = 0; i < cars && length < 360; ++i) {
            const BYTE* car = *reinterpret_cast<BYTE* const*>(manager + 0x690 + i * 4);
            const float* at = car ? reinterpret_cast<const float*>(car + 0x70) : from;
            const float distance = std::sqrt((at[0] - from[0]) * (at[0] - from[0]) + (at[1] - from[1]) * (at[1] - from[1]) + (at[2] - from[2]) * (at[2] - from[2]));
            const int level = *reinterpret_cast<const int*>(manager + 0xAA4 + i * 4);
            // The model the car shows (+0x1E8, its meshes per level at +0xE0): "!" when it has none.
            const int shown = car ? *reinterpret_cast<const int*>(car + 0x1E8) : -1;
            const bool mesh = car && shown >= 0 && shown < 16 && *reinterpret_cast<void* const*>(car + 0xE0 + shown * 4);
            length += sprintf_s(line + length, sizeof line - length, " %d%s(%.0fm)", level, mesh || !car ? "" : "!", distance);
            levelLength += sprintf_s(levels + levelLength, sizeof levels - levelLength, "%d", level);
        }
        if(strcmp(levels, logged) && GetTickCount64() - loggedAt > 2000) {
            strcpy_s(logged, levels);
            loggedAt = GetTickCount64();
            Log("stereo: car detail levels:%s", line);
        }
    }
}

#ifdef DIRT1VR_TEST_HOOKS
// DIRT1VR_TEST_NO_CAR_FIX=1: the game's own choice of which cars are shown and how detailed (0.2.3).
const bool noCarFix = [] { char v[4]{}; return GetEnvironmentVariableA("DIRT1VR_TEST_NO_CAR_FIX", v, 4) && v[0] == '1'; }();
#else
constexpr bool noCarFix = false;
#endif
// Nearby opponents keep their best model (as DiRT2VR and GRID2VR do): in VR a car within 30 m of
// the camera (until it is 40 m away again) gets its best level (+0x1E4), whatever the budgets
// handed out. The others keep the distance choice above.
void __fastcall HookApplyLods(void* self, void*) {
    if(GetConfig().carLod && !noCarFix && GetTickCount64() - lastStereoTick <= 1000) {
        static bool close[11]{};
        static const void* closeCar[11]{};
        BYTE* manager = static_cast<BYTE*>(self);
        const int cars = (std::min)(*reinterpret_cast<const int*>(manager + 0x38), 11);
        const float* from = reinterpret_cast<const float*>(manager + 0xA90);
        int kept = 0;
        for(int i = 0; i < cars; ++i) {
            const BYTE* car = *reinterpret_cast<BYTE* const*>(manager + 0x690 + i * 4);
            if(!car) { close[i] = false; closeCar[i] = nullptr; continue; }
            const float* at = reinterpret_cast<const float*>(car + 0x70);
            float squared = 0;
            bool finite = true;
            for(int k = 0; k < 3; ++k) {
                const float d = at[k] - from[k];
                finite = finite && std::isfinite(d);
                squared += d * d;
            }
            const bool was = closeCar[i] == car && close[i];
            const float range = was ? 40.0f : 30.0f;
            close[i] = finite && squared <= range * range;
            closeCar[i] = car;
            const int best = *reinterpret_cast<const int*>(car + 0x1E4), worst = *reinterpret_cast<const int*>(car + 0x1E0);
            int& level = *reinterpret_cast<int*>(manager + 0xAA4 + i * 4);
            if(close[i] && best >= 0 && best <= worst && level > best && level <= worst) {
                level = best;
                ++kept;
            }
        }
        static unsigned logged = 0;
        if(kept && logged++ == 0) Log("stereo: nearby cars keep their best model in VR (within 30 m; %d now)", kept);
    }
    realApplyLods(self, nullptr);
}

// The head's view x projection, as the scene's culling last used it (HookCull), for the cars' own
// view test: the race camera's main pass hides each car outside the game's forward frustum (its
// meshes are then skipped for the pass, and the eyes draw what the pass kept), so cars beside and
// behind vanished in VR while the scenery stayed.
alignas(16) float headViewProjection[16]{};
BYTE* headViewCamera{};
ULONGLONG headViewTick = 0;
unsigned headViewTests = 0;

#ifdef DIRT1VR_TEST_HOOKS
// The crew check (with the car check): in each stereo frame, did the main pass draw the player's
// driver and co-driver, at which level, and were they in an eye's view.
struct CrewCheck {
    const BYTE* node[2]{};       // the player's driver (+0xF4) and co-driver (+0xF8) (InCarCharacterModelNode)
    bool drawn[2]{};
    int level[2]{-1, -1};
    unsigned long long inView = 0, notDrawn = 0, frames = 0, notBest = 0;
    int details = 0;
} crewCheck;
#endif
#ifdef DIRT1VR_TEST_HOOKS
// ---- the car check (test builds; DIRT1VR_TEST_CAR_CHECK=1) ----
// Per frame and per eye, for every opponent: is it inside the eye's view, did the race camera's main
// pass put its model into the draw list (both eyes draw that list), and at which level. Failures: a
// car inside an eye's view (two frames running) that is not in the list ("not drawn"), a car within
// 28 m that is not at its best level ("not best"), and a car whose level changed from one frame to
// the next while within 28 m ("changed").
using GeometryVisitFn = uint32_t(__fastcall*)(void* node, void* edx, void* a, BYTE* context);
GeometryVisitFn realGeometryVisit{};
struct CarCheck {
    bool on = false;
    const void* owner[4096]{};   // geometry node -> car slot * 8 + level, hashed
    short slotLevel[4096]{};
    ULONGLONG mapTick = 0;
    unsigned queued[11]{};       // this pass: bit per level put into the draw list
    int tests = 0;               // this pass: cars tested for the view
    bool passSeen = false;
    int lastLevel[11]{};
    bool wasSeen[11]{};          // in an eye's view the frame before (the culling works a frame behind)
    bool wasNear[11]{};          // drawn within 28 m the frame before
    const void* lastCar[11]{};
    unsigned long long frames = 0, noPass = 0, inView = 0, notDrawn = 0, nearby = 0, notBest = 0, changed = 0;
    ULONGLONG logTick = 0;
    int details = 0;
} carCheck;
unsigned Hash(const void* p) { return unsigned((uintptr_t(p) >> 4) * 2654435761u) >> 20; }
void MapCarNodes(const BYTE* node, short value, int depth) {
    for(int n = 0; node && n < 64; ++n, node = *reinterpret_cast<BYTE* const*>(node + 0x30)) {
        unsigned h = Hash(node);
        for(int k = 0; k < 32; ++k, h = (h + 1) & 4095)
            if(!carCheck.owner[h] || carCheck.owner[h] == node) { carCheck.owner[h] = node; carCheck.slotLevel[h] = value; break; }
        if(depth < 6) MapCarNodes(*reinterpret_cast<BYTE* const*>(node + 0x2C), value, depth + 1);
    }
}
void MapCars(BYTE* manager) {
    memset(carCheck.owner, 0, sizeof carCheck.owner);
    const int cars = (std::min)(*reinterpret_cast<const int*>(manager + 0x38), 11);
    for(int i = 0; i < cars; ++i)
        if(const BYTE* car = *reinterpret_cast<BYTE* const*>(manager + 0x690 + i * 4))
            for(int level = 0; level < 8; ++level)
                if(const BYTE* mesh = *reinterpret_cast<BYTE* const*>(car + 0xE0 + level * 4))
                    MapCarNodes(*reinterpret_cast<BYTE* const*>(mesh + 0x2C), short(i * 8 + level), 0);
}
unsigned long long geometryVisits = 0, geometryFrames = 0;
uint32_t __fastcall HookGeometryVisit(void* node, void*, void* a, BYTE* context) {
    if(context && *reinterpret_cast<const int*>(context + 0x28) == 0x400 && headViewCamera && *reinterpret_cast<BYTE**>(context + 0x24) == headViewCamera &&
       static_cast<const BYTE*>(node)[0x3E])
        ++geometryVisits;
    if(carCheck.on && context && *reinterpret_cast<const int*>(context + 0x28) == 0x400 && headViewCamera &&
       *reinterpret_cast<BYTE**>(context + 0x24) == headViewCamera && static_cast<const BYTE*>(node)[0x3E]) {
        unsigned h = Hash(node);
        for(int k = 0; k < 32 && carCheck.owner[h]; ++k, h = (h + 1) & 4095)
            if(carCheck.owner[h] == node) { carCheck.queued[carCheck.slotLevel[h] / 8] |= 1u << (carCheck.slotLevel[h] % 8); break; }
        carCheck.passSeen = true;
    }
    return realGeometryVisit(node, nullptr, a, context);
}
// Before the eye passes: judge the last main pass against both eyes' views.
void CheckCars(const float* headWorld) {
    BYTE* manager = static_cast<BYTE*>(carManager);
    if(!carCheck.on || !manager) return;
    if(GetTickCount64() - carCheck.mapTick >= 1000) { MapCars(manager); carCheck.mapTick = GetTickCount64(); }
    ++carCheck.frames;
    if(!carCheck.passSeen) { ++carCheck.noPass; return; }
    const int cars = (std::min)(*reinterpret_cast<const int*>(manager + 0x38), 11);
    const float* from = reinterpret_cast<const float*>(manager + 0xA90);
    float eyeWorlds[2][16];
    for(int e = 0; e < 2; ++e) MultiplyRows(eyes[e].eyePose, headWorld, eyeWorlds[e]);
    {
        // The field's pace (for the direct start's difficulty check): the opponents' mean speed every 5 s.
        static float last[11][3]{};
        static ULONGLONG paceTick = 0;
        const ULONGLONG now = GetTickCount64();
        if(now - paceTick >= 5000) {
            double sum = 0;
            int n = 0;
            for(int i = 1; i < cars; ++i) {
                const BYTE* car = *reinterpret_cast<BYTE* const*>(manager + 0x690 + i * 4);
                if(!car) continue;
                const float* p = reinterpret_cast<const float*>(car + 0x70);
                if(paceTick) {
                    const float dx = p[0] - last[i][0], dy = p[1] - last[i][1], dz = p[2] - last[i][2];
                    sum += sqrt(double(dx) * dx + double(dy) * dy + double(dz) * dz);
                    ++n;
                }
                memcpy(last[i], p, sizeof last[i]);
            }
            if(n && paceTick) Log("car check: field pace %.1f km/h (%d opponents, %.1f s)", sum / n / ((now - paceTick) / 1000.0) * 3.6, n, (now - paceTick) / 1000.0);
            paceTick = now;
        }
    }
    for(int i = 1; i < cars; ++i) {
        const BYTE* car = *reinterpret_cast<BYTE* const*>(manager + 0x690 + i * 4);
        if(!car) continue;
        const float* p = reinterpret_cast<const float*>(car + 0x70);
        const unsigned levels = carCheck.queued[i];
        const char* failure = nullptr;
        bool seen = false;
        for(int e = 0; e < 2 && !seen; ++e) {
            const float* w = eyeWorlds[e];
            const float d[3] = {p[0] - w[12], p[1] - w[13], p[2] - w[14]};
            const float x = d[0] * w[0] + d[1] * w[1] + d[2] * w[2], y = d[0] * w[4] + d[1] * w[5] + d[2] * w[6];
            const float z = -(d[0] * w[8] + d[1] * w[9] + d[2] * w[10]);
            constexpr float r = 3.0f; // a car's half length, and some
            seen = z > r + 0.5f && z < 400 && x - r >= eyes[e].tanLeft * z && x + r <= eyes[e].tanRight * z &&
                   y - r >= eyes[e].tanDown * z && y + r <= eyes[e].tanUp * z;
        }
        const bool seenBefore = carCheck.wasSeen[i];
        carCheck.wasSeen[i] = seen;
        if(seen && seenBefore) {
            ++carCheck.inView;
            if(!levels) { ++carCheck.notDrawn; failure = "not drawn"; }
        }
        float squared = 0;
        for(int k = 0; k < 3; ++k) squared += (p[k] - from[k]) * (p[k] - from[k]);
        const int best = *reinterpret_cast<const int*>(car + 0x1E4);
        int level = -1;
        for(int l = 0; l < 8; ++l) if(levels & (1u << l)) { level = l; break; }
        const bool close = squared <= 28.0f * 28.0f && levels;
        if(close) {
            ++carCheck.nearby;
            if(level != best) { ++carCheck.notBest; failure = "not best"; }
            else if(carCheck.wasNear[i] && carCheck.lastCar[i] == car && carCheck.lastLevel[i] != level) { ++carCheck.changed; failure = "changed"; }
        }
        carCheck.wasNear[i] = close;
        if(levels) { carCheck.lastLevel[i] = level; carCheck.lastCar[i] = car; }
        if(failure && carCheck.details < 40) {
            ++carCheck.details;
            Log("car check: frame %ld car %d %s (%.0f m, in view %d, levels drawn %02x, best %d; shown level %d, shown %d, %d cars tested, chosen %d)",
                GetCounters().presents, i, failure, std::sqrt(squared), seen ? 1 : 0, levels, best, *reinterpret_cast<const int*>(car + 0x1E8),
                car[0x1EC], carCheck.tests, *reinterpret_cast<const int*>(manager + 0xAA4 + i * 4));
        }
    }
    // The crew: inside an eye's view (two frames running), drawn by the main pass at the best level.
    for(int k = 0; k < 2; ++k) {
        static bool crewSeen[2]{};
        const BYTE* node = crewCheck.node[k];
        if(!node || !node[0x3E]) continue; // none, or turned off by the game (the driver in the dashboard view)
        ++crewCheck.frames;
        // The node's origin is at the seat: test the shoulders and head, 1.1 m up its up axis (+0x90).
        const float* origin = reinterpret_cast<const float*>(node + 0xB0);
        const float* up = reinterpret_cast<const float*>(node + 0x90);
        const float p[3] = {origin[0] + 1.1f * up[0], origin[1] + 1.1f * up[1], origin[2] + 1.1f * up[2]};
        bool seen = false;
        for(int e = 0; e < 2 && !seen; ++e) {
            const float* w = eyeWorlds[e];
            const float d[3] = {p[0] - w[12], p[1] - w[13], p[2] - w[14]};
            const float x = d[0] * w[0] + d[1] * w[1] + d[2] * w[2], y = d[0] * w[4] + d[1] * w[5] + d[2] * w[6];
            const float z = -(d[0] * w[8] + d[1] * w[9] + d[2] * w[10]);
            seen = z > 0.2f && x >= eyes[e].tanLeft * z && x <= eyes[e].tanRight * z && y >= eyes[e].tanDown * z && y <= eyes[e].tanUp * z;
        }
        const bool before = crewSeen[k];
        crewSeen[k] = seen;
        if(seen && before) {
            ++crewCheck.inView;
            int best = 0;
            while(best < 5 && !*reinterpret_cast<void* const*>(node + 0x140 + best * 4)) ++best;
            const char* failure = !crewCheck.drawn[k] ? "not drawn" : crewCheck.level[k] != best ? "not best" : nullptr;
            if(!crewCheck.drawn[k]) ++crewCheck.notDrawn;
            else if(crewCheck.level[k] != best) ++crewCheck.notBest;
            if(failure && crewCheck.details++ < 20)
                Log("crew check: frame %ld %s %s (level %d, best %d)", GetCounters().presents, k ? "driver" : "co-driver", failure, crewCheck.level[k], best);
        }
        crewCheck.drawn[k] = false;
        crewCheck.level[k] = -1;
    }
    memset(carCheck.queued, 0, sizeof carCheck.queued);
    carCheck.passSeen = false;
    carCheck.tests = 0;
    if(GetTickCount64() - carCheck.logTick >= 5000) {
        carCheck.logTick = GetTickCount64();
        Log("car check: frames %llu (no main pass %llu), cars in an eye's view (2 frames) %llu, not drawn %llu; within 28 m %llu, not best %llu, changed %llu",
            carCheck.frames, carCheck.noPass, carCheck.inView, carCheck.notDrawn, carCheck.nearby, carCheck.notBest, carCheck.changed);
        Log("crew check: frames %llu, driver or co-driver in an eye's view (2 frames) %llu, not drawn %llu, not best %llu",
            crewCheck.frames, crewCheck.inView, crewCheck.notDrawn, crewCheck.notBest);
    }
}
#endif

// The main pass's walk with the head's view: the camera's view x projection is the head's (as the
// scene's culling last used it, HookCull) while the pass is walked, so every node's own view test
// (and the pass's frustum, +0x30) is the head's, not the game's forward view. The projection
// (+0x110, the pass's +0x70) stays the game's: sizes on screen, and the detail chosen by them, too.
#ifdef DIRT1VR_TEST_HOOKS
// DIRT1VR_TEST_NO_DETAIL_FIX=1: the main pass walked with the game's forward view (0.2.19).
const bool noDetailFix = [] { char v[4]{}; return GetEnvironmentVariableA("DIRT1VR_TEST_NO_DETAIL_FIX", v, 4) && v[0] == '1'; }();

#else
constexpr bool noDetailFix = false;
#endif
unsigned passWalks = 0;
uint32_t __fastcall HookPassWalk(BYTE* pass, void*, void* scene, void* callback) {
    BYTE* cam = pass ? *reinterpret_cast<BYTE**>(pass + 0x24) : nullptr;
    if(!noDetailFix && cam && cam == headViewCamera && eye < 0 && *reinterpret_cast<const int*>(pass + 0x28) == 0x400 &&
       GetTickCount64() - headViewTick <= 500 && GetTickCount64() - lastStereoTick <= 1000) {
        alignas(16) float saved[16];
        memcpy(saved, cam + 0x190, sizeof saved);
        memcpy(cam + 0x190, headViewProjection, sizeof saved);
        const uint32_t result = realPassWalk(pass, nullptr, scene, callback);
        memcpy(cam + 0x190, saved, sizeof saved);
        if(++passWalks == 1) Log("stereo: the main pass walks the scene with the head's view (trackside objects' own view tests)");
        return result;
    }
    return realPassWalk(pass, nullptr, scene, callback);
}

uint32_t __fastcall HookCarViewTest(void* self, void*, void* scene, BYTE* context) {
    BYTE* cam = context ? *reinterpret_cast<BYTE**>(context + 0x24) : nullptr;
    if(!noCarFix && cam && cam == headViewCamera && *reinterpret_cast<const int*>(context + 0x28) == 0x400 && GetTickCount64() - headViewTick <= 500 &&
       GetTickCount64() - lastStereoTick <= 1000) {
        alignas(16) float saved[16];
        memcpy(saved, context + 0x30, sizeof saved);
        memcpy(context + 0x30, headViewProjection, sizeof saved);
        const uint32_t result = realCarViewTest(self, nullptr, scene, context);
        memcpy(context + 0x30, saved, sizeof saved);
        if(++headViewTests == 1) Log("stereo: cars are shown or hidden for the head's view (not the game's forward view)");
#ifdef DIRT1VR_TEST_HOOKS
        ++carCheck.tests;
#endif
        return result;
    }
    return realCarViewTest(self, nullptr, scene, context);
}

// Characters within this distance of the camera, and the player's own crew, keep their best model.
// The player's driver [0] and co-driver [1] (InCarCharacterModelNode), from the detail choice.
BYTE* crewNode[2]{};

uint32_t __fastcall HookCharacterLods(void* self, void*, void* view) {
    const uint32_t result = realCharacterLods(self, nullptr, view);
    BYTE* manager = static_cast<BYTE*>(self);
    for(int k = 0; k < 2; ++k) {
        const BYTE* entry = *reinterpret_cast<BYTE* const*>(manager + 0xF4 + k * 4);
        crewNode[k] = entry ? *reinterpret_cast<BYTE* const*>(entry + 0x14) : nullptr;
    }
#ifdef DIRT1VR_TEST_HOOKS
    for(int k = 0; k < 2; ++k)
        if(const BYTE* entry = *reinterpret_cast<BYTE* const*>(manager + 0xF4 + k * 4)) crewCheck.node[k] = *reinterpret_cast<BYTE* const*>(entry + 0x14);
#endif
    if(noCarFix || !GetConfig().carLod || GetTickCount64() - lastStereoTick > 1000) return result;
    BYTE** begin = *reinterpret_cast<BYTE***>(manager + 0xC8);
    BYTE** end = *reinterpret_cast<BYTE***>(manager + 0xCC);
    if(!begin || end < begin || end - begin > 64) return result;
    const BYTE* driver = *reinterpret_cast<BYTE* const*>(manager + 0xF4);
    const BYTE* codriver = *reinterpret_cast<BYTE* const*>(manager + 0xF8);
    const float* cameraAt = carManager ? reinterpret_cast<const float*>(static_cast<BYTE*>(carManager) + 0xA90) : nullptr;
    static const BYTE* close[64]{};
    int raised = 0;
    for(BYTE** it = begin; it < end; ++it) {
        BYTE* entry = *it;
        BYTE* node = entry ? *reinterpret_cast<BYTE**>(entry + 0x14) : nullptr;
        if(!node) continue;
        const size_t i = size_t(it - begin);
        bool keep = entry == driver || entry == codriver;
        if(!keep && cameraAt) {
            const float* at = reinterpret_cast<const float*>(node + 0xB0); // its world matrix (+0x80), position row
            float squared = 0;
            for(int k = 0; k < 3; ++k) squared += (at[k] - cameraAt[k]) * (at[k] - cameraAt[k]);
            const float range = close[i] == entry ? 40.0f : 30.0f;
            keep = std::isfinite(squared) && squared <= range * range;
            close[i] = keep ? entry : nullptr;
        }
        if(!keep) continue;
        int best = 0;
        while(best < 5 && !*reinterpret_cast<void**>(node + 0x140 + best * 4)) ++best;
        if(best >= 5 || *reinterpret_cast<const int*>(node + 0x154) == best) continue;
        reinterpret_cast<void(__fastcall*)(void*, void*, int)>(kCharacterSetLevel)(node, nullptr, best);
        *reinterpret_cast<int*>(entry + 0x28) = best;
        ++raised;
    }
    static unsigned logged = 0;
    if(raised && logged++ == 0) Log("stereo: your driver and co-driver (and characters within 30 m) keep their best model in VR");
    return result;
}

// The characters' own view test in the main pass: the head's view, as for the cars.
uint32_t __fastcall HookCharacterVisit(void* self, void*, void* a, BYTE* context) {
    // Hide the driver or co-driver (the launcher's choice) in stereo: the visit's own "turned off"
    // flag (+0x3E, as the game does for the driver in its dashboard view) for this pass only.
    const Config& config = GetConfig();
    if((config.hideDriver || config.hideCodriver) && self && GetTickCount64() - lastStereoTick <= 1000 &&
       ((self == crewNode[0] && config.hideDriver) || (self == crewNode[1] && config.hideCodriver))) {
        BYTE& enabled = static_cast<BYTE*>(self)[0x3E];
        const BYTE was = enabled;
        enabled = 0;
        const uint32_t result = realCharacterVisit(self, nullptr, a, context);
        enabled = was;
        static unsigned logged[2]{};
        const int k = self == crewNode[1];
        if(logged[k]++ == 0) Log("stereo: your %s is hidden in VR", k ? "co-driver" : "driver");
        return result;
    }
    BYTE* cam = context ? *reinterpret_cast<BYTE**>(context + 0x24) : nullptr;
    const bool main = cam && cam == headViewCamera && *reinterpret_cast<const int*>(context + 0x28) == 0x400;
    uint32_t result;
    if(!noCarFix && main && GetTickCount64() - headViewTick <= 500 && GetTickCount64() - lastStereoTick <= 1000) {
        alignas(16) float saved[16];
        memcpy(saved, context + 0x30, sizeof saved);
        memcpy(context + 0x30, headViewProjection, sizeof saved);
        result = realCharacterVisit(self, nullptr, a, context);
        memcpy(context + 0x30, saved, sizeof saved);
        static unsigned logged = 0;
        if(logged++ == 0) Log("stereo: the in-car characters are drawn for the head's view (not the game's forward view)");
    } else {
        result = realCharacterVisit(self, nullptr, a, context);
    }
#ifdef DIRT1VR_TEST_HOOKS
    if(main)
        for(int k = 0; k < 2; ++k)
            if(self == crewCheck.node[k]) {
                crewCheck.drawn[k] = static_cast<const BYTE*>(self)[0x3D] != 0;
                crewCheck.level[k] = *reinterpret_cast<const int*>(static_cast<const BYTE*>(self) + 0x154);
            }
#endif
    return result;
}

uint32_t __fastcall HookSelectLods(void* self, void*, const float* viewProjection, float fov, float farPlane, uint32_t a, uint32_t b) {
    carManager = self;
    if(!GetConfig().carLod) {
        const uint32_t result = realSelectLods(self, nullptr, viewProjection, fov, farPlane, a, b);
        if(GetTickCount64() - lastStereoTick <= 1000) LogCarLevels(self); // the game's own choice, for comparison
        return result;
    }
    static unsigned calls = 0;
    if(++calls == 1)
        Log("stereo: car detail selection #%u from %08x (camera node %d, stereo %d)", calls, unsigned(uintptr_t(_ReturnAddress())),
            viewProjection && IsCameraNode(reinterpret_cast<const BYTE*>(viewProjection) - 0x190) ? 1 : 0,
            GetTickCount64() - lastStereoTick <= 1000 ? 1 : 0);
    if(!viewProjection || GetTickCount64() - lastStereoTick > 1000)
        return realSelectLods(self, nullptr, viewProjection, fov, farPlane, a, b);
    // A "view-projection" whose frustum holds the whole track: an orthographic box 200 km wide
    // around the world's origin (DiRT builds the planes from the box's corners, 0x8E74E0; depth
    // runs against world z, as in the game's own matrices, so the planes face inwards). No car is
    // then culled (its metric would be the far plane: the coarsest model) or taken as partly out of
    // view (its distance times 1.5 or 4): each car's detail follows its distance from the camera
    // (+0xA90) alone, the same whichever way the head turns.
    constexpr float kScale = 1e-5f; // 1 / 100 km
    alignas(16) static float box[16];
    memset(box, 0, sizeof box);
    box[0] = box[5] = kScale;
    box[10] = -0.5f * kScale;
    box[14] = 0.5f;
    box[15] = 1;
    if(++lodWidened == 1) Log("stereo: car detail chosen by distance only in VR (no car culled or penalised for where the view points)");
    const uint32_t result = realSelectLods(self, nullptr, box, fov, farPlane, a, b);
    LogCarLevels(self);
    return result;
}

// ---- the scene's culling: for the head ----
using CullFn = uint32_t(__fastcall*)(void* scene, void* edx, BYTE* context, void* out);
CullFn realCull[3]{};
volatile bool cullValid = false; // set after the eye passes, read by the next frame's scene prepare
ULONGLONG cullTick = 0;          // when cullValid was last set
float cullPose[16]{};          // the head (between the eyes) in the game camera's frame, last stereo frame
float cullFov = 0, cullAspect = 0;
// Photo Mode (photo_mode.cpp): the free camera of the last frame drawn, which the scene's culling
// takes in place of the game's camera (in 3D turned with the head as above; drawn flat, as it is).
bool cullPhoto = false, cullPhotoFlat = false;
float cullPhotoWorld[16]{}, cullPhotoFov = 0;
ULONGLONG cullPhotoTick = 0;
unsigned cullCalls = 0;
#ifdef DIRT1VR_TEST_HOOKS
// The cull check (test builds): does each eye's view lie inside the view the scene's objects were
// chosen for this frame (the last head cull before the eye passes)? Corner directions only.
float cullUsedWorld[16]{}, cullUsedTanX = 0, cullUsedTanY = 0;
ULONGLONG cullUsedAge = 0; unsigned cullUsedFrames = 0, cullOutsideLogged = 0, cullPoseFrame = 0;
bool cullUsed = false;
struct CullCheck {
    unsigned long long frames = 0, outside = 0;
    float worst = 0;
    ULONGLONG tick = 0;
} cullCheck;

void CheckEyeInCull(const vr::Eye& e, const float* world) {
    if(!cullUsed || cullUsedTanX <= 0) return;
    float over = 0;
    const float xs[2] = {e.tanLeft, e.tanRight}, ys[2] = {e.tanDown, e.tanUp};
    for(float lx : xs)
        for(float ly : ys) {
            float d[3];
            for(int c = 0; c < 3; ++c) d[c] = lx * world[c] + ly * world[4 + c] - world[8 + c];
            const float cx = d[0] * cullUsedWorld[0] + d[1] * cullUsedWorld[1] + d[2] * cullUsedWorld[2];
            const float cy = d[0] * cullUsedWorld[4] + d[1] * cullUsedWorld[5] + d[2] * cullUsedWorld[6];
            const float f = -(d[0] * cullUsedWorld[8] + d[1] * cullUsedWorld[9] + d[2] * cullUsedWorld[10]);
            if(f <= 0) { over = (std::max)(over, 90.0f); continue; }
            const float ax = std::atan(std::fabs(cx) / f) - std::atan(cullUsedTanX);
            const float ay = std::atan(std::fabs(cy) / f) - std::atan(cullUsedTanY);
            over = (std::max)({over, ax * 57.2958f, ay * 57.2958f});
        }
    if(over > 0.01f) {
        ++cullCheck.outside;
        cullCheck.worst = (std::max)(cullCheck.worst, over);
        if(++cullOutsideLogged <= 12)
            Log("cull check: eye %.1f deg past the culling view; its pose %llu ms old (%u stereo frames)", over, cullUsedAge, cullUsedFrames);
    }
}
#endif

// After the eye passes: what the next frame's culling should cover.
void BuildCullPose() {
    float tanX = 0, tanY = 0;
    for(const vr::Eye& e : eyes) {
        tanX = (std::max)({tanX, std::fabs(e.tanLeft), std::fabs(e.tanRight)});
        tanY = (std::max)({tanY, std::fabs(e.tanUp), std::fabs(e.tanDown)});
    }
    if(tanX <= 0 || tanY <= 0) return;
#ifdef DIRT1VR_TEST_HOOKS
    static const float marginDegrees = [] { char v[8]{}; return GetEnvironmentVariableA("DIRT1VR_TEST_CULL_MARGIN", v, 8) ? float(atof(v)) : float(kCullMarginDegrees); }();
#else
    constexpr float marginDegrees = kCullMarginDegrees;
#endif
    const float margin = marginDegrees * 3.14159265f / 180;
    const float halfX = (std::min)(std::atan(tanX) + margin, 1.45f), halfY = (std::min)(std::atan(tanY) + margin, 1.45f);
    memcpy(cullPose, eyes[0].eyePose, sizeof cullPose);
    for(int i = 12; i < 15; ++i) cullPose[i] = (eyes[0].eyePose[i] + eyes[1].eyePose[i]) * 0.5f;
    cullCamera = camera;
    cullFov = 2 * halfY * 180 / 3.14159265f;
    cullAspect = std::tan(halfX) / std::tan(halfY);
    cullValid = true;
    cullTick = GetTickCount64();
#ifdef DIRT1VR_TEST_HOOKS
    cullPoseFrame = stereoFrames;
#endif
}

template <int N> uint32_t __fastcall HookCull(void* scene, void*, BYTE* context, void* out) {
    BYTE* cam = nullptr;
    int kind = 0;
    __try {
        cam = *reinterpret_cast<BYTE**>(context + 0x24);
        kind = *reinterpret_cast<const int*>(context + 0x28);
    } __except(EXCEPTION_EXECUTE_HANDLER) {
    }
    // Only the main pass (0x400). With the car's reflections on (reflections faces > 0, as DiRT's
    // own defaults have it), the race camera's scene is culled for a second pass first (0x402, the
    // reflection's); given the head's view as well, the car's interior and the track near it were
    // missing from the eyes.
    if(kind != 0x400) cam = nullptr;
    const bool photo = cullPhoto && cam && cam == cullCamera && eye < 0 && GetTickCount64() - cullPhotoTick <= 500 && (cullPhotoFlat || cullValid);
    // Only the race's main camera, outside the eye passes, while the race is in 3D (or Photo Mode's).
    if(!photo && (!cam || cam != cullCamera || eye >= 0 || !cullValid || !GetConfig().cullHead || shownView != View::InCar && !GetConfig().stereoOutside))
        return realCull[N](scene, nullptr, context, out);
    BYTE saved[kSavedEnd - kSavedBegin];
    memcpy(saved, cam + kSavedBegin, sizeof saved);
    float world[16];
    if(photo && cullPhotoFlat) memcpy(world, cullPhotoWorld, sizeof world);
    else MultiplyRows(cullPose, photo ? cullPhotoWorld : reinterpret_cast<const float*>(cam + kWorld), world);
    memcpy(cam + kWorld, world, sizeof world);
    if(photo && cullPhotoFlat) *reinterpret_cast<float*>(cam + kFov) = cullPhotoFov;
    else {
        *reinterpret_cast<float*>(cam + kFov) = cullFov;
        *reinterpret_cast<float*>(cam + kAspect) = cullAspect;
    }
    realUpdateProjection(cam, nullptr);
    realUpdateView(cam, nullptr);
#ifdef DIRT1VR_TEST_HOOKS
    memcpy(cullUsedWorld, world, sizeof cullUsedWorld);
    cullUsedTanY = std::tan(*reinterpret_cast<const float*>(cam + kFov) * 0.5f * 3.14159265f / 180);
    cullUsedTanX = cullUsedTanY * *reinterpret_cast<const float*>(cam + kAspect);
    if(const float* P = reinterpret_cast<const float*>(cam + kProjection); P[0] > 0 && P[5] > 0)
        cullUsedTanX = 1 / P[0], cullUsedTanY = 1 / P[5]; // the projection the game built
    cullUsed = true;
    cullUsedAge = GetTickCount64() - cullTick;
    cullUsedFrames = stereoFrames - cullPoseFrame;
#endif
    memcpy(headViewProjection, cam + 0x190, sizeof headViewProjection);
    headViewCamera = cam;
    headViewTick = GetTickCount64();
    const uint32_t result = realCull[N](scene, nullptr, context, out);
    memcpy(cam + kSavedBegin, saved, sizeof saved);
    if(++cullCalls == 1)
        Log("stereo: the scene's objects are chosen for the head's view (%.0f deg high, aspect %.2f)", cullFov, cullAspect);
    return result;
}

// In the eye passes the race HUD is not drawn into the eyes: it is drawn once, after them, into its
// own image (DrawHud).
uint32_t __fastcall HookRenderPlugin(void* manager, void*, void* plugin) {
    if(flatPhoto && GetCurrentThreadId() == drawThread && reinterpret_cast<uintptr_t>(_ReturnAddress()) == kOsdRenderReturn) return 0;
    if(!GetConfig().vr && reinterpret_cast<uintptr_t>(_ReturnAddress()) == kOsdRenderReturn) photo::BeforeHud(ObservedDevice());
    if(eye >= 0 && GetCurrentThreadId() == drawThread && reinterpret_cast<uintptr_t>(_ReturnAddress()) == kOsdRenderReturn) {
        hudManager = manager;
        hudPlugin = plugin;
        return 0;
    }
    return realRenderPlugin(manager, nullptr, plugin);
}

uint32_t __fastcall HookFeRender(void* renderer, void*) {
    if(flatPhoto && GetCurrentThreadId() == drawThread && reinterpret_cast<uintptr_t>(_ReturnAddress()) == kFeRenderReturn) return 0;
    if(eye >= 0 && GetCurrentThreadId() == drawThread && reinterpret_cast<uintptr_t>(_ReturnAddress()) == kFeRenderReturn) {
        feRenderer = renderer;
        return 0;
    }
    return realFeRender(renderer, nullptr);
}

void DrawHud(IDirect3DDevice9* device) {
    void* manager = hudManager;
    void* plugin = hudPlugin;
    void* fe = feRenderer;
    hudManager = hudPlugin = feRenderer = nullptr;
    if(!plugin && !fe) return;
    IDirect3DSurface9* back{};
    D3DSURFACE_DESC desc{};
    if(SUCCEEDED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back))) {
        back->GetDesc(&desc);
        back->Release();
    }
    IDirect3DSurface9* hud = vr::HudTarget(device, desc.Width, desc.Height);
    if(!hud) {
        if(++hudFailures <= 3) Log("stereo: no HUD image (%ux%u); the HUD is not shown", desc.Width, desc.Height);
        return;
    }
    IDirect3DSurface9 *savedTarget{}, *savedDepth{};
    D3DVIEWPORT9 savedViewport{};
    device->GetRenderTarget(0, &savedTarget);
    device->GetDepthStencilSurface(&savedDepth);
    device->GetViewport(&savedViewport);
    device->SetRenderTarget(0, hud);
    device->SetDepthStencilSurface(nullptr);
    device->Clear(0, nullptr, D3DCLEAR_TARGET, 0, 1, 0);
    if(plugin) realRenderPlugin(manager, nullptr, plugin);
    if(fe) realFeRender(fe, nullptr);
    device->SetRenderTarget(0, savedTarget);
    device->SetDepthStencilSurface(savedDepth);
    device->SetViewport(&savedViewport);
    if(savedTarget) savedTarget->Release();
    if(savedDepth) savedDepth->Release();
    vr::MarkHudFrame();
#ifdef DIRT1VR_TEST_HOOKS
    // The HUD check: how much of the HUD image the race HUD drew (every 5 s, with the car check).
    static ULONGLONG hudCheckTick = 0;
    if(carCheck.on && GetTickCount64() - hudCheckTick >= 5000) {
        hudCheckTick = GetTickCount64();
        D3DSURFACE_DESC hd{};
        hud->GetDesc(&hd);
        IDirect3DSurface9* copy{};
        if(SUCCEEDED(device->CreateOffscreenPlainSurface(hd.Width, hd.Height, hd.Format, D3DPOOL_SYSTEMMEM, &copy, nullptr))) {
            D3DLOCKED_RECT locked{};
            if(SUCCEEDED(device->GetRenderTargetData(hud, copy)) && SUCCEEDED(copy->LockRect(&locked, nullptr, D3DLOCK_READONLY))) {
                unsigned long long drawn = 0;
                for(UINT y = 0; y < hd.Height; ++y) {
                    const DWORD* row = reinterpret_cast<const DWORD*>(static_cast<const BYTE*>(locked.pBits) + y * locked.Pitch);
                    for(UINT x = 0; x < hd.Width; ++x) drawn += (row[x] & 0x00FFFFFF) != 0;
                }
                copy->UnlockRect();
                Log("hud check: %.2f %% of the HUD image drawn (%ux%u, format %u)", 100.0 * drawn / (double(hd.Width) * hd.Height), hd.Width, hd.Height, unsigned(hd.Format));
            }
            copy->Release();
        }
    }
#endif
    if(++hudFrames == 1) Log("stereo: race HUD drawn into its own %ux%u image", desc.Width, desc.Height);
    static bool feLogged = false;
    if(fe && !feLogged) {
        feLogged = true;
        Log("stereo: front-end screens (race menus) drawn into the HUD image");
    }
}

bool CopyToEye(IDirect3DDevice9* device, const vr::Eye& e) {
    IDirect3DSurface9* back{};
    if(FAILED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back))) return false;
    D3DSURFACE_DESC desc{};
    back->GetDesc(&desc);
    bool ok = true;
    IDirect3DSurface9* source = back;
    // Antialiased at the eye's size and format: resolved straight into the eye's image. Only another
    // size or format goes through a resolve target of its own (an eye-sized image less otherwise).
    if(desc.MultiSampleType != D3DMULTISAMPLE_NONE && desc.Width == e.width && desc.Height == e.height && desc.Format == D3DFMT_A8R8G8B8) {
        if(resolved) {
            resolved->Release();
            resolved = nullptr;
        }
        ok = SUCCEEDED(device->StretchRect(back, nullptr, e.target, nullptr, D3DTEXF_NONE));
        back->Release();
        return ok;
    }
    if(desc.MultiSampleType != D3DMULTISAMPLE_NONE) {
        if(resolved && (resolvedDesc.Width != desc.Width || resolvedDesc.Height != desc.Height || resolvedDesc.Format != desc.Format)) {
            resolved->Release();
            resolved = nullptr;
        }
        if(!resolved) {
            ok = SUCCEEDED(device->CreateRenderTarget(desc.Width, desc.Height, desc.Format, D3DMULTISAMPLE_NONE, 0, FALSE, &resolved, nullptr));
            if(ok) resolved->GetDesc(&resolvedDesc);
            Log("stereo: resolve target %ux%u fmt %d: %s", desc.Width, desc.Height, desc.Format, ok ? "ok" : "FAILED");
        }
        ok = ok && SUCCEEDED(device->StretchRect(back, nullptr, resolved, nullptr, D3DTEXF_NONE));
        source = resolved;
    }
    ok = ok && SUCCEEDED(device->StretchRect(source, nullptr, e.target, nullptr, D3DTEXF_LINEAR));
    back->Release();
    return ok;
}

// The game window (desktop mirror). Before Present (outside the game's scene): in 3D, mirror 1
// draws the left eye into the back buffer, 2 both side by side (each squeezed to half the width),
// 0 leaves it as the game drew it (the right eye, the last one drawn). Outside 3D the window shows
// the game's picture. window_present.cpp puts the back buffer in the window.
Microsoft::WRL::ComPtr<IDirect3DStateBlock9> mirrorState;
bool mirrorPending = false; // the eyes of this frame wait to be mirrored

// Photo Mode drawn flat (on the monitor, or VR's flat screen): the free camera in the game camera's
// place for this frame, without the race HUD and the menus.
uint32_t FlatPhotoDraw(void* view, BYTE* node, const float (&world)[16], float fov, uint32_t a, uint32_t b, uint32_t c) {
    camera = node;
    drawThread = GetCurrentThreadId();
    BYTE saved[kSavedEnd - kSavedBegin];
    memcpy(saved, camera + kSavedBegin, sizeof saved);
    memcpy(flatPhotoWorld, world, sizeof flatPhotoWorld);
    flatPhotoFov = fov;
    photoShadowValid = false;
    if(realShadows && realShadowReceivers) { // the held camera for the shadows (see PhotoFitWorld)
        memcpy(camera + kWorld, PhotoFitWorld(world), sizeof flatPhotoWorld);
        *reinterpret_cast<float*>(camera + kFov) = PhotoFitFov(fov);
        realUpdateProjection(camera, nullptr);
        realUpdateView(camera, nullptr);
        memcpy(photoShadowCamera, camera + kSavedBegin, sizeof photoShadowCamera);
        photoShadowValid = true;
    }
    memcpy(camera + kWorld, world, sizeof flatPhotoWorld);
    *reinterpret_cast<float*>(camera + kFov) = fov;
    flatPhoto = true;
    realUpdateProjection(camera, nullptr);
    HookUpdateView(camera, nullptr);
    const uint32_t result = realDraw(view, nullptr, a, b, c);
    flatPhoto = false;
    photoShadowValid = false;
    memcpy(camera + kSavedBegin, saved, sizeof saved);
    camera = nullptr;
    memcpy(cullPhotoWorld, world, sizeof cullPhotoWorld);
    cullPhotoFov = fov;
    cullCamera = node;
    cullPhoto = cullPhotoFlat = true;
    cullPhotoTick = GetTickCount64();
    static unsigned frames = 0;
    if(++frames == 1) Log("stereo: Photo Mode drawn flat (no race HUD or menus)");
    return result;
}

uint32_t __fastcall HookDraw(void* view, void*, uint32_t a, uint32_t b, uint32_t c) {
    IDirect3DDevice9* device = ObservedDevice();
    if(eye >= 0 || !device || *static_cast<const uintptr_t*>(view) != kMainViewVtable) return realDraw(view, nullptr, a, b, c);
    BYTE* node = MainCamera(view);
    // Photo Mode: its keys are read each frame of the race; while it is on, its free camera.
    float photoWorld[16];
    float photoFov = 0;
    bool photoOn = false;
    if(node) {
        memcpy(photoWorld, node + kWorld, sizeof photoWorld);
        photoFov = *reinterpret_cast<const float*>(node + kFov);
        const bool headKnown = GetConfig().vr && GetTickCount64() - lastStereoTick <= 200;
        photoOn = photo::Frame(photoWorld, photoFov, headKnown ? eyes[0].eyePose : nullptr);
    }
    if(!photoOn) cullPhoto = false, photoFitValid = false;
    if(!GetConfig().vr) return photoOn ? FlatPhotoDraw(view, node, photoWorld, photoFov, a, b, c) : realDraw(view, nullptr, a, b, c);
    UpdateCarId();
    if(!node || (!photoOn && !StereoView(node))) {
        cullValid = false; // no 3D in this view: the scene's culling is the game's again
        return realDraw(view, nullptr, a, b, c);
    }
    if(!vr::GetStereoEyes(device, eyes)) {
        if(photoOn) return FlatPhotoDraw(view, node, photoWorld, *reinterpret_cast<const float*>(node + kFov), a, b, c);
        // No eyes for this frame (the runtime dropped it, as in a hitch): the next frame is most
        // likely in 3D again, so the head's culling stays for half a second. Dropping it at once
        // let the game's forward view cull the next frame, and the cars beside you blinked out.
        static unsigned kept = 0;
        if(GetTickCount64() - cullTick > 500) cullValid = false;
        else if(++kept == 1) Log("stereo: a frame without eyes; the head's culling stays for the next one");
        return realDraw(view, nullptr, a, b, c);
    }
    camera = node;
    drawThread = GetCurrentThreadId();
    BYTE saved[kSavedEnd - kSavedBegin];
    memcpy(saved, camera + kSavedBegin, sizeof saved);
    float headWorld[16];
    memcpy(headWorld, camera + kWorld, sizeof headWorld);
    if(photoOn) { // the free camera: the shadows are fitted to it too
        memcpy(headWorld, photoWorld, sizeof headWorld);
        memcpy(camera + kWorld, photoWorld, sizeof headWorld);
        memcpy(cullPhotoWorld, photoWorld, sizeof cullPhotoWorld);
        cullPhoto = true;
        cullPhotoFlat = false;
        cullPhotoTick = GetTickCount64();
    } else if(GetConfig().steadyCockpit && shownView == View::InCar) SteadyCockpit(headWorld);
    if(GetConfig().shadows) {
        if(photoOn) { // held still while the free camera turns (see PhotoFitWorld)
            memcpy(camera + kWorld, PhotoFitWorld(photoWorld), sizeof headWorld);
            auto fov = reinterpret_cast<float*>(camera + kFov);
            *fov = PhotoFitFov(*fov);
        }
        BuildShadowCamera();
    }
    memcpy(camera + kSavedBegin, saved, sizeof saved);
    uint32_t result = 0;
    bool copied = true;
    LARGE_INTEGER passStart, passEnd, frequency;
    QueryPerformanceCounter(&passStart);
#ifdef DIRT1VR_TEST_HOOKS
    CheckCars(headWorld);
#endif
    for(int index = 0; index < 2; ++index) {
        eye = index;
        MultiplyRows(eyes[index].eyePose, headWorld, eyeWorld);
#ifdef DIRT1VR_TEST_HOOKS
        if(index == 0) ++cullCheck.frames;
        CheckEyeInCull(eyes[index], eyeWorld);
        if(index == 1) {
            ++geometryFrames;
            static ULONGLONG geometryTick = 0;
            if(realGeometryVisit && GetTickCount64() - geometryTick >= 1000) {
                geometryTick = GetTickCount64();
                Log("geometry: %.1f main pass meshes a frame", geometryFrames ? double(geometryVisits) / double(geometryFrames) : 0.0);
                geometryVisits = geometryFrames = 0;
            }
        }
        if(index == 1) {
            cullUsed = false;
            if(GetTickCount64() - cullCheck.tick >= 5000) {
                cullCheck.tick = GetTickCount64();
                Log("cull check: %llu frames, an eye outside the culling view in %llu (worst %.1f deg past its edge)",
                    cullCheck.frames, cullCheck.outside, cullCheck.worst);
                cullCheck = {0, 0, 0, cullCheck.tick};
            }
        }
#endif
        HookUpdateView(camera, nullptr);
#ifdef DIRT1VR_TEST_HOOKS
        static unsigned stereoDraws = 0;
        const bool watch = camera_watch::Frame() && stereoDraws / 2 + 1 == camera_watch::Frame();
        ++stereoDraws;
        if(watch) camera_watch::Begin(camera, index);
        result = realDraw(view, nullptr, a, b, c);
        if(watch) {
            camera_watch::End();
            if(index == 1) camera_watch::Report();
        } else if(index == 1 && camera_watch::Frame() > 1 && (stereoDraws - 1) / 2 + 2 == camera_watch::Frame()) {
            camera_watch::Begin(camera, -1); // the frame before: whatever reads the camera outside the eye passes (eye -1)
        }
#else
        result = realDraw(view, nullptr, a, b, c);
#endif
        copied &= CopyToEye(device, eyes[index]);
    }
    if(GetConfig().cullHead && realCull[0]) BuildCullPose();
    eye = -1;
    QueryPerformanceCounter(&passEnd);
    QueryPerformanceFrequency(&frequency);
    { // the eye passes' time on the render thread (CPU: the commands, and waits for the GPU), every 600 frames
        static double total = 0;
        static unsigned count = 0;
        const double ms = double(passEnd.QuadPart - passStart.QuadPart) * 1000.0 / double(frequency.QuadPart);
        total += ms;
        lastEyePassMs = ms;
        if(++count == 600) {
            Log("stereo: eye passes %.2f ms a frame (shadows %.2f ms in the first eye, %.2f ms in the second)", total / count,
                shadowMs[0] / count, shadowMs[1] / count);
            total = 0;
            count = 0;
            shadowMs[0] = shadowMs[1] = 0;
        }
    }
    memcpy(camera + kSavedBegin, saved, sizeof saved);
    camera = nullptr;
    mirrorPending = copied;
    DrawHud(device);
    if(!copied) {
        if(++failedCopies <= 3) Log("stereo: copying an eye image failed");
        return result;
    }
    vr::MarkStereoFrame();
    lastStereoTick = GetTickCount64();
    if(++stereoFrames == 1) {
        const vr::Eye& e = eyes[0];
        Log("stereo: first VR frame (%ux%u eyes, left fov tan L %.3f R %.3f U %.3f D %.3f, eye x offset %.4f m)", e.width, e.height,
            e.tanLeft, e.tanRight, e.tanUp, e.tanDown, e.eyePose[12]);
    }
    return result;
}

template <class T> bool HookSite(const build::Site* site, const char* name, void* detour, T* original) {
    if(!site || !build::Matches(*site)) {
        Log("stereo: %s: the game's bytes at %08x are not as expected", name, site ? unsigned(site->at) : 0u);
        return false;
    }
    MH_STATUS status = MH_CreateHook(reinterpret_cast<void*>(site->at), detour, reinterpret_cast<void**>(original));
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(site->at));
    Log("stereo: %s hook at %08x: %s", name, unsigned(site->at), MH_StatusToString(status));
    return status == MH_OK;
}

} // namespace

double EyePassMs() noexcept { return lastEyePassMs; }

const char* unavailable = "the renderer has not set up 3D";
const char* Unavailable() noexcept { return realDraw ? nullptr : unavailable; }

bool EyeFrustum(float& sx, float& sy, float& ox, float& oy) noexcept {
    if(eye < 0 || eye > 1 || inShadows || GetCurrentThreadId() != drawThread) return false;
    const vr::Eye& e = eyes[eye];
    sx = (e.tanRight - e.tanLeft) / 2;
    sy = (e.tanUp - e.tanDown) / 2;
    ox = (e.tanRight + e.tanLeft) / 2;
    oy = (e.tanUp + e.tanDown) / 2;
    return sx > 0 && sy > 0;
}

namespace {
// The car's views (cockpit_start.cpp): ViewManager at car +0x598, its views at +4..+8 (0x250 bytes
// each), the shown one's index at +0x124; FindView(name) and SetView(index), both thiscall, ret 4.
constexpr build::Site kFindViewSite[build::Count] = {{0x6B7E60, "83 7c 24 04 00 53 55 56 57 8b e9"}};
constexpr build::Site kSetViewSite[build::Count] = {{0x6C0E50, "56 57 8b 7c 24 0c 8b f1 3b be 24 01 00 00"}};
using FindViewFn = int(__fastcall*)(void* manager, void* edx, const char* name);
using SetViewFn = void(__fastcall*)(void* manager, void* edx, int index);
SetViewFn realSetView{};
bool findViewOk = false; // FindView's bytes were as expected (HookViews)
BYTE* playerViews{};   // the player car's ViewManager (found among recentViews by ShowChaseView)
BYTE* chaseViews{};    // the ViewManager whose view Photo Mode changed
int chaseSavedView = -1; // and the view it showed before

// The player car's chase view in place of a view in the car, so its body is drawn (a view in the
// car shows only its inside). Photo Mode puts the view back when it ends (ChaseEnd).
// A car's ViewManager has a chase view (the race's trackside and replay cameras have their own).
bool Readable(const void* at, size_t size) {
    MEMORY_BASIC_INFORMATION info{};
    if(!at || reinterpret_cast<uintptr_t>(at) < 0x10000 || !VirtualQuery(at, &info, sizeof info)) return false;
    const DWORD bad = PAGE_NOACCESS | PAGE_GUARD;
    return info.State == MEM_COMMIT && !(info.Protect & bad) &&
           reinterpret_cast<const BYTE*>(at) + size <= static_cast<const BYTE*>(info.BaseAddress) + info.RegionSize;
}

bool CarViews(const BYTE* views) {
    if(!Readable(views, 12)) return false;
    __try {
        const auto begin = *reinterpret_cast<const uintptr_t*>(views + 4), end = *reinterpret_cast<const uintptr_t*>(views + 8);
        if(!begin || end <= begin || (end - begin) % 0x250 != 0 || (end - begin) / 0x250 > 64) return false;
        for(uintptr_t at = begin; at < end; at += 0x250) {
            if(!Readable(reinterpret_cast<const void*>(at), 4)) return false;
            const BYTE* view = *reinterpret_cast<const BYTE* const*>(at);
            if(Readable(view + 0x70, 12) && strncmp(reinterpret_cast<const char*>(view + 0x70), "chase_close", 12) == 0) return true;
        }
    } __except(EXCEPTION_EXECUTE_HANDLER) {
    }
    return false;
}

// The ViewManagers SetView was called on lately (the player car's, the trackside and replay
// cameras'): only noted here (SetView also runs while views are built and torn down); Photo Mode
// picks the car's among them when it starts (ShowChaseView), with the race paused.
BYTE* recentViews[8]{};
unsigned recentNext = 0;

void __fastcall HookSetView(void* manager, void*, int index) {
    BYTE* views = static_cast<BYTE*>(manager);
    bool known = false;
    for(BYTE* seen : recentViews) known = known || seen == views;
    if(!known) recentViews[recentNext++ % 8] = views;
    realSetView(manager, nullptr, index);
}

bool ShowChaseView() {
    // FindView may carry cockpit_start's hook (VR): its first bytes are then a jump, and it is
    // only called through. SetView's hook (HookViews) checked its bytes.
    const build::Site* findSite = ForBuild(kFindViewSite);
    if(!findSite || !findViewOk) return false;
    if(!playerViews || !CarViews(playerViews)) {
        playerViews = nullptr;
        for(unsigned i = 0; i < 8 && !playerViews; ++i) {
            BYTE* candidate = recentViews[(recentNext + 7 - i) % 8]; // the latest first
            if(candidate && CarViews(candidate)) playerViews = candidate;
        }
    }
    BYTE* views = playerViews;
    if(!views || !realSetView) { Log("stereo: Photo Mode: the car's views are unknown"); return false; }
    const auto begin = *reinterpret_cast<const uintptr_t*>(views + 4), end = *reinterpret_cast<const uintptr_t*>(views + 8);
    const int count = begin && end > begin && (end - begin) % 0x250 == 0 ? int((end - begin) / 0x250) : 0;
    const int shown = *reinterpret_cast<const int*>(views + 0x124);
    if(count <= 0 || count > 64 || shown < 0 || shown >= count) {
        Log("stereo: Photo Mode: views %p: %08x..%08x, shown %d", static_cast<void*>(views), unsigned(begin), unsigned(end), shown);
        return false;
    }
    const auto find = reinterpret_cast<FindViewFn>(findSite->at);
    int chase = find(views, nullptr, "chase_close");
    if(chase < 0) chase = find(views, nullptr, "chase_far");
    if(chase < 0 || chase >= count) {
        char names[400]{};
        for(int i = 0; i < count && strlen(names) < 340; ++i) {
            const BYTE* v = *reinterpret_cast<const BYTE* const*>(begin + i * 0x250);
            char one[24]{};
            if(Readable(v + 0x70, 20)) memcpy(one, v + 0x70, 20);
            strcat_s(names, one);
            strcat_s(names, " ");
        }
        Log("stereo: Photo Mode: no chase view among the car's %d: %s", count, names);
        return false;
    }
    if(chase != shown) realSetView(views, nullptr, chase);
    chaseViews = views;
    chaseSavedView = shown;
    Log("stereo: Photo Mode shows the car's chase view (view %d; the race had view %d)", chase, shown);
    return true;
}
} // namespace

// Photo Mode (monitor and VR): which ViewManager is the player car's.
void HookViews() {
    const build::Site* site = ForBuild(kSetViewSite);
    const build::Site* find = ForBuild(kFindViewSite);
    findViewOk = find && (build::Matches(*find) || *reinterpret_cast<const BYTE*>(find->at) == 0xE9); // or cockpit_start's hook
    if(!site || !findViewOk || !build::Matches(*site)) { Log("stereo: ViewManager::SetView: the game's bytes are not as expected"); return; }
    MH_STATUS status = MH_CreateHook(reinterpret_cast<void*>(site->at), reinterpret_cast<void*>(&HookSetView), reinterpret_cast<void**>(&realSetView));
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(site->at));
    if(status != MH_OK) realSetView = nullptr;
    Log("stereo: ViewManager::SetView hook at %08x: %s", unsigned(site->at), MH_StatusToString(status));
}

void ChaseEnd() noexcept {
    if(!chaseViews) return;
    __try {
        if(*reinterpret_cast<const int*>(chaseViews + 0x124) != chaseSavedView)
            realSetView(chaseViews, nullptr, chaseSavedView);
        Log("stereo: Photo Mode ended: the race's view %d again", chaseSavedView);
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        Log("stereo: Photo Mode ended: the race's view could not be put back");
    }
    chaseViews = nullptr;
    chaseSavedView = -1;
}

bool ChaseStart(const float (&world)[16], float (&position)[3], float (&forward)[3]) noexcept {
    BYTE node[kWorld + 64]{};
    memcpy(node + kWorld, world, 64);
    float local[3], extent[6];
    if(Classify(node, local, extent) != View::InCar) return false;
    __try {
        const auto* manager = static_cast<const BYTE*>(carManager);
        const auto* car = reinterpret_cast<const float*>(*reinterpret_cast<const BYTE* const*>(manager + 0x690) + 0x40);
        if(!ShowChaseView()) Log("stereo: Photo Mode: the car's chase view could not be shown");
        float axes[3][3];
        for(int axis = 0; axis < 3; ++axis) {
            const float* row = car + axis * 4;
            const float length = std::sqrt(row[0] * row[0] + row[1] * row[1] + row[2] * row[2]);
            if(!(length > 0)) return false;
            for(int i = 0; i < 3; ++i) axes[axis][i] = row[i] / length;
        }
        // About where DiRT's own chase camera sits: behind the car's box, above its roof.
        const float back = -extent[2] + 4.0f, above = extent[4] + 1.1f;
        float target[3];
        for(int i = 0; i < 3; ++i) {
            position[i] = car[12 + i] - axes[2][i] * back + axes[1][i] * above;
            target[i] = car[12 + i] + axes[1][i] * (extent[4] * 0.5f) + axes[2][i] * 1.0f;
        }
        float length = 0;
        for(int i = 0; i < 3; ++i) forward[i] = target[i] - position[i], length += forward[i] * forward[i];
        length = std::sqrt(length);
        if(!(length > 0)) return false;
        for(float& f : forward) f /= length;
        return true;
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return false;
    }
}

void PlayerCar(char (&id)[16]) noexcept {
    memcpy(id, carId, sizeof id);
    id[15] = 0;
}

void Install() noexcept {
    const Config& config = GetConfig();
    if(!GetHost().supported) return;
    if(!config.vr) {
        // On the monitor only Photo Mode needs the race's drawing: its camera, no HUD or menus,
        // and the scene's culling for its camera.
        if(!photo::Hooks()) return;
        if(!HookSite(ForBuild(kUpdateView), "Camera::UpdateViewMatrices", reinterpret_cast<void*>(&HookUpdateView), &realUpdateView) ||
           !HookSite(ForBuild(kUpdateProjection), "Camera::UpdateProjection", reinterpret_cast<void*>(&HookUpdateProjection), &realUpdateProjection) ||
           !HookSite(ForBuild(kRenderPlugin), "PluginManager::Render", reinterpret_cast<void*>(&HookRenderPlugin), &realRenderPlugin) ||
           !HookSite(ForBuild(kFeRender), "FERenderer::Render", reinterpret_cast<void*>(&HookFeRender), &realFeRender) ||
           !HookSite(ForBuild(kDraw), "View::Draw", reinterpret_cast<void*>(&HookDraw), &realDraw)) {
            Log("stereo: Photo Mode's camera hooks could not be placed: no Photo Mode");
            realDraw = nullptr;
            return;
        }
        if(!HookSite(ForBuild(kCullFrustum[0]), "Scene cull frustum 1", reinterpret_cast<void*>(&HookCull<0>), &realCull[0]) ||
           !HookSite(ForBuild(kCullFrustum[1]), "Scene cull frustum 2", reinterpret_cast<void*>(&HookCull<1>), &realCull[1]) ||
           !HookSite(ForBuild(kCullFrustum[2]), "Scene cull frustum 3", reinterpret_cast<void*>(&HookCull<2>), &realCull[2]))
            Log("stereo: Photo Mode: the scene's objects stay chosen for the game's camera");
        // The player's car, for Photo Mode's start behind it from a view in the car (ChaseStart).
        if(!HookSite(ForBuild(kSelectLods), "CarManager::SelectLods", reinterpret_cast<void*>(&HookSelectLods), &realSelectLods))
            realSelectLods = nullptr;
        // Photo Mode's shadows held still while its camera turns (PhotoFitWorld).
        if(!HookSite(ForBuild(kShadowReceivers), "Shadows::Render receivers", reinterpret_cast<void*>(&ShadowReceiverStub),
                     &realShadowReceivers) ||
           !HookSite(ForBuild(kShadows), "Shadows::Render", reinterpret_cast<void*>(&HookShadows), &realShadows)) {
            realShadows = nullptr;
            Log("stereo: Photo Mode: the shadows stay fitted to its camera each frame");
        }
        HookViews();
        return;
    }
    if(!config.stereo) {
        Log("stereo: off (DIRT1VR_STEREO=0); VR uses the virtual screen");
        unavailable = "DIRT1VR_STEREO=0";
        return;
    }
    if(config.probe) {
        Log("stereo: off while the probe runs (it hooks the same functions); VR uses the virtual screen");
        unavailable = "the probe (DIRT1VR_PROBE) runs";
        return;
    }
    // The camera hooks first: View::Draw is only hooked when they are in place.
    if(!HookSite(ForBuild(kUpdateView), "Camera::UpdateViewMatrices", reinterpret_cast<void*>(&HookUpdateView), &realUpdateView) ||
       !HookSite(ForBuild(kUpdateProjection), "Camera::UpdateProjection", reinterpret_cast<void*>(&HookUpdateProjection),
                 &realUpdateProjection) ||
       !HookSite(ForBuild(kRenderPlugin), "PluginManager::Render", reinterpret_cast<void*>(&HookRenderPlugin), &realRenderPlugin) ||
       !HookSite(ForBuild(kWait), "WaitOnSyncObjects", reinterpret_cast<void*>(&HookWait), &realWait) ||
       !HookSite(ForBuild(kDraw), "View::Draw", reinterpret_cast<void*>(&HookDraw), &realDraw))
    {
        Log("stereo: not available; VR uses the virtual screen");
        unavailable = "its hooks could not be placed";
    }
    else if(!HookSite(ForBuild(kSelectLods), "CarManager::SelectLods", reinterpret_cast<void*>(&HookSelectLods), &realSelectLods))
        realSelectLods = nullptr;
    else if(!HookSite(ForBuild(kApplyLods), "CarManager::ApplyLods", reinterpret_cast<void*>(&HookApplyLods), &realApplyLods))
        realApplyLods = nullptr;
    if(!HookSite(ForBuild(kCarViewTest), "CarModel view test", reinterpret_cast<void*>(&HookCarViewTest), &realCarViewTest))
        realCarViewTest = nullptr;
    if(!HookSite(ForBuild(kPassWalk), "pass scene walk", reinterpret_cast<void*>(&HookPassWalk), &realPassWalk))
        realPassWalk = nullptr;
    if(!HookSite(ForBuild(kCharacterVisit), "InCarCharacterModelNode visit", reinterpret_cast<void*>(&HookCharacterVisit), &realCharacterVisit))
        realCharacterVisit = nullptr;
    if(!HookSite(ForBuild(kCharacterLods), "InCarCharacters detail choice", reinterpret_cast<void*>(&HookCharacterLods), &realCharacterLods))
        realCharacterLods = nullptr;
#ifdef DIRT1VR_TEST_HOOKS
    if(char v[4]{}; (GetEnvironmentVariableA("DIRT1VR_TEST_CAR_CHECK", v, 4) && v[0] == '1' || GetEnvironmentVariableA("DIRT1VR_TEST_DETAIL_CHECK", v, 4) && v[0] == '1') && realCarViewTest &&
       HookSite(ForBuild(kGeometryVisit), "geometry visit (car check)", reinterpret_cast<void*>(&HookGeometryVisit), &realGeometryVisit))
        carCheck.on = [] { char c[4]{}; return GetEnvironmentVariableA("DIRT1VR_TEST_CAR_CHECK", c, 4) && c[0] == '1'; }();
#endif
    if(!realDraw) return;
    if(!HookSite(ForBuild(kFeRender), "FERenderer::Render", reinterpret_cast<void*>(&HookFeRender), &realFeRender))
        realFeRender = nullptr; // the race menus stay in the eyes
    if(!config.cullHead)
        Log("stereo: the scene's objects are chosen for the game's view (DIRT1VR_CULL_HEAD=0)");
    else if(!HookSite(ForBuild(kCullFrustum[0]), "Scene cull frustum 1", reinterpret_cast<void*>(&HookCull<0>), &realCull[0]) ||
            !HookSite(ForBuild(kCullFrustum[1]), "Scene cull frustum 2", reinterpret_cast<void*>(&HookCull<1>), &realCull[1]) ||
            !HookSite(ForBuild(kCullFrustum[2]), "Scene cull frustum 3", reinterpret_cast<void*>(&HookCull<2>), &realCull[2]))
        realCull[0] = nullptr; // the game's culling (the hooks placed call through)
    if(!config.shadows)
        Log("stereo: shadows fitted per eye (DIRT1VR_SHADOWS=0)");
    // The receivers' hook first: without it the stable shadow camera would misplace every shadow.
    else if(!HookSite(ForBuild(kShadowReceivers), "Shadows::Render receivers", reinterpret_cast<void*>(&ShadowReceiverStub),
                      &realShadowReceivers) ||
            !HookSite(ForBuild(kShadows), "Shadows::Render", reinterpret_cast<void*>(&HookShadows), &realShadows))
        realShadows = nullptr; // shadows stay per eye
    if(realShadows && config.shadowsOnce &&
       !HookSite(ForBuild(kShadowCascade), "Shadows::DrawCascade", reinterpret_cast<void*>(&HookCascade), &realCascade))
        realCascade = nullptr; // drawn per eye
    if(photo::Hooks()) HookViews();
}

void BeforePresent(IDirect3DDevice9* device) noexcept {
    const bool stereoFrame = mirrorPending;
    mirrorPending = false;
    if(!device || !GetConfig().vr) return;
    Microsoft::WRL::ComPtr<IDirect3DSurface9> back;
    if(FAILED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back))) return;
    D3DSURFACE_DESC desc{};
    back->GetDesc(&desc);
    HRESULT result = S_OK;
    const unsigned mode = GetConfig().mirror;
    const bool eyesShown = stereoFrame && mode != 0;
    for(int i = 0; eyesShown && i < (mode == 1 ? 1 : 2) && SUCCEEDED(result); ++i) {
        Microsoft::WRL::ComPtr<IDirect3DTexture9> texture;
        result = eyes[i].target->GetContainer(IID_PPV_ARGS(&texture));
        const RECT source{0, 0, LONG(eyes[i].width), LONG(eyes[i].height)};
        const RECT half{i == 0 ? 0 : LONG(desc.Width / 2), 0, i == 0 ? LONG(desc.Width / 2) : LONG(desc.Width), LONG(desc.Height)};
        if(SUCCEEDED(result))
            result = vr::DrawDesktopMirror(device, back.Get(), desc, texture.Get(), eyes[i].width, eyes[i].height, source, mirrorState,
                                           mode == 1 ? nullptr : &half);
    }
    static unsigned told = 0;
    const unsigned what = eyesShown ? mode : 3;
    if(!(told & (1u << what))) {
        told |= 1u << what;
        Log("stereo: the game window shows %s (%s)",
            what == 1 ? "the left eye" : what == 2 ? "both eyes" : "the game's picture", SUCCEEDED(result) ? "ok" : "FAILED");
    }
}

void OnReset() noexcept {
    mirrorState.Reset();
    if(resolved) {
        resolved->Release();
        resolved = nullptr;
    }
}

} // namespace dirt1vr::stereo
