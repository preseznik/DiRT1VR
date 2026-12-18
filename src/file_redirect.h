#pragma once
#include <string>

// Game files read from a changed copy (the game folder is never written): DiRT opens the copy
// instead of the file whenever the file's owner allows it (CreateFileW/A, kernel32).
namespace dirt1vr::files {

// A changed copy of <game folder>\name: change() edits its text (false: not the text it knows);
// written as <log folder>\<prefix>-<file name>. Empty when it could not be made.
std::wstring WriteChanged(const wchar_t* name, const char* prefix, bool (*change)(std::string& text)) noexcept;
// From now on DiRT reads `copy` for <game folder>\name whenever allow() (null: always) says so.
bool Serve(const wchar_t* name, const std::wstring& copy, bool (*allow)()) noexcept;

} // namespace dirt1vr::files
