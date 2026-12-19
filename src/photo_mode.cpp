#define DIRECTINPUT_VERSION 0x0800
#include "photo_mode.h"
#include "input_filter.h"
#include "race_clock.h"
#include "stereo.h"
#include "neural.h"
#include <dinput.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cwchar>
#include <mutex>
#include <cstring>
#include <vector>
#include <string_view>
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
std::atomic<bool> menuEnter{}; // the pause menu's Photo Mode row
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

// DLSS 5 (neural.cpp; monitor only): N or its panel row in Photo Mode; while driving, the F8 panel.
bool photoNeural = false;
neural::State photoNeuralState = neural::State::Off;
uint64_t sceneKey = 0;
bool liveEnabled = true;
std::atomic<bool> drivingPanel{false}, escapeLatched{false};
int drivingSelected = 0;
bool NeuralPanel() { return !vr && neural::Configured(); }
// The panel's rows: the camera's (Photo Mode), then DLSS 5's on/off and its options.
enum class Kind { Camera, NeuralToggle, NeuralOption };
struct Entry {
    Kind kind;
    int index;
};
int EntryCount(bool driving) {
    const int neuralRows = NeuralPanel() ? 1 + int(neural::Option::Count) : 0;
    return driving ? neuralRows : RowCount() + neuralRows;
}
Entry EntryAt(bool driving, int i) {
    const int camera = driving ? 0 : RowCount();
    if(i < camera) return {Kind::Camera, i};
    if(i == camera) return {Kind::NeuralToggle, 0};
    return {Kind::NeuralOption, i - camera - 1};
}
const wchar_t* NeuralStateText(bool on, neural::State state) {
    if(!on) return L"Off";
    switch(state) {
    case neural::State::On: return L"On";
    case neural::State::Failed: return L"Unavailable";
    default: return L"Starting\x2026";
    }
}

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
    // From a view in the car: the car's chase view (its body drawn), and the camera starts behind it.
    float chasePosition[3], chaseForward[3];
    const bool chase = stereo::ChaseStart(world, chasePosition, chaseForward);
    if(resume) {
        camera = saved;
    } else {
        camera.position = Row3(world, 3);
        camera.forward = Normal(Row3(world, 2) * -1);
        if(chase) {
            camera.position = {chasePosition[0], chasePosition[1], chasePosition[2]};
            camera.forward = Normal(V3{chaseForward[0], chaseForward[1], chaseForward[2]});
        }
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
        resume ? "the last shot of this pause" : chase ? "behind the car, from a view in it" : "the game's view", camera.position.x, camera.position.y, camera.position.z, r.x, r.y, r.z,
        up.x, up.y, up.z, fov);
}

void End(const char* why) {
    if(!active.exchange(false)) return;
    stereo::ChaseEnd();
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

void SetPhotoNeural(bool on);
// Row values
void Adjust(Row row, int direction) {
    switch(row) {
    case Row::FieldOfView: camera.fov = std::clamp(camera.fov + direction, 5.0f, 100.0f); break;
    case Row::Tilt: camera.roll = std::clamp(camera.roll + direction * kPi / 180, -kPi / 4, kPi / 4); break;
    case Row::Speed: speedLevel = std::clamp(speedLevel + direction, 0, int(std::size(kSpeeds)) - 1); break;
    }
    Touch();
}

void SetPhotoNeural(bool on) {
    photoNeural = on;
    if(!on) {
        neural::ForgetStill();
        photoNeuralState = neural::State::Off;
    }
    Log("photo mode: DLSS 5 neural rendering %s", on ? "on" : "off");
    Touch();
}

void Change(bool driving, int at, int direction) {
    const Entry e = EntryAt(driving, at);
    if(e.kind == Kind::Camera) Adjust(RowAt(e.index), direction);
    else if(e.kind == Kind::NeuralToggle) {
        if(driving) {
            liveEnabled = !liveEnabled;
            Log("neural rendering: while driving %s (the F8 panel)", liveEnabled ? "on" : "off");
        } else SetPhotoNeural(!photoNeural);
    } else if(driving ? liveEnabled : photoNeural) neural::Adjust(neural::Option(e.index), direction);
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
#ifdef DIRT1VR_TEST_HOOKS
    static const float spin = [] {
        char v[16]{};
        return GetEnvironmentVariableA("DIRT1VR_TEST_PHOTO_SPIN", v, 16) ? float(atof(v)) : 0.0f;
    }();
    yaw += spin * kPi / 180 * dt; // degrees a second, for the tests (looking around)
#endif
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
    if(NeuralPanel() && pressed('N')) SetPhotoNeural(!photoNeural);
    if(pressed('H') || (padEdge & XINPUT_GAMEPAD_BACK)) {
        panelShown = !shown;
        Touch();
    }
    // The panel: Up / Down choose, Left / Right change (the D-pad too while it is shown).
    if(shown) {
        const auto dpad = [&](WORD b) { return (pad.wButtons & b) != 0; };
        const int count = EntryCount(false);
        if(upRepeat.Step(held(VK_UP) || dpad(XINPUT_GAMEPAD_DPAD_UP), tick)) { selected = (selected + count - 1) % count; Touch(); }
        if(downRepeat.Step(held(VK_DOWN) || dpad(XINPUT_GAMEPAD_DPAD_DOWN), tick)) { selected = (selected + 1) % count; Touch(); }
        if(leftRepeat.Step(held(VK_LEFT) || dpad(XINPUT_GAMEPAD_DPAD_LEFT), tick)) Change(false, selected, -1);
        if(rightRepeat.Step(held(VK_RIGHT) || dpad(XINPUT_GAMEPAD_DPAD_RIGHT), tick)) Change(false, selected, 1);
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
void EnterFromMenu() noexcept { menuEnter = true; }
bool Hooks() noexcept { return requested || neural::LiveRequested(); }

void Install() noexcept {
    wchar_t value[8]{};
    requested = !(GetEnvironmentVariableW(L"DIRT1VR_PHOTO_MODE", value, 8) && value[0] == L'0');
    vr = GetConfig().vr;
    neural::Install();
    if(neural::LiveRequested()) {
        input::InstallPad();
        Log("neural rendering: while driving, F8 opens the DLSS 5 panel");
    }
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
        // Enter: P (game window in front) or the right-stick click, while the race stands still. A
        // press while the race still runs (the pause menu is on its way) waits 1.5 s for it to stop.
        const bool p = Down('P'), front = GameWindowInFront() != nullptr;
        const bool key = front && p;
        if(p && !front && !keyWas['P']) {
            static unsigned told = 0;
            if(++told <= 5) Log("photo mode: P while another window is in front (DiRT's window takes the keys; click it first)");
        }
        XINPUT_GAMEPAD pad{};
        input::ReadPads(pad);
        const bool stick = (pad.wButtons & XINPUT_GAMEPAD_RIGHT_THUMB) != 0;
        const bool menu = menuEnter.exchange(false);
        const char* source = menu ? "the pause menu" : key && !keyWas['P'] ? "P" : stick && !(padWas & XINPUT_GAMEPAD_RIGHT_THUMB) ? "the right stick" : nullptr;
        keyWas['P'] = p;
        padWas = pad.wButtons;
        static ULONGLONG pendingUntil = 0;
        static const char* pendingSource = nullptr;
        static bool pendingStick = false;
        if(source) {
            pendingUntil = tick + 1500;
            pendingSource = source;
            pendingStick = stick && !menu && !key;
        }
        if(!pendingSource) return false;
        if(!race_clock::Paused()) {
            if(tick < pendingUntil) return false;
            static unsigned told = 0;
            if(++told <= 5) Log("photo mode: asked for (%s) while the race runs (pause the race first)", pendingSource);
            pendingSource = nullptr;
            return false;
        }
        Log("photo mode: asked for (%s)", pendingSource);
        pendingSource = nullptr;
        lastController = pendingStick;
        Begin(world, fov);
        // The key or button that opened it stays away from the game, and is no photo.
        keyWas['P'] = p;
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
    uint64_t key = 1469598103934665603ull; // FNV-1a of the camera: the DLSS 5 still is reused while it holds
    const float parts[] = {camera.position.x, camera.position.y, camera.position.z, camera.forward.x, camera.forward.y, camera.forward.z,
                           camera.roll, camera.fov};
    for(const BYTE b : std::string_view(reinterpret_cast<const char*>(parts), sizeof parts)) key = (key ^ b) * 1099511628211ull;
    sceneKey = key;
    return true;
}

bool Active() noexcept { return active.load(); }

bool BlocksDik(unsigned dik) noexcept {
    if(dik >= 256) return false;
    if(active.load()) return true;
    if(neural::LiveRequested()) {
        // The DLSS 5 driving panel: F8 always; the arrows and Esc while it is open, and the Esc
        // that closed it until it is let go.
        if(dik == DIK_F8) return true;
        if(drivingPanel.load() && (dik == DIK_UP || dik == DIK_DOWN || dik == DIK_LEFT || dik == DIK_RIGHT || dik == DIK_ESCAPE)) return true;
        if(dik == DIK_ESCAPE && escapeLatched.load()) {
            if(Down(VK_ESCAPE)) return true;
            escapeLatched = false;
        }
    }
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

WORD BlockedPadButtons() noexcept {
    return drivingPanel.load() ? WORD(XINPUT_GAMEPAD_DPAD_UP | XINPUT_GAMEPAD_DPAD_DOWN | XINPUT_GAMEPAD_DPAD_LEFT | XINPUT_GAMEPAD_DPAD_RIGHT) : 0;
}

bool FreezesDevices() noexcept { return active.load(); }
bool OwnRead() noexcept { return ownRead; }

bool TakeVrShot() noexcept { return shotWanted.exchange(false); }

// ---- monitor: DLSS 5, the photo, then the panel on the picture ----
IDirect3DSurface9* panelSurface{};
unsigned panelSurfaceVersion = 0, panelSurfaceWidth = 0, panelSurfaceHeight = 0;
bool panelSurfaceDriving = false;
std::vector<BYTE> panelPixels;
unsigned presentCount = 0, hudFrame = ~0u;

void OnReset() noexcept {
    if(panelSurface) {
        panelSurface->Release();
        panelSurface = nullptr;
    }
    neural::OnReset();
}

void BeforeHud(IDirect3DDevice9* device) noexcept {
    // Once a frame: the scene is finished, the race HUD comes next and stays sharp on top.
    if(vr || active.load() || !liveEnabled || !neural::LiveRequested() || hudFrame == presentCount) return;
    hudFrame = presentCount;
    neural::ApplyLive(device);
}

namespace {
unsigned PanelWidth(bool driving) { return driving || !NeuralPanel() ? kWidth : 2 * kWidth - 40; }
unsigned PanelHeight(bool driving) { return driving ? 640 : kHeight; }
bool PaintPanel(BYTE* pixels, unsigned width, unsigned height, bool driving) noexcept;

// The DLSS 5 driving panel's keys (F8, arrows, Esc) and D-pad, on the render thread.
struct {
    bool f8{}, escape{};
    WORD pad{};
} drivingWas;
void DrivingPanelInput() {
    const ULONGLONG tick = GetTickCount64();
    const bool keys = GameWindowInFront() != nullptr;
    const bool f8 = keys && Down(VK_F8), escape = keys && Down(VK_ESCAPE);
    if(f8 && !drivingWas.f8) {
        drivingPanel = !drivingPanel.load();
        upRepeat = downRepeat = leftRepeat = rightRepeat = {};
        Touch();
        Log("neural rendering: the driving panel %s", drivingPanel.load() ? "opens" : "closes");
    }
    if(drivingPanel.load() && escape && !drivingWas.escape) {
        drivingPanel = false;
        escapeLatched = true;
        Touch();
    }
    drivingWas.f8 = f8;
    drivingWas.escape = escape;
    if(!drivingPanel.load()) return;
    XINPUT_GAMEPAD pad{};
    input::ReadPads(pad);
    const auto dpad = [&](WORD b) { return (pad.wButtons & b) != 0; };
    const int count = EntryCount(true);
    if(upRepeat.Step((keys && Down(VK_UP)) || dpad(XINPUT_GAMEPAD_DPAD_UP), tick)) { drivingSelected = (drivingSelected + count - 1) % count; Touch(); }
    if(downRepeat.Step((keys && Down(VK_DOWN)) || dpad(XINPUT_GAMEPAD_DPAD_DOWN), tick)) { drivingSelected = (drivingSelected + 1) % count; Touch(); }
    if(leftRepeat.Step((keys && Down(VK_LEFT)) || dpad(XINPUT_GAMEPAD_DPAD_LEFT), tick)) Change(true, drivingSelected, -1);
    if(rightRepeat.Step((keys && Down(VK_RIGHT)) || dpad(XINPUT_GAMEPAD_DPAD_RIGHT), tick)) Change(true, drivingSelected, 1);
    static neural::State shown = neural::State::Off;
    if(neural::LiveState() != shown) {
        shown = neural::LiveState();
        Touch();
    }
}
} // namespace

void BeforePresent(IDirect3DDevice9* device) noexcept {
    ++presentCount;
    if(!device || vr) return;
    const bool photo = active.load();
    if(!photo && neural::LiveRequested()) DrivingPanelInput();
    else if(photo) drivingPanel = false;
    const bool driving = !photo && drivingPanel.load();
    if(photo && photoNeural) {
        const neural::State state = neural::ApplyStill(device, sceneKey);
        if(state != photoNeuralState) {
            photoNeuralState = state;
            Touch();
            if(state == neural::State::Failed) SetStatus(L"DLSS 5 is unavailable here (see neural-helper.log).");
        }
    }
    if(photo && flatShotWanted) {
        flatShotWanted = false;
        if(!screenshot::TakeFlat(device)) SetStatus(L"The photo could not be saved (see the log).");
    }
    if(!(photo && panelShown.load()) && !driving) return;
    IDirect3DSurface9* back{};
    if(FAILED(device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &back))) return;
    D3DSURFACE_DESC desc{};
    back->GetDesc(&desc);
    const unsigned width = PanelWidth(driving), height = PanelHeight(driving);
    if(panelSurface && (panelSurfaceWidth != width || panelSurfaceHeight != height)) {
        panelSurface->Release();
        panelSurface = nullptr;
    }
    if(!panelSurface) {
        if(FAILED(device->CreateRenderTarget(width, height, desc.Format, D3DMULTISAMPLE_NONE, 0, TRUE, &panelSurface, nullptr))) {
            static unsigned told = 0;
            if(++told <= 3) Log("photo mode: no panel surface (format %d)", int(desc.Format));
            back->Release();
            return;
        }
        panelSurfaceVersion = 0;
        panelSurfaceWidth = width;
        panelSurfaceHeight = height;
    }
    if(panelSurfaceVersion != version.load() || panelSurfaceDriving != driving) {
        panelSurfaceVersion = version.load();
        panelSurfaceDriving = driving;
        panelPixels.assign(size_t(width) * height * 4, 0);
        D3DLOCKED_RECT locked{};
        if(PaintPanel(panelPixels.data(), width, height, driving) && SUCCEEDED(panelSurface->LockRect(&locked, nullptr, 0))) {
            for(unsigned y = 0; y < height; ++y)
                memcpy(static_cast<BYTE*>(locked.pBits) + size_t(y) * locked.Pitch, &panelPixels[size_t(y) * width * 4], size_t(width) * 4);
            panelSurface->UnlockRect();
        }
    }
    // On the right, at most 70 % of the picture's height (and 60 % of its width).
    const float scale = (std::min)({1.0f, desc.Height * 0.7f / kHeight, desc.Width * 0.6f / width});
    const LONG w = LONG(width * scale), h = LONG(height * scale), margin = LONG(desc.Height * 0.04f);
    const RECT to{LONG(desc.Width) - w - margin, margin, LONG(desc.Width) - margin, margin + h};
    if(FAILED(device->StretchRect(panelSurface, nullptr, back, &to, D3DTEXF_LINEAR))) {
        static unsigned told = 0;
        if(++told <= 3) Log("photo mode: the panel could not be drawn on the picture");
    }
    back->Release();
}

bool PanelShown() noexcept { return active.load() && panelShown.load(); }
unsigned Version() noexcept { return version.load(); }

bool Paint(BYTE* pixels) noexcept { return PaintPanel(pixels, kWidth, kHeight, false); }

namespace {
bool PaintPanel(BYTE* pixels, unsigned width, unsigned height, bool driving) noexcept {
    using namespace Gdiplus;
    if(!gdiplusReady) {
        GdiplusStartupInput startup;
        if(GdiplusStartup(&gdiplusToken, &startup, nullptr) != Ok) return false;
        gdiplusReady = true;
    }
    Bitmap bitmap(INT(width), INT(height), INT(width * 4), PixelFormat32bppPARGB, pixels);
    if(bitmap.GetLastStatus() != Ok) return false;
    Graphics g(&bitmap);
    g.SetSmoothingMode(SmoothingModeAntiAlias);
    g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.Clear(Color(255, 24, 26, 30));
    const Color accentColor(255, 240, 150, 40);
    SolidBrush white(Color(255, 236, 240, 246)), grey(Color(255, 150, 156, 166)), accent(accentColor), highlight(Color(255, 60, 48, 30)),
        dimmed(Color(255, 96, 100, 108));
    Font title(L"Segoe UI", 44, FontStyleBold, UnitPixel), group(L"Segoe UI", 26, FontStyleBold, UnitPixel),
        normal(L"Segoe UI", 30, FontStyleRegular, UnitPixel), bold(L"Segoe UI", 30, FontStyleBold, UnitPixel),
        fine(L"Segoe UI", 23, FontStyleRegular, UnitPixel);
    StringFormat right;
    right.SetAlignment(StringAlignmentFar);
    auto text = [&](const wchar_t* s, float x, float y, float w, float h, Font& font, Brush& brush, const StringFormat* format = nullptr) {
        g.DrawString(s, -1, &font, RectF(x, y, w, h), format, &brush);
    };
    auto row = [&](float x, float y, bool chosen, const wchar_t* name, const wchar_t* value, bool dim) {
        if(chosen) {
            g.FillRectangle(&highlight, x - 12, y - 2, 592.f, 42.f);
            Pen bar(accentColor, 6);
            g.DrawLine(&bar, x - 9, y, x - 9, y + 38);
        }
        text(name, x + 20, y, 360, 44, chosen ? bold : normal, dim ? dimmed : white);
        text(value, x + 294, y, 270, 44, chosen ? bold : normal, dim ? dimmed : chosen ? accent : white, &right);
    };
    // DLSS 5: the on/off row and the options, from (x, y).
    auto neuralRows = [&](float x, float y, int first, int chosen, bool on, neural::State state) {
        row(x, y, chosen == first, L"Neural rendering", NeuralStateText(on, state), false);
        y += 44;
        for(int i = 0; i < int(neural::Option::Count); ++i) {
            const wchar_t* label{};
            wchar_t value[32];
            bool dim{};
            neural::Describe(neural::Option(i), label, value, dim);
            row(x, y, chosen == first + 1 + i, label, value, dim || !on);
            y += 44;
        }
        return y;
    };
    std::lock_guard guard(panelLock);
    if(driving) {
        text(L"DLSS 5", 36, 24, 570, 60, title, white);
        text(L"While driving", 36, 100, 570, 36, group, accent);
        float y = neuralRows(36, 138, 0, drivingSelected, liveEnabled, neural::LiveState()) + 14;
        text(L"\x2191 \x2193 / D-pad  choose      \x2190 \x2192  change", 36, y, 580, 34, fine, grey);
        text(L"F8 or Esc  close (the race goes on)", 36, y + 33, 580, 34, fine, grey);
        return g.GetLastStatus() == Ok;
    }
    text(L"PHOTO MODE", 36, 24, 570, 60, title, white);
    float y = 100;
    text(L"Camera", 36, y, 570, 36, group, accent);
    y += 38;
    wchar_t value[48];
    for(int i = 0; i < RowCount(); ++i) {
        const Row r = RowAt(i);
        const wchar_t* name = r == Row::FieldOfView ? L"Field of view" : r == Row::Tilt ? L"Tilt" : L"Move speed";
        if(r == Row::FieldOfView) swprintf_s(value, L"%.0f\x00B0", camera.fov);
        else if(r == Row::Tilt) swprintf_s(value, L"%+.0f\x00B0", std::fabs(camera.roll) < 0.008f ? 0.0f : camera.roll * 180 / kPi);
        else swprintf_s(value, L"\x00D7%g", double(kSpeeds[speedLevel]));
        row(36, y, i == selected, name, value, false);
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
    if(NeuralPanel()) {
        const float x = float(kWidth) - 4;
        text(L"DLSS 5", x, 24, 570, 60, title, white);
        text(L"Neural rendering (N)", x, 100, 570, 36, group, accent);
        const float end = neuralRows(x, 138, RowCount(), selected, photoNeural, photoNeuralState) + 14;
        text(L"The look applies to the photos you save.", x, end, 580, 34, fine, grey);
        text(L"Style and resolution changes restart it.", x, end + 33, 580, 34, fine, grey);
    }
    return g.GetLastStatus() == Ok;
}
} // namespace

} // namespace dirt1vr::photo
