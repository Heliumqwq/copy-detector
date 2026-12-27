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
/// 置顶、点击穿透的提示层：显示有没有复制成功，连续复制时显示连击并撒一点纸屑。
/// 位置可以在设置窗口里选预设，也可以直接拖。
/// </summary>
public partial class OverlayWindow : Window
{
    public const double CardTop = 36;
    public const double CardCenterY = 65;

    private static readonly Brush SuccessIconBrush = CreateSolidBrush("#2EA043");
    private static readonly Brush FailureIconBrush = CreateSolidBrush("#CF222E");
    private static readonly Brush SuccessBorderBrush = CreateSolidBrush("#3F6B55");
    private static readonly Brush ComboBorderBrush = CreateSolidBrush("#806A32");
    private static readonly Brush FailureBorderBrush = CreateSolidBrush("#7A3B3B");
    private static readonly Brush PlacementBorderBrush = CreateSolidBrush("#4C8C6B");
    private static readonly Brush SubtitleSuccessBrush = CreateSolidBrush("#B4BAC5");
    private static readonly Brush SubtitleFailureBrush = CreateSolidBrush("#E3A6A6");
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

    public void ShowPreview()
    {
        if (_placementMode)
        {
            return;
        }

        bool alreadyPreviewing = IsVisible && _isPreviewShowing && !_hiding;
        _isPreviewShowing = true;
        ApplyResultVisual(new CopyCheckResult(true, "改这里就能看到提示窗口的实际效果"), 0);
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

        Card.BorderBrush = PlacementBorderBrush;
        IconBg.Fill = SuccessIconBrush;
        CheckIcon.Visibility = Visibility.Visible;
        CrossIcon.Visibility = Visibility.Collapsed;
        TitleText.Text = "调整提示位置";
        ComboText.Visibility = Visibility.Collapsed;
        SubtitleText.Text = "按住拖到合适的位置，松开就保存";
        SubtitleText.Foreground = SubtitleSuccessBrush;
        PlacementHint.Visibility = Visibility.Visible;

        Root.Background = PlacementHitBackground;
        Root.Cursor = Cursors.SizeAll;

        ShowActivated = true;
        PositionWindow();
        if (!IsVisible)
        {
            Show();
        }

        Opacity = Math.Max(0.95, _settings.Opacity);
        ApplyWindowStyles(clickThrough: false);
        Activate();
        Focus();
        Root.Opacity = 1;
        AssertTopmost();
    }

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

        Card.BorderBrush = success ? (comboActive ? ComboBorderBrush : SuccessBorderBrush) : FailureBorderBrush;
        IconBg.Fill = success ? SuccessIconBrush : FailureIconBrush;
        CheckIcon.Visibility = success ? Visibility.Visible : Visibility.Collapsed;
        CrossIcon.Visibility = success ? Visibility.Collapsed : Visibility.Visible;

        TitleText.Text = success ? "已复制" : "没有复制成功";
        SubtitleText.Text = result.Subtitle;
        SubtitleText.Foreground = success ? SubtitleSuccessBrush : SubtitleFailureBrush;

        if (comboActive)
        {
            ComboText.Text = $"连击 ×{combo}";
            ComboText.FontSize = 12.5 + Math.Min(combo, 6) * 0.35;
            ComboText.Visibility = Visibility.Visible;
        }
        else
        {
            ComboText.Visibility = Visibility.Collapsed;
        }

        PositionWindow();
    }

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
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(90));
                Root.BeginAnimation(OpacityProperty, fadeIn);
            }

            PlayCardAnimation(success, combo);
        }

        _hideTimer.Interval = TimeSpan.FromMilliseconds(_settings.DisplayDurationMs);
        _hideTimer.Start();
    }

    private void PlayCardAnimation(bool success, int combo)
    {
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CardTranslate.BeginAnimation(TranslateTransform.XProperty, null);

        if (!success)
        {
            CardScale.ScaleX = CardScale.ScaleY = 1;
            var shake = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(260)
            };
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(-4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(55))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(185))));
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
            CardTranslate.BeginAnimation(TranslateTransform.XProperty, shake);
            return;
        }

        CardScale.ScaleX = CardScale.ScaleY = 0.97;
        var grow = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    private void HideAnimated()
    {
        if (!IsVisible || _placementMode || _hiding)
        {
            return;
        }

        _hiding = true;
        _topmostTimer.Stop();

        var fadeOut = new DoubleAnimation(Root.Opacity, 0, TimeSpan.FromMilliseconds(140));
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
}
