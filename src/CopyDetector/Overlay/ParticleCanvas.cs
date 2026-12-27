using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace CopyDetector.Overlay;

/// <summary>
/// 轻量级粒子画布：用单个 FrameworkElement 的 OnRender 绘制所有粒子，
/// 避免为每个粒子创建控件，仅在存在粒子时挂接 CompositionTarget.Rendering。
/// </summary>
public sealed class ParticleCanvas : FrameworkElement
{
    private enum ParticleKind
    {
        Spark,
        Confetti,
        Star,
        Ring,
        Glow
    }

    private sealed class Particle
    {
        public ParticleKind Kind;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Age;
        public double Life;
        public double Delay;
        public double Size;
        public double Rotation;
        public double RotSpeed;
        public double Gravity;
        public double Drag;
        public double Seed;
        public Color Color;
    }

    private static readonly Color[] PaletteGold =
    {
        Color.FromRgb(253, 230, 138), Color.FromRgb(251, 191, 36), Color.FromRgb(245, 158, 11),
        Color.FromRgb(52, 211, 153), Color.FromRgb(255, 255, 255), Color.FromRgb(251, 146, 60)
    };

    private static readonly Color[] PaletteEmber =
    {
        Color.FromRgb(251, 191, 36), Color.FromRgb(251, 146, 60), Color.FromRgb(248, 113, 113),
        Color.FromRgb(244, 114, 182), Color.FromRgb(253, 230, 138), Color.FromRgb(255, 255, 255),
        Color.FromRgb(167, 139, 250)
    };

    private static readonly Color[] PaletteRainbow =
    {
        Color.FromRgb(244, 114, 182), Color.FromRgb(167, 139, 250), Color.FromRgb(96, 165, 250),
        Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36), Color.FromRgb(251, 113, 133),
        Color.FromRgb(255, 255, 255)
    };

    private const int MaxParticles = 260;

    private readonly List<Particle> _particles = new();
    private readonly Random _random = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastSeconds = -1;
    private bool _loopHooked;

    public ParticleCanvas()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
    }

    public void Clear()
    {
        _particles.Clear();
        UnhookLoop();
        InvalidateVisual();
    }

    /// <summary>在指定中心点触发一次 COMBO 粒子爆发，combo 越大越华丽。</summary>
    public void Burst(Point center, int combo)
    {
        int level = Math.Clamp(combo, 2, 12);
        Color[] palette = level <= 3 ? PaletteGold : level <= 6 ? PaletteEmber : PaletteRainbow;
        Color ringColor = level <= 3
            ? Color.FromRgb(253, 230, 138)
            : level <= 6
                ? Color.FromRgb(253, 186, 116)
                : Color.FromRgb(240, 171, 252);

        if (_particles.Count > MaxParticles - 90)
        {
            _particles.RemoveRange(0, _particles.Count - (MaxParticles - 90));
        }

        _particles.Add(new Particle
        {
            Kind = ParticleKind.Glow,
            X = center.X,
            Y = center.Y,
            Life = 0.42,
            Size = 74 + level * 7,
            Color = ringColor
        });

        _particles.Add(new Particle
        {
            Kind = ParticleKind.Ring,
            X = center.X,
            Y = center.Y,
            Life = 0.58,
            Size = 4.2,
            Color = ringColor
        });

        if (level >= 5)
        {
            _particles.Add(new Particle
            {
                Kind = ParticleKind.Ring,
                X = center.X,
                Y = center.Y,
                Life = 0.72,
                Delay = 0.09,
                Size = 3.2,
                Color = palette[0]
            });
        }

        int sparks = 12 + level * 2;
        int confetti = 9 + level * 2;
        int stars = 3 + Math.Min(level, 8);

        AddBurstGroup(center, sparks, ParticleKind.Spark, palette, level, 0, 0.12);
        AddBurstGroup(center, confetti, ParticleKind.Confetti, palette, level, 0, 0.06);
        AddBurstGroup(center, stars, ParticleKind.Star, palette, level, 0, 0.10);

        if (level >= 4)
        {
            AddBurstGroup(center, 8 + level, ParticleKind.Spark, palette, level, 0.09, 0.05);
        }

        HookLoop();
        InvalidateVisual();
    }

    private void AddBurstGroup(
        Point center, int count, ParticleKind kind, Color[] palette, int level, double delay, double delayJitter)
    {
        for (int i = 0; i < count; i++)
        {
            double angle = _random.NextDouble() * Math.PI * 2;
            double speed = kind switch
            {
                ParticleKind.Spark => 140 + _random.NextDouble() * (170 + level * 8),
                ParticleKind.Confetti => 120 + _random.NextDouble() * (150 + level * 6),
                _ => 110 + _random.NextDouble() * (140 + level * 5)
            };

            double vx = Math.Cos(angle) * speed * 0.92;
            double vy = Math.Sin(angle) * speed * 0.80 - 28;
            // 让向上的粒子留在屏幕顶部以内，避免一爆发就被裁掉。
            vy = Math.Clamp(vy, -235, 330);

            _particles.Add(new Particle
            {
                Kind = kind,
                X = center.X + vx * 0.018,
                Y = center.Y + vy * 0.018,
                Vx = vx,
                Vy = vy,
                Delay = delay + _random.NextDouble() * delayJitter,
                Life = kind == ParticleKind.Confetti
                    ? 0.85 + _random.NextDouble() * 0.55
                    : 0.50 + _random.NextDouble() * 0.45,
                Size = kind switch
                {
                    ParticleKind.Spark => 2.2 + _random.NextDouble() * 2.6,
                    ParticleKind.Confetti => 4.0 + _random.NextDouble() * 4.0,
                    _ => 3.5 + _random.NextDouble() * 3.0
                },
                Gravity = kind switch
                {
                    ParticleKind.Confetti => 430 + _random.NextDouble() * 120,
                    ParticleKind.Star => 320,
                    _ => 360
                },
                Drag = kind == ParticleKind.Confetti ? 1.5 : 1.9,
                Rotation = _random.NextDouble() * Math.PI * 2,
                RotSpeed = (_random.NextDouble() - 0.5) * 14,
                Seed = _random.NextDouble(),
                Color = palette[_random.Next(palette.Length)]
            });
        }
    }

    private void HookLoop()
    {
        if (_loopHooked)
        {
            return;
        }

        _loopHooked = true;
        _lastSeconds = -1;
        CompositionTarget.Rendering += OnRendering;
    }

    private void UnhookLoop()
    {
        if (!_loopHooked)
        {
            return;
        }

        _loopHooked = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = _lastSeconds < 0 ? 1.0 / 60.0 : Math.Clamp(now - _lastSeconds, 0.001, 0.05);
        _lastSeconds = now;

        bool alive = false;
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            if (p.Delay > 0)
            {
                p.Delay -= dt;
                alive = true;
                continue;
            }

            p.Age += dt;
            if (p.Age >= p.Life)
            {
                _particles.RemoveAt(i);
                continue;
            }

            alive = true;

            if (p.Kind == ParticleKind.Glow || p.Kind == ParticleKind.Ring)
            {
                continue;
            }

            double damping = Math.Exp(-p.Drag * dt);
            p.Vx *= damping;
            p.Vy = p.Vy * damping + p.Gravity * dt;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;

            if (p.Kind == ParticleKind.Confetti)
            {
                p.X += Math.Sin(p.Age * 7.0 + p.Seed * 6.283) * 22 * dt;
            }

            p.Rotation += p.RotSpeed * dt;
        }

        InvalidateVisual();
        if (!alive)
        {
            UnhookLoop();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        for (int i = 0; i < _particles.Count; i++)
        {
            var p = _particles[i];
            if (p.Delay > 0)
            {
                continue;
            }

            double t = Math.Clamp(p.Age / p.Life, 0, 1);
            switch (p.Kind)
            {
                case ParticleKind.Glow:
                    DrawGlow(dc, p, t);
                    break;
                case ParticleKind.Ring:
                    DrawRing(dc, p, t);
                    break;
                case ParticleKind.Spark:
                    DrawSpark(dc, p, t);
                    break;
                case ParticleKind.Confetti:
                    DrawConfetti(dc, p, t);
                    break;
                case ParticleKind.Star:
                    DrawStar(dc, p, t);
                    break;
            }
        }
    }

    private static void DrawGlow(DrawingContext dc, Particle p, double t)
    {
        double ease = 1 - Math.Pow(1 - t, 3);
        double radius = p.Size * (0.55 + 0.75 * ease);
        double alpha = (1 - t) * (1 - t) * 0.8;

        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(WithAlpha(p.Color, 0.75), 0),
                new GradientStop(WithAlpha(p.Color, 0.28), 0.45),
                new GradientStop(WithAlpha(p.Color, 0), 1)
            }
        };
        brush.Freeze();

        dc.PushOpacity(alpha);
        dc.DrawEllipse(brush, null, new Point(p.X, p.Y), radius, radius);
        dc.Pop();
    }

    private static void DrawRing(DrawingContext dc, Particle p, double t)
    {
        double ease = 1 - Math.Pow(1 - t, 3);
        double radius = 26 + 120 * ease;
        double thickness = Math.Max(0.6, p.Size * (1 - t));
        double alpha = Math.Pow(1 - t, 1.4) * 0.85;

        var brush = new SolidColorBrush(WithAlpha(p.Color, alpha));
        brush.Freeze();
        var pen = new Pen(brush, thickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();

        dc.DrawEllipse(null, pen, new Point(p.X, p.Y), radius, radius);
    }

    private static void DrawSpark(DrawingContext dc, Particle p, double t)
    {
        double fade = 1 - Math.Pow(t, 1.8);
        double size = p.Size * (0.45 + 0.55 * (1 - t));
        var brush = new SolidColorBrush(WithAlpha(p.Color, Math.Clamp(fade * 1.15, 0, 1)));
        brush.Freeze();

        double trail = 0.035 * (1 - t * 0.5);
        var pen = new Pen(brush, Math.Max(0.8, size * 0.9))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pen.Freeze();

        dc.DrawLine(pen, new Point(p.X, p.Y), new Point(p.X - p.Vx * trail, p.Y - p.Vy * trail));
        dc.DrawEllipse(brush, null, new Point(p.X, p.Y), size, size);
    }

    private static void DrawConfetti(DrawingContext dc, Particle p, double t)
    {
        double alpha = t < 0.65 ? 1 : Math.Max(0, (1 - t) / 0.35);
        double flip = Math.Abs(Math.Cos(p.Rotation * 1.35 + p.Seed * 6.283));
        double width = p.Size * 1.7 * (0.3 + 0.7 * flip);
        double height = p.Size * 0.85;

        var brush = new SolidColorBrush(WithAlpha(p.Color, alpha));
        brush.Freeze();

        dc.PushTransform(new RotateTransform(p.Rotation * 180 / Math.PI, p.X, p.Y));
        dc.DrawRoundedRectangle(
            brush, null, new Rect(p.X - width / 2, p.Y - height / 2, width, height), 1.4, 1.4);
        dc.Pop();
    }

    private static void DrawStar(DrawingContext dc, Particle p, double t)
    {
        double alpha = Math.Pow(1 - t, 1.2);
        double radius = p.Size * (0.7 + 0.3 * (1 - t));
        var brush = new SolidColorBrush(WithAlpha(p.Color, alpha));
        brush.Freeze();

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            for (int i = 0; i < 8; i++)
            {
                double r = i % 2 == 0 ? radius : radius * 0.34;
                double a = p.Rotation + i * Math.PI / 4;
                var point = new Point(p.X + Math.Cos(a) * r, p.Y + Math.Sin(a) * r);
                if (i == 0)
                {
                    ctx.BeginFigure(point, isFilled: true, isClosed: true);
                }
                else
                {
                    ctx.LineTo(point, isStroked: true, isSmoothJoin: true);
                }
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(brush, null, geometry);
    }

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), color.R, color.G, color.B);
}
