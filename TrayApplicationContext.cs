using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;

namespace XboxHeadsetTray;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly ToolStripMenuItem _statusMenuItem;
    private readonly System.Windows.Forms.Timer _fallbackTimer;
    private readonly System.Windows.Forms.Timer _eventTimer;
    private readonly Control _dispatcher;
    private readonly HeadsetMonitor _monitor;
    private readonly Icon _checkingIcon;
    private readonly Icon _connectedIcon;
    private readonly Icon _disconnectedIcon;
    private int _refreshQueued;
    private const int RecoveryIntervalMs = 5000;
    private readonly AppSettings _settings;

    private bool? _lastConnectedState;
    private volatile bool _isDisposed;

    public TrayApplicationContext()
    {
        _settings = AppSettings.LoadOrCreate();
        _contextMenu = new ContextMenuStrip();

        _statusMenuItem = new ToolStripMenuItem("Checking Xbox Wireless Headset...")
        {
            Enabled = false
        };

        var checkNowMenuItem = new ToolStripMenuItem("Check now", null, (_, _) => CheckHeadset());
        var listDevicesMenuItem = new ToolStripMenuItem("Show playback devices", null, (_, _) => ShowPlaybackDevices());
        var openSettingsMenuItem = new ToolStripMenuItem("Open settings file", null, (_, _) => OpenSettingsFile());
        var exitMenuItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitThread());

        _contextMenu.Items.Add(_statusMenuItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(checkNowMenuItem);
        _contextMenu.Items.Add(listDevicesMenuItem);
        _contextMenu.Items.Add(openSettingsMenuItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(exitMenuItem);

        _checkingIcon = CreateStatusIcon(Color.Gray);
        _connectedIcon = CreateStatusIcon(Color.LimeGreen);
        _disconnectedIcon = CreateStatusIcon(Color.Firebrick);
        _notifyIcon = new NotifyIcon
        {
            Icon = _checkingIcon,
            Text = "Xbox Headset: Checking...",
            ContextMenuStrip = _contextMenu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => CheckHeadset();

        // Force creation of a UI-thread handle before registering native callbacks.
        _dispatcher = new Control();
        _ = _dispatcher.Handle;
        _eventTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _eventTimer.Tick += (_, _) =>
        {
            _eventTimer.Stop();
            Interlocked.Exchange(ref _refreshQueued, 0);
            CheckHeadset();
        };
        _fallbackTimer = new System.Windows.Forms.Timer { Interval = RecoveryIntervalMs };
        _fallbackTimer.Tick += (_, _) => CheckHeadset();
        _monitor = new HeadsetMonitor(QueueRefresh);
        CheckHeadset();
        _fallbackTimer.Start();
    }

    private void QueueRefresh()
    {
        if (_isDisposed || Interlocked.Exchange(ref _refreshQueued, 1) != 0)
            return;
        try
        {
            _dispatcher.BeginInvoke((Action)(() =>
            {
                if (!_isDisposed) _eventTimer.Start();
            }));
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
        }
    }

    private void CheckHeadset()
    {
        if (_isDisposed)
            return;

        try
        {
            bool connected = _monitor.IsHeadsetConnected(_settings.DeviceNameContains);
            SetStatus(connected);
        }
        catch (Exception ex)
        {
            _monitor.Reset();
            SetUnavailable(ex.Message);
        }
        finally
        {
            int interval = _monitor.NotificationsAvailable
                ? Math.Clamp(_settings.FallbackCheckSeconds, 5, 3600) * 1000
                : RecoveryIntervalMs;
            if (_fallbackTimer.Interval != interval)
                _fallbackTimer.Interval = interval;
        }
    }

    private void SetStatus(bool connected)
    {
        if (_lastConnectedState == connected)
            return;

        _lastConnectedState = connected;
        string status = connected ? "Connected" : "Disconnected";
        string message = $"Xbox Wireless Headset: {status}";
        _statusMenuItem.Text = message;
        _notifyIcon.Text = connected ? "Xbox Headset: Connected" : "Xbox Headset: Disconnected";
        _notifyIcon.Icon = connected ? _connectedIcon : _disconnectedIcon;
    }

    private void SetUnavailable(string reason)
    {
        string message = $"Status unavailable: {reason}";
        if (_lastConnectedState is null && _statusMenuItem.Text == message)
            return;
        _lastConnectedState = null;
        _statusMenuItem.Text = message;
        _notifyIcon.Text = "Xbox Headset: Status unavailable";
        if (_notifyIcon.Icon != _disconnectedIcon)
            _notifyIcon.Icon = _disconnectedIcon;
    }

    private void ShowPlaybackDevices()
    {
        try
        {
            List<PlaybackDeviceInfo> devices = _monitor.GetPlaybackDevices();
            var text = new StringBuilder();
            text.AppendLine($"Name filter: {_settings.DeviceNameContains}");
            text.AppendLine($"Settings: {AppSettings.SettingsPath}");
            text.AppendLine();

            if (devices.Count == 0)
            {
                text.AppendLine("Windows returned no playback endpoints.");
            }
            else
            {
                foreach (PlaybackDeviceInfo device in devices)
                    text.AppendLine($"[{device.State}] {device.Name}");
            }

            text.AppendLine();
            text.Append("If headset name differs, edit DeviceNameContains in settings.json, then restart this app.");
            MessageBox.Show(text.ToString(), "Windows playback devices", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not enumerate playback devices.\n\n{ex.Message}",
                "Xbox Headset Tray", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void OpenSettingsFile()
    {
        try
        {
            if (!File.Exists(AppSettings.SettingsPath))
                AppSettings.Save(new AppSettings());

            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{AppSettings.SettingsPath}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open settings file.\n\n{ex.Message}",
                "Xbox Headset Tray", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static Icon CreateStatusIcon(Color color)
    {
        using var bitmap = new Bitmap(32, 32);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var shadowBrush = new SolidBrush(Color.FromArgb(45, Color.Black));
            graphics.FillEllipse(shadowBrush, 3, 4, 27, 27);

            using var fillBrush = new SolidBrush(color);
            graphics.FillEllipse(fillBrush, 2, 2, 27, 27);

            using var outlinePen = new Pen(Color.White, 2.2f);
            graphics.DrawEllipse(outlinePen, 3, 3, 25, 25);
        }

        IntPtr iconHandle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(iconHandle).Clone();
        }
        finally
        {
            DestroyIcon(iconHandle);
        }
    }

    private void Cleanup()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            _fallbackTimer.Stop();
            _eventTimer.Stop();
            _monitor.Dispose();
            _fallbackTimer.Dispose();
            _eventTimer.Dispose();
            _dispatcher.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _contextMenu.Dispose();
            _checkingIcon.Dispose();
            _connectedIcon.Dispose();
            _disconnectedIcon.Dispose();
        }

    }

    protected override void ExitThreadCore()
    {
        Cleanup();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Cleanup();
        base.Dispose(disposing);
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
