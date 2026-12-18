using System;
using System.Threading;
using System.Windows.Forms;

namespace AudioSwitcher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            EnablePerMonitorDpi();

            if (args.Length > 0 && string.Equals(args[0], "--test-switch", StringComparison.OrdinalIgnoreCase))
            {
                return AudioDeviceManager.RunSelfTest();
            }

            bool createdNew;
            if (args.Length > 0 && string.Equals(args[0], "--test-config", StringComparison.OrdinalIgnoreCase))
            {
                return RunConfigSelfTest(args.Length > 1 ? args[1] : null);
            }

            using (var mutex = new Mutex(true, "Local\\AudioSwitcher_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new SwitcherApplicationContext());
                return 0;
            }
        }

        private static void EnablePerMonitorDpi()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4 (Win10 1703+)
                if (!NativeMethods.SetProcessDpiAwarenessContext((IntPtr)(-4)))
                {
                    NativeMethods.SetProcessDPIAware();
                }
            }
            catch
            {
                try { NativeMethods.SetProcessDPIAware(); } catch { }
            }
        }

        /// <summary>
        /// Read-only self test: lists active render devices and validates the saved config, or
        /// round-trips a config through a temporary directory when a path is supplied.
        /// Never changes the default audio output.
        /// </summary>
        private static int RunConfigSelfTest(string directory)
        {
            try
            {
                if (string.IsNullOrEmpty(directory))
                {
                    string error;
                    AudioConfig config = AudioConfigStore.LoadFromFile(AudioConfigStore.ConfigFile, out error);
                    if (config == null)
                    {
                        config = AudioDeviceManager.CreateDefaultConfig();
                        Console.WriteLine("CONFIG=not saved yet; resolved default pair without writing");
                    }
                    else
                    {
                        Console.WriteLine("CONFIG=" + AudioConfigStore.ConfigFile);
                    }
                    if (config == null)
                    {
                        Console.WriteLine("NO_DEFAULT_PAIR: fewer than two active output devices");
                    }
                    foreach (ActiveAudioDevice device in AudioDeviceManager.EnumActiveRenderDevices())
                    {
                        Console.WriteLine(string.Format("DEVICE|{0}|{1}|A={2}|B={3}",
                            device.Id, device.Name,
                            config != null && string.Equals(device.Id, config.Primary.Id, StringComparison.OrdinalIgnoreCase),
                            config != null && string.Equals(device.Id, config.Secondary.Id, StringComparison.OrdinalIgnoreCase)));
                    }
                    Console.WriteLine("DEFAULT=" + AudioDeviceManager.GetDefaultRenderDeviceId());
                    if (config != null)
                    {
                        Console.WriteLine("PRIMARY=" + config.Primary.Id + "|" + config.Primary.Name);
                        Console.WriteLine("SECONDARY=" + config.Secondary.Id + "|" + config.Secondary.Name);
                    }
                    return 0;
                }

                string testFile = System.IO.Path.Combine(directory, "config-test.json");
                AudioConfig sample = AudioConfigStore.CreateSampleConfig();
                AudioConfigStore.SaveToFile(testFile, sample);
                string err;
                AudioConfig loaded = AudioConfigStore.LoadFromFile(testFile, out err);
                if (loaded == null)
                {
                    Console.WriteLine("ROUNDTRIP FAILED: " + err);
                    return 1;
                }
                bool same = string.Equals(sample.Primary.Id, loaded.Primary.Id) && string.Equals(sample.Secondary.Id, loaded.Secondary.Id)
                    && string.Equals(sample.Primary.Name, loaded.Primary.Name) && string.Equals(sample.Secondary.Name, loaded.Secondary.Name);
                Console.WriteLine("ROUNDTRIP=" + same + " bytes=" + new System.IO.FileInfo(testFile).Length);

                AudioConfig duplicate = new AudioConfig
                {
                    Primary = new AudioEndpointConfig { Id = sample.Primary.Id, Name = "x" },
                    Secondary = new AudioEndpointConfig { Id = sample.Primary.Id, Name = "y" }
                };
                bool duplicateRejected;
                try
                {
                    AudioConfigStore.SaveToFile(System.IO.Path.Combine(directory, "should-not-exist.json"), duplicate);
                    duplicateRejected = false;
                }
                catch (ArgumentException)
                {
                    duplicateRejected = true;
                }
                Console.WriteLine("DUPLICATE_REJECTED=" + duplicateRejected);
                return same && duplicateRejected ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("SELFTEST ERROR: " + ex);
                return 1;
            }
        }
    }
}
