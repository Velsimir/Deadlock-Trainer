using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public abstract class TimedDrill : DrillBase
{
    const int HudIntervalMs = 200;
    const int GoLabelMs = 800;
    const int FlashMs = 1300;

    protected readonly TrainerConfig Config;
    protected readonly CCitadelPlayerController Player;
    protected readonly FileLog Log;
    protected readonly TrainerUi Ui;
    protected readonly Random Random = new();

    int _playerHero;
    int _hudToken;
    int _lastCount = -1;
    long _goMs;
    long _clearGoMs;
    long _nextHudMs;
    long _flashUntilMs;
    bool _chat;

    protected int PlayerSlot = -1;
    protected int PlayerIndex = -1;
    protected int PlayerTeam;
    protected bool StandIn;
    protected bool Started;
    protected long StartMs;
    protected long EndMs;

    protected TimedDrill(TrainerConfig config, CCitadelPlayerController player, FileLog log, TrainerUi ui, DrillSetup setup)
    {
        Config = config;
        Player = player;
        Log = log;
        Ui = ui;
        Setup = setup;
    }

    public override string Name => Setup.Kind.Key;

    public DrillSetup Setup { get; }

    public CCitadelPlayerController Controller => Player;

    public bool IsStandIn => StandIn;

    public string StopReason { get; private set; } = "";

    public DrillRecord? Record { get; private set; }

    public DrillRecord? Best { get; private set; }

    protected abstract int DurationSeconds { get; }

    protected abstract float Score { get; }

    protected abstract void Prepare(CCitadelPlayerPawn pawn);

    protected abstract void Tick(long now, CCitadelPlayerPawn pawn);

    protected abstract void Cleanup();

    protected abstract string StatsLine();

    protected abstract IReadOnlyList<(string Label, string Value)> Rows();

    protected virtual void Warmup(long now, CCitadelPlayerPawn pawn)
    {
    }

    protected virtual void OnBegin(long now)
    {
    }

    protected CCitadelPlayerPawn? Pawn => EntityText.Safe(() => Player.GetHeroPawn());

    public override void Start()
    {
        var pawn = Player.GetHeroPawn() ?? throw new CommandException(L.T("Нет героя: сначала зайди в игру", "No hero: join the game first"));
        PlayerSlot = Player.Slot;
        PlayerIndex = pawn.EntityIndex;
        _playerHero = (int)pawn.HeroID;
        PlayerTeam = pawn.TeamNum;
        StandIn = Player.IsBot;

        Bots.SetAiEnabled(false);
        Prepare(pawn);

        var now = Environment.TickCount64;
        _goMs = now + Math.Max(0, Config.Aim.CountdownSeconds) * 1000L;
        _chat = !Ui.HasPanels(PlayerSlot);
        _hudToken = Ui.ShowHud(PlayerSlot);
        Ui.SetHud(PlayerSlot, "timer", FormatTime(DurationSeconds * 1000L));
        Ui.SetHud(PlayerSlot, "stats", L.Stored(Setup.Text));
        IsRunning = true;
        UpdateCountdown(now);
        Log.Line($"{Name}: start setup=[{Setup.Keys}] player#{PlayerIndex} hero={_playerHero} team={PlayerTeam} standIn={StandIn} duration={DurationSeconds} panels={!_chat}");
    }

    public override void Stop(string reason)
    {
        if (!IsRunning) return;
        IsRunning = false;
        StopReason = reason;

        var now = Environment.TickCount64;
        var seconds = Started ? (Math.Min(now, EndMs) - StartMs) / 1000f : 0f;
        Ui.HideHud(PlayerSlot, _hudToken);

        if (Started && reason != "unload")
        {
            var rows = Rows();
            if (EntityText.Safe(() => Player.GetHeroPawn()) is { } own) _playerHero = (int)own.HeroID;
            var record = new DrillRecord(Name, Setup.Id, Setup.Text, reason, seconds, Score, _playerHero, rows);
            Record = record;
            Log.Line($"{Name}: stop reason={reason} seconds={seconds:F1} score={record.Score:F1} player={_playerHero} | {string.Join("; ", rows.Select(r => r.Label + " " + r.Value))}");
            try
            {
                Best = DrillStore.Best(Config.DataDir, Name, Setup.Id);
                if (!StandIn) DrillStore.Append(Config.DataDir, record);
            }
            catch (IOException e)
            {
                Log.Line($"{Name}: result store failed: {e.Message}");
            }

            if (_chat && EntityText.Safe(() => Player.IsValid))
                Chat.PrintToChat(Player, $"[Trainer] {Setup.Kind.Title}: {string.Join(" | ", rows.Select(r => r.Label + " " + r.Value))}");
        }
        else
        {
            Log.Line($"{Name}: stop reason={reason} started={Started}");
        }

        Cleanup();
    }

    public void Abort()
    {
        IsRunning = false;
        StopReason = "error";
        Ui.HideHud(PlayerSlot, _hudToken);
        Cleanup();
    }

    public override void OnGameFrame()
    {
        if (!IsRunning) return;
        var pawn = Pawn;
        if (pawn == null)
        {
            Stop("player-lost");
            return;
        }

        var now = Environment.TickCount64;
        if (!Started)
        {
            if (now >= _goMs) Begin(now);
            else
            {
                UpdateCountdown(now);
                Warmup(now, pawn);
            }
            return;
        }

        if (now >= EndMs)
        {
            Stop("time");
            return;
        }

        Tick(now, pawn);
        if (!IsRunning) return;

        if (_clearGoMs != 0 && now >= _clearGoMs)
        {
            _clearGoMs = 0;
            Ui.SetHud(PlayerSlot, "countdown", "");
        }

        if (_flashUntilMs != 0 && now >= _flashUntilMs)
        {
            _flashUntilMs = 0;
            Ui.SetHud(PlayerSlot, "zone_in", "");
            Ui.SetHud(PlayerSlot, "zone_out", "");
        }

        if (now < _nextHudMs) return;
        _nextHudMs = now + HudIntervalMs;
        Ui.SetHud(PlayerSlot, "timer", FormatTime(EndMs - now));
        Ui.SetHud(PlayerSlot, "stats", StatsLine());
    }

    protected void Flash(bool good, string text)
    {
        _flashUntilMs = Environment.TickCount64 + FlashMs;
        Ui.SetHud(PlayerSlot, "zone_in", good ? text : "");
        Ui.SetHud(PlayerSlot, "zone_out", good ? "" : text);
    }

    protected void Hold(bool good, string text)
    {
        _flashUntilMs = 0;
        Ui.SetHud(PlayerSlot, "zone_in", good ? text : "");
        Ui.SetHud(PlayerSlot, "zone_out", good ? "" : text);
    }

    protected static void Press(CCitadelUserCmdPB usercmd, InputButton buttons)
    {
        if (buttons == InputButton.None) return;
        usercmd.Base ??= new CBaseUserCmdPB();
        usercmd.Base.ButtonsPb ??= new CInButtonStatePB();
        usercmd.Base.ButtonsPb.Buttonstate1 |= (ulong)buttons;
    }

    protected static void HealFull(CCitadelPlayerPawn? pawn)
    {
        if (pawn == null) return;
        var max = pawn.MaxHealth;
        if (max > 0 && pawn.Health < max) pawn.Health = max;
    }

    protected static Vector3 Flat(Vector3 value)
    {
        return new Vector3(value.X, value.Y, 0f);
    }

    protected static Vector3 Direction(Vector3 from, Vector3 to)
    {
        var flat = Flat(to - from);
        return flat.LengthSquared() < 1f ? new Vector3(1f, 0f, 0f) : Vector3.Normalize(flat);
    }

    protected static float YawOf(Vector3 direction)
    {
        return MathF.Atan2(direction.Y, direction.X) * 180f / MathF.PI;
    }

    protected float Between(float min, float max)
    {
        return min + (float)Random.NextDouble() * (max - min);
    }

    const float HomeTolerance = 250f;
    Vector3? _home;
    float _homeYaw;

    protected void Place(CCitadelPlayerPawn pawn, Vector3 position, float yaw)
    {
        _home = position;
        _homeYaw = yaw;
        pawn.TeleportWithView(position, new Vector3(0f, yaw, 0f));
    }

    void Begin(long now)
    {
        Started = true;
        StartMs = now;
        EndMs = now + DurationSeconds * 1000L;
        _clearGoMs = now + GoLabelMs;
        Ui.SetHud(PlayerSlot, "countdown", "GO!");
        if (_chat) Chat.PrintToChat(Player, "[Trainer] GO!");
        Log.Line($"{Name}: go");
        if (StandIn && _home.HasValue && Pawn is { } pawn && Vector3.Distance(pawn.Position, _home.Value) > HomeTolerance)
        {
            pawn.TeleportWithView(_home.Value, new Vector3(0f, _homeYaw, 0f));
            Log.Line($"{Name}: stand-in moved to start again");
        }
        OnBegin(now);
    }

    void UpdateCountdown(long now)
    {
        var left = (int)Math.Ceiling((_goMs - now) / 1000.0);
        if (left == _lastCount || left <= 0) return;
        _lastCount = left;
        Ui.SetHud(PlayerSlot, "countdown", left.ToString());
        if (_chat) Chat.PrintToChat(Player, $"[Trainer] {left}");
    }

    static string FormatTime(long ms)
    {
        var total = (int)Math.Ceiling(Math.Max(0, ms) / 1000.0);
        return $"{total / 60}:{total % 60:00}";
    }
}
