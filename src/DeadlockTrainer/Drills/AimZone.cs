using System.Drawing;
using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class AimZone
{
    const int OuterSegments = 24;
    const int InnerSegments = 16;
    const int DrawIntervalMs = 33;
    const int PickTries = 16;
    const int PickRetryMs = 300;
    const int StableMs = 200;
    const float Lift = 8f;
    const float InnerGap = 16f;
    const float ArriveDistance = 12f;
    const float MinTravel = 220f;
    const float EdgeMargin = 30f;
    const float FloorTolerance = 40f;
    const float BelowAllowance = 100f;
    const float AboveAllowance = 300f;
    const float SpeedMin = 180f;
    const float SpeedMax = 420f;
    const float SpeedJitter = 6f;
    const float SpeedBlend = 0.05f;
    const float DefaultSpeed = 270f;

    static readonly Color InColor = Color.FromArgb(255, 60, 235, 110);
    static readonly Color OutColor = Color.FromArgb(255, 150, 150, 150);

    readonly AimDrillConfig _config;
    readonly AimLocation _location;
    readonly float _radius;
    readonly float _reach;
    readonly Random _random = new();
    readonly List<CBeam> _outer = new();
    readonly List<CBeam> _inner = new();

    Vector3 _center;
    Vector3 _target;
    float _floorZ;
    float _lastSpeed;
    float _speedEstimate = DefaultSpeed;
    bool _hasTarget;
    long _lastMs;
    long _nextDrawMs;
    long _nextPickMs;
    long _stableSinceMs;

    public AimZone(AimDrillConfig config, AimLocation location)
    {
        _config = config;
        _location = location;
        _radius = MathF.Max(60f, config.ZoneRadius);
        _reach = MathF.Max(0f, location.Radius - _radius - EdgeMargin);
    }

    public bool Inside { get; private set; }

    public Vector3 Center => _center;

    public float Radius => _radius;

    public int Legs { get; private set; }

    public int PickFails { get; private set; }

    public float Speed => (_config.ZoneSpeed > 0f ? _config.ZoneSpeed : _speedEstimate) * MathF.Max(0.1f, _config.ZoneSpeedFactor);

    public void Create(Vector3 position)
    {
        Remove();
        var nav = Nav.GetNearestPoint(position, 120f);
        _center = nav ?? position;
        var offset = Flat(_center - _location.Center);
        if (offset.Length() > _reach) _center = _location.Center + Vector3.Normalize(offset) * _reach + new Vector3(0f, 0f, _center.Z - _location.Center.Z);
        _floorZ = _center.Z;
        _target = _center;
        _hasTarget = false;
        _lastMs = Environment.TickCount64;

        Inside = false;
        Paint(OutColor);
    }

    public void Update(long now, bool moving, CCitadelPlayerPawn? player)
    {
        var elapsed = Math.Clamp(now - _lastMs, 0, 100);
        _lastMs = now;

        if (player != null)
        {
            var position = player.Position;
            SampleSpeed(now, player);
            var inside = Flat(position - _center).Length() <= _radius && position.Z > _center.Z - BelowAllowance && position.Z < _center.Z + AboveAllowance;
            if (inside != Inside)
            {
                Inside = inside;
                Paint(inside ? InColor : OutColor);
            }
        }

        if (moving)
        {
            if (!_hasTarget && now >= _nextPickMs) PickTarget(now);
            if (_hasTarget)
            {
                var leg = _target - _center;
                var distance = leg.Length();
                var step = Speed * elapsed / 1000f;
                if (distance <= MathF.Max(step, ArriveDistance))
                {
                    _center = _target;
                    _hasTarget = false;
                }
                else
                {
                    _center += leg / distance * step;
                }
            }
        }

        if (now < _nextDrawMs) return;
        _nextDrawMs = now + DrawIntervalMs;
        Place(_outer, Ring(_radius, OuterSegments));
        Place(_inner, Ring(_radius - InnerGap, InnerSegments));
    }

    public void Remove()
    {
        if (_outer.Count > 0) CBeam.RemoveAll(_outer);
        if (_inner.Count > 0) CBeam.RemoveAll(_inner);
    }

    void PickTarget(long now)
    {
        for (var i = 0; i < PickTries; i++)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            var distance = MathF.Sqrt(_random.NextSingle()) * _reach;
            var point = new Vector3(_location.Center.X + MathF.Cos(angle) * distance, _location.Center.Y + MathF.Sin(angle) * distance, _floorZ);
            if (Flat(point - _center).Length() < MinTravel) continue;

            var nav = Nav.GetNearestPoint(point, 50f);
            if (!nav.HasValue || MathF.Abs(nav.Value.Z - _floorZ) > FloorTolerance) continue;
            if (!Nav.Raycast(_center, nav.Value, out _)) continue;

            _target = nav.Value;
            _hasTarget = true;
            Legs++;
            return;
        }

        PickFails++;
        _nextPickMs = now + PickRetryMs;
    }

    void SampleSpeed(long now, CCitadelPlayerPawn player)
    {
        var speed = Flat(player.AbsVelocity).Length();
        var stable = player.IsOnGround && speed > SpeedMin && speed < SpeedMax && MathF.Abs(speed - _lastSpeed) < SpeedJitter;
        _lastSpeed = speed;
        if (!stable)
        {
            _stableSinceMs = 0;
            return;
        }

        if (_stableSinceMs == 0) _stableSinceMs = now;
        if (now - _stableSinceMs >= StableMs) _speedEstimate += (speed - _speedEstimate) * SpeedBlend;
    }

    List<Vector3> Ring(float radius, int count)
    {
        var points = new List<Vector3>(count);
        for (var i = 0; i < count; i++)
        {
            var angle = MathF.Tau * i / count;
            points.Add(new Vector3(_center.X + MathF.Cos(angle) * radius, _center.Y + MathF.Sin(angle) * radius, _center.Z + Lift));
        }
        return points;
    }

    void Paint(Color color)
    {
        Remove();
        _outer.AddRange(CBeam.CreatePolyline(Ring(_radius, OuterSegments), 7f, color, true));
        _inner.AddRange(CBeam.CreatePolyline(Ring(_radius - InnerGap, InnerSegments), 3f, color, true));
    }

    static void Place(List<CBeam> beams, List<Vector3> points)
    {
        for (var i = 0; i < beams.Count && i < points.Count; i++)
            beams[i].SetEndpoints(points[i], points[(i + 1) % points.Count]);
    }

    static Vector3 Flat(Vector3 value)
    {
        return new Vector3(value.X, value.Y, 0f);
    }
}
