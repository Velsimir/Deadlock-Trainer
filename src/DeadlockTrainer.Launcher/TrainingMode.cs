namespace DeadlockTrainer.Launcher;

public sealed record TrainingMode(string Key, string TitleRu, string TitleEn, string DescriptionRu, string DescriptionEn, string ShortRu, string ShortEn, string ScoreRu = "Счёт", string ScoreEn = "Score", string? Link = null)
{
    public const string AimKey = "aim";
    public const string LaneKey = "lane";

    public static readonly TrainingMode[] All =
    {
        new(AimKey, "Аим", "Aim", "Стрельба по движущемуся боту: меткость, попадания в голову, время в зоне.", "Shooting a moving bot: accuracy, headshots, time in the zone.", "Аим", "Aim"),
        new(LaneKey, "Денаи и добивание", "Last hits & denies", "Добивание крипов, сферы душ и денаи против бота на линии.", "Last hits, soul orbs and denies against a bot on the lane.", "Денаи", "Denies"),
        new("parry", "Парри и ближний бой", "Parry & melee", "Парирование ударов и способностей, бот-невидимка, увод удара.", "Parrying hits and abilities, an invisible bot, steering your melee away.", "Парри", "Parry"),
        new("combo", "Комбо способностей", "Ability combo", "Связки способностей: урон и время.", "Ability chains: damage and time.", "Комбо", "Combo", "Лучший урон", "Best damage"),
        new("movement", "Мувмент", "Movement", "Паркурные карты для мувмента — в приложении Hyperline.", "Parkour maps for movement — in the Hyperline app.", "Мувмент", "Movement", Link: "https://hyperline.gg/movement"),
    };

    public string Title => L.T(TitleRu, TitleEn);

    public string Description => L.T(DescriptionRu, DescriptionEn);

    public string Short => L.T(ShortRu, ShortEn);

    public string ScoreTitle => L.T(ScoreRu, ScoreEn);

    public bool Available => Link == null;

    public static TrainingMode? Find(string key)
    {
        return All.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }
}
