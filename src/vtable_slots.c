/* COM vtable slot numbers taken from the SDK's C declarations, so the proxy never hard-codes
   them. Compiled as C with CINTERFACE; the values are read by device_hooks.cpp. */
#define CINTERFACE
#include <windows.h>
#include <d3d9.h>
#include <stddef.h>

#define SLOT(type, method) (unsigned)(offsetof(type##Vtbl, method) / sizeof(void*))

const unsigned dirt1vr_slot_d3d9_CreateDevice = SLOT(IDirect3D9, CreateDevice);
const unsigned dirt1vr_slot_d3d9_GetAdapterModeCount = SLOT(IDirect3D9, GetAdapterModeCount);
const unsigned dirt1vr_slot_d3d9_EnumAdapterModes = SLOT(IDirect3D9, EnumAdapterModes);
const unsigned dirt1vr_slot_dev_Reset = SLOT(IDirect3DDevice9, Reset);
const unsigned dirt1vr_slot_dev_Present = SLOT(IDirect3DDevice9, Present);
const unsigned dirt1vr_slot_dev_SetRenderTarget = SLOT(IDirect3DDevice9, SetRenderTarget);
