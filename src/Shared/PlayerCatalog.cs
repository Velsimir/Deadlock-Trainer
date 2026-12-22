using System.Globalization;

namespace DeadlockTrainer;

public sealed record PlayerHero(int Id, string Key, string Russian, string English, string Card)
{
    public string Name => L.NamesInEnglish ? English : Russian;

    public string Image => $"file://{{images}}/heroes/{Card}_card.psd";
}

public sealed record PlayerSide(int Team, string Russian, string English)
{
    public string Name => L.NamesInEnglish ? English : Russian;
}

public static class PlayerCatalog
{
    public static readonly PlayerSide[] Sides =
    [
        new(2, "Тайный Король", "The Hidden King"),
        new(3, "Архиматерь", "The Archmother"),
    ];

    static readonly PlayerHero[] All =
    [
        new(1, "inferno", "Инфернус", "Infernus", "inferno"),
        new(2, "gigawatt", "Семь", "Seven", "gigawatt"),
        new(3, "hornet", "Виндикта", "Vindicta", "hornet"),
        new(4, "ghost", "Леди Гайст", "Lady Geist", "spectre"),
        new(6, "atlas", "Абрамс", "Abrams", "bull"),
        new(7, "wraith", "Тень", "Wraith", "wraith"),
        new(8, "forge", "Макгиннис", "McGinnis", "engineer"),
        new(10, "chrono", "Парадокс", "Paradox", "chrono"),
        new(11, "dynamo", "Динамо", "Dynamo", "sumo"),
        new(12, "kelvin", "Кельвин", "Kelvin", "kelvin"),
        new(13, "haze", "Пелена", "Haze", "haze"),
        new(14, "astro", "Холлидей", "Holliday", "astro"),
        new(15, "bebop", "Бибоп", "Bebop", "bebop"),
        new(16, "nano", "Калико", "Calico", "nano"),
        new(17, "orion", "Серый Коготь", "Grey Talon", "archer"),
        new(18, "krill", "Мо и Мелкий", "Mo & Krill", "digger"),
        new(19, "shiv", "Заточка", "Shiv", "shiv"),
        new(20, "tengu", "Плющик", "Ivy", "tengu"),
        new(25, "warden", "Дозорный", "Warden", "warden"),
        new(27, "yamato", "Ямато", "Yamato", "yamato"),
        new(31, "lash", "Хлыст", "Lash", "lash"),
        new(35, "viscous", "Вязкус", "Viscous", "viscous"),
        new(50, "synth", "Карман", "Pocket", "synth"),
        new(52, "mirage", "Мираж", "Mirage", "mirage"),
        new(58, "viper", "Гадюка", "Vyper", "kali"),
        new(60, "magician", "Синклер", "Sinclair", "magician"),
        new(63, "vampirebat", "Мина", "Mina", "vampirebat"),
        new(64, "drifter", "Скиталец", "Drifter", "drifter"),
        new(65, "priest", "Венатор", "Venator", "priest"),
        new(66, "frank", "Виктор", "Victor", "frank"),
        new(67, "bookworm", "Пейдж", "Paige", "bookworm"),
        new(69, "doorman", "Швейцар", "The Doorman", "doorman"),
        new(72, "punkgoat", "Билли", "Billy", "punkgoat"),
        new(76, "necro", "Грейвс", "Graves", "necro"),
        new(77, "fencer", "Аполлон", "Apollo", "fencer"),
        new(78, "deadpack", "Дохлый Дэнни", "Deadman Danny", "deadpack"),
        new(79, "familiar", "Дрём", "Rem", "familiar"),
        new(80, "werewolf", "Сильвер", "Silver", "werewolf"),
        new(81, "unicorn", "Селеста", "Celeste", "unicorn"),
        new(84, "ratking", "Крысиный король", "Rat King", "ratking"),
        new(85, "chessmaster", "Соломон", "Solomon", "chessmaster"),
        new(86, "artist", "Виолетта", "Violet", "artist"),
        new(87, "nurse", "Сестра Хэрроу", "Nurse Harrow", "nurse"),
        new(88, "baba", "Буся", "Baba", "baba"),
    ];

    public static IEnumerable<PlayerHero> Sorted => All.OrderBy(h => h.Name, StringComparer.Create(CultureInfo.GetCultureInfo(L.NamesInEnglish ? "en-US" : "ru-RU"), false));

    public static PlayerHero? Find(string key)
    {
        return All.FirstOrDefault(h => h.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public static PlayerHero? Find(int id)
    {
        return All.FirstOrDefault(h => h.Id == id);
    }

    public static PlayerSide? FindSide(int team)
    {
        return Sides.FirstOrDefault(s => s.Team == team);
    }
}
