#include "common.h"
#include "input_filter.h"
#include "rumble_effects.h"
#include "race_clock.h"
#include <MinHook.h>
#include <xinput.h>
#include <algorithm>
#include <atomic>
#include <cmath>

// Controller rumble: the game's own, stronger (DIRT1VR_RUMBLE=PERCENT, 100-400), and rumble from
// the engine and braking on top of it (DIRT1VR_RUMBLE_ENGINE / DIRT1VR_RUMBLE_BRAKING=PERCENT,
// 0-100), as in DiRT2VR, GRID Autosport VR and rFactor1VR.
//
// DiRT drives an Xbox controller's two motors itself, through XInputSetState (xinput1_3), from its
// force feedback system (forcefeedback\effectsetup.xml: surfaces, impacts, the engine at idle),
// mostly weak on a controller. Each motor's level x (0-1) becomes 1 - (1 - x)^(PERCENT / 100): weak
// rumble about PERCENT / 100 times stronger, strong rumble easing towards full. Stopping (both
// motors 0) stays stopping.
//
// Engine and braking read the player's car straight from the game (DiRT 1 sends no engine speed in
// its UDP telemetry, and the siblings' telemetry route would need the <motion> setting changed):
// DiRT's telemetry task (0x416380, updated every frame whether or not the telemetry is on) finds
// the player's vehicle the same way the game does there: its race [task + 0x14], that race's
// players [race + 0x215C], the first human player (0x83DF60) and its vehicle [player + 0x24].
// The vehicle's engine speed [+0x5E58] and its top [+0x5D74], in rad/s (the HUD's shift light,
// 0x686380), its gear [+0x5F30] (the HUD's dial, 0x6A5B71),
// throttle and brake [+0x5648, +0x564C], velocity ([vehicle + 0x55E4] -> [+8] + 0x1D0) and its
// wheels' speeds ([+0x6054] x [+0x6030] a wheel, 0x130 apart) (the telemetry packet, 0x7FBC20).
// The effects themselves (rumble_effects.h) are the siblings', with the engine also on the heavy
// motor, wheelspin and a kick at each gear change; the controller gets the stronger of
// the game's rumble and the added one on each motor, only while it is in use (its sticks, triggers
// or buttons moved in the last 20 s: DiRT also rumbles a controller nobody drives with).
namespace dirt1vr::pad_rumble {
namespace {

using SetStateFn = DWORD(WINAPI*)(DWORD, XINPUT_VIBRATION*);
SetStateFn realSetState{};
float strength = 1;
double engineShare = 0, brakeShare = 0;
WORD gameMax[2]{}, sentMax[2]{};
ULONGLONG loggedAt = 0;
unsigned calls = 0, sends = 0, raised = 0; // sends to the controller, those where the added rumble was the stronger

WORD Scale(WORD level) {
    if(!level) return 0;
    const double x = level / 65535.0;
    return WORD(std::lround((1 - std::pow(1 - x, double(strength))) * 65535.0));
}

// ---- The player's car, read on the game's thread by the telemetry task hook

constexpr build::Site kHumanPlayer[build::Count] = {{0x83DF60, "e9 8b ff ff ff"}};
// The shift light's read of the engine speed and its top, the dial's of the gear, and the telemetry
// packet's of the controls.
constexpr build::Site kRevCounter[build::Count] = {{0x686380, "8b 01 f3 0f 10 80 58 5e 00 00 f3 0f 5e 80 74 5d 00 00"}};
constexpr build::Site kGear[build::Count] = {{0x6A5B71, "8b 81 30 5f 00 00"}};
constexpr build::Site kPacketControls[build::Count] = {{0x7FBFC2, "f3 0f 10 86 48 56 00 00"}};

using PlayerFn = BYTE*(__fastcall*)(void*, void*, int);
PlayerFn humanPlayer{};

std::atomic<float> fxHeavy{0}, fxLight{0};
std::atomic<ULONGLONG> fxAt{0};            // when the task last computed them while the race time ran
bool watching = true;                      // the controllers' input is watched (else every one counts as in use)
std::atomic<DWORD> user{0};                // the controller the game rumbles
std::atomic<ULONGLONG> inputAt{0};         // when that controller's input last moved
std::atomic<WORD> gameLevel[2]{};          // the game's last command, after the strength
std::atomic<WORD> lastSent[2]{};
std::atomic<ULONGLONG> lastSentAt{0}, gameAt{0};
rumble::EngineRange range;

struct Stats {
    double engine = 0, brake = 0, rpmLow = 1e9, rpmHigh = 0, speed = 0;
    unsigned locks = 0, frames = 0, shifts = 0, spins = 0;
    bool wasSpinning = false;
    bool wasLocked = false;
} stats;
ULONGLONG statsAt = 0, lastMovedAt = 0;
constexpr double kRpm = 60 / (2 * 3.14159265358979); // rad/s to rpm, for the log
bool found = false;

void Send(DWORD controller, bool fromGame);

// 0: read; else the step that found nothing (1 no race, 2 no players, 3 no human player, 4 no
// vehicle, 5 no body, 6 a value not a number, 7 an access fault).
int ReadCar(void* task, rumble::Car& car) {
    __try {
        const BYTE* race = *reinterpret_cast<BYTE* const*>(static_cast<BYTE*>(task) + 0x14);
        if(!race) return 1;
        void* players = *reinterpret_cast<void* const*>(race + 0x215C);
        if(!players) return 2;
        const BYTE* player = humanPlayer(players, nullptr, 0);
        if(!player) return 3;
        const BYTE* v = *reinterpret_cast<BYTE* const*>(player + 0x24);
        if(!v) return 4;
        car.rpm = *reinterpret_cast<const float*>(v + 0x5E58);
        car.rpmMax = *reinterpret_cast<const float*>(v + 0x5D74);
        car.gear = *reinterpret_cast<const int*>(v + 0x5F30);
        car.throttle = *reinterpret_cast<const float*>(v + 0x5648);
        car.brake = *reinterpret_cast<const float*>(v + 0x564C);
        const BYTE* body = *reinterpret_cast<BYTE* const*>(v + 0x55E4);
        body = body ? *reinterpret_cast<BYTE* const*>(body + 8) : nullptr;
        if(!body) return 5;
        const float* velocity = reinterpret_cast<const float*>(body + 0x1D0);
        car.speed = std::sqrt(velocity[0] * velocity[0] + velocity[1] * velocity[1] + velocity[2] * velocity[2]);
        for(int wheel = 0; wheel < 4; ++wheel)
            car.wheel[wheel] = *reinterpret_cast<const float*>(v + 0x6054 + 0x130 * wheel) * *reinterpret_cast<const float*>(v + 0x6030 + 0x130 * wheel);
    } __except(EXCEPTION_EXECUTE_HANDLER) {
        return 7;
    }
    return std::isfinite(car.rpm) && std::isfinite(car.speed) && std::isfinite(car.throttle) && std::isfinite(car.brake) ? 0 : 6;
}

// The telemetry task's frame (race_clock.cpp), on the game's thread.
void OnTask(void* task, const double* step) {
    rumble::Car car{};
    const int read = ReadCar(task, car);
    static int lastRead = -1;
    if(read != lastRead && found) Log("rumble: the player's car %s (%d)", read ? "not found" : "found again", read);
    lastRead = read;
    if(read) return;
    const ULONGLONG now = GetTickCount64();
    if(!found) {
        found = true;
        Log("rumble: the player's car: engine %.0f rpm (top %.0f), gear %d, %.1f km/h", car.rpm * kRpm, car.rpmMax * kRpm, car.gear, car.speed * 3.6f);
    }
    if(step && *step > 0) lastMovedAt = now; // paused: the race time stands still
    range.Observe(car);
    rumble::Extra extra = rumble::Compute(car, range.Idle(), range.Max(), engineShare, brakeShare, now);
    // A gear change: a short kick on both motors (120 ms).
    static int lastGear = 0;
    static ULONGLONG shiftAt = 0;
    if(car.gear != lastGear) {
        if(lastGear && car.gear && car.speed > 1.0f) shiftAt = now, ++stats.shifts;
        lastGear = car.gear;
    }
    if(engineShare > 0 && shiftAt && now - shiftAt < 120) {
        const double kick = 0.3 + 0.7 * engineShare;
        extra.heavy = (std::max)(extra.heavy, kick);
        extra.light = (std::max)(extra.light, kick * 0.6);
    }
    const bool live = now - lastMovedAt <= 250;
    fxHeavy = live ? float(extra.heavy) : 0.0f;
    fxLight = live ? float(extra.light) : 0.0f;
    fxAt = now;
    if(now - gameAt > 30) Send(user, false); // the game's commands paused: the task's frame sends it
    if(live) {
        ++stats.frames;
        stats.engine = (std::max)(stats.engine, extra.engine);
        stats.brake = (std::max)(stats.brake, extra.brake);
        stats.rpmLow = (std::min)(stats.rpmLow, double(car.rpm));
        stats.rpmHigh = (std::max)(stats.rpmHigh, double(car.rpm));
        stats.speed = (std::max)(stats.speed, double(car.speed));
        if(extra.locked && !stats.wasLocked) ++stats.locks;
        stats.wasLocked = extra.locked;
        if(extra.spin && !stats.wasSpinning) ++stats.spins;
        stats.wasSpinning = extra.spin;
    }
    if(now - statsAt >= 10000) {
        if(stats.frames)
            Log("rumble: last 10 s: engine up to %.2f, braking up to %.2f, %u wheel locks, %u wheelspins, %u gear changes; engine %.0f-%.0f rpm (idle %.0f, top %.0f), up to %.0f km/h, controller %lu %s",
                stats.engine, stats.brake, stats.locks, stats.spins, stats.shifts, stats.rpmLow * kRpm, stats.rpmHigh * kRpm, range.Idle() * kRpm, range.Max() * kRpm, stats.speed * 3.6, user.load(),
                rumble::InUse(inputAt, now) ? "in use" : "not in use (no added rumble)");
        stats = {};
        statsAt = now;
    }
}

// ---- Sending: the stronger of the game's (after the strength) and the added rumble, per motor.
// No lock is held around XInput: DiRT calls it under its own locks (a lock here deadlocked the
// game's input thread against xinput's). The added rumble rides on the game's own commands; while
// they pause, the game's thread that computes it sends it (HookTask), and when it stops (the race
// left or paused), a watchdog thread gives the controller back the game's own level.

void Send(DWORD controller, bool fromGame) {
    const ULONGLONG now = GetTickCount64();
    const bool added = now - fxAt <= 200 && (!watching || rumble::InUse(inputAt, now));
    const WORD game[2] = {gameLevel[0], gameLevel[1]};
    XINPUT_VIBRATION v{rumble::Mixed(game[0], added ? fxHeavy.load() : 0), rumble::Mixed(game[1], added ? fxLight.load() : 0)};
    if(!fromGame && v.wLeftMotorSpeed == lastSent[0] && v.wRightMotorSpeed == lastSent[1] && now - lastSentAt < 250) return;
    lastSent[0] = v.wLeftMotorSpeed;
    lastSent[1] = v.wRightMotorSpeed;
    lastSentAt = now;
    realSetState(controller, &v);
    ++sends;
    if(v.wLeftMotorSpeed > game[0] || v.wRightMotorSpeed > game[1]) ++raised;
    sentMax[0] = (std::max)(sentMax[0], v.wLeftMotorSpeed);
    sentMax[1] = (std::max)(sentMax[1], v.wRightMotorSpeed);
}

DWORD WINAPI Watchdog(void*) {
    for(;;) {
        Sleep(100);
        const ULONGLONG now = GetTickCount64();
        if(now - fxAt > 300 && now - lastSentAt > 300 && (lastSent[0] != gameLevel[0] || lastSent[1] != gameLevel[1])) Send(user, false);
    }
}

// The game's reads of its controllers (input_filter.cpp's XInputGetState hook): which is in use.
void ObserveInput(DWORD controller, const XINPUT_GAMEPAD& pad) {
    if(controller != user || !rumble::Moved(pad)) return;
    const ULONGLONG now = GetTickCount64();
    if(!rumble::InUse(inputAt, now)) Log("rumble: controller %lu in use: engine and braking rumble on it", controller);
    inputAt = now;
}

DWORD WINAPI HookSetState(DWORD controller, XINPUT_VIBRATION* vibration) {
    if(!vibration) return realSetState(controller, vibration);
    if(!calls++) Log("rumble: the game's first rumble command for controller %lu", controller);
    gameMax[0] = (std::max)(gameMax[0], vibration->wLeftMotorSpeed);
    gameMax[1] = (std::max)(gameMax[1], vibration->wRightMotorSpeed);
    const ULONGLONG now = GetTickCount64();
    if(now - loggedAt >= 10000 && (gameMax[0] || gameMax[1] || sentMax[0] || sentMax[1])) {
        Log("rumble: strongest in the last 10 s: the game %u/%u, sent %u/%u (heavy/light motor, of 65535); the added rumble the stronger in %u of %u sends",
            gameMax[0], gameMax[1], sentMax[0], sentMax[1], raised, sends);
        gameMax[0] = gameMax[1] = sentMax[0] = sentMax[1] = 0;
        raised = sends = 0;
        loggedAt = now;
    }
    if(!engineShare && !brakeShare) {
        XINPUT_VIBRATION sent{Scale(vibration->wLeftMotorSpeed), Scale(vibration->wRightMotorSpeed)};
        sentMax[0] = (std::max)(sentMax[0], sent.wLeftMotorSpeed);
        sentMax[1] = (std::max)(sentMax[1], sent.wRightMotorSpeed);
        return realSetState(controller, &sent);
    }
    if(controller != user) {
        // Another controller: the game's command as it is, unless the game now rumbles that one
        // (the player took it), which then gets the added rumble; the old one is let go.
        XINPUT_VIBRATION sent{Scale(vibration->wLeftMotorSpeed), Scale(vibration->wRightMotorSpeed)};
        if(!sent.wLeftMotorSpeed && !sent.wRightMotorSpeed) return realSetState(controller, &sent);
        XINPUT_VIBRATION stop{};
        realSetState(user, &stop);
        user = controller;
        inputAt = 0;
    }
    gameLevel[0] = Scale(vibration->wLeftMotorSpeed);
    gameLevel[1] = Scale(vibration->wRightMotorSpeed);
    gameAt = GetTickCount64();
    Send(controller, true);
    return ERROR_SUCCESS;
}

unsigned Percent(const wchar_t* name, unsigned fallback, unsigned high) {
    wchar_t value[8]{};
    return GetEnvironmentVariableW(name, value, 8) ? (std::min)(unsigned(_wtoi(value)), high) : fallback;
}

} // namespace

void Install() noexcept {
    const unsigned percent = Percent(L"DIRT1VR_RUMBLE", 100, 400);
    const unsigned engine = Percent(L"DIRT1VR_RUMBLE_ENGINE", 0, 100), braking = Percent(L"DIRT1VR_RUMBLE_BRAKING", 0, 100);
    if(percent <= 100 && !engine && !braking) return;
    strength = float((std::max)(percent, 100u)) / 100;
    engineShare = engine / 100.0;
    brakeShare = braking / 100.0;
    const HMODULE xinput = GetModuleHandleW(L"xinput1_3.dll");
    void* target = xinput ? reinterpret_cast<void*>(GetProcAddress(xinput, "XInputSetState")) : nullptr;
    MH_STATUS status = target ? MH_CreateHook(target, reinterpret_cast<void*>(&HookSetState), reinterpret_cast<void**>(&realSetState))
                              : MH_ERROR_FUNCTION_NOT_FOUND;
    if(status == MH_OK) status = MH_EnableHook(target);
    Log("rumble: controller rumble at %.0f%%, engine %u%%, braking %u%% (XInputSetState hook %s)", strength * 100, engine, braking,
        MH_StatusToString(status));
    if(status != MH_OK || (!engine && !braking)) return;
    const build::Site* player = ForBuild(kHumanPlayer);
    const build::Site* revs = ForBuild(kRevCounter);
    const build::Site* gear = ForBuild(kGear);
    const build::Site* controls = ForBuild(kPacketControls);
    if(!player || !revs || !controls || !build::Matches(*player) || !build::Matches(*revs) || !gear || !build::Matches(*gear) || !build::Matches(*controls)) {
        Log("rumble: engine and braking rumble are not available for this DiRT.exe (the game's own rumble only)");
        engineShare = brakeShare = 0;
        return;
    }
    humanPlayer = reinterpret_cast<PlayerFn>(player->at);
    if(!race_clock::Install()) {
        Log("rumble: the telemetry task hook failed: the game's own rumble only");
        engineShare = brakeShare = 0;
        return;
    }
    if(!input::InstallPad()) {
        watching = false;
        Log("rumble: the controllers' input cannot be watched: every controller counts as in use");
    }
    race_clock::SetObserver(&OnTask);
    input::SetPadObserver(&ObserveInput);
    if(HANDLE thread = CreateThread(nullptr, 0, &Watchdog, nullptr, 0, nullptr)) CloseHandle(thread);
}

} // namespace dirt1vr::pad_rumble
