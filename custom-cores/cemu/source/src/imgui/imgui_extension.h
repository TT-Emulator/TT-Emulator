#pragma once
#include "imgui.h"

void ImRotateStart();
ImVec2 ImRotationCenter();
void ImRotateEnd(float rad, ImVec2 center = ImRotationCenter());

inline ImVec2 operator-(const ImVec2& l, const ImVec2& r) { return{ l.x - r.x, l.y - r.y }; }
inline bool operator<(const ImVec2& lhs, const ImVec2& rhs) { return lhs.x < rhs.x; }
inline bool operator>=(const ImVec2& lhs, const ImVec2& rhs) { return lhs.x >= rhs.x; }

bool ImGui_BeginPadDistinct(const char* name, bool* p_open, ImGuiWindowFlags flags, bool pad);

// Adds the fonts queued by ImGui_GetFont() to the atlas.  flushTextures submits
// the pending command buffer and drops the old font texture, which the
// standalone renderers need because their swapchain may still be using it.
// The libretro overlay calls it with false: it queues its sizes before the
// backend exists, and has nothing to flush yet.
void ImGui_PrecacheFonts(bool flushTextures = true);
void ImGui_ClearFonts();
ImFont* ImGui_GetFont(float size);
void ImGui_UpdateWindowInformation(bool mainWindow);
