#include "race_clock.h"
#include <MinHook.h>
#include <atomic>

namespace dirt1vr::race_clock {
namespace {

constexpr build::Site kTelemetryTask[build::Count] = {{0x416380, "55 8b ec 83 e4 f0 81 ec b4 00 00 00 8b 45 08 f2"}};
using TaskFn = void(__fastcall*)(void*, void*, const double*);
TaskFn realTask{};
std::atomic<Observer> observer{};
std::atomic<ULONGLONG> lastTask{0}, lastMoved{0};

void __fastcall HookTask(void* task, void* edx, const double* step) {
    realTask(task, edx, step);
    const ULONGLONG now = GetTickCount64();
    lastTask = now;
    if(step && *step > 0) lastMoved = now;
    if(Observer watch = observer.load()) watch(task, step);
}

} // namespace

bool Install() noexcept {
    static int done = -1;
    if(done >= 0) return done == 1;
    done = 0;
    const build::Site* task = ForBuild(kTelemetryTask);
    if(!task || !build::Matches(*task)) {
        Log("race clock: the telemetry task is not as known in this DiRT.exe");
        return false;
    }
    MH_STATUS status = MH_CreateHook(reinterpret_cast<void*>(task->at), reinterpret_cast<void*>(&HookTask), reinterpret_cast<void**>(&realTask));
    if(status == MH_OK) status = MH_EnableHook(reinterpret_cast<void*>(task->at));
    Log("race clock: telemetry task hook at %08x: %s", unsigned(task->at), MH_StatusToString(status));
    done = status == MH_OK ? 1 : 0;
    return done == 1;
}

void SetObserver(Observer watch) noexcept { observer = watch; }

bool Paused() noexcept {
    // DiRT's pause menu stops the task altogether; the start and results screens run it with no step.
    const ULONGLONG now = GetTickCount64();
    return lastTask.load() && now - lastMoved.load() >= 300;
}

ULONGLONG LastMoved() noexcept { return lastMoved.load(); }

} // namespace dirt1vr::race_clock
