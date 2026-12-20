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
const unsigned dirt1vr_slot_dev_CreateTexture = SLOT(IDirect3DDevice9, CreateTexture);
const unsigned dirt1vr_slot_dev_CreateVertexBuffer = SLOT(IDirect3DDevice9, CreateVertexBuffer);
const unsigned dirt1vr_slot_dev_CreateIndexBuffer = SLOT(IDirect3DDevice9, CreateIndexBuffer);
const unsigned dirt1vr_slot_dev_CreateRenderTarget = SLOT(IDirect3DDevice9, CreateRenderTarget);
const unsigned dirt1vr_slot_dev_CreateDepthStencilSurface = SLOT(IDirect3DDevice9, CreateDepthStencilSurface);
const unsigned dirt1vr_slot_dev_DrawIndexedPrimitive = SLOT(IDirect3DDevice9, DrawIndexedPrimitive);
const unsigned dirt1vr_slot_dev_DrawPrimitive = SLOT(IDirect3DDevice9, DrawPrimitive);
const unsigned dirt1vr_slot_dev_DrawPrimitiveUP = SLOT(IDirect3DDevice9, DrawPrimitiveUP);
const unsigned dirt1vr_slot_dev_DrawIndexedPrimitiveUP = SLOT(IDirect3DDevice9, DrawIndexedPrimitiveUP);
const unsigned dirt1vr_slot_dev_CreatePixelShader = SLOT(IDirect3DDevice9, CreatePixelShader);
const unsigned dirt1vr_slot_dev_SetPixelShader = SLOT(IDirect3DDevice9, SetPixelShader);
const unsigned dirt1vr_slot_dev_SetPixelShaderConstantF = SLOT(IDirect3DDevice9, SetPixelShaderConstantF);
