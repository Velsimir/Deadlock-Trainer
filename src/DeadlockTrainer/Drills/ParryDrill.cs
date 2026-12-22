using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class ParryDrill : TimedDrill
{
    enum Mode
    {
        Heavy,
        Sound,
        Feint,
        Spell,
    }

    enum SpellState
    {
        Idle,
        Telegraph,
        Flying,
    }

    sealed class Caster
    {
        public required SpellConfig Spell;
        public Heroes Hero;
        public CCitadelPlayerPawn? Pawn;
        public int Slot = -1;
        public int Index = -1;
        public long ReadyMs;
        public Vector3 Post;
        public int Casts;
        public int Parried;
        public int Hits;
        public int Missed;
        public long FlightMs;
    }

    const string ParryAbility = "melee_parry";
    const int ParryPressMs = 150;
    const int SeatWarmupMs = 1500;
    const int SeatRetryMs = 600;
    const int RetireDelayMs = 500;
    const int StandInSpellParryMs = 100;
    const int AbilityPressMs = 250;
    const int HeavyConfirmMs = 450;
    const int SwingResolveMs = 350;
    const int SwingTimeoutMs = 2500;
    const int StandInSwingMs = 4000;
    const float OrbitDegreesPerSecond = 35f;
    const float SightHeight = 60f;
    const float NavTolerance = 90f;
    const float HeightTolerance = 140f;

    readonly ParryDrillConfig _parry;
    readonly Mode _mode;
    readonly int _level;
    readonly List<Caster> _casters = new();
    readonly Queue<Caster> _bench = new();
    long _nextSeatMs;
    Caster? _retiring;
    long _retireAtMs;
    int _enemyTeam;
    readonly List<int> _reactions = new();
    readonly ArenaVisuals _circle = new();

    CCitadelPlayerPawn? _bot;
    int _botSlot = -1;
    int _botIndex = -1;
    Vector3 _spot;
    Vector3 _forward;
    Vector3 _botPost;
    long _parryStartMs;
    int _parryPresses;

    bool _attackOpen;
    long _attackStartMs;
    long _pressUntilMs;
    long _nextAttackMs;
    int _attacks;
    int _parried;
    int _hits;
    int _dodged;

    int _swingStage;
    long _swingFirstMs;
    long _resolveAtMs;
    bool _botParries;
    long _botParryAtMs;
    bool _landedThisSwing;
    bool _caughtThisSwing;
    int _swings;
    int _landed;
    int _steered;
    int _caught;
    int _whiffs;
    long _standNextMs;
    long _standHoldUntilMs;

    SpellState _spellState;
    Caster? _caster;
    Caster? _lastCaster;
    long _castMs;
    long _nextCastMs;
    bool _gaveItem;
    bool _outsideShown;
    int _missed;

    public ParryDrill(TrainerConfig config, CCitadelPlayerController player, FileLog log, TrainerUi ui, DrillSetup setup)
        : base(config, player, log, ui, setup)
    {
        _parry = config.Parry;
        _mode = setup["mode"] switch
        {
            "sound" => Mode.Sound,
            "feint" => Mode.Feint,
            "spell" => Mode.Spell,
            _ => Mode.Heavy,
        };
        _level = Array.FindIndex(setup.Kind.Options[1].Choices, c => c.Key == setup["level"]);
    }

    public override int BotSlot => _botSlot;

    protected override int DurationSeconds => _parry.DurationSeconds;

    protected override float Score => _mode switch
    {
        Mode.Feint => _landed + _steered - _caught,
        _ => _parried - _hits,
    };

    protected override void Prepare(CCitadelPlayerPawn pawn)
    {
        var enemyTeam = PlayerTeam == 2 ? 3 : 2;
        if (_mode == Mode.Spell)
        {
            PrepareSpells(pawn, enemyTeam);
            return;
        }

        var spot = Config.MidSpot;
        _spot = spot.Position;
        _forward = EntityText.FlatForward(spot.Yaw);
        Place(pawn, _spot, spot.Yaw);

        _botPost = _spot + _forward * _parry.AttackDistance;
        var hero = Enum.TryParse<Heroes>(_parry.AttackerHero, true, out var parsed) ? parsed : Heroes.Atlas;
        var bot = Bots.Add(hero, enemyTeam, _botPost, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException(L.T("Не удалось создать бота", "Could not create the bot"));
        bot.Teleport(position: _botPost, velocity: Vector3.Zero);
        _bot = bot;
        _botIndex = bot.EntityIndex;
        _botSlot = EntityText.Safe(() => (int?)bot.Controller?.Slot) ?? -1;
        Log.Line($"parry: mode={_mode} level={_level} bot={EntityText.Describe(bot)} slot={_botSlot} hideBy={_parry.HideBy}");
    }

    void PrepareSpells(CCitadelPlayerPawn pawn, int enemyTeam)
    {
        var location = AimCatalog.FindLocation(_parry.SpellLocation) ?? AimCatalog.Locations[0];
        _spot = Nav.GetNearestPoint(location.Center, 200f) ?? location.Center;
        _forward = new Vector3(0f, 1f, 0f);
        Place(pawn, _spot, 90f);
        _circle.Create(new AimLocation("circle", "", "", _spot, _parry.CircleRadius, _spot.Z - 100f, _spot.Z + 200f, new SavedSpot(), false));

        foreach (var spell in _parry.Spells.DistinctBy(s => (s.Hero.ToLowerInvariant(), s.Button)))
        {
            if (!Enum.TryParse<Heroes>(spell.Hero, true, out var hero) || spell.Button is < 1 or > 4)
            {
                Log.Line($"parry: spell skipped hero={spell.Hero} button={spell.Button}");
                continue;
            }

            _casters.Add(new Caster { Spell = spell, Hero = hero });
        }

        _enemyTeam = enemyTeam;
        var now = Environment.TickCount64;
        foreach (var caster in _casters)
            if (Seated >= _parry.MaxCasters || !Seat(caster, now)) _bench.Enqueue(caster);

        if (Seated == 0) throw new CommandException(L.T("Нет ни одной способности в Parry.Spells", "Parry.Spells has no abilities"));
        Log.Line($"parry: mode=Spell level={_level} centre={_spot} spells={_casters.Count} seated={Seated} bench={_bench.Count} [{string.Join(", ", _casters.Select(c => c.Spell.Hero + ":" + c.Spell.Button))}]");
    }

    int Seated => _casters.Count(c => c.Pawn != null);

    bool Seat(Caster caster, long now)
    {
        var post = RingPoint(Level(_parry.SpellDistance));
        var bot = Bots.Add(caster.Hero, _enemyTeam, post, BotDifficulty.Hard, assignLane: false);
        if (bot == null) return false;
        bot.Teleport(position: post, velocity: Vector3.Zero);
        caster.Pawn = bot;
        caster.Slot = EntityText.Safe(() => (int?)bot.Controller?.Slot) ?? -1;
        caster.Index = bot.EntityIndex;
        caster.Post = post;
        caster.ReadyMs = now + SeatWarmupMs;
        Log.Line($"parry: seat {caster.Spell.Hero} slot={caster.Slot} {EntityText.Describe(bot)}");
        return true;
    }

    void Unseat(Caster caster)
    {
        if (caster.Slot >= 0) Server.Kick(caster.Slot);
        caster.Pawn = null;
        caster.Slot = -1;
        caster.Index = -1;
    }

    bool Ready(Caster caster, long now)
    {
        return caster.Pawn is { } pawn && now >= caster.ReadyMs && EntityText.Safe(() => (bool?)pawn.IsValid) == true;
    }

    protected override void OnBegin(long now)
    {
        _nextAttackMs = now + Random.Next(Level(_parry.AttackMinMs), Level(_parry.AttackMaxMs));
        _nextCastMs = now + 1000;
        _standNextMs = now + 1500;
        if (_mode == Mode.Spell && Pawn is { } pawn) _gaveItem = EntityText.Safe(() => pawn.AddItem(_parry.SpellItem)) != null;
    }

    protected override void Cleanup()
    {
        _circle.Remove();
        if (_botSlot >= 0) Server.Kick(_botSlot);
        foreach (var caster in _casters)
        {
            Log.Line($"parry: spell {caster.Spell.Hero}:{caster.Spell.Button} [{caster.Spell.Name}] casts={caster.Casts} parried={caster.Parried} hits={caster.Hits} missed={caster.Missed} flightMs={(caster.Hits > 0 ? caster.FlightMs / caster.Hits : 0)}");
            Unseat(caster);
        }
        _casters.Clear();
        _bench.Clear();
        _bot = null;

        if (_gaveItem && Pawn is { } pawn) EntityText.Safe(() => (bool?)pawn.RemoveItem(_parry.SpellItem));
    }

    protected override void Tick(long now, CCitadelPlayerPawn pawn)
    {
        HealFull(pawn);
        HealFull(_bot);

        switch (_mode)
        {
            case Mode.Heavy:
            case Mode.Sound:
                TickAttacker(now, pawn);
                break;
            case Mode.Feint:
                TickFeint(now);
                break;
            case Mode.Spell:
                TickSpells(now, pawn);
                break;
        }
    }

    void TickAttacker(long now, CCitadelPlayerPawn pawn)
    {
        var bot = _bot;
        if (bot == null) return;

        if (_attackOpen)
        {
            if (now < _attackStartMs + _parry.ResolveMs) return;
            _dodged++;
            CloseAttack(now, 0);
            return;
        }

        if (now < _nextAttackMs) return;
        if (Flat(bot.Position - pawn.Position).Length() > _parry.AttackDistance + 80f) return;
        if (EntityText.Safe(() => (bool?)bot.ModifierProp?.HasModifierState(EModifierState.Stunned)) == true) return;

        _attackOpen = true;
        _attackStartMs = now;
        _pressUntilMs = now + _parry.HeavyHoldMs;
        _attacks++;
    }

    void CloseAttack(long now, int pauseMs)
    {
        _attackOpen = false;
        _nextAttackMs = now + pauseMs + Random.Next(Level(_parry.AttackMinMs), Level(_parry.AttackMaxMs));
    }

    void TickFeint(long now)
    {
        if (_swingStage == 3 && now >= _resolveAtMs)
        {
            if (!_caughtThisSwing) ScoreSwing();
            EndSwing();
        }
        else if (_swingStage is 1 or 2 && now - _swingFirstMs > SwingTimeoutMs)
        {
            EndSwing();
        }
    }

    void ScoreSwing()
    {
        if (_landedThisSwing)
        {
            _landed++;
            Flash(true, L.T("ПОПАЛ", "HIT"));
        }
        else if (_botParries)
        {
            _steered++;
            Flash(true, L.T("УВЁЛ УДАР ОТ ПАРИРОВАНИЯ", "STEERED AWAY FROM THE PARRY"));
        }
        else
        {
            _whiffs++;
            Flash(false, L.T("ПРОМАХ — бот не парировал", "MISS — the bot did not parry"));
        }
    }

    void EndSwing()
    {
        _swingStage = 0;
        _botParries = false;
        _landedThisSwing = false;
        _caughtThisSwing = false;
        if (_bot is { } bot) EntityText.Safe(() => (bool?)bot.ResetAbilityCooldown(EAbilitySlot.Innate3));
    }

    void TickSpells(long now, CCitadelPlayerPawn pawn)
    {
        if (_retiring is { } retiring && now >= _retireAtMs && _spellState == SpellState.Idle)
        {
            _retiring = null;
            Unseat(retiring);
            _bench.Enqueue(retiring);
            _nextSeatMs = now + SeatRetryMs;
            if (_lastCaster == retiring) _lastCaster = null;
        }

        if (_bench.Count > 0 && now >= _nextSeatMs && Seated < _parry.MaxCasters)
        {
            if (Seat(_bench.Peek(), now)) _bench.Dequeue();
            else _nextSeatMs = now + SeatRetryMs;
        }

        var outside = Flat(pawn.Position - _spot).Length() > _parry.CircleRadius;
        switch (_spellState)
        {
            case SpellState.Idle:
                if (outside)
                {
                    _outsideShown = true;
                    Hold(false, L.T("ВЕРНИСЬ В КРУГ", "GET BACK IN THE CIRCLE"));
                    return;
                }
                if (_outsideShown)
                {
                    _outsideShown = false;
                    Hold(true, "");
                }
                if (now < _nextCastMs) return;
                if (_retiring != null) return;
                var pool = _casters.Where(c => c != _lastCaster && Ready(c, now)).ToList();
                if (pool.Count == 0) pool = _casters.Where(c => Ready(c, now)).ToList();
                if (pool.Count == 0) return;
                var fewest = pool.Min(c => c.Casts);
                pool = pool.Where(c => c.Casts == fewest).ToList();
                var caster = pool[Random.Next(pool.Count)];
                var bot = caster.Pawn!;
                caster.Post = RingPoint(Level(_parry.SpellDistance));
                bot.Teleport(position: caster.Post, velocity: Vector3.Zero);
                EntityText.Safe(() =>
                {
                    foreach (var ability in bot.AbilityComponent.Abilities)
                        if (ability.IsSignature && ability.UpgradeBits == 0) ability.UpgradeBits = 1;
                    bot.ResetAllAbilityCooldowns();
                    return (bool?)true;
                });
                _caster = caster;
                _lastCaster = caster;
                _castMs = now + Level(_parry.SpellTelegraphMs);
                _spellState = SpellState.Telegraph;
                Hold(true, L.T("ГОТОВИТСЯ: ", "INCOMING: ") + L.Stored(caster.Spell.Name));
                Log.Line($"parry: cast {caster.Spell.Hero}:{caster.Spell.Button} from distance={Vector3.Distance(caster.Post, _spot):F0} seated={Seated} bench={_bench.Count}");
                break;
            case SpellState.Telegraph:
                if (now < _castMs) return;
                _caster!.Casts++;
                _spellState = SpellState.Flying;
                break;
            case SpellState.Flying:
                if (now < _castMs + _parry.SpellResolveMs) return;
                _caster!.Missed++;
                _missed++;
                Flash(false, L.T("НЕ ДОЛЕТЕЛО", "NEVER REACHED YOU"));
                ResolveSpell(now, pawn, 0);
                break;
        }
    }

    void ResolveSpell(long now, CCitadelPlayerPawn pawn, int pauseMs)
    {
        _spellState = SpellState.Idle;
        _nextCastMs = now + pauseMs + _parry.SpellIntervalMs;
        if (_bench.Count > 0 && _caster is { Pawn: not null } used && _retiring == null)
        {
            _retiring = used;
            _retireAtMs = now + RetireDelayMs;
        }
        EntityText.Safe(() => (bool?)pawn.ResetAbilityCooldown(EAbilitySlot.Innate3));
    }

    public override void OnModifierEvent(ModifierEvent args)
    {
        if (!IsRunning || !Started) return;
        var now = Environment.TickCount64;
        var caster = EntityText.IndexOf(args.Caster);

        if (args.Event == EModifierEvent.ParrySuccess)
        {
            var target = EntityText.IndexOf(args.Target);
            if (caster == PlayerIndex)
            {
                if (_mode is Mode.Heavy or Mode.Sound && target == _botIndex)
                {
                    _parried++;
                    if (_attackOpen && _parryStartMs >= _attackStartMs) _reactions.Add((int)(_parryStartMs - _attackStartMs));
                    Flash(true, L.T("ПАРИРОВАЛ", "PARRIED"));
                    CloseAttack(now, _parry.StunPauseMs);
                }
                else if (_mode == Mode.Spell && _spellState != SpellState.Idle && _caster != null && target == _caster.Index)
                {
                    _caster.Parried++;
                    _parried++;
                    Flash(true, L.T("ОТБИЛ: ", "PARRIED BACK: ") + L.Stored(_caster.Spell.Name));
                    if (Pawn is { } pawn) ResolveSpell(now, pawn, 0);
                }
            }
            else if (_mode == Mode.Feint && caster == _botIndex && target == PlayerIndex)
            {
                _caught++;
                _caughtThisSwing = true;
                Flash(false, L.T("ТЕБЯ ЗАПАРИРОВАЛИ", "YOU GOT PARRIED"));
                if (_swingStage != 3)
                {
                    _swingStage = 3;
                    _resolveAtMs = now + SwingResolveMs;
                }
            }
            return;
        }

        if (_mode != Mode.Feint || caster != PlayerIndex) return;
        if (args.Event == EModifierEvent.MeleeAttackStarted)
        {
            if (_swingStage == 1 && now - _swingFirstMs < HeavyConfirmMs)
            {
                _swingStage = 2;
                _swings++;
                _botParries = Random.NextDouble() < Level(_parry.FeintParryChance);
                _botParryAtMs = now + Level(_parry.FeintReactionMs);
            }
            else if (_swingStage == 0)
            {
                _swingStage = 1;
                _swingFirstMs = now;
            }
        }
        else if (args.Event == EModifierEvent.MeleeAttack)
        {
            if (_swingStage == 2)
            {
                _swingStage = 3;
                _resolveAtMs = now + SwingResolveMs;
            }
            else if (_swingStage == 1)
            {
                _swingStage = 0;
            }
        }
    }

    public override void OnTakeDamage(TakeDamageEvent args)
    {
        if (!IsRunning || !Started) return;
        var info = args.Info;
        if (info == null) return;
        var victim = EntityText.IndexOf(args.Entity);
        var attacker = EntityText.IndexOf(info.Attacker);
        var now = Environment.TickCount64;

        switch (_mode)
        {
            case Mode.Heavy:
            case Mode.Sound:
                if (victim != PlayerIndex || attacker != _botIndex || info.CitadelDamageType != ECitadelDamageType.Melee || !_attackOpen) return;
                _hits++;
                Flash(false, L.T("ПРОПУСТИЛ УДАР", "YOU GOT HIT"));
                CloseAttack(now, 0);
                break;
            case Mode.Feint:
                if (victim == _botIndex && attacker == PlayerIndex && info.CitadelDamageType == ECitadelDamageType.Melee && _swingStage >= 2) _landedThisSwing = true;
                break;
            case Mode.Spell:
                if (victim != PlayerIndex || _spellState != SpellState.Flying || _caster == null || attacker != _caster.Index) return;
                _caster.Hits++;
                _caster.FlightMs += now - _castMs;
                _hits++;
                Flash(false, L.T("ПОПАЛО: ", "HIT YOU: ") + L.Stored(_caster.Spell.Name));
                if (Pawn is { } pawn) ResolveSpell(now, pawn, 1500);
                break;
        }
    }

    public override void OnAbilityUsed(string ability, string annotation, int playerIndex)
    {
        if (!IsRunning || !Started || playerIndex != PlayerIndex || !ability.Contains(ParryAbility, StringComparison.OrdinalIgnoreCase)) return;
        _parryPresses++;
        _parryStartMs = Environment.TickCount64;
    }

    public override void OnCheckTransmit(CheckTransmitEvent args)
    {
        if (!IsRunning || _mode != Mode.Sound || _parry.HideBy != "transmit" || args.PlayerSlot != PlayerSlot) return;
        if (_bot is { } bot && EntityText.Safe(() => bot.IsValid)) args.Hide(bot);
    }

    public override void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
        if (!IsRunning || args.Usercmds == null) return;
        var player = Pawn;
        if (player == null) return;
        var now = Environment.TickCount64;

        if (args.PlayerSlot == PlayerSlot)
        {
            if (StandIn) DriveStandIn(args, player, now);
            return;
        }

        if (_mode == Mode.Spell)
        {
            foreach (var caster in _casters)
            {
                if (caster.Slot != args.PlayerSlot || caster.Pawn is not { } casterPawn) continue;
                var cast = caster == _caster && _spellState == SpellState.Flying && now < _castMs + AbilityPressMs;
                var button = cast ? AbilityButton(caster.Spell.Button) : InputButton.None;
                foreach (var usercmd in args.Usercmds)
                {
                    Bots.SetMoveInput(usercmd, casterPawn, caster.Post, player.EyePosition - new Vector3(0f, 0f, 15f), false);
                    Press(usercmd, button);
                }
                return;
            }
            return;
        }

        if (args.PlayerSlot != _botSlot || _bot == null) return;
        var buttons = InputButton.None;
        Vector3 goal;
        if (_mode == Mode.Feint)
        {
            goal = _botPost;
            if (_botParries && now >= _botParryAtMs && now < _botParryAtMs + ParryPressMs) buttons = InputButton.AbilityHeld;
        }
        else
        {
            Vector3 direction;
            if (_mode == Mode.Sound && _parry.HideBy == "behind") direction = -EntityText.FlatForward(player.EyeAngles.Y);
            else direction = Rotate(Direction(player.Position, _bot.Position), _level == 2 && !_attackOpen ? OrbitDegreesPerSecond / 64f : 0f);
            goal = player.Position + direction * _parry.AttackDistance;
            if (Started && now < _pressUntilMs) buttons = InputButton.Weapon1;
        }

        foreach (var usercmd in args.Usercmds)
        {
            Bots.SetMoveInput(usercmd, _bot, goal, player.EyePosition, false);
            Press(usercmd, buttons);
        }
    }

    void DriveStandIn(ProcessUsercmdsEvent args, CCitadelPlayerPawn pawn, long now)
    {
        var buttons = InputButton.None;
        Vector3? look = _bot != null ? _bot.EyePosition : null;
        if (!Started)
        {
            buttons = InputButton.None;
        }
        else if (_mode is Mode.Heavy or Mode.Sound)
        {
            if (_attackOpen && _attacks % 2 == 0 && now >= _attackStartMs + 250 && now < _attackStartMs + 250 + ParryPressMs) buttons = InputButton.AbilityHeld;
        }
        else if (_mode == Mode.Feint)
        {
            if (now >= _standNextMs)
            {
                _standNextMs = now + StandInSwingMs;
                _standHoldUntilMs = now + _parry.HeavyHoldMs;
            }
            if (now < _standHoldUntilMs) buttons = InputButton.Weapon1;
        }
        else
        {
            look = _caster?.Pawn?.EyePosition;
            if (_spellState == SpellState.Flying && now >= _castMs + StandInSpellParryMs && now < _castMs + StandInSpellParryMs + ParryPressMs) buttons = InputButton.AbilityHeld;
        }

        foreach (var usercmd in args.Usercmds)
        {
            Bots.SetMoveInput(usercmd, pawn, _spot, look, false);
            Press(usercmd, buttons);
        }
    }

    protected override string StatsLine()
    {
        return _mode switch
        {
            Mode.Feint => L.T($"Попал {_landed} | увёл {_steered} | запарирован {_caught} | мимо {_whiffs}", $"Hit {_landed} | steered {_steered} | got parried {_caught} | missed {_whiffs}"),
            Mode.Spell => L.T($"Отбил {_parried} | попало {_hits} | мимо {_missed}", $"Parried {_parried} | hit you {_hits} | missed {_missed}"),
            _ => L.T($"Парировал {_parried} | пропустил {_hits} | лишние парирования {Math.Max(0, _parryPresses - _parried)}", $"Parried {_parried} | got hit {_hits} | wasted parries {Math.Max(0, _parryPresses - _parried)}"),
        };
    }

    protected override IReadOnlyList<(string Label, string Value)> Rows()
    {
        var rows = new List<(string, string)> { ("Счёт", $"{Score:F0}") };
        switch (_mode)
        {
            case Mode.Feint:
                rows.Add(("Сильных ударов", $"{_swings}"));
                rows.Add(("Попал", $"{_landed}"));
                rows.Add(("Увёл удар от парирования", $"{_steered}"));
                rows.Add(("Запарирован", $"{_caught}"));
                rows.Add(("Промах без парирования", $"{_whiffs}"));
                break;
            case Mode.Spell:
                rows.Add(("Способностей прилетело", $"{_parried + _hits}"));
                rows.Add(("Отбито", $"{_parried}"));
                rows.Add(("Пропущено", $"{_hits}"));
                rows.Add(("Не долетело", $"{_missed}"));
                rows.Add(("Лишние парирования", $"{Math.Max(0, _parryPresses - _parried)}"));
                break;
            default:
                rows.Add(("Ударов бота", $"{_attacks}"));
                rows.Add(("Парировано", $"{_parried}"));
                rows.Add(("Пропущено", $"{_hits}"));
                rows.Add(("Бот промахнулся", $"{_dodged}"));
                rows.Add(("Лишние парирования", $"{Math.Max(0, _parryPresses - _parried)}"));
                rows.Add(("Реакция, мс", _reactions.Count == 0 ? "—" : $"{_reactions.Average():F0}"));
                break;
        }
        return rows;
    }

    Vector3 RingPoint(float distance)
    {
        var eye = _spot + new Vector3(0f, 0f, SightHeight);
        for (var attempt = 0; attempt < 24; attempt++)
        {
            var angle = Between(0f, MathF.Tau);
            var direction = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
            foreach (var share in new[] { 1f, 0.8f, 0.6f, 0.45f })
            {
                var wanted = _spot + direction * distance * share;
                var nav = Nav.GetNearestPoint(wanted, 150f);
                if (!nav.HasValue) continue;
                if (Flat(nav.Value - wanted).Length() > NavTolerance || MathF.Abs(nav.Value.Z - _spot.Z) > HeightTolerance) continue;
                if (!Clear(nav.Value + new Vector3(0f, 0f, SightHeight), eye)) continue;
                return nav.Value;
            }
        }
        return _spot + new Vector3(0f, distance * 0.45f, 0f);
    }

    static bool Clear(Vector3 from, Vector3 to)
    {
        var trace = CGameTrace.Create();
        Trace.SimpleTrace(from, to, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
        return !trace.StartInSolid && trace.Fraction >= 1f;
    }

    static Vector3 Rotate(Vector3 direction, float degrees)
    {
        if (degrees == 0f) return direction;
        var radians = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);
        return new Vector3(direction.X * cos - direction.Y * sin, direction.X * sin + direction.Y * cos, 0f);
    }

    static InputButton AbilityButton(int number)
    {
        return number switch
        {
            1 => InputButton.Ability1,
            2 => InputButton.Ability2,
            3 => InputButton.Ability3,
            _ => InputButton.Ability4,
        };
    }

    T Level<T>(T[] values)
    {
        return values[Math.Clamp(_level, 0, values.Length - 1)];
    }
}
