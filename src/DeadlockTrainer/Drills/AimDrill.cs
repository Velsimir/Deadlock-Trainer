using System.Numerics;
using DeadworksManaged.Api;
using ITimer = DeadworksManaged.Api.ITimer;

namespace DeadlockTrainer.Drills;

public sealed class AimDrill : DrillBase
{
    enum Phase
    {
        Countdown,
        Running,
    }

    const int StaminaIntervalMs = 1000;
    const int HudIntervalMs = 200;
    const int GoLabelMs = 800;
    const int TraceIntervalMs = 3000;
    const int DiagnosticEvents = 12;
    const float EscapeDistance = 330f;
    const float EscapeBelow = 250f;
    const float EscapeAbove = 350f;
    const float SpotInsideMargin = 30f;
    const float SpotHeightAllowance = 100f;

    readonly TrainerConfig _config;
    readonly AimDrillConfig _aim;
    readonly CCitadelPlayerController _player;
    readonly ITimer _timer;
    readonly FileLog _log;
    readonly TrainerUi _ui;
    readonly SavedSpot _spot;
    readonly AimTarget _target;
    readonly AimMove _move;
    readonly AimLocation _location;

    CCitadelPlayerPawn? _bot;
    BotMover? _mover;
    AimZone? _zone;
    Phase _phase;
    bool _chatCountdown;
    int _playerSlot = -1;
    bool _standIn;
    int _hudToken;
    int _botSlot = -1;
    int _botIndex = -1;
    int _playerIndex = -1;
    int _playerHero;
    int _lastCount = -1;
    int _escapes;
    long _goMs;
    long _startMs;
    long _endMs;
    long _clearGoMs;
    long _nextHudMs;
    long _nextStaminaMs;
    int _diagnostics;
    int _usercmdCalls;
    long _lastFrameMs;
    long _nextTraceMs;
    long _lastInZoneMs;
    long _zoneMs;
    int _outsideShots;

    int _shots;
    int _hitShots;
    int _headshots;
    int _pelletHits;
    float _damage;

    public AimDrill(TrainerConfig config, CCitadelPlayerController player, ITimer timer, FileLog log, TrainerUi ui, SavedSpot spot, AimTarget target, AimMove move, AimLocation location)
    {
        _config = config;
        _aim = config.Aim;
        _player = player;
        _timer = timer;
        _log = log;
        _ui = ui;
        _target = target;
        _move = move;
        _location = location;

        var flat = new Vector2(spot.X - location.Center.X, spot.Y - location.Center.Y).Length();
        var outside = flat > location.Radius - SpotInsideMargin || spot.Z < location.MinZ - SpotHeightAllowance || spot.Z > location.MaxZ + SpotHeightAllowance;
        _spot = outside ? location.Spot : spot;
    }

    public override string Name => "aim";

    public override int BotSlot => _botSlot;

    public CCitadelPlayerController Player => _player;

    public SavedSpot Spot => _spot;

    public AimLocation Location => _location;

    public AimTarget Target => _target;

    public AimMove Move => _move;

    public bool StandIn => _standIn;

    public string StopReason { get; private set; } = "";

    public AimResult? Result { get; private set; }

    public AimResult? Best { get; private set; }

    public override void Start()
    {
        var pawn = _player.GetHeroPawn() ?? throw new CommandException(L.T("Нет героя: сначала зайди в игру", "No hero: join the game first"));
        _playerSlot = _player.Slot;
        _standIn = _player.IsBot;
        _playerIndex = pawn.EntityIndex;
        _playerHero = (int)pawn.HeroID;

        pawn.TeleportWithView(_spot.Position, new Vector3(0f, _spot.Yaw, 0f));

        var mover = new BotMover(_aim, _location, _move.Level, _log);
        var forward = EntityText.FlatForward(_spot.Yaw);
        var ahead = _spot.Position + forward * (_aim.MinPlayerDistance * 2f);
        var aheadOffset = new Vector3(ahead.X - mover.Center.X, ahead.Y - mover.Center.Y, 0f);
        var spawn = aheadOffset.Length() < mover.Radius - 60f
            ? Nav.GetNearestPoint(new Vector3(ahead.X, ahead.Y, mover.Center.Z), 120f) ?? mover.PickPoint(_spot.Position)
            : mover.PickPoint(_spot.Position);

        Bots.SetAiEnabled(false);
        var team = pawn.TeamNum == 2 ? 3 : 2;
        var bot = Bots.Add(_target.Hero, team, spawn, BotDifficulty.Hard, assignLane: false)
                  ?? throw new CommandException(L.T("Не удалось создать бота: ", "Could not create the bot: ") + L.Stored(_target.Name));

        _bot = bot;
        _botIndex = bot.EntityIndex;
        _botSlot = EntityText.Safe(() => (int?)bot.Controller?.Slot) ?? -1;
        _mover = mover;

        var now = Environment.TickCount64;
        _phase = Phase.Countdown;
        _goMs = now + Math.Max(0, _aim.CountdownSeconds) * 1000L;
        _chatCountdown = !_ui.HasPanels(_playerSlot);
        _hudToken = _ui.ShowHud(_playerSlot);
        _ui.SetHud(_playerSlot, "timer", FormatTime(_aim.DurationSeconds * 1000L));
        _ui.SetHud(_playerSlot, "stats", $"{L.Stored(_location.Name)} | {L.Stored(_target.Name)} | {L.Stored(_move.Name)}");
        IsRunning = true;
        _lastFrameMs = now;

        if (_aim.ZoneEnabled && (_aim.ZoneOnLanes || !_location.UseNav))
        {
            _zone = new AimZone(_aim, _location);
            _zone.Create(_spot.Position);
        }
        UpdateCountdown(now);

        _log.Line($"aim: visuals zone={(_zone == null ? "off" : _zone.Center.ToString())} zoneRadius={_zone?.Radius}");
        _log.Line($"aim: start location={_location.Key} hero={_target.Key} move={_move.Key} player={_playerHero} bot={EntityText.Describe(bot)} slot={_botSlot} player#{_playerIndex} spot={_spot.Position} spawn={spawn} center={mover.Center} radius={mover.Radius} duration={_aim.DurationSeconds} panels={!_chatCountdown}");
    }

    public override void Stop(string reason)
    {
        if (!IsRunning) return;
        IsRunning = false;
        StopReason = reason;

        var now = Environment.TickCount64;
        var started = _phase == Phase.Running;
        var seconds = started ? (Math.Min(now, _endMs) - _startMs) / 1000f : 0f;
        var accuracy = _shots > 0 ? 100f * _hitShots / _shots : 0f;
        var headRate = _hitShots > 0 ? 100f * _headshots / _hitShots : 0f;

        if (started && _aim.InfiniteAmmo) Server.ExecuteCommand("sv_infinite_ammo 0");

        var zonePercent = _zone == null ? -1f : seconds > 0f ? Math.Clamp(_zoneMs / 10f / seconds, 0f, 100f) : 100f;

        _log.Line($"aim: stop reason={reason} location={_location.Key} hero={_target.Key} move={_move.Key} started={started} seconds={seconds:F1} shots={_shots} hitShots={_hitShots} head={_headshots} pellets={_pelletHits} damage={_damage:F0} usercmdCalls={_usercmdCalls} segments={_mover?.Segments} jumps={_mover?.Jumps} airDashes={_mover?.AirDashes} wallTries={_mover?.WallTries} wallApproaches={_mover?.WallApproaches} wallJumps={_mover?.WallJumps} slides={_mover?.Slides} returns={_mover?.Returns} escapes={_escapes}");
        _log.Line($"aim: stop nav paths={_mover?.NavPaths} fails={_mover?.NavFails} navJumps={_mover?.NavJumps} climbs={_mover?.Climbs} highestZ={_mover?.HighestZ:F0} stuck={_mover?.Stuck} bridgeGoals={_mover?.BridgeGoals} zone inside={zonePercent:F0}% legs={_zone?.Legs} pickFails={_zone?.PickFails} speed={_zone?.Speed:F0} outsideShots={_outsideShots}");

        _zone?.Remove();
        _ui.HideHud(_playerSlot, _hudToken);

        if (started && reason != "unload")
        {
            if (EntityText.Safe(() => _player.GetHeroPawn()) is { } own) _playerHero = (int)own.HeroID;
            var result = new AimResult(reason, seconds, _shots, _hitShots, _headshots, _pelletHits, _damage, accuracy, headRate, zonePercent, _outsideShots, _target.Key, _move.Key, _location.Key, _playerHero);
            Result = result;
            try
            {
                Best = ResultStore.Best(_config.DataDir, _location.Key, _target.Key, _move.Key);
                if (!_standIn) ResultStore.Append(_config.DataDir, result);
            }
            catch (IOException e)
            {
                _log.Line("aim: result store failed: " + e.Message);
            }

            if (_chatCountdown && EntityText.Safe(() => _player.IsValid))
                Chat.PrintToChat(_player, $"[Trainer] Aim {_location.Key}/{_target.Key}/{_move.Key} {seconds:F0}s | shots {_shots} | hits {_hitShots} ({accuracy:F0}%) | headshots {_headshots} ({headRate:F0}%){(zonePercent < 0f ? "" : $" | in zone {zonePercent:F0}%")}");
        }

        if (_botSlot >= 0) Server.Kick(_botSlot);
        _bot = null;
        _mover = null;
        _zone = null;
    }

    public override void OnGameFrame()
    {
        if (!IsRunning || _bot == null || _mover == null) return;
        if (!EntityText.Safe(() => _bot.IsValid))
        {
            Stop("bot-lost");
            return;
        }

        var max = _bot.MaxHealth;
        if (max > 0 && _bot.Health < max) _bot.Health = max;

        var now = Environment.TickCount64;
        var frameMs = Math.Clamp(now - _lastFrameMs, 0, 100);
        _lastFrameMs = now;
        if (_zone != null)
        {
            _zone.Update(now, _phase == Phase.Running, EntityText.Safe(() => _player.GetHeroPawn()));
            if (_zone.Inside)
            {
                _lastInZoneMs = now;
                if (_phase == Phase.Running) _zoneMs += frameMs;
            }
            _ui.SetHud(_playerSlot, "zone_in", _zone.Inside ? L.T("В ЗОНЕ", "IN THE ZONE") : "");
            _ui.SetHud(_playerSlot, "zone_out", _zone.Inside ? "" : L.T("ВНЕ ЗОНЫ — стрельба не засчитывается", "OUT OF THE ZONE — shots do not count"));
        }

        if (_phase == Phase.Countdown)
        {
            if (now >= _goMs) Begin(now);
            else UpdateCountdown(now);
            return;
        }

        if (now >= _endMs)
        {
            Stop("time");
            return;
        }

        var position = _bot.Position;
        var offset = new Vector3(position.X - _mover.Center.X, position.Y - _mover.Center.Y, 0f);
        if (offset.Length() > _mover.Radius + _mover.OutsideAllowance + EscapeDistance || position.Z < _location.MinZ - EscapeBelow || position.Z > _location.MaxZ + EscapeAbove)
        {
            _escapes++;
            var playerPosition = _player.GetHeroPawn()?.Position ?? _spot.Position;
            _bot.Teleport(position: _mover.PickPoint(playerPosition), velocity: Vector3.Zero);
            if (_escapes <= 10) _log.Line($"aim: bot escaped to {position}, teleported back");
        }

        if (now >= _nextTraceMs)
        {
            _nextTraceMs = now + TraceIntervalMs;
            _log.Line($"aim: trace bot={position.X:F0},{position.Y:F0},{position.Z:F0} fromCentre={offset.Length():F0} zone={_zone?.Center.X:F0},{_zone?.Center.Y:F0},{_zone?.Center.Z:F0} inside={_zone?.Inside} paths={_mover.NavPaths} fails={_mover.NavFails} stuck={_mover.Stuck}");
        }

        if (_aim.StaminaRefill > 0f && now >= _nextStaminaMs)
        {
            _nextStaminaMs = now + StaminaIntervalMs;
            _bot.SetStamina(_aim.StaminaRefill);
        }

        if (_clearGoMs != 0 && now >= _clearGoMs)
        {
            _clearGoMs = 0;
            _ui.SetHud(_playerSlot, "countdown", "");
        }

        if (now >= _nextHudMs)
        {
            _nextHudMs = now + HudIntervalMs;
            var accuracy = _shots > 0 ? 100f * _hitShots / _shots : 0f;
            _ui.SetHud(_playerSlot, "timer", FormatTime(_endMs - now));
            _ui.SetHud(_playerSlot, "stats", StatsLine(accuracy));
        }
    }

    public override void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
        if (!IsRunning || _phase != Phase.Running || _bot == null || _mover == null || args.PlayerSlot != _botSlot) return;
        var playerPawn = _player.GetHeroPawn();
        if (playerPawn == null) return;

        _usercmdCalls++;
        if (args.Usercmds == null) return;

        foreach (var usercmd in args.Usercmds)
            _mover.Apply(usercmd, _bot, playerPawn);
    }

    public override void OnTakeDamage(TakeDamageEvent args)
    {
        if (!CountingHits) return;
        var info = args.Info;
        if (info == null) return;
        if (EntityText.IndexOf(args.Entity) != _botIndex || EntityText.IndexOf(info.Attacker) != _playerIndex) return;

        _damage += info.Damage;
        if (info.CitadelDamageType == ECitadelDamageType.Bullet) _hitShots++;
    }

    public override void OnModifierEvent(ModifierEvent args)
    {
        if (!Counting || args.Event != EModifierEvent.GunFired) return;

        var caster = EntityText.IndexOf(args.Caster);
        var target = EntityText.IndexOf(args.Target);
        var cast = EntityText.IndexOf(args.CastEntity);
        if (_diagnostics < DiagnosticEvents)
        {
            _diagnostics++;
            _log.Line($"aim: GunFired caster={EntityText.Describe(args.Caster)} target={EntityText.Describe(args.Target)} castEntity={EntityText.Describe(args.CastEntity)}");
        }

        if (caster != _playerIndex && target != _playerIndex && cast != _playerIndex) return;
        if (InZone) _shots++;
        else _outsideShots++;
    }

    public override void OnDamageMessage(CCitadelUserMessage_Damage message)
    {
        if (!CountingHits || message.EntindexAttacker != _playerIndex || message.EntindexVictim != _botIndex) return;
        if (message.HitgroupId == 1) _headshots++;
    }

    public override void OnBulletHitMessage(CCitadelUserMessage_BulletHit message)
    {
        if (!CountingHits || message.HitEntindex != _botIndex) return;
        _pelletHits++;
    }

    bool Counting => IsRunning && _phase == Phase.Running;

    bool InZone => _zone == null || _zone.Inside;

    bool CountingHits => Counting && (InZone || Environment.TickCount64 - _lastInZoneMs <= _aim.ZoneHitGraceMs);

    void UpdateCountdown(long now)
    {
        var left = (int)Math.Ceiling((_goMs - now) / 1000.0);
        if (left == _lastCount || left <= 0) return;
        _lastCount = left;
        _ui.SetHud(_playerSlot, "countdown", left.ToString());
        if (_chatCountdown) Chat.PrintToChat(_player, $"[Trainer] {left}");
    }

    void Begin(long now)
    {
        _phase = Phase.Running;
        _startMs = now;
        _endMs = now + _aim.DurationSeconds * 1000L;
        _clearGoMs = now + GoLabelMs;
        if (_aim.InfiniteAmmo)
        {
            Server.ExecuteCommand("sv_cheats 1");
            Server.ExecuteCommand("sv_infinite_ammo 1");
        }
        _ui.SetHud(_playerSlot, "countdown", "GO!");
        if (_chatCountdown) Chat.PrintToChat(_player, "[Trainer] GO!");
        _log.Line("aim: go");
    }

    string StatsLine(float accuracy)
    {
        return L.T($"Выстрелы {_shots} | попадания {_hitShots} ({accuracy:F0}%) | в голову {_headshots}", $"Shots {_shots} | hits {_hitShots} ({accuracy:F0}%) | headshots {_headshots}");
    }

    static string FormatTime(long ms)
    {
        var total = (int)Math.Ceiling(Math.Max(0, ms) / 1000.0);
        return $"{total / 60}:{total % 60:00}";
    }
}
