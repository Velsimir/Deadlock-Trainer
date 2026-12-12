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
    const int RouteTries = 4;
    const int NavJumpCooldownMs = 700;
    const int StuckCheckMs = 1000;
    const float StuckDistance = 35f;
    const float LevelProbeStep = 60f;
    const float LevelSnapDistance = 45f;
    const float LevelMerge = 30f;
    const float NavOutsideAllowance = 150f;
    const float NavArriveRadius = 40f;
    const float NavJumpDistance = 120f;
    const float NavMaxPathLength = 2800f;
    const float ClimbStartDistance = 170f;
    const float ClimbMinRise = 45f;
    const int ClimbPressMs = 220;
    const int ClimbCycleMs = 320;
    const int ClimbLogs = 12;
    const int RouteLogs = 10;

    readonly AimDrillConfig _config;
    readonly MoveLevel _level;
    readonly FileLog _log;
    readonly AimLocation _location;
    readonly bool _useNav;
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
    NavPathFollower? _follower;
    long _nextNavJumpMs;
    long _nextClimbPressMs;
    bool _routePending;
    long _climbLogMs;
    float _climbStartZ;
    int _climbLogs;
    long _stuckCheckMs;
    Vector3 _stuckFrom;

    public BotMover(AimDrillConfig config, AimLocation location, MoveLevel level, FileLog log)
    {
        _config = config;
        _location = location;
        _useNav = location.UseNav;
        _level = level;
        _log = log;
        _center = location.Center;
        _radius = location.Radius;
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

    public int NavPaths { get; private set; }

    public int NavFails { get; private set; }

    public int NavJumps { get; private set; }

    public int Stuck { get; private set; }

    public int BridgeGoals { get; private set; }

    public int Climbs { get; private set; }

    public float HighestZ { get; private set; } = float.MinValue;

    public float OutsideAllowance => _useNav ? NavOutsideAllowance : EdgeTolerance;

    public Vector3 PickPoint(Vector3 playerPosition, Vector3? from = null, float minTravel = 0f)
    {
        for (var i = 0; i < PickTries; i++)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            var distance = MathF.Sqrt(_random.NextSingle()) * (_radius - EdgeMargin);
            var point = _center + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f) * distance;
            if (Flat(point - playerPosition).Length() < _config.MinPlayerDistance) continue;
            if (from.HasValue && Flat(point - from.Value).Length() < minTravel) continue;
            var nav = _useNav ? PickLevel(point) : FloorPoint(point);
            if (nav.HasValue) return nav.Value;
        }

        var away = Flat(_center - playerPosition);
        away = away.LengthSquared() < 1f ? Vector3.UnitX : Vector3.Normalize(away);
        return _center + away * MathF.Min(_radius * 0.5f, _config.MinPlayerDistance);
    }

    Vector3? FloorPoint(Vector3 point)
    {
        var nav = Nav.GetNearestPoint(point, NavSnapDistance);
        return nav.HasValue && MathF.Abs(nav.Value.Z - _center.Z) <= FloorTolerance ? nav : null;
    }

    Vector3? PickLevel(Vector3 point)
    {
        var levels = new List<Vector3>();
        for (var z = _location.MinZ; z <= _location.MaxZ; z += LevelProbeStep)
        {
            var nav = Nav.GetNearestPoint(new Vector3(point.X, point.Y, z), LevelSnapDistance);
            if (!nav.HasValue) continue;
            var found = nav.Value;
            if (found.Z < _location.MinZ || found.Z > _location.MaxZ || Flat(found - point).Length() > LevelSnapDistance) continue;
            if (levels.Any(level => MathF.Abs(level.Z - found.Z) < LevelMerge)) continue;
            levels.Add(found);
        }

        if (levels.Count == 0) return null;
        var picked = levels.Count > 1 && _random.NextSingle() < _config.HighLevelChance
            ? levels.MaxBy(level => level.Z)
            : levels[_random.Next(levels.Count)];
        if (picked.Z > _center.Z + 150f) BridgeGoals++;
        return picked;
    }

    void ChooseGoal(Vector3 playerPosition, Vector3 position, float minTravel)
    {
        var tries = _useNav ? RouteTries : 1;
        for (var i = 0; i < tries; i++)
        {
            _target = PickPoint(playerPosition, position, minTravel);
            if (Route(position, i < tries - 1)) return;
        }
    }

    bool Route(Vector3 position, bool mustStayInside = true)
    {
        _follower = null;
        if (!_useNav) return true;

        _routePending = false;
        var start = Nav.GetNearestPoint(position, 150f);
        if (!start.HasValue)
        {
            _routePending = true;
            return true;
        }

        var path = Nav.FindPath(start.Value, _target, 0, false, true);
        if (path == null || (mustStayInside && !PathInside(path)))
        {
            NavFails++;
            if (NavFails <= RouteLogs) _log.Line($"move: route failed from={position.X:F0},{position.Y:F0},{position.Z:F0} start={start} goal={_target.X:F0},{_target.Y:F0},{_target.Z:F0} path={(path == null ? "none" : $"{path.Length:F0} via " + string.Join(" > ", path.Waypoints.Select(w => $"{w.Position.X:F0},{w.Position.Y:F0},{w.Position.Z:F0}")))}");
            return false;
        }

        NavPaths++;
        _follower = new NavPathFollower(path, NavArriveRadius);
        return true;
    }

    bool PathInside(NavPath path)
    {
        if (path.Length > NavMaxPathLength) return false;
        foreach (var waypoint in path.Waypoints.Skip(1))
        {
            var point = waypoint.Position;
            if (Flat(point - _center).Length() > _radius + NavOutsideAllowance - 40f) return false;
            if (point.Z < _location.MinZ - 60f || point.Z > _location.MaxZ + 80f) return false;
        }
        return true;
    }

    public void Apply(CCitadelUserCmdPB usercmd, CCitadelPlayerPawn bot, CCitadelPlayerPawn player)
    {
        var now = Environment.TickCount64;
        var position = bot.Position;
        var fromCenter = Flat(position - _center).Length();

        if (_useNav && now >= _stuckCheckMs)
        {
            if (_stuckCheckMs != 0 && _maneuver == Maneuver.None && Flat(position - _stuckFrom).Length() < StuckDistance)
            {
                Stuck++;
                _segmentEndMs = 0;
                _holdTargetUntilMs = 0;
            }
            _stuckCheckMs = now + StuckCheckMs;
            _stuckFrom = position;
        }

        if (_maneuver == Maneuver.None && fromCenter > _radius + OutsideAllowance)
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
        if (position.Z > HighestZ) HighestZ = position.Z;
        if (_climbLogMs != 0 && now >= _climbLogMs)
        {
            if (_climbLogs++ < ClimbLogs) _log.Line($"move: climb from z={_climbStartZ:F0} to z={position.Z:F0} ground={bot.IsOnGround} target={_target.Z:F0}");
            _climbLogMs = 0;
        }

        if (_routePending && _maneuver == Maneuver.None && bot.IsOnGround) Route(position);

        var steer = _target;
        if (_follower != null)
        {
            var next = _follower.Update(position);
            if (next.HasValue)
            {
                steer = next.Value;
                var climbing = steer.Z > position.Z + ClimbMinRise;
                if (climbing && Flat(steer - position).Length() < ClimbStartDistance)
                {
                    if (now >= _nextClimbPressMs)
                    {
                        _nextClimbPressMs = now + ClimbCycleMs;
                        Schedule(JumpButtons, now, ClimbPressMs);
                    }
                    if (_climbLogMs == 0)
                    {
                        Climbs++;
                        _climbLogMs = now + 2500;
                        _climbStartZ = position.Z;
                    }
                    _segmentEndMs = Math.Max(_segmentEndMs, now + 1500);
                }
                else if (bot.IsOnGround && now >= _nextNavJumpMs && _follower.ShouldJump(position, NavJumpDistance))
                {
                    NavJumps++;
                    _nextNavJumpMs = now + NavJumpCooldownMs;
                    Schedule(JumpButtons, now, JumpHoldMs);
                }
            }
            else
            {
                _follower = null;
            }
        }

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

        Bots.SetMoveInput(usercmd, bot, steer, player.EyePosition, jump);

        if (buttons == 0) return;
        usercmd.Base ??= new CBaseUserCmdPB();
        usercmd.Base.ButtonsPb ??= new CInButtonStatePB();
        usercmd.Base.ButtonsPb.Buttonstate1 |= buttons;
    }

    void BeginReturn(long now, Vector3 position)
    {
        Returns++;
        _returning = true;
        _follower = null;
        _holdTargetUntilMs = 0;
        _presses.Clear();
        var inward = Flat(_center - position);
        inward = inward.LengthSquared() < 1f ? Vector3.UnitX : Vector3.Normalize(inward);
        _target = _center - inward * (_radius * 0.4f);
        _segmentEndMs = now + ReturnSegmentMs;
        if (!_useNav) return;

        _target = Nav.GetNearestPoint(_center, 200f) ?? _center;
        _segmentEndMs = now + _config.TravelMaxMs;
        Route(position, false);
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
            ChooseGoal(playerPosition, position, _radius * 0.7f);
            _segmentEndMs = now + (_useNav ? _config.TravelMaxMs * 2 : _config.TravelMaxMs);
        }
        else
        {
            ChooseGoal(playerPosition, position, 120f);
            _segmentEndMs = now + _random.Next(_config.SegmentMinMs, Math.Max(_config.SegmentMinMs + 1, _config.SegmentMaxMs));
        }

        if (_level == MoveLevel.Easy || !bot.IsOnGround) return;
        if (_random.NextSingle() >= _config.JumpChance) return;

        Jumps++;
        Schedule(JumpButtons, now, JumpHoldMs);
        AddProbe("jump", now, now + 250);
        if (_random.NextSingle() >= _config.AirDashChance) return;

        AirDashes++;
        _follower = null;
        _routePending = false;
        _target = InwardPoint(position, DashReach);
        _segmentEndMs = Math.Max(_segmentEndMs, now + AirDashDelayMs + 500);
        Schedule(DashButton, now + AirDashDelayMs, DashHoldMs);
        AddProbe("airdash", now + AirDashDelayMs, now + AirDashDelayMs + 180);
    }

    void StartDashSlide(long now, Vector3 position)
    {
        Slides++;
        var delay = Math.Max(0, _config.DashJumpDelayMs);
        _follower = null;
        _routePending = false;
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
            _follower = null;
            _routePending = false;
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
        _follower = null;
        _routePending = false;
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
