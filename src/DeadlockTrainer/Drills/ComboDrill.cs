using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class ComboDrill : TimedDrill
{
    sealed class Attempt
    {
        public long StartMs;
        public long LastMs;
        public long LastCastMs;
        public float Damage;
        public bool Kill;
        public readonly List<string> Casts = new();
    }

    static string HeavyLabel => L.T("сильный удар", "heavy melee");
    static string LightLabel => L.T("удар", "melee");
    const float KillShare = 0.12f;
    const int StandInCycleMs = 6000;
    const int StandInGapMs = 700;
    const int AbilityPressMs = 250;

    readonly ComboDrillConfig _combo;
    readonly AimTarget _target;
    readonly bool _walk;
    readonly bool _max;
    readonly Dictionary<string, string> _numberByAbility = new(StringComparer.OrdinalIgnoreCase);
    readonly List<(CCitadelBaseAbility Ability, int Bits)> _savedBits = new();
    readonly List<float> _damages = new();

    CCitadelPlayerPawn? _bot;
    BotMover? _mover;
    int _botSlot = -1;
    int _botIndex = -1;
    Vector3 _spot;
    Vector3 _botPost;
    string[] _expected = Array.Empty<string>();
    Attempt? _attempt;
    string _last = "";
    int _combos;
    int _ordered;
    int _kills;
    float _bestDamage;
    float _bestSeconds = -1f;
    long _standNextMs;
    long _standCycleMs;

    public ComboDrill(TrainerConfig config, CCitadelPlayerController player, FileLog log, TrainerUi ui, DrillSetup setup)
        : base(config, player, log, ui, setup)
    {
        _combo = config.Combo;
        _target = AimCatalog.FindTarget(setup["target"]) ?? AimCatalog.Targets[0];
        _walk = setup["move"] == "walk";
        _max = setup["power"] == "max";
    }

    public override int BotSlot => _botSlot;

    protected override int DurationSeconds => _combo.DurationSeconds;

    protected override float Score => _bestDamage;

    protected override void Prepare(CCitadelPlayerPawn pawn)
    {
        var spot = Config.MidSpot;
        _spot = spot.Position;
        var forward = EntityText.FlatForward(spot.Yaw);
        Place(pawn, _spot, spot.Yaw);

        _botPost = _spot + forward * _combo.BotDistance;
        var bot = Bots.Add(_target.Hero, PlayerTeam == 2 ? 3 : 2, _botPost, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException(L.T("Не удалось создать бота: ", "Could not create the bot: ") + L.Stored(_target.Name));
        bot.Teleport(position: _botPost, velocity: Vector3.Zero);
        _bot = bot;
        _botIndex = bot.EntityIndex;
        _botSlot = EntityText.Safe(() => (int?)bot.Controller?.Slot) ?? -1;
        if (_walk) _mover = new BotMover(Config.Aim, AimCatalog.Locations[0], MoveLevel.Easy, Log);

        Log.Line($"combo: bot={EntityText.Describe(bot)} walk={_walk} max={_max}");
    }

    protected override void OnBegin(long now)
    {
        _standNextMs = now + 1500;
        var pawn = Pawn;
        if (pawn == null) return;
        foreach (var ability in pawn.AbilityComponent.Abilities)
        {
            if (!ability.IsSignature) continue;
            var number = ability.AbilitySlot switch
            {
                EAbilitySlot.Signature1 => "1",
                EAbilitySlot.Signature2 => "2",
                EAbilitySlot.Signature3 => "3",
                EAbilitySlot.Signature4 => "4",
                _ => "",
            };
            if (number.Length == 0) continue;
            _numberByAbility[ability.AbilityName] = number;
            var bits = ability.UpgradeBits;
            var wanted = _max ? _combo.MaxUpgradeBits : Math.Max(bits, 1);
            if (wanted == bits) continue;
            _savedBits.Add((ability, bits));
            ability.UpgradeBits = wanted;
        }

        var hero = pawn.HeroID.ToString();
        if (_combo.Sequences.TryGetValue(hero, out var sequence))
            _expected = sequence.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Log.Line($"combo: hero={hero} expected=[{string.Join(",", _expected)}] abilities=[{string.Join(", ", _numberByAbility.Select(p => p.Value + "=" + p.Key))}] changedBits={_savedBits.Count} max={_max} ");
    }

    protected override void Cleanup()
    {
        foreach (var (ability, bits) in _savedBits)
            if (EntityText.Safe(() => ability.IsValid)) ability.UpgradeBits = bits;
        _savedBits.Clear();
        if (_botSlot >= 0) Server.Kick(_botSlot);
        _bot = null;
        _mover = null;
    }

    protected override void Tick(long now, CCitadelPlayerPawn pawn)
    {
        HealFull(pawn);
        var bot = _bot;
        if (bot == null) return;

        var attempt = _attempt;
        if (attempt == null)
        {
            HealFull(bot);
            return;
        }

        var max = bot.MaxHealth;
        if (max > 0 && bot.Health <= max * KillShare)
        {
            attempt.Kill = true;
            bot.Health = max;
        }

        if (now - attempt.LastMs <= _combo.GapMs) return;
        _attempt = null;
        Finish(attempt, pawn);
        HealFull(bot);
    }

    void Finish(Attempt attempt, CCitadelPlayerPawn pawn)
    {
        EntityText.Safe(() =>
        {
            pawn.ResetAllAbilityCooldowns();
            return (bool?)true;
        });

        var abilities = attempt.Casts.Where(c => c.Length == 1).ToList();
        if (abilities.Count < 2) return;

        var text = string.Join(" → ", attempt.Casts);
        var seconds = (attempt.LastCastMs - attempt.StartMs) / 1000f;
        var ordered = _expected.Length > 0 && abilities.Count >= _expected.Length && abilities.Take(_expected.Length).SequenceEqual(_expected);
        _combos++;
        _damages.Add(attempt.Damage);
        if (ordered) _ordered++;
        if (attempt.Kill) _kills++;
        if (attempt.Damage > _bestDamage) _bestDamage = attempt.Damage;
        if (_bestSeconds < 0f || seconds < _bestSeconds) _bestSeconds = seconds;
        _last = $"{text} ({attempt.Damage:F0})";
        Flash(true, L.T($"КОМБО: {attempt.Damage:F0} урона за {seconds:F1} с", $"COMBO: {attempt.Damage:F0} damage in {seconds:F1} s"));
        Log.Line($"combo: attempt [{text}] damage={attempt.Damage:F0} seconds={seconds:F2} ordered={ordered} kill={attempt.Kill}");
    }

    public override void OnAbilityUsed(string ability, string annotation, int playerIndex)
    {
        if (!IsRunning || !Started || playerIndex != PlayerIndex) return;
        string label;
        if (_numberByAbility.TryGetValue(ability, out var number)) label = number;
        else if (annotation == "heavy_melee") label = HeavyLabel;
        else if (annotation == "light_melee") label = LightLabel;
        else return;

        var now = Environment.TickCount64;
        var attempt = _attempt;
        if (attempt == null)
        {
            if (label.Length != 1) return;
            attempt = new Attempt { StartMs = now };
            _attempt = attempt;
        }
        attempt.Casts.Add(label);
        attempt.LastMs = now;
        attempt.LastCastMs = now;
    }

    public override void OnTakeDamage(TakeDamageEvent args)
    {
        var attempt = _attempt;
        if (!IsRunning || attempt == null) return;
        var info = args.Info;
        if (info == null || EntityText.IndexOf(args.Entity) != _botIndex || EntityText.IndexOf(info.Attacker) != PlayerIndex) return;
        attempt.Damage += info.Damage;
        attempt.LastMs = Environment.TickCount64;
    }

    public override void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
        if (!IsRunning || args.Usercmds == null) return;
        var player = Pawn;
        var bot = _bot;
        if (player == null || bot == null) return;

        if (args.PlayerSlot == _botSlot)
        {
            foreach (var usercmd in args.Usercmds)
            {
                if (_mover != null && Started) _mover.Apply(usercmd, bot, player);
                else Bots.SetMoveInput(usercmd, bot, _botPost, player.EyePosition, false);
            }
            return;
        }

        if (!StandIn || args.PlayerSlot != PlayerSlot) return;
        var now = Environment.TickCount64;
        var buttons = InputButton.None;
        if (Started)
        {
            if (now >= _standNextMs)
            {
                _standNextMs = now + StandInCycleMs;
                _standCycleMs = now;
            }
            var since = now - _standCycleMs;
            if (since < AbilityPressMs) buttons = InputButton.Ability1;
            else if (since >= StandInGapMs && since < StandInGapMs + AbilityPressMs) buttons = InputButton.Ability4;
        }

        foreach (var usercmd in args.Usercmds)
        {
            Bots.SetMoveInput(usercmd, player, _spot, bot.EyePosition - new Vector3(0f, 0f, 15f), false);
            Press(usercmd, buttons);
        }
    }

    protected override string StatsLine()
    {
        return _combos == 0 ? L.T("Сделай комбо из двух и более способностей", "Chain two or more abilities") : L.T($"Комбо {_combos} | лучший урон {_bestDamage:F0} | последнее: {_last}", $"Combos {_combos} | best damage {_bestDamage:F0} | last: {_last}");
    }

    protected override IReadOnlyList<(string Label, string Value)> Rows()
    {
        return new List<(string, string)>
        {
            ("Лучший урон за комбо", $"{_bestDamage:F0}"),
            ("Комбо выполнено", $"{_combos}"),
            ("Средний урон", _damages.Count == 0 ? "—" : $"{_damages.Average():F0}"),
            ("Лучшее время, с", _bestSeconds < 0f ? "—" : $"{_bestSeconds:F1}"),
            ("По заданному порядку", _expected.Length == 0 ? "порядок не задан" : $"{_ordered} из {_combos}"),
            ("Добил бы бота", $"{_kills}"),
        };
    }
}
