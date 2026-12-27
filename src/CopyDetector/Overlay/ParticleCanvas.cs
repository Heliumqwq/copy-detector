using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace CopyDetector.Overlay;

/// <summary>
/// 连击时的小纸屑和圆点，全部画在一个 FrameworkElement 上。
/// 没有粒子时不挂渲染回调，平时不占 CPU。
/// </summary>
public sealed class ParticleCanvas : FrameworkElement
{
    private enum ParticleKind
    {
        Dot,
        Confetti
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

    private static readonly Color[] Palette =
    {
        Color.FromRgb(46, 160, 67),
        Color.FromRgb(240, 180, 41),
        Color.FromRgb(88, 166, 255),
        Color.FromRgb(248, 113, 113),
        Color.FromRgb(230, 237, 243)
    };

    private const int MaxParticles = 160;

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

    public void Burst(Point center, int combo)
    {
        int level = Math.Clamp(combo, 2, 12);
        if (_particles.Count > MaxParticles - 60)
        {
            _particles.RemoveRange(0, _particles.Count - (MaxParticles - 60));
        }

        int dots = 10 + level * 2;
        int confetti = 8 + level * 2;
        AddGroup(center, dots, ParticleKind.Dot, level, 0);
        AddGroup(center, confetti, ParticleKind.Confetti, level, 0.04);

        HookLoop();
        InvalidateVisual();
    }

    private void AddGroup(Point center, int count, ParticleKind kind, int level, double delay)
    {
        for (int i = 0; i < count; i++)
        {
            double angle = _random.NextDouble() * Math.PI * 2;
            double speed = 85 + _random.NextDouble() * (120 + level * 10);
            double vx = Math.Cos(angle) * speed * 0.95;
            double vy = Math.Sin(angle) * speed * 0.75 - 30;
            // 卡片贴近屏幕顶部，向上的初速度不能太大，否则粒子一出来就被裁掉。
            vy = Math.Clamp(vy, -185, 260);

            _particles.Add(new Particle
            {
                Kind = kind,
                X = center.X + vx * 0.02,
                Y = center.Y + vy * 0.02,
                Vx = vx,
                Vy = vy,
                Delay = delay * _random.NextDouble(),
                Life = kind == ParticleKind.Confetti
                    ? 0.75 + _random.NextDouble() * 0.45
                    : 0.45 + _random.NextDouble() * 0.4,
                Size = kind == ParticleKind.Confetti
                    ? 3.2 + _random.NextDouble() * 2.8
                    : 1.8 + _random.NextDouble() * 2.0,
                Gravity = kind == ParticleKind.Confetti ? 460 : 380,
                Drag = kind == ParticleKind.Confetti ? 1.8 : 2.2,
                Rotation = _random.NextDouble() * Math.PI * 2,
                RotSpeed = (_random.NextDouble() - 0.5) * 10,
                Seed = _random.NextDouble(),
                Color = Palette[_random.Next(Palette.Length)]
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
            double damping = Math.Exp(-p.Drag * dt);
            p.Vx *= damping;
            p.Vy = p.Vy * damping + p.Gravity * dt;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            if (p.Kind == ParticleKind.Confetti)
            {
                p.X += Math.Sin(p.Age * 7.0 + p.Seed * 6.283) * 16 * dt;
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
            double alpha = t < 0.7 ? 1 : Math.Max(0, (1 - t) / 0.3);
            var brush = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), p.Color.R, p.Color.G, p.Color.B));
            brush.Freeze();

            if (p.Kind == ParticleKind.Dot)
            {
                double radius = p.Size * (1 - 0.4 * t);
                dc.DrawEllipse(brush, null, new Point(p.X, p.Y), radius, radius);
            }
            else
            {
                double flip = Math.Abs(Math.Cos(p.Rotation * 1.3 + p.Seed * 6.283));
                double width = p.Size * 1.6 * (0.3 + 0.7 * flip);
                double height = p.Size * 0.8;
                dc.PushTransform(new RotateTransform(p.Rotation * 180 / Math.PI, p.X, p.Y));
                dc.DrawRoundedRectangle(
                    brush, null, new Rect(p.X - width / 2, p.Y - height / 2, width, height), 1, 1);
                dc.Pop();
            }
        }
    }
}
