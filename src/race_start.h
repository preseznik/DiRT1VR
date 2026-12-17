#pragma once

// Direct start into a Rally World single race without DiRT's menus (race_start.cpp).
namespace dirt1vr::race_start {

bool Requested() noexcept; // DIRT1VR_DIRECT_START is set
void Install() noexcept;   // at game code ready

} // namespace dirt1vr::race_start
