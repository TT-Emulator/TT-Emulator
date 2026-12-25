#include "libretro_mic.h"
#include "libretro.h"
#include "libretro_state.h"

/* lr_log 由 libretro_vita3k.cpp 提供（形如 printf）。
   注意：前端日志回调只会替换 %s，其它格式符会被原样打印甚至误读参数，
   所以这里只传常量字符串 / %s。 */
extern void lr_log(enum retro_log_level level, const char *fmt, ...);

namespace LibretroMic
{
namespace
{
retro_microphone_interface s_iface = {};
retro_microphone_t *s_mic = nullptr;
bool s_queried = false;
int s_rate = 0;

void QueryOnce()
{
    if (s_queried)
        return;
    s_queried = true;
    if (!libretro.environ_cb)
        return;
    retro_microphone_interface iface = {};
    iface.interface_version = RETRO_MICROPHONE_INTERFACE_VERSION;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_MICROPHONE_INTERFACE, &iface) && iface.interface_version)
    {
        s_iface = iface;
        lr_log(RETRO_LOG_INFO, "[mic] frontend microphone interface available\n");
    }
    else
    {
        lr_log(RETRO_LOG_INFO, "[mic] frontend has no microphone interface\n");
    }
}
}

bool Available()
{
    QueryOnce();
    return s_iface.interface_version != 0 && s_iface.open_mic != nullptr;
}

bool Open(int rate)
{
    QueryOnce();
    if (s_iface.interface_version == 0 || !s_iface.open_mic)
        return false;

    if (s_mic && s_rate == rate)
    {
        if (s_iface.set_mic_state)
            s_iface.set_mic_state(s_mic, true);
        return true;
    }
    Close();

    retro_microphone_params_t params = {};
    params.rate = (unsigned)rate;
    s_mic = s_iface.open_mic(&params);
    if (!s_mic)
    {
        lr_log(RETRO_LOG_WARN, "[mic] open_mic failed\n");
        return false;
    }
    s_rate = rate;
    if (s_iface.set_mic_state)
        s_iface.set_mic_state(s_mic, true);
    lr_log(RETRO_LOG_INFO, "[mic] opened for SceAudioIn\n");
    return true;
}

void Close()
{
    if (s_mic && s_iface.set_mic_state)
        s_iface.set_mic_state(s_mic, false);
    if (s_mic && s_iface.close_mic)
        s_iface.close_mic(s_mic);
    s_mic = nullptr;
    s_rate = 0;
}

int Read(int16_t *dest, int frames)
{
    if (!s_mic || !s_iface.read_mic || !dest || frames <= 0)
        return 0;
    int got = s_iface.read_mic(s_mic, dest, (size_t)frames);
    if (got < 0)
        return 0;
    if (got > frames)
        got = frames;
    return got;
}
}
