using System;
using System.Collections.Generic;

namespace AudioSwitcher
{
    /// <summary>
    /// Turns verbose Windows endpoint names such as
    /// "耳机 (HyperX Cloud Stinger Core Wireless DTS)" into concise UI labels such as
    /// "HyperX 无线耳机". The complete name is still kept in the config file and used for
    /// device matching; this helper only affects what is drawn in the UI.
    /// </summary>
    internal static class DeviceDisplayNames
    {
        private const int MaxLength = 24;

        private static readonly Dictionary<string, string> TypeNames =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "耳机", "耳机" },
                { "耳麦", "耳麦" },
                { "头戴式耳机", "耳机" },
                { "扬声器", "扬声器" },
                { "数字输出", "数字输出" },
                { "数字音频", "数字音频" },
                { "显示器", "显示器" },
                { "线路输出", "线路输出" },
                { "Headphones", "耳机" },
                { "Headset", "耳机" },
                { "Speakers", "扬声器" },
                { "Digital Output", "数字输出" },
                { "Digital Audio", "数字音频" },
                { "HDMI Output", "HDMI 输出" },
                { "Line Out", "线路输出" },
                { "High Definition Audio", "高清音频" }
            };

        private static readonly string[] TypeSuffixes =
        {
            "High Definition Audio", "Digital Output", "Digital Audio", "HDMI Output",
            "Audio Output", "Headphones", "Headset", "Speakers", "Line Out"
        };

        private static readonly HashSet<string> NonBrandTokens =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "USB", "Audio", "High", "Definition", "Digital", "Stereo", "Internal",
                "Default", "Device", "Wireless", "Bluetooth", "Front", "Rear", "Side",
                "Main", "Output", "Input", "Streaming", "Speakers", "Headphones",
                "Headset", "Sound", "Technology", "AC97", "Realtek(R)", "Controller"
            };

        public static string Shorten(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return "未知音频设备";
            }

            string input = fullName.Trim();
            string baseName;
            string qualifier;
            Split(input, out baseName, out qualifier);

            // Nested names like "Digital Audio (S/PDIF) (Realtek(R) Audio)": peel the second
            // parenthetical so the type keyword and the S/PDIF detail are both preserved.
            string detail = "";
            if (baseName.EndsWith(")", StringComparison.Ordinal) || baseName.EndsWith("）", StringComparison.Ordinal))
            {
                string core;
                string inner;
                Split(baseName, out core, out inner);
                if (inner.Length > 0)
                {
                    baseName = core;
                    detail = inner;
                }
            }

            string typeLabel;
            if (TryGetGenericType(baseName, out typeLabel))
            {
                string brand = ExtractBrand(qualifier);
                string suffix = detail.Length > 0 ? " (" + detail + ")" : "";
                if (brand.Length == 0)
                {
                    return Fit(typeLabel + suffix);
                }

                bool wireless = IsWireless(qualifier)
                    && (string.Equals(typeLabel, "耳机", StringComparison.Ordinal) || string.Equals(typeLabel, "耳麦", StringComparison.Ordinal));
                return Fit(brand + " " + (wireless ? "无线" : "") + typeLabel + suffix);
            }

            string prefix;
            string suffixLabel;
            if (TrySplitTypeSuffix(baseName, out prefix, out suffixLabel))
            {
                return Fit(prefix + " " + suffixLabel);
            }

            string vendor = ExtractBrand(qualifier);
            if (vendor.Length > 0 && !string.Equals(baseName, vendor, StringComparison.OrdinalIgnoreCase))
            {
                if (DeviceKinds.FromName(input) == DeviceKind.Monitor)
                {
                    string withVendor = baseName + " · " + vendor + " 显示器";
                    if (withVendor.Length <= MaxLength)
                    {
                        return withVendor;
                    }
                    // A long monitor model reads best as "<model> 显示器" rather than a cut-off suffix.
                    return Fit(baseName + " 显示器");
                }
                if (baseName.Length <= 16)
                {
                    return Fit(baseName + " · " + vendor);
                }
            }

            return Fit(baseName);
        }

        private static void Split(string value, out string baseName, out string qualifier)
        {
            baseName = value;
            qualifier = "";
            if (!value.EndsWith(")", StringComparison.Ordinal) && !value.EndsWith("）", StringComparison.Ordinal))
            {
                return;
            }

            // Match the opening bracket that balances the final closing one, so nested
            // parentheses such as "(S/PDIF) (Realtek(R) Audio)" are handled correctly.
            int depth = 0;
            int open = -1;
            for (int i = value.Length - 1; i >= 0; i--)
            {
                char ch = value[i];
                if (ch == ')' || ch == '）')
                {
                    depth++;
                }
                else if (ch == '(' || ch == '（')
                {
                    depth--;
                    if (depth == 0)
                    {
                        open = i;
                        break;
                    }
                }
            }
            if (open <= 0)
            {
                return;
            }

            baseName = value.Substring(0, open).Trim();
            int qualifierStart = open + 1;
            int qualifierLength = value.Length - qualifierStart - 1;
            if (qualifierLength > 0)
            {
                qualifier = value.Substring(qualifierStart, qualifierLength).Trim();
            }
        }

        private static bool TryGetGenericType(string baseName, out string label)
        {
            return TypeNames.TryGetValue(baseName.Trim(), out label);
        }

        private static bool TrySplitTypeSuffix(string baseName, out string prefix, out string label)
        {
            foreach (string suffix in TypeSuffixes)
            {
                if (baseName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    prefix = baseName.Substring(0, baseName.Length - suffix.Length).Trim(' ', '-', '–', '—');
                    if (prefix.Length > 0)
                    {
                        label = TypeNames[suffix];
                        return true;
                    }
                }
            }
            prefix = null;
            label = null;
            return false;
        }

        private static string ExtractBrand(string qualifier)
        {
            if (string.IsNullOrWhiteSpace(qualifier))
            {
                return "";
            }

            // "Realtek(R) Audio" / "Intel(R) Smart Sound ..." -> brand is the part before the first parenthesis.
            string cleaned = qualifier;
            int paren = cleaned.IndexOfAny(new[] { '(', '（' });
            if (paren > 0)
            {
                cleaned = cleaned.Substring(0, paren);
            }

            char[] separators = { ' ', '\t', '-', '_' };
            foreach (string raw in cleaned.Split(separators, StringSplitOptions.RemoveEmptyEntries))
            {
                string token = raw.Trim('.', ',', ':', ';');
                if (token.Length == 0 || NonBrandTokens.Contains(token))
                {
                    continue;
                }
                return token.Length > 12 ? token.Substring(0, 12) : token;
            }
            return "";
        }

        private static bool IsWireless(string qualifier)
        {
            if (string.IsNullOrEmpty(qualifier))
            {
                return false;
            }
            return qualifier.IndexOf("wireless", StringComparison.OrdinalIgnoreCase) >= 0
                || qualifier.IndexOf("无线", StringComparison.Ordinal) >= 0;
        }

        private static string Fit(string value)
        {
            value = (value ?? "").Trim();
            if (value.Length <= MaxLength)
            {
                return value;
            }
            return value.Substring(0, MaxLength - 1).TrimEnd(' ', '·') + "…";
        }
    }
}
