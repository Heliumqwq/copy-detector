using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CopyDetector.Models;

namespace CopyDetector.Windows;

public partial class SettingsWindow : Window
{
    private readonly App _app;
    private readonly DispatcherTimer _toastTimer;
    private bool _loading = true;
    private bool _forceClose;

    public SettingsWindow(App app)
    {
        _app = app;
        InitializeComponent();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            FadeToast();
        };

        _app.StatsChanged += OnStatsChanged;
        _app.StateChanged += OnStateChanged;
        RefreshAll();
    }

    public void ShowAndActivate()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        RefreshAll();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    /// <summary>拖拽定位结束后，只刷新位置相关的控件状态。</summary>
    public void RefreshPositionUi()
    {
        _loading = true;
        var s = _app.Settings;
        TopCenterRadio.IsChecked = s.PositionMode == OverlayPositionMode.TopCenter;
        TopLeftRadio.IsChecked = s.PositionMode == OverlayPositionMode.TopLeft;
        TopRightRadio.IsChecked = s.PositionMode == OverlayPositionMode.TopRight;
        MarginSlider.IsEnabled = s.PositionMode != OverlayPositionMode.Custom;
        UpdatePositionSummary();
        _loading = false;
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceClose)
        {
            e.Cancel = true;
            _app.HideSettingsToTray();
            return;
        }

        _app.StatsChanged -= OnStatsChanged;
        _app.StateChanged -= OnStateChanged;
        _toastTimer.Stop();
        base.OnClosing(e);
    }

    private void RefreshAll()
    {
        _loading = true;
        var s = _app.Settings;

        OpacitySlider.Value = Math.Round(s.Opacity * 100);
        OpacityValue.Text = $"{Math.Round(s.Opacity * 100):0}%";

        DurationSlider.Value = s.DisplayDurationMs / 1000.0;
        DurationValue.Text = $"{s.DisplayDurationMs / 1000.0:0.0} 秒";

        MarginSlider.Value = s.EdgeMargin;
        MarginValue.Text = $"{s.EdgeMargin:0} px";

        TopCenterRadio.IsChecked = s.PositionMode == OverlayPositionMode.TopCenter;
        TopLeftRadio.IsChecked = s.PositionMode == OverlayPositionMode.TopLeft;
        TopRightRadio.IsChecked = s.PositionMode == OverlayPositionMode.TopRight;
        MarginSlider.IsEnabled = s.PositionMode != OverlayPositionMode.Custom;

        AutoStartToggle.IsChecked = _app.IsAutoStartEnabled();
        EnabledToggle.IsChecked = s.Enabled;

        UpdatePositionSummary();
        UpdateBanner();
        UpdateStats();
        _loading = false;
    }

    private void UpdatePositionSummary()
    {
        var s = _app.Settings;
        CurrentPosText.Text = s.PositionMode switch
        {
            OverlayPositionMode.TopCenter => $"当前位置：顶部居中 · 边距 {s.EdgeMargin:0} px",
            OverlayPositionMode.TopLeft => $"当前位置：顶部靠左 · 边距 {s.EdgeMargin:0} px",
            OverlayPositionMode.TopRight => $"当前位置：顶部靠右 · 边距 {s.EdgeMargin:0} px",
            _ => $"当前位置：自定义坐标 ({s.CustomX:0}, {s.CustomY:0})"
        };
    }

    private void UpdateBanner()
    {
        bool enabled = _app.Settings.Enabled;
        bool hookOk = _app.IsHookRunning;

        if (!enabled)
        {
            StatusTitle.Text = "检测已暂停";
            StatusSubtitle.Text = "可在左侧开关或托盘菜单中恢复检测";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184));
            StatusHalo.Visibility = Visibility.Collapsed;
            StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225));
            StatusBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(38, 50, 72));
            StatusBanner.Background = new LinearGradientBrush(
                Color.FromRgb(20, 27, 41), Color.FromRgb(15, 21, 33), 0);
        }
        else if (!hookOk)
        {
            StatusTitle.Text = "监听启动失败";
            StatusSubtitle.Text = "无法安装全局键盘钩子，请查看错误日志后重试";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            StatusHalo.Visibility = Visibility.Collapsed;
            StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(254, 226, 226));
            StatusBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(92, 42, 48));
            StatusBanner.Background = new LinearGradientBrush(
                Color.FromRgb(42, 22, 28), Color.FromRgb(24, 16, 24), 0);
        }
        else
        {
            StatusTitle.Text = "全局监听中";
            StatusSubtitle.Text = "按下 Ctrl+C 自动检测剪贴板，提示始终置顶";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            StatusHalo.Visibility = Visibility.Visible;
            StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(236, 253, 245));
            StatusBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(30, 64, 56));
            StatusBanner.Background = new LinearGradientBrush(
                Color.FromRgb(18, 42, 36), Color.FromRgb(16, 26, 42), 0);
        }
    }

    private void UpdateStats()
    {
        SuccessCountText.Text = $"{_app.SuccessCount} 次";
        MaxComboText.Text = $"×{_app.MaxCombo}";
    }

    private void OnStatsChanged()
    {
        Dispatcher.BeginInvoke(new Action(UpdateStats));
    }

    private void OnStateChanged()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _loading = true;
            EnabledToggle.IsChecked = _app.Settings.Enabled;
            _loading = false;
            UpdateBanner();
        }));
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _app == null)
        {
            return;
        }

        double percent = Math.Round(e.NewValue);
        OpacityValue.Text = $"{percent:0}%";
        _app.Settings.Opacity = percent / 100.0;
        _app.OnAppearanceChanged(reposition: false, preview: true);
    }

    private void DurationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _app == null)
        {
            return;
        }

        double seconds = Math.Round(e.NewValue, 1);
        DurationValue.Text = $"{seconds:0.0} 秒";
        _app.Settings.DisplayDurationMs = seconds * 1000.0;
        _app.OnAppearanceChanged(reposition: false, preview: true);
    }

    private void MarginSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _app == null)
        {
            return;
        }

        double margin = Math.Round(e.NewValue);
        MarginValue.Text = $"{margin:0} px";
        _app.Settings.EdgeMargin = margin;
        _app.OnAppearanceChanged(reposition: true, preview: true);
        UpdatePositionSummary();
    }

    private void PresetRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || _app == null)
        {
            return;
        }

        if (sender is not RadioButton radio || radio.Tag is not string tag)
        {
            return;
        }

        if (!Enum.TryParse(tag, out OverlayPositionMode mode))
        {
            return;
        }

        _app.Settings.PositionMode = mode;
        MarginSlider.IsEnabled = true;
        _app.OnAppearanceChanged(reposition: true, preview: true);
        UpdatePositionSummary();
    }

    private void AutoStartToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        bool want = AutoStartToggle.IsChecked == true;
        if (_app.SetAutoStart(want))
        {
            ShowToast(want ? "已开启开机自启动" : "已关闭开机自启动");
        }
        else
        {
            _loading = true;
            AutoStartToggle.IsChecked = !want;
            _loading = false;
            ShowToast("设置开机自启动失败，请检查系统权限", isError: true);
        }
    }

    private void EnabledToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        bool want = EnabledToggle.IsChecked == true;
        if (_app.Settings.Enabled == want)
        {
            return;
        }

        _app.SetEnabled(want);
        ShowToast(want ? "已恢复复制检测" : "已暂停复制检测");
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // 鼠标已松开时忽略。
            }
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _app.HideSettingsToTray();
    }

    private void DoneButton_Click(object sender, RoutedEventArgs e)
    {
        _app.HideSettingsToTray();
    }

    private void DragPositionButton_Click(object sender, RoutedEventArgs e)
    {
        _app.BeginPlacement();
    }

    private void TestButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_app.TestCopy())
        {
            ShowToast("请先开启“复制检测”开关", isError: true);
        }
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        _app.ResetSettings();
        RefreshAll();
        ShowToast("已恢复默认设置");
    }

    private void ShowToast(string message, bool isError = false)
    {
        ToastText.Text = message;
        ToastText.Foreground = new SolidColorBrush(
            isError ? Color.FromRgb(252, 165, 165) : Color.FromRgb(110, 231, 183));
        ToastText.BeginAnimation(UIElement.OpacityProperty, null);
        ToastText.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void FadeToast()
    {
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(320));
        ToastText.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
