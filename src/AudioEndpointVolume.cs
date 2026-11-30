using System;
using NAudio.CoreAudioApi;

namespace RetroTool
{
    /// <summary>按设备名设置 Windows 音频端点的音量/静音（WASAPI）。</summary>
    internal static class AudioEndpointVolume
    {
        /// <summary>把名字匹配的播放端点解除静音并设为指定音量（0..1）；返回是否找到。</summary>
        public static bool SetVolumeByName(string friendlyName, float scalar)
        {
            if (string.IsNullOrEmpty(friendlyName)) return false;
            try
            {
                using (MMDeviceEnumerator en = new MMDeviceEnumerator())
                {
                    foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        if (!string.Equals(d.FriendlyName, friendlyName, StringComparison.OrdinalIgnoreCase) &&
                            d.FriendlyName.IndexOf(friendlyName, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            continue;
                        }
                        d.AudioEndpointVolume.Mute = false;
                        d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Max(0f, Math.Min(1f, scalar));
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }
    }
}
