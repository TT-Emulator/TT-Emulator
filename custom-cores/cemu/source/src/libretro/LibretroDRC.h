#pragma once

// Shared DRC (GamePad) display-layout state used by both the libretro entry
// point (CemuLibretroLinux.cpp) and the renderers that present into the
// libretro window FBO / shared Vulkan image. Defined in CemuLibretroLinux.cpp.


#include "Common/precompiled.h"

enum class LibretroScreenLayout
{
	Tv,               // TV only
	GamePad,          // GamePad only
	SideBySide,       // primary 80% + secondary 20%, side-by-side
	TopBottom,        // primary 70% on top, secondary 30% on bottom
	PictureInPicture, // primary fullscreen, secondary as small corner overlay
	// Both screens at native resolution in one output image: TV on the left,
	// the GamePad's 854x480 picture on the right, vertically centred.  RetroTool
	// splits this image into two independent windows; the usual composite
	// layouts scale one screen down to 20-30%, which is not enough to drive a
	// separate GamePad window.
	BothFull,
};

extern LibretroScreenLayout g_libretroScreenLayout;
extern bool g_libretroDRCPositionSwapped;

// Returns true when Cemu should actually present the requested screen for the
// active layout. Used both by OpenGLCanvasCallbacks::ShouldRenderScreen and
// by the Vulkan presentation blit.
bool LibretroDRC_ShouldRenderScreen(bool padView);

// Computes the destination viewport (in pixels) for the given screen inside
// a window/image of size dstWidth x dstHeight. Coordinate convention: top-left
// origin (Vulkan-style). The GL path converts to bottom-up Y at the callsite.
void LibretroDRC_ComputeViewport(bool padView,
	int dstWidth, int dstHeight,
	int& outX, int& outY, int& outWidth, int& outHeight);

// The screen whose size the frame handed to the frontend takes: the GamePad's
// with the GamePad Screen layout, the TV's with every other one.
bool LibretroDRC_OutputFollowsScreen(bool padView);

// The size the core's output started at (the Internal Resolution option),
// which the TV picture is handed over at unless a resolution pack sets it.
void LibretroDRC_DefaultOutputSize(uint32& width, uint32& height);

// The core's mouse cursor over the GamePad picture (RetroArch draws none).
// Where to draw it in an output image of width x height, top-left origin,
// and how many output pixels one cursor pixel takes; false while hidden or
// off the GamePad picture. Defined in CemuLibretro.cpp.
bool libretro_cursor_position(int width, int height, int& x, int& y, int& scale);

// An imgui overlay of Cemu's own - the software keyboard a title puts up for a
// name entry - wants to be drawn over the GamePad picture.  Standalone draws it
// into its swapchain; a libretro core has none, so VulkanRenderer draws it into
// the presentation image with these helpers.  Defined in CemuLibretro.cpp.
bool libretro_swkbd_render_wanted();

// The pointer over the output image, normalised 0..1 with a top-left origin,
// and whether it is pressed.  False until the pointer has moved once, so a
// keyboard nobody has touched does not show a hover highlight in its middle.
bool libretro_swkbd_pointer(float& x, float& y, bool& down);

// Called by the renderer once a native imgui overlay has been drawn.  The
// frontend polls the count through retro_swkbd_native_frames() to tell that the
// keyboard is on screen and it must not open an input dialog of its own.
void libretro_swkbd_native_frame_drawn();
// The arrow, one string per row: 'B' outline, 'W' fill, '.' transparent.
extern const char* const g_libretro_cursor_shape[];
extern const int g_libretro_cursor_rows;
