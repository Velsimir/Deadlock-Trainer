using System.Globalization;
using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class LabDrill : DrillBase
{
    sealed class Actor
    {
        public required string Key;
        public required CCitadelPlayerPawn Pawn;
        public required int Slot;
        public required Vector3 Home;
        public string Look = "";
        public readonly List<(InputButton Button, long StartMs, long EndMs)> Presses = new();
    }

    const float LookHeight = 40f;

    static readonly EModifierState[] WatchedStates =
    {
        EModifierState.ParryActive, EModifierState.Stunned, EModifierState.InvisibleToEnemy, EModifierState.Immobilized, EModifierState.Silenced,
    };

    readonly FileLog _log;
    readonly ProbeLog _probe;
    readonly MapCleaner _cleaner;
    readonly Vector3 _origin;
    readonly Vector3 _forward;
    readonly Vector3 _right;
    readonly Dictionary<string, Actor> _actors = new(StringComparer.OrdinalIgnoreCase);
    readonly List<(long AtMs, string[] Words)> _queue = new();
    readonly List<CBaseEntity> _creeps = new();
    readonly HashSet<int> _deadCreeps = new();
    readonly Dictionary<int, Vector3> _orbs = new();

    public LabDrill(FileLog log, ProbeLog probe, MapCleaner cleaner, Vector3 origin, float yaw)
    {
        _log = log;
        _probe = probe;
        _cleaner = cleaner;
        _origin = origin;
        _forward = EntityText.FlatForward(yaw);
        _right = new Vector3(_forward.Y, -_forward.X, 0f);
    }

    public override string Name => "lab";

    public override void Start()
    {
        IsRunning = true;
        Bots.SetAiEnabled(false);
        _probe.Start();
        _probe.Line("LAB", $"start origin={_origin}");
    }

    public override void Stop(string reason)
    {
        if (!IsRunning) return;
        IsRunning = false;
        _probe.Line("LAB", $"stop {reason}");
        foreach (var actor in _actors.Values) Server.Kick(actor.Slot);
        foreach (var creep in _creeps)
        {
            _cleaner.Forget(creep);
            if (EntityText.Safe(() => creep.IsValid)) creep.Remove();
        }
        _actors.Clear();
        _creeps.Clear();
        _queue.Clear();
    }

    public string Command(string[] words)
    {
        if (words.Length == 0) throw new CommandException("lab: пустая команда");
        switch (words[0])
        {
            case "at":
                _queue.Add((Environment.TickCount64 + long.Parse(words[1]), words[2..]));
                return "queued";
            case "bot":
                return AddBot(words);
            case "press":
            {
                var actor = Find(words[1]);
                var button = words[2].Split('+').Aggregate(InputButton.None, (all, name) => all | Enum.Parse<InputButton>(name, true));
                var now = Environment.TickCount64;
                actor.Presses.Add((button, now, now + long.Parse(words[3])));
                _probe.Line("LAB", $"press {actor.Key} {button} {words[3]}ms");
                return "ok";
            }
            case "look":
                Find(words[1]).Look = words.Length > 2 ? words[2] : "";
                return "ok";
            case "exec":
            {
                var actor = Find(words[1]);
                var slot = Enum.Parse<EAbilitySlot>(words[2], true);
                var code = actor.Pawn.ExecuteAbilityBySlot(slot, words.Length > 3 && words[3] == "alt");
                _probe.Line("LAB", $"exec {actor.Key} {slot} -> {code}");
                return "code " + code;
            }
            case "item":
            {
                var actor = Find(words[1]);
                var item = actor.Pawn.AddItem(words[2]);
                _probe.Line("LAB", $"item {actor.Key} {words[2]} -> {EntityText.Describe(item)}");
                return item == null ? "not added" : "added";
            }
            case "level":
                Find(words[1]).Pawn.Level = int.Parse(words[2]);
                return "ok";
            case "souls":
                Find(words[1]).Pawn.SetCurrency(ECurrencyType.EGold, int.Parse(words[2]));
                return "ok";
            case "cooldowns":
                Find(words[1]).Pawn.ResetAllAbilityCooldowns();
                return "ok";
            case "heal":
            {
                var pawn = Find(words[1]).Pawn;
                pawn.Health = pawn.MaxHealth;
                return "ok";
            }
            case "modifier":
            {
                var added = Find(words[1]).Pawn.AddModifier(words[2]);
                return added == null ? "not added" : "added";
            }
            case "creep":
                return AddCreep(words);
            case "kick":
            {
                var actor = Find(words[1]);
                Server.Kick(actor.Slot);
                _actors.Remove(actor.Key);
                return "kicked";
            }
            case "unlock":
            {
                var actor = Find(words[1]);
                var bits = words.Length > 3 ? int.Parse(words[3]) : 1;
                var changed = 0;
                foreach (var ability in actor.Pawn.AbilityComponent.Abilities)
                {
                    if (words[2] != "all" && !string.Equals(ability.AbilitySlot.ToString(), words[2], StringComparison.OrdinalIgnoreCase)) continue;
                    if (words[2] == "all" && !ability.IsSignature) continue;
                    ability.UpgradeBits = bits;
                    changed++;
                }
                return "unlocked " + changed;
            }
            case "creepat":
            {
                var team = int.Parse(words[1]);
                var position = new Vector3(Number(words[3]), Number(words[4]), Number(words[5]));
                var creep = CNPC_Trooper.Create(position, team, Enum.Parse<TrooperType>(words[2], true)) ?? throw new CommandException("lab: крип не создан");
                if (words.Length > 8) creep.MoveTo(new Vector3(Number(words[6]), Number(words[7]), Number(words[8])));
                _cleaner.Keep(creep);
                _deadCreeps.Remove(EntityText.IndexOf(creep));
                _creeps.Add(creep);
                return $"{EntityText.Describe(creep)} lane {creep.Lane} pos {creep.Position}";
            }
            case "abilities":
                return Abilities(Find(words[1]));
            case "state":
                return State();
            case "orbs":
                return Orbs();
            case "mark":
                _probe.Line("MARK", string.Join(' ', words[1..]));
                return "ok";
            default:
                throw new CommandException("lab: неизвестная команда " + words[0]);
        }
    }

    void Watch()
    {
        foreach (var creep in _creeps)
        {
            var index = EntityText.IndexOf(creep);
            if (_deadCreeps.Contains(index)) continue;
            if (EntityText.Safe(() => (bool?)(creep.IsValid && creep.IsAlive)) == true) continue;
            _deadCreeps.Add(index);
            _probe.Line("WATCH", $"creep dead #{index}");
        }

        var seen = new HashSet<int>();
        foreach (var orb in Entities.ByDesignerName("item_xp"))
        {
            var position = orb.Position;
            if (Vector3.Distance(position, _origin) > 3000f) continue;
            var index = EntityText.IndexOf(orb);
            seen.Add(index);
            if (!_orbs.TryGetValue(index, out var last))
                _probe.Line("WATCH", $"orb appeared #{index} team={orb.TeamNum} pos={position}");
            else if (Vector3.Distance(last, position) < 25f)
                continue;
            else
                _probe.Line("WATCH", $"orb moved #{index} team={orb.TeamNum} hp={orb.Health} pos={position}");
            _orbs[index] = position;
        }
        foreach (var index in _orbs.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _probe.Line("WATCH", $"orb gone #{index} last={_orbs[index]}");
            _orbs.Remove(index);
        }
    }

    public override void OnGameFrame()
    {
        Watch();
        var now = Environment.TickCount64;
        for (var i = 0; i < _queue.Count; i++)
        {
            if (_queue[i].AtMs > now) continue;
            var words = _queue[i].Words;
            _queue.RemoveAt(i--);
            try
            {
                _log.Line($"lab: at -> [{string.Join(' ', words)}] {Command(words)}");
            }
            catch (Exception e)
            {
                _log.Line($"lab: at -> [{string.Join(' ', words)}] failed: {e.Message}");
            }
        }
    }

    public override void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
        var actor = _actors.Values.FirstOrDefault(a => a.Slot == args.PlayerSlot);
        if (actor == null || !EntityText.Safe(() => actor.Pawn.IsValid)) return;

        var now = Environment.TickCount64;
        ulong buttons = 0;
        for (var i = actor.Presses.Count - 1; i >= 0; i--)
        {
            var press = actor.Presses[i];
            if (now >= press.EndMs) actor.Presses.RemoveAt(i);
            else if (now >= press.StartMs) buttons |= (ulong)press.Button;
        }

        var look = LookPoint(actor);
        if (look == null && actor.Look is "creep" or "orb" or "farm") buttons = 0;
        foreach (var usercmd in args.Usercmds)
        {
            Bots.SetMoveInput(usercmd, actor.Pawn, actor.Home, look, false);
            if (buttons == 0) continue;
            usercmd.Base ??= new CBaseUserCmdPB();
            usercmd.Base.ButtonsPb ??= new CInButtonStatePB();
            usercmd.Base.ButtonsPb.Buttonstate1 |= buttons;
        }
    }

    string AddBot(string[] words)
    {
        var hero = Enum.Parse<Heroes>(words[2], true);
        var team = int.Parse(words[3]);
        var position = Place(words, 4);
        var pawn = Bots.Add(hero, team, position, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException("lab: бот не создан");
        pawn.Teleport(position: position, velocity: Vector3.Zero);
        var controller = pawn.Controller ?? throw new CommandException("lab: у бота нет контроллера");
        _actors[words[1]] = new Actor { Key = words[1], Pawn = pawn, Slot = controller.Slot, Home = position };
        _probe.Line("LAB", $"bot {words[1]} {hero} team={team} {EntityText.Describe(pawn)} slot={controller.Slot} pos={position}");
        return $"{words[1]} = {EntityText.Describe(pawn)} slot {controller.Slot}";
    }

    string AddCreep(string[] words)
    {
        var team = int.Parse(words[1]);
        var type = Enum.Parse<TrooperType>(words[2], true);
        var position = Place(words, 3);
        var creep = CNPC_Trooper.Create(position, team, type) ?? throw new CommandException("lab: крип не создан");
        _cleaner.Keep(creep);
        _deadCreeps.Remove(EntityText.IndexOf(creep));
        _creeps.Add(creep);
        if (words.Contains("hold")) creep.Stop(true);
        _probe.Line("LAB", $"creep {EntityText.Describe(creep)} team={team} type={type} hp={creep.Health} pos={position}");
        return EntityText.Describe(creep) + " hp " + creep.Health;
    }

    Vector3 Place(string[] words, int index)
    {
        var forward = index < words.Length ? float.Parse(words[index], CultureInfo.InvariantCulture) : 0f;
        var side = index + 1 < words.Length && float.TryParse(words[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0f;
        return _origin + _forward * forward + _right * side;
    }

    string Abilities(Actor actor)
    {
        var shown = 0;
        foreach (var ability in actor.Pawn.AbilityComponent.Abilities)
        {
            shown++;
            _log.Line($"lab: ability {actor.Key} {EntityText.Safe(() => ability.AbilitySlot.ToString())} {EntityText.Safe(() => ability.AbilityName)} unlocked={EntityText.Safe(() => (bool?)ability.IsUnlocked)} cooldown={EntityText.Safe(() => (bool?)ability.IsOnCooldown)} bits={EntityText.Safe(() => (int?)ability.UpgradeBits)}");
        }
        return "abilities " + shown;
    }

    string State()
    {
        foreach (var actor in _actors.Values)
        {
            var pawn = actor.Pawn;
            var states = WatchedStates.Where(s => EntityText.Safe(() => (bool?)pawn.ModifierProp?.HasModifierState(s)) == true);
            _log.Line($"lab: state {actor.Key} alive={EntityText.Safe(() => (bool?)pawn.IsAlive)} hp={EntityText.Safe(() => (int?)pawn.Health)}/{EntityText.Safe(() => (int?)pawn.MaxHealth)} level={EntityText.Safe(() => (int?)pawn.Level)} souls={EntityText.Safe(() => (int?)pawn.GetCurrency(ECurrencyType.EGold))} pos={EntityText.Safe(() => pawn.Position.ToString())} look={actor.Look} states=[{string.Join(",", states)}]");
        }
        foreach (var creep in _creeps)
            _log.Line($"lab: state creep {EntityText.Describe(creep)} team={EntityText.Safe(() => (int?)creep.TeamNum)} hp={EntityText.Safe(() => (int?)creep.Health)} pos={EntityText.Safe(() => creep.Position.ToString())} schedule={EntityText.Safe(() => (creep as CAI_BaseNPC)?.Schedule)} state={EntityText.Safe(() => (creep as CAI_BaseNPC)?.State.ToString())}");
        return "ok";
    }

    string Orbs()
    {
        var orbs = Entities.ByDesignerName("item_xp").ToList();
        foreach (var orb in orbs)
            _log.Line($"lab: orb {EntityText.Describe(orb)} team={EntityText.Safe(() => (int?)orb.TeamNum)} hp={EntityText.Safe(() => (int?)orb.Health)} pos={EntityText.Safe(() => orb.Position.ToString())}");
        return "orbs " + orbs.Count;
    }

    Vector3? LookPoint(Actor actor)
    {
        if (actor.Look.Length == 0) return null;
        if (_actors.TryGetValue(actor.Look, out var other)) return EntityText.Safe(() => (Vector3?)other.Pawn.EyePosition);
        if (actor.Look is "creep" or "farm")
        {
            var team = actor.Pawn.TeamNum;
            var creep = _creeps.LastOrDefault(c => EntityText.Safe(() => (bool?)(c.IsValid && c.IsAlive && c.TeamNum != team)) == true);
            if (creep != null) return creep.Position + new Vector3(0f, 0f, LookHeight);
        }
        if (actor.Look is "orb" or "farm")
        {
            var eye = actor.Pawn.EyePosition;
            var orb = Entities.ByDesignerName("item_xp").OrderBy(o => Vector3.DistanceSquared(o.Position, eye)).FirstOrDefault();
            return orb?.Position;
        }
        return null;
    }

    static float Number(string text)
    {
        return float.Parse(text, CultureInfo.InvariantCulture);
    }

    Actor Find(string key)
    {
        return _actors.TryGetValue(key, out var actor) ? actor : throw new CommandException("lab: нет бота " + key);
    }
}
