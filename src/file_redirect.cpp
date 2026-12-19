#include "common.h"
#include "file_redirect.h"
#include <MinHook.h>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <mutex>

namespace dirt1vr::files {
namespace {

struct Served {
    std::wstring name; // under the game folder
    std::wstring copy;
    bool (*allow)();
    bool logged;
};
Served served[8];
int servedCount = 0;
std::mutex lock;

bool EndsWith(const wchar_t* path, const std::wstring& tail) {
    const size_t n = path ? wcslen(path) : 0, t = tail.size();
    if(n < t) return false;
    for(size_t i = 0; i < t; ++i) {
        wchar_t c = path[n - t + i];
        if(c == L'/') c = L'\\';
        if(towlower(c) != towlower(tail[i])) return false;
    }
    return n == t || path[n - t - 1] == L'\\' || path[n - t - 1] == L'/';
}
// The copy to open for this path (null: the file itself).
const wchar_t* CopyFor(const wchar_t* path, bool opening = true) {
    for(int i = 0; i < servedCount; ++i)
        if(EndsWith(path, served[i].name) && (!served[i].allow || served[i].allow())) {
            if(opening && !served[i].logged) {
                served[i].logged = true;
                Log("game files: DiRT reads %ls from the changed copy", served[i].name.c_str());
            }
            return served[i].copy.c_str();
        }
    return nullptr;
}

using CreateFileWFn = HANDLE(WINAPI*)(LPCWSTR, DWORD, DWORD, LPSECURITY_ATTRIBUTES, DWORD, DWORD, HANDLE);
using CreateFileAFn = HANDLE(WINAPI*)(LPCSTR, DWORD, DWORD, LPSECURITY_ATTRIBUTES, DWORD, DWORD, HANDLE);
CreateFileWFn realCreateFileW{};
CreateFileAFn realCreateFileA{};

HANDLE WINAPI HookCreateFileW(LPCWSTR name, DWORD access, DWORD share, LPSECURITY_ATTRIBUTES sa, DWORD disposition, DWORD flags, HANDLE templ) {
    if(const wchar_t* copy = CopyFor(name)) name = copy;
    return realCreateFileW(name, access, share, sa, disposition, flags, templ);
}
HANDLE WINAPI HookCreateFileA(LPCSTR name, DWORD access, DWORD share, LPSECURITY_ATTRIBUTES sa, DWORD disposition, DWORD flags, HANDLE templ) {
    if(name) {
        wchar_t wide[MAX_PATH]{};
        MultiByteToWideChar(CP_ACP, 0, name, -1, wide, MAX_PATH - 1);
        if(const wchar_t* copy = CopyFor(wide)) return realCreateFileW(copy, access, share, sa, disposition, flags, templ);
    }
    return realCreateFileA(name, access, share, sa, disposition, flags, templ);
}

// DiRT asks a file's size before it opens it (its loader reads that many bytes): a copy of
// another size must be reported as such.
using GetFileAttributesExAFn = BOOL(WINAPI*)(LPCSTR, GET_FILEEX_INFO_LEVELS, LPVOID);
using FindFirstFileAFn = HANDLE(WINAPI*)(LPCSTR, LPWIN32_FIND_DATAA);
GetFileAttributesExAFn realGetFileAttributesExA{};
FindFirstFileAFn realFindFirstFileA{};

const wchar_t* CopyForA(LPCSTR name) {
    if(!name || strpbrk(name, "*?")) return nullptr;
    static thread_local wchar_t wide[MAX_PATH];
    wide[0] = 0;
    MultiByteToWideChar(CP_ACP, 0, name, -1, wide, MAX_PATH - 1);
    return CopyFor(wide, false);
}
BOOL WINAPI HookGetFileAttributesExA(LPCSTR name, GET_FILEEX_INFO_LEVELS level, LPVOID info) {
    if(const wchar_t* copy = CopyForA(name)) return GetFileAttributesExW(copy, level, info);
    return realGetFileAttributesExA(name, level, info);
}
HANDLE WINAPI HookFindFirstFileA(LPCSTR name, LPWIN32_FIND_DATAA data) {
    const HANDLE found = realFindFirstFileA(name, data);
    if(found != INVALID_HANDLE_VALUE && data)
        if(const wchar_t* copy = CopyForA(name)) {
            WIN32_FILE_ATTRIBUTE_DATA a{};
            if(GetFileAttributesExW(copy, GetFileExInfoStandard, &a)) {
                data->nFileSizeHigh = a.nFileSizeHigh;
                data->nFileSizeLow = a.nFileSizeLow;
            }
        }
    return found;
}

template <class F> MH_STATUS HookExport(HMODULE module, const char* name, F detour, F* real) {
    void* target = reinterpret_cast<void*>(GetProcAddress(module, name));
    if(!target) return MH_ERROR_FUNCTION_NOT_FOUND;
    MH_STATUS s = MH_CreateHook(target, reinterpret_cast<void*>(detour), reinterpret_cast<void**>(real));
    return s == MH_OK ? MH_EnableHook(target) : s;
}

bool Hooked() {
    static bool tried = false, ok = false;
    if(tried) return ok;
    tried = true;
    HMODULE kernel = GetModuleHandleW(L"kernel32.dll");
    void* w = reinterpret_cast<void*>(GetProcAddress(kernel, "CreateFileW"));
    void* a = reinterpret_cast<void*>(GetProcAddress(kernel, "CreateFileA"));
    MH_STATUS sw = MH_CreateHook(w, reinterpret_cast<void*>(&HookCreateFileW), reinterpret_cast<void**>(&realCreateFileW));
    if(sw == MH_OK) sw = MH_EnableHook(w);
    MH_STATUS sa = MH_CreateHook(a, reinterpret_cast<void*>(&HookCreateFileA), reinterpret_cast<void**>(&realCreateFileA));
    if(sa == MH_OK) sa = MH_EnableHook(a);
    const MH_STATUS sx = HookExport(kernel, "GetFileAttributesExA", &HookGetFileAttributesExA, &realGetFileAttributesExA);
    const MH_STATUS sf = HookExport(kernel, "FindFirstFileA", &HookFindFirstFileA, &realFindFirstFileA);
    ok = sw == MH_OK && sa == MH_OK && sx == MH_OK && sf == MH_OK;
    if(!ok)
        Log("game files: file hooks failed (%s, %s, %s, %s)", MH_StatusToString(sw), MH_StatusToString(sa), MH_StatusToString(sx),
            MH_StatusToString(sf));
    return ok;
}

} // namespace

std::wstring WriteChanged(const wchar_t* name, const char* prefix, bool (*change)(std::string& text)) noexcept {
    wchar_t exe[MAX_PATH]{};
    GetModuleFileNameW(nullptr, exe, MAX_PATH);
    std::wstring path = exe;
    path = path.substr(0, path.find_last_of(L"\\/") + 1) + name;
    FILE* f{};
    if(_wfopen_s(&f, path.c_str(), L"rb") || !f) {
        Log("game files: %ls not readable", path.c_str());
        return {};
    }
    std::string text;
    char buffer[65536];
    for(size_t n; (n = fread(buffer, 1, sizeof buffer, f)) > 0;) text.append(buffer, n);
    fclose(f);
    if(!change(text)) return {};
    const wchar_t* dir = GetConfig().logDir;
    const wchar_t* leaf = wcsrchr(name, L'\\');
    wchar_t wide[64]{};
    MultiByteToWideChar(CP_UTF8, 0, prefix, -1, wide, 63);
    std::wstring copy = std::wstring(dir[0] ? dir : L".") + L"\\" + wide + L"-" + (leaf ? leaf + 1 : name);
    if(_wfopen_s(&f, copy.c_str(), L"wb") || !f) {
        Log("game files: %ls not writable", copy.c_str());
        return {};
    }
    const bool written = fwrite(text.data(), 1, text.size(), f) == text.size();
    fclose(f);
    return written ? copy : std::wstring();
}

bool Serve(const wchar_t* name, const std::wstring& copy, bool (*allow)()) noexcept {
    std::lock_guard<std::mutex> guard(lock);
    if(copy.empty() || servedCount >= int(std::size(served)) || !Hooked()) return false;
    served[servedCount] = {name, copy, allow};
    ++servedCount;
    return true;
}

} // namespace dirt1vr::files
