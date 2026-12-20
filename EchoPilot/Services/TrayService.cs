using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace EchoPilot.Services;

/// <summary>
/// 系统托盘图标与右键菜单。
/// </summary>
public sealed class TrayService : IDisposable
{
    private NotifyIcon? _notifyIcon;
    private readonly Action _toggle;
    private readonly Action _switch;
    private readonly Action _settings;
    private readonly Action _exit;

    public TrayService()
    {
        _toggle = () => { };
        _switch = () => { };
        _settings = () => { };
        _exit = () => { };
    }

    public TrayService(Action toggle, Action switchSource, Action settings, Action exit)
    {
        _toggle = toggle;
        _switch = switchSource;
        _settings = settings;
        _exit = exit;
    }

    public void Initialize(Window window, Action toggle, Action switchSource, Action settings, Action exit)
    {
        var icon = CreateDefaultIcon();
        var menu = new ContextMenuStrip();
        menu.Items.Add("显示/隐藏窗口", null, (_, _) => ToggleWindow(window));
        menu.Items.Add("开始/停止聆听", null, (_, _) => toggle());
        menu.Items.Add("切换捕获来源", null, (_, _) => switchSource());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("设置…", null, (_, _) => settings());
        menu.Items.Add("退出", null, (_, _) => exit());

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "EchoPilot - 语音助手",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => ToggleWindow(window);
    }

    private static void ToggleWindow(Window window)
    {
        if (window.IsVisible) window.Hide();
        else { window.Show(); window.Activate(); }
    }

    private static Icon CreateDefaultIcon()
    {
        // 生成一个简单的圆形图标，避免依赖外部 ico 文件
        using var bitmap = new Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(Color.FromArgb(0x4F, 0x8B, 0xE8));
            g.FillEllipse(brush, 4, 4, 24, 24);
            using var fg = new SolidBrush(Color.White);
            g.FillEllipse(fg, 12, 10, 8, 12);
            g.FillRectangle(fg, 13, 21, 6, 3);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }

    public void Dispose()
    {
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
    }
}
