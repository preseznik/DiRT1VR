cmake_minimum_required(VERSION 3.24)
project(DiRT1VRNeuralHelper LANGUAGES CXX)
if(NOT WIN32 OR NOT MSVC OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
  message(FATAL_ERROR "The neural rendering helper requires MSVC x64")
endif()
# x64 helper for the Win32 game: frame transport, and DLSS 5 Neural Rendering with a
# player-supplied runtime. No NVIDIA SDK code is built in (see THIRD_PARTY_NOTICES.md).
add_executable(dirt1vr-neural-helper main.cpp neural.cpp)
target_compile_features(dirt1vr-neural-helper PRIVATE cxx_std_20)
target_compile_definitions(dirt1vr-neural-helper PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX)
target_compile_options(dirt1vr-neural-helper PRIVATE /W4 /EHsc)
target_link_libraries(dirt1vr-neural-helper PRIVATE d3d11 d3d12 dxgi d3dcompiler)
set_property(TARGET dirt1vr-neural-helper PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
# MIT caller shim (ComfyUI-DLSS5-NR, pinned commit 41dcdfa); the runtime checks the calling module's name.
add_library(dirt1vr-nr-caller SHARED third_party/nr-caller/caller_shim.cpp)
set_target_properties(dirt1vr-nr-caller PROPERTIES OUTPUT_NAME "nvngx.dll_dirt1vr"
  MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
add_dependencies(dirt1vr-neural-helper dirt1vr-nr-caller)
