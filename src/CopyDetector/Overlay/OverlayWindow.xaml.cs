using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CopyDetector.Models;

namespace CopyDetector.Overlay;

/// <summary>
/// 置顶、点击穿透的悬浮提示层：展示复制成功/失败、COMBO 计数与粒子特效。
/// 位置可在设置窗口中通过预设或拖拽调整。
/// </summary>
public partial class OverlayWindow : Window
{
    public const double CardTop = 48;
    public const double CardCenterY = 82;

    private static readonly Brush SuccessIconBrush = CreateGradientBrush("#34D399", "#059669");
    private static readonly Brush FailureIconBrush = CreateGradientBrush("#FB7185", "#DC2626");
    private static readonly Brush SuccessBorderBrush = CreateSolidBrush("#7A34D399");
    private static readonly Brush ComboBorderBrush = CreateSolidBrush("#B3FBBF24");
    private static readonly Brush FailureBorderBrush = CreateSolidBrush("#80F87171");
    private static readonly Brush PlacementBorderBrush = CreateSolidBrush("#CC34D399");
    private static readonly Brush SuccessCardBrush = CreateCardBrush("#1C2638", "#111725");
    private static readonly Brush ComboCardBrush = CreateCardBrush("#27243A", "#151320");
    private static readonly Brush FailureCardBrush = CreateCardBrush("#2A1C28", "#17101A");
    private static readonly Brush SubtitleSuccessBrush = CreateSolidBrush("#A9B6CA");
    private static readonly Brush SubtitleFailureBrush = CreateSolidBrush("#F0A8A8");
    private static readonly Brush PlacementHitBackground = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));

    private readonly DispatcherTimer _hideTimer;
    private readonly DispatcherTimer _topmostTimer;
    private readonly AppSettings _settings;

    private IntPtr _hwnd;
    private bool _placementMode;
    private bool _dragging;
    private bool _hiding;
    private bool _isPreviewShowing;
    private bool _closingForExit;
    private bool _suppressPlacementEvent;

    private NativeMethods.Point _dragStartCursor;
    private double _dragStartLeft;
    private double _dragStartTop;
    private double _dpiScaleX = 1;
    private double _dpiScaleY = 1;

    private int _comboCount;
    private DateTime _lastSuccessUtc = DateTime.MinValue;

    public event Action<bool>? PlacementFinished;

    public bool IsPlacementMode => _placementMode;

    public OverlayWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        Opacity = settings.Opacity;

        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal);
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            HideAnimated();
        };

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        _topmostTimer.Tick += (_, _) =>
        {
            if (IsVisible && !_placementMode)
            {
                AssertTopmost();
            }
        };

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            if (!_placementMode && !_dragging)
            {
                PositionWindow();
            }
        };

        Root.MouseLeftButtonDown += Root_MouseLeftButtonDown;
        Root.MouseMove += Root_MouseMove;
        Root.MouseLeftButtonUp += Root_MouseLeftButtonUp;
        Root.MouseRightButtonUp += (_, e) =>
        {
            if (_placementMode)
            {
                e.Handled = true;
                EndPlacement(save: false);
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (_placementMode && e.Key == Key.Escape)
            {
                e.Handled = true;
                EndPlacement(save: false);
            }
        };
        Closing += (_, e) =>
        {
            if (!_closingForExit)
            {
                e.Cancel = true;
                HideOverlayNow();
            }
        };
    }

    public void ApplySettings(AppSettings settings, bool reposition)
    {
        if (!_placementMode)
        {
            Opacity = settings.Opacity;
        }

        if (reposition && !_dragging && !_placementMode)
        {
            PositionWindow();
        }
    }

    public void ResetCombo()
    {
        _comboCount = 0;
        _lastSuccessUtc = DateTime.MinValue;
    }

    /// <summary>展示一次真实的复制检测结果，返回当前 COMBO 数。</summary>
    public int ShowResult(CopyCheckResult result)
    {
        if (_placementMode)
        {
            return _comboCount;
        }

        _isPreviewShowing = false;
        int combo = 0;

        if (result.Success)
        {
            DateTime now = DateTime.UtcNow;
            bool continued = _lastSuccessUtc != DateTime.MinValue &&
                             (now - _lastSuccessUtc).TotalMilliseconds <= _settings.ComboWindowMs;
            _comboCount = continued ? _comboCount + 1 : 1;
            _lastSuccessUtc = now;
            combo = _comboCount;

            ApplyResultVisual(result, combo);
            if (combo >= 2)
            {
                Particles.Burst(new Point(Width / 2, CardCenterY), combo);
            }
        }
        else
        {
            _comboCount = 0;
            _lastSuccessUtc = DateTime.MinValue;
            ApplyResultVisual(result, 0);
        }

        ShowWindowAnimated(result.Success, combo, skipPop: false);
        return combo;
    }

    /// <summary>设置界面调整外观/位置时的实时预览，不影响 COMBO 计数。</summary>
    public void ShowPreview()
    {
        if (_placementMode)
        {
            return;
        }

        bool alreadyPreviewing = IsVisible && _isPreviewShowing && !_hiding;
        _isPreviewShowing = true;
        ApplyResultVisual(new CopyCheckResult(true, "悬浮提示预览 · 位置与透明度实时生效"), 0);
        ShowWindowAnimated(true, 0, skipPop: alreadyPreviewing);
    }

    public void BeginPlacement()
    {
        if (_placementMode)
        {
            return;
        }

        _placementMode = true;
        _dragging = false;
        _hiding = false;
        _isPreviewShowing = false;
        _hideTimer.Stop();
        _topmostTimer.Stop();
        Root.BeginAnimation(OpacityProperty, null);
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CardTranslate.BeginAnimation(TranslateTransform.XProperty, null);

        Card.Background = SuccessCardBrush;
        Card.BorderBrush = PlacementBorderBrush;
        IconBg.Fill = SuccessIconBrush;
        CheckIcon.Visibility = Visibility.Visible;
        CrossIcon.Visibility = Visibility.Collapsed;
        TitleText.Text = "调整显示位置";
        SubtitleText.Text = "按住拖动到目标位置 · 松开保存 · 右键取消";
        SubtitleText.Foreground = SubtitleSuccessBrush;
        ComboChip.Visibility = Visibility.Collapsed;
        PlacementHint.Visibility = Visibility.Visible;

        Root.Background = PlacementHitBackground;
        Root.Cursor = Cursors.SizeAll;

        ShowActivated = true;
        PositionWindow();
        if (!IsVisible)
        {
            Show();
        }

        Opacity = Math.Max(0.92, _settings.Opacity);
        ApplyWindowStyles(clickThrough: false);
        Activate();
        Focus();
        Root.Opacity = 1;
        AssertTopmost();

        CardScale.ScaleX = CardScale.ScaleY = 0.92;
        var grow = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    /// <summary>结束拖拽定位；save=true 时把当前位置写回设置对象。</summary>
    public void EndPlacement(bool save)
    {
        if (!_placementMode)
        {
            return;
        }

        _placementMode = false;
        _dragging = false;
        Root.ReleaseMouseCapture();
        Root.Cursor = Cursors.Arrow;
        Root.Background = Brushes.Transparent;
        PlacementHint.Visibility = Visibility.Collapsed;
        Opacity = _settings.Opacity;
        ShowActivated = false;

        if (save)
        {
            _settings.PositionMode = OverlayPositionMode.Custom;
            _settings.CustomX = Left;
            _settings.CustomY = Top;
        }

        ApplyWindowStyles(clickThrough: true);
        HideOverlayNow();
        PositionWindow();

        if (!_suppressPlacementEvent)
        {
            PlacementFinished?.Invoke(save);
        }
    }

    /// <summary>外部（如托盘打开设置）中断定位模式，不触发完成事件。</summary>
    public void CancelPlacement()
    {
        if (!_placementMode)
        {
            return;
        }

        _suppressPlacementEvent = true;
        try
        {
            EndPlacement(save: false);
        }
        finally
        {
            _suppressPlacementEvent = false;
        }
    }

    public void ForceHide()
    {
        if (_placementMode)
        {
            CancelPlacement();
        }

        HideOverlayNow();
    }

    public void CloseForExit()
    {
        _closingForExit = true;
        _hideTimer.Stop();
        _topmostTimer.Stop();
        Particles.Clear();
        Close();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        ApplyWindowStyles(clickThrough: true);
    }

    private void ApplyWindowStyles(bool clickThrough)
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        long exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GwlExStyle);
        exStyle |= NativeMethods.WsExToolWindow;
        exStyle &= ~NativeMethods.WsExAppWindow;

        if (clickThrough)
        {
            exStyle |= NativeMethods.WsExTransparent | NativeMethods.WsExNoActivate;
        }
        else
        {
            exStyle &= ~(NativeMethods.WsExTransparent | NativeMethods.WsExNoActivate);
        }

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GwlExStyle, exStyle);
        NativeMethods.SetWindowPos(
            _hwnd, NativeMethods.HwndTopmost, 0, 0, 0, 0,
            NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate |
            NativeMethods.SwpFrameChanged | NativeMethods.SwpNoOwnerZOrder |
            (IsVisible ? NativeMethods.SwpShowWindow : 0));
    }

    private void AssertTopmost()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            _hwnd, NativeMethods.HwndTopmost, 0, 0, 0, 0,
            NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate |
            NativeMethods.SwpNoOwnerZOrder | (IsVisible ? NativeMethods.SwpShowWindow : 0));
    }

    private double GetCardWidth()
    {
        Card.Measure(new Size(Card.MaxWidth, double.PositiveInfinity));
        return Math.Clamp(Card.DesiredSize.Width, Card.MinWidth, Card.MaxWidth);
    }

    private void PositionWindow()
    {
        double windowWidth = Width;
        double cardWidth = GetCardWidth();
        double margin = _settings.EdgeMargin;
        Rect workArea = SystemParameters.WorkArea;

        switch (_settings.PositionMode)
        {
            case OverlayPositionMode.TopLeft:
                Left = workArea.Left + margin - (windowWidth - cardWidth) / 2;
                Top = workArea.Top + margin - CardTop;
                break;

            case OverlayPositionMode.TopRight:
                Left = workArea.Right - margin - cardWidth - (windowWidth - cardWidth) / 2;
                Top = workArea.Top + margin - CardTop;
                break;

            case OverlayPositionMode.Custom:
                Left = _settings.CustomX;
                Top = _settings.CustomY;
                break;

            default:
                Left = workArea.Left + (workArea.Width - windowWidth) / 2;
                Top = workArea.Top + margin - CardTop;
                break;
        }
    }

    private void ApplyResultVisual(CopyCheckResult result, int combo)
    {
        bool success = result.Success;
        bool comboActive = success && combo >= 2;

        Card.Background = success ? (comboActive ? ComboCardBrush : SuccessCardBrush) : FailureCardBrush;
        Card.BorderBrush = success ? (comboActive ? ComboBorderBrush : SuccessBorderBrush) : FailureBorderBrush;
        IconBg.Fill = success ? SuccessIconBrush : FailureIconBrush;
        CheckIcon.Visibility = success ? Visibility.Visible : Visibility.Collapsed;
        CrossIcon.Visibility = success ? Visibility.Collapsed : Visibility.Visible;

        TitleText.Text = success ? "已复制" : "未复制到内容";
        SubtitleText.Text = result.Subtitle;
        SubtitleText.Foreground = success ? SubtitleSuccessBrush : SubtitleFailureBrush;

        if (comboActive)
        {
            ComboChip.Visibility = Visibility.Visible;
            ComboText.Text = FormatCombo(combo);
            double chipScale = 1.0 + Math.Min(combo, 10) * 0.015;
            ComboChip.RenderTransform = new ScaleTransform(chipScale, chipScale);
        }
        else
        {
            ComboChip.Visibility = Visibility.Collapsed;
        }

        PositionWindow();
    }

    private static string FormatCombo(int combo) => combo switch
    {
        >= 12 => $"COMBO ×{combo} · 复制之神",
        >= 8 => $"COMBO ×{combo} · 超神",
        >= 5 => $"COMBO ×{combo} · 火热",
        >= 3 => $"COMBO ×{combo} · 不错",
        _ => $"COMBO ×{combo}"
    };

    private void ShowWindowAnimated(bool success, int combo, bool skipPop)
    {
        bool wasVisible = IsVisible && !_hiding;
        _hiding = false;
        _hideTimer.Stop();

        if (!IsVisible)
        {
            Show();
        }

        if (_hwnd != IntPtr.Zero)
        {
            ApplyWindowStyles(clickThrough: true);
        }

        Opacity = _settings.Opacity;
        AssertTopmost();
        _topmostTimer.Start();

        Root.BeginAnimation(OpacityProperty, null);
        if (skipPop)
        {
            Root.Opacity = 1;
        }
        else
        {
            if (wasVisible)
            {
                Root.Opacity = 1;
            }
            else
            {
                Root.Opacity = 0;
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                Root.BeginAnimation(OpacityProperty, fadeIn);
            }

            PlayCardAnimation(success, combo);
        }

        double duration = _settings.DisplayDurationMs + (combo >= 5 ? 260 : 0);
        _hideTimer.Interval = TimeSpan.FromMilliseconds(duration);
        _hideTimer.Start();
    }

    private void PlayCardAnimation(bool success, int combo)
    {
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CardTranslate.BeginAnimation(TranslateTransform.XProperty, null);

        if (!success)
        {
            CardScale.ScaleX = CardScale.ScaleY = 0.92;
            var grow = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);

            var shake = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(430)
            };
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(-9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(60))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(130))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(-6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(270))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(430))));
            CardTranslate.BeginAnimation(TranslateTransform.XProperty, shake);
            return;
        }

        double start = combo >= 2 ? 0.80 : 0.88;
        double peak = combo >= 2 ? 1.07 + Math.Min(combo, 10) * 0.007 : 1.025;
        var pop = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(340)
        };
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(
            peak,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(340)),
            new QuadraticEase { EasingMode = EasingMode.EaseInOut }));

        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    private void HideAnimated()
    {
        if (!IsVisible || _placementMode || _hiding)
        {
            return;
        }

        _hiding = true;
        _topmostTimer.Stop();

        var fadeOut = new DoubleAnimation(Root.Opacity, 0, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (_hiding && !_placementMode)
            {
                _hiding = false;
                HideOverlayNow();
            }
        };
        Root.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void HideOverlayNow()
    {
        _hideTimer.Stop();
        _topmostTimer.Stop();
        _hiding = false;
        Particles.Clear();
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;

        if (IsVisible)
        {
            Hide();
        }
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_placementMode || _dragging)
        {
            return;
        }

        if (!NativeMethods.GetCursorPos(out _dragStartCursor))
        {
            return;
        }

        _dragStartLeft = Left;
        _dragStartTop = Top;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        _dpiScaleX = dpi.DpiScaleX;
        _dpiScaleY = dpi.DpiScaleY;
        _dragging = true;
        Root.CaptureMouse();
        e.Handled = true;
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_placementMode || !_dragging)
        {
            return;
        }

        if (!NativeMethods.GetCursorPos(out NativeMethods.Point cursor))
        {
            return;
        }

        Left = _dragStartLeft + (cursor.X - _dragStartCursor.X) / _dpiScaleX;
        Top = _dragStartTop + (cursor.Y - _dragStartCursor.Y) / _dpiScaleY;
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_placementMode || !_dragging)
        {
            return;
        }

        _dragging = false;
        Root.ReleaseMouseCapture();
        e.Handled = true;
        EndPlacement(save: true);
    }

    private static Brush CreateSolidBrush(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush CreateGradientBrush(string fromHex, string toHex)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop((Color)ColorConverter.ConvertFromString(fromHex), 0),
                new GradientStop((Color)ColorConverter.ConvertFromString(toHex), 1)
            }
        };
        brush.Freeze();
        return brush;
    }

    private static Brush CreateCardBrush(string fromHex, string toHex)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop((Color)ColorConverter.ConvertFromString(fromHex), 0),
                new GradientStop((Color)ColorConverter.ConvertFromString(toHex), 1)
            }
        };
        brush.Freeze();
        return brush;
    }
}
