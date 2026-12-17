#include "input_filter.h"
#include "settings_panel.h"
#include <MinHook.h>
#include <iterator>
#include <mutex>

namespace dirt1vr::input {
namespace {

using DeviceStateFn = HRESULT(STDMETHODCALLTYPE*)(IDirectInputDevice8A*, DWORD, void*);
using DeviceDataFn = HRESULT(STDMETHODCALLTYPE*)(IDirectInputDevice8A*, DWORD, DIDEVICEOBJECTDATA*, DWORD*, DWORD);
DeviceStateFn realDeviceState{};
DeviceDataFn realDeviceData{};
StateFilter testState{};
DataFilter testData{};
StateFilter menuState{};
DataFilter menuData{};

std::mutex lock;
IDirectInputDevice8A* keyboards[4]{};
IDirectInputDevice8A* others[8]{};

// The game's keyboard devices, told apart from its other DirectInput devices once each.
bool IsKeyboard(IDirectInputDevice8A* device) {
    std::lock_guard guard(lock);
    for(auto* known : keyboards) if(known == device) return true;
    for(auto* known : others) if(known == device) return false;
    DIDEVCAPS caps{sizeof caps};
    const bool keyboard = SUCCEEDED(device->GetCapabilities(&caps)) && GET_DIDEVICE_TYPE(caps.dwDevType) == DI8DEVTYPE_KEYBOARD;
    IDirectInputDevice8A** list = keyboard ? keyboards : others;
    const size_t slots = keyboard ? std::size(keyboards) : std::size(others);
    for(size_t i = 0; i < slots; ++i)
        if(!list[i]) { list[i] = device; break; }
    Log("input: DirectInput device %p is %s", static_cast<void*>(device), keyboard ? "a keyboard" : "not a keyboard");
    return keyboard;
}

HRESULT STDMETHODCALLTYPE HookDeviceState(IDirectInputDevice8A* device, DWORD size, void* data) {
    HRESULT hr = realDeviceState(device, size, data);
    if(size != 256 || !data || !IsKeyboard(device)) return hr;
    if(testState) hr = testState(device, data, hr);
    if(menuState) hr = menuState(device, data, hr);
    if(SUCCEEDED(hr)) {
        BYTE* keys = static_cast<BYTE*>(data);
        for(unsigned dik = 0; dik < 256; ++dik)
            if(keys[dik] && panel::BlocksDik(dik)) keys[dik] = 0;
    }
    return hr;
}

HRESULT STDMETHODCALLTYPE HookDeviceData(IDirectInputDevice8A* device, DWORD size, DIDEVICEOBJECTDATA* data, DWORD* count, DWORD flags) {
    const DWORD capacity = count ? *count : 0;
    HRESULT hr = realDeviceData(device, size, data, count, flags);
    if(!data || !count || size != sizeof(DIDEVICEOBJECTDATA) || (flags & DIGDD_PEEK) || !IsKeyboard(device)) return hr;
    if(testData) hr = testData(device, data, count, capacity, hr);
    if(menuData) hr = menuData(device, data, count, capacity, hr);
    if(SUCCEEDED(hr)) {
        DWORD kept = 0;
        for(DWORD i = 0; i < *count; ++i)
            if(!panel::BlocksDik(data[i].dwOfs)) data[kept++] = data[i];
        *count = kept;
    }
    return hr;
}

} // namespace

void SetTestFilters(StateFilter state, DataFilter data) noexcept {
    testState = state;
    testData = data;
}

void SetMenuFilters(StateFilter state, DataFilter data) noexcept {
    menuState = state;
    menuData = data;
}

bool Install() noexcept {
    static bool done = false, ok = false;
    if(done) return ok;
    done = true;
    HMODULE dinput = GetModuleHandleW(L"dinput8.dll");
    if(!dinput) dinput = LoadLibraryW(L"dinput8.dll");
    using CreateFn = HRESULT(WINAPI*)(HINSTANCE, DWORD, REFIID, void**, IUnknown*);
    const auto create = dinput ? reinterpret_cast<CreateFn>(GetProcAddress(dinput, "DirectInput8Create")) : nullptr;
    IDirectInput8A* direct{};
    IDirectInputDevice8A* keyboard{};
    if(!create || FAILED(create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8A, reinterpret_cast<void**>(&direct),
                                nullptr)) ||
       FAILED(direct->CreateDevice(GUID_SysKeyboard, &keyboard, nullptr))) {
        Log("input: no DirectInput keyboard to hook");
        if(direct) direct->Release();
        return false;
    }
    // Every keyboard device shares the vtable of this one; it stays alive so the functions do too.
    void** vtable = *reinterpret_cast<void***>(keyboard);
    MH_STATUS a = MH_CreateHook(vtable[9], reinterpret_cast<void*>(&HookDeviceState), reinterpret_cast<void**>(&realDeviceState));
    if(a == MH_OK) a = MH_EnableHook(vtable[9]);
    MH_STATUS b = MH_CreateHook(vtable[10], reinterpret_cast<void*>(&HookDeviceData), reinterpret_cast<void**>(&realDeviceData));
    if(b == MH_OK) b = MH_EnableHook(vtable[10]);
    Log("input: DirectInput keyboard GetDeviceState %s, GetDeviceData %s", MH_StatusToString(a), MH_StatusToString(b));
    ok = a == MH_OK && b == MH_OK;
    return ok;
}

} // namespace dirt1vr::input
