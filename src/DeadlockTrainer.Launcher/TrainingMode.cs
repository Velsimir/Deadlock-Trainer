namespace DeadlockTrainer.Launcher;

public sealed record ModeOption(string Key, string Caption, (string Text, string Value)[] Choices, int Width);

public sealed record TrainingMode(string Key, string Title, string Description, bool Available, string? Link = null, string? Badge = null, ModeOption[]? Options = null, string ScoreTitle = "Счёт")
{
    static readonly (string Text, string Value)[] Levels = [("лёгкий", "easy"), ("средний", "medium"), ("сложный", "hard")];

    public static readonly TrainingMode[] All =
    {
        new("aim", "Аим", "Стрельба по движущемуся боту.", true),
        new("lane", "Денаи и добивание", "Добивание, сферы душ, денаи.", true, Options:
        [
            new("lane", "Линия", [("жёлтая", "yellow"), ("синяя", "blue"), ("зелёная", "green")], 124),
            new("level", "Бот", Levels, 124),
            new("fight", "По тебе", [("не стреляет", "off"), ("стреляет", "on")], 150),
        ]),
        new("parry", "Парри и ближний бой", "Парирование ударов и способностей.", true, Options:
        [
            new("mode", "Режим", [("удар бота", "heavy"), ("невидимый бот", "sound"), ("бей и уводи", "feint"), ("контрчары", "spell")], 180),
            new("level", "Бот", Levels, 124),
        ]),
        new("combo", "Комбо способностей", "Связки способностей: урон и время.", true, Options:
        [
            new("target", "Цель", [("Абрамс", "abrams"), ("Венатор", "venator"), ("Хейз", "haze")], 124),
            new("move", "Бот", [("стоит", "stand"), ("ходит", "walk")], 110),
            new("power", "Сила", [("1 уровень", "base"), ("всё улучшено", "max")], 150),
        ], ScoreTitle: "Лучший урон"),
        new("movement", "Мувмент", "Паркурные карты для мувмента — в приложении Hyperline.", false, "https://hyperline.gg/movement", "Открыть сайт"),
    };

    public static TrainingMode? Find(string key)
    {
        return All.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }
}
