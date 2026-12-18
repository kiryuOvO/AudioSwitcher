using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AudioSwitcher
{
    internal sealed class SwitcherApplicationContext : ApplicationContext
    {
        private readonly HiddenInvokeForm _invokeForm;
        private readonly NotifyIcon _trayIcon;
        private readonly Icon _trayIconHandle;
        private readonly OsdForm _osdForm;
        private readonly LowLevelKeyboardProc _hookCallback;
        private readonly ToolStripMenuItem _switchItem;
        private IntPtr _hookHandle = IntPtr.Zero;
        private bool _muteKeyDown;
        private bool _hotkeyRegistered;
        private bool _settingsOpen;
        private long _lastToggleTick;
        private AudioConfig _config;

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int WM_HOTKEY = 0x0312;
        private const int VK_VOLUME_MUTE = 0xAD;
        private const int HOTKEY_ID_MUTE = 1;

        public SwitcherApplicationContext()
        {
            _invokeForm = new HiddenInvokeForm(OnWindowMessage);
            var handle = _invokeForm.Handle;

            string configMessage;
            _config = AudioConfigStore.LoadOrInitialize(out configMessage);

            _osdForm = new OsdForm();
            _trayIconHandle = CreateSpeakerIcon();

            var menu = new ContextMenuStrip();
            _switchItem = new ToolStripMenuItem("立即切换音频输出", null, (s, e) => PerformToggle());
            _switchItem.Font = new Font(menu.Font, FontStyle.Bold);
            var settingsItem = new ToolStripMenuItem("切换设备设置…", null, (s, e) => BeginInvokeSettings());
            var exitItem = new ToolStripMenuItem("退出", null, (s, e) => ExitThread());
            menu.Items.Add(_switchItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _trayIconHandle,
                Text = BuildTooltip(),
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => PerformToggle();

            _hookCallback = HookCallback;
            _hookHandle = NativeMethods.SetWindowsHookEx(
                WH_KEYBOARD_LL,
                _hookCallback,
                NativeMethods.GetModuleHandle(null),
                0);

            _hotkeyRegistered = NativeMethods.RegisterHotKey(handle, HOTKEY_ID_MUTE, 0, VK_VOLUME_MUTE);

            if (_hookHandle == IntPtr.Zero && !_hotkeyRegistered)
            {
                _osdForm.ShowNotification(new ToggleResult
                {
                    Success = false,
                    Kind = DeviceKind.Error,
                    Subtitle = "初始化失败",
                    Title = "无法监听键盘旋钮事件"
                });
            }

            if (!string.IsNullOrEmpty(configMessage))
            {
                _osdForm.ShowNotification(new ToggleResult
                {
                    Success = false,
                    Kind = DeviceKind.Error,
                    Subtitle = "配置提示",
                    Title = configMessage
                });
            }

            if (_config == null)
            {
                // First run with fewer than two active outputs (or an invalid saved config):
                // nothing can be toggled yet, so open the settings dialog once the message loop runs.
                _invokeForm.BeginInvoke((Action)ShowSettings);
            }
        }

        private string BuildTooltip()
        {
            if (_config == null)
            {
                return "静音键切换音频输出（尚未选择设备，请右击设置）";
            }
            string text = string.Format("静音键切换：{0} ↔ {1}",
                ShortName(_config.Primary), ShortName(_config.Secondary));
            // NotifyIcon.Text is limited to 63 characters on .NET Framework.
            return text.Length <= 63 ? text : text.Substring(0, 60) + "...";
        }

        private static string ShortName(AudioEndpointConfig endpoint)
        {
            if (endpoint == null || string.IsNullOrWhiteSpace(endpoint.Name))
            {
                return "未命名设备";
            }
            string name = DeviceDisplayNames.Shorten(endpoint.Name);
            return name.Length <= 24 ? name : name.Substring(0, 23) + "…";
        }

        private bool OnWindowMessage(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID_MUTE)
            {
                PerformToggle();
                return true;
            }
            return false;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && Marshal.ReadInt32(lParam) == VK_VOLUME_MUTE)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                {
                    if (!_muteKeyDown)
                    {
                        _muteKeyDown = true;
                        _invokeForm.BeginInvoke((Action)PerformToggle);
                    }
                    return (IntPtr)1;
                }
                if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                {
                    _muteKeyDown = false;
                    return (IntPtr)1;
                }
            }
            return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
        }

        private void PerformToggle()
        {
            if (_settingsOpen)
            {
                // A modal settings dialog is open; don't change audio while the user is picking devices.
                return;
            }

            long now = Environment.TickCount;
            if (Math.Abs(now - _lastToggleTick) < 150)
            {
                return;
            }
            _lastToggleTick = now;

            if (_config == null)
            {
                _osdForm.ShowNotification(new ToggleResult
                {
                    Success = false,
                    Kind = DeviceKind.Error,
                    Subtitle = "尚未选择切换设备",
                    Title = "请右键托盘图标打开“切换设备设置”"
                });
                return;
            }

            ToggleResult result = AudioDeviceManager.ToggleTargetDevice(_config);
            _osdForm.ShowNotification(result);
        }

        private void BeginInvokeSettings()
        {
            // Open after the tray context menu has fully closed, so the modal dialog owns focus cleanly.
            _invokeForm.BeginInvoke((Action)ShowSettings);
        }

        private void ShowSettings()
        {
            if (_settingsOpen)
            {
                return;
            }

            _settingsOpen = true;
            try
            {
                using (var form = new SettingsForm(_config))
                {
                    DialogResult result = form.ShowDialog();
                    if (result == DialogResult.OK && form.SelectedConfig != null)
                    {
                        _config = form.SelectedConfig;
                        _trayIcon.Text = BuildTooltip();
                        _osdForm.ShowNotification(new ToggleResult
                        {
                            Success = true,
                            Kind = DeviceKind.Speaker,
                            Subtitle = "切换设备设置已保存",
                            Title = string.Format("{0} ↔ {1}", ShortName(_config.Primary), ShortName(_config.Secondary))
                        });
                    }
                }
            }
            finally
            {
                _settingsOpen = false;
            }
        }

        protected override void ExitThreadCore()
        {
            if (_hotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(_invokeForm.Handle, HOTKEY_ID_MUTE);
                _hotkeyRegistered = false;
            }
            if (_hookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIconHandle.Dispose();
            _osdForm.Dispose();
            _invokeForm.Dispose();
            base.ExitThreadCore();
        }

        private static Icon CreateSpeakerIcon()
        {
            using (var bmp = new Bitmap(32, 32, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var bgBrush = new SolidBrush(Color.FromArgb(37, 137, 230)))
                {
                    g.FillEllipse(bgBrush, 1, 1, 30, 30);
                }

                using (var fgBrush = new SolidBrush(Color.White))
                using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.FillRectangle(fgBrush, 7, 12, 5, 8);
                    g.FillPolygon(fgBrush, new[]
                    {
                        new Point(11, 12),
                        new Point(18, 7),
                        new Point(18, 25),
                        new Point(11, 20)
                    });
                    g.DrawArc(pen, 18, 11, 6, 10, -55, 110);
                    g.DrawArc(pen, 20, 8, 8, 16, -55, 110);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        private delegate bool WndProcFilter(ref Message m);

        private sealed class HiddenInvokeForm : Form
        {
            private readonly WndProcFilter _filter;

            public HiddenInvokeForm(WndProcFilter filter)
            {
                _filter = filter;
                ShowInTaskbar = false;
                FormBorderStyle = FormBorderStyle.None;
                Size = Size.Empty;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (_filter != null && _filter(ref m))
                {
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
