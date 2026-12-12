using DeadlockTrainer.Drills;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;

namespace DeadlockTrainer;

public sealed class TrainerUi
{
    public const string MenuId = "trainer_menu";
    public const string HudId = "trainer_hud";
    public const string CountdownId = "trainer_countdown";
    public const string MainPage = "main";
    public const string LocationsPage = "locations";
    public const string HeroesPagePrefix = "heroes:";
    public const string MovesPagePrefix = "moves:";

    const string ClickEvent = "cmd";
    const string CountdownKey = "countdown";
    const string StatusKey = "status";

    static readonly (string Command, string Text)[] MainButtons =
    {
        ("pick", "Выбрать тренировку"),
        ("repeat", "Повторить последнюю"),
        ("stop", "Остановить тренировку"),
        ("clean", "Очистить карту"),
        ("cleanoff", "Вернуть крипов"),
        ("mid", "Телепорт в мид"),
        ("spotsave", "Запомнить это место"),
        ("spotclear", "Сбросить место на мид"),
        ("bot", "Бот под прицел"),
        ("creep", "Крип под прицел"),
        ("kickbots", "Убрать всех ботов"),
        ("probe", "Запись событий вкл/выкл"),
        ("close", "Закрыть меню"),
    };

    static readonly string[] GradeColors = { "#7fd18a", "#f2d58a", "#e58a7f" };

    sealed class HudState
    {
        public int Token;
        public Dictionary<string, string> Values = new();
    }

    readonly HashSet<int> _menuOpen = new();
    readonly Dictionary<int, string> _menuPage = new();
    readonly Dictionary<int, string> _menuStatus = new();
    readonly Dictionary<int, HudState> _hud = new();
    readonly FileLog _log;
    readonly Action<CCitadelPlayerController, string> _onCommand;
    int _nextToken;

    public TrainerUi(FileLog log, Action<CCitadelPlayerController, string> onCommand)
    {
        _log = log;
        _onCommand = onCommand;
        UI.Panel(MenuId).On(ClickEvent, OnMenuClick);
        UI.ClientResync += OnClientResync;
    }

    public void Dispose()
    {
        UI.ClientResync -= OnClientResync;
        foreach (var slot in _menuOpen.ToList()) CloseMenu(slot);
        foreach (var slot in _hud.Keys.ToList()) DestroyHud(slot);
    }

    public bool HasPanels(int slot)
    {
        return UI.HasClientBootstrap(slot);
    }

    public bool IsMenuOpen(int slot)
    {
        return _menuOpen.Contains(slot);
    }

    public string MenuPage(int slot)
    {
        return _menuPage.TryGetValue(slot, out var page) ? page : MainPage;
    }

    public bool ToggleMenu(int slot)
    {
        if (_menuOpen.Contains(slot))
        {
            CloseMenu(slot);
            return false;
        }

        _menuStatus.Remove(slot);
        _menuPage[slot] = MainPage;
        OpenMenu(slot);
        return true;
    }

    public void ShowMenuPage(int slot, string page)
    {
        _menuPage[slot] = page;
        _menuStatus.Remove(slot);
        if (_menuOpen.Contains(slot)) UI.Panel(MenuId).BuildLayout(RecipientFilter.Single(slot), MenuLayout(page));
    }

    public void CloseMenu(int slot)
    {
        if (!_menuOpen.Remove(slot)) return;
        var to = RecipientFilter.Single(slot);
        UI.Panel(MenuId).ReleaseCursor(to);
        UI.Panel(MenuId).DestroyLayout(to);
    }

    public void SetMenuStatus(int slot, string text)
    {
        _menuStatus[slot] = text;
        if (_menuOpen.Contains(slot)) UI.Panel(MenuId).Set(RecipientFilter.Single(slot), StatusKey, text);
    }

    public int ShowHud(int slot)
    {
        var state = new HudState { Token = ++_nextToken };
        _hud[slot] = state;
        BuildHud(slot);
        return state.Token;
    }

    public void SetHud(int slot, string key, string text)
    {
        if (!_hud.TryGetValue(slot, out var state)) return;
        if (state.Values.TryGetValue(key, out var current) && current == text) return;
        state.Values[key] = text;
        UI.Panel(PanelFor(key)).Set(RecipientFilter.Single(slot), key, text);
    }

    public void HideHud(int slot, int token)
    {
        if (_hud.TryGetValue(slot, out var state) && state.Token == token) DestroyHud(slot);
    }

    void DestroyHud(int slot)
    {
        _hud.Remove(slot);
        var to = RecipientFilter.Single(slot);
        UI.Panel(HudId).DestroyLayout(to);
        UI.Panel(CountdownId).DestroyLayout(to);
    }

    void BuildHud(int slot)
    {
        var to = RecipientFilter.Single(slot);
        UI.Panel(HudId).BuildLayout(to, HudLayout());
        UI.Panel(CountdownId).BuildLayout(to, CountdownLayout());
    }

    void OpenMenu(int slot)
    {
        _menuOpen.Add(slot);
        var to = RecipientFilter.Single(slot);
        UI.Panel(MenuId).BuildLayout(to, MenuLayout(MenuPage(slot)));
        UI.Panel(MenuId).RequestCursor(to);
        if (_menuStatus.TryGetValue(slot, out var status)) UI.Panel(MenuId).Set(to, StatusKey, status);
    }

    void OnMenuClick(UIEvent e)
    {
        var command = e.ArgAt(0);
        var caller = e.Caller;
        _log.Line($"ui: click [{command}] slot={caller?.Slot}");
        if (caller == null || command.Length == 0) return;
        _onCommand(caller, command);
    }

    void OnClientResync(int slot)
    {
        _log.Line($"ui: resync slot={slot}");
        if (_menuOpen.Contains(slot)) OpenMenu(slot);
        if (!_hud.TryGetValue(slot, out var state)) return;

        BuildHud(slot);
        var to = RecipientFilter.Single(slot);
        foreach (var pair in state.Values)
            UI.Panel(PanelFor(pair.Key)).Set(to, pair.Key, pair.Value);
    }

    static string PanelFor(string key)
    {
        return key == CountdownKey ? CountdownId : HudId;
    }

    static UINode MenuLayout(string page)
    {
        if (page == LocationsPage) return LocationsLayout();
        if (page.StartsWith(HeroesPagePrefix, StringComparison.Ordinal))
        {
            var location = AimCatalog.FindLocation(page[HeroesPagePrefix.Length..]);
            if (location != null) return HeroesLayout(location);
        }
        if (page.StartsWith(MovesPagePrefix, StringComparison.Ordinal))
        {
            var keys = page[MovesPagePrefix.Length..].Split(':');
            var location = AimCatalog.FindLocation(keys[0]);
            var target = keys.Length > 1 ? AimCatalog.FindTarget(keys[1]) : null;
            if (location != null && target != null) return MovesLayout(location, target);
        }
        return MainLayout();
    }

    static UIContainer Window(string id)
    {
        return UI.Vertical(id)
            .WithStyle("padding", "18px")
            .WithStyle("background-color", "#101418ee")
            .WithStyle("border", "1px solid #3a4652")
            .WithStyle("border-radius", "8px");
    }

    static UILabel Title(string id, string text)
    {
        return UI.Label(id, text)
            .WithStyle("font-size", "24px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", "#f2d58a")
            .WithStyle("margin-bottom", "12px");
    }

    static UILabel StatusLabel()
    {
        return UI.Label(StatusKey, "")
            .WithStyle("width", "100%")
            .WithStyle("margin-top", "6px")
            .WithStyle("font-size", "16px")
            .WithStyle("color", "#9fd3a8");
    }

    static UIButton PlainButton(string id, string text, string command, bool primary = false)
    {
        return UI.Button(id, text, ClickEvent, command)
            .WithStyle("width", "100%")
            .WithStyle("height", primary ? "48px" : "36px")
            .WithStyle("margin-bottom", "6px")
            .WithStyle("background-color", primary ? "#2f7d4f" : "#27313b")
            .WithStyle("border-radius", "5px")
            .WithHoverStyle("background-color", primary ? "#3c9c64" : "#36434f")
            .WithPressStyle("background-color", "#1b232b")
            .WithTextStyle("color", "#ffffff")
            .WithTextStyle("font-size", primary ? "20px" : "17px")
            .WithTextStyle("horizontal-align", "center")
            .WithTextStyle("vertical-align", "center");
    }

    static UINode MainLayout()
    {
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "left")
            .WithStyle("vertical-align", "center")
            .WithStyle("margin-left", "48px")
            .WithStyle("width", "380px");

        root.Add(Title("trainer_menu_title", "DEADLOCK TRAINER"));
        foreach (var (command, text) in MainButtons)
            root.Add(PlainButton("trainer_btn_" + command, text, command, command == "pick"));
        root.Add(StatusLabel());
        return root;
    }

    static UIButton TextCard(string id, string name, string description, string color, string command)
    {
        var button = UI.Button(id, "", ClickEvent, command)
            .WithStyle("flow-children", "down")
            .WithStyle("width", "100%")
            .WithStyle("margin-bottom", "8px")
            .WithStyle("padding", "12px")
            .WithStyle("background-color", "#27313b")
            .WithStyle("border-radius", "6px")
            .WithHoverStyle("background-color", "#36434f")
            .WithPressStyle("background-color", "#1b232b");

        button.Add(
            UI.Label(id + "_name", name)
                .WithStyle("font-size", "22px")
                .WithStyle("font-weight", "bold")
                .WithStyle("color", color),
            UI.Label(id + "_text", description)
                .WithStyle("width", "100%")
                .WithStyle("margin-top", "4px")
                .WithStyle("font-size", "17px")
                .WithStyle("color", "#cfd8e0"));
        return button;
    }

    static UINode LocationsLayout()
    {
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "center")
            .WithStyle("width", "520px");

        root.Add(Title("trainer_locations_title", "Aim: выбери локацию"));
        foreach (var location in AimCatalog.Locations)
            root.Add(TextCard("trainer_loc_" + location.Key, location.Name, location.Description, LocationColor(location.Key), "loc:" + location.Key));

        root.Add(PlainButton("trainer_btn_back", "Назад", "back:main"));
        root.Add(StatusLabel());
        return root;
    }

    static string LocationColor(string key)
    {
        return key switch
        {
            "green" => "#7fd18a",
            "yellow" => "#f2d58a",
            "blue" => "#7fb4e5",
            _ => "#ffffff",
        };
    }

    static UINode HeroesLayout(AimLocation location)
    {
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "center");

        root.Add(Title("trainer_heroes_title", $"{location.Name}: выбери цель"));

        var row = UI.Horizontal("trainer_heroes_row").WithStyle("margin-bottom", "12px");
        for (var i = 0; i < AimCatalog.Targets.Length; i++)
        {
            var target = AimCatalog.Targets[i];
            var card = UI.Button("trainer_hero_" + target.Key, "", ClickEvent, $"hero:{location.Key}:{target.Key}")
                .WithStyle("flow-children", "down")
                .WithStyle("width", "224px")
                .WithStyle("margin-right", i == AimCatalog.Targets.Length - 1 ? "0px" : "12px")
                .WithStyle("padding", "12px")
                .WithStyle("background-color", "#27313b")
                .WithStyle("border-radius", "6px")
                .WithHoverStyle("background-color", "#36434f")
                .WithPressStyle("background-color", "#1b232b");

            card.Add(
                UI.Image("trainer_hero_img_" + target.Key, target.Image)
                    .WithStyle("width", "200px")
                    .WithStyle("height", "270px"),
                UI.Label("trainer_hero_name_" + target.Key, target.Name)
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("margin-top", "8px")
                    .WithStyle("font-size", "22px")
                    .WithStyle("font-weight", "bold")
                    .WithStyle("color", "#ffffff"),
                UI.Label("trainer_hero_grade_" + target.Key, target.Grade)
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("font-size", "20px")
                    .WithStyle("font-weight", "bold")
                    .WithStyle("color", GradeColors[Math.Min(i, GradeColors.Length - 1)]),
                UI.Label("trainer_hero_size_" + target.Key, target.Size)
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("font-size", "16px")
                    .WithStyle("color", "#cfd8e0"));
            row.Add(card);
        }

        root.Add(row);
        root.Add(PlainButton("trainer_btn_back", "Назад", "back:locations"));
        root.Add(StatusLabel());
        return root;
    }

    static UINode MovesLayout(AimLocation location, AimTarget target)
    {
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "center")
            .WithStyle("width", "520px");

        root.Add(Title("trainer_moves_title", $"{location.Name}, {target.Name}: как двигается бот"));

        for (var i = 0; i < AimCatalog.Moves.Length; i++)
        {
            var move = AimCatalog.Moves[i];
            root.Add(TextCard("trainer_move_" + move.Key, move.Name, move.Description, GradeColors[Math.Min(i, GradeColors.Length - 1)], $"go:{location.Key}:{target.Key}:{move.Key}"));
        }

        root.Add(PlainButton("trainer_btn_back", "Назад", "back:heroes:" + location.Key));
        root.Add(StatusLabel());
        return root;
    }

    static UINode HudLayout()
    {
        var box = UI.Vertical("trainer_hud_root")
            .WithStyle("horizontal-align", "right")
            .WithStyle("vertical-align", "top")
            .WithStyle("margin-right", "48px")
            .WithStyle("margin-top", "220px")
            .WithStyle("padding", "12px")
            .WithStyle("background-color", "#101418cc")
            .WithStyle("border-radius", "6px");

        box.Add(UI.Label("timer", "")
            .WithStyle("font-size", "32px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", "#ffffff"));
        box.Add(UI.Label("zone_in", "")
            .WithStyle("font-size", "22px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", "#5fe884"));
        box.Add(UI.Label("zone_out", "")
            .WithStyle("font-size", "22px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", "#b0b6bc"));
        box.Add(UI.Label("stats", "")
            .WithStyle("font-size", "20px")
            .WithStyle("color", "#cfd8e0"));
        box.Add(UI.Label("result", "")
            .WithStyle("font-size", "20px")
            .WithStyle("color", "#f2d58a"));
        return box;
    }

    static UINode CountdownLayout()
    {
        var root = UI.Vertical("trainer_countdown_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "top")
            .WithStyle("margin-top", "200px");

        root.Add(UI.Label(CountdownKey, "")
            .WithStyle("horizontal-align", "center")
            .WithStyle("font-size", "110px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", "#f2d58a")
            .WithStyle("text-shadow", "0px 0px 8px 3.0 #000000"));
        return root;
    }
}
