#pragma once
// A game controller's or wheel's button as a VR shortcut (the recentre button): the device by its
// name (winmm joystick API, which sees DirectInput wheels and pads), the button 1..32.
namespace dirt1vr::device_buttons {

// Whether the configured recentre button is held (false when none is set or the device is absent).
bool RecenterHeld() noexcept;

} // namespace dirt1vr::device_buttons
