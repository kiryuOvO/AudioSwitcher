using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AudioSwitcher
{
    internal sealed class EndpointChoice
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsActive { get; set; }
        public bool HasDuplicateName { get; set; }

        public override string ToString()
        {
            string label = DeviceDisplayNames.Shorten(Name);
            if (HasDuplicateName)
            {
                // Only show the short ID when another listed output has the same friendly name.
                string shortId = Id != null && Id.Length > 7 ? Id.Substring(Id.Length - 7).TrimEnd('}') : Id;
                label += " [" + shortId + "]";
            }
            return IsActive ? label : label + "  (未连接)";
        }
    }

    /// <summary>
    /// Small modal dialog for picking the two outputs the mute key cycles between.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private readonly ComboBox _primaryBox;
        private readonly ComboBox _secondaryBox;
        private readonly Label _statusLabel;

        public AudioConfig SelectedConfig { get; private set; }

        public SettingsForm(AudioConfig current)
        {
            // current may be null on first run (fewer than two outputs): the boxes then
            // pre-select the first two active outputs so the user can save immediately.
            if (current == null)
            {
                current = new AudioConfig
                {
                    Primary = new AudioEndpointConfig(),
                    Secondary = new AudioEndpointConfig()
                };
            }

            Text = "切换设备设置";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.White;
            ClientSize = new Size(520, 300);

            var heading = new Label
            {
                Text = "选择静音键要在哪两个音频输出之间切换",
                Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(20, 18)
            };
            Controls.Add(heading);

            var hint = new Label
            {
                Text = "按静音键：当前是设备 A 就切到 B，其他情况切到 A。\r\n设备按系统稳定的端点 ID 识别，重命名后仍然有效。",
                AutoSize = true,
                ForeColor = Color.FromArgb(90, 96, 110),
                Location = new Point(21, 54)
            };
            Controls.Add(hint);

            List<EndpointChoice> choices = BuildChoices(current);
            int activeCount = choices.FindAll(c => c.IsActive).Count;

            _primaryBox = CreateDeviceBox(choices, current.Primary, activeCount >= 1 ? 0 : -1);
            _secondaryBox = CreateDeviceBox(choices, current.Secondary, activeCount >= 2 ? 1 : -1);

            Controls.Add(CreateLabel("设备 A", 22, 115));
            _primaryBox.Location = new Point(86, 111);
            Controls.Add(_primaryBox);

            Controls.Add(CreateLabel("设备 B", 22, 153));
            _secondaryBox.Location = new Point(86, 149);
            Controls.Add(_secondaryBox);

            _statusLabel = new Label
            {
                AutoSize = false,
                Location = new Point(22, 188),
                Size = new Size(476, 24),
                ForeColor = Color.FromArgb(90, 96, 110)
            };
            _statusLabel.Text = string.Format("检测到 {0} 个活动输出设备；配置保存在 %APPDATA%\\AudioSwitcher\\config.json", choices.FindAll(c => c.IsActive).Count);
            Controls.Add(_statusLabel);

            var saveButton = new Button
            {
                Text = "保存",
                Size = new Size(88, 30),
                Location = new Point(400, 250)
            };
            saveButton.Click += OnSaveClick;
            Controls.Add(saveButton);

            var cancelButton = new Button
            {
                Text = "取消",
                Size = new Size(88, 30),
                Location = new Point(304, 250),
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(cancelButton);

            AcceptButton = saveButton;
            CancelButton = cancelButton;
        }

        private static Label CreateLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Location = new Point(x, y + 4)
            };
        }

        private ComboBox CreateDeviceBox(List<EndpointChoice> choices, AudioEndpointConfig selected, int fallbackIndex)
        {
            var box = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 404,
                Height = 28
            };
            foreach (EndpointChoice choice in choices)
            {
                box.Items.Add(choice);
            }

            int selectedIndex = -1;
            if (selected != null && !string.IsNullOrWhiteSpace(selected.Id))
            {
                selectedIndex = choices.FindIndex(c => string.Equals(c.Id, selected.Id, StringComparison.OrdinalIgnoreCase));
            }
            if (selectedIndex >= 0)
            {
                box.SelectedIndex = selectedIndex;
            }
            else if (fallbackIndex >= 0 && fallbackIndex < choices.Count)
            {
                // No saved pair yet: pre-select two different active outputs so "保存" works immediately.
                box.SelectedIndex = fallbackIndex;
            }
            else if (box.Items.Count > 0)
            {
                box.SelectedIndex = 0;
            }
            return box;
        }

        private static List<EndpointChoice> BuildChoices(AudioConfig current)
        {
            var choices = new List<EndpointChoice>();
            try
            {
                foreach (ActiveAudioDevice device in AudioDeviceManager.EnumActiveRenderDevices())
                {
                    choices.Add(new EndpointChoice { Id = device.Id, Name = device.Name, IsActive = true });
                }
            }
            catch
            {
                // Leave only the saved devices; the user can still keep their current settings.
            }

            AddSavedChoice(choices, current.Primary);
            AddSavedChoice(choices, current.Secondary);

            var nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (EndpointChoice choice in choices)
            {
                string key = (choice.Name ?? "").Trim();
                int count;
                nameCounts.TryGetValue(key, out count);
                nameCounts[key] = count + 1;
            }
            foreach (EndpointChoice choice in choices)
            {
                int count;
                choice.HasDuplicateName = nameCounts.TryGetValue((choice.Name ?? "").Trim(), out count) && count > 1;
            }
            return choices;
        }

        private static void AddSavedChoice(List<EndpointChoice> choices, AudioEndpointConfig saved)
        {
            if (saved == null || string.IsNullOrWhiteSpace(saved.Id))
            {
                return;
            }
            if (choices.Exists(c => string.Equals(c.Id, saved.Id, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            choices.Add(new EndpointChoice { Id = saved.Id, Name = saved.Name, IsActive = false });
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            var primary = _primaryBox.SelectedItem as EndpointChoice;
            var secondary = _secondaryBox.SelectedItem as EndpointChoice;
            if (primary == null || secondary == null)
            {
                MessageBox.Show(this, "请为设备 A 和设备 B 各选择一个输出。", "切换设备设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (string.Equals(primary.Id, secondary.Id, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "设备 A 和设备 B 不能是同一个设备。", "切换设备设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            AudioConfig updated = new AudioConfig
            {
                Primary = new AudioEndpointConfig { Id = primary.Id, Name = primary.Name },
                Secondary = new AudioEndpointConfig { Id = secondary.Id, Name = secondary.Name }
            };

            string error;
            if (!AudioConfigStore.Validate(updated, out error))
            {
                MessageBox.Show(this, error, "切换设备设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                AudioConfigStore.SaveDefaultFile(updated);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法保存设置：\r\n" + ex.Message, "切换设备设置", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            SelectedConfig = updated;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
