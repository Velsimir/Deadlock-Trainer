namespace DeadlockTrainer.Launcher;

public sealed record TrainingMode(string Key, string Title, string Description, bool Available, string? Link = null, string? Badge = null)
{
    public static readonly TrainingMode[] All =
    {
        new("aim", "Аим", "Стрельба по движущемуся боту. Линия, цель и сложность — в игре.", true),
        new("movement", "Мувмент", "Паркурные карты для мувмента — в приложении Hyperline.", false, "https://hyperline.gg/movement", "Открыть сайт"),
        new("lasthit", "Ласт-хит и денай", "Добивание крипов и отбор сфер душ.", false),
        new("combo", "Комбо способностей", "Связки способностей на манекене.", false),
        new("parry", "Движение и парри", "Парирование атак ближнего боя.", false),
    };

    public static TrainingMode? Find(string key)
    {
        return All.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }
}
