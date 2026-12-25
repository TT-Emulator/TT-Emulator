#include "Cafe/OS/RPL/COSModule.h"

bool mic_isActive(uint32 drcIndex);
void mic_updateOnAXFrame();

// Libretro frontends hand the GamePad microphone over through the microphone
// interface; the core registers a reader here instead of opening a host audio
// device (the libretro build has no audio-input backend).
typedef bool (*MicFrontendReadFn)(sint16* samples, sint32 count);
void mic_setFrontendReader(MicFrontendReadFn fn);

namespace mic
{
	COSModule* GetModule();
};