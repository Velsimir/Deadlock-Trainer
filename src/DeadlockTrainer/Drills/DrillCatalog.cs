using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed record DrillChoice(string Key, string Name, string Description);

public sealed record DrillOption(string Key, string Title, DrillChoice[] Choices)
{
    public DrillChoice Find(string key)
    {
        return Choices.FirstOrDefault(c => c.Key == key) ?? Choices[0];
    }
}

public sealed record DrillKind(string Key, string Title, DrillOption[] Options);

public sealed class DrillSetup
{
    readonly Dictionary<string, string> _values = new();

    public DrillSetup(DrillKind kind)
    {
        Kind = kind;
        foreach (var option in kind.Options) _values[option.Key] = option.Choices[0].Key;
    }

    public DrillKind Kind { get; }

    public string this[string option] => _values[option];

    public DrillChoice Choice(string option)
    {
        return Kind.Options.First(o => o.Key == option).Find(_values[option]);
    }

    public bool Set(string option, string key)
    {
        var found = Kind.Options.FirstOrDefault(o => o.Key == option);
        if (found == null || found.Choices.All(c => c.Key != key)) return false;
        _values[option] = key;
        return true;
    }

    public void SetInOrder(IReadOnlyList<string> keys)
    {
        for (var i = 0; i < keys.Count && i < Kind.Options.Length; i++)
        {
            if (keys[i].Length == 0 || keys[i] == "-") continue;
            if (!Set(Kind.Options[i].Key, keys[i]))
                throw new CommandException($"{L.Stored(Kind.Options[i].Title)}: {string.Join(", ", Kind.Options[i].Choices.Select(c => c.Key))}");
        }
    }

    public DrillSetup Copy()
    {
        var copy = new DrillSetup(Kind);
        foreach (var pair in _values) copy._values[pair.Key] = pair.Value;
        return copy;
    }

    public string Id => string.Join("|", Kind.Options.Select(o => _values[o.Key]));

    public string Text => string.Join("  ·  ", Kind.Options.Select(o => Choice(o.Key).Name));

    public string Keys => string.Join(" ", Kind.Options.Select(o => _values[o.Key]));
}

public static class DrillCatalog
{
    static readonly DrillChoice[] Levels =
    {
        new("easy", "Лёгкий", "Бот реагирует медленно и часто ошибается"),
        new("medium", "Средний", "Бот реагирует как обычный игрок"),
        new("hard", "Сложный", "Бот реагирует быстро и почти не ошибается"),
    };

    public static readonly DrillKind Lane = new("lane", "Денаи и добивание", new[]
    {
        new DrillOption("lane", "Линия", new[]
        {
            new DrillChoice("yellow", "Жёлтая линия", "Крипы обеих сторон сходятся в центре жёлтой линии"),
            new DrillChoice("blue", "Синяя линия", "Крипы обеих сторон сходятся в центре синей линии"),
            new DrillChoice("green", "Зелёная линия", "Крипы обеих сторон сходятся в центре зелёной линии"),
        }),
        new DrillOption("level", "Бот-соперник", Levels),
        new DrillOption("fight", "Поведение бота", new[]
        {
            new DrillChoice("off", "Только крипы и сферы", "Бот добивает твоих крипов и стреляет по сферам, тебя не трогает"),
            new DrillChoice("on", "Ещё стреляет по тебе", "Между крипами и сферами бот стреляет по тебе; смерть — возврат к вышке и штраф"),
        }),
    });

    public static readonly DrillKind Parry = new("parry", "Парри", new[]
    {
        new DrillOption("mode", "Режим", new[]
        {
            new DrillChoice("heavy", "Парируй удар", "Бот рядом бьёт сильной атакой в случайный момент — поставь парирование"),
            new DrillChoice("sound", "Невидимый бот", "То же, но бота не видно: ориентируйся по звуку замаха"),
            new DrillChoice("feint", "Бей и уводи", "Бей бота сильной атакой; он иногда ставит парирование — успей увести удар в сторону"),
            new DrillChoice("spell", "Контрчары", "Стой в круге: способности летят с разных сторон, парируй их с предметом «Контрчары»"),
        }),
        new DrillOption("level", "Сложность", Levels),
    });

    public static readonly DrillKind Combo = new("combo", "Комбо", new[]
    {
        new DrillOption("target", "Бот", AimCatalog.Targets.Select(t => new DrillChoice(t.Key, t.Name, t.Size)).ToArray()),
        new DrillOption("move", "Движение", new[]
        {
            new DrillChoice("stand", "Стоит", "Бот стоит на месте перед тобой"),
            new DrillChoice("walk", "Ходит", "Бот ходит по арене"),
        }),
        new DrillOption("power", "Способности", new[]
        {
            new DrillChoice("base", "Открыты", "Все четыре способности открыты без улучшений"),
            new DrillChoice("max", "Все улучшения", "Все четыре способности с тремя улучшениями"),
        }),
    });

    public static readonly DrillKind[] Kinds = { Lane, Parry, Combo };

    public static DrillKind? Find(string key)
    {
        return Kinds.FirstOrDefault(k => k.Key == key);
    }
}
