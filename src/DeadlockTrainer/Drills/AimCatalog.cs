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

    public static AimTarget? FindTarget(string key)
    {
        return Targets.FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public static AimMove? FindMove(string key)
    {
        return Moves.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }
}
