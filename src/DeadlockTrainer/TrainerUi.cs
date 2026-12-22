using DeadlockTrainer.Drills;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;

namespace DeadlockTrainer;

public sealed record AimChoice(string Location, string Hero, string Move);

public sealed record MenuContext(bool Running, bool Training, string LastTitle, string MenuKey, string Picked, int Side, string Hero);

public sealed record ResultsView(string Setup, string Status, bool Complete, bool Record, IReadOnlyList<(string Label, string Now, string Best)> Rows)
{
    const string None = "—";

    public static ResultsView From(AimDrill drill, AimResult now, AimResult? best)
    {
        var rows = new List<(string, string, string)>
        {
            (L.T("Точность", "Accuracy"), Percent(now.Accuracy), best == null ? None : Percent(best.Accuracy)),
            (L.T("В голову", "Headshots"), Percent(now.HeadRate), best == null ? None : Percent(best.HeadRate)),
            (L.T("Попадания / выстрелы", "Hits / shots"), $"{now.HitShots} / {now.Shots}", best == null ? None : $"{best.HitShots} / {best.Shots}"),
            (L.T("Урон", "Damage"), $"{now.Damage:F0}", best == null ? None : $"{best.Damage:F0}"),
            (L.T("Время в зоне", "Time in the zone"), now.ZonePercent < 0f ? None : Percent(now.ZonePercent), best == null || best.ZonePercent < 0f ? None : Percent(best.ZonePercent)),
            (L.T("Длительность", "Duration"), Seconds(now.Seconds), best == null ? None : Seconds(best.Seconds)),
        };

        var record = now.Complete && now.Shots > 0 && now.Beats(best);
        return new ResultsView(L.Stored($"{drill.Location.Name}  ·  {drill.Target.Name}  ·  {drill.Move.Name}"), StatusText(now.Complete), now.Complete, record, rows);
    }

    public static ResultsView From(DrillSetup setup, DrillRecord now, DrillRecord? best)
    {
        var rows = new List<(string, string, string)>();
        foreach (var (label, value) in now.Rows)
        {
            var before = None;
            if (best != null)
            {
                foreach (var (bestLabel, bestValue) in best.Rows)
                    if (bestLabel == label) before = bestValue;
            }
            rows.Add((L.Stored(label), L.Stored(value), L.Stored(before)));
        }

        var record = now.Complete && (best == null || now.Score > best.Score);
        return new ResultsView(L.Stored($"{setup.Kind.Title}  ·  {setup.Text}"), StatusText(now.Complete), now.Complete, record, rows);
    }

    static string StatusText(bool complete)
    {
        return complete ? L.T("Время вышло", "Time is up") : L.T("Остановлено досрочно — в рекорды не идёт", "Stopped early — does not count for records");
    }

    static string Seconds(float value)
    {
        return L.T($"{value:F0} с", $"{value:F0} s");
    }

    static string Percent(float value)
    {
        return $"{value:F0}%";
    }
}

public sealed class TrainerUi
{
    public const string MenuId = "trainer_menu";
    public const string HudId = "trainer_hud";
    public const string CountdownId = "trainer_countdown";
    public const string NoticeId = "trainer_notice";
    public const string FadeId = "trainer_fade";
    public const string MainPage = "main";
    public const string SetupPage = "setup";
    public const string ResultsPage = "results";
    public const string OptionsPage = "options";
    public const string ToolsPage = "tools";
    public const string SidePage = "side";
    public const string HeroPage = "hero";

    const string ClickEvent = "cmd";
    const string CountdownKey = "countdown";
    const string NoticeKey = "notice";
    const string StatusKey = "status";
    const string FadeNode = "trainer_fade_root";
    const string LocationTextKey = "setup_loc_text";
    const string MoveTextKey = "setup_move_text";
    const string TypeFont = "Courier New";
    const string Paper = "#efe4c8";
    const string Clip = "#f8f1de";
    const string ClipHover = "#decda0";
    const string ClipPress = "#cebb8a";
    const string Ink = "#2b2318";
    const string Faded = "#6b5a3e";
    const string Line = "#9c8a64";
    const string Red = "#a5301f";
    const string RedHover = "#8a2618";
    const string RedPress = "#6f1d12";
    const string OnRed = "#fbf0d8";
    const string Green = "#376f43";
    const string Amber = "#8f5b00";
    const string Blue = "#2f546b";
    const string Plate = "#2c2218";
    const string OnPlate = "#ecdcb6";
    const string PlateGood = "#7fd18a";
    const string PlateMuted = "#b9a67f";
    const string PlateBad = "#e58a7f";
    const string SelectedBorder = "3px solid " + Red;
    const string IdleBorder = "3px solid " + ClipPress;

    static (string Key, string Tab, string Title, string Text)[] Trainings =>
    [
        ("aim", L.T("Аим", "Aim"), L.T("Аим", "Aim"), L.T("Стрельба по движущемуся боту", "Shooting a moving bot")),
        ("lane", L.T("Денаи", "Last hits"), L.T("Денаи и добивание", "Last hits & denies"), L.T("Крипы, сферы душ и бот-соперник на линии", "Troopers, soul orbs and an enemy bot on the lane")),
        ("parry", L.T("Парри", "Parry"), L.T("Парри и ближний бой", "Parry & melee"), L.T("Удары, невидимый бот, увод удара, контрчары", "Hits, invisible bot, steering, counterspell")),
        ("combo", L.T("Комбо", "Combo"), L.T("Комбо способностей", "Ability combo"), L.T("Связки способностей: урон и время", "Ability chains: damage and time")),
    ];

    static (string Command, string Text)[] ToolButtons =>
    [
        ("clean", L.T("Очистить карту", "Clear the map")),
        ("cleanoff", L.T("Вернуть крипов", "Bring troopers back")),
        ("mid", L.T("Телепорт в мид", "Teleport to mid")),
        ("spotsave", L.T("Запомнить это место", "Remember this spot")),
        ("spotclear", L.T("Сбросить место на мид", "Reset the spot to mid")),
        ("bot", L.T("Бот под прицел", "Bot at the crosshair")),
        ("creep", L.T("Крип под прицел", "Trooper at the crosshair")),
        ("kickbots", L.T("Убрать всех ботов", "Remove all bots")),
        ("probe", L.T("Запись событий вкл/выкл", "Event log on/off")),
    ];

    static readonly string[] GradeColors = { Green, Amber, Red };

    sealed class HudState
    {
        public int Token;
        public Dictionary<string, string> Values = new();
    }

    readonly HashSet<int> _menuOpen = new();
    readonly Dictionary<int, string> _menuPage = new();
    readonly Dictionary<int, string> _menuStatus = new();
    readonly Dictionary<int, HudState> _hud = new();
    readonly Dictionary<int, string> _notice = new();
    readonly Dictionary<int, AimChoice> _choice = new();
    readonly Dictionary<int, ResultsView> _results = new();
    readonly Dictionary<int, DrillSetup> _options = new();
    readonly FileLog _log;
    readonly Action<CCitadelPlayerController, string> _onCommand;
    readonly Func<int, MenuContext> _context;
    int _nextToken;

    public TrainerUi(FileLog log, Action<CCitadelPlayerController, string> onCommand, Func<int, MenuContext> context)
    {
        _log = log;
        _context = context;
        _onCommand = onCommand;
        UI.Panel(MenuId).On(ClickEvent, OnMenuClick);
        UI.ClientResync += OnClientResync;
    }

    public event Action<int, bool>? MenuChanged;

    public void Dispose()
    {
        UI.ClientResync -= OnClientResync;
        foreach (var slot in _menuOpen.ToList()) CloseMenu(slot);
        foreach (var slot in _hud.Keys.ToList()) DestroyHud(slot);
        foreach (var slot in _notice.Keys.ToList()) HideNotice(slot);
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

        ShowMenuPage(slot, MainPage);
        return true;
    }

    public void ShowMenuPage(int slot, string page)
    {
        _menuPage[slot] = page;
        _menuStatus.Remove(slot);
        if (_menuOpen.Contains(slot)) UI.Panel(MenuId).BuildLayout(RecipientFilter.Single(slot), MenuLayout(slot));
        else OpenMenu(slot);
    }

    public void ShowSetup(int slot, AimChoice choice)
    {
        _choice[slot] = choice;
        ShowMenuPage(slot, SetupPage);
    }

    public void UpdateSetup(int slot, AimChoice choice)
    {
        var previous = _choice.TryGetValue(slot, out var value) ? value : choice;
        _choice[slot] = choice;
        if (!_menuOpen.Contains(slot) || MenuPage(slot) != SetupPage) return;

        var to = RecipientFilter.Single(slot);
        var panel = UI.Panel(MenuId);
        if (previous.Location != choice.Location)
        {
            panel.SetStyle(to, LocationNode(previous.Location), "border", IdleBorder);
            panel.SetStyle(to, LocationNode(choice.Location), "border", SelectedBorder);
            panel.Set(to, LocationTextKey, L.Stored(AimCatalog.FindLocation(choice.Location)?.Description ?? ""));
        }
        if (previous.Hero != choice.Hero)
        {
            panel.SetStyle(to, HeroNode(previous.Hero), "border", IdleBorder);
            panel.SetStyle(to, HeroNode(choice.Hero), "border", SelectedBorder);
        }
        if (previous.Move != choice.Move)
        {
            panel.SetStyle(to, MoveNode(previous.Move), "border", IdleBorder);
            panel.SetStyle(to, MoveNode(choice.Move), "border", SelectedBorder);
            panel.Set(to, MoveTextKey, L.Stored(AimCatalog.FindMove(choice.Move)?.Description ?? ""));
        }
    }

    public void ShowOptions(int slot, DrillSetup setup)
    {
        _options[slot] = setup;
        ShowMenuPage(slot, OptionsPage);
    }

    public void ShowResults(int slot, ResultsView view)
    {
        _results[slot] = view;
        ShowMenuPage(slot, ResultsPage);
    }

    public void CloseMenu(int slot)
    {
        if (!_menuOpen.Remove(slot)) return;
        var to = RecipientFilter.Single(slot);
        UI.Panel(MenuId).ReleaseCursor(to);
        UI.Panel(MenuId).DestroyLayout(to);
        UI.Panel(FadeId).DestroyLayout(to);
        MenuChanged?.Invoke(slot, false);
    }

    public void SetMenuStatus(int slot, string text)
    {
        _menuStatus[slot] = text;
        if (_menuOpen.Contains(slot)) UI.Panel(MenuId).Set(RecipientFilter.Single(slot), StatusKey, text);
    }

    public void Fade(int slot, bool dark, float seconds)
    {
        if (!_menuOpen.Contains(slot)) return;
        var duration = Math.Max(0.01f, seconds).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
        UI.Panel(FadeId).Animate(RecipientFilter.Single(slot), FadeNode, "opacity", dark ? "1" : "0", duration, "linear");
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

    public void ShowNotice(int slot)
    {
        _notice[slot] = "";
        UI.Panel(NoticeId).BuildLayout(RecipientFilter.Single(slot), NoticeLayout());
    }

    public void SetNotice(int slot, string text)
    {
        if (!_notice.TryGetValue(slot, out var current) || current == text) return;
        _notice[slot] = text;
        UI.Panel(NoticeId).Set(RecipientFilter.Single(slot), NoticeKey, text);
    }

    public void HideNotice(int slot)
    {
        if (!_notice.Remove(slot)) return;
        UI.Panel(NoticeId).DestroyLayout(RecipientFilter.Single(slot));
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
        var opened = _menuOpen.Add(slot);
        var to = RecipientFilter.Single(slot);
        UI.Panel(FadeId).BuildLayout(to, FadeLayout());
        UI.Panel(MenuId).BuildLayout(to, MenuLayout(slot));
        UI.Panel(MenuId).RequestCursor(to);
        if (_menuStatus.TryGetValue(slot, out var status)) UI.Panel(MenuId).Set(to, StatusKey, status);
        if (opened) MenuChanged?.Invoke(slot, true);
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
        if (_notice.TryGetValue(slot, out var notice))
        {
            UI.Panel(NoticeId).BuildLayout(RecipientFilter.Single(slot), NoticeLayout());
            UI.Panel(NoticeId).Set(RecipientFilter.Single(slot), NoticeKey, notice);
        }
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

    static string LocationNode(string key)
    {
        return "trainer_setup_loc_" + key;
    }

    static string HeroNode(string key)
    {
        return "trainer_setup_hero_" + key;
    }

    static string MoveNode(string key)
    {
        return "trainer_setup_move_" + key;
    }

    UINode MenuLayout(int slot)
    {
        var page = MenuPage(slot);
        if (page == SetupPage && _choice.TryGetValue(slot, out var choice)) return SetupLayout(choice);
        if (page == ResultsPage && _results.TryGetValue(slot, out var view)) return ResultsLayout(view);
        if (page == OptionsPage && _options.TryGetValue(slot, out var setup)) return OptionsLayout(setup);
        if (page == SidePage) return SideLayout(_context(slot));
        if (page == HeroPage) return HeroLayout(_context(slot));
        return page == ToolsPage ? ToolsLayout() : MainLayout(_context(slot));
    }

    static UIContainer Window(string id)
    {
        return UI.Vertical(id)
            .WithStyle("padding", "18px")
            .WithStyle("background-color", Paper)
            .WithStyle("border", "1px solid " + Line);
    }

    static UILabel Title(string id, string text)
    {
        return UI.Label(id, text)
            .WithStyle("font-family", TypeFont)
            .WithStyle("font-size", "28px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", Ink)
            .WithStyle("margin-bottom", "12px");
    }

    static UILabel Section(string id, string text)
    {
        return UI.Label(id, text)
            .WithStyle("font-size", "18px")
            .WithStyle("font-family", TypeFont)
            .WithStyle("font-weight", "bold")
            .WithStyle("color", Faded)
            .WithStyle("margin-top", "10px")
            .WithStyle("margin-bottom", "6px");
    }

    static UILabel Hint(string key, string text)
    {
        return UI.Label(key, text)
            .WithStyle("width", "100%")
            .WithStyle("margin-top", "4px")
            .WithStyle("font-size", "16px")
            .WithStyle("color", Ink);
    }

    static UILabel StatusLabel()
    {
        return UI.Label(StatusKey, "")
            .WithStyle("width", "100%")
            .WithStyle("margin-top", "6px")
            .WithStyle("font-size", "16px")
            .WithStyle("color", Green);
    }

    static UIButton PlainButton(string id, string text, string command, bool primary = false, string width = "100%")
    {
        return UI.Button(id, text, ClickEvent, command)
            .WithStyle("width", width)
            .WithStyle("height", primary ? "48px" : "36px")
            .WithStyle("margin-bottom", "6px")
            .WithStyle("background-color", primary ? Red : Clip)
            .WithStyle("border", "1px solid " + (primary ? Red : Ink))
            .WithHoverStyle("background-color", primary ? RedHover : ClipHover)
            .WithPressStyle("background-color", primary ? RedPress : ClipPress)
            .WithTextStyle("color", primary ? OnRed : Ink)
            .WithTextStyle("font-family", TypeFont)
            .WithTextStyle("font-weight", "bold")
            .WithTextStyle("font-size", primary ? "20px" : "17px")
            .WithTextStyle("horizontal-align", "center")
            .WithTextStyle("vertical-align", "center");
    }

    static UIButton OptionButton(string id, string text, string color, string command, bool selected, string width, bool last)
    {
        return UI.Button(id, text, ClickEvent, command)
            .WithStyle("width", width)
            .WithStyle("height", "46px")
            .WithStyle("margin-right", last ? "0px" : "8px")
            .WithStyle("background-color", Clip)
            .WithStyle("border", selected ? SelectedBorder : IdleBorder)
            .WithHoverStyle("background-color", ClipHover)
            .WithPressStyle("background-color", ClipPress)
            .WithTextStyle("color", color)
            .WithTextStyle("font-size", "17px")
            .WithTextStyle("font-weight", "bold")
            .WithTextStyle("horizontal-align", "center")
            .WithTextStyle("vertical-align", "center");
    }

    static UIContainer SideWindow(string width)
    {
        return Window("trainer_menu_root")
            .WithStyle("horizontal-align", "left")
            .WithStyle("vertical-align", "center")
            .WithStyle("margin-left", "48px")
            .WithStyle("width", width);
    }

    static UINode MainLayout(MenuContext context)
    {
        var root = SideWindow("460px");
        root.Add(Title("trainer_menu_title", "DEADLOCK TRAINER"));
        if (context.Running) root.Add(PlainButton("trainer_btn_stop", L.T("Остановить тренировку", "Stop the training"), "stop", true));

        foreach (var (key, _, title, text) in Trainings)
        {
            var card = UI.Button("trainer_btn_kind_" + key, "", ClickEvent, "kind:" + key)
                .WithStyle("flow-children", "down")
                .WithStyle("width", "100%")
                .WithStyle("margin-bottom", "8px")
                .WithStyle("padding", "10px 14px")
                .WithStyle("background-color", Clip)
                .WithStyle("border", key == context.Picked ? SelectedBorder : "1px solid " + Line)
                .WithHoverStyle("background-color", ClipHover)
                .WithPressStyle("background-color", ClipPress);
            card.Add(
                UI.Label("trainer_kind_title_" + key, key == context.Picked ? title + L.T("  ·  выбрано в лаунчере", "  ·  picked in the launcher") : title)
                    .WithStyle("font-family", TypeFont)
                    .WithStyle("font-size", "21px")
                    .WithStyle("font-weight", "bold")
                    .WithStyle("color", Ink),
                UI.Label("trainer_kind_text_" + key, text)
                    .WithStyle("margin-top", "2px")
                    .WithStyle("font-size", "16px")
                    .WithStyle("color", Faded));
            root.Add(card);
        }

        if (!context.Running) root.Add(PlainButton("trainer_btn_repeat", L.T("Повторить: ", "Repeat: ") + context.LastTitle, "repeat").WithStyle("margin-top", "8px"));
        if (context.Training && !context.Running) root.Add(PlainButton("trainer_btn_exit", L.T("Выйти из режима тренировки", "Leave training mode"), "exit"));
        if (!context.Running) root.Add(PlainButton("trainer_btn_begin", L.T("Сменить сторону и героя", "Change side and hero"), "begin"));
        root.Add(PlainButton("trainer_btn_tools", L.T("Инструменты", "Tools"), "tools"));
        root.Add(PlainButton("trainer_btn_close", L.T("Закрыть меню", "Close the menu"), "close"));
        if (context.MenuKey.Length > 0)
            root.Add(Hint("trainer_menu_key", L.T($"{context.MenuKey} — открыть или закрыть это меню, пока работает лаунчер", $"{context.MenuKey} opens and closes this menu while the launcher is running")).WithStyle("color", Faded));
        root.Add(StatusLabel());
        return root;
    }

    static UIContainer CenterWindow(string width)
    {
        return Window("trainer_menu_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "center")
            .WithStyle("width", width);
    }

    static UINode SideLayout(MenuContext context)
    {
        var root = CenterWindow("660px");
        root.Add(Title("trainer_side_title", L.T("Выбери сторону", "Choose your side")));
        var row = UI.Horizontal("trainer_side_row").WithStyle("margin-bottom", "10px");
        for (var i = 0; i < PlayerCatalog.Sides.Length; i++)
        {
            var side = PlayerCatalog.Sides[i];
            row.Add(OptionButton("trainer_side_" + side.Team, side.Name, side.Team == 2 ? Amber : Blue, "side:" + side.Team, side.Team == context.Side, "308px", i == PlayerCatalog.Sides.Length - 1)
                .WithStyle("height", "110px")
                .WithTextStyle("font-size", "25px"));
        }
        root.Add(row);
        root.Add(Hint("trainer_side_hint", L.T("Дальше — твой герой и тренировка", "Next: your hero and the training")).WithStyle("color", Faded).WithStyle("margin-bottom", "10px"));
        root.Add(PlainButton("trainer_btn_close", L.T("Закрыть меню", "Close the menu"), "close"));
        root.Add(StatusLabel());
        return root;
    }

    static UINode HeroLayout(MenuContext context)
    {
        const int columns = 11;
        const int cell = 98;
        const int gap = 6;
        var root = CenterWindow($"{columns * (cell + gap) - gap + 38}px");
        root.Add(Title("trainer_hero_title", L.T("Выбери своего героя", "Choose your hero")));
        var heroes = PlayerCatalog.Sorted.ToList();
        for (var start = 0; start < heroes.Count; start += columns)
        {
            var row = UI.Horizontal("trainer_hero_row_" + start).WithStyle("margin-bottom", gap + "px");
            for (var i = start; i < Math.Min(start + columns, heroes.Count); i++)
            {
                var hero = heroes[i];
                var card = UI.Button("trainer_hero_" + hero.Key, "", ClickEvent, "hero:" + hero.Key)
                    .WithStyle("flow-children", "down")
                    .WithStyle("width", cell + "px")
                    .WithStyle("margin-right", i == start + columns - 1 ? "0px" : gap + "px")
                    .WithStyle("padding", "4px")
                    .WithStyle("background-color", Clip)
                    .WithStyle("border", hero.Key == context.Hero ? SelectedBorder : IdleBorder)
                    .WithHoverStyle("background-color", ClipHover)
                    .WithPressStyle("background-color", ClipPress);
                card.Add(
                    UI.Image("trainer_hero_img_" + hero.Key, hero.Image)
                        .WithStyle("horizontal-align", "center")
                        .WithStyle("width", "80px")
                        .WithStyle("height", "109px")
                        .WithStyle("background-color", Plate),
                    UI.Label("trainer_hero_name_" + hero.Key, hero.Name)
                        .WithStyle("width", "100%")
                        .WithStyle("height", "34px")
                        .WithStyle("margin-top", "3px")
                        .WithStyle("text-align", "center")
                        .WithStyle("font-size", "14px")
                        .WithStyle("font-weight", "bold")
                        .WithStyle("color", Ink));
                row.Add(card);
            }
            root.Add(row);
        }
        root.Add(PlainButton("trainer_btn_begin", L.T("Назад к выбору стороны", "Back to the sides"), "begin").WithStyle("margin-top", "8px"));
        root.Add(StatusLabel());
        return root;
    }

    static UINode ToolsLayout()
    {
        var root = SideWindow("460px");
        root.Add(Title("trainer_tools_title", L.T("Инструменты", "Tools")));
        foreach (var (command, text) in ToolButtons) root.Add(PlainButton("trainer_btn_" + command, text, command));
        root.Add(PlainButton("trainer_btn_back", L.T("Главное меню", "Main menu"), "home").WithStyle("margin-top", "10px"));
        root.Add(StatusLabel());
        return root;
    }

    static void AddHead(UIContainer root, string kind)
    {
        root.Add(Title("trainer_head_title", Trainings.First(t => t.Key == kind).Title));
        var row = UI.Horizontal("trainer_tabs").WithStyle("margin-bottom", "4px");
        for (var i = 0; i < Trainings.Length; i++)
        {
            var training = Trainings[i];
            var current = training.Key == kind;
            var tab = OptionButton("trainer_tab_" + training.Key, training.Tab, current ? OnRed : Ink, "kind:" + training.Key, false, "150px", i == Trainings.Length - 1)
                .WithStyle("height", "38px");
            if (current)
                tab.WithStyle("background-color", Red)
                    .WithStyle("border", SelectedBorder)
                    .WithHoverStyle("background-color", Red)
                    .WithPressStyle("background-color", Red);
            row.Add(tab);
        }
        root.Add(row);
    }

    static string LocationColor(string key)
    {
        return key switch
        {
            "green" => Green,
            "yellow" => Amber,
            "blue" => Blue,
            _ => Ink,
        };
    }

    static UINode SetupLayout(AimChoice choice)
    {
        var root = SideWindow("660px");

        AddHead(root, "aim");

        root.Add(Section("trainer_setup_loc_title", L.T("Локация", "Location")));
        var locations = UI.Horizontal("trainer_setup_loc_row");
        var count = AimCatalog.Locations.Count;
        for (var i = 0; i < count; i++)
        {
            var location = AimCatalog.Locations[i];
            locations.Add(OptionButton(LocationNode(location.Key), L.Stored(location.Name), LocationColor(location.Key), "set:loc:" + location.Key, location.Key == choice.Location, "150px", i == count - 1));
        }
        root.Add(locations);
        root.Add(Hint(LocationTextKey, L.Stored(AimCatalog.FindLocation(choice.Location)?.Description ?? "")));

        root.Add(Section("trainer_setup_hero_title", L.T("Бот", "Bot")));
        var heroes = UI.Horizontal("trainer_setup_hero_row");
        for (var i = 0; i < AimCatalog.Targets.Length; i++)
        {
            var target = AimCatalog.Targets[i];
            var card = UI.Button(HeroNode(target.Key), "", ClickEvent, "set:hero:" + target.Key)
                .WithStyle("flow-children", "down")
                .WithStyle("width", "202px")
                .WithStyle("margin-right", i == AimCatalog.Targets.Length - 1 ? "0px" : "8px")
                .WithStyle("padding", "8px")
                .WithStyle("background-color", Clip)
                .WithStyle("border", target.Key == choice.Hero ? SelectedBorder : IdleBorder)
                .WithHoverStyle("background-color", ClipHover)
                .WithPressStyle("background-color", ClipPress);

            card.Add(
                UI.Image("trainer_setup_hero_img_" + target.Key, target.Image)
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("width", "150px")
                    .WithStyle("height", "202px")
                    .WithStyle("background-color", Plate),
                UI.Label("trainer_setup_hero_name_" + target.Key, L.Stored(target.Name))
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("margin-top", "6px")
                    .WithStyle("font-size", "20px")
                    .WithStyle("font-weight", "bold")
                    .WithStyle("color", Ink),
                UI.Label("trainer_setup_hero_grade_" + target.Key, $"{L.Stored(target.Grade)} · {L.Stored(target.Size)}")
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("font-size", "15px")
                    .WithStyle("color", GradeColors[Math.Min(i, GradeColors.Length - 1)]));
            heroes.Add(card);
        }
        root.Add(heroes);

        root.Add(Section("trainer_setup_move_title", L.T("Сложность", "Difficulty")));
        var moves = UI.Horizontal("trainer_setup_move_row");
        for (var i = 0; i < AimCatalog.Moves.Length; i++)
        {
            var move = AimCatalog.Moves[i];
            moves.Add(OptionButton(MoveNode(move.Key), L.Stored(move.Name), GradeColors[Math.Min(i, GradeColors.Length - 1)], "set:move:" + move.Key, move.Key == choice.Move, "202px", i == AimCatalog.Moves.Length - 1));
        }
        root.Add(moves);
        root.Add(Hint(MoveTextKey, L.Stored(AimCatalog.FindMove(choice.Move)?.Description ?? "")).WithStyle("margin-bottom", "14px"));

        root.Add(PlainButton("trainer_btn_start", L.T("Старт", "Start"), "start", true));
        root.Add(PlainButton("trainer_btn_back", L.T("Главное меню", "Main menu"), "home"));
        root.Add(StatusLabel());
        return root;
    }

    static UINode OptionsLayout(DrillSetup setup)
    {
        const int inner = 624;
        const int gap = 8;
        var root = SideWindow("660px");

        AddHead(root, setup.Kind.Key);
        foreach (var option in setup.Kind.Options)
        {
            root.Add(Section("trainer_opt_title_" + option.Key, L.Stored(option.Title)));
            var row = UI.Horizontal("trainer_opt_row_" + option.Key);
            var count = option.Choices.Length;
            var width = (inner - gap * (count - 1)) / count;
            for (var i = 0; i < count; i++)
            {
                var choice = option.Choices[i];
                row.Add(OptionButton($"trainer_opt_{option.Key}_{choice.Key}", L.Stored(choice.Name), Ink, $"opt:{option.Key}:{choice.Key}", choice.Key == setup[option.Key], width + "px", i == count - 1));
            }
            root.Add(row);
            root.Add(Hint("trainer_opt_hint_" + option.Key, L.Stored(setup.Choice(option.Key).Description)));
        }

        root.Add(PlainButton("trainer_btn_go", L.T("Старт", "Start"), "go", true).WithStyle("margin-top", "14px"));
        root.Add(PlainButton("trainer_btn_back", L.T("Главное меню", "Main menu"), "home"));
        root.Add(StatusLabel());
        return root;
    }

    static UINode ResultsLayout(ResultsView view)
    {
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "center")
            .WithStyle("padding", "26px")
            .WithStyle("width", "700px");

        root.Add(Title("trainer_res_title", L.T("Итоги тренировки", "Training results")).WithStyle("font-size", "30px").WithStyle("margin-bottom", "4px"));
        root.Add(UI.Label("trainer_res_setup", view.Setup)
            .WithStyle("font-size", "20px")
            .WithStyle("color", Ink));
        root.Add(UI.Label("trainer_res_status", view.Status)
            .WithStyle("font-size", "17px")
            .WithStyle("margin-bottom", "10px")
            .WithStyle("color", view.Complete ? Green : Amber));
        if (view.Record)
        {
            root.Add(UI.Label("trainer_res_record", L.T("Новый рекорд", "New record"))
                .WithStyle("font-size", "24px")
                .WithStyle("font-family", TypeFont)
                .WithStyle("font-weight", "bold")
                .WithStyle("margin-bottom", "8px")
                .WithStyle("color", Red));
        }

        root.Add(ResultRow("head", "", L.T("Сейчас", "Now"), L.T("Лучший", "Best"), true));
        for (var i = 0; i < view.Rows.Count; i++)
        {
            var (label, now, best) = view.Rows[i];
            root.Add(ResultRow(i.ToString(), label, now, best, false));
        }

        var buttons = UI.Horizontal("trainer_res_buttons").WithStyle("margin-top", "18px");
        buttons.Add(PlainButton("trainer_btn_again", L.T("Повторить", "Repeat"), "again", true, "220px").WithStyle("margin-right", "10px"));
        buttons.Add(PlainButton("trainer_btn_new", L.T("Настройки", "Settings"), "new", false, "220px").WithStyle("height", "48px").WithStyle("margin-right", "10px"));
        buttons.Add(PlainButton("trainer_btn_home", L.T("Главное меню", "Main menu"), "home", false, "186px").WithStyle("height", "48px"));
        root.Add(buttons);
        root.Add(StatusLabel());
        return root;
    }

    static UINode ResultRow(string id, string label, string now, string best, bool header)
    {
        var row = UI.Horizontal("trainer_res_row_" + id)
            .WithStyle("width", "100%")
            .WithStyle("padding", "6px 10px")
            .WithStyle("margin-bottom", "3px")
            .WithStyle("background-color", header ? "#00000000" : Clip);

        row.Add(
            UI.Label("trainer_res_label_" + id, label)
                .WithStyle("width", "290px")
                .WithStyle("vertical-align", "center")
                .WithStyle("font-size", "20px")
                .WithStyle("color", Ink),
            UI.Label("trainer_res_now_" + id, now)
                .WithStyle("width", "180px")
                .WithStyle("vertical-align", "center")
                .WithStyle("font-size", header ? "17px" : "26px")
                .WithStyle("font-weight", header ? "normal" : "bold")
                .WithStyle("color", header ? Faded : Ink),
            UI.Label("trainer_res_best_" + id, best)
                .WithStyle("width", "150px")
                .WithStyle("vertical-align", "center")
                .WithStyle("font-size", header ? "17px" : "22px")
                .WithStyle("color", Faded));
        return row;
    }

    static UINode FadeLayout()
    {
        return UI.Container(FadeNode)
            .WithStyle("width", "100%")
            .WithStyle("height", "100%")
            .WithStyle("background-color", "#000000")
            .WithStyle("opacity", "0");
    }

    static UINode NoticeLayout()
    {
        var root = UI.Vertical("trainer_notice_root")
            .WithStyle("horizontal-align", "center")
            .WithStyle("vertical-align", "top")
            .WithStyle("margin-top", "340px");

        root.Add(UI.Label(NoticeKey, "")
            .WithStyle("horizontal-align", "center")
            .WithStyle("font-size", "40px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", PlateBad)
            .WithStyle("text-shadow", "0px 0px 8px 3.0 #000000"));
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
            .WithStyle("background-color", Plate + "e6");

        box.Add(UI.Label("timer", "")
            .WithStyle("font-size", "32px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", OnPlate));
        box.Add(UI.Label("zone_in", "")
            .WithStyle("font-size", "22px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", PlateGood));
        box.Add(UI.Label("zone_out", "")
            .WithStyle("font-size", "22px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", PlateMuted));
        box.Add(UI.Label("stats", "")
            .WithStyle("font-size", "20px")
            .WithStyle("color", OnPlate));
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
            .WithStyle("color", OnPlate)
            .WithStyle("text-shadow", "0px 0px 8px 3.0 #000000"));
        return root;
    }
}
