#pragma once
#include "common.h"

// DiRT's telemetry task (0x416380), run every frame of a race on the game's thread with the race
// time's step (0 on the start and results screens; not run at all in the pause menu). Hooked
// once here; the controller rumble (pad_rumble.cpp) reads the player's car in it, Photo Mode
// (photo_mode.cpp) asks whether the race stands still.
namespace dirt1vr::race_clock {

using Observer = void (*)(void* task, const double* step);
bool Install() noexcept;                    // at game code ready; false if the task is not as known
void SetObserver(Observer observer) noexcept;
// A race has run, and its time has stood still for at least 300 ms (the pause menu stops the
// task; the start and results screens run it with no step).
bool Paused() noexcept;
// When the race time last moved (GetTickCount64), 0: not yet.
ULONGLONG LastMoved() noexcept;

} // namespace dirt1vr::race_clock
