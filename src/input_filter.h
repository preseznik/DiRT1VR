#pragma once
#include "common.h"
#define DIRECTINPUT_VERSION 0x0800
#include <dinput.h>

// The game's keyboard, as DiRT reads it: DirectInput 8 only (GetDeviceState for the 256-byte key
// state, GetDeviceData for buffered key events). Every DirectInput keyboard shares one vtable, so
// those two functions are hooked once, where they live, and their results pass through:
//   1. the test pad (test builds only), which adds the keys a test script holds;
//   2. the settings panel (settings_panel.cpp), which takes away the keys it uses while open.
namespace dirt1vr::input {

// Test pad filters (test_pad.cpp): add to what the real call returned.
using StateFilter = HRESULT (*)(IDirectInputDevice8A* device, void* state, HRESULT hr);
using DataFilter = HRESULT (*)(IDirectInputDevice8A* device, DIDEVICEOBJECTDATA* data, DWORD* count, DWORD capacity, HRESULT hr);
void SetTestFilters(StateFilter state, DataFilter data) noexcept;
// The direct start's menu keys (direct_start.cpp), the same way, in every build.
void SetMenuFilters(StateFilter state, DataFilter data) noexcept;

// Hooks the keyboard once (any thread, before the game makes its devices). False if it cannot.
bool Install() noexcept;

} // namespace dirt1vr::input
