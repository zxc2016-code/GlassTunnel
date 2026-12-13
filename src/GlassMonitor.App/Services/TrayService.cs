using System.Windows;
using GlassMonitor.Core.Configuration;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace GlassMonitor.App.Services;

/// <summary>
/// Phase 2 新增：托盘常驻与右键菜单。
/// 只依赖 WinForms NotifyIcon（Windows 自带），不常驻后台服务。
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _presetMenu;
    private readonly Func<IReadOnlyList<HudPreset>> _presetsProvider;
    private readonly Action<string> _selectPreset;
    private bool _disposed;

    public TrayService(
        Action show,
        Action toggleHud,
        Action snapshot,
        Action openSettings,
        Action openDownloader,
        Action<string> command,
        Action openGameTime,
        Action exportLogs,
        Action exit,
        Func<IReadOnlyList<HudPreset>> presetsProvider,
        Action<string> selectPreset)
    {
        _presetsProvider = presetsProvider;
        _selectPreset = selectPreset;

        Drawing.Icon icon;
        try
        {
            icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? string.Empty)
                   ?? Drawing.SystemIcons.Application;
        }
        catch
        {
            icon = Drawing.SystemIcons.Application;
        }

        _menu = new Forms.ContextMenuStrip
        {
            BackColor = Drawing.Color.FromArgb(20, 25, 36),
            ForeColor = Drawing.Color.FromArgb(235, 242, 250),
            Renderer = new Forms.ToolStripProfessionalRenderer(new DarkColorTable()),
        };

        _menu.Items.Add(CreateItem("打开主界面", () => Dispatch(show)));
        _menu.Items.Add(CreateItem("显示 / 隐藏 HUD", () => Dispatch(toggleHud)));
        _menu.Items.Add(CreateItem("HUD 截图", () => Dispatch(snapshot)));
        _menu.Items.Add(new Forms.ToolStripSeparator());

        _presetMenu = new Forms.ToolStripMenuItem("切换预设");
        _menu.Items.Add(_presetMenu);

        _menu.Items.Add(CreateItem("游戏时长", () => Dispatch(openGameTime)));
        _menu.Items.Add(CreateItem("打开设置", () => Dispatch(openSettings)));
        _menu.Items.Add(CreateItem("打开内置高速下载器", () => Dispatch(openDownloader)));
        _menu.Items.Add(CreateItem("打开 Minecraft 工具箱", () => Dispatch(() => command("mc"))));
        _menu.Items.Add(CreateItem("打开局域网组网隧道", () => Dispatch(() => command("tunnel"))));
        _menu.Items.Add(CreateItem("打开插件中心", () => Dispatch(() => command("plugins"))));
        _menu.Items.Add(CreateItem("启动快速稳定性自测", () => Dispatch(() => command("selftest"))));
        _menu.Items.Add(CreateItem("重置 HUD 位置", () => Dispatch(() => command("reset-hud"))));
        _menu.Items.Add(CreateItem("开启 / 关闭启动入场动画", () => Dispatch(() => command("toggle-animation"))));
        _menu.Items.Add(CreateItem("开启 / 关闭玻璃光泽", () => Dispatch(() => command("toggle-glow"))));
        _menu.Items.Add(CreateItem("开启 / 关闭全局热键", () => Dispatch(() => command("toggle-hotkeys"))));
        _menu.Items.Add(CreateItem("导出监控日志", () => Dispatch(exportLogs)));
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(CreateItem("完全退出", () => Dispatch(exit)));

        _menu.Opening += (_, _) => RefreshPresets();

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = icon,
            Text = "Glass Monitor · 只读硬件监控",
            Visible = true,
            ContextMenuStrip = _menu,
        };

        _notifyIcon.DoubleClick += (_, _) => Dispatch(show);
        _notifyIcon.BalloonTipClicked += (_, _) => Dispatch(show);
        RefreshPresets();
    }

    public void ShowBalloon(string title, string text)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(2500, title, text, Forms.ToolTipIcon.Info);
        }
        catch
        {
            // 托盘不可用时忽略。
        }
    }

    public void RefreshPresets()
    {
        try
        {
            _presetMenu.DropDownItems.Clear();
            foreach (var preset in _presetsProvider())
            {
                var item = new Forms.ToolStripMenuItem(preset.Name)
                {
                    Checked = false,
                };
                var id = preset.Id;
                item.Click += (_, _) => Dispatch(() => _selectPreset(id));
                _presetMenu.DropDownItems.Add(item);
            }
        }
        catch
        {
            // 预设刷新失败时保留旧菜单。
        }
    }

    private static Forms.ToolStripMenuItem CreateItem(string text, Action action)
    {
        var item = new Forms.ToolStripMenuItem(text);
        item.Click += (_, _) => action();
        return item;
    }

    private static void Dispatch(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
    }

    private sealed class DarkColorTable : Forms.ProfessionalColorTable
    {
        public override Drawing.Color MenuItemSelected => Drawing.Color.FromArgb(35, 55, 75);
        public override Drawing.Color MenuItemBorder => Drawing.Color.FromArgb(45, 70, 95);
        public override Drawing.Color MenuBorder => Drawing.Color.FromArgb(55, 80, 105);
        public override Drawing.Color ToolStripDropDownBackground => Drawing.Color.FromArgb(18, 24, 34);
        public override Drawing.Color ImageMarginGradientBegin => Drawing.Color.FromArgb(18, 24, 34);
        public override Drawing.Color ImageMarginGradientMiddle => Drawing.Color.FromArgb(18, 24, 34);
        public override Drawing.Color ImageMarginGradientEnd => Drawing.Color.FromArgb(18, 24, 34);
    }
}
