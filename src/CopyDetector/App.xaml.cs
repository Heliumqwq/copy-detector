using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using CopyDetector.Models;
using CopyDetector.Overlay;
using CopyDetector.Services;
using CopyDetector.Windows;

namespace CopyDetector;

public partial class App : Application
{
    private SettingsService _settingsService = null!;
    private KeyboardHookService _keyboard = null!;
    private ClipboardMonitorService _clipboard = null!;
    private SingleInstanceService _singleInstance = null!;
    private TrayService _tray = null!;
    private OverlayWindow _overlay = null!;
    private SettingsWindow? _settingsWindow;
    private DispatcherTimer _saveTimer = null!;
    private bool _exiting;

    public AppSettings Settings { get; private set; } = new();

    public int SuccessCount { get; private set; }

    public int MaxCombo { get; private set; }

    public bool IsHookRunning => _keyboard != null && _keyboard.IsRunning;

    public event Action? StatsChanged;
    public event Action? StateChanged;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.TryAcquire())
        {
            _singleInstance.SignalShowSettings();
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        Settings = _settingsService.Load();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNow();
        };

        _clipboard = new ClipboardMonitorService();

        _overlay = new OverlayWindow(Settings);
        _overlay.PlacementFinished += OnPlacementFinished;
        _overlay.ApplySettings(Settings, reposition: true);

        _keyboard = new KeyboardHookService();
        _keyboard.CtrlCPressed += OnGlobalCtrlC;
        _keyboard.Start();

        _tray = new TrayService(ShowSettings, ToggleEnabledFromTray, ExitApp);
        _tray.UpdateEnabledState(Settings.Enabled);

        if (!_keyboard.IsRunning)
        {
            _tray.ShowBalloon("复制检测器启动异常", $"全局键盘监听未能启动：{_keyboard.LastError ?? "未知错误"}");
        }

        _singleInstance.StartShowSettingsListener(() => Dispatcher.BeginInvoke(new Action(ShowSettings)));

        bool startInTray = e.Args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
        if (startInTray)
        {
            if (_keyboard.IsRunning)
            {
                _tray.ShowBalloonOnce("复制检测器已启动", "按 Ctrl+C 即可检测是否复制成功，提示会显示在屏幕顶部。");
            }
        }
        else
        {
            ShowSettings();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        base.OnExit(e);
    }

    private void OnGlobalCtrlC()
    {
        if (_exiting || !Settings.Enabled || _overlay.IsPlacementMode)
        {
            return;
        }

        // 在钩子线程里立刻记录基线序列号，避免 UI 线程排队导致漏掉目标程序的写入。
        uint baseline = ClipboardMonitorService.SequenceNumber;

        _ = Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (_exiting || !Settings.Enabled || _overlay.IsPlacementMode)
            {
                return;
            }

            CopyCheckResult result;
            try
            {
                result = await _clipboard.CheckAsync(baseline);
            }
            catch (Exception ex)
            {
                _settingsService.Log(ex);
                result = CopyCheckResult.Failed();
            }

            if (_exiting || !Settings.Enabled || _overlay.IsPlacementMode)
            {
                return;
            }

            int combo = _overlay.ShowResult(result);
            if (result.Success)
            {
                SuccessCount++;
                if (combo > MaxCombo)
                {
                    MaxCombo = combo;
                }
            }

            StatsChanged?.Invoke();
        }));
    }

    private void OnPlacementFinished(bool saved)
    {
        if (saved)
        {
            Settings.PositionMode = OverlayPositionMode.Custom;
            Settings.CustomX = _overlay.Left;
            Settings.CustomY = _overlay.Top;
            SaveNow();
        }

        ShowSettings();
    }

    public void ShowSettings()
    {
        if (_exiting)
        {
            return;
        }

        if (_overlay.IsPlacementMode)
        {
            _overlay.CancelPlacement();
        }

        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(this);
        }

        _settingsWindow.ShowAndActivate();
    }

    public void HideSettingsToTray()
    {
        _settingsWindow?.Hide();
        _tray.ShowBalloonOnce("复制检测器仍在后台运行", "按 Ctrl+C 即可检测复制；右键托盘图标可打开设置或退出。");
    }

    public void BeginPlacement()
    {
        if (_exiting)
        {
            return;
        }

        _settingsWindow?.Hide();
        _overlay.BeginPlacement();
    }

    /// <summary>设置窗口修改外观 / 位置后调用：立即应用、实时预览并延迟保存。</summary>
    public void OnAppearanceChanged(bool reposition, bool preview)
    {
        _overlay.ApplySettings(Settings, reposition);
        ScheduleSave();
        if (preview)
        {
            _overlay.ShowPreview();
        }
    }

    public bool TestCopy()
    {
        if (!Settings.Enabled)
        {
            return false;
        }

        _overlay.ShowResult(new CopyCheckResult(true, "这是一段测试文本，用来预览复制成功的提示效果"));
        return true;
    }

    public void SetEnabled(bool enabled)
    {
        if (Settings.Enabled == enabled)
        {
            return;
        }

        Settings.Enabled = enabled;
        if (!enabled)
        {
            _overlay.ForceHide();
            _overlay.ResetCombo();
        }

        SaveNow();
        _tray.UpdateEnabledState(enabled);
        StateChanged?.Invoke();
    }

    private void ToggleEnabledFromTray()
    {
        Dispatcher.BeginInvoke(new Action(() => SetEnabled(!Settings.Enabled)));
    }

    public bool IsAutoStartEnabled() => AutoStartService.IsEnabled();

    public bool SetAutoStart(bool enabled) => AutoStartService.SetEnabled(enabled);

    public void ResetSettings()
    {
        var defaults = new AppSettings();
        Settings.Opacity = defaults.Opacity;
        Settings.DisplayDurationMs = defaults.DisplayDurationMs;
        Settings.ComboWindowMs = defaults.ComboWindowMs;
        Settings.EdgeMargin = defaults.EdgeMargin;
        Settings.PositionMode = defaults.PositionMode;
        Settings.CustomX = 0;
        Settings.CustomY = 0;
        Settings.Enabled = defaults.Enabled;

        _overlay.ResetCombo();
        _overlay.ApplySettings(Settings, reposition: true);
        SaveNow();
        _tray.UpdateEnabledState(Settings.Enabled);
        StateChanged?.Invoke();
        _overlay.ShowPreview();
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        _settingsService.Save(Settings);
    }

    private void ExitApp()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        SaveNow();

        try
        {
            _keyboard.Dispose();
        }
        catch
        {
            // 退出阶段忽略清理异常。
        }

        try
        {
            _singleInstance.Dispose();
        }
        catch
        {
            // 同上。
        }

        try
        {
            _overlay.CloseForExit();
        }
        catch
        {
            // 同上。
        }

        try
        {
            _settingsWindow?.ForceClose();
        }
        catch
        {
            // 同上。
        }

        try
        {
            _tray.Dispose();
        }
        catch
        {
            // 同上。
        }

        Shutdown();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _settingsService?.Log(e.Exception);
        e.Handled = true;
    }
}
