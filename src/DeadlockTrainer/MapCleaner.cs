using DeadworksManaged.Api;
using ITimer = DeadworksManaged.Api.ITimer;

namespace DeadlockTrainer;

public sealed class MapCleaner
{
    static readonly string[] UnwantedNames = { "npc_trooper", "npc_trooper_neutral", "npc_super_neutral" };

    static readonly (string Name, string Clean, string Default)[] Settings =
    {
        ("citadel_trooper_spawn_enabled", "0", "1"),
        ("citadel_neutral_spawn_enabled", "0", "1"),
        ("citadel_midboss_initial_spawn_time_override", "999999", "-1"),
        ("citadel_midboss_spawn_interval_override", "999999", "-1"),
    };

    readonly FileLog _log;
    readonly ITimer _timer;
    readonly HashSet<int> _kept = new();

    public MapCleaner(FileLog log, ITimer timer)
    {
        _log = log;
        _timer = timer;
    }

    public bool Active { get; private set; }

    public void Keep(CBaseEntity entity)
    {
        _kept.Add(EntityText.IndexOf(entity));
    }

    public void ForgetIndex(int index)
    {
        _kept.Remove(index);
    }

    public void Forget(CBaseEntity entity)
    {
        _kept.Remove(EntityText.IndexOf(entity));
    }

    public int Apply()
    {
        Active = true;
        Run("sv_cheats 1");
        foreach (var setting in Settings)
            Run($"{setting.Name} {setting.Clean}");

        var removed = 0;
        foreach (var name in UnwantedNames)
        {
            foreach (var entity in Entities.ByDesignerName(name).ToList())
            {
                if (!IsUnwanted(entity) || _kept.Contains(EntityText.IndexOf(entity))) continue;
                entity.Remove();
                removed++;
            }
        }

        _log.Line($"clean: applied, removed={removed}");
        return removed;
    }

    public void Restore()
    {
        Active = false;
        foreach (var setting in Settings)
            Run($"{setting.Name} {setting.Default}");
        _log.Line("clean: restored");
    }

    public void OnEntitySpawned(CBaseEntity entity)
    {
        if (!Active || !IsUnwanted(entity)) return;
        _timer.NextTick(() =>
        {
            if (!Active || !EntityText.Safe(() => entity.IsValid) || _kept.Contains(EntityText.IndexOf(entity))) return;
            entity.Remove();
        });
    }

    static bool IsUnwanted(CBaseEntity entity)
    {
        var name = EntityText.Safe(() => entity.DesignerName);
        return name != null && Array.IndexOf(UnwantedNames, name) >= 0;
    }

    void Run(string command)
    {
        Server.ExecuteCommand(command);
    }
}
