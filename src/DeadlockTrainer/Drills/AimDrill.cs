using System.Numerics;
using System.Text.Json;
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
    const int DiagnosticEvents = 12;
    const float EscapeDistance = 330f;
    const float EscapeHeight = 450f;
    const float SpotOutsideAllowance = 250f;

    readonly TrainerConfig _config;
    readonly AimDrillConfig _aim;
    readonly CCitadelPlayerController _player;
    readonly ITimer _timer;
    readonly FileLog _log;
    readonly TrainerUi _ui;
    readonly SavedSpot _spot;
    readonly AimTarget _target;
    readonly AimMove _move;

    CCitadelPlayerPawn? _bot;
    BotMover? _mover;
    Phase _phase;
    bool _chatCountdown;
    int _playerSlot = -1;
    int _hudToken;
    int _botSlot = -1;
    int _botIndex = -1;
    int _playerIndex = -1;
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

    int _shots;
    int _hitShots;
    int _headshots;
    int _pelletHits;
    float _damage;

    public AimDrill(TrainerConfig config, CCitadelPlayerController player, ITimer timer, FileLog log, TrainerUi ui, SavedSpot spot, AimTarget target, AimMove move)
    {
        _config = config;
        _aim = config.Aim;
        _player = player;
        _timer = timer;
        _log = log;
        _ui = ui;
        _target = target;
        _move = move;

        var center = new Vector3(_aim.ArenaX, _aim.ArenaY, spot.Z);
        var outside = Vector3.Distance(new Vector3(spot.X, spot.Y, spot.Z), center) > _aim.ArenaRadius + SpotOutsideAllowance;
        _spot = outside ? config.MidSpot : spot;
        if (outside) _log.Line($"aim: saved spot {spot.Position} is outside the arena, using the mid spot");
    }

    public override string Name => "aim";

    public override int BotSlot => _botSlot;

    public override void Start()
    {
        var pawn = _player.GetHeroPawn() ?? throw new CommandException("Нет героя: сначала зайди в игру");
        _playerSlot = _player.Slot;
        _playerIndex = pawn.EntityIndex;

        pawn.TeleportWithView(_spot.Position, new Vector3(0f, _spot.Yaw, 0f));

        var mover = new BotMover(_aim, _move.Level, _log);
        var forward = EntityText.FlatForward(_spot.Yaw);
        var ahead = _spot.Position + forward * (_aim.MinPlayerDistance * 2f);
        var aheadOffset = new Vector3(ahead.X - mover.Center.X, ahead.Y - mover.Center.Y, 0f);
        var spawn = aheadOffset.Length() < mover.Radius - 60f
            ? Nav.GetNearestPoint(new Vector3(ahead.X, ahead.Y, mover.Center.Z), 120f) ?? mover.PickPoint(_spot.Position)
            : mover.PickPoint(_spot.Position);

        Bots.SetAiEnabled(false);
        var team = pawn.TeamNum == 2 ? 3 : 2;
        var bot = Bots.Add(_target.Hero, team, spawn, BotDifficulty.Hard, assignLane: false)
                  ?? throw new CommandException($"Не удалось создать бота: {_target.Name}");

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
        _ui.SetHud(_playerSlot, "stats", $"{_target.Name} | {_move.Name}");
        IsRunning = true;
        UpdateCountdown(now);

        _log.Line($"aim: start hero={_target.Key} move={_move.Key} bot={EntityText.Describe(bot)} slot={_botSlot} player#{_playerIndex} spot={_spot.Position} spawn={spawn} center={mover.Center} radius={mover.Radius} duration={_aim.DurationSeconds} panels={!_chatCountdown}");
    }

    public override void Stop(string reason)
    {
        if (!IsRunning) return;
        IsRunning = false;

        var now = Environment.TickCount64;
        var started = _phase == Phase.Running;
        var seconds = started ? (Math.Min(now, _endMs) - _startMs) / 1000f : 0f;
        var accuracy = _shots > 0 ? 100f * _hitShots / _shots : 0f;
        var headRate = _hitShots > 0 ? 100f * _headshots / _hitShots : 0f;

        if (started && _aim.InfiniteAmmo) Server.ExecuteCommand("sv_infinite_ammo 0");

        _log.Line($"aim: stop reason={reason} hero={_target.Key} move={_move.Key} started={started} seconds={seconds:F1} shots={_shots} hitShots={_hitShots} head={_headshots} pellets={_pelletHits} damage={_damage:F0} usercmdCalls={_usercmdCalls} segments={_mover?.Segments} jumps={_mover?.Jumps} airDashes={_mover?.AirDashes} wallTries={_mover?.WallTries} wallApproaches={_mover?.WallApproaches} wallJumps={_mover?.WallJumps} slides={_mover?.Slides} returns={_mover?.Returns} escapes={_escapes}");

        _ui.SetHud(_playerSlot, "countdown", "");
        if (started && reason != "unload")
        {
            SaveResult(reason, seconds, accuracy, headRate);
            _ui.SetHud(_playerSlot, "timer", reason == "time" ? "Время вышло" : "Остановлено");
            _ui.SetHud(_playerSlot, "stats", StatsLine(accuracy));
            _ui.SetHud(_playerSlot, "result", $"{_target.Name}, {_move.Name} | точность {accuracy:F0}% | в голову {headRate:F0}% | урон {_damage:F0}");

            var slot = _playerSlot;
            var token = _hudToken;
            var ui = _ui;
            _timer.Once(Math.Max(1, _aim.ResultSeconds).Seconds(), () => ui.HideHud(slot, token));

            if (EntityText.Safe(() => _player.IsValid))
                Chat.PrintToChat(_player, $"[Trainer] Aim {_target.Key}/{_move.Key} {seconds:F0}s | shots {_shots} | hits {_hitShots} ({accuracy:F0}%) | headshots {_headshots} ({headRate:F0}%) | damage {_damage:F0}");
        }
        else
        {
            _ui.HideHud(_playerSlot, _hudToken);
        }

        if (_botSlot >= 0) Server.Kick(_botSlot);
        _bot = null;
        _mover = null;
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
        if (offset.Length() > _mover.Radius + EscapeDistance || MathF.Abs(position.Z - _mover.Center.Z) > EscapeHeight)
        {
            _escapes++;
            var playerPosition = _player.GetHeroPawn()?.Position ?? _spot.Position;
            _bot.Teleport(position: _mover.PickPoint(playerPosition), velocity: Vector3.Zero);
            if (_escapes <= 10) _log.Line($"aim: bot escaped to {position}, teleported back");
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
        if (!Counting) return;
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

        if (caster == _playerIndex || target == _playerIndex || cast == _playerIndex) _shots++;
    }

    public override void OnDamageMessage(CCitadelUserMessage_Damage message)
    {
        if (!Counting || message.EntindexAttacker != _playerIndex || message.EntindexVictim != _botIndex) return;
        if (message.HitgroupId == 1) _headshots++;
    }

    public override void OnBulletHitMessage(CCitadelUserMessage_BulletHit message)
    {
        if (!Counting || message.HitEntindex != _botIndex) return;
        _pelletHits++;
    }

    bool Counting => IsRunning && _phase == Phase.Running;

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
        return $"Выстрелы {_shots} | попадания {_hitShots} ({accuracy:F0}%) | в голову {_headshots}";
    }

    static string FormatTime(long ms)
    {
        var total = (int)Math.Ceiling(Math.Max(0, ms) / 1000.0);
        return $"{total / 60}:{total % 60:00}";
    }

    void SaveResult(string reason, float seconds, float accuracy, float headRate)
    {
        try
        {
            Directory.CreateDirectory(_config.DataDir);
            var line = JsonSerializer.Serialize(new
            {
                time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                drill = Name,
                reason,
                seconds = MathF.Round(seconds, 1),
                shots = _shots,
                hitShots = _hitShots,
                headshots = _headshots,
                pelletHits = _pelletHits,
                damage = MathF.Round(_damage),
                accuracy = MathF.Round(accuracy, 1),
                headRate = MathF.Round(headRate, 1),
                hero = _target.Key,
                move = _move.Key,
            });
            File.AppendAllText(Path.Combine(_config.DataDir, "results.jsonl"), line + Environment.NewLine);
        }
        catch (IOException e)
        {
            _log.Line("aim: result save failed: " + e.Message);
        }
    }
}
