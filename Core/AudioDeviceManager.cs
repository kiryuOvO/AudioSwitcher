using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AudioSwitcher
{
    internal sealed class ActiveAudioDevice
    {
        public string Id { get; set; }
        public string Name { get; set; }
    }

    internal static class AudioDeviceManager
    {
        public static ToggleResult ToggleTargetDevice(AudioConfig config)
        {
            try
            {
                string error;
                if (!AudioConfigStore.Validate(config, out error))
                {
                    return ErrorResult("设备配置无效", error);
                }

                string currentId = GetDefaultRenderDeviceId();
                List<ActiveAudioDevice> active = EnumActiveRenderDevices();

                bool currentIsPrimary = string.Equals(currentId, config.Primary.Id, StringComparison.OrdinalIgnoreCase);
                AudioEndpointConfig nextSpec = currentIsPrimary ? config.Secondary : config.Primary;
                ActiveAudioDevice nextDev = FindEndpointById(active, nextSpec.Id);
                string nextLabel = nextDev != null && !string.IsNullOrWhiteSpace(nextDev.Name)
                    ? nextDev.Name
                    : DisplayName(nextSpec);
                string nextDisplayName = DeviceDisplayNames.Shorten(nextLabel);

                if (nextDev == null)
                {
                    return ErrorResult("未检测到输出设备", nextDisplayName);
                }

                if (SetDefaultAudioDevice(nextDev.Id))
                {
                    return new ToggleResult
                    {
                        Success = true,
                        Kind = DeviceKinds.FromName(nextLabel),
                        Subtitle = "音频输出已切换",
                        Title = nextDisplayName
                    };
                }

                return ErrorResult("切换设备失败", nextDisplayName);
            }
            catch (Exception ex)
            {
                return ErrorResult("切换异常", ex.Message);
            }
        }

        /// <summary>
        /// Builds the first-run configuration from whatever outputs are active right now.
        /// No specific device ID is hard-coded: prefer the sound-card output (Realtek first)
        /// as Primary and a headset as Secondary, then fill any missing slot from the
        /// remaining outputs in system order. Returns null when fewer than two active
        /// outputs exist.
        /// </summary>
        public static AudioConfig CreateDefaultConfig()
        {
            return CreateDefaultConfig(EnumActiveRenderDevices());
        }

        internal static AudioConfig CreateDefaultConfig(List<ActiveAudioDevice> active)
        {
            if (active == null || active.Count < 2)
            {
                return null;
            }

            var chosen = new List<ActiveAudioDevice>();

            // 1. Sound-card output: prefer a Realtek analog/digital output, then any generic
            //    speakers output (but not a monitor / HDMI output).
            ActiveAudioDevice soundCard = FindFirst(active, chosen, delegate(ActiveAudioDevice dev)
            {
                return DeviceKinds.IsSoundCard(dev.Name) && DeviceKinds.MentionsRealtek(dev.Name);
            });
            if (soundCard == null)
            {
                soundCard = FindFirst(active, chosen, delegate(ActiveAudioDevice dev)
                {
                    return DeviceKinds.IsSoundCard(dev.Name);
                });
            }
            if (soundCard != null)
            {
                chosen.Add(soundCard);
            }

            // 2. Headset.
            ActiveAudioDevice headset = FindFirst(active, chosen, delegate(ActiveAudioDevice dev)
            {
                return DeviceKinds.IsHeadset(dev.Name);
            });
            if (headset != null)
            {
                chosen.Add(headset);
            }

            // 3. Fill any missing slot from the remaining outputs in system order.
            foreach (ActiveAudioDevice dev in active)
            {
                if (chosen.Count >= 2)
                {
                    break;
                }
                if (!ContainsDeviceId(chosen, dev.Id))
                {
                    chosen.Add(dev);
                }
            }

            if (chosen.Count < 2)
            {
                return null;
            }

            return new AudioConfig
            {
                Primary = ToEndpoint(chosen[0]),
                Secondary = ToEndpoint(chosen[1])
            };
        }

        private static ActiveAudioDevice FindFirst(List<ActiveAudioDevice> active, List<ActiveAudioDevice> chosen,
            Func<ActiveAudioDevice, bool> predicate)
        {
            foreach (ActiveAudioDevice dev in active)
            {
                if (predicate(dev) && (chosen == null || !ContainsDeviceId(chosen, dev.Id)))
                {
                    return dev;
                }
            }
            return null;
        }

        private static bool ContainsDeviceId(List<ActiveAudioDevice> chosen, string id)
        {
            foreach (ActiveAudioDevice item in chosen)
            {
                if (string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static AudioEndpointConfig ToEndpoint(ActiveAudioDevice device)
        {
            return new AudioEndpointConfig
            {
                Id = device.Id,
                Name = string.IsNullOrWhiteSpace(device.Name) ? "未知音频设备" : device.Name
            };
        }

        public static int RunSelfTest()
        {
            string origId = GetDefaultRenderDeviceId();
            string error;
            AudioConfig config = AudioConfigStore.LoadOrInitialize(out error);
            ToggleResult res1 = ToggleTargetDevice(config);
            string after1 = GetDefaultRenderDeviceId();
            bool restored = SetDefaultAudioDevice(origId);
            string after2 = GetDefaultRenderDeviceId();
            Console.WriteLine("ORIG=" + origId + " AFTER1=" + after1 + " RESTORED=" + after2);
            return (res1.Success && restored && string.Equals(origId, after2, StringComparison.OrdinalIgnoreCase)) ? 0 : 1;
        }

        private static ActiveAudioDevice FindEndpointById(List<ActiveAudioDevice> active, string id)
        {
            foreach (ActiveAudioDevice dev in active)
            {
                if (string.Equals(dev.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return dev;
                }
            }
            return null;
        }

        private static string DisplayName(AudioEndpointConfig endpoint)
        {
            return string.IsNullOrWhiteSpace(endpoint.Name) ? "未知音频设备" : endpoint.Name;
        }

        private static ToggleResult ErrorResult(string subtitle, string title)
        {
            return new ToggleResult
            {
                Success = false,
                Kind = DeviceKind.Error,
                Subtitle = subtitle,
                Title = title ?? ""
            };
        }

        public static string GetDefaultRenderDeviceId()
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice device = null;
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(0, 0, out device) != 0 || device == null)
                {
                    return "";
                }
                string id;
                device.GetId(out id);
                return id ?? "";
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(enumerator);
            }
        }

        public static List<ActiveAudioDevice> EnumActiveRenderDevices()
        {
            var list = new List<ActiveAudioDevice>();
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDeviceCollection collection = null;
            try
            {
                if (enumerator.EnumAudioEndpoints(0, 1, out collection) != 0 || collection == null)
                {
                    return list;
                }

                uint count;
                collection.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    try
                    {
                        if (collection.Item(i, out device) == 0 && device != null)
                        {
                            string id;
                            device.GetId(out id);
                            string name = GetDeviceFriendlyName(device);
                            if (!string.IsNullOrEmpty(id))
                            {
                                list.Add(new ActiveAudioDevice { Id = id, Name = name });
                            }
                        }
                    }
                    finally
                    {
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            finally
            {
                if (collection != null) Marshal.ReleaseComObject(collection);
                Marshal.ReleaseComObject(enumerator);
            }
            return list;
        }

        private static string GetDeviceFriendlyName(IMMDevice device)
        {
            IPropertyStore store = null;
            try
            {
                if (device.OpenPropertyStore(0, out store) != 0 || store == null)
                {
                    return "";
                }
                var key = new PROPERTYKEY
                {
                    fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
                    pid = 14
                };
                PROPVARIANT pv;
                if (store.GetValue(ref key, out pv) == 0)
                {
                    try
                    {
                        if (pv.vt == 31 && pv.pwszVal != IntPtr.Zero)
                        {
                            return Marshal.PtrToStringUni(pv.pwszVal) ?? "";
                        }
                    }
                    finally
                    {
                        NativeMethods.PropVariantClear(ref pv);
                    }
                }
                return "";
            }
            finally
            {
                if (store != null) Marshal.ReleaseComObject(store);
            }
        }

        private static bool SetDefaultAudioDevice(string deviceId)
        {
            var policy = (IPolicyConfig)new PolicyConfigClientComObject();
            try
            {
                return policy.SetDefaultEndpoint(deviceId, 0) == 0
                    && policy.SetDefaultEndpoint(deviceId, 1) == 0
                    && policy.SetDefaultEndpoint(deviceId, 2) == 0;
            }
            finally
            {
                Marshal.ReleaseComObject(policy);
            }
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint pcDevices);
            [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, out IntPtr ppInterface);
            [PreserveSig] int OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            [PreserveSig] int GetState(out uint pdwState);
        }

        [ComImport]
        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint cProps);
            [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT propvar);
            [PreserveSig] int Commit();
        }

        [ComImport]
        [Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        private class PolicyConfigClientComObject { }

        [ComImport]
        [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr ppFormat);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr ppFormat);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr MixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr key, IntPtr pv);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr key, IntPtr pv);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bVisible);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PROPVARIANT
        {
            public ushort vt;
            public ushort wReserved1;
            public ushort wReserved2;
            public ushort wReserved3;
            public IntPtr pwszVal;
            public IntPtr extra;
        }
    }
}
