using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeadlockTrainer.Drills;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;
using DeadworksManaged.Api.Utils;

namespace DeadlockTrainer;

public partial class TrainerPlugin : DeadworksPluginBase
{
    const float AimSpawnMaxDistance = 1500f;
    const float AimSpawnMinDistance = 100f;
    const float FrontSpawnDistance = 450f;
    const float SurfaceBackoff = 48f;
    const float NavSnapDistance = 400f;
    const string AimKind = "aim";
    const int LaunchReadyPolls = 1;
    const string NoPanelCommands = "/drill aim | lane | parry | combo";
    const int LaunchNoPanelPolls = 8;
    const int LaunchStaleMinutes = 30;
    const int MenuRequestMs = 100;
    const int MenuRequestStaleSeconds = 3;

    static readonly Regex OrbNames = new("orb|xp|soul|gold|currency", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex ParryNames = new("parr|stun|melee", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    readonly List<IHandle> _hooks = new();
    ProbeLog _probe = null!;
    FileLog _spawnLog = null!;
    FileLog _drillLog = null!;
    MapCleaner _cleaner = null!;
    TrainerUi _ui = null!;
    AimSession _session = null!;
    DrillBase? _drill;
    int _overviewGeneration;
    int _launchReadyPolls;
    int _launchNoPanelPolls;
    AimTarget _lastTarget = AimCatalog.Targets[^1];
    AimMove _lastMove = AimCatalog.Moves[1];
    AimLocation? _lastLocation;
    string _lastKind = AimKind;
    readonly Dictionary<string, DrillSetup> _setups = new();
    MenuState _state = new();
    int _greetedSlot = -1;
    long _menuRequestAtMs;

    [PluginConfig]
    public TrainerConfig Config { get; set; } = new();

    public override string Name => "Deadlock Trainer";

    string SpotPath => Path.Combine(Config.DataDir, "spot.json");

    public override void OnLoad(bool isReload)
    {
        TrainerPaths.Apply(Config);
        _probe = new ProbeLog(Path.Combine(Config.LogDir, "probe.log"));
        _spawnLog = new FileLog(Path.Combine(Config.LogDir, "spawn.log"));
        _drillLog = new FileLog(Path.Combine(Config.LogDir, "drill.log"));
        _cleaner = new MapCleaner(_drillLog, Timer);
        AimCatalog.Configure(Config);
        OverviewCamera.Reset();
        RestoreState();
        if (isReload) _greetedSlot = HumanWithHero()?.Slot ?? -1;
        _ui = new TrainerUi(_drillLog, OnUiCommand, MenuContextFor);
        _ui.MenuChanged += OnMenuChanged;
        _session = new AimSession(Config, _ui, _drillLog);

        _hooks.Add(NetMessages.HookOutgoing<CCitadelUserMessage_BulletHit>(OnBulletHitMessage));
        _hooks.Add(NetMessages.HookOutgoing<CCitadelUserMessage_Damage>(OnDamageMessage));
        _hooks.Add(Timer.Every(1.Seconds(), Poll));
        _drillLog.Line($"plugin: loaded reload={isReload}");
        Console.WriteLine($"[Trainer] loaded, reload={isReload}");
    }

    public override void OnConfigReloaded()
    {
        TrainerPaths.Apply(Config);
    }

    public override void OnUnload()
    {
        _drill?.Stop("unload");
        _drill = null;
        _session.End("unload");
        _ui.Dispose();
        _ui.MenuChanged -= OnMenuChanged;
        foreach (var hook in _hooks) hook.Cancel();
        _hooks.Clear();
        _probe.Stop();
        Console.WriteLine("[Trainer] unloaded");
    }

    [Command("hello", Description = "Trainer smoke test")]
    public void Hello(Caller caller)
    {
        caller.Reply("Trainer is alive");
    }

    [Command("menu", Description = "Open or close the trainer menu")]
    public void Menu(Caller caller)
    {
        var player = RequirePlayer(caller);
        var reply = Run("menu", () => ToggleMenu(player));
        if (reply.Length > 0) caller.Reply(reply);
    }

    [Command("drill", Description = "Start or stop a drill: /drill aim [abrams|venator|haze] [easy|medium|hard] [mid|green|yellow|blue], /drill stop")]
    public void Drill(Caller caller, string action = "", string hero = "", string level = "", string location = "", string extra = "")
    {
        var player = RequirePlayer(caller);
        switch (action.ToLowerInvariant())
        {
            case "aim":
                caller.Reply(Run($"drill aim {hero} {level} {location}", () => StartAim(player, hero, level, location)));
                break;
            case "stop":
                caller.Reply(Run("drill stop", StopDrill));
                break;
            case "lane":
            case "parry":
            case "combo":
                var kind = action.ToLowerInvariant();
                var keys = new[] { hero, level, location, extra };
                caller.Reply(Run($"drill {kind} {string.Join(' ', keys)}".TrimEnd(), () => StartDrill(player, kind, keys)));
                break;
            default:
                _drillLog.Line($"cmd: drill [{action}] -> help");
                caller.Reply(L.T("Упражнения", "Drills") + ": /drill aim [abrams|venator|haze] [easy|medium|hard] [mid|green|yellow|blue] | /drill lane [yellow|blue|green] [easy|medium|hard] [off|on] | /drill parry [heavy|sound|feint|spell] [easy|medium|hard] | /drill combo [abrams|venator|haze] [stand|walk] [base|max] | /drill stop | /menu");
                break;
        }
    }

    [Command("spot", Description = "Drill location: /spot save, /spot clear, /spot mid")]
    public void Spot(Caller caller, string action = "")
    {
        var player = RequirePlayer(caller);
        switch (action.ToLowerInvariant())
        {
            case "save":
                caller.Reply(Run("spot save", () => SaveSpot(player)));
                break;
            case "clear":
                caller.Reply(Run("spot clear", ClearSpot));
                break;
            case "mid":
                caller.Reply(Run("spot mid", () => TeleportToMid(player)));
                break;
            default:
                caller.Reply(L.T("Место", "Spot") + ": /spot save | /spot clear | /spot mid");
                break;
        }
    }

    [Command("clean", Description = "Remove troopers, neutrals and the mid boss: /clean, /clean off")]
    public void Clean(Caller caller, string action = "on")
    {
        var on = !action.Equals("off", StringComparison.OrdinalIgnoreCase);
        caller.Reply(Run("clean " + action, () => CleanMap(on)));
    }

    [Command("kickbots", Description = "Remove every bot from the server")]
    public void KickBotsCommand(Caller caller)
    {
        caller.Reply(Run("kickbots", KickBots));
    }

    [Command("probe", Description = "Toggle event logging to logs/probe.log")]
    public void Probe(Caller caller)
    {
        caller.Reply(Run("probe", ToggleProbe));
    }

    [Command("mark", Description = "Write a marker line to the probe log")]
    public void Mark(Caller caller, string text = "mark")
    {
        _probe.Line("MARK", text);
        caller.Reply("Mark: " + text);
    }

    [Command("bot", Description = "Spawn an enemy bot hero at the crosshair")]
    public void SpawnBot(Caller caller)
    {
        var player = RequirePlayer(caller);
        caller.Reply(Run("bot", () => SpawnBotAtAim(player)));
    }

    [Command("botai", Description = "Enable or disable bot AI: /botai 1 or /botai 0")]
    public void BotAi(Caller caller, int enabled = 1)
    {
        var ok = Bots.SetAiEnabled(enabled != 0);
        _probe.Line("SPAWN", $"botai {enabled} -> {ok}");
        caller.Reply($"Bot AI {(enabled != 0 ? "on" : "off")}: {ok}");
    }

    [Command("creep", Description = "Spawn an enemy trooper at the crosshair")]
    public void SpawnCreep(Caller caller)
    {
        var player = RequirePlayer(caller);
        caller.Reply(Run("creep", () => SpawnCreepAtAim(player)));
    }

    public override void OnGameFrame(bool simulating, bool firstTick, bool lastTick)
    {
        PollMenuRequest();
        GuardSession("start", PollStart);
        if (_drill is { IsRunning: true }) Guard("frame", () => _drill.OnGameFrame());
        if (_drill is { IsRunning: false }) Guard("finish", FinishDrill);
        if (_session.Active) GuardSession("session", () => _session.OnGameFrame());
    }

    public override void OnProcessUsercmds(ProcessUsercmdsEvent args)
    {
        if (_drill is { IsRunning: true }) Guard("usercmds", () => _drill.OnProcessUsercmds(args));
    }

    public override HookResult OnTakeDamage(TakeDamageEvent args)
    {
        if (_drill is { IsRunning: true }) Guard("takedamage", () => _drill.OnTakeDamage(args));

        if (!_probe.Enabled) return HookResult.Continue;
        var info = args.Info;
        var victim = args.Entity;
        var attacker = info?.Attacker;
        if (IsHero(victim) || IsHero(attacker))
            _probe.Line("TAKEDMG", $"victim={EntityText.Describe(victim)} attacker={EntityText.Describe(attacker)} dmg={info?.Damage:F1} ability={EntityText.Describe(info?.Ability)} inflictor={EntityText.Describe(info?.Inflictor)} type={info?.CitadelDamageType} flags={info?.DamageFlags}");
        else
            _probe.Count("takedamage other");
        return HookResult.Continue;
    }

    public override HookResult OnAddModifier(AddModifierEvent args)
    {
        if (!_probe.Enabled) return HookResult.Continue;
        var name = EntityText.Safe(() => args.ModifierVData?.Name) ?? "?";
        _probe.Count("modifier " + name);
        if (ParryNames.IsMatch(name))
            _probe.Line("MODIFIER", $"{name} owner={EntityText.Describe(EntityText.Safe(() => args.ModifierProperty?.Owner))} caster={EntityText.Describe(args.Caster)} ability={EntityText.Describe(EntityText.Safe(() => args.Ability))}");
        return HookResult.Continue;
    }

    public override void OnCheckTransmit(CheckTransmitEvent args)
    {
        if (_drill is { IsRunning: true }) _drill.OnCheckTransmit(args);
    }

    public override void OnModifierEvent(ModifierEvent args)
    {
        if (_drill is { IsRunning: true }) Guard("modifierevent", () => _drill.OnModifierEvent(args));

        if (!_probe.Enabled) return;
        var name = args.Event.ToString();
        _probe.Count("modifier-event " + name);
        if (ParryNames.IsMatch(name))
            _probe.Line("MODEVENT", $"{name} caster={EntityText.Describe(args.Caster)} target={EntityText.Describe(args.Target)}");
    }

    public override HookResult OnModifyCurrency(ModifyCurrencyEvent args)
    {
        if (_drill is { IsRunning: true }) Guard("currency", () => _drill.OnModifyCurrency(args));
        if (_probe.Enabled)
            _probe.Line("CURRENCY", $"pawn={EntityText.Describe(args.Pawn)} type={args.CurrencyType} amount={args.Amount} source={args.Source}");
        return HookResult.Continue;
    }

    public override void OnEntitySpawned(EntitySpawnedEvent args)
    {
        if (args.Entity != null) Guard("clean", () => _cleaner.OnEntitySpawned(args.Entity));
        LogEntity("spawned", args.Entity);
    }

    public override void OnEntityDeleted(EntityDeletedEvent args)
    {
        LogEntity("deleted", args.Entity);
    }

    [GameEventHandler("player_used_ability")]
    public HookResult OnUsedAbility(PlayerUsedAbilityEvent args)
    {
        if (_drill is { IsRunning: true })
            Guard("ability", () => _drill.OnAbilityUsed(args.Abilityname ?? "", args.Annotation ?? "", EntityText.IndexOf(args.Player)));
        if (_probe.Enabled)
            _probe.Line("ABILITY", $"{args.Abilityname} annotation={args.Annotation} player={EntityText.Describe(args.Player)}");
        return HookResult.Continue;
    }

    HookResult OnBulletHitMessage(OutgoingMessageContext<CCitadelUserMessage_BulletHit> context)
    {
        var m = context.Message;
        if (_drill is { IsRunning: true }) Guard("bullethit", () => _drill.OnBulletHitMessage(m));
        if (_probe.Enabled)
            _probe.Line("BULLETHIT", $"shot={m.Shotid} pellet={m.Pellet} hitEnt={m.HitEntindex} weaponEnt={m.WeaponEntindex} predicted={m.IsPredicted}");
        return HookResult.Continue;
    }

    HookResult OnDamageMessage(OutgoingMessageContext<CCitadelUserMessage_Damage> context)
    {
        var m = context.Message;
        if (_drill is { IsRunning: true }) Guard("damagemsg", () => _drill.OnDamageMessage(m));
        if (_probe.Enabled)
            _probe.Line("DMGMSG", $"attacker={m.EntindexAttacker} victim={m.EntindexVictim} dmg={m.Damage} crit={m.CritDamage:F1} hitgroup={m.HitgroupId} hits={m.Hits} type={m.Type} citadelType={m.CitadelType} absorbed={m.DamageAbsorbed:F1} healthLost={m.HealthLost} abilityEnt={m.EntindexAbility} flags={m.Flags}");
        return HookResult.Continue;
    }

    void OnUiCommand(CCitadelPlayerController player, string command)
    {
        var slot = player.Slot;
        var status = Run("ui " + command, () => RunMenuCommand(player, command));
        _ui.SetMenuStatus(slot, status);
    }

    string RunMenuCommand(CCitadelPlayerController player, string command)
    {
        var slot = player.Slot;
        var parts = command.Split(':');
        switch (parts[0])
        {
            case "pick":
                return OpenSetup(player);
            case "begin":
                return BeginStart(player);
            case "side":
                return ChooseSide(player, Part(parts, 1));
            case "hero":
                return ChooseHero(player, Part(parts, 1));
            case "new":
                return _lastKind == AimKind ? OpenSetup(player) : OpenOptions(player, _lastKind);
            case "set":
                return ChangeChoice(player, Part(parts, 1), Part(parts, 2));
            case "start":
                var chosen = CurrentChoice();
                return StartAim(player, chosen.Hero, chosen.Move, chosen.Location);
            case "kind":
                return Part(parts, 1) == AimKind ? OpenSetup(player) : OpenOptions(player, Part(parts, 1));
            case "opt":
                if (!SetupFor(_lastKind).Set(Part(parts, 1), Part(parts, 2))) throw new CommandException(L.T("Неизвестный выбор: ", "Unknown choice: ") + command);
                _ui.ShowOptions(slot, SetupFor(_lastKind));
                return "";
            case "go":
                return StartDrill(player, _lastKind, Array.Empty<string>());
            case "back":
            case "home":
                LeaveSetup(slot);
                if (_drill is not { IsRunning: true }) _session.End("menu");
                _ui.ShowMenuPage(slot, TrainerUi.MainPage);
                return "";
            case "tools":
                _ui.ShowMenuPage(slot, TrainerUi.ToolsPage);
                return "";
            case "aim":
                return StartAim(player, "", "", "");
            case "again":
            case "repeat":
                return _lastKind == AimKind ? StartAim(player, "", "", "") : StartDrill(player, _lastKind, Array.Empty<string>());
            case "exit":
                return ExitTraining(slot);
            case "stop":
                return StopDrill();
            case "clean":
                return CleanMap(true);
            case "cleanoff":
                return CleanMap(false);
            case "mid":
                ExitTraining(slot);
                return TeleportToMid(player);
            case "spotsave":
                return SaveSpot(player);
            case "spotclear":
                return ClearSpot();
            case "bot":
                _ui.CloseMenu(slot);
                return SpawnBotAtAim(player);
            case "creep":
                _ui.CloseMenu(slot);
                return SpawnCreepAtAim(player);
            case "kickbots":
                return KickBots();
            case "probe":
                return ToggleProbe();
            case "close":
                _ui.CloseMenu(slot);
                return "";
            default:
                throw new CommandException(L.T("Неизвестная кнопка: ", "Unknown button: ") + command);
        }
    }

    string Run(string name, Func<string> action)
    {
        try
        {
            var result = action();
            _drillLog.Line($"cmd: {name} -> {result}");
            return result;
        }
        catch (CommandException e)
        {
            _drillLog.Line($"cmd: {name} refused: {e.Message}");
            return e.Message;
        }
        catch (Exception e)
        {
            _drillLog.Line($"cmd: {name} failed: {e}");
            return L.T("Ошибка: ", "Error: ") + e.Message;
        }
    }

    string ToggleMenu(CCitadelPlayerController player)
    {
        var slot = player.Slot;
        if (!_ui.IsMenuOpen(slot))
        {
            if (!player.IsBot && !_ui.HasPanels(slot))
            {
                PrintNoPanels(player, NoPanelCommands);
                return "";
            }
            if (EntityText.Safe(() => player.GetHeroPawn()) == null) return BeginStart(player);
        }
        _ui.ToggleMenu(slot);
        return "";
    }

    string StartAim(CCitadelPlayerController player, string heroKey, string moveKey, string locationKey)
    {
        var location = locationKey.Length == 0 ? _lastLocation ?? AimCatalog.Locations[0] : AimCatalog.FindLocation(locationKey) ?? throw new CommandException(L.T("Локации", "Locations") + ": mid, green, yellow, blue");
        var target = heroKey.Length == 0 ? _lastTarget : AimCatalog.FindTarget(heroKey) ?? throw new CommandException(L.T("Герои", "Heroes") + ": abrams, venator, haze");
        var move = moveKey.Length == 0 ? _lastMove : AimCatalog.FindMove(moveKey) ?? throw new CommandException(L.T("Уровни", "Levels") + ": easy, medium, hard");

        if (_drill is { IsRunning: true }) _drill.Stop("restart");
        _drill = null;
        _ui.CloseMenu(player.Slot);
        if (Config.CleanMapOnDrill && !_cleaner.Active) _cleaner.Apply();

        var drill = new AimDrill(Config, player, Timer, _drillLog, _ui, SavedSpot.Load(SpotPath) ?? location.Spot, target, move, location);
        _session.Enter(player, location, drill.Spot);
        drill.Start();
        _drill = drill;
        _lastTarget = target;
        _lastMove = move;
        _lastLocation = location;
        _lastKind = AimKind;
        SaveState();
        return L.T("Аим", "Aim") + $": {L.Stored(location.Name)}, {L.Stored(target.Name)}, {L.Stored(move.Name)}";
    }

    string StopDrill()
    {
        if (_drill is not { IsRunning: true }) return L.T("Тренировка не идёт", "No training is running");
        _drill.Stop("command");
        FinishDrill();
        return L.T("Тренировка остановлена", "Training stopped");
    }

    DrillSetup SetupFor(string kindKey)
    {
        var kind = DrillCatalog.Find(kindKey) ?? throw new CommandException(L.T("Тренировки", "Trainings") + ": aim, " + string.Join(", ", DrillCatalog.Kinds.Select(k => k.Key)));
        if (!_setups.TryGetValue(kind.Key, out var setup))
        {
            setup = new DrillSetup(kind);
            _state.Restore(setup);
            _setups[kind.Key] = setup;
        }
        return setup;
    }

    string OpenOptions(CCitadelPlayerController player, string kindKey)
    {
        var setup = SetupFor(kindKey);
        if (_drill is { IsRunning: true })
        {
            _drill.Stop("restart");
            _drill = null;
        }

        LeaveSetup(player.Slot);
        _session.End("drill");
        _lastKind = setup.Kind.Key;
        _ui.ShowOptions(player.Slot, setup);
        return "";
    }

    string StartDrill(CCitadelPlayerController player, string kindKey, IReadOnlyList<string> keys)
    {
        var setup = SetupFor(kindKey);
        setup.SetInOrder(keys);

        if (_drill is { IsRunning: true }) _drill.Stop("restart");
        _drill = null;
        _ui.CloseMenu(player.Slot);
        _session.End("drill");
        if (!_cleaner.Active) _cleaner.Apply();

        var chosen = setup.Copy();
        TimedDrill drill = setup.Kind.Key switch
        {
            "lane" => new LaneDrill(Config, player, _drillLog, _ui, chosen, _cleaner),
            "parry" => new ParryDrill(Config, player, _drillLog, _ui, chosen),
            _ => new ComboDrill(Config, player, _drillLog, _ui, chosen),
        };
        _lastKind = setup.Kind.Key;
        try
        {
            drill.Start();
        }
        catch
        {
            Guard("start-cleanup", () => drill.Abort());
            throw;
        }
        _drill = drill;
        SaveState();
        return $"{L.Stored(setup.Kind.Title)}: {L.Stored(chosen.Text)}";
    }

    void FinishTimed(TimedDrill drill)
    {
        if (drill.Record == null || drill.StopReason is "restart" or "exit" or "error" or "unload") return;
        var slot = drill.Controller.Slot;
        if (!drill.IsStandIn && EntityText.Safe(() => drill.Controller.GetHeroPawn()) is { } pawn)
            pawn.TeleportWithView(Config.MidSpot.Position, new Vector3(0f, Config.MidSpot.Yaw, 0f));
        if (!_ui.HasPanels(slot) && !drill.IsStandIn) return;
        _ui.ShowResults(slot, ResultsView.From(drill.Setup, drill.Record, drill.Best));
        _drillLog.Line($"results: window slot={slot} drill={drill.Name} reason={drill.StopReason} score={drill.Record.Score:F1} best={(drill.Best == null ? "none" : drill.Best.Score.ToString("F1"))}");
    }

    void FinishDrill()
    {
        var drill = _drill;
        _drill = null;
        if (drill is TimedDrill timed)
        {
            FinishTimed(timed);
            if (timed.IsStandIn)
            {
                _ui.CloseMenu(timed.Controller.Slot);
                Server.Kick(timed.Controller.Slot);
            }
            return;
        }
        if (drill is not AimDrill aim || aim.Result == null || aim.StopReason is "restart" or "exit" or "error") return;

        _session.TeleportToStart();
        var slot = aim.Player.Slot;
        if (!_ui.HasPanels(slot) && !aim.StandIn) return;
        _ui.ShowResults(slot, ResultsView.From(aim, aim.Result, aim.Best));
        _drillLog.Line($"results: window slot={slot} reason={aim.StopReason} accuracy={aim.Result.Accuracy:F1} best={(aim.Best == null ? "none" : aim.Best.Accuracy.ToString("F1"))}");
    }

    AimChoice CurrentChoice()
    {
        return new AimChoice((_lastLocation ?? AimCatalog.Locations[0]).Key, _lastTarget.Key, _lastMove.Key);
    }

    string OpenSetup(CCitadelPlayerController player)
    {
        if (_drill is { IsRunning: true })
        {
            _drill.Stop("restart");
            _drill = null;
        }

        _lastKind = AimKind;
        var choice = CurrentChoice();
        _lastLocation = AimCatalog.FindLocation(choice.Location);
        _ui.ShowSetup(player.Slot, choice);
        BeginOverview(player);
        return "";
    }

    string ChangeChoice(CCitadelPlayerController player, string group, string key)
    {
        var slot = player.Slot;
        switch (group)
        {
            case "loc":
                var location = AimCatalog.FindLocation(key) ?? throw new CommandException(L.T("Неизвестная локация", "Unknown location"));
                if (_lastLocation?.Key == location.Key) return "";
                _lastLocation = location;
                _ui.UpdateSetup(slot, CurrentChoice());
                BeginOverview(player);
                return "";
            case "hero":
                _lastTarget = AimCatalog.FindTarget(key) ?? throw new CommandException(L.T("Неизвестный герой", "Unknown hero"));
                break;
            case "move":
                _lastMove = AimCatalog.FindMove(key) ?? throw new CommandException(L.T("Неизвестная сложность", "Unknown difficulty"));
                break;
            default:
                throw new CommandException(L.T("Неизвестный выбор: ", "Unknown choice: ") + group);
        }

        _ui.UpdateSetup(slot, CurrentChoice());
        return "";
    }

    void BeginOverview(CCitadelPlayerController player)
    {
        var location = _lastLocation ?? AimCatalog.Locations[0];
        var generation = ++_overviewGeneration;
        var slot = player.Slot;
        var fade = MathF.Max(0.05f, Config.Aim.FadeSeconds);
        _ui.Fade(slot, true, fade);
        Timer.Once(((double)fade + 0.08).Seconds(), () => GuardSession("overview", () =>
        {
            if (generation != _overviewGeneration || !_ui.IsMenuOpen(slot) || _ui.MenuPage(slot) != TrainerUi.SetupPage) return;
            if (Config.CleanMapOnDrill && !_cleaner.Active) _cleaner.Apply();
            _session.Enter(player, location, location.Spot);
            _session.ShowOverview();
            _ui.Fade(slot, false, fade * 1.6f);
        }));
    }

    void LeaveSetup(int slot)
    {
        _overviewGeneration++;
        _ui.Fade(slot, false, 0.1f);
        if (_session.Slot == slot) _session.ClearOverview();
    }

    string ExitTraining(int slot)
    {
        if (_drill is { IsRunning: true })
        {
            _drill.Stop("exit");
            _drill = null;
        }

        _ui.CloseMenu(slot);
        _session.End("exit");
        return L.T("Режим тренировки выключен", "Training mode is off");
    }

    void OnMenuChanged(int slot, bool open)
    {
        var controller = Players.GetAllControllers().FirstOrDefault(c => c.Slot == slot);
        var pawn = controller == null ? null : EntityText.Safe(() => controller.GetHeroPawn());
        if (open)
        {
            var frozen = pawn != null && pawn.Freeze(null, true);
            _drillLog.Line($"menu: open slot={slot} frozen={frozen}");
            return;
        }

        _overviewGeneration++;
        if (_session.Slot == slot) _session.ClearOverview();
        pawn?.Unfreeze();
        _drillLog.Line($"menu: closed slot={slot}");
    }

    string CleanMap(bool on)
    {
        if (!on)
        {
            _cleaner.Restore();
            return L.T("Крипы и нейтралы снова появляются", "Troopers and neutrals spawn again");
        }

        var removed = _cleaner.Apply();
        return L.T("Карта очищена: убрано ", "Map cleared: removed ") + removed;
    }

    string SaveSpot(CCitadelPlayerController player)
    {
        var pawn = RequirePawn(player);
        SavedSpot.From(pawn.Position, pawn.CameraAngles.Y).Save(SpotPath);
        return L.T("Место запомнено", "Spot saved") + $": {pawn.Position.X:F0} {pawn.Position.Y:F0} {pawn.Position.Z:F0}";
    }

    string ClearSpot()
    {
        if (File.Exists(SpotPath)) File.Delete(SpotPath);
        return L.T("Место сброшено: тренировка начнётся в миде", "Spot reset: trainings start at mid");
    }

    string TeleportToMid(CCitadelPlayerController player)
    {
        var spot = Config.MidSpot;
        RequirePawn(player).TeleportWithView(spot.Position, new Vector3(0f, spot.Yaw, 0f));
        return L.T("Телепорт в мид", "Teleported to mid");
    }

    string KickBots()
    {
        var drillSlot = -1;
        if (_drill is { IsRunning: true })
        {
            drillSlot = _drill.BotSlot;
            _drill.Stop("kickbots");
            FinishDrill();
        }

        var slots = Players.GetAllControllers().Where(c => c.IsBot).Select(c => c.Slot).Where(slot => slot != drillSlot).ToList();
        foreach (var slot in slots) Server.Kick(slot);
        return L.T("Убрано ботов: ", "Bots removed: ") + (slots.Count + (drillSlot >= 0 ? 1 : 0));
    }

    string ToggleProbe()
    {
        if (_probe.Enabled)
        {
            _probe.Stop();
            return L.T("Запись событий выключена", "Event log is off");
        }

        _probe.Start();
        return L.T("Запись событий включена: logs/probe.log", "Event log is on: logs/probe.log");
    }

    string SpawnBotAtAim(CCitadelPlayerController player)
    {
        var pawn = RequirePawn(player);
        var point = SpawnPoint(pawn, out var mode);
        var bot = Bots.Add(Heroes.Atlas, EnemyTeam(pawn), point, BotDifficulty.Hard, assignLane: false);
        _probe.Line("SPAWN", $"bot {EntityText.Describe(bot)} mode={mode} dist={Vector3.Distance(pawn.Position, point):F0}");
        return bot == null ? L.T("Бот не создан", "Bot not created") : L.T("Бот создан", "Bot created") + $" ({mode})";
    }

    string SpawnCreepAtAim(CCitadelPlayerController player)
    {
        var pawn = RequirePawn(player);
        var point = SpawnPoint(pawn, out var mode);
        var trooper = CNPC_Trooper.Create(point, EnemyTeam(pawn), TrooperType.Normal);
        _probe.Line("SPAWN", $"trooper {EntityText.Describe(trooper)} mode={mode} dist={Vector3.Distance(pawn.Position, point):F0}");
        return trooper == null ? L.T("Крип не создан", "Trooper not created") : L.T("Крип создан", "Trooper created") + $" ({mode})";
    }

    void Poll()
    {
        WriteState();
        PollRemote();
        PollLaunch();
        if (Human() is { } human) HoldPawn(human);
    }

    void WriteState()
    {
        var humans = Players.GetAllControllers().Where(c => !c.IsBot).ToList();
        var hero = humans.Any(c => EntityText.Safe(() => c.GetHeroPawn()) != null);
        var panels = humans.Any(c => _ui.HasPanels(c.Slot));
        try
        {
            File.WriteAllText(Path.Combine(Config.DataDir, "state.json"), $"{{\"humans\":{humans.Count},\"hero\":{(hero ? "true" : "false")},\"panels\":{(panels ? "true" : "false")}}}");
        }
        catch (IOException)
        {
        }
    }

    void PollLaunch()
    {
        var path = Path.Combine(Config.DataDir, "launch.json");
        if (!File.Exists(path))
        {
            GreetHuman();
            return;
        }

        var human = Human();
        var panels = human != null && _ui.HasPanels(human.Slot);
        if (human == null || !panels && HumanWithHero() == null)
        {
            _launchReadyPolls = 0;
            _launchNoPanelPolls = 0;
            return;
        }

        if (panels)
        {
            if (++_launchReadyPolls < LaunchReadyPolls) return;
        }
        else
        {
            _launchReadyPolls = 0;
            if (++_launchNoPanelPolls < LaunchNoPanelPolls) return;
        }
        _launchReadyPolls = 0;
        _launchNoPanelPolls = 0;
        _greetedSlot = human.Slot;

        string mode;
        string place;
        string target;
        string move;
        string[] options;
        try
        {
            var stale = DateTime.Now - File.GetLastWriteTime(path) > TimeSpan.FromMinutes(LaunchStaleMinutes);
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            mode = document.RootElement.TryGetProperty("mode", out var value) ? value.GetString() ?? "" : "";
            string Text(string name) => document.RootElement.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() ?? "" : "";
            place = Text("location");
            target = Text("target");
            move = Text("move");
            UseLanguage(Text("language"), Text("names"), Text("menuKey"));
            options = document.RootElement.TryGetProperty("options", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(o => o.ValueKind == JsonValueKind.String ? o.GetString() ?? "" : "").ToArray()
                : Array.Empty<string>();
            File.Delete(path);
            if (stale)
            {
                _drillLog.Line($"launch: stale request [{mode}] dropped");
                return;
            }
        }
        catch (IOException)
        {
            return;
        }
        catch (JsonException)
        {
            File.Delete(path);
            return;
        }

        Run($"launch {mode} {place} {target} {move} {string.Join(' ', options)}".TrimEnd(), () => ApplyLaunch(human, mode, place, panels, target, move, options));
    }

    string ApplyLaunch(CCitadelPlayerController player, string mode, string place, bool panels, string targetKey = "", string moveKey = "", IReadOnlyList<string>? options = null)
    {
        if (DrillCatalog.Find(mode) is { } kind)
        {
            var setup = SetupFor(kind.Key);
            setup.SetInOrder(options ?? Array.Empty<string>());
            _lastKind = kind.Key;
            if (panels)
            {
                _picked = kind.Key;
                return BeginStart(player) + $"выбор стороны открыт: {kind.Key} {setup.Keys}";
            }
            if (Config.CleanMapOnDrill && !_cleaner.Active) _cleaner.Apply();
            TeleportToMid(player);
            PrintNoPanels(player, $"/drill {kind.Key} {setup.Keys}");
            return $"без панелей: перенос в мид, подсказка в чат ({kind.Key} {setup.Keys})";
        }

        var location = place.Length == 0 ? null : AimCatalog.FindLocation(place);
        if (AimCatalog.FindTarget(targetKey) is { } target) _lastTarget = target;
        if (AimCatalog.FindMove(moveKey) is { } move) _lastMove = move;
        if (!panels)
        {
            if (Config.CleanMapOnDrill && !_cleaner.Active) _cleaner.Apply();
            TeleportToMid(player);
            PrintNoPanels(player, $"/drill aim {_lastTarget.Key} {_lastMove.Key}" + (location == null ? "" : " " + location.Key) + " (abrams|venator|haze, easy|medium|hard)");
            return "без панелей: перенос в мид, подсказка в чат" + (location == null ? "" : $" ({location.Key})");
        }
        _picked = mode == AimKind ? AimKind : "";
        if (mode == AimKind)
        {
            _lastKind = AimKind;
            if (location != null) _lastLocation = location;
        }
        BeginStart(player);
        return $"выбор стороны открыт: {mode} ({(_lastLocation ?? AimCatalog.Locations[0]).Key} {_lastTarget.Key} {_lastMove.Key})";
    }

    static void PrintNoPanels(CCitadelPlayerController player, string command)
    {
        Chat.PrintToChat(player, L.T("Trainer: меню недоступно — игра запущена без панелей Deadworks.", "Trainer: no menu — the game was started without Deadworks panels."));
        Chat.PrintToChat(player, L.T("Старт из чата: ", "Start from chat: ") + command);
    }

    static CCitadelPlayerController? HumanWithHero()
    {
        var human = Players.GetAllControllers().FirstOrDefault(c => !c.IsBot);
        var pawn = human == null ? null : EntityText.Safe(() => human.GetHeroPawn());
        return pawn != null && pawn.Health > 0 ? human : null;
    }

    void GreetHuman()
    {
        var human = Human();
        if (human == null)
        {
            _greetedSlot = -1;
            _picked = "";
        }
        if (human == null || human.Slot == _greetedSlot || !_ui.HasPanels(human.Slot) && HumanWithHero() == null)
        {
            _launchReadyPolls = 0;
            _launchNoPanelPolls = 0;
            return;
        }

        var panels = _ui.HasPanels(human.Slot);
        if (panels ? ++_launchReadyPolls < LaunchReadyPolls : ++_launchNoPanelPolls < LaunchNoPanelPolls) return;
        _launchReadyPolls = 0;
        _launchNoPanelPolls = 0;
        _greetedSlot = human.Slot;
        if (_drill is { IsRunning: true } || _ui.IsMenuOpen(human.Slot)) return;
        Run("greet", () => Greet(human, panels));
    }

    string Greet(CCitadelPlayerController player, bool panels)
    {
        if (!panels)
        {
            PrintNoPanels(player, NoPanelCommands);
            return "no panels, chat hint";
        }
        BeginStart(player);
        return "side menu open";
    }

    void PollMenuRequest()
    {
        var now = Environment.TickCount64;
        if (now < _menuRequestAtMs) return;
        _menuRequestAtMs = now + MenuRequestMs;
        var path = Path.Combine(Config.DataDir, "menu.request");
        if (!File.Exists(path)) return;

        string[] words;
        try
        {
            var stale = DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromSeconds(MenuRequestStaleSeconds);
            words = File.ReadAllText(path).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            File.Delete(path);
            if (stale) return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        UseLanguage(Part(words, 1), Part(words, 2), "");
        var human = Human();
        Run("menu request", () => human == null ? "no player" : RequestMenu(human));
    }

    string RequestMenu(CCitadelPlayerController player)
    {
        ToggleMenu(player);
        return _ui.IsMenuOpen(player.Slot) ? "menu open" : _ui.HasPanels(player.Slot) || player.IsBot ? "menu closed" : "no panels, chat hint";
    }

    MenuContext MenuContextFor(int slot)
    {
        var last = _lastKind == AimKind ? L.T("Аим", "Aim") : L.Stored(DrillCatalog.Find(_lastKind)?.Title ?? "");
        return new MenuContext(_drill is { IsRunning: true }, _session.Active && _session.Slot == slot, last, _state.MenuKey, _picked, _start?.Team ?? _state.Side, _state.PlayerHero);
    }

    void RestoreState()
    {
        _state = MenuState.Load(Config.DataDir);
        L.Use(_state.Language, _state.Names);
        _lastLocation = AimCatalog.FindLocation(_state.Location) ?? _lastLocation;
        _lastTarget = AimCatalog.FindTarget(_state.Hero) ?? _lastTarget;
        _lastMove = AimCatalog.FindMove(_state.Move) ?? _lastMove;
        if (DrillCatalog.Find(_state.Kind) != null) _lastKind = _state.Kind;
    }

    void UseLanguage(string language, string names, string menuKey)
    {
        L.Use(language, names);
        if (menuKey.Length > 0) _state.MenuKey = menuKey;
        SaveState();
    }

    void SaveState()
    {
        _state.Language = L.Key;
        _state.Names = L.NamesKey;
        _state.Kind = _lastKind;
        _state.Location = _lastLocation?.Key ?? "";
        _state.Hero = _lastTarget.Key;
        _state.Move = _lastMove.Key;
        foreach (var (key, setup) in _setups) _state.Drills[key] = setup.Keys;
        try
        {
            _state.Save(Config.DataDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _drillLog.Line("menu state not saved: " + e.Message);
        }
    }

    void PollRemote()
    {
        var path = Path.Combine(Config.DataDir, "remote.txt");
        if (!File.Exists(path)) return;

        string[] lines;
        try
        {
            lines = File.ReadAllLines(path);
            File.Delete(path);
        }
        catch (IOException)
        {
            return;
        }

        foreach (var line in lines)
        {
            var text = line.Trim();
            if (text.Length == 0) continue;
            _drillLog.Line($"remote: [{text}] -> {Run("remote " + text, () => RunRemote(text))}");
        }
    }

    string RunRemote(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var arg = words.Length > 1 ? words[1] : "";
        if (words[0] == "status")
        {
            WriteStatus();
            return "ok";
        }

        if (words[0] == "scan")
        {
            ScanArena();
            return "ok";
        }

        if (words[0] == "dump")
        {
            foreach (var group in Entities.All.GroupBy(e => EntityText.Safe(() => e.DesignerName) ?? "?").OrderBy(g => g.Key))
                _drillLog.Line($"dump: {group.Key} x{group.Count()}");
            return "ok";
        }

        if (words[0] == "lanes")
        {
            _drillLog.Line("lanes: enum " + string.Join(", ", Enum.GetValues<LaneColor>().Select(v => $"{v}={(int)v}")));
            foreach (var rope in Entities.ByClass<CCitadelZiplinePath>())
                _drillLog.Line($"lanes: rope #{rope.EntityIndex} lane={rope.Lane} pos={rope.Position}");
            foreach (var group in Entities.ByClass<CNPC_Trooper>().GroupBy(t => t.Lane))
                _drillLog.Line($"lanes: troopers lane={group.Key} count={group.Count()} avgX={group.Average(t => t.Position.X):F0} minX={group.Min(t => t.Position.X):F0} maxX={group.Max(t => t.Position.X):F0}");
            return "ok";
        }

        if (words[0] == "navscan")
        {
            var cx = float.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture);
            var cy = float.Parse(words[2], System.Globalization.CultureInfo.InvariantCulture);
            var half = words.Length > 3 ? int.Parse(words[3]) : 1000;
            var step = words.Length > 4 ? int.Parse(words[4]) : 100;
            var lines = new List<string>();
            for (var x = -half; x <= half; x += step)
            {
                for (var y = -half; y <= half; y += step)
                {
                    var levels = new SortedSet<int>();
                    for (var z = -1000f; z <= 1400f; z += 60f)
                    {
                        var nav = Nav.GetNearestPoint(new Vector3(cx + x, cy + y, z), 45f);
                        if (nav.HasValue && MathF.Abs(nav.Value.X - (cx + x)) < 30f && MathF.Abs(nav.Value.Y - (cy + y)) < 30f) levels.Add((int)MathF.Round(nav.Value.Z / 8f) * 8);
                    }
                    lines.Add($"{cx + x:F0} {cy + y:F0} {string.Join(",", levels)}");
                }
            }
            File.WriteAllLines(Path.Combine(Config.DataDir, $"navscan_{words[1]}_{words[2]}.txt"), lines);
            return "ok " + lines.Count;
        }

        if (words[0] == "selftest")
        {
            var place = AimCatalog.FindLocation(arg) ?? throw new CommandException("unknown location");
            var stand = Bots.Add(Heroes.Haze, 2, place.Spot.Position, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException("stand-in bot failed");
            var controller = stand.Controller ?? throw new CommandException("stand-in has no controller");
            return StartAim(controller, words.Length > 2 ? words[2] : "", words.Length > 3 ? words[3] : "", place.Key);
        }

        if (words[0] == "lang")
        {
            UseLanguage(arg, words.Length > 2 ? words[2] : "", "");
            return $"{L.Key} {L.NamesKey}";
        }

        if (words[0] == "launchtest")
        {
            var stand = Bots.Add(Heroes.Haze, 2, Config.MidSpot.Position, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException("stand-in bot failed");
            var controller = stand.Controller ?? throw new CommandException("stand-in has no controller");
            if (DrillCatalog.Find(arg) != null)
                return ApplyLaunch(controller, arg, "", words.Length <= 2 || words[2] != "nopanels", "", "", words.Skip(3).ToArray());
            return ApplyLaunch(controller, arg, words.Length > 2 ? words[2] : "", words.Length <= 3 || words[3] != "nopanels", words.Length > 4 ? words[4] : "", words.Length > 5 ? words[5] : "");
        }

        if (words[0] == "heroinfo")
        {
            foreach (var hero in PlayerCatalog.Sorted)
            {
                var data = ((Heroes)hero.Id).GetHeroData();
                _drillLog.Line($"heroinfo: {hero.Key} " + (data == null ? "no data" : $"available={data.AvailableInGame} disabled={data.Disabled} state={data.DevelopmentState} limited={data.LimitedTesting} needs={data.NeedsTesting} dev={data.InDevelopment} ally={data.AllyBotDifficulty} enemy={data.EnemyBotDifficulty}"));
            }
            return "ok";
        }

        if (words[0] == "botadd")
        {
            var added = Bots.Add(Enum.TryParse<Heroes>(arg, true, out var wanted) ? wanted : Heroes.Haze, 2, Config.MidSpot.Position, BotDifficulty.Hard, assignLane: false);
            return $"{arg} pawn={EntityText.Describe(added)} hero={added?.HeroID}";
        }

        if (words[0] == "starttest")
        {
            var controller = Players.GetAllControllers().FirstOrDefault(c => c.IsBot && c.Slot == _start?.Slot)
                ?? Bots.Add(Heroes.Haze, 2, Config.MidSpot.Position, BotDifficulty.Hard, assignLane: false)?.Controller
                ?? throw new CommandException("stand-in bot failed");
            _picked = words.Length > 3 ? words[3] : "";
            ChooseSide(controller, arg);
            return ChooseHero(controller, words.Length > 2 ? words[2] : "") + " @" + _ui.MenuPage(controller.Slot);
        }

        if (words[0] == "drillstop") return StopDrill();

        if (words[0] == "menutest")
        {
            var stand = Bots.Add(Heroes.Haze, 2, Config.MidSpot.Position, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException("stand-in bot failed");
            var controller = stand.Controller ?? throw new CommandException("stand-in has no controller");
            return string.Join(" | ", words.Skip(1).Select(command => command + " -> " + command switch
            {
                "toggle" => RequestMenu(controller),
                "greet" => Greet(controller, true),
                _ => RunMenuCommand(controller, command),
            } + " @" + (_ui.IsMenuOpen(controller.Slot) ? _ui.MenuPage(controller.Slot) : "closed")));
        }

        if (words[0] == "drilltest")
        {
            var stand = Bots.Add(Enum.TryParse<Heroes>(Config.StandInHero, true, out var standHero) ? standHero : Heroes.Haze, 2, Config.MidSpot.Position, BotDifficulty.Hard, assignLane: false) ?? throw new CommandException("stand-in bot failed");
            var controller = stand.Controller ?? throw new CommandException("stand-in has no controller");
            return StartDrill(controller, arg, words.Skip(2).ToArray());
        }

        if (words[0] == "lab")
        {
            if (arg == "stop") return StopDrill();
            if (_drill is not LabDrill lab)
            {
                if (_drill is { IsRunning: true }) _drill.Stop("restart");
                if (!_cleaner.Active) _cleaner.Apply();
                lab = new LabDrill(_drillLog, _probe, _cleaner, Config.MidSpot.Position, Config.MidSpot.Yaw);
                lab.Start();
                _drill = lab;
            }
            return lab.Command(words[1..]);
        }

        if (words[0] == "stopdrill") return StopDrill();
        if (words[0] == "kickbots") return KickBots();

        if (words[0] == "path")
        {
            var v = words.Skip(1).Select(w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var from = Nav.GetNearestPoint(new Vector3(v[0], v[1], v[2]), 80f);
            var to = Nav.GetNearestPoint(new Vector3(v[3], v[4], v[5]), 80f);
            if (!from.HasValue || !to.HasValue) return $"no nav point from={from} to={to}";
            var path = Nav.FindPath(from.Value, to.Value, 0, false, true);
            if (path == null) return "no path";
            _drillLog.Line($"path: length={path.Length:F0} " + string.Join(" > ", path.Waypoints.Select(w => $"{w.Position.X:F0},{w.Position.Y:F0},{w.Position.Z:F0}:{w.Traverse}")));
            return "ok " + path.Waypoints.Count;
        }

        if (words[0] == "ents")
        {
            var shown = 0;
            foreach (var entity in Entities.All)
            {
                var name = EntityText.Safe(() => entity.DesignerName) ?? "";
                if (!name.Contains(arg, StringComparison.OrdinalIgnoreCase)) continue;
                if (++shown > 120) break;
                var lane = entity is CCitadelZiplinePath rope ? " lane=" + rope.Lane : "";
                _drillLog.Line($"ents: {name} #{entity.EntityIndex} team={EntityText.Safe(() => (int?)entity.TeamNum)} pos={EntityText.Safe(() => entity.Position.ToString())}{lane}");
            }
            return "ok " + shown;
        }

        if (words[0] == "tp")
        {
            var who = _session.Player ?? throw new CommandException("no session");
            var v = words.Skip(1).Select(w => float.Parse(w, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            RequirePawn(who).Teleport(position: new Vector3(v[0], v[1], v[2]), velocity: Vector3.Zero);
            return "ok";
        }

        if (words[0] == "overview")
        {
            foreach (var place in AimCatalog.Locations)
            {
                var view = OverviewCamera.For(place, Config.Aim);
                _drillLog.Line($"overview: {place.Key} distance={view.Distance:F0} pitch={view.Pitch:F0} yaw={view.Yaw:F0} height={view.Height:F0} visible={view.Visible}/{view.Checked} clear={view.ClearLine}");
                if (words.Length > 1 && words[1] == "all")
                    foreach (var group in OverviewCamera.Candidates(place, Config.Aim).GroupBy(c => (c.View.Pitch, c.EyeDistance)))
                    {
                        var top = group.MaxBy(c => c.Score)!;
                        _drillLog.Line($"overview:   {place.Key} pitch={top.View.Pitch:F0} eye={top.EyeDistance:F0} yaw={top.View.Yaw:F0} height={top.View.Height:F0} camera={top.View.Distance:F0} visible={top.View.Visible} clear={top.View.ClearLine} score={top.Score:F1}");
                    }
            }
            return "ok";
        }

        var human = Players.GetAllControllers().FirstOrDefault(c => !c.IsBot) ?? _session.Player ?? throw new CommandException("no human player connected");
        switch (words[0])
        {
            case "menu":
                ToggleMenu(human);
                return _ui.IsMenuOpen(human.Slot) ? "menu open" : "menu closed";
            case "ui":
                OnUiCommand(human, arg);
                return "sent";
            default:
                throw new CommandException("unknown remote command");
        }
    }

    void ScanArena()
    {
        var center = Config.MidSpot.Position;
        foreach (var height in new[] { 30f, 90f, 200f })
        {
            var origin = center + new Vector3(0f, 0f, height);
            for (var degrees = 0; degrees < 360; degrees += 10)
            {
                var direction = EntityText.FlatForward(degrees);
                var trace = CGameTrace.Create();
                Trace.SimpleTrace(origin, origin + direction * 4000f, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
                var hit = origin + direction * (4000f * trace.Fraction);
                _drillLog.Line($"scan: h={height:F0} deg={degrees} dist={4000f * trace.Fraction:F0} x={hit.X:F0} y={hit.Y:F0} solid={trace.StartInSolid}");
            }
        }

        for (var x = -1400; x <= 1400; x += 100)
        {
            var row = "";
            for (var y = -1400; y <= 1400; y += 100)
            {
                var point = new Vector3(x, y, center.Z);
                var nav = Nav.GetNearestPoint(point, 60f);
                row += nav.HasValue && MathF.Abs(nav.Value.Z - center.Z) < 40f ? "#" : ".";
            }
            _drillLog.Line($"nav: x={x,5} {row}");
        }
    }

    void WriteStatus()
    {
        _drillLog.Line($"status: drill={(_drill is { IsRunning: true } ? _drill.Name : "none")} clean={_cleaner.Active} botAi={Bots.AiEnabled}");
        foreach (var controller in Players.GetAllControllers())
        {
            var slot = controller.Slot;
            var pawn = EntityText.Safe(() => controller.GetHeroPawn());
            _drillLog.Line($"status: slot={slot} name={controller.PlayerName} bot={controller.IsBot} pawn={EntityText.Describe(pawn)} team={EntityText.Safe(() => (int?)pawn?.TeamNum)} pos={EntityText.Safe(() => pawn?.Position.ToString())} bootstrap={UI.HasClientBootstrap(slot)} menuOpen={_ui.IsMenuOpen(slot)} page={_ui.MenuPage(slot)} panels=[{string.Join(",", UI.ClientPanels(slot))}]");
        }
        foreach (var name in new[] { "npc_trooper", "npc_trooper_neutral", "npc_super_neutral", "npc_trooper_boss" })
            _drillLog.Line($"status: {name} x{Entities.ByDesignerName(name).Count()}");
    }

    void Guard(string where, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            _drillLog.Line($"error in {where}: {e}");
            var failed = _drill;
            _drill = null;
            try
            {
                failed?.Stop("error");
            }
            catch (Exception stopError)
            {
                _drillLog.Line($"error in stop: {stopError.Message}");
            }
        }
    }

    void GuardSession(string where, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            _drillLog.Line($"error in {where}: {e}");
            try
            {
                _session.End("error");
            }
            catch (Exception endError)
            {
                _drillLog.Line($"error in session end: {endError.Message}");
            }
        }
    }

    void LogEntity(string action, CBaseEntity? entity)
    {
        if (!_probe.Enabled) return;
        var name = EntityText.Safe(() => entity?.DesignerName) ?? "?";
        _probe.Count($"entity {action} {name}");
        if (OrbNames.IsMatch(name))
            _probe.Line("ENTITY", $"{action} {EntityText.Describe(entity)} pos={EntityText.Safe(() => entity?.Position.ToString())}");
    }

    Vector3 SpawnPoint(CCitadelPlayerPawn pawn, out string mode)
    {
        var angles = pawn.CameraAngles;
        var pitch = angles.X * MathF.PI / 180f;
        var flat = EntityText.FlatForward(angles.Y);
        var forward = new Vector3(flat.X * MathF.Cos(pitch), flat.Y * MathF.Cos(pitch), -MathF.Sin(pitch));

        var eye = pawn.EyePosition;
        var trace = CGameTrace.Create();
        Trace.SimpleTrace(eye, eye + forward * AimSpawnMaxDistance, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, pawn);
        var didHit = trace.Fraction < 1f && !trace.StartInSolid;
        var hitPosition = eye + forward * (AimSpawnMaxDistance * trace.Fraction);
        var hitDistance = AimSpawnMaxDistance * trace.Fraction;

        Vector3 point;
        if (didHit && hitDistance >= AimSpawnMinDistance)
        {
            point = hitPosition + trace.HitNormal * SurfaceBackoff;
            mode = "aim";
        }
        else
        {
            point = pawn.Position + flat * FrontSpawnDistance;
            mode = "front";
        }

        var snapped = Nav.GetNearestPoint(point, NavSnapDistance);
        var result = snapped ?? point;

        _spawnLog.Line($"mode={mode} pos={pawn.Position} eye={eye} camera={angles} forward={forward} didHit={didHit} startInSolid={trace.StartInSolid} fraction={trace.Fraction:F3} hitDist={hitDistance:F0} hitPos={hitPosition} normal={trace.HitNormal} hitEnt={EntityText.Describe(EntityText.Safe(() => trace.HitEntity))} point={point} snapped={(snapped.HasValue ? snapped.Value.ToString() : "none")}");
        return result;
    }

    static string Part(string[] parts, int index)
    {
        return index < parts.Length ? parts[index] : "";
    }

    static CCitadelPlayerController RequirePlayer(Caller caller)
    {
        return caller.Player ?? throw new CommandException(L.T("Команда работает только из игры", "This command works only in the game"));
    }

    static CCitadelPlayerPawn RequirePawn(CCitadelPlayerController player)
    {
        return player.GetHeroPawn() ?? throw new CommandException(L.T("Нет героя: сначала зайди в игру", "No hero: join the game first"));
    }

    static int EnemyTeam(CBaseEntity pawn)
    {
        return pawn.TeamNum == 2 ? 3 : 2;
    }

    static bool IsHero(CBaseEntity? entity)
    {
        return EntityText.Safe(() => entity != null && entity.Is<CCitadelPlayerPawn>());
    }
}
