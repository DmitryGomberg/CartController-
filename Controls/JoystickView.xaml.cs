using PlkControl.Services;

namespace PlkControl.Controls;

/// <summary>
/// Виртуальный джойстик с 7 зонами (ТЗ п.5.1, п.5.2).
/// Разбивка по углу (0° = восток, против часовой стрелки):
///   Восток: -22.5..22.5°, Вправо(полн.): 22.5..45°,
///   Вправо(мал.): 45..67.5°, Вперёд: 67.5..112.5°,
///   Влево(мал.): 112.5..135°, Влево(полн.): 135..157.5°,
///   Запад: 157.5..202.5°, юг не задействован.
/// </summary>
public partial class JoystickView : ContentView
{
    public event Action<JoystickZone>? ZoneChanged;

    private const float Radius = 130f;
    private const float KnobRadius = 34f;
    private const float DeadZoneRatio = 0.22f;

    private readonly JoystickDrawable _drawable;
    private JoystickZone _currentZone = JoystickZone.None;

    public JoystickView()
    {
        InitializeComponent();
        _drawable = new JoystickDrawable(Radius, KnobRadius);
        Canvas.Drawable = _drawable;
    }

    private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        switch (e.StatusType)
        {
            case GestureStatus.Running:
                UpdateKnob((float)e.TotalX, (float)e.TotalY);
                break;
            case GestureStatus.Completed:
            case GestureStatus.Canceled:
                ResetToCenter();
                break;
        }
    }

    private void UpdateKnob(float dx, float dy)
    {
        var distance = MathF.Sqrt(dx * dx + dy * dy);
        var maxDistance = Radius - KnobRadius;

        if (distance > maxDistance && distance > 0)
        {
            var scale = maxDistance / distance;
            dx *= scale;
            dy *= scale;
            distance = maxDistance;
        }

        _drawable.KnobOffset = new PointF(dx, dy);
        Canvas.Invalidate();

        SetZone(ResolveZone(dx, dy, distance, maxDistance));
    }

    private void ResetToCenter()
    {
        _drawable.KnobOffset = PointF.Zero;
        Canvas.Invalidate();
        SetZone(JoystickZone.None);
    }

    private JoystickZone ResolveZone(float dx, float dy, float distance, float maxDistance)
    {
        if (distance < maxDistance * DeadZoneRatio)
            return JoystickZone.None;

        var angleRad = MathF.Atan2(-dy, dx);
        var angleDeg = angleRad * (180f / MathF.PI);
        if (angleDeg < 0) angleDeg += 360f;

        return angleDeg switch
        {
            >= 337.5f or < 22.5f => JoystickZone.East,
            >= 22.5f and < 45f => JoystickZone.NorthEast,
            >= 45f and < 67.5f => JoystickZone.NorthRightSlow,
            >= 67.5f and < 112.5f => JoystickZone.Up,
            >= 112.5f and < 135f => JoystickZone.NorthLeftSlow,
            >= 135f and < 157.5f => JoystickZone.NorthWest,
            >= 157.5f and < 202.5f => JoystickZone.West,
            _ => JoystickZone.None,
        };
    }

    private void SetZone(JoystickZone zone)
    {
        if (zone == _currentZone) return;
        _currentZone = zone;
        ZoneChanged?.Invoke(zone);
    }

    private sealed class JoystickDrawable : IDrawable
    {
        private readonly float _radius;
        private readonly float _knobRadius;
        public PointF KnobOffset { get; set; } = PointF.Zero;

        public JoystickDrawable(float radius, float knobRadius)
        {
            _radius = radius;
            _knobRadius = knobRadius;
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var cx = dirtyRect.Center.X;
            var cy = dirtyRect.Center.Y;

            canvas.FillColor = Color.FromArgb("#1F2024");
            canvas.FillCircle(cx, cy, _radius);

            canvas.StrokeColor = Color.FromArgb("#2A2B30");
            canvas.StrokeSize = 1;
            canvas.DrawCircle(cx, cy, _radius);

            float[] angles = { 22.5f, 45f, 67.5f, 112.5f, 135f, 157.5f, 202.5f, 337.5f };
            canvas.StrokeColor = Color.FromArgb("#34353B");
            canvas.StrokeSize = 1.5f;
            foreach (var angleDeg in angles)
            {
                var rad = angleDeg * MathF.PI / 180f;
                var ex = cx + _radius * MathF.Cos(rad);
                var ey = cy - _radius * MathF.Sin(rad);
                canvas.DrawLine(cx, cy, ex, ey);
            }

            canvas.FillColor = Color.FromArgb("#2BC7B0");
            canvas.FillCircle(cx + KnobOffset.X, cy + KnobOffset.Y, _knobRadius);
        }
    }
}
