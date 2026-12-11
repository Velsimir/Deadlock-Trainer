using System.Numerics;
using System.Text.RegularExpressions;
using DeadlockTrainer.Drills;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;

namespace DeadlockTrainer;

public class TrainerPlugin : DeadworksPluginBase
{
    const float AimSpawnMaxDistance = 1500f;
    const float AimSpawnMinDistance = 100f;
    const float FrontSpawnDistance = 450f;
    const float SurfaceBackoff = 48f;
    const float NavSnapDistance = 400f;

    static readonly Regex OrbNames = new("orb|xp|soul|gold|currency", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex ParryNames = new("parr|stun|melee", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    readonly List<IHandle> _hooks = new();
    ProbeLog _probe = null!;
    FileLog _spawnLog = null!;
    FileLog _drillLog = null!;
    MapCleaner _cleaner = null!;
    TrainerUi _ui = null!;
    DrillBase? _drill;
    AimTarget _lastTarget = AimCatalog.Targets[^1];
    AimMove _lastMove = AimCatalog.Moves[1];

    [PluginConfig]
    public TrainerConfig Config { get; set; } = new();

    public override string Name => "Deadlock Trainer";

    string SpotPath => Path.Combine(Config.DataDir, "spot.json");

    public override void OnLoad(bool isReload)
    {
        _probe = new ProbeLog(Path.Combine(Config.LogDir, "probe.log"));
        _spawnLog = new FileLog(Path.Combine(Config.LogDir, "spawn.log"));
        _drillLog = new FileLog(Path.Combine(Config.LogDir, "drill.log"));
        _cleaner = new MapCleaner(_drillLog, Timer);
        _ui = new TrainerUi(_drillLog, OnUiCommand);

        _hooks.Add(NetMessages.HookOutgoing<CCitadelUserMessage_BulletHit>(OnBulletHitMessage));
        _hooks.Add(NetMessages.HookOutgoing<CCitadelUserMessage_Damage>(OnDamageMessage));
        _hooks.Add(Timer.Every(1.Seconds(), PollRemote));
        _drillLog.Line($"plugin: loaded reload={isReload}");
        Console.WriteLine($"[Trainer] loaded, reload={isReload}");
    }

    public override void OnUnload()
    {
        _drill?.Stop("unload");
        _drill = null;
        _ui.Dispose();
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

    [Command("drill", Description = "Start or stop a drill: /drill aim [abrams|venator|haze] [easy|medium|hard], /drill stop")]
    public void Drill(Caller caller, string action = "", string hero = "", string level = "")
    {
        var player = RequirePlayer(caller);
        switch (action.ToLowerInvariant())
        {
            case "aim":
                caller.Reply(Run($"drill aim {hero} {level}", () => StartAim(player, hero, level)));
                break;
            case "stop":
                caller.Reply(Run("drill stop", StopDrill));
                break;
            default:
                _drillLog.Line($"cmd: drill [{action}] -> help");
                caller.Reply("Упражнения: /drill aim [abrams|venator|haze] [easy|medium|hard] | /drill stop | меню: /menu");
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
                caller.Reply("Место: /spot save | /spot clear | /spot mid");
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
        if (_drill is { IsRunning: true }) Guard("frame", () => _drill.OnGameFrame());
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
                _ui.ShowMenuPage(slot, TrainerUi.HeroesPage);
                return "";
            case "hero":
                var picked = AimCatalog.FindTarget(Part(parts, 1)) ?? throw new CommandException("Неизвестный герой");
                _ui.ShowMenuPage(slot, TrainerUi.MovesPagePrefix + picked.Key);
                return "";
            case "back":
                _ui.ShowMenuPage(slot, Part(parts, 1) == "heroes" ? TrainerUi.HeroesPage : TrainerUi.MainPage);
                return "";
            case "go":
                return StartAim(player, Part(parts, 1), Part(parts, 2));
            case "aim":
            case "repeat":
                return StartAim(player, "", "");
            case "stop":
                return StopDrill();
            case "clean":
                return CleanMap(true);
            case "cleanoff":
                return CleanMap(false);
            case "mid":
                _ui.CloseMenu(slot);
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
                throw new CommandException("Неизвестная кнопка: " + command);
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
            return "Ошибка: " + e.Message;
        }
    }

    string ToggleMenu(CCitadelPlayerController player)
    {
        var slot = player.Slot;
        var open = _ui.ToggleMenu(slot);
        return open && !_ui.HasPanels(slot) ? "Меню отправлено, но клиент не сообщил о поддержке панелей Deadworks" : "";
    }

    string StartAim(CCitadelPlayerController player, string heroKey, string moveKey)
    {
        var target = heroKey.Length == 0 ? _lastTarget : AimCatalog.FindTarget(heroKey) ?? throw new CommandException("Герои: abrams, venator, haze");
        var move = moveKey.Length == 0 ? _lastMove : AimCatalog.FindMove(moveKey) ?? throw new CommandException("Уровни: easy, medium, hard");

        if (_drill is { IsRunning: true }) _drill.Stop("restart");
        _drill = null;
        _ui.CloseMenu(player.Slot);
        if (Config.CleanMapOnDrill && !_cleaner.Active) _cleaner.Apply();

        var drill = new AimDrill(Config, player, Timer, _drillLog, _ui, SavedSpot.Load(SpotPath) ?? Config.MidSpot, target, move);
        drill.Start();
        _drill = drill;
        _lastTarget = target;
        _lastMove = move;
        return $"Aim: {target.Name}, {move.Name}. Отсчёт {Config.Aim.CountdownSeconds}, затем {Config.Aim.DurationSeconds} с";
    }

    string StopDrill()
    {
        if (_drill is not { IsRunning: true }) return "Тренировка не идёт";
        _drill.Stop("command");
        _drill = null;
        return "Тренировка остановлена";
    }

    string CleanMap(bool on)
    {
        if (!on)
        {
            _cleaner.Restore();
            return "Крипы и нейтралы снова появляются";
        }

        var removed = _cleaner.Apply();
        return $"Карта очищена: убрано {removed}";
    }

    string SaveSpot(CCitadelPlayerController player)
    {
        var pawn = RequirePawn(player);
        SavedSpot.From(pawn.Position, pawn.CameraAngles.Y).Save(SpotPath);
        return $"Место запомнено: {pawn.Position.X:F0} {pawn.Position.Y:F0} {pawn.Position.Z:F0}";
    }

    string ClearSpot()
    {
        if (File.Exists(SpotPath)) File.Delete(SpotPath);
        return "Место сброшено: тренировка начнётся в миде";
    }

    string TeleportToMid(CCitadelPlayerController player)
    {
        var spot = Config.MidSpot;
        RequirePawn(player).TeleportWithView(spot.Position, new Vector3(0f, spot.Yaw, 0f));
        return "Телепорт в мид";
    }

    string KickBots()
    {
        var drillSlot = -1;
        if (_drill is { IsRunning: true })
        {
            drillSlot = _drill.BotSlot;
            _drill.Stop("kickbots");
            _drill = null;
        }

        var slots = Players.GetAllControllers().Where(c => c.IsBot).Select(c => c.Slot).Where(slot => slot != drillSlot).ToList();
        foreach (var slot in slots) Server.Kick(slot);
        return $"Убрано ботов: {slots.Count + (drillSlot >= 0 ? 1 : 0)}";
    }

    string ToggleProbe()
    {
        if (_probe.Enabled)
        {
            _probe.Stop();
            return "Запись событий выключена";
        }

        _probe.Start();
        return "Запись событий включена: logs/probe.log";
    }

    string SpawnBotAtAim(CCitadelPlayerController player)
    {
        var pawn = RequirePawn(player);
        var point = SpawnPoint(pawn, out var mode);
        var bot = Bots.Add(Heroes.Atlas, EnemyTeam(pawn), point, BotDifficulty.Hard, assignLane: false);
        _probe.Line("SPAWN", $"bot {EntityText.Describe(bot)} mode={mode} dist={Vector3.Distance(pawn.Position, point):F0}");
        return bot == null ? "Бот не создан" : $"Бот создан ({mode})";
    }

    string SpawnCreepAtAim(CCitadelPlayerController player)
    {
        var pawn = RequirePawn(player);
        var point = SpawnPoint(pawn, out var mode);
        var trooper = CNPC_Trooper.Create(point, EnemyTeam(pawn), TrooperType.Normal);
        _probe.Line("SPAWN", $"trooper {EntityText.Describe(trooper)} mode={mode} dist={Vector3.Distance(pawn.Position, point):F0}");
        return trooper == null ? "Крип не создан" : $"Крип создан ({mode})";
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

        var human = Players.GetAllControllers().FirstOrDefault(c => !c.IsBot) ?? throw new CommandException("no human player connected");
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
        return caller.Player ?? throw new CommandException("Команда работает только из игры");
    }

    static CCitadelPlayerPawn RequirePawn(CCitadelPlayerController player)
    {
        return player.GetHeroPawn() ?? throw new CommandException("Нет героя: сначала зайди в игру");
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
