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
        public int Place;
        public int LastAttacker = -1;
        public Vector3 Position;
    }

    sealed class Orb
    {
        public int CreepTeam;
        public int Place;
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
    const int SampleMs = 500;
    const int SightMs = 100;
    const int BlindMs = 900;
    const int BlindRetryMs = 1500;
    const int PostTries = 14;
    const float PostDepth = 250f;
    const float PostEye = 100f;
    const float ChestDrop = 20f;
    const int ChoiceMinMs = 1200;
    const int ChoiceMaxMs = 3000;

    readonly LaneDrillConfig _lane;
    readonly MapCleaner _cleaner;
    readonly int _level;
    readonly List<Creep> _creeps = new();
    readonly List<Orb> _orbs = new();
    readonly List<(long AtMs, int Team, int Place)> _spawns = new();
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
    int _fireWave;
    int _firePlayer;
    long _waveAtMs;
    long _nextSampleMs;
    int _widthSamples;
    long _nextSightMs;
    long _seenMs;
    bool _sight;
    int _sightChecks;
    int _sightClear;
    long _nextChoiceMs;
    bool _wantsHero;
    Creep? _waveTarget;
    int _heroChoices;
    int _creepChoices;
    float _widthSum;
    readonly List<CBaseEntity> _bodies = new();

    public LaneDrill(TrainerConfig config, CCitadelPlayerController player, FileLog log, TrainerUi ui, DrillSetup setup, MapCleaner cleaner)
        : base(config, player, log, ui, setup)
    {
        _lane = config.Lane;
        _cleaner = cleaner;
        _level = Array.FindIndex(setup.Kind.Options[1].Choices, c => c.Key == setup["level"]);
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

        Log.Line($"lane: geometry centre={_centre} myTower={_myTower} enemyTower={_enemyTower} start={_start} botPost={_botPost} bot={EntityText.Describe(bot)} towersFound={towers.Count} level={_level}");
    }

    protected override void Cleanup()
    {
        foreach (var creep in _creeps)
        {
            _cleaner.Forget(creep.Entity);
            if (EntityText.Safe(() => creep.Entity.IsValid)) creep.Entity.Remove();
        }
        Log.Line($"lane: bot frames orb={_fireOrb} creep={_fireCreep} wave={_fireWave} player={_firePlayer} choices hero={_heroChoices} creep={_creepChoices} damageToPlayer={_botDamage:F0} sight={_sightClear}/{_sightChecks} creepWidth={(_widthSamples == 0 ? 0f : _widthSum / _widthSamples):F0}/{_widthSamples} distance={(_bot != null && Pawn is { } me ? Vector3.Distance(_bot.Position, me.Position) : -1f):F0}");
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
            var ahead = i % 2 * InitialSpacing;
            Spawn(PlayerTeam, i, ahead, _lane.InitialDistance);
            Spawn(_enemyTeam, i, ahead, _lane.InitialDistance);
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
                _spawns.Add((now + _lane.RespawnDelayMs, creep.Team, creep.Place));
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
                Place = creep.Place,
                DeathMs = now,
                Position = creep.Position,
                BotContests = Random.NextDouble() < Level(_lane.BotContestChance),
                BotFromMs = now + Level(_lane.BotReactionMs),
            });
        }

        SampleWidth(now);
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
            var (_, team, place) = _spawns[i];
            _spawns.RemoveAt(i);
            Spawn(team, place);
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
        UpdateSight(now, pawn);
        if (now >= _nextPostMs)
        {
            _nextPostMs = now + Random.Next(BotPostMinMs, BotPostMaxMs);
            _seenMs = now;
            _botPost = PickPost(pawn);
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
            else
            {
                if (now >= _nextErrorMs)
                {
                    _nextErrorMs = now + ErrorIntervalMs;
                    var error = Level(_lane.BotAimError);
                    _aimError = new Vector3(Between(-error, error), Between(-error, error), Between(-error, error));
                }
                Choose(now, bot);
                var burst = now % (BurstOnMs + BurstOffMs) < BurstOnMs;
                if (_waveTarget is { } creep)
                {
                    aim = creep.Position + new Vector3(0f, 0f, LookHeight);
                    fire = burst;
                    if (fire) _fireWave++;
                }
                else
                {
                    aim = Chest(player) + _aimError;
                    fire = burst && _sight;
                    if (fire) _firePlayer++;
                }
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
            Bots.SetMoveInput(usercmd, pawn, _start + _side * StandInSide, aim, false);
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

    float PlaceOffset(int place)
    {
        var last = _lane.CreepsPerSide - 1;
        return last <= 0 ? 0f : (2f * place / last - 1f) * _lane.HalfWidth;
    }

    void Spawn(int team, int place, float ahead = 0f, float fromCentre = 0f)
    {
        var mine = team == PlayerTeam;
        var tower = mine ? _myTower : _enemyTower;
        var forward = mine ? _toEnemy : -_toEnemy;
        var side = _side * (PlaceOffset(place) + Between(-_lane.WidthJitter, _lane.WidthJitter));
        var position = fromCentre > 0f ? Ground(_centre - forward * (fromCentre + ahead) + side) : tower + forward * (_lane.SpawnAhead + ahead) + side;
        var creep = CNPC_Trooper.Create(position, team, TrooperType.Normal);
        if (creep == null)
        {
            Log.Line($"lane: trooper not created team={team} at {position}");
            return;
        }

        _cleaner.Keep(creep);
        creep.MoveTo(Ground(_centre - forward * _lane.FrontOffset + side));
        _creeps.Add(new Creep { Entity = creep, Index = creep.EntityIndex, Team = team, Place = place, Position = creep.Position });
        Note($"trooper {EntityText.Describe(creep)} team={team} place={place} at {creep.Position} left={_spawns.Count}");
    }

    void Choose(long now, CCitadelPlayerPawn bot)
    {
        var lost = _waveTarget != null && !_creeps.Contains(_waveTarget) || _wantsHero && !_sight;
        if (now < _nextChoiceMs && !lost) return;
        if (now >= _nextChoiceMs)
        {
            _nextChoiceMs = now + Random.Next(ChoiceMinMs, ChoiceMaxMs);
            _wantsHero = Random.NextDouble() < Level(_lane.BotHeroShare);
            if (_wantsHero) _heroChoices++;
            else _creepChoices++;
        }

        var eye = bot.EyePosition;
        _waveTarget = _wantsHero && _sight
            ? null
            : _creeps
                .Where(c => c.Team == PlayerTeam && Flat(c.Position - _centre).Length() < _lane.InitialDistance)
                .OrderBy(c => Vector3.DistanceSquared(c.Position, eye))
                .FirstOrDefault(c => Clear(eye, c.Position + new Vector3(0f, 0f, LookHeight)));
    }

    void UpdateSight(long now, CCitadelPlayerPawn pawn)
    {
        if (now < _nextSightMs || _bot == null) return;
        _nextSightMs = now + SightMs;
        _sight = Clear(_bot.EyePosition, Chest(pawn));
        _sightChecks++;
        if (_sight) _sightClear++;
        if (_sight || _seenMs == 0) _seenMs = now;
        else if (now - _seenMs > BlindMs) _nextPostMs = Math.Min(_nextPostMs, _seenMs + BlindRetryMs);
    }

    Vector3 PickPost(CCitadelPlayerPawn pawn)
    {
        var chest = Chest(pawn);
        var fallback = _botPost;
        for (var i = 0; i < PostTries; i++)
        {
            var post = Ground(_centre + _toEnemy * (_lane.BotBack + Between(-PostDepth, PostDepth)) + _side * Between(-BotSideRange, BotSideRange));
            if (Clear(post + new Vector3(0f, 0f, PostEye), chest)) return post;
            fallback = post;
        }
        return fallback;
    }

    static Vector3 Chest(CCitadelPlayerPawn pawn)
    {
        return pawn.EyePosition - new Vector3(0f, 0f, ChestDrop);
    }

    static bool Clear(Vector3 from, Vector3 to)
    {
        var trace = CGameTrace.Create();
        Trace.SimpleTrace(from, to, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
        return !trace.StartInSolid && trace.Fraction >= 1f;
    }

    void SampleWidth(long now)
    {
        if (now < _nextSampleMs) return;
        _nextSampleMs = now + SampleMs;
        foreach (var team in new[] { PlayerTeam, _enemyTeam })
        {
            var offsets = _creeps
                .Where(c => c.Team == team && Flat(c.Position - _centre).Length() < _lane.InitialDistance)
                .Select(c => Vector3.Dot(c.Position - _centre, _side)).ToList();
            if (offsets.Count < 3) continue;
            _widthSamples++;
            _widthSum += offsets.Max() - offsets.Min();
        }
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
        _spawns.Add((now + _lane.RespawnDelayMs, orb.CreepTeam, orb.Place));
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
