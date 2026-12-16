#include "common.h"
#include "vr_screen.h"
#include "stereo.h"
#include <MinHook.h>
#include <initguid.h> // defines IID_IDirect3DDevice9On12 in this file
#include <d3d9on12.h>
#include <algorithm>

extern "C" {
extern const unsigned dirt1vr_slot_d3d9_CreateDevice, dirt1vr_slot_dev_Reset, dirt1vr_slot_dev_Present;
}

// The game's Direct3D 9 device: CreateDevice, Reset and Present are hooked through their vtable
// slots (vtable_slots.c). Present drives the VR frame loop; Reset releases what the VR module
// owns in D3DPOOL_DEFAULT. A cut-down rFactor1VR d3d9_trace.cpp; per-call tracing comes later,
// with the analysis of DiRT's renderer.
namespace dirt1vr {
namespace {

template<class T> T Slot(void* object, unsigned index) {
    return reinterpret_cast<T>((*static_cast<void***>(object))[index]);
}

bool Hook(void* target, void* detour, void** original, const char* name) {
    if(MH_CreateHook(target, detour, original) != MH_OK || MH_QueueEnableHook(target) != MH_OK) {
        Log("hook %s at %p FAILED", name, target);
        return false;
    }
    return true;
}

bool ApplyHooks() {
    const MH_STATUS status = MH_ApplyQueued();
    if(status != MH_OK) Log("MH_ApplyQueued failed: %d", status);
    return status == MH_OK;
}

using CreateDeviceFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3D9*, UINT, D3DDEVTYPE, HWND, DWORD, D3DPRESENT_PARAMETERS*, IDirect3DDevice9**);
using ResetFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, D3DPRESENT_PARAMETERS*);
using PresentFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, const RECT*, const RECT*, HWND, const RGNDATA*);
CreateDeviceFn realCreateDevice{};
ResetFn realReset{};
PresentFn realPresent{};
bool on12Requested = false;
LARGE_INTEGER frequency{}, lastPresent{};
double intervalSum = 0, intervalWorst = 0;
unsigned intervalCount = 0;

void LogPresentParameters(const char* what, const D3DPRESENT_PARAMETERS* p) {
    if(!p) return;
    Log("%s: back buffer %ux%u fmt %d count %u ms %d/%lu swap %d window %p windowed %d depth %d fmt %d flags %lx refresh %u interval %x",
        what, p->BackBufferWidth, p->BackBufferHeight, p->BackBufferFormat, p->BackBufferCount, p->MultiSampleType,
        p->MultiSampleQuality, p->SwapEffect, static_cast<void*>(p->hDeviceWindow), p->Windowed,
        p->EnableAutoDepthStencil, p->AutoDepthStencilFormat, p->Flags, p->FullScreen_RefreshRateInHz,
        p->PresentationInterval);
}

HRESULT STDMETHODCALLTYPE HookReset(IDirect3DDevice9* device, D3DPRESENT_PARAMETERS* p) {
    LogPresentParameters("Reset request", p);
    vr::OnReset();
    stereo::OnReset();
    const HRESULT hr = realReset(device, p);
    InterlockedIncrement(&GetCounters().resets);
    Log("Reset -> %08lx", hr);
    return hr;
}

HRESULT STDMETHODCALLTYPE HookPresent(IDirect3DDevice9* device, const RECT* a, const RECT* b, HWND w, const RGNDATA* r) {
    vr::OnPresent(device);
    const HRESULT hr = realPresent(device, a, b, w, r);
    const LONG presents = InterlockedIncrement(&GetCounters().presents);
    LARGE_INTEGER now{};
    QueryPerformanceCounter(&now);
    if(lastPresent.QuadPart) {
        const double interval = 1000.0 * double(now.QuadPart - lastPresent.QuadPart) / double(frequency.QuadPart);
        intervalSum += interval;
        intervalWorst = (std::max)(intervalWorst, interval);
        ++intervalCount;
    }
    lastPresent = now;
    if(presents == 1) Log("first Present -> %08lx", hr);
    if(intervalCount == 600) {
        Log("frames %ld: average %.2f ms, worst %.2f ms", presents, intervalSum / intervalCount, intervalWorst);
        intervalSum = intervalWorst = 0;
        intervalCount = 0;
        LogFlush();
    }
    return hr;
}

void HookDevice(IDirect3DDevice9* device) {
    static bool done = false;
    if(done) return;
    done = true;
    QueryPerformanceFrequency(&frequency);
    const bool reset = Hook(Slot<void*>(device, dirt1vr_slot_dev_Reset), reinterpret_cast<void*>(&HookReset),
                            reinterpret_cast<void**>(&realReset), "Reset");
    const bool present = Hook(Slot<void*>(device, dirt1vr_slot_dev_Present), reinterpret_cast<void*>(&HookPresent),
                              reinterpret_cast<void**>(&realPresent), "Present");
    const bool applied = ApplyHooks();
    Log("device hooks: Reset %d, Present %d, applied %d", reset, present, applied);
}

HRESULT STDMETHODCALLTYPE HookCreateDevice(IDirect3D9* d3d, UINT adapter, D3DDEVTYPE type, HWND focus, DWORD behavior,
                                           D3DPRESENT_PARAMETERS* p, IDirect3DDevice9** out) {
    D3DADAPTER_IDENTIFIER9 id{};
    d3d->GetAdapterIdentifier(adapter, 0, &id);
    Log("CreateDevice adapter %u '%s' type %d focus %p behavior %08lx", adapter, id.Description, type,
        static_cast<void*>(focus), behavior);
    LogPresentParameters("CreateDevice request", p);
    const HRESULT hr = realCreateDevice(d3d, adapter, type, focus, behavior, p, out);
    InterlockedIncrement(&GetCounters().deviceCreates);
    Log("CreateDevice -> %08lx device %p", hr, out ? static_cast<void*>(*out) : nullptr);
    if(SUCCEEDED(hr) && out && *out) {
        IUnknown* on12 = nullptr;
        if(SUCCEEDED((*out)->QueryInterface(IID_IDirect3DDevice9On12, reinterpret_cast<void**>(&on12)))) {
            InterlockedExchange(&GetCounters().on12Active, 1);
            Log("device is D3D9On12");
            on12->Release();
        } else if(on12Requested) {
            Log("device is NOT D3D9On12 although it was requested");
        }
        HookDevice(*out);
    }
    LogFlush();
    return hr;
}

} // namespace

IDirect3D9* ObserveDirect3D(IDirect3D9* d3d, bool on12) noexcept {
    InterlockedIncrement(&GetCounters().direct3dCreates);
    if(on12) on12Requested = true;
    if(!d3d) return d3d;
    static bool hooked = false;
    if(!hooked) {
        hooked = true;
        Hook(Slot<void*>(d3d, dirt1vr_slot_d3d9_CreateDevice), reinterpret_cast<void*>(&HookCreateDevice),
             reinterpret_cast<void**>(&realCreateDevice), "IDirect3D9::CreateDevice");
        ApplyHooks();
    }
    return d3d;
}

} // namespace dirt1vr
