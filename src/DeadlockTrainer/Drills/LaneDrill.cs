using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class LaneDrill : TimedDrill
{
    sealed class Creep
    {
        public required CNPC_Trooper Entity;
        public int Index;
        public int Team;
        public int LastAttacker = -1;
        public Vector3 Position;
    }

    sealed class Orb
    {
        public int CreepTeam;
        public long DeathMs;
        public Vector3 Position;
        public CBaseEntity? Entity;
        public bool BotContests;
        public long BotFromMs;
        public bool PlayerShot;
    }

    const string OrbName = "item_xp";
    const string TowerName = "npc_trooper_boss";
    const float LookHeight = 40f;
    const float OrbMatchDistance = 170f;
    const float OrbSearchRadius = 2500f;
    const float OrbMoveEpsilon = 2f;
    const int BotPostMinMs = 3000;
    const int BotPostMaxMs = 6000;
    const int BurstOnMs = 900;
    const int BurstOffMs = 1300;
    const int ErrorIntervalMs = 400;
    const float BotSideRange = 380f;
    const float StandInSide = 380f;
    const int TraceLimit = 400;
    const float InitialSpacing = 110f;
    const int WaveDelayMs = 1000;

    readonly LaneDrillConfig _lane;
    readonly MapCleaner _cleaner;
    readonly int _level;
    readonly bool _fight;
    readonly List<Creep> _creeps = new();
    readonly List<Orb> _orbs = new();
    readonly List<(long AtMs, int Team)> _spawns = new();
    readonly Dictionary<int, Vector3> _orbPositions = new();
    readonly HashSet<int> _movingOrbs = new();

    CCitadelPlayerPawn? _bot;
    int _botSlot = -1;
    int _botIndex = -1;
    int _enemyTeam;
    Vector3 _centre;
    Vector3 _toEnemy;
    Vector3 _side;
    Vector3 _myTower;
    Vector3 _enemyTower;
    Vector3 _start;
    Vector3 _botPost;
    long _nextPostMs;
    long _nextErrorMs;
    Vector3 _aimError;

    int _lastHits;
    int _securedByShot;
    int _securedAuto;
    int _deniedFromMe;
    int _denies;
    int _botSecured;
    int _enemyDeaths;
    int _myDeaths;
    int _deaths;
    int _souls;
    int _traced;
    bool _waveSent;
    float _botDamage;
    int _fireOrb;
    int _fireCreep;
    int _firePlayer;
    long _waveAtMs;
    readonly List<CBaseEntity> _bodies = new();

    public LaneDrill(TrainerConfig config, CCitadelPlayerController player, FileLog log, TrainerUi ui, DrillSetup setup, MapCleaner cleaner)
        : base(config, player, log, ui, setup)
    {
        _lane = config.Lane;
        _cleaner = cleaner;
        _level = Array.FindIndex(setup.Kind.Options[1].Choices, c => c.Key == setup["level"]);
        _fight = setup["fight"] == "on";
    }

    public override int BotSlot => _botSlot;

    protected override int DurationSeconds => _lane.DurationSeconds;

    protected override float Score => _lastHits + _securedByShot + 2 * _denies - _deniedFromMe - _deaths * _lane.DeathPenalty;

    protected override void Prepare(CCitadelPlayerPawn pawn)
    {
        var location = AimCatalog.FindLocation(Setup["lane"]) ?? throw new CommandException(L.T("Линии: yellow, blue, green", "Lanes: yellow, blue, green"));
        _centre = location.Center;
        _enemyTeam = PlayerTeam == 2 ? 3 : 2;

        var towers = Entities.ByDesignerName(TowerName).ToList();
        _myTower = Tower(towers, PlayerTeam);
        _enemyTower = Tower(towers, _enemyTeam);
        _toEnemy = Direction(_myTower, _enemyTower);
        _side = new Vector3(_toEnemy.Y, -_toEnemy.X, 0f);

        _start = Ground(_centre - _toEnemy * _lane.PlayerBack);
        Place(pawn, _start, YawOf(_toEnemy));

        _botPost = Ground(_centre + _toEnemy * _lane.BotBack);
        var hero = Enum.TryParse<Heroes>(_lane.BotHero, true, out var parsed) ? parsed : Heroes.Haze;
        var bot = Bots.Add(hero, _enemyTeam, _botPost, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException(L.T("Не удалось создать бота-соперника", "Could not create the enemy bot"));
        bot.Teleport(position: _botPost, velocity: Vector3.Zero);
        _bot = bot;
        _botIndex = bot.EntityIndex;
        _botSlot = EntityText.Safe(() => (int?)bot.Controller?.Slot) ?? -1;

        Log.Line($"lane: geometry centre={_centre} myTower={_myTower} enemyTower={_enemyTower} start={_start} botPost={_botPost} bot={EntityText.Describe(bot)} towersFound={towers.Count} level={_level} fight={_fight}");
    }

    protected override void Cleanup()
    {
        foreach (var creep in _creeps)
        {
            _cleaner.Forget(creep.Entity);
            if (EntityText.Safe(() => creep.Entity.IsValid)) creep.Entity.Remove();
        }
        Log.Line($"lane: bot frames orb={_fireOrb} creep={_fireCreep} player={_firePlayer} damageToPlayer={_botDamage:F0} distance={(_bot != null && Pawn is { } me ? Vector3.Distance(_bot.Position, me.Position) : -1f):F0}");
        foreach (var body in _bodies)
            if (EntityText.Safe(() => body.IsValid)) body.Remove();
        _bodies.Clear();
        _creeps.Clear();
        _orbs.Clear();
        _spawns.Clear();
        if (_botSlot >= 0) Server.Kick(_botSlot);
        _bot = null;
    }

    protected override void Warmup(long now, CCitadelPlayerPawn pawn)
    {
        if (_waveSent) return;
        if (_waveAtMs == 0) _waveAtMs = now + WaveDelayMs;
        if (now < _waveAtMs) return;
        _waveSent = true;
        for (var i = 0; i < _lane.CreepsPerSide; i++)
        {
            var side = (i - (_lane.CreepsPerSide - 1) / 2f) * InitialSpacing;
            var ahead = i % 2 * InitialSpacing;
            Spawn(PlayerTeam, side, ahead, _lane.InitialDistance);
            Spawn(_enemyTeam, side, ahead, _lane.InitialDistance);
        }
    }

    protected override void OnBegin(long now)
    {
        Note($"wave at go: mine={_creeps.Count(c => c.Team == PlayerTeam && EntityText.Safe(() => (bool?)c.Entity.IsValid) == true)} enemy={_creeps.Count(c => c.Team == _enemyTeam && EntityText.Safe(() => (bool?)c.Entity.IsValid) == true)}");
    }

    protected override void Tick(long now, CCitadelPlayerPawn pawn)
    {
        for (var i = _creeps.Count - 1; i >= 0; i--)
        {
            var creep = _creeps[i];
            if (EntityText.Safe(() => (bool?)(creep.Entity.IsValid && creep.Entity.IsAlive)) == true)
            {
                creep.Position = creep.Entity.Position;
                continue;
            }

            _creeps.RemoveAt(i);
            if (EntityText.Safe(() => (bool?)creep.Entity.IsValid) != true)
            {
                _cleaner.ForgetIndex(creep.Index);
                _spawns.Add((now + _lane.RespawnDelayMs, creep.Team));
                Note($"vanished team={creep.Team} at={creep.Position}");
                continue;
            }

            _cleaner.Forget(creep.Entity);
            _bodies.Add(creep.Entity);
            var enemy = creep.Team == _enemyTeam;
            if (enemy) _enemyDeaths++;
            else _myDeaths++;
            if (enemy && creep.LastAttacker == PlayerIndex) _lastHits++;
            Note($"death team={creep.Team} valid={EntityText.Safe(() => creep.Entity.IsValid)} lastAttacker={creep.LastAttacker} at={creep.Position} playerDistance={Vector3.Distance(creep.Position, pawn.Position):F0}");
            _orbs.Add(new Orb
            {
                CreepTeam = creep.Team,
                DeathMs = now,
                Position = creep.Position,
                BotContests = Random.NextDouble() < Level(_lane.BotContestChance),
                BotFromMs = now + Level(_lane.BotReactionMs),
            });
        }

        TrackOrbs();
        for (var i = _orbs.Count - 1; i >= 0; i--)
        {
            if (now - _orbs[i].DeathMs < _lane.OrbTimeoutMs) continue;
            Note($"orb timeout team={_orbs[i].CreepTeam} seen={_orbs[i].Entity != null}");
            Resolve(_orbs[i], now);
        }

        for (var i = _spawns.Count - 1; i >= 0; i--)
        {
            if (_spawns[i].AtMs > now) continue;
            var team = _spawns[i].Team;
            _spawns.RemoveAt(i);
            Spawn(team);
        }

        var max = pawn.MaxHealth;
        if (max > 0 && pawn.Health <= max * _lane.DeathHealthShare)
        {
            _deaths++;
            pawn.Health = max;
            pawn.TeleportWithView(_start, new Vector3(0f, YawOf(_toEnemy), 0f));
            Flash(false, L.T("ТЕБЯ УБИЛИ — возврат к вышке", "YOU DIED — back to the tower"));
        }

        HealFull(_bot);
        if (now >= _nextPostMs)
        {
            _nextPostMs = now + Random.Next(BotPostMinMs, BotPostMaxMs);
            _botPost = Ground(_centre + _toEnemy * _lane.BotBack + _side * Between(-BotSideRange, BotSideRange));
        }
    }

    public override void OnTakeDamage(TakeDamageEvent args)
    {
        if (!IsRunning) return;
        var info = args.Info;
        if (info == null) return;
        var victim = EntityText.IndexOf(args.Entity);
        var attacker = EntityText.IndexOf(info.Attacker);
        if (victim == PlayerIndex)
        {
            if (attacker == _botIndex) _botDamage += info.Damage;
            return;
        }

        foreach (var creep in _creeps)
        {
            if (creep.Index != victim) continue;
            creep.LastAttacker = attacker;
            return;
        }

        if (attacker != PlayerIndex) return;
        foreach (var orb in _orbs)
            if (orb.Entity != null && EntityText.IndexOf(orb.Entity) == victim) orb.PlayerShot = true;
    }

    public override void OnModifyCurrency(ModifyCurrencyEvent args)
    {
        if (!IsRunning || !Started || args.CurrencyType != ECurrencyType.EGold || args.Amount <= 0) return;
        var index = EntityText.IndexOf(args.Pawn);
        var mine = index == PlayerIndex;
        if (!mine && index != _botIndex) return;

        var now = Environment.TickCount64;
        if (args.Source is ECurrencySource.ELaneTrooperKill or ECurrencySource.EOrbLaneTrooper or ECurrencySource.EOrbDeny)
            Note($"souls {(mine ? "player" : "bot")} {args.Source} +{args.Amount}");
        switch (args.Source)
        {
            case ECurrencySource.ELaneTrooperKill:
                if (mine) _souls += args.Amount;
                break;
            case ECurrencySource.EOrbLaneTrooper:
                if (mine)
                {
                    _souls += args.Amount;
                    var orb = Oldest(_enemyTeam);
                    if (orb is { PlayerShot: true })
                    {
                        _securedByShot++;
                        Flash(true, L.T("СФЕРА ВЗЯТА", "ORB SECURED"));
                    }
                    else
                    {
                        _securedAuto++;
                    }
                    if (orb != null) Resolve(orb, now);
                }
                else
                {
                    _botSecured++;
                    if (Oldest(PlayerTeam) is { } lost) Resolve(lost, now);
                }
                break;
            case ECurrencySource.EOrbDeny:
                if (mine)
                {
                    _souls += args.Amount;
                    _denies++;
                    Flash(true, L.T("ДЕНАЙ", "DENIED"));
                    if (Oldest(PlayerTeam) is { } denied) Resolve(denied, now);
                }
                else
                {
                    _deniedFromMe++;
                    Flash(false, L.T("СФЕРУ ОТНЯЛИ", "ORB LOST"));
                    if (Oldest(_enemyTeam) is { } taken) Resolve(taken, now);
                }
                break;
        }
    }

    public override void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
        if (!IsRunning || args.Usercmds == null) return;
        if (args.PlayerSlot == _botSlot) DriveBot(args);
        else if (StandIn && args.PlayerSlot == PlayerSlot) DriveStandIn(args);
    }

    void DriveBot(ProcessUsercmdsEvent args)
    {
        var bot = _bot;
        var player = Pawn;
        if (bot == null || player == null || !EntityText.Safe(() => bot.IsValid)) return;

        var now = Environment.TickCount64;
        Vector3? aim = null;
        var fire = false;
        if (Started)
        {
            var orb = _orbs.FirstOrDefault(o => o.BotContests && o.Entity != null && now >= o.BotFromMs);
            if (orb != null)
            {
                aim = orb.Entity!.Position;
                fire = true;
                _fireOrb++;
            }
            else if (_creeps.FirstOrDefault(c => c.Team == PlayerTeam && EntityText.Safe(() => (int?)c.Entity.Health) <= Level(_lane.BotLastHitHealth)) is { } weak)
            {
                aim = weak.Position + new Vector3(0f, 0f, LookHeight);
                fire = true;
                _fireCreep++;
            }
            else if (_fight)
            {
                if (now >= _nextErrorMs)
                {
                    _nextErrorMs = now + ErrorIntervalMs;
                    var error = Level(_lane.BotAimError);
                    _aimError = new Vector3(Between(-error, error), Between(-error, error), Between(-error, error));
                }
                aim = player.EyePosition - new Vector3(0f, 0f, 20f) + _aimError;
                fire = now % (BurstOnMs + BurstOffMs) < BurstOnMs;
                if (fire) _firePlayer++;
            }
        }

        foreach (var usercmd in args.Usercmds)
        {
            Bots.SetMoveInput(usercmd, bot, _botPost, aim ?? player.EyePosition, false);
            if (fire) Press(usercmd, InputButton.Attack);
        }
    }

    void DriveStandIn(ProcessUsercmdsEvent args)
    {
        var pawn = Pawn;
        if (pawn == null) return;

        Vector3? aim = _orbs.FirstOrDefault(o => o.Entity != null)?.Entity!.Position;
        if (aim == null && _creeps.Where(c => c.Team == _enemyTeam).OrderBy(c => Vector3.DistanceSquared(c.Position, _start)).FirstOrDefault() is { } creep)
            aim = creep.Position + new Vector3(0f, 0f, LookHeight);

        foreach (var usercmd in args.Usercmds)
        {
            Bots.SetMoveInput(usercmd, pawn, _fight ? _start + _side * StandInSide : _start, aim, false);
            if (aim != null && Started) Press(usercmd, InputButton.Attack);
        }
    }

    protected override string StatsLine()
    {
        return L.T($"Добито {_lastHits} | сферы {_securedByShot}/{_enemyDeaths} | денаи {_denies}/{_myDeaths} | отнято {_deniedFromMe}", $"Last hits {_lastHits} | orbs {_securedByShot}/{_enemyDeaths} | denies {_denies}/{_myDeaths} | lost {_deniedFromMe}");
    }

    protected override IReadOnlyList<(string Label, string Value)> Rows()
    {
        var minutes = MathF.Max(1f, (Math.Min(Environment.TickCount64, EndMs) - StartMs) / 1000f) / 60f;
        return new List<(string, string)>
        {
            ("Счёт", $"{Score:F0}"),
            ("Добито лично", $"{_lastHits} из {_enemyDeaths}"),
            ("Сферы взяты выстрелом", $"{_securedByShot} из {_enemyDeaths}"),
            ("Сферы отняты ботом", $"{_deniedFromMe}"),
            ("Денаи", $"{_denies} из {_myDeaths}"),
            ("Души в минуту", $"{_souls / minutes:F0}"),
            ("Урон от бота", $"{_botDamage:F0}"),
            ("Смерти", $"{_deaths}"),
        };
    }

    void Spawn(int team, float? sideOffset = null, float ahead = 0f, float fromCentre = 0f)
    {
        var mine = team == PlayerTeam;
        var tower = mine ? _myTower : _enemyTower;
        var forward = mine ? _toEnemy : -_toEnemy;
        var side = _side * (sideOffset ?? Between(-_lane.SideSpread, _lane.SideSpread));
        var position = fromCentre > 0f ? Ground(_centre - forward * (fromCentre + ahead) + side) : tower + forward * (_lane.SpawnAhead + ahead) + side;
        var creep = CNPC_Trooper.Create(position, team, TrooperType.Normal);
        if (creep == null)
        {
            Log.Line($"lane: trooper not created team={team} at {position}");
            return;
        }

        _cleaner.Keep(creep);
        creep.MoveTo(Ground(_centre - forward * _lane.FrontOffset + side));
        _creeps.Add(new Creep { Entity = creep, Index = creep.EntityIndex, Team = team, Position = creep.Position });
        Note($"trooper {EntityText.Describe(creep)} team={team} at {creep.Position} left={_spawns.Count}");
    }

    void TrackOrbs()
    {
        _movingOrbs.Clear();
        List<CBaseEntity>? candidates = null;
        foreach (var entity in Entities.ByDesignerName(OrbName))
        {
            var position = entity.Position;
            if (Vector3.Distance(position, _centre) > OrbSearchRadius) continue;
            var index = entity.EntityIndex;
            if (!_orbPositions.TryGetValue(index, out var last) || Vector3.Distance(last, position) > OrbMoveEpsilon)
            {
                _movingOrbs.Add(index);
                (candidates ??= new List<CBaseEntity>()).Add(entity);
            }
            _orbPositions[index] = position;
        }

        if (candidates == null) return;
        foreach (var orb in _orbs)
        {
            if (orb.Entity != null) continue;
            orb.Entity = candidates
                .Where(c => _orbs.All(o => o.Entity == null || o.Entity.EntityIndex != c.EntityIndex))
                .Where(c => Flat(c.Position - orb.Position).Length() < OrbMatchDistance)
                .OrderBy(c => Vector3.DistanceSquared(c.Position, orb.Position))
                .FirstOrDefault();
        }
    }

    void Note(string text)
    {
        if (_traced++ < TraceLimit) Log.Line("lane: " + text);
    }

    Orb? Oldest(int creepTeam)
    {
        return _orbs.Where(o => o.CreepTeam == creepTeam).OrderBy(o => o.DeathMs).FirstOrDefault();
    }

    void Resolve(Orb orb, long now)
    {
        _orbs.Remove(orb);
        _spawns.Add((now + _lane.RespawnDelayMs, orb.CreepTeam));
    }

    Vector3 Tower(List<CBaseEntity> towers, int team)
    {
        var found = towers
            .Where(t => EntityText.Safe(() => (int?)t.TeamNum) == team)
            .OrderBy(t => Vector3.DistanceSquared(t.Position, _centre))
            .FirstOrDefault();
        if (found != null && Vector3.Distance(found.Position, _centre) < _lane.TowerDistance * 1.6f) return found.Position;
        return _centre + new Vector3(0f, team == 2 ? -_lane.TowerDistance : _lane.TowerDistance, 0f);
    }

    static Vector3 Ground(Vector3 point)
    {
        return Nav.GetNearestPoint(point, 250f) ?? point;
    }

    T Level<T>(T[] values)
    {
        return values[Math.Clamp(_level, 0, values.Length - 1)];
    }
}
