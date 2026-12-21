cmake_minimum_required(VERSION 3.24)
project(DiRT1VR LANGUAGES C CXX)

if(NOT WIN32 OR NOT MSVC OR NOT CMAKE_SIZEOF_VOID_P EQUAL 4)
  message(FATAL_ERROR "DiRT1VR native components require MSVC Win32 (DiRT.exe is 32-bit)")
endif()
set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin")
find_package(Python3 REQUIRED COMPONENTS Interpreter)
add_subdirectory(.deps/minhook EXCLUDE_FROM_ALL)
set(BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(BUILD_API_LAYERS OFF CACHE BOOL "" FORCE)
set(BUILD_CONFORMANCE_TESTS OFF CACHE BOOL "" FORCE)
set(BUILD_LOADER ON CACHE BOOL "" FORCE)
set(DYNAMIC_LOADER OFF CACHE BOOL "" FORCE)
add_subdirectory(.deps/OpenXR-SDK EXCLUDE_FROM_ALL)
set_property(TARGET openxr_loader PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

# Forwarders for every export of the 32-bit system d3d9.dll, by name or by ordinal.
execute_process(COMMAND "${Python3_EXECUTABLE}" "${CMAKE_SOURCE_DIR}/tools/generate_exports.py"
  "$ENV{WINDIR}/SysWOW64/d3d9.dll" "${CMAKE_BINARY_DIR}"
  COMMAND_ERROR_IS_FATAL ANY)
set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS tools/generate_exports.py)

# The proxy must never import from d3d9.dll itself (it *is* d3d9.dll): no d3d9.lib.
add_library(d3d9 SHARED src/proxy.cpp src/host.cpp src/device_hooks.cpp src/vr_screen.cpp src/stereo.cpp
  src/scene_probe.cpp src/window_pause.cpp src/eye_resolution.cpp src/settings_panel.cpp src/perf_display.cpp src/window_present.cpp src/device_buttons.cpp src/input_filter.cpp src/cockpit_start.cpp src/crash_watch.cpp src/startup_movies.cpp src/screenshot.cpp src/pad_rumble.cpp src/direct_start.cpp src/race_start.cpp src/file_redirect.cpp src/osd_parts.cpp src/post_blur.cpp src/pause_photo.cpp
  src/ffb_scale.cpp src/gearbox.cpp
    src/background_play.cpp src/perf_summary.cpp src/camera_watch.cpp src/shadow_mask.cpp src/fe_data_watch.cpp src/race_clock.cpp src/photo_mode.cpp src/neural.cpp src/neural_bridge.cpp
  src/vtable_slots.c "${CMAKE_BINARY_DIR}/exports.def")
# Test-only hooks (the virtual gamepad of src/test_pad.cpp): tools\build.ps1 -TestHooks, never a release.
option(DIRT1VR_TEST_HOOKS "Build the test-only hooks into d3d9.dll" OFF)
if(DIRT1VR_TEST_HOOKS)
  target_sources(d3d9 PRIVATE src/test_pad.cpp)
  target_compile_definitions(d3d9 PRIVATE DIRT1VR_TEST_HOOKS=1)
endif()
target_include_directories(d3d9 PRIVATE src "${CMAKE_BINARY_DIR}")
target_compile_definitions(d3d9 PRIVATE WIN32_LEAN_AND_MEAN NOMINMAX)
target_compile_options(d3d9 PRIVATE $<$<COMPILE_LANGUAGE:CXX>:/W4 /EHsc>)
target_link_libraries(d3d9 PRIVATE minhook bcrypt shell32 ole32 winmm openxr_loader d3d12.lib d3d11.lib dxgi.lib dxguid.lib d3dcompiler.lib gdiplus.lib pdh.lib dinput8.lib windowscodecs.lib delayimp.lib)
# Only VR sessions use these. Ordinary desktop runs do not load them.
target_link_options(d3d9 PRIVATE /DELAYLOAD:d3d12.dll /DELAYLOAD:d3d11.dll /DELAYLOAD:dxgi.dll /DELAYLOAD:d3dcompiler_47.dll /DELAYLOAD:gdiplus.dll /DELAYLOAD:pdh.dll /DELAYLOAD:dinput8.dll)
