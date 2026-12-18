using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AudioSwitcher
{
    /// <summary>
    /// Reads and writes the user's device pair. No registry or installation directory
    /// state is used; a missing config file simply means "pick a default pair from the
    /// outputs that are active right now".
    /// </summary>
    internal static class AudioConfigStore
    {
        public static string ConfigDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "AudioSwitcher");
            }
        }

        public static string ConfigFile
        {
            get { return Path.Combine(ConfigDirectory, "config.json"); }
        }

        /// <summary>A synthetic pair for tests; it is not tied to any real audio endpoint.</summary>
        public static AudioConfig CreateSampleConfig()
        {
            return new AudioConfig
            {
                Primary = new AudioEndpointConfig { Id = "{sample-output-a}", Name = "Sample Output A" },
                Secondary = new AudioEndpointConfig { Id = "{sample-output-b}", Name = "Sample Output B" }
            };
        }

        public static AudioConfig LoadDefaultFile()
        {
            return LoadFromFile(ConfigFile);
        }

        public static void SaveDefaultFile(AudioConfig config)
        {
            SaveToFile(ConfigFile, config);
        }

        /// <summary>
        /// Loads the saved pair. On first start, picks a default pair from the outputs
        /// currently present (no device ID or model is hard-coded) and saves it. If the
        /// file exists but is unreadable or invalid, it is left untouched and null is
        /// returned with a message, so the app does not silently overwrite it.
        /// Returns null when fewer than two active outputs are available.
        /// </summary>
        public static AudioConfig LoadOrInitialize(out string message)
        {
            message = null;
            string error;
            AudioConfig loaded = LoadFromFile(ConfigFile, out error);
            if (loaded != null)
            {
                return loaded;
            }
            if (error != null)
            {
                message = error;
            }

            AudioConfig config;
            try
            {
                config = AudioDeviceManager.CreateDefaultConfig();
            }
            catch (Exception ex)
            {
                message = "无法读取音频设备：" + ex.Message;
                return null;
            }

            if (config == null)
            {
                if (message == null)
                {
                    message = "至少需要两个活动的音频输出设备，请在设置中选择";
                }
                return null;
            }

            if (error == null)
            {
                try
                {
                    SaveDefaultFile(config);
                }
                catch (Exception ex)
                {
                    message = "无法保存初始配置：" + ex.Message;
                }
            }
            return config;
        }

        /// <summary>Returns null when the file is absent, unreadable or invalid.</summary>
        public static AudioConfig LoadFromFile(string path)
        {
            string error;
            return LoadFromFile(path, out error);
        }

        public static AudioConfig LoadFromFile(string path, out string error)
        {
            error = null;
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                string json = File.ReadAllText(path, Encoding.UTF8);
                var config = new JavaScriptSerializer().Deserialize<AudioConfig>(json);
                if (!Validate(config, out error))
                {
                    return null;
                }
                return config;
            }
            catch (Exception ex)
            {
                error = "无法读取配置文件：" + ex.Message;
                return null;
            }
        }

        public static bool Validate(AudioConfig config, out string error)
        {
            error = null;
            if (config == null || config.Primary == null || config.Secondary == null)
            {
                error = "配置文件缺少设备信息";
                return false;
            }
            if (string.IsNullOrWhiteSpace(config.Primary.Id) || string.IsNullOrWhiteSpace(config.Secondary.Id))
            {
                error = "配置文件缺少设备标识";
                return false;
            }
            if (string.Equals(config.Primary.Id, config.Secondary.Id, StringComparison.OrdinalIgnoreCase))
            {
                error = "配置文件中的两个设备相同";
                return false;
            }
            return true;
        }

        public static void SaveToFile(string path, AudioConfig config)
        {
            string error;
            if (!Validate(config, out error))
            {
                throw new ArgumentException(error);
            }

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = new JavaScriptSerializer().Serialize(config);
            string tempPath = path + ".tmp";
            try
            {
                File.WriteAllText(tempPath, json, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { }
                }
            }
        }
    }
}
