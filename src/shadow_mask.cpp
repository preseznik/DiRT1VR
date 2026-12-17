#include "common.h"
#include "stereo.h"
#include <MinHook.h>
#include <d3d9.h>
#include <cstring>
#include <mutex>
#include <unordered_map>

extern "C" const unsigned dirt1vr_slot_dev_CreatePixelShader, dirt1vr_slot_dev_SetPixelShader, dirt1vr_slot_dev_SetPixelShaderConstantF;

// The sun's shadows on the screen, per eye. DiRT draws the cascaded shadows as a screen-space
// shadow mask (TShadowMask): a full-screen pass rebuilds each pixel's view-space position from
// the depth map as (ndc.x * depth * screenProj.x, ndc.y * depth * screenProj.y, -depth) and
// looks it up in the cascades through the clip2depth0..2 matrices. screenProj holds the tangents
// of a centred field of view; an eye's is off-centre (wider towards its outer side), so in the
// eye passes every position came out shifted sideways, by up to a fifth of its distance in the
// left eye: the mask put shadow on lit parts and the other way round. The cockpit drew the
// steering wheel's rim with shadow (black on the black dashboard: "the left eye has no wheel"
// in the helmet view, found with an apitrace capture of car "sil").
// The fix, in the eye passes, for the two pixel shaders that have a screenProj constant: their
// screenProj becomes the eye's half-widths ((r - l) / 2, (t - b) / 2), and each clip2depth
// matrix takes the eye's centre offsets (ox, oy) = ((r + l) / 2, (t + b) / 2) into its z row:
// the true view position is (x - ox z, y - oy z, z), so row_z -= ox row_x + oy row_y.
namespace dirt1vr::shadow_mask {
namespace {

struct Patch {
    int screenProj = -1;      // register
    int clip2depth[3]{-1, -1, -1}; // first register of each matrix (4 rows)
};

using CreatePsFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, const DWORD*, IDirect3DPixelShader9**);
using SetPsFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, IDirect3DPixelShader9*);
using SetPsConstFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, UINT, const float*, UINT);
CreatePsFn realCreatePs{};
SetPsFn realSetPs{};
SetPsConstFn realSetPsConst{};

std::mutex lock;
std::unordered_map<IDirect3DPixelShader9*, Patch> patched; // shaders with a screenProj constant
const Patch* current{};    // the bound pixel shader's, if it is one of them
unsigned corrections = 0;
unsigned bothEyes = 0;       // bit 0: an eye with its centre to the left corrected, bit 1: to the right

// The constant table (CTAB comment) of shader model 2/3 bytecode: the registers named
// screenProj and clip2depth0..2.
bool ReadTable(const DWORD* code, Patch& patch) {
    if(!code) return false;
    for(const DWORD* p = code + 1; *p != 0x0000FFFF; ) {
        const DWORD token = *p;
        if((token & 0xFFFF) != 0xFFFE) break; // the comments come first
        const DWORD length = token >> 16;
        if(length >= 7 && p[1] == MAKEFOURCC('C', 'T', 'A', 'B')) {
            const auto* base = reinterpret_cast<const BYTE*>(p + 2);
            const size_t size = (length - 1) * sizeof(DWORD);
            const DWORD count = reinterpret_cast<const DWORD*>(base)[3];
            const DWORD info = reinterpret_cast<const DWORD*>(base)[4];
            for(DWORD i = 0; i < count && info + (i + 1) * 20 <= size; ++i) {
                const BYTE* entry = base + info + i * 20;
                const DWORD name = *reinterpret_cast<const DWORD*>(entry);
                const WORD set = *reinterpret_cast<const WORD*>(entry + 4);
                const WORD reg = *reinterpret_cast<const WORD*>(entry + 6);
                const WORD regs = *reinterpret_cast<const WORD*>(entry + 8);
                if(name >= size || set != 2 /* D3DXRS_FLOAT4 */) continue;
                const char* text = reinterpret_cast<const char*>(base + name);
                if(strnlen(text, size - name) == size - name) continue;
                if(strcmp(text, "screenProj") == 0) patch.screenProj = reg;
                else if(regs == 4 && strncmp(text, "clip2depth", 10) == 0 && text[10] >= '0' && text[10] <= '2' && !text[11])
                    patch.clip2depth[text[10] - '0'] = reg;
            }
            return patch.screenProj >= 0;
        }
        p += 1 + length;
    }
    return false;
}

HRESULT STDMETHODCALLTYPE HookCreatePs(IDirect3DDevice9* device, const DWORD* code, IDirect3DPixelShader9** out) {
    const HRESULT hr = realCreatePs(device, code, out);
    Patch patch;
    if(SUCCEEDED(hr) && out && *out && ReadTable(code, patch)) {
        std::lock_guard guard(lock);
        patched[*out] = patch;
        Log("shadow mask: pixel shader %p reads positions through screenProj c%d (clip2depth c%d c%d c%d): corrected per eye",
            static_cast<void*>(*out), patch.screenProj, patch.clip2depth[0], patch.clip2depth[1], patch.clip2depth[2]);
    }
    return hr;
}

HRESULT STDMETHODCALLTYPE HookSetPs(IDirect3DDevice9* device, IDirect3DPixelShader9* shader) {
    {
        std::lock_guard guard(lock);
        const auto found = shader ? patched.find(shader) : patched.end();
        current = found != patched.end() ? &found->second : nullptr;
    }
    return realSetPs(device, shader);
}

HRESULT STDMETHODCALLTYPE HookSetPsConst(IDirect3DDevice9* device, UINT start, const float* data, UINT count) {
    const Patch* patch = current;
    float sx, sy, ox, oy;
    if(!patch || !data || count == 0 || count > 32 || !stereo::EyeFrustum(sx, sy, ox, oy)) return realSetPsConst(device, start, data, count);
    float values[32][4];
    memcpy(values, data, count * sizeof values[0]);
    bool changed = false;
    if(patch->screenProj >= int(start) && patch->screenProj < int(start + count)) {
        float* v = values[patch->screenProj - start];
        v[0] = sx;
        v[1] = sy;
        changed = true;
    }
    for(int matrix : patch->clip2depth) {
        if(matrix < int(start) || matrix + 3 > int(start + count)) continue; // set as a whole matrix
        float* rx = values[matrix - start];
        float* ry = values[matrix - start + 1];
        float* rz = values[matrix - start + 2];
        for(int c = 0; c < 4; ++c) rz[c] -= ox * rx[c] + oy * ry[c];
        changed = true;
    }
    if(changed && ++corrections == 1) Log("shadow mask: positions rebuilt with the eye's field of view (centre offset %.3f, %.3f)", ox, oy);
    if(changed && bothEyes != 3) { // the end-to-end test's helmet-view check reads this line
        static float offsets[2]{};
        const int side = ox < 0 ? 0 : 1;
        offsets[side] = ox;
        if((bothEyes |= 1u << side) == 3)
            Log("shadow mask: corrected in both eyes (centre offsets %.3f and %.3f)", offsets[0], offsets[1]);
    }
    return realSetPsConst(device, start, changed ? values[0] : data, count);
}

} // namespace

void HookDevice(IDirect3DDevice9* device) noexcept {
    wchar_t off[4]{}; // DIRT1VR_SHADOW_MASK_FIX=0: the game's centred reconstruction (for comparison)
    GetEnvironmentVariableW(L"DIRT1VR_SHADOW_MASK_FIX", off, 4);
    if(!GetConfig().vr || !GetConfig().stereo || off[0] == L'0') {
        Log("shadow mask: not corrected per eye");
        return;
    }
    void** vtable = *reinterpret_cast<void***>(device);
    MH_Initialize();
    bool ok = MH_CreateHook(vtable[dirt1vr_slot_dev_CreatePixelShader], reinterpret_cast<void*>(&HookCreatePs), reinterpret_cast<void**>(&realCreatePs)) == MH_OK &&
              MH_CreateHook(vtable[dirt1vr_slot_dev_SetPixelShader], reinterpret_cast<void*>(&HookSetPs), reinterpret_cast<void**>(&realSetPs)) == MH_OK &&
              MH_CreateHook(vtable[dirt1vr_slot_dev_SetPixelShaderConstantF], reinterpret_cast<void*>(&HookSetPsConst), reinterpret_cast<void**>(&realSetPsConst)) == MH_OK;
    ok = ok && MH_EnableHook(vtable[dirt1vr_slot_dev_CreatePixelShader]) == MH_OK && MH_EnableHook(vtable[dirt1vr_slot_dev_SetPixelShader]) == MH_OK &&
         MH_EnableHook(vtable[dirt1vr_slot_dev_SetPixelShaderConstantF]) == MH_OK;
    Log("shadow mask: per-eye correction hooks %s", ok ? "on" : "FAILED");
}

} // namespace dirt1vr::shadow_mask
