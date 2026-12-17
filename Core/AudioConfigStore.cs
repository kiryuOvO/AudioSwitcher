using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AudioSwitcher
{
    /// <summary>
    /// Reads and writes the user's device pair. No registry or installation directory
    /// state is used; a missing config file simply means "use the initial pair".
    /// </summary>
    internal static class AudioConfigStore
    {
        private const string LegacyPrimaryId = "{0.0.0.00000000}.{03a2c771-4f46-41da-8624-4f78bcd4a513}";
        private const string LegacySecondaryId = "{0.0.0.00000000}.{4fe88549-4ddb-4eed-851f-c158ec2a6154}";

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

        /// <summary>The original hard-coded NVIDIA / HyperX pair, used for a smooth upgrade.</summary>
        public static AudioConfig CreateLegacyDefault()
        {
            return new AudioConfig
            {
                Primary = new AudioEndpointConfig { Id = LegacyPrimaryId, Name = "2481W · NVIDIA 显示器" },
                Secondary = new AudioEndpointConfig { Id = LegacySecondaryId, Name = "HyperX 无线耳机" }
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
        /// Loads the saved pair, or on first start migrates the original hard-coded
        /// NVIDIA / HyperX pair to real endpoint IDs and writes it. If the file is
        /// present but unreadable it is left untouched and the legacy pair is used.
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
                config = AudioDeviceManager.ResolveLegacyDefault();
            }
            catch (Exception ex)
            {
                return CreateLegacyDefaultWithMessage("无法读取音频设备：" + ex.Message, out message);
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

        private static AudioConfig CreateLegacyDefaultWithMessage(string text, out string message)
        {
            message = text;
            return CreateLegacyDefault();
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
