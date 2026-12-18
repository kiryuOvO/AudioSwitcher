using System;

namespace AudioSwitcher
{
    internal enum DeviceKind
    {
        Monitor,
        Headset,
        Speaker,
        Error
    }

    internal static class DeviceKinds
    {
        /// <summary>Best-effort icon choice from a device's friendly name; purely cosmetic.</summary>
        public static DeviceKind FromName(string name)
        {
            string text = (name ?? "").ToLowerInvariant();
            if (IsHeadset(text))
            {
                return DeviceKind.Headset;
            }
            if (IsMonitorLike(text))
            {
                return DeviceKind.Monitor;
            }
            return DeviceKind.Speaker;
        }

        /// <summary>True for names that look like headphones / a headset.</summary>
        public static bool IsHeadset(string name)
        {
            string text = (name ?? "").ToLowerInvariant();
            return text.Contains("耳机") || text.Contains("耳麦") || text.Contains("headset")
                || text.Contains("headphone") || text.Contains("earphone")
                || text.Contains("airpods") || text.Contains("buds");
        }

        /// <summary>True for names that look like a monitor / TV audio output (HDMI, DisplayPort, NVIDIA, AMD).</summary>
        public static bool IsMonitorLike(string name)
        {
            string text = (name ?? "").ToLowerInvariant();
            return text.Contains("显示器") || text.Contains("monitor") || text.Contains("hdmi")
                || text.Contains("display") || text.Contains("nvidia") || text.Contains("amd")
                || text.Contains("displayport");
        }

        /// <summary>
        /// True for motherboard / sound-card style analog outputs such as "Speakers (Realtek(R) Audio)"
        /// or "扬声器 (Realtek High Definition Audio)". Excludes monitor / HDMI outputs.
        /// </summary>
        public static bool IsSoundCard(string name)
        {
            string text = (name ?? "").ToLowerInvariant();
            if (IsMonitorLike(text) || IsHeadset(text))
            {
                return false;
            }
            if (text.Contains("realtek"))
            {
                // Vendor name alone is a strong signal of the motherboard sound card.
                return true;
            }
            return text.Contains("扬声器") || text.Contains("speakers")
                || text.Contains("数字输出") || text.Contains("digital output")
                || text.Contains("数字音频") || text.Contains("digital audio")
                || text.Contains("线路输出") || text.Contains("line out");
        }

        /// <summary>True when the friendly name mentions a Realtek sound card.</summary>
        public static bool MentionsRealtek(string name)
        {
            return (name ?? "").IndexOf("realtek", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
