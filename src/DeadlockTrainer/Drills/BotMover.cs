using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class BotMover
{
    enum Maneuver
    {
        None,
        WallApproach,
        WallAir,
    }

    const InputButton DashButton = InputButton.Innate1;
    const InputButton JumpButtons = InputButton.Jump | InputButton.Mantle;
    const int JumpHoldMs = 150;
    const int DashHoldMs = 100;
    const int SlideHoldMs = 900;
    const int AirDashDelayMs = 350;
    const int SlideDelayMs = 650;
    const int DashSlideSegmentMs = 1700;
    const int WallApproachTimeoutMs = 1600;
    const int WallAirMinMs = 180;
    const int WallAirMaxMs = 450;
    const int ReturnSegmentMs = 900;
    const int ProbesPerLabel = 4;
    const float ArriveDistance = 50f;
    const float EdgeMargin = 40f;
    const float EdgeTolerance = 50f;
    const float NavSnapDistance = 60f;
    const float FloorTolerance = 50f;
    const float WallTraceHeight = 50f;
    const float WallTraceLength = 450f;
    const float WallMinDistance = 140f;
    const float WallJumpStartDistance = 190f;
    const float WallTouchDistance = 75f;
    const float WallOutsideAllowance = 170f;
    const float WallKickDistance = 380f;
    const float DashReach = 420f;
    const int PickTries = 14;

    readonly AimDrillConfig _config;
    readonly MoveLevel _level;
    readonly FileLog _log;
    readonly Vector3 _center;
    readonly float _radius;
    readonly Random _random = new();
    readonly List<Press> _presses = new();
    readonly List<Probe> _probes = new();
    readonly Dictionary<string, int> _probeCounts = new();

    Vector3 _target;
    long _segmentEndMs;
    long _holdTargetUntilMs;
    bool _returning;
    Maneuver _maneuver;
    Vector3 _wallPoint;
    Vector3 _wallNormal;
    long _maneuverStartMs;

    public BotMover(AimDrillConfig config, MoveLevel level, FileLog log)
    {
        _config = config;
        _level = level;
        _log = log;
        _center = new Vector3(config.ArenaX, config.ArenaY, config.ArenaZ);
        _radius = MathF.Max(150f, config.ArenaRadius);
        _target = _center;
    }

    public Vector3 Center => _center;

    public float Radius => _radius;

    public int Segments { get; private set; }

    public int Jumps { get; private set; }

    public int AirDashes { get; private set; }

    public int WallJumps { get; private set; }

    public int Slides { get; private set; }

    public int Returns { get; private set; }

    public int WallTries { get; private set; }

    public int WallApproaches { get; private set; }

    public Vector3 PickPoint(Vector3 playerPosition, Vector3? from = null, float minTravel = 0f)
    {
        for (var i = 0; i < PickTries; i++)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            var distance = MathF.Sqrt(_random.NextSingle()) * (_radius - EdgeMargin);
            var point = _center + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f) * distance;
            if (Flat(point - playerPosition).Length() < _config.MinPlayerDistance) continue;
            if (from.HasValue && Flat(point - from.Value).Length() < minTravel) continue;
            var nav = Nav.GetNearestPoint(point, NavSnapDistance);
            if (!nav.HasValue || MathF.Abs(nav.Value.Z - _center.Z) > FloorTolerance) continue;
            return nav.Value;
        }

        var away = Flat(_center - playerPosition);
        away = away.LengthSquared() < 1f ? Vector3.UnitX : Vector3.Normalize(away);
        return _center + away * MathF.Min(_radius * 0.5f, _config.MinPlayerDistance);
    }

    public void Apply(CCitadelUserCmdPB usercmd, CCitadelPlayerPawn bot, CCitadelPlayerPawn player)
    {
        var now = Environment.TickCount64;
        var position = bot.Position;
        var fromCenter = Flat(position - _center).Length();

        if (_maneuver == Maneuver.None && fromCenter > _radius + EdgeTolerance)
        {
            if (!_returning) BeginReturn(now, position);
        }
        else if (_returning && fromCenter < _radius - EdgeMargin)
        {
            _returning = false;
            _segmentEndMs = 0;
        }

        if (_maneuver != Maneuver.None) UpdateWallJump(now, bot, position);

        if (_maneuver == Maneuver.None && (now >= _segmentEndMs || (now >= _holdTargetUntilMs && Flat(position - _target).Length() < ArriveDistance)))
            NextSegment(now, bot, position, player.Position);

        RunProbes(now, bot);

        ulong buttons = 0;
        var jump = false;
        for (var i = _presses.Count - 1; i >= 0; i--)
        {
            var press = _presses[i];
            if (now >= press.EndMs)
            {
                _presses.RemoveAt(i);
                continue;
            }
            if (now < press.StartMs) continue;
            if ((press.Button & InputButton.Jump) != 0) jump = true;
            buttons |= (ulong)press.Button;
        }

        Bots.SetMoveInput(usercmd, bot, _target, player.EyePosition, jump);

        if (buttons == 0) return;
        usercmd.Base ??= new CBaseUserCmdPB();
        usercmd.Base.ButtonsPb ??= new CInButtonStatePB();
        usercmd.Base.ButtonsPb.Buttonstate1 |= buttons;
    }

    void BeginReturn(long now, Vector3 position)
    {
        Returns++;
        _returning = true;
        _holdTargetUntilMs = 0;
        _presses.Clear();
        var inward = Flat(_center - position);
        inward = inward.LengthSquared() < 1f ? Vector3.UnitX : Vector3.Normalize(inward);
        _target = _center - inward * (_radius * 0.4f);
        _segmentEndMs = now + ReturnSegmentMs;
    }

    void NextSegment(long now, CCitadelPlayerPawn bot, Vector3 position, Vector3 playerPosition)
    {
        Segments++;
        _returning = false;

        if (_level == MoveLevel.Hard)
        {
            if (_random.NextSingle() < _config.WallJumpChance && TryStartWallJump(now, position)) return;
            if (_random.NextSingle() < _config.DashSlideChance && bot.IsOnGround)
            {
                StartDashSlide(now, position);
                return;
            }
        }

        if (_random.NextSingle() < _config.TravelChance)
        {
            _target = PickPoint(playerPosition, position, _radius * 0.7f);
            _segmentEndMs = now + _config.TravelMaxMs;
        }
        else
        {
            _target = PickPoint(playerPosition, position, 120f);
            _segmentEndMs = now + _random.Next(_config.SegmentMinMs, Math.Max(_config.SegmentMinMs + 1, _config.SegmentMaxMs));
        }

        if (_level == MoveLevel.Easy || !bot.IsOnGround) return;
        if (_random.NextSingle() >= _config.JumpChance) return;

        Jumps++;
        Schedule(JumpButtons, now, JumpHoldMs);
        AddProbe("jump", now, now + 250);
        if (_random.NextSingle() >= _config.AirDashChance) return;

        AirDashes++;
        _target = InwardPoint(position, DashReach);
        _segmentEndMs = Math.Max(_segmentEndMs, now + AirDashDelayMs + 500);
        Schedule(DashButton, now + AirDashDelayMs, DashHoldMs);
        AddProbe("airdash", now + AirDashDelayMs, now + AirDashDelayMs + 180);
    }

    void StartDashSlide(long now, Vector3 position)
    {
        Slides++;
        var delay = Math.Max(0, _config.DashJumpDelayMs);
        _target = InwardPoint(position, _radius * 2f);
        _segmentEndMs = now + delay + DashSlideSegmentMs;
        _holdTargetUntilMs = _segmentEndMs;
        Schedule(DashButton, now, DashHoldMs);
        Schedule(JumpButtons, now + delay, JumpHoldMs);
        Schedule(InputButton.Duck, now + delay + SlideDelayMs, SlideHoldMs);
        AddProbe("dashjump", now, now + delay + 220);
        AddProbe("slide", now + delay + SlideDelayMs, now + delay + SlideDelayMs + 450);
    }

    bool TryStartWallJump(long now, Vector3 position)
    {
        WallTries++;
        var origin = position + new Vector3(0f, 0f, WallTraceHeight);
        for (var i = 0; i < 8; i++)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            var direction = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
            var trace = CGameTrace.Create();
            Trace.SimpleTrace(origin, origin + direction * WallTraceLength, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
            if (trace.StartInSolid || trace.Fraction >= 1f) continue;

            var distance = WallTraceLength * trace.Fraction;
            var normal = trace.HitNormal;
            if (distance < WallMinDistance || MathF.Abs(normal.Z) > 0.3f) continue;

            var hit = origin + direction * distance;
            if (Flat(hit - _center).Length() > _radius + WallOutsideAllowance) continue;

            WallApproaches++;
            _maneuver = Maneuver.WallApproach;
            _maneuverStartMs = now;
            _wallPoint = hit;
            _wallNormal = Vector3.Normalize(Flat(normal));
            _target = new Vector3(hit.X, hit.Y, position.Z);
            _segmentEndMs = now + WallApproachTimeoutMs;
            return true;
        }

        return false;
    }

    void UpdateWallJump(long now, CCitadelPlayerPawn bot, Vector3 position)
    {
        var toWall = Flat(_wallPoint - position).Length();
        if (_maneuver == Maneuver.WallApproach)
        {
            if (now - _maneuverStartMs > WallApproachTimeoutMs)
            {
                EndManeuver();
                return;
            }
            if (toWall > WallJumpStartDistance || !bot.IsOnGround) return;

            Jumps++;
            Schedule(JumpButtons, now, JumpHoldMs);
            _maneuver = Maneuver.WallAir;
            _maneuverStartMs = now;
            return;
        }

        var elapsed = now - _maneuverStartMs;
        if (elapsed < WallAirMinMs) return;
        if (toWall > WallTouchDistance && elapsed < WallAirMaxMs) return;

        WallJumps++;
        var kick = position + _wallNormal * WallKickDistance;
        var offset = Flat(kick - _center);
        if (offset.Length() > _radius - EdgeMargin) kick = _center + Vector3.Normalize(offset) * (_radius - EdgeMargin);
        _target = new Vector3(kick.X, kick.Y, _center.Z);
        _presses.Clear();
        Schedule(JumpButtons, now + 20, JumpHoldMs);
        AddProbe("walljump", now + 20, now + 220);
        _maneuver = Maneuver.None;
        _segmentEndMs = now + 800;
    }

    void EndManeuver()
    {
        _maneuver = Maneuver.None;
        _segmentEndMs = 0;
    }

    Vector3 InwardPoint(Vector3 position, float reach)
    {
        var offset = Flat(position - _center);
        Vector3 direction;
        if (offset.Length() < 120f)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            direction = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
        }
        else
        {
            var inward = -Vector3.Normalize(offset);
            var turn = (_random.NextSingle() * 2f - 1f) * 0.7f;
            direction = new Vector3(inward.X * MathF.Cos(turn) - inward.Y * MathF.Sin(turn), inward.X * MathF.Sin(turn) + inward.Y * MathF.Cos(turn), 0f);
        }

        var point = position + direction * reach;
        var fromCenter = Flat(point - _center);
        if (fromCenter.Length() > _radius - EdgeMargin) point = _center + Vector3.Normalize(fromCenter) * (_radius - EdgeMargin);
        return new Vector3(point.X, point.Y, _center.Z);
    }

    void AddProbe(string label, long startMs, long checkMs)
    {
        _probeCounts.TryGetValue(label, out var count);
        if (count >= ProbesPerLabel) return;
        _probeCounts[label] = count + 1;
        _probes.Add(new Probe(label, startMs, checkMs));
    }

    void RunProbes(long now, CCitadelPlayerPawn bot)
    {
        for (var i = _probes.Count - 1; i >= 0; i--)
        {
            var probe = _probes[i];
            if (!probe.Captured && now >= probe.StartMs)
            {
                probe.Captured = true;
                probe.Before = bot.AbsVelocity;
                probe.GroundBefore = bot.IsOnGround;
            }
            if (now < probe.CheckMs) continue;

            var after = bot.AbsVelocity;
            _log.Line($"move: {probe.Label} before={Flat(probe.Before).Length():F0}/{probe.Before.Z:F0} ground={probe.GroundBefore} after={Flat(after).Length():F0}/{after.Z:F0} ground={bot.IsOnGround}");
            _probes.RemoveAt(i);
        }
    }

    void Schedule(InputButton button, long startMs, int holdMs)
    {
        _presses.Add(new Press(button, startMs, startMs + holdMs));
    }

    static Vector3 Flat(Vector3 value)
    {
        return new Vector3(value.X, value.Y, 0f);
    }

    readonly record struct Press(InputButton Button, long StartMs, long EndMs);

    sealed class Probe
    {
        public readonly string Label;
        public readonly long StartMs;
        public readonly long CheckMs;
        public bool Captured;
        public bool GroundBefore;
        public Vector3 Before;

        public Probe(string label, long startMs, long checkMs)
        {
            Label = label;
            StartMs = startMs;
            CheckMs = checkMs;
        }
    }
}
