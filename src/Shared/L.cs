using System.Globalization;
using System.Text.RegularExpressions;

namespace DeadlockTrainer;

public static class L
{
    public const string RussianKey = "ru";
    public const string EnglishKey = "en";
    public const string RussianNames = "russian";
    public const string EnglishNames = "english";
    const string Separator = "  ·  ";

    static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");
    static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");
    static readonly Regex OutOf = new(@"^(\d+) из (\d+)$", RegexOptions.Compiled);

    public static bool English { get; private set; }

    public static bool NamesInEnglish { get; private set; }

    public static string Key => English ? EnglishKey : RussianKey;

    public static string NamesKey => NamesInEnglish ? EnglishNames : RussianNames;

    public static CultureInfo Culture => English ? EnglishCulture : RussianCulture;

    public static void Use(string? language, string? names)
    {
        if (!string.IsNullOrEmpty(language)) English = language == EnglishKey;
        if (!string.IsNullOrEmpty(names)) NamesInEnglish = names == EnglishNames;
    }

    public static string T(string russian, string english)
    {
        return English ? english : russian;
    }

    public static string Stored(string russian)
    {
        if (Names.TryGetValue(russian, out var name)) return NamesInEnglish ? name : russian;
        if (russian.Contains(Separator)) return string.Join(Separator, russian.Split(Separator).Select(Stored));
        if (!English) return russian;
        if (Texts.TryGetValue(russian, out var text)) return text;
        var match = OutOf.Match(russian);
        return match.Success ? $"{match.Groups[1].Value} of {match.Groups[2].Value}" : russian;
    }

    static readonly Dictionary<string, string> Names = new()
    {
        ["Абрамс"] = "Abrams",
        ["Венатор"] = "Venator",
        ["Хейз"] = "Haze",
        ["Бибоп: крюк"] = "Bebop: Hook",
        ["Пелена: усыпляющий кинжал"] = "Haze: Sleep Dagger",
        ["Серый Коготь: заряженный выстрел"] = "Grey Talon: Charged Shot",
        ["Синклер: магический снаряд"] = "Sinclair: Vexing Bolt",
        ["Заточка: метательные ножи"] = "Shiv: Serrated Knives",
        ["Вискоус: сгусток слизи"] = "Viscous: Splatter",
        ["Лэш: удар плетью"] = "Lash: Flog",
        ["Виндикта: ворон"] = "Vindicta: Crow Familiar",
    };

    static readonly Dictionary<string, string> Texts = new()
    {
        ["Аим"] = "Aim",
        ["Денаи и добивание"] = "Last hits & denies",
        ["Парри"] = "Parry",
        ["Комбо"] = "Combo",
        ["Линия"] = "Lane",
        ["Жёлтая"] = "Yellow",
        ["Синяя"] = "Blue",
        ["Зелёная"] = "Green",
        ["Жёлтая линия"] = "Yellow lane",
        ["Синяя линия"] = "Blue lane",
        ["Зелёная линия"] = "Green lane",
        ["Мид-босс"] = "Mid boss",
        ["Крипы обеих сторон сходятся в центре жёлтой линии"] = "Both trooper waves meet in the middle of the yellow lane",
        ["Крипы обеих сторон сходятся в центре синей линии"] = "Both trooper waves meet in the middle of the blue lane",
        ["Крипы обеих сторон сходятся в центре зелёной линии"] = "Both trooper waves meet in the middle of the green lane",
        ["Круглая арена под центром карты, ровный пол"] = "Round arena under the middle of the map, flat floor",
        ["Центр линии у моста: земля, мост и препятствия вокруг"] = "Middle of the lane at the bridge: ground, bridge and cover around",
        ["Бот-соперник"] = "Enemy bot",
        ["Поведение бота"] = "Bot behaviour",
        ["Только крипы и сферы"] = "Troopers and orbs only",
        ["Бот добивает твоих крипов и стреляет по сферам, тебя не трогает"] = "The bot last-hits your troopers and shoots the orbs, but leaves you alone",
        ["Ещё стреляет по тебе"] = "Shoots you too",
        ["Между крипами и сферами бот стреляет по тебе; смерть — возврат к вышке и штраф"] = "Between troopers and orbs the bot shoots you; dying sends you back to the tower with a penalty",
        ["Режим"] = "Mode",
        ["Парируй удар"] = "Parry the hit",
        ["Бот рядом бьёт сильной атакой в случайный момент — поставь парирование"] = "The bot next to you throws a heavy melee at a random moment — parry it",
        ["Невидимый бот"] = "Invisible bot",
        ["То же, но бота не видно: ориентируйся по звуку замаха"] = "The same, but you cannot see the bot: listen for the wind-up",
        ["Бей и уводи"] = "Hit and steer",
        ["Бей бота сильной атакой; он иногда ставит парирование — успей увести удар в сторону"] = "Heavy melee the bot; sometimes it parries — steer the swing away in time",
        ["Контрчары"] = "Counterspell",
        ["Стой в круге: способности летят с разных сторон, парируй их с предметом «Контрчары»"] = "Stay in the circle: abilities fly in from different sides, parry them with Counterspell",
        ["Сложность"] = "Difficulty",
        ["Лёгкий"] = "Easy",
        ["Средний"] = "Medium",
        ["Сложный"] = "Hard",
        ["Легко"] = "Easy",
        ["Средне"] = "Medium",
        ["Сложно"] = "Hard",
        ["Большая модель"] = "Large model",
        ["Средняя модель"] = "Medium model",
        ["Маленькая модель"] = "Small model",
        ["Бот реагирует медленно и часто ошибается"] = "The bot reacts slowly and often misses",
        ["Бот реагирует как обычный игрок"] = "The bot reacts like an average player",
        ["Бот реагирует быстро и почти не ошибается"] = "The bot reacts fast and hardly ever misses",
        ["Бот просто бегает по кругу и меняет направление"] = "The bot just runs around and changes direction",
        ["Бегает, прыгает и делает рывки в воздухе"] = "Runs, jumps and air-dashes",
        ["Прыжки и рывки в воздухе, отскоки от стен, скольжение после прыжка с рывком"] = "Jumps, air dashes, wall jumps and slides after a dash jump",
        ["Бот"] = "Bot",
        ["Движение"] = "Movement",
        ["Стоит"] = "Stands",
        ["Бот стоит на месте перед тобой"] = "The bot stands still in front of you",
        ["Ходит"] = "Walks",
        ["Бот ходит по арене"] = "The bot walks around the arena",
        ["Способности"] = "Abilities",
        ["Открыты"] = "Unlocked",
        ["Все четыре способности открыты без улучшений"] = "All four abilities unlocked, no upgrades",
        ["Все улучшения"] = "Fully upgraded",
        ["Все четыре способности с тремя улучшениями"] = "All four abilities with all three upgrades",
        ["Счёт"] = "Score",
        ["Добито лично"] = "Last hits",
        ["Сферы взяты выстрелом"] = "Orbs secured by shot",
        ["Сферы отняты ботом"] = "Orbs denied by the bot",
        ["Денаи"] = "Denies",
        ["Души в минуту"] = "Souls per minute",
        ["Урон от бота"] = "Damage from the bot",
        ["Смерти"] = "Deaths",
        ["Сильных ударов"] = "Heavy melees",
        ["Попал"] = "Landed",
        ["Увёл удар от парирования"] = "Steered away from a parry",
        ["Запарирован"] = "Got parried",
        ["Промах без парирования"] = "Missed without a parry",
        ["Способностей прилетело"] = "Abilities reached you",
        ["Отбито"] = "Parried back",
        ["Пропущено"] = "Got hit",
        ["Не долетело"] = "Never reached you",
        ["Лишние парирования"] = "Wasted parries",
        ["Ударов бота"] = "Bot attacks",
        ["Парировано"] = "Parried",
        ["Бот промахнулся"] = "Bot missed",
        ["Реакция, мс"] = "Reaction, ms",
        ["Лучший урон за комбо"] = "Best combo damage",
        ["Комбо выполнено"] = "Combos done",
        ["Средний урон"] = "Average damage",
        ["Лучшее время, с"] = "Best time, s",
        ["По заданному порядку"] = "In the set order",
        ["порядок не задан"] = "no order set",
        ["Добил бы бота"] = "Would have killed the bot",
    };
}
