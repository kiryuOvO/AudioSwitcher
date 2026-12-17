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
            if (text.Contains("耳机") || text.Contains("耳麦") || text.Contains("headset")
                || text.Contains("headphone") || text.Contains("earphone") || text.Contains("hyperx"))
            {
                return DeviceKind.Headset;
            }
            if (text.Contains("nvidia") || text.Contains("hdmi") || text.Contains("display")
                || text.Contains("显示器") || text.Contains("monitor") || text.Contains("2481w"))
            {
                return DeviceKind.Monitor;
            }
            return DeviceKind.Speaker;
        }
    }
}
