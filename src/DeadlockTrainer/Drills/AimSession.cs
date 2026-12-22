using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class AimSession
{
    const float BoundsBelow = 250f;
    const float BoundsAbove = 350f;
    const float CameraHoldSeconds = 7200f;
    const uint CameraContext = 74110;

    readonly TrainerConfig _config;
    readonly TrainerUi _ui;
    readonly FileLog _log;
    readonly ArenaVisuals _border = new();

    CCitadelPlayerController? _player;
    AimLocation? _location;
    SavedSpot _start = new();
    long _returnAtMs;
    int _returnShown = -1;
    int _returns;
    bool _overview;

    public AimSession(TrainerConfig config, TrainerUi ui, FileLog log)
    {
        _config = config;
        _ui = ui;
        _log = log;
    }

    public bool Active => _player != null;

    public int Slot { get; private set; } = -1;

    public CCitadelPlayerController? Player => _player;

    public AimLocation? Location => _location;

    public void Enter(CCitadelPlayerController player, AimLocation location, SavedSpot start)
    {
        if (_player != null && Slot != player.Slot) End("player-changed");
        if (_player == null)
        {
            _player = player;
            Slot = player.Slot;
            _returns = 0;
            _ui.ShowNotice(Slot);
            _log.Line($"session: begin slot={Slot}");
        }

        if (_location?.Key != location.Key)
        {
            _border.Remove();
            if (_config.Aim.BorderEnabled) _border.Create(location);
            _location = location;
            _log.Line($"session: arena {location.Key} border={_border.Count}");
        }

        _start = start;
        ClearReturn();
    }

    public void End(string reason)
    {
        if (_player == null) return;
        ClearOverview();
        _border.Remove();
        _ui.HideNotice(Slot);
        _log.Line($"session: end reason={reason} returns={_returns}");
        _player = null;
        _location = null;
        Slot = -1;
        _returnAtMs = 0;
        _returnShown = -1;
    }

    public void OnGameFrame()
    {
        if (_player == null || _location == null) return;
        if (!EntityText.Safe(() => _player.IsValid))
        {
            End("player-lost");
            return;
        }

        var pawn = EntityText.Safe(() => _player.GetHeroPawn());
        if (pawn == null || _ui.IsMenuOpen(Slot) || !Outside(pawn.Position))
        {
            ClearReturn();
            return;
        }

        var now = Environment.TickCount64;
        if (_returnAtMs == 0)
        {
            _returnAtMs = now + Math.Max(1, _config.Aim.ReturnSeconds) * 1000L;
            _log.Line($"session: outside at {pawn.Position.X:F0},{pawn.Position.Y:F0},{pawn.Position.Z:F0}, return in {_config.Aim.ReturnSeconds}");
            if (!_ui.HasPanels(Slot)) Chat.PrintToChat(_player, L.T($"[Trainer] Вне арены: возврат через {_config.Aim.ReturnSeconds} с", $"[Trainer] Out of the arena: back in {_config.Aim.ReturnSeconds} s"));
        }

        var left = (int)Math.Ceiling((_returnAtMs - now) / 1000.0);
        if (left <= 0)
        {
            _returns++;
            _returnAtMs = 0;
            _log.Line("session: returned to start");
            TeleportToStart();
            return;
        }

        if (left == _returnShown) return;
        _returnShown = left;
        _ui.SetNotice(Slot, L.T($"ВНЕ АРЕНЫ — возврат через {left}", $"OUT OF THE ARENA — back in {left}"));
    }

    public void TeleportToStart()
    {
        var pawn = _player == null ? null : EntityText.Safe(() => _player.GetHeroPawn());
        if (pawn == null) return;
        pawn.TeleportWithView(_start.Position, new Vector3(0f, _start.Yaw, 0f));
        ClearReturn();
    }

    public OverviewView? ShowOverview()
    {
        if (_player == null || _location == null) return null;
        var view = OverviewCamera.For(_location, _config.Aim);
        var pawn = EntityText.Safe(() => _player.GetHeroPawn());
        pawn?.TeleportWithView(_location.Spot.Position, new Vector3(view.Pitch, view.Yaw, 0f));

        var camera = _player.Camera;
        camera.Clear(CameraContext);
        camera.Lerp(CameraSetting.Target, view.Target, view.Target, CameraHoldSeconds, context: CameraContext);
        camera.Lerp(CameraSetting.Distance, view.Distance, view.Distance, CameraHoldSeconds, context: CameraContext);
        _player.SetCameraAngles(view.Pitch, view.Yaw, 0f);
        _overview = true;
        _log.Line($"session: overview {_location.Key} distance={view.Distance:F0} pitch={view.Pitch:F0} yaw={view.Yaw:F0} height={view.Height:F0} visible={view.Visible}/{view.Checked} clear={view.ClearLine}");
        return view;
    }

    public void ClearOverview()
    {
        if (!_overview || _player == null) return;
        _overview = false;
        if (!EntityText.Safe(() => _player.IsValid)) return;
        _player.Camera.Clear(CameraContext);
        _player.SetCameraAngles(0f, _start.Yaw, 0f);
        _log.Line("session: overview off");
    }

    bool Outside(Vector3 position)
    {
        var location = _location!;
        var flat = new Vector2(position.X - location.Center.X, position.Y - location.Center.Y).Length();
        return flat > location.Radius + _config.Aim.ReturnMargin
               || position.Z < location.MinZ - BoundsBelow
               || position.Z > location.MaxZ + BoundsAbove;
    }

    void ClearReturn()
    {
        if (_returnAtMs == 0 && _returnShown < 0) return;
        if (_returnAtMs != 0) _log.Line("session: back inside, return cancelled");
        _returnAtMs = 0;
        _returnShown = -1;
        if (Slot >= 0) _ui.SetNotice(Slot, "");
    }
}
