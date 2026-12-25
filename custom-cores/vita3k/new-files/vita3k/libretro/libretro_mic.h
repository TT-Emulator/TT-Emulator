#pragma once

#include <cstdint>

/* DualSense/前端麦克风桥接：把 libretro 的麦克风接口包成极简三件套，
   给 SceAudioIn 用（BUILD_LIBRETRO 构建下原来只能 memset 静音）。 */

namespace LibretroMic
{
// 按给定采样率请求前端麦克风（并置为活动状态）。返回是否可用。
bool Open(int rate);

// 关闭并释放（退出核心/端口释放时调用）。
void Close();

// 读取 S16 单声道样本，返回实际填充帧数（不足部分调用方补 0）。
int Read(int16_t *dest, int frames);

// 前端是否给了可用的麦克风接口。
bool Available();
}
