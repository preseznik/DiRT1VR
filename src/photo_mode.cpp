#define DIRECTINPUT_VERSION 0x0800
#include "photo_mode.h"
#include "input_filter.h"
#include "race_clock.h"
#include <dinput.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cwchar>
#include <mutex>
#include <cstring>
#include <vector>
#include <objidl.h>
namespace Gdiplus { using std::min; using std::max; }
#include <gdiplus.h>

namespace dirt1vr::screenshot {
bool TakeFlat(IDirect3DDevice9* device) noexcept;
unsigned Saved(wchar_t (&name)[MAX_PATH]) noexcept;
}

// See photo_mode.h. The free camera is kept as a position, a forward direction and a tilt about
// it, turned about the world's up axis (the game camera's up when Photo Mode begins, taken to the
// nearest axis: DiRT's world is y-up) and its own right axis. The game's camera node (stereo.cpp)
// gets it as its world matrix: rows right, up, back (-Z ahead), position.
namespace dirt1vr::photo {
namespace {

struct V3 {
    float x, y, z;
};
V3 operator+(V3 a, V3 b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
V3 operator-(V3 a, V3 b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
V3 operator*(V3 a, float k) { return {a.x * k, a.y * k, a.z * k}; }
float Dot(V3 a, V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
V3 Cross(V3 a, V3 b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
V3 Normal(V3 a) {
    const float length = std::sqrt(Dot(a, a));
    return length > 1e-6f ? a * (1 / length) : V3{0, 0, -1};
}
// Rodrigues: v turned by angle about the unit axis k (right-handed).
V3 Turn(V3 v, V3 k, float angle) {
    const float c = std::cos(angle), s = std::sin(angle);
    return v * c + Cross(k, v) * s + k * (Dot(k, v) * (1 - c));
}

struct Camera {
    V3 position{}, forward{0, 0, -1};
    float roll = 0, fov = 60;
};

constexpr float kPi = 3.14159265f;
constexpr float kSpeeds[] = {0.25f, 0.5f, 1.0f, 2.0f, 4.0f}; // times the base speed
constexpr float kBaseSpeed = 4.0f;                            // metres a second
constexpr unsigned kMaxPitchDegrees = 85;

bool requested = true;
bool vr = false;
std::atomic<bool> active{false};
std::atomic<bool> padHeld{false};    // controller buttons held at the end: the game waits for them to be let go
std::atomic<bool> shotWanted{false}; // VR: vr_screen.cpp takes the photo
bool flatShotWanted = false;         // monitor: BeforePresent takes it
V3 up{0, 1, 0};
Camera camera, start, saved;
bool savedValid = false;
ULONGLONG savedMoved = 0, lastFrameTick = 0;
LARGE_INTEGER lastFrame{};

// The game's keys held when Photo Mode ended, by DirectInput code: hidden until let go.
std::atomic<bool> holding[256]{};

// Panel
std::mutex panelLock;
std::atomic<bool> panelShown{true};
std::atomic<unsigned> version{1};
int selected = 0, speedLevel = 2;
bool lastController = false;
wchar_t status[160] = L"";
unsigned savedSeen = 0;
bool gdiplusReady = false;
ULONG_PTR gdiplusToken = 0;

// Input edges and auto-repeat
bool keyWas[256]{};
WORD padWas = 0;
struct Repeat {
    bool held{};
    ULONGLONG next{};
    bool Step(bool down, ULONGLONG now) {
        if(!down) return held = false;
        if(!held) {
            held = true;
            next = now + 350;
            return true;
        }
        if(now >= next) {
            next = now + 70;
            return true;
        }
        return false;
    }
} upRepeat, downRepeat, leftRepeat, rightRepeat;

// Mouse look: the mod's own DirectInput mouse, read on the render thread (OwnRead lets it pass
// the input filters that freeze the game's devices).
IDirectInput8W* input{};
IDirectInputDevice8W* mouse{};
HWND mouseWindow{};
thread_local bool ownRead = false;

bool Down(int vk) { return vk && (GetAsyncKeyState(vk) & 0x8000) != 0; }

HWND GameWindowInFront() {
    const HWND window = GetForegroundWindow();
    DWORD process = 0;
    if(window) GetWindowThreadProcessId(window, &process);
    return process == GetCurrentProcessId() && !IsIconic(window) ? window : nullptr;
}

float Stick(SHORT value) {
    const float v = std::clamp(float(value) / 32767.f, -1.f, 1.f);
    return std::fabs(v) <= 0.2f ? 0.f : std::copysign((std::fabs(v) - 0.2f) / 0.8f, v);
}

void Touch() { ++version; }

void SetStatus(const wchar_t* text) {
    std::lock_guard guard(panelLock);
    wcscpy_s(status, text);
    Touch();
}

enum class Row { FieldOfView, Tilt, Speed };
int RowCount() { return vr ? 1 : 3; }
Row RowAt(int i) { return vr ? Row::Speed : Row(i); }

void ReadMouse(HWND window, float& dx, float& dy) {
    dx = dy = 0;
    if(mouseWindow != window) {
        if(mouse) {
            mouse->Unacquire();
            mouse->Release();
            mouse = nullptr;
        }
        mouseWindow = window;
        if(!input) DirectInput8Create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8W, reinterpret_cast<void**>(&input), nullptr);
        if(input && window && SUCCEEDED(input->CreateDevice(GUID_SysMouse, &mouse, nullptr))) {
            if(FAILED(mouse->SetDataFormat(&c_dfDIMouse2)) || FAILED(mouse->SetCooperativeLevel(window, DISCL_FOREGROUND | DISCL_NONEXCLUSIVE))) {
                mouse->Release();
                mouse = nullptr;
            }
        }
    }
    if(!mouse) return;
    DIMOUSESTATE2 state{};
    ownRead = true;
    const HRESULT hr = mouse->GetDeviceState(sizeof state, &state);
    ownRead = false;
    if(SUCCEEDED(hr)) {
        dx = float(state.lX);
        dy = float(state.lY);
    } else {
        mouse->Acquire(); // the deltas of the reacquisition are dropped
    }
}

void ReleaseMouse() {
    if(mouse) {
        mouse->Unacquire();
        mouse->Release();
        mouse = nullptr;
    }
    mouseWindow = nullptr;
}

void Rebuild(const Camera& c, float (&world)[16]) {
    const V3 f = Normal(c.forward);
    V3 r = Normal(Cross(f, up));
    V3 u = Cross(r, f);
    const float cs = std::cos(c.roll), sn = std::sin(c.roll);
    const V3 r2 = r * cs + u * sn, u2 = u * cs - r * sn;
    const V3 b = f * -1;
    const V3 rows[4] = {r2, u2, b, c.position};
    for(int i = 0; i < 4; ++i) {
        world[i * 4] = rows[i].x;
        world[i * 4 + 1] = rows[i].y;
        world[i * 4 + 2] = rows[i].z;
        world[i * 4 + 3] = i == 3 ? 1.0f : 0.0f;
    }
}

V3 Row3(const float* m, int row) { return {m[row * 4], m[row * 4 + 1], m[row * 4 + 2]}; }

// The world's up axis: the game camera's up taken to the nearest axis.
V3 WorldUp(const float* world) {
    const V3 u = Row3(world, 1);
    const float ax = std::fabs(u.x), ay = std::fabs(u.y), az = std::fabs(u.z);
    if(ay >= ax && ay >= az) return {0, u.y >= 0 ? 1.f : -1.f, 0};
    if(ax >= az) return {u.x >= 0 ? 1.f : -1.f, 0, 0};
    return {0, 0, u.z >= 0 ? 1.f : -1.f};
}

void Begin(const float (&world)[16], float fov) {
    up = WorldUp(world);
    const bool resume = savedValid && savedMoved == race_clock::LastMoved();
    if(resume) {
        camera = saved;
    } else {
        camera.position = Row3(world, 3);
        camera.forward = Normal(Row3(world, 2) * -1);
        camera.roll = 0;
        camera.fov = fov;
        if(vr) { // level: the headset sets the pitch
            const V3 level = camera.forward - up * Dot(camera.forward, up);
            camera.forward = Dot(level, level) > 1e-4f ? Normal(level) : Normal(Cross(up, Row3(world, 0)));
        }
        start = camera;
    }
    selected = 0;
    upRepeat = downRepeat = leftRepeat = rightRepeat = {};
    QueryPerformanceCounter(&lastFrame);
    active = true;
    SetStatus(resume ? L"Back to your last shot." : L"");
    const V3 r = Row3(world, 1);
    Log("photo mode: on (%s; camera at %.2f, %.2f, %.2f, its up %.2f, %.2f, %.2f; world up %.0f, %.0f, %.0f; fov %.1f)",
        resume ? "the last shot of this pause" : "the game's view", camera.position.x, camera.position.y, camera.position.z, r.x, r.y, r.z,
        up.x, up.y, up.z, fov);
}

void End(const char* why) {
    if(!active.exchange(false)) return;
    saved = camera;
    savedValid = true;
    savedMoved = race_clock::LastMoved();
    // What is held now stays away from the game until it is let go (Esc would resume the race).
    for(unsigned dik = 1; dik < 256; ++dik) {
        const UINT vk = MapVirtualKeyW(dik & 0x7F, MAPVK_VSC_TO_VK_EX);
        holding[dik] = vk && Down(int(vk));
    }
    holding[DIK_ESCAPE] = true;
    padHeld = true;
    shotWanted = false;
    flatShotWanted = false;
    ReleaseMouse();
    Log("photo mode: off (%s)", why);
}

// Row values
void Adjust(Row row, int direction) {
    switch(row) {
    case Row::FieldOfView: camera.fov = std::clamp(camera.fov + direction, 5.0f, 100.0f); break;
    case Row::Tilt: camera.roll = std::clamp(camera.roll + direction * kPi / 180, -kPi / 4, kPi / 4); break;
    case Row::Speed: speedLevel = std::clamp(speedLevel + direction, 0, int(std::size(kSpeeds)) - 1); break;
    }
    Touch();
}

void SaveRequested() {
    if(vr) shotWanted = true;
    else flatShotWanted = true;
    SetStatus(L"Saving the photo\x2026");
}

// One frame of Photo Mode's input and the camera's movement.
void Update(const float* headPose) {
    LARGE_INTEGER now;
    QueryPerformanceCounter(&now);
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    const float dt = std::clamp(float(double(now.QuadPart - lastFrame.QuadPart) / double(frequency.QuadPart)), 0.0f, 0.1f);
    lastFrame = now;
    const ULONGLONG tick = GetTickCount64();
    const HWND window = GameWindowInFront();
    const bool keys = window != nullptr;
    auto pressed = [&](int vk) { const bool d = keys && Down(vk); const bool edge = d && !keyWas[vk & 0xFF]; keyWas[vk & 0xFF] = d; return edge; };
    auto held = [&](int vk) { return keys && Down(vk); };
    XINPUT_GAMEPAD pad{};
    input::ReadPads(pad);
    const WORD padEdge = pad.wButtons & WORD(~padWas);
    padWas = pad.wButtons;
    const bool padUsed = pad.wButtons || Stick(pad.sThumbLX) || Stick(pad.sThumbLY) || Stick(pad.sThumbRX) || Stick(pad.sThumbRY) ||
                         pad.bLeftTrigger > 30 || pad.bRightTrigger > 30;
    if(padUsed && !lastController) { lastController = true; Touch(); }

    if(pressed(VK_ESCAPE) || (padEdge & (XINPUT_GAMEPAD_B | XINPUT_GAMEPAD_START))) {
        End("back to the pause menu");
        return;
    }
    // Keyboard movement: W A S D, E / Q; Shift faster, Ctrl slower.
    float right = float(held('D')) - float(held('A')), forward = float(held('W')) - float(held('S'));
    float rise = float(held('E')) - float(held('Q'));
    bool fast = held(VK_SHIFT), slow = held(VK_CONTROL);
    const bool keyboardUsed = right || forward || rise || fast || slow;
    if(keyboardUsed && lastController) { lastController = false; Touch(); }
    // Controller: left stick moves, triggers rise and descend, bumpers faster and slower.
    right += Stick(pad.sThumbLX);
    forward += Stick(pad.sThumbLY);
    rise += float((std::max)(0, int(pad.bRightTrigger) - 30) - (std::max)(0, int(pad.bLeftTrigger) - 30)) / 225.f;
    fast |= (pad.wButtons & XINPUT_GAMEPAD_RIGHT_SHOULDER) != 0;
    slow |= (pad.wButtons & XINPUT_GAMEPAD_LEFT_SHOULDER) != 0;
    // Look: the mouse and the right stick (pitch on the monitor only: in VR the headset's).
    float mx = 0, my = 0;
    if(window) ReadMouse(window, mx, my);
    else ReleaseMouse();
    if((mx || my) && lastController) { lastController = false; Touch(); }
    float yaw = mx * 0.003f + Stick(pad.sThumbRX) * 2.5f * dt;
    float pitch = -my * 0.003f + Stick(pad.sThumbRY) * 1.5f * dt;
    if(vr) pitch = 0;
    if(slow) yaw *= 0.5f, pitch *= 0.5f;
    if(yaw) camera.forward = Normal(Turn(camera.forward, up, -yaw));
    if(pitch) {
        const V3 r = Normal(Cross(camera.forward, up));
        const V3 turned = Normal(Turn(camera.forward, r, pitch));
        if(std::fabs(Dot(turned, up)) < std::sin(kMaxPitchDegrees * kPi / 180)) camera.forward = turned;
    }
    // Directions: in VR where you look (the head's forward and right through the free camera).
    V3 f = Normal(camera.forward), r = Normal(Cross(f, up));
    if(headPose) {
        const V3 u = Cross(r, f), b = f * -1;
        const auto toWorld = [&](V3 local) { return r * local.x + u * local.y + b * local.z; };
        f = Normal(toWorld(Row3(headPose, 2)) * -1);
        r = Normal(toWorld(Row3(headPose, 0)));
    }
    const float speed = kBaseSpeed * kSpeeds[speedLevel] * (fast ? 4.0f : 1.0f) * (slow ? 0.25f : 1.0f);
    const V3 move = f * std::clamp(forward, -1.f, 1.f) + r * std::clamp(right, -1.f, 1.f) + up * std::clamp(rise, -1.f, 1.f);
    camera.position = camera.position + move * (speed * dt);

    // Zoom and tilt (monitor): Page Up / Down, the keys beside X; D-pad while the panel is hidden.
    const bool shown = panelShown.load();
    if(!vr) {
        static const int tiltLeft = int(MapVirtualKeyW(0x2C, MAPVK_VSC_TO_VK)), tiltRight = int(MapVirtualKeyW(0x2E, MAPVK_VSC_TO_VK));
        float zoom = float(held(VK_PRIOR)) - float(held(VK_NEXT));
        float tilt = float(held(tiltRight)) - float(held(tiltLeft));
        if(!shown) {
            zoom += float(!!(pad.wButtons & XINPUT_GAMEPAD_DPAD_UP)) - float(!!(pad.wButtons & XINPUT_GAMEPAD_DPAD_DOWN));
            tilt += float(!!(pad.wButtons & XINPUT_GAMEPAD_DPAD_RIGHT)) - float(!!(pad.wButtons & XINPUT_GAMEPAD_DPAD_LEFT));
        }
        if(slow) zoom *= 0.25f, tilt *= 0.25f;
        if(zoom) { camera.fov = std::clamp(camera.fov * std::exp(-zoom * 0.8f * dt), 5.0f, 100.0f); Touch(); }
        if(tilt) { camera.roll = std::clamp(camera.roll + tilt * 0.5f * dt, -kPi / 4, kPi / 4); Touch(); }
        if(pressed(VK_MBUTTON) || (padEdge & XINPUT_GAMEPAD_RIGHT_THUMB)) {
            camera.fov = start.fov;
            camera.roll = 0;
            Touch();
        }
    }
    if(pressed('R') || (padEdge & XINPUT_GAMEPAD_Y)) {
        camera = start;
        SetStatus(L"Back to the starting view.");
    }
    if(pressed('P') || (padEdge & XINPUT_GAMEPAD_A)) SaveRequested();
    if(pressed('H') || (padEdge & XINPUT_GAMEPAD_BACK)) {
        panelShown = !shown;
        Touch();
    }
    // The panel: Up / Down choose, Left / Right change (the D-pad too while it is shown).
    if(shown) {
        const auto dpad = [&](WORD b) { return (pad.wButtons & b) != 0; };
        if(upRepeat.Step(held(VK_UP) || dpad(XINPUT_GAMEPAD_DPAD_UP), tick)) { selected = (selected + RowCount() - 1) % RowCount(); Touch(); }
        if(downRepeat.Step(held(VK_DOWN) || dpad(XINPUT_GAMEPAD_DPAD_DOWN), tick)) { selected = (selected + 1) % RowCount(); Touch(); }
        if(leftRepeat.Step(held(VK_LEFT) || dpad(XINPUT_GAMEPAD_DPAD_LEFT), tick)) Adjust(RowAt(selected), -1);
        if(rightRepeat.Step(held(VK_RIGHT) || dpad(XINPUT_GAMEPAD_DPAD_RIGHT), tick)) Adjust(RowAt(selected), 1);
    }
    wchar_t name[MAX_PATH];
    const unsigned count = screenshot::Saved(name);
    if(count != savedSeen) {
        savedSeen = count;
        wchar_t line[160];
        swprintf_s(line, L"Saved %s", name);
        SetStatus(line);
        MessageBeep(MB_OK);
    }
}

} // namespace

bool Requested() noexcept { return requested; }

void Install() noexcept {
    wchar_t value[8]{};
    requested = !(GetEnvironmentVariableW(L"DIRT1VR_PHOTO_MODE", value, 8) && value[0] == L'0');
    vr = GetConfig().vr;
    if(!requested) {
        Log("photo mode: off (DIRT1VR_PHOTO_MODE=0)");
        return;
    }
    if(!race_clock::Install()) {
        requested = false;
        Log("photo mode: not available (the race clock cannot be watched)");
        return;
    }
    input::InstallPad();
    Log("photo mode: P (or the controller's right-stick click) when the race stands still (%s)", vr ? "VR" : "monitor");
}

bool Frame(float (&world)[16], float& fov, const float* headPose) noexcept {
    if(!requested) return false;
    const ULONGLONG tick = GetTickCount64();
    if(active && tick - lastFrameTick > 1000) End("the race was not drawn");
    lastFrameTick = tick;
    if(!active) {
        // Enter: P (game window in front) or the right-stick click, while the race stands still.
        const bool key = GameWindowInFront() && Down('P');
        XINPUT_GAMEPAD pad{};
        input::ReadPads(pad);
        const bool stick = (pad.wButtons & XINPUT_GAMEPAD_RIGHT_THUMB) != 0;
        const bool enter = (key && !keyWas['P']) || (stick && !(padWas & XINPUT_GAMEPAD_RIGHT_THUMB));
        keyWas['P'] = key;
        padWas = pad.wButtons;
        if(!enter) return false;
        if(!race_clock::Paused()) {
            static unsigned told = 0;
            if(++told <= 3) Log("photo mode: asked for while the race runs (pause the race first)");
            return false;
        }
        lastController = stick;
        Begin(world, fov);
        // The key or button that opened it stays away from the game, and is no photo.
        keyWas['P'] = key;
        return Active() && Frame(world, fov, headPose);
    }
    if(!race_clock::Paused() && race_clock::LastMoved() != 0 && tick - race_clock::LastMoved() < 200) {
        End("the race goes on");
        return false;
    }
    Update(headPose);
    if(!active) return false;
    Rebuild(camera, world);
    if(!vr) fov = camera.fov;
    return true;
}

bool Active() noexcept { return active.load(); }

bool BlocksDik(unsigned dik) noexcept {
    if(dik >= 256) return false;
    if(active.load()) return true;
    if(!holding[dik].load()) return false;
    const UINT vk = MapVirtualKeyW(dik & 0x7F, MAPVK_VSC_TO_VK_EX);
    if(vk && Down(int(vk))) return true;
    holding[dik] = false;
    return false;
}

bool BlocksPad() noexcept {
    if(active.load()) return true;
    if(!padHeld.load()) return false;
    XINPUT_GAMEPAD pad{};
    input::ReadPads(pad);
    if(pad.wButtons) return true;
    padHeld = false;
    return false;
}

bool FreezesDevices() noexcept { return active.load(); }
bool OwnRead() noexcept { return ownRead; }

bool TakeVrShot() noexcept { return shotWanted.exchange(false); }

// ---- monitor: the photo, then the panel on the picture ----
IDirect3DSurface9* panelSurface{};
unsigned panelSurfaceVersion = 0;
std::vector<BYTE> panelPixels;

void OnReset() noexcept {
    if(panelSurface) {
        panelSurface->Release();
        panelSurface = nullptr;
    }
}

void BeforePresent(IDirect3DDevice9* device) noexcept {
    if(!device || vr || !active.load()) return;
    if(flatShotWanted) {
        flatShotWanted = false;
        if(!screenshot::TakeFlat(device)) SetStatus(L"The photo could not be saved (see the log).");
    }
    if(!panelShown.load()) return;
    IDirect3DSurface9* back{};
    if(FAILED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back))) return;
    D3DSURFACE_DESC desc{};
    back->GetDesc(&desc);
    if(!panelSurface) {
        if(FAILED(device->CreateRenderTarget(kWidth, kHeight, desc.Format, D3DMULTISAMPLE_NONE, 0, TRUE, &panelSurface, nullptr))) {
            static unsigned told = 0;
            if(++told <= 3) Log("photo mode: no panel surface (format %d)", int(desc.Format));
            back->Release();
            return;
        }
        panelSurfaceVersion = 0;
    }
    if(panelSurfaceVersion != version.load()) {
        panelSurfaceVersion = version.load();
        panelPixels.assign(size_t(kWidth) * kHeight * 4, 0);
        D3DLOCKED_RECT locked{};
        if(Paint(panelPixels.data()) && SUCCEEDED(panelSurface->LockRect(&locked, nullptr, 0))) {
            for(unsigned y = 0; y < kHeight; ++y)
                memcpy(static_cast<BYTE*>(locked.pBits) + size_t(y) * locked.Pitch, &panelPixels[size_t(y) * kWidth * 4], kWidth * 4);
            panelSurface->UnlockRect();
        }
    }
    // On the right, at most 70 % of the picture's height.
    const float scale = (std::min)(1.0f, desc.Height * 0.7f / kHeight);
    const LONG w = LONG(kWidth * scale), h = LONG(kHeight * scale), margin = LONG(desc.Height * 0.04f);
    const RECT to{LONG(desc.Width) - w - margin, margin, LONG(desc.Width) - margin, margin + h};
    if(FAILED(device->StretchRect(panelSurface, nullptr, back, &to, D3DTEXF_LINEAR))) {
        static unsigned told = 0;
        if(++told <= 3) Log("photo mode: the panel could not be drawn on the picture");
    }
    back->Release();
}

bool PanelShown() noexcept { return active.load() && panelShown.load(); }
unsigned Version() noexcept { return version.load(); }

bool Paint(BYTE* pixels) noexcept {
    using namespace Gdiplus;
    if(!gdiplusReady) {
        GdiplusStartupInput startup;
        if(GdiplusStartup(&gdiplusToken, &startup, nullptr) != Ok) return false;
        gdiplusReady = true;
    }
    Bitmap bitmap(INT(kWidth), INT(kHeight), INT(kWidth * 4), PixelFormat32bppPARGB, pixels);
    if(bitmap.GetLastStatus() != Ok) return false;
    Graphics g(&bitmap);
    g.SetSmoothingMode(SmoothingModeAntiAlias);
    g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.Clear(Color(255, 24, 26, 30));
    const Color accentColor(255, 240, 150, 40);
    SolidBrush white(Color(255, 236, 240, 246)), grey(Color(255, 150, 156, 166)), accent(accentColor), highlight(Color(255, 60, 48, 30));
    Font title(L"Segoe UI", 44, FontStyleBold, UnitPixel), group(L"Segoe UI", 26, FontStyleBold, UnitPixel),
        normal(L"Segoe UI", 30, FontStyleRegular, UnitPixel), bold(L"Segoe UI", 30, FontStyleBold, UnitPixel),
        fine(L"Segoe UI", 23, FontStyleRegular, UnitPixel);
    StringFormat right;
    right.SetAlignment(StringAlignmentFar);
    auto text = [&](const wchar_t* s, float x, float y, float w, float h, Font& font, Brush& brush, const StringFormat* format = nullptr) {
        g.DrawString(s, -1, &font, RectF(x, y, w, h), format, &brush);
    };
    std::lock_guard guard(panelLock);
    text(L"PHOTO MODE", 36, 24, 570, 60, title, white);
    float y = 100;
    text(L"Camera", 36, y, 570, 36, group, accent);
    y += 38;
    wchar_t value[48];
    for(int i = 0; i < RowCount(); ++i) {
        const Row row = RowAt(i);
        if(i == selected) {
            g.FillRectangle(&highlight, 24.f, y - 2, 592.f, 42.f);
            Pen bar(accentColor, 6);
            g.DrawLine(&bar, 27.f, y, 27.f, y + 38);
        }
        const wchar_t* name = row == Row::FieldOfView ? L"Field of view" : row == Row::Tilt ? L"Tilt" : L"Move speed";
        if(row == Row::FieldOfView) swprintf_s(value, L"%.0f\x00B0", camera.fov);
        else if(row == Row::Tilt) swprintf_s(value, L"%+.0f\x00B0", std::fabs(camera.roll) < 0.008f ? 0.0f : camera.roll * 180 / kPi);
        else swprintf_s(value, L"\x00D7%g", double(kSpeeds[speedLevel]));
        text(name, 56, y, 360, 44, i == selected ? bold : normal, white);
        text(value, 330, y, 270, 44, i == selected ? bold : normal, i == selected ? accent : white, &right);
        y += 44;
    }
    y += 14;
    text(lastController ? L"Controller" : L"Keyboard and mouse", 36, y, 570, 36, group, accent);
    y += 38;
    static const wchar_t* keyboardHelp[] = {L"W A S D  move      E / Q  up / down",
                                            L"Mouse  look      Shift / Ctrl  faster / slower",
                                            L"Page Up / Down  zoom      Z / C  tilt",
                                            L"Middle button  clear zoom and tilt",
                                            L"R  starting view      P  save a photo",
                                            L"\x2191 \x2193 \x2190 \x2192  panel      H  hide the panel",
                                            L"Esc  back to the pause menu"};
    static const wchar_t* padHelp[] = {L"Left stick  move      Triggers  up / down",
                                       L"Right stick  look      Bumpers  slower / faster",
                                       L"D-pad  panel (hidden: zoom and tilt)",
                                       L"Right-stick click  clear zoom and tilt",
                                       L"Y  starting view      A  save a photo",
                                       L"View  hide the panel",
                                       L"B  back to the pause menu"};
    static const wchar_t* keyboardHelpVr[] = {L"W A S D  move where you look",
                                              L"E / Q  up / down      Mouse  turn",
                                              L"Shift / Ctrl  faster / slower",
                                              L"R  starting view      P  save a photo (3D)",
                                              L"\x2190 \x2192  move speed      H  hide the panel",
                                              L"Esc  back to the pause menu"};
    static const wchar_t* padHelpVr[] = {L"Left stick  move where you look",
                                         L"Triggers  up / down      Right stick  turn",
                                         L"Bumpers  slower / faster",
                                         L"Y  starting view      A  save a photo (3D)",
                                         L"D-pad \x2190 \x2192  move speed      View  hide the panel",
                                         L"B  back to the pause menu"};
    const wchar_t* const* lines = vr ? (lastController ? padHelpVr : keyboardHelpVr) : (lastController ? padHelp : keyboardHelp);
    const size_t count = vr ? std::size(keyboardHelpVr) : std::size(keyboardHelp);
    for(size_t i = 0; i < count; ++i) {
        text(lines[i], 36, y, 580, 34, fine, grey);
        y += 33;
    }
    y += 12;
    text(L"Photos go to Pictures\\DiRT 1 VR.", 36, y, 580, 34, fine, grey);
    y += 40;
    if(status[0]) text(status, 36, y, 580, 70, fine, white);
    return g.GetLastStatus() == Ok;
}

} // namespace dirt1vr::photo
