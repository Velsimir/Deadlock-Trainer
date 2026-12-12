using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public enum MoveLevel
{
    Easy,
    Medium,
    Hard,
}

public sealed record AimTarget(string Key, Heroes Hero, string Name, string Grade, string Size, string Image);

public sealed record AimMove(string Key, MoveLevel Level, string Name, string Description);

public sealed record AimLocation(string Key, string Name, string Description, Vector3 Center, float Radius, float MinZ, float MaxZ, SavedSpot Spot, bool UseNav);

public static class AimCatalog
{
    public static readonly AimTarget[] Targets =
    {
        new("abrams", Heroes.Atlas, "Абрамс", "Легко", "Большая модель", "file://{images}/heroes/bull_card.psd"),
        new("venator", Heroes.Priest, "Венатор", "Средне", "Средняя модель", "file://{images}/heroes/priest_card.psd"),
        new("haze", Heroes.Haze, "Хейз", "Сложно", "Маленькая модель", "file://{images}/heroes/haze_card.psd"),
    };

    public static readonly AimMove[] Moves =
    {
        new("easy", MoveLevel.Easy, "Лёгкий", "Бот просто бегает по кругу и меняет направление"),
        new("medium", MoveLevel.Medium, "Средний", "Бегает, прыгает и делает рывки в воздухе"),
        new("hard", MoveLevel.Hard, "Сложный", "Прыжки и рывки в воздухе, отскоки от стен, скольжение после прыжка с рывком"),
    };

    public static IReadOnlyList<AimLocation> Locations { get; private set; } = Array.Empty<AimLocation>();

    public static void Configure(TrainerConfig config)
    {
        var aim = config.Aim;
        var lane = MathF.Max(300f, aim.LaneRadius);
        const string laneText = "Центр линии у моста: земля, мост и препятствия вокруг";
        Locations = new[]
        {
            new AimLocation("mid", "Мид-босс", "Круглая арена под центром карты, ровный пол", new Vector3(aim.ArenaX, aim.ArenaY, aim.ArenaZ), MathF.Max(150f, aim.ArenaRadius), aim.ArenaZ - 50f, aim.ArenaZ + 50f, config.MidSpot, false),
            new AimLocation("green", "Зелёная линия", laneText, new Vector3(7626f, 0f, 128f), lane, 90f, 450f, new SavedSpot { X = 7626f, Y = -320f, Z = 128f, Yaw = 90f }, true),
            new AimLocation("yellow", "Жёлтая линия", laneText, new Vector3(-7616f, 0f, 128f), lane, 90f, 450f, new SavedSpot { X = -7616f, Y = -320f, Z = 128f, Yaw = 90f }, true),
            new AimLocation("blue", "Синяя линия", laneText, new Vector3(0f, 0f, 248f), lane, 200f, 700f, new SavedSpot { X = 0f, Y = -420f, Z = 256f, Yaw = 90f }, true),
        };
    }

    public static AimLocation? FindLocation(string key)
    {
        return Locations.FirstOrDefault(l => l.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public static AimTarget? FindTarget(string key)
    {
        return Targets.FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public static AimMove? FindMove(string key)
    {
        return Moves.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }
}
