using Microsoft.Win32;
using WPF_MES.Shared;

namespace EchoPilot.Services;

/// <summary>
/// 开机自启（注册表 Run 键）。
/// </summary>
public static class AutoStartHelper
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "EchoPilot";

    public static void Enable()
    {
        try
        {
            string exe = Environment.ProcessPath ?? string.Empty;
            if (string.IsNullOrWhiteSpace(exe)) return;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            key?.SetValue(AppName, $"\"{exe}\"");
            Logger.Info("[AutoStart] 已启用");
        }
        catch (Exception ex)
        {
            Logger.Warn("[AutoStart] 启用失败: " + ex.Message);
        }
    }

    public static void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            key?.DeleteValue(AppName, false);
            Logger.Info("[AutoStart] 已禁用");
        }
        catch (Exception ex)
        {
            Logger.Warn("[AutoStart] 禁用失败: " + ex.Message);
        }
    }
}
