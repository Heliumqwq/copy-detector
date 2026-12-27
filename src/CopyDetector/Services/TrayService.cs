using System;
using System.Drawing;
using System.IO;
using WinForms = System.Windows.Forms;

namespace CopyDetector.Services;

public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _toggleItem;
    private MemoryStream? _iconStream;
    private bool _balloonShown;
    private bool _disposed;

    public TrayService(Action onOpenSettings, Action onToggleEnabled, Action onExit)
    {
        _menu = new WinForms.ContextMenuStrip();

        var openItem = new WinForms.ToolStripMenuItem("打开设置");
        openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => onOpenSettings();

        _toggleItem = new WinForms.ToolStripMenuItem("暂停检测");
        _toggleItem.Click += (_, _) => onToggleEnabled();

        var exitItem = new WinForms.ToolStripMenuItem("退出复制检测器");
        exitItem.Click += (_, _) => onExit();

        _menu.Items.Add(openItem);
        _menu.Items.Add(_toggleItem);
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "复制检测器 · 正在监听 Ctrl+C",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => onOpenSettings();
    }

    private Icon LoadIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
            var info = System.Windows.Application.GetResourceStream(uri);
            if (info?.Stream != null)
            {
                // Icon(Stream) 要求流在图标生命周期内保持打开，因此复制到内存流并保留引用。
                using var source = info.Stream;
                _iconStream = new MemoryStream();
                source.CopyTo(_iconStream);
                _iconStream.Position = 0;
                return new Icon(_iconStream, WinForms.SystemInformation.SmallIconSize);
            }
        }
        catch
        {
            // 资源图标加载失败时退回系统默认图标。
        }

        return SystemIcons.Application;
    }

    public void UpdateEnabledState(bool enabled)
    {
        _toggleItem.Text = enabled ? "暂停检测" : "恢复检测";
        _notifyIcon.Text = enabled ? "复制检测器 · 正在监听 Ctrl+C" : "复制检测器 · 检测已暂停";
    }

    public void ShowBalloon(string title, string text)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(3500);
        }
        catch
        {
            // 通知气泡失败不影响主流程。
        }
    }

    public void ShowBalloonOnce(string title, string text)
    {
        if (_balloonShown)
        {
            return;
        }

        _balloonShown = true;
        ShowBalloon(title, text);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            _iconStream?.Dispose();
        }
        catch
        {
            // 退出阶段忽略清理异常。
        }
    }
}
