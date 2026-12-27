using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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
        Focus();
    }

    public void RefreshPositionUi()
    {
        _loading = true;
        var s = _app.Settings;
        SelectPositionItem(s.PositionMode);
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

        SelectPositionItem(s.PositionMode);
        MarginSlider.IsEnabled = s.PositionMode != OverlayPositionMode.Custom;

        AutoStartToggle.IsChecked = _app.IsAutoStartEnabled();
        EnabledToggle.IsChecked = s.Enabled;

        UpdatePositionSummary();
        UpdateBanner();
        UpdateStats();
        _loading = false;
    }

    private void SelectPositionItem(OverlayPositionMode mode)
    {
        string tag = mode.ToString();
        for (int i = 0; i < PositionCombo.Items.Count; i++)
        {
            if (PositionCombo.Items[i] is ComboBoxItem item && (string?)item.Tag == tag)
            {
                PositionCombo.SelectedIndex = i;
                return;
            }
        }

        PositionCombo.SelectedIndex = 0;
    }

    private void UpdatePositionSummary()
    {
        var s = _app.Settings;
        CurrentPosText.Text = s.PositionMode switch
        {
            OverlayPositionMode.TopCenter => $"当前位置：顶部居中，边距 {s.EdgeMargin:0} px",
            OverlayPositionMode.TopLeft => $"当前位置：顶部靠左，边距 {s.EdgeMargin:0} px",
            OverlayPositionMode.TopRight => $"当前位置：顶部靠右，边距 {s.EdgeMargin:0} px",
            _ => $"当前位置：自定义位置 ({s.CustomX:0}, {s.CustomY:0})"
        };
    }

    private void UpdateBanner()
    {
        bool enabled = _app.Settings.Enabled;
        bool hookOk = _app.IsHookRunning;

        if (!enabled)
        {
            StatusTitle.Text = "已暂停";
            StatusSubtitle.Text = "勾选下面的「启用复制检测」就能继续使用";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(154, 164, 178));
            StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(48, 54, 61));
        }
        else if (!hookOk)
        {
            StatusTitle.Text = "监听启动失败";
            StatusSubtitle.Text = "键盘钩子没有装上，可以重启程序再试一次";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(207, 34, 46));
            StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(180, 35, 24));
        }
        else
        {
            StatusTitle.Text = "正在监听 Ctrl+C";
            StatusSubtitle.Text = "按 Ctrl+C 就会在屏幕上方弹出提示";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(46, 160, 67));
            StatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(31, 35, 40));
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

    private void PositionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _app == null)
        {
            return;
        }

        if (PositionCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string tag)
        {
            return;
        }

        if (!Enum.TryParse(tag, out OverlayPositionMode mode))
        {
            return;
        }

        _app.Settings.PositionMode = mode;
        MarginSlider.IsEnabled = mode != OverlayPositionMode.Custom;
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
            ShowToast("请先勾选「启用复制检测」", isError: true);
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
            isError ? Color.FromRgb(180, 35, 24) : Color.FromRgb(26, 127, 55));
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
