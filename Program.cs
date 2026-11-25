using Microsoft.Win32;
using System.Security;

namespace XboxHeadsetTray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Keep one tray monitor per Windows session.
        using var instance = new Mutex(false, @"Local\XboxHeadsetTray.SingleInstance", out bool firstInstance);
        if (!firstInstance) return;

        EnableStartup();
        ApplicationConfiguration.Initialize();
        using var context = new TrayApplicationContext();
        Application.Run(context);
    }

    private static void EnableStartup()
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string appName = "XboxHeadsetTray";
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return;

        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(runKey);
            string command = $"\"{exePath}\"";
            if (key is not null && !string.Equals(key.GetValue(appName) as string, command, StringComparison.Ordinal))
                key.SetValue(appName, command);
        }
        catch (UnauthorizedAccessException) { }
        catch (SecurityException) { }
        catch (IOException) { }
    }
}
