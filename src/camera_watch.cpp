#include "common.h"
#include <cstdio>
#include <iterator>
#include <MinHook.h>
#include <d3d9.h>
extern "C" const unsigned dirt1vr_slot_dev_DrawIndexedPrimitive, dirt1vr_slot_dev_DrawPrimitive, dirt1vr_slot_dev_DrawPrimitiveUP,
    dirt1vr_slot_dev_DrawIndexedPrimitiveUP;
#ifdef DIRT1VR_TEST_HOOKS

// Test builds only (DIRT1VR_TEST_HOOKS), DIRT1VR_CAMERA_WATCH=<stereo frame>: in that frame's two
// eye passes, every DiRT.exe instruction that touches the main camera node's world, fov, aspect,
// projection or view-projection (+0x80..+0x1D0) is logged once per eye, with the field; as eye -1,
// those from the end of the frame before to the first eye pass (what reads the camera outside the
// eye passes: the scene's culling, stereo.cpp). The page(s)
// are guarded (PAGE_GUARD); a vectored handler records the access and single-steps the instruction
// to guard the page again. Slow, for two frames only. The same frame also records every draw
// call of both eyes (buffers, shaders, render states, vertex and pixel shader constants) and logs
// what differs between the eyes. Made for the helmet view's missing wheel (left eye): the CPU reads
// the camera the same way in both eyes and both eyes make the same draws with the same inputs,
// apart from the camera matrices; see the README's known issues.
namespace dirt1vr::camera_watch {
namespace {

constexpr unsigned kBegin = 0x80, kEnd = 0x1D0; // world (+0x80) to view-projection
const BYTE* node{};
uintptr_t pageLow{}, pageHigh{};
volatile LONG armed = 0;
int currentEye = -1;
struct Hit { uintptr_t eip; unsigned offset; int eye; unsigned count; };
Hit hits[512];
unsigned hitCount = 0;
thread_local bool rearm = false;

// The eye passes' indexed draws, to compare the two eyes' lists.
struct Draw { void* vb; void* ib; void* vs; void* tex0; INT base; UINT minIndex, vertices, start, primitives; UINT offset; void* vb1; UINT offset1; void* vb2; UINT offset2; void* vtex; DWORD state[8]; float plane[4]; RECT scissor; void* ps; void* depth; D3DVIEWPORT9 viewport; };
Draw draws[2][2048];
using Constants = float[256][4];
Constants* constants[2]{}; // per draw: vertex shader constants c0..c255
using PsConstants = float[32][4];
PsConstants* psConstants[2]{}; // per draw: pixel shader constants c0..c31
unsigned drawCount[2]{};
using DipFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, D3DPRIMITIVETYPE, INT, UINT, UINT, UINT, UINT);
DipFn realDip{};
// The other draw calls: one line each, per eye (type, count, stride, shader).
struct Other { int kind; UINT a, b, c; void* vs; void* tex0; };
Other others[2][256];
unsigned otherCount[2]{};
void RecordOther(IDirect3DDevice9* device, int kind, UINT a, UINT b, UINT c) {
    if(!armed || currentEye < 0 || otherCount[currentEye] >= std::size(others[0])) return;
    IDirect3DVertexShader9* vs{};
    IDirect3DBaseTexture9* tex{};
    device->GetVertexShader(&vs);
    device->GetTexture(0, &tex);
    others[currentEye][otherCount[currentEye]++] = {kind, a, b, c, vs, tex};
    if(vs) vs->Release();
    if(tex) tex->Release();
}
using DpFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, D3DPRIMITIVETYPE, UINT, UINT);
using DpUpFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, D3DPRIMITIVETYPE, UINT, const void*, UINT);
using DipUpFn = HRESULT(STDMETHODCALLTYPE*)(IDirect3DDevice9*, D3DPRIMITIVETYPE, UINT, UINT, UINT, const void*, D3DFORMAT, const void*, UINT);
DpFn realDp{};
DpUpFn realDpUp{};
DipUpFn realDipUp{};
HRESULT STDMETHODCALLTYPE HookDp(IDirect3DDevice9* d, D3DPRIMITIVETYPE t, UINT start, UINT count) {
    RecordOther(d, 1, start, count, 0);
    return realDp(d, t, start, count);
}
HRESULT STDMETHODCALLTYPE HookDpUp(IDirect3DDevice9* d, D3DPRIMITIVETYPE t, UINT count, const void* data, UINT stride) {
    RecordOther(d, 2, count, stride, 0);
    return realDpUp(d, t, count, data, stride);
}
HRESULT STDMETHODCALLTYPE HookDipUp(IDirect3DDevice9* d, D3DPRIMITIVETYPE t, UINT minIndex, UINT vertices, UINT count, const void* indices, D3DFORMAT f, const void* data, UINT stride) {
    RecordOther(d, 3, vertices, count, stride);
    return realDipUp(d, t, minIndex, vertices, count, indices, f, data, stride);
}
HRESULT STDMETHODCALLTYPE HookDip(IDirect3DDevice9* device, D3DPRIMITIVETYPE type, INT base, UINT minIndex, UINT vertices, UINT start, UINT primitives) {
    if(armed && currentEye >= 0 && drawCount[currentEye] < std::size(draws[0])) {
        Draw& d = draws[currentEye][drawCount[currentEye]++];
        IDirect3DVertexBuffer9* vb{}; UINT offset{}, stride{};
        IDirect3DIndexBuffer9* ib{};
        IDirect3DVertexShader9* vs{};
        IDirect3DBaseTexture9* tex{};
        device->GetStreamSource(0, &vb, &offset, &stride);
        device->GetIndices(&ib);
        device->GetVertexShader(&vs);
        device->GetTexture(0, &tex);
        IDirect3DVertexBuffer9* vb1{}; UINT offset1{}, stride1{};
        IDirect3DVertexBuffer9* vb2{}; UINT offset2{}, stride2{};
        IDirect3DBaseTexture9* vtex{};
        device->GetStreamSource(1, &vb1, &offset1, &stride1);
        device->GetStreamSource(2, &vb2, &offset2, &stride2);
        device->GetTexture(D3DVERTEXTEXTURESAMPLER0, &vtex);
        d = {vb, ib, vs, tex, base, minIndex, vertices, start, primitives, offset, vb1, offset1, vb2, offset2, vtex};
        static const D3DRENDERSTATETYPE states[8] = {D3DRS_CLIPPLANEENABLE, D3DRS_SCISSORTESTENABLE, D3DRS_ZENABLE, D3DRS_ZFUNC,
                                                     D3DRS_ZWRITEENABLE, D3DRS_CULLMODE, D3DRS_COLORWRITEENABLE, D3DRS_STENCILENABLE};
        for(int s = 0; s < 8; ++s) device->GetRenderState(states[s], &d.state[s]);
        device->GetClipPlane(0, d.plane);
        device->GetScissorRect(&d.scissor);
        device->GetViewport(&d.viewport);
        IDirect3DPixelShader9* ps{};
        device->GetPixelShader(&ps);
        d.ps = ps;
        if(ps) ps->Release();
        IDirect3DSurface9* depth{};
        device->GetDepthStencilSurface(&depth);
        d.depth = depth;
        if(depth) depth->Release();
        if(vb1) vb1->Release();
        if(vb2) vb2->Release();
        if(vtex) vtex->Release();
        if(!constants[currentEye]) constants[currentEye] = new Constants[std::size(draws[0])];
        device->GetVertexShaderConstantF(0, &constants[currentEye][drawCount[currentEye] - 1][0][0], 256);
        if(!psConstants[currentEye]) psConstants[currentEye] = new PsConstants[std::size(draws[0])];
        device->GetPixelShaderConstantF(0, &psConstants[currentEye][drawCount[currentEye] - 1][0][0], 32);
        DWORD alphaTest{}, alphaRef{}, alphaFunc{};
        device->GetRenderState(D3DRS_ALPHATESTENABLE, &alphaTest);
        device->GetRenderState(D3DRS_ALPHAREF, &alphaRef);
        device->GetRenderState(D3DRS_ALPHAFUNC, &alphaFunc);
        d.state[7] ^= (alphaTest << 8) ^ (alphaRef << 12) ^ (alphaFunc << 24); // compared with the other states
        if(vb) vb->Release();
        if(ib) ib->Release();
        if(vs) vs->Release();
        if(tex) tex->Release();
    }
    return realDip(device, type, base, minIndex, vertices, start, primitives);
}

void Guard() {
    DWORD old{};
    for(uintptr_t page = pageLow; page <= pageHigh; page += 0x1000)
        VirtualProtect(reinterpret_cast<void*>(page), 1, PAGE_READWRITE | PAGE_GUARD, &old);
}

LONG CALLBACK Handler(EXCEPTION_POINTERS* info) {
    const DWORD code = info->ExceptionRecord->ExceptionCode;
    if(code == STATUS_GUARD_PAGE_VIOLATION && armed) {
        const uintptr_t address = info->ExceptionRecord->ExceptionInformation[1];
        if(address < pageLow || address >= pageHigh + 0x1000) return EXCEPTION_CONTINUE_SEARCH;
        const uintptr_t eip = info->ContextRecord->Eip;
        const Host& host = GetHost();
        const uintptr_t at = address - uintptr_t(node);
        if(at >= kBegin && at < kEnd && eip >= host.textBegin && eip < host.textEnd) {
            uintptr_t key = eip;
            if(eip == 0x9CE59F) { // the point-depth function: log its caller (+ the depth's sign) instead
                const uintptr_t caller = *reinterpret_cast<const uintptr_t*>(info->ContextRecord->Ebp + 4);
                key = caller | 0x80000000u;
            }
            unsigned i = 0;
            for(; i < hitCount; ++i)
                if(hits[i].eip == key && hits[i].eye == currentEye && hits[i].offset == at) break;
            if(i < hitCount) ++hits[i].count;
            else if(hitCount < std::size(hits)) hits[hitCount++] = {key, unsigned(at), currentEye, 1};
        }
        info->ContextRecord->EFlags |= 0x100; // one step, then guard again
        rearm = true;
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    if(code == STATUS_SINGLE_STEP && rearm) {
        rearm = false;
        if(armed) Guard();
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    return EXCEPTION_CONTINUE_SEARCH;
}

} // namespace

unsigned Frame() noexcept {
    static unsigned frame = ~0u;
    if(frame == ~0u) {
        wchar_t value[12]{};
        frame = GetEnvironmentVariableW(L"DIRT1VR_CAMERA_WATCH", value, 12) ? unsigned(_wtoi(value)) : 0;
        if(frame) AddVectoredExceptionHandler(1, &Handler);
    }
    return frame;
}

void Begin(const BYTE* camera, int eye) noexcept {
    if(!realDip) if(IDirect3DDevice9* device = ObservedDevice()) {
        void* target = (*reinterpret_cast<void***>(device))[dirt1vr_slot_dev_DrawIndexedPrimitive];
        if(MH_CreateHook(target, reinterpret_cast<void*>(&HookDip), reinterpret_cast<void**>(&realDip)) == MH_OK) MH_EnableHook(target);
        void** vtable = *reinterpret_cast<void***>(device);
        if(MH_CreateHook(vtable[dirt1vr_slot_dev_DrawPrimitive], reinterpret_cast<void*>(&HookDp), reinterpret_cast<void**>(&realDp)) == MH_OK) MH_EnableHook(vtable[dirt1vr_slot_dev_DrawPrimitive]);
        if(MH_CreateHook(vtable[dirt1vr_slot_dev_DrawPrimitiveUP], reinterpret_cast<void*>(&HookDpUp), reinterpret_cast<void**>(&realDpUp)) == MH_OK) MH_EnableHook(vtable[dirt1vr_slot_dev_DrawPrimitiveUP]);
        if(MH_CreateHook(vtable[dirt1vr_slot_dev_DrawIndexedPrimitiveUP], reinterpret_cast<void*>(&HookDipUp), reinterpret_cast<void**>(&realDipUp)) == MH_OK) MH_EnableHook(vtable[dirt1vr_slot_dev_DrawIndexedPrimitiveUP]);
    }
    node = camera;
    currentEye = eye;
    pageLow = (uintptr_t(camera) + kBegin) & ~uintptr_t(0xFFF);
    pageHigh = (uintptr_t(camera) + kEnd - 1) & ~uintptr_t(0xFFF);
    InterlockedExchange(&armed, 1);
    Guard();
}

void End() noexcept {
    InterlockedExchange(&armed, 0);
    DWORD old{};
    for(uintptr_t page = pageLow; page <= pageHigh; page += 0x1000) VirtualProtect(reinterpret_cast<void*>(page), 1, PAGE_READWRITE, &old);
}

void Report() noexcept {
    static const char* const names[] = {"fov", "near", "far", "aspect"};
    Log("camera watch: %u distinct DiRT.exe accesses to the camera's world..view-projection (eye -1: the frame before, outside the eye passes)", hitCount);
    for(unsigned i = 0; i < hitCount; ++i) {
        const Hit& h = hits[i];
        char field[32];
        if(h.offset >= 0xE4 && h.offset < 0xF4) sprintf_s(field, "%s", names[(h.offset - 0xE4) / 4]);
        else if(h.offset >= 0x110 && h.offset < 0x150) sprintf_s(field, "projection[%u]", (h.offset - 0x110) / 4);
        else if(h.offset >= 0x150 && h.offset < 0x190) sprintf_s(field, "view[%u]", (h.offset - 0x150) / 4);
        else if(h.offset >= 0x190 && h.offset < 0x1D0) sprintf_s(field, "viewProjection[%u]", (h.offset - 0x190) / 4);
        else sprintf_s(field, "+%X", h.offset);
        if(h.eip & 0x80000000u) sprintf_s(field, "depth() from");
        Log("  eye %d %08x %-18s x%u", h.eye, unsigned(h.eip & 0x7FFFFFFFu), field, h.count);
    }
    // Matching draws (the same in both eyes): which vertex shader registers differ, grouped.
    {
        struct Group { uint32_t mask[8]; unsigned count, first0, first1; void* vs; };
        static Group groups[64];
        unsigned groupCount = 0;
        unsigned j = 0;
        for(unsigned i = 0; i < drawCount[1] && constants[0] && constants[1]; ++i) {
            const Draw& b = draws[1][i];
            for(; j < drawCount[0]; ++j) {
                const Draw& a = draws[0][j];
                if(a.vb == b.vb && a.ib == b.ib && a.vs == b.vs && a.tex0 == b.tex0 && a.base == b.base && a.start == b.start && a.primitives == b.primitives) break;
            }
            if(j == drawCount[0]) break;
            {
                char text[200]{};
                size_t used = 0;
                for(unsigned c = 0; c < 32 && used < sizeof text - 12; ++c)
                    if(memcmp(psConstants[0][j][c], psConstants[1][i][c], 16)) used += sprintf_s(text + used, sizeof text - used, "c%u ", c);
                static unsigned shown = 0;
                if(used && strcmp(text, "c20 ") && strcmp(text, "c0 c1 c2 c20 ") && shown++ < 40) {
                    Log("  ps constants differ: eye0 #%u eye1 #%u vs %p prims %u: %s", j, i, b.vs, b.primitives, text);
                    for(unsigned c = 0; c < 32; ++c)
                        if(memcmp(psConstants[0][j][c], psConstants[1][i][c], 16)) {
                            const float* x = psConstants[0][j][c];
                            const float* y = psConstants[1][i][c];
                            Log("      ps c%-2u %9.4f %9.4f %9.4f %9.4f | %9.4f %9.4f %9.4f %9.4f", c, x[0], x[1], x[2], x[3], y[0], y[1], y[2], y[3]);
                        }
                }
            }
            uint32_t mask[8]{};
            for(unsigned c = 0; c < 256; ++c)
                if(memcmp(constants[0][j][c], constants[1][i][c], 16)) mask[c / 32] |= 1u << (c % 32);
            unsigned g = 0;
            for(; g < groupCount; ++g)
                if(!memcmp(groups[g].mask, mask, sizeof mask)) break;
            if(g == groupCount && groupCount < std::size(groups)) groups[groupCount++] = {{mask[0], mask[1], mask[2], mask[3], mask[4], mask[5], mask[6], mask[7]}, 0, j, i, b.vs};
            if(g < groupCount) ++groups[g].count;
            if(draws[0][j].offset != b.offset || draws[0][j].vb1 != b.vb1 || draws[0][j].offset1 != b.offset1 || draws[0][j].vb2 != b.vb2 ||
               draws[0][j].offset2 != b.offset2 || draws[0][j].vtex != b.vtex)
                Log("  vertex input differs: eye0 #%u eye1 #%u vs %p vb %p off %u/%u  vb1 %p/%p off %u/%u  vb2 %p/%p off %u/%u  vtex %p/%p prims %u", j, i, b.vs, b.vb,
                    draws[0][j].offset, b.offset, draws[0][j].vb1, b.vb1, draws[0][j].offset1, b.offset1, draws[0][j].vb2, b.vb2, draws[0][j].offset2,
                    b.offset2, draws[0][j].vtex, b.vtex, b.primitives);
            {
                const Draw& a = draws[0][j];
                char what[256]{};
                size_t used = 0;
                static const char* const names[8] = {"clipEnable", "scissorOn", "zEnable", "zFunc", "zWrite", "cull", "colorWrite", "stencil"};
                for(int s = 0; s < 8; ++s)
                    if(a.state[s] != b.state[s]) used += sprintf_s(what + used, sizeof what - used, "%s %lu/%lu ", names[s], a.state[s], b.state[s]);
                if(a.ps != b.ps) used += sprintf_s(what + used, sizeof what - used, "ps ");
                if(a.depth != b.depth) used += sprintf_s(what + used, sizeof what - used, "depth surface ");
                if(memcmp(&a.viewport, &b.viewport, sizeof a.viewport)) used += sprintf_s(what + used, sizeof what - used, "viewport ");
                if(memcmp(&a.scissor, &b.scissor, sizeof a.scissor) && (a.state[1] || b.state[1]))
                    used += sprintf_s(what + used, sizeof what - used, "scissor %ld,%ld-%ld,%ld/%ld,%ld-%ld,%ld ", a.scissor.left, a.scissor.top, a.scissor.right,
                                      a.scissor.bottom, b.scissor.left, b.scissor.top, b.scissor.right, b.scissor.bottom);
                if(a.state[0] && memcmp(a.plane, b.plane, sizeof a.plane))
                    used += sprintf_s(what + used, sizeof what - used, "plane0 %.3f %.3f %.3f %.3f / %.3f %.3f %.3f %.3f ", a.plane[0], a.plane[1], a.plane[2],
                                      a.plane[3], b.plane[0], b.plane[1], b.plane[2], b.plane[3]);
                if(used) Log("  state differs: eye0 #%u eye1 #%u vs %p prims %u: %s", j, i, b.vs, b.primitives, what);
                if(a.state[0]) Log("  clip planes on: eye0 #%u mask %lx vs %p prims %u", j, a.state[0], b.vs, b.primitives);
                if(a.state[1]) Log("  scissor on: eye0 #%u vs %p prims %u rect %ld,%ld-%ld,%ld viewport %lu,%lu %lux%lu", j, b.vs, b.primitives, a.scissor.left,
                                   a.scissor.top, a.scissor.right, a.scissor.bottom, a.viewport.X, a.viewport.Y, a.viewport.Width, a.viewport.Height);
            }
            ++j;
        }
        Log("camera watch: matched draws by the vertex shader registers that differ between the eyes (%u groups)", groupCount);
        for(unsigned g = 0; g < groupCount; ++g) {
            char text[400]{};
            size_t used = 0;
            for(unsigned c = 0; c < 256; ++c) {
                if(!(groups[g].mask[c / 32] & (1u << (c % 32)))) continue;
                unsigned end = c;
                while(end + 1 < 256 && (groups[g].mask[(end + 1) / 32] & (1u << ((end + 1) % 32)))) ++end;
                used += sprintf_s(text + used, sizeof text - used, end > c ? "c%u-c%u " : "c%u ", c, end);
                c = end;
                if(used > sizeof text - 20) break;
            }
            Log("  %4u draws (first: eye0 #%u eye1 #%u vs %p): %s", groups[g].count, groups[g].first0, groups[g].first1, groups[g].vs, text);
            if(groups[g].count <= 12)
                for(unsigned c = 0; c < 256; ++c) {
                    if(!(groups[g].mask[c / 32] & (1u << (c % 32)))) continue;
                    const float* x = constants[0][groups[g].first0][c];
                    const float* y = constants[1][groups[g].first1][c];
                    Log("      c%-3u %9.4f %9.4f %9.4f %9.4f | %9.4f %9.4f %9.4f %9.4f", c, x[0], x[1], x[2], x[3], y[0], y[1], y[2], y[3]);
                }
        }
    }
    for(int e = 0; e < 2; ++e) {
        Log("camera watch: eye %d other draws: %u", e, otherCount[e]);
        for(unsigned i = 0; i < otherCount[e]; ++i) {
            const Other& o = others[e][i];
            Log("  eye %d %s %u %u %u vs %p tex %p", e, o.kind == 1 ? "DP" : o.kind == 2 ? "DPUP" : "DIPUP", o.a, o.b, o.c, o.vs, o.tex0);
        }
    }
    // The draws only one eye made, matched on buffers, shader, texture and range.
    for(int e = 0; e < 2; ++e) {
        Log("camera watch: eye %d made %u indexed draws; the ones the other eye did not make:", e, drawCount[e]);
        for(unsigned i = 0; i < drawCount[e]; ++i) {
            const Draw& a = draws[e][i];
            bool found = false;
            for(unsigned j = 0; j < drawCount[1 - e] && !found; ++j) {
                const Draw& b = draws[1 - e][j];
                found = a.vb == b.vb && a.ib == b.ib && a.vs == b.vs && a.tex0 == b.tex0 && a.base == b.base && a.start == b.start && a.primitives == b.primitives;
            }
            if(!found) Log("  eye %d draw %4u vb %p ib %p vs %p tex %p base %d min %u verts %u start %u prims %u", e, i, a.vb, a.ib, a.vs, a.tex0,
                           a.base, a.minIndex, a.vertices, a.start, a.primitives);
        }
    }
    LogFlush();
}

} // namespace dirt1vr::camera_watch
#endif
