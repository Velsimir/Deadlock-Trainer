using DeadlockTrainer.Drills;
using DeadworksManaged.Api;
using DeadworksManaged.Api.Utils;

namespace DeadlockTrainer;

public partial class TrainerPlugin
{
    const int StartTimeoutMs = 10000;
    const int StartStepMs = 100;
    const int StartRetryMs = 2000;

    sealed class StartFlow
    {
        public int Slot;
        public int Team;
        public PlayerHero? Hero;
        public bool Applying;
        public bool TeamAsked;
        public long DeadlineMs;
        public long NextMs;
        public long RetryMs;
        public int Asked;
    }

    StartFlow? _start;
    string _picked = "";

    string BeginStart(CCitadelPlayerController player)
    {
        if (_drill is { IsRunning: true }) _drill.Stop("restart");
        _drill = null;
        LeaveSetup(player.Slot);
        _session.End("start");
        _start = new StartFlow { Slot = player.Slot, Team = _state.Side };
        _ui.ShowMenuPage(player.Slot, TrainerUi.SidePage);
        return "";
    }

    string ChooseSide(CCitadelPlayerController player, string key)
    {
        var side = PlayerCatalog.FindSide(int.TryParse(key, out var team) ? team : 0) ?? throw new CommandException(L.T("Неизвестная сторона", "Unknown side"));
        if (_start is { Applying: true }) return "";
        _start = new StartFlow { Slot = player.Slot, Team = side.Team };
        _ui.ShowMenuPage(player.Slot, TrainerUi.HeroPage);
        return "";
    }

    string ChooseHero(CCitadelPlayerController player, string key)
    {
        var hero = PlayerCatalog.Find(key) ?? throw new CommandException(L.T("Неизвестный герой", "Unknown hero"));
        if (_start is { Applying: true }) return "";
        var flow = _start ??= new StartFlow { Slot = player.Slot, Team = _state.Side };
        var now = Environment.TickCount64;
        flow.Hero = hero;
        flow.Applying = true;
        flow.TeamAsked = false;
        flow.DeadlineMs = now + StartTimeoutMs;
        flow.NextMs = now + StartStepMs;
        flow.RetryMs = now + StartRetryMs;
        flow.Asked = 1;

        _state.Side = flow.Team;
        _state.PlayerHero = hero.Key;
        SaveState();

        var pawn = EntityText.Safe(() => player.GetHeroPawn());
        try
        {
            if (pawn == null && player.TeamNum != flow.Team) player.ChangeTeam(flow.Team, false);
            if (pawn == null || (int)pawn.HeroID != hero.Id) player.SelectHero((Heroes)hero.Id);
        }
        catch
        {
            flow.Applying = false;
            throw;
        }
        return L.T("Загружаю героя: ", "Loading the hero: ") + hero.Name;
    }

    void PollStart()
    {
        if (_start is not { Applying: true } flow) return;
        var now = Environment.TickCount64;
        if (now < flow.NextMs) return;
        flow.NextMs = now + StartStepMs;

        var player = Players.GetAllControllers().FirstOrDefault(c => c.Slot == flow.Slot);
        if (player == null)
        {
            _start = null;
            return;
        }

        var pawn = EntityText.Safe(() => player.GetHeroPawn());
        var ready = pawn != null && pawn.Health > 0 && (int)pawn.HeroID == flow.Hero!.Id;
        if (ready && pawn!.TeamNum != flow.Team && !flow.TeamAsked)
        {
            flow.TeamAsked = true;
            player.ChangeTeam(flow.Team);
            return;
        }

        if (ready && pawn!.TeamNum == flow.Team)
        {
            flow.Applying = false;
            _start = null;
            Run($"start side={flow.Team} hero={flow.Hero!.Key} asked={flow.Asked}", () => FinishStart(player));
            return;
        }

        if (now < flow.DeadlineMs)
        {
            if (now < flow.RetryMs || ready) return;
            flow.RetryMs = now + StartRetryMs;
            flow.Asked++;
            player.SelectHero((Heroes)flow.Hero!.Id);
            return;
        }

        flow.Applying = false;
        _drillLog.Line($"start: timeout side={flow.Team} hero={flow.Hero!.Key} pawn={EntityText.Describe(pawn)} now={EntityText.Safe(() => pawn?.HeroID)} team={EntityText.Safe(() => (int?)pawn?.TeamNum)}");
        _ui.SetMenuStatus(flow.Slot, L.T("Герой не загрузился, выбери ещё раз", "The hero did not load, pick again"));
    }

    string FinishStart(CCitadelPlayerController player)
    {
        if (Config.CleanMapOnDrill && !_cleaner.Active) _cleaner.Apply();
        TeleportToMid(player);
        _ui.ShowMenuPage(player.Slot, TrainerUi.MainPage);
        HoldPawn(player);
        var pawn = EntityText.Safe(() => player.GetHeroPawn());
        return $"menu main, pawn={EntityText.Describe(pawn)} hero={pawn?.HeroID} team={pawn?.TeamNum} frozen={pawn?.IsFrozen}";
    }

    void HoldPawn(CCitadelPlayerController player)
    {
        if (!_ui.IsMenuOpen(player.Slot)) return;
        var pawn = EntityText.Safe(() => player.GetHeroPawn());
        if (pawn is { Health: > 0, IsFrozen: false }) pawn.Freeze(null, true);
    }

    static CCitadelPlayerController? Human()
    {
        return Players.GetAllControllers().FirstOrDefault(c => !c.IsBot);
    }
}
