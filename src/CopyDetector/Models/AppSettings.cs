using System;
using System.Text.Json.Serialization;

namespace CopyDetector.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OverlayPositionMode
{
    TopCenter,
    TopLeft,
    TopRight,
    Custom
}

public sealed class AppSettings
{
    /// <summary>悬浮提示整体不透明度（0.30 - 1.00）。</summary>
    public double Opacity { get; set; } = 0.94;

    /// <summary>单次提示停留时长（毫秒）。</summary>
    public double DisplayDurationMs { get; set; } = 1900;

    /// <summary>两次成功复制间隔不超过该值时累计 COMBO。</summary>
    public double ComboWindowMs { get; set; } = 2200;

    public OverlayPositionMode PositionMode { get; set; } = OverlayPositionMode.TopCenter;

    /// <summary>顶部 / 左右预设位置与屏幕边缘的间距（DIP）。</summary>
    public double EdgeMargin { get; set; } = 24;

    public double CustomX { get; set; }

    public double CustomY { get; set; }

    public bool Enabled { get; set; } = true;

    public void Normalize()
    {
        Opacity = Math.Clamp(Opacity, 0.30, 1.0);
        DisplayDurationMs = Math.Clamp(DisplayDurationMs, 1000, 4000);
        ComboWindowMs = Math.Clamp(ComboWindowMs, 1200, 5000);
        EdgeMargin = Math.Clamp(EdgeMargin, 0, 120);
        if (!Enum.IsDefined(PositionMode))
        {
            PositionMode = OverlayPositionMode.TopCenter;
        }
    }
}
