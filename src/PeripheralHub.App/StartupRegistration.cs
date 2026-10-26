using System;
using Microsoft.Win32;

namespace PeripheralHub.App;

/// <summary>"Start with Windows" via the per-user Run key (no admin rights needed).</summary>
static class StartupRegistration
{
    public const string MinimizedArg = "--minimized";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "PeripheralHub";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) != null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" {MinimizedArg}");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
