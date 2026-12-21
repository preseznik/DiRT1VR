#pragma once
#include <windows.h>
#include <xinput.h>
#include <algorithm>
#include <cmath>
#include <cstdlib>

// Engine and braking rumble arithmetic (pad_rumble.cpp), the siblings' (DiRT2VR rumble_effects.h,
// GRID Autosport VR's port guide) on DiRT 1's car values instead of a telemetry packet.
namespace dirt1vr::rumble {

// The player's car now: engine speed and its top (rad/s), gear, throttle and brake 0-1, the car's
// speed and each wheel's rolling speed in m/s.
struct Car {
    float rpm, rpmMax, throttle, brake, speed, wheel[4];
    int gear;
};

// A motor's speed: the strongest of the game's (after the strength) and the added rumble (0-1).
inline WORD Mixed(WORD game, double extra) {
    return (std::max)(game, WORD(std::clamp(std::lround(extra * 65535.0), 0L, 65535L)));
}

// The engine speed's range: the top is the car's own (its shift light's), idle the lowest seen
// standing still, off the throttle, with the engine running (over 5% of the top; before that, 13%
// of the top). The engine can rev past the top on the start line.
struct EngineRange {
    double idle{}, top{};
    void Observe(const Car& car) {
        if(car.rpmMax > 1 && car.rpmMax < 5000) top = car.rpmMax;
        if(!(top > 0) || !(car.rpm > 0.05 * top)) return;
        if(std::fabs(car.speed) < 0.5 && car.throttle < 0.05f && (!idle || car.rpm < idle)) idle = car.rpm;
    }
    double Idle() const { return idle ? idle : 0.13 * top; }
    double Max() const { return top; }
};

// Engine and braking rumble now: heavy (left) and light (right) motor, 0-1. engineShare and
// brakeShare are the player's Engine and Braking (0-1); nowMs drives the pulses.
struct Extra {
    double heavy, light, engine, brake;
    bool locked, spin;
};
inline Extra Compute(const Car& car, double idle, double max, double engineShare, double brakeShare, unsigned long long nowMs) {
    Extra extra{};
    const double speed = std::fabs(double(car.speed)), throttle = std::clamp(double(car.throttle), 0.0, 1.0),
                 brake = std::clamp(double(car.brake), 0.0, 1.0);
    if(engineShare > 0.0 && max > idle + 1.0 && car.rpm > 0) {
        const double r = std::clamp((car.rpm - idle) / (max - idle), 0.0, 1.0);
        extra.engine = engineShare * (0.15 + 0.85 * r * r);
        extra.light = extra.engine;
        // Also on the heavy motor, a little weaker: many controllers (third-party pads such as a
        // GameSir T3s) barely turn their light motor at these speeds, and the engine went unfelt.
        extra.heavy = 0.6 * extra.engine;
        // The limiter: an 8 Hz pulse on the heavy motor.
        if(r > 0.97 && throttle > 0.8 && (nowMs / 62) % 2) extra.heavy = (std::max)(extra.heavy, engineShare * 0.35 + 0.2);
        // Wheelspin: a wheel turning over 40% (and 2 m/s) faster than the car moves, on the throttle; 15 Hz.
        double fastest = 0;
        for(float wheel : car.wheel) fastest = (std::max)(fastest, std::fabs(double(wheel)));
        if(throttle > 0.5 && fastest > 3.0 && fastest > 1.4 * speed + 2.0) {
            const double pulse = engineShare * ((nowMs / 33) % 2 ? 0.9 : 0.4);
            extra.heavy = (std::max)(extra.heavy, pulse);
            extra.light = (std::max)(extra.light, pulse);
            extra.spin = true;
        }
    }
    if(brakeShare > 0.0 && brake > 0.05 && speed > 1.0) {
        extra.brake = brakeShare * 0.6 * brake * (std::min)(1.0, speed / 20.0);
        double slowest = 1e9;
        for(float wheel : car.wheel) slowest = (std::min)(slowest, std::fabs(double(wheel)));
        // A wheel turning at under 60% of the car's speed: a lock. 12 Hz.
        if(brake > 0.2 && speed > 3.0 && slowest < 0.6 * speed) {
            extra.locked = true;
            const double pulse = brakeShare * ((nowMs / 40) % 2 ? 1.0 : 0.35);
            extra.brake = (std::max)(extra.brake, pulse);
            extra.light = (std::max)(extra.light, pulse * 0.8);
        }
        extra.heavy = (std::max)(extra.heavy, extra.brake);
    }
    return extra;
}

// A controller is in use when its buttons, triggers or sticks moved in the last 20 s. The game's
// own rumble is no sign of use: DiRT keeps rumbling a controller while the player drives with a
// keyboard or wheel.
constexpr unsigned long long InputHoldMs = 20000;
inline bool Moved(const XINPUT_GAMEPAD& pad) {
    return pad.wButtons || pad.bLeftTrigger > XINPUT_GAMEPAD_TRIGGER_THRESHOLD || pad.bRightTrigger > XINPUT_GAMEPAD_TRIGGER_THRESHOLD ||
           std::abs(pad.sThumbLX) > XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE || std::abs(pad.sThumbLY) > XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE ||
           std::abs(pad.sThumbRX) > XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE || std::abs(pad.sThumbRY) > XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE;
}
inline bool InUse(unsigned long long lastInputMs, unsigned long long nowMs) {
    return lastInputMs && nowMs - lastInputMs < InputHoldMs;
}

} // namespace dirt1vr::rumble
