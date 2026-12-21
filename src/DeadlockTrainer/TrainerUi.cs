using DeadlockTrainer.Drills;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;

namespace DeadlockTrainer;

public sealed record AimChoice(string Location, string Hero, string Move);

public sealed record ResultsView(string Setup, string Status, bool Complete, bool Record, IReadOnlyList<(string Label, string Now, string Best)> Rows)
{
    const string None = "—";

    public static ResultsView From(AimDrill drill, AimResult now, AimResult? best)
    {
        var rows = new List<(string, string, string)>
        {
            ("Точность", Percent(now.Accuracy), best == null ? None : Percent(best.Accuracy)),
            ("В голову", Percent(now.HeadRate), best == null ? None : Percent(best.HeadRate)),
            ("Попадания / выстрелы", $"{now.HitShots} / {now.Shots}", best == null ? None : $"{best.HitShots} / {best.Shots}"),
            ("Урон", $"{now.Damage:F0}", best == null ? None : $"{best.Damage:F0}"),
            ("Время в зоне", now.ZonePercent < 0f ? None : Percent(now.ZonePercent), best == null || best.ZonePercent < 0f ? None : Percent(best.ZonePercent)),
            ("Длительность", $"{now.Seconds:F0} с", best == null ? None : $"{best.Seconds:F0} с"),
        };

        var record = now.Complete && now.Shots > 0 && now.Beats(best);
        var status = now.Complete ? "Время вышло" : "Остановлено досрочно — в рекорды не идёт";
        return new ResultsView($"{drill.Location.Name}  ·  {drill.Target.Name}  ·  {drill.Move.Name}", status, now.Complete, record, rows);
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
            rows.Add((label, value, before));
        }

        var record = now.Complete && (best == null || now.Score > best.Score);
        var status = now.Complete ? "Время вышло" : "Остановлено досрочно — в рекорды не идёт";
        return new ResultsView($"{setup.Kind.Title}  ·  {setup.Text}", status, now.Complete, record, rows);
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

    const string ClickEvent = "cmd";
    const string CountdownKey = "countdown";
    const string NoticeKey = "notice";
    const string StatusKey = "status";
    const string FadeNode = "trainer_fade_root";
    const string LocationTextKey = "setup_loc_text";
    const string MoveTextKey = "setup_move_text";
    const string SelectedBorder = "2px solid #5fe884";
    const string IdleBorder = "2px solid #27313b";

    static readonly (string Command, string Text)[] MainButtons =
    {
        ("pick", "Аим: выбрать тренировку"),
        ("kind:lane", "Денаи и добивание"),
        ("kind:parry", "Парри"),
        ("kind:combo", "Комбо"),
        ("repeat", "Повторить последнюю"),
        ("stop", "Остановить тренировку"),
        ("exit", "Выйти из режима тренировки"),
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
    readonly Dictionary<int, string> _notice = new();
    readonly Dictionary<int, AimChoice> _choice = new();
    readonly Dictionary<int, ResultsView> _results = new();
    readonly Dictionary<int, DrillSetup> _options = new();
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
            panel.Set(to, LocationTextKey, AimCatalog.FindLocation(choice.Location)?.Description ?? "");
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
            panel.Set(to, MoveTextKey, AimCatalog.FindMove(choice.Move)?.Description ?? "");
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

    static UILabel Section(string id, string text)
    {
        return UI.Label(id, text)
            .WithStyle("font-size", "18px")
            .WithStyle("font-weight", "bold")
            .WithStyle("color", "#9fb3c4")
            .WithStyle("margin-top", "10px")
            .WithStyle("margin-bottom", "6px");
    }

    static UILabel Hint(string key, string text)
    {
        return UI.Label(key, text)
            .WithStyle("width", "100%")
            .WithStyle("margin-top", "4px")
            .WithStyle("font-size", "16px")
            .WithStyle("color", "#cfd8e0");
    }

    static UILabel StatusLabel()
    {
        return UI.Label(StatusKey, "")
            .WithStyle("width", "100%")
            .WithStyle("margin-top", "6px")
            .WithStyle("font-size", "16px")
            .WithStyle("color", "#9fd3a8");
    }

    static UIButton PlainButton(string id, string text, string command, bool primary = false, string width = "100%")
    {
        return UI.Button(id, text, ClickEvent, command)
            .WithStyle("width", width)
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

    static UIButton OptionButton(string id, string text, string color, string command, bool selected, string width, bool last)
    {
        return UI.Button(id, text, ClickEvent, command)
            .WithStyle("width", width)
            .WithStyle("height", "46px")
            .WithStyle("margin-right", last ? "0px" : "8px")
            .WithStyle("background-color", "#27313b")
            .WithStyle("border", selected ? SelectedBorder : IdleBorder)
            .WithStyle("border-radius", "5px")
            .WithHoverStyle("background-color", "#36434f")
            .WithPressStyle("background-color", "#1b232b")
            .WithTextStyle("color", color)
            .WithTextStyle("font-size", "18px")
            .WithTextStyle("font-weight", "bold")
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
            root.Add(PlainButton("trainer_btn_" + command.Replace(':', '_'), text, command, command == "pick" || command.StartsWith("kind:")).WithStyle("height", "36px"));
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

    static UINode SetupLayout(AimChoice choice)
    {
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "left")
            .WithStyle("vertical-align", "center")
            .WithStyle("margin-left", "48px")
            .WithStyle("width", "660px");

        root.Add(Title("trainer_setup_title", "AIM: НАСТРОЙКА ТРЕНИРОВКИ"));

        root.Add(Section("trainer_setup_loc_title", "Локация"));
        var locations = UI.Horizontal("trainer_setup_loc_row");
        var count = AimCatalog.Locations.Count;
        for (var i = 0; i < count; i++)
        {
            var location = AimCatalog.Locations[i];
            locations.Add(OptionButton(LocationNode(location.Key), location.Name, LocationColor(location.Key), "set:loc:" + location.Key, location.Key == choice.Location, "150px", i == count - 1));
        }
        root.Add(locations);
        root.Add(Hint(LocationTextKey, AimCatalog.FindLocation(choice.Location)?.Description ?? ""));

        root.Add(Section("trainer_setup_hero_title", "Бот"));
        var heroes = UI.Horizontal("trainer_setup_hero_row");
        for (var i = 0; i < AimCatalog.Targets.Length; i++)
        {
            var target = AimCatalog.Targets[i];
            var card = UI.Button(HeroNode(target.Key), "", ClickEvent, "set:hero:" + target.Key)
                .WithStyle("flow-children", "down")
                .WithStyle("width", "202px")
                .WithStyle("margin-right", i == AimCatalog.Targets.Length - 1 ? "0px" : "8px")
                .WithStyle("padding", "8px")
                .WithStyle("background-color", "#27313b")
                .WithStyle("border", target.Key == choice.Hero ? SelectedBorder : IdleBorder)
                .WithStyle("border-radius", "6px")
                .WithHoverStyle("background-color", "#36434f")
                .WithPressStyle("background-color", "#1b232b");

            card.Add(
                UI.Image("trainer_setup_hero_img_" + target.Key, target.Image)
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("width", "150px")
                    .WithStyle("height", "202px"),
                UI.Label("trainer_setup_hero_name_" + target.Key, target.Name)
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("margin-top", "6px")
                    .WithStyle("font-size", "20px")
                    .WithStyle("font-weight", "bold")
                    .WithStyle("color", "#ffffff"),
                UI.Label("trainer_setup_hero_grade_" + target.Key, $"{target.Grade} · {target.Size}")
                    .WithStyle("horizontal-align", "center")
                    .WithStyle("font-size", "15px")
                    .WithStyle("color", GradeColors[Math.Min(i, GradeColors.Length - 1)]));
            heroes.Add(card);
        }
        root.Add(heroes);

        root.Add(Section("trainer_setup_move_title", "Сложность"));
        var moves = UI.Horizontal("trainer_setup_move_row");
        for (var i = 0; i < AimCatalog.Moves.Length; i++)
        {
            var move = AimCatalog.Moves[i];
            moves.Add(OptionButton(MoveNode(move.Key), move.Name, GradeColors[Math.Min(i, GradeColors.Length - 1)], "set:move:" + move.Key, move.Key == choice.Move, "202px", i == AimCatalog.Moves.Length - 1));
        }
        root.Add(moves);
        root.Add(Hint(MoveTextKey, AimCatalog.FindMove(choice.Move)?.Description ?? "").WithStyle("margin-bottom", "14px"));

        root.Add(PlainButton("trainer_btn_start", "Старт", "start", true));
        root.Add(PlainButton("trainer_btn_back", "Назад", "back:main"));
        root.Add(StatusLabel());
        return root;
    }

    static UINode OptionsLayout(DrillSetup setup)
    {
        const int inner = 624;
        const int gap = 8;
        var root = Window("trainer_menu_root")
            .WithStyle("horizontal-align", "left")
            .WithStyle("vertical-align", "center")
            .WithStyle("margin-left", "48px")
            .WithStyle("width", "660px");

        root.Add(Title("trainer_opt_title", setup.Kind.Title.ToUpperInvariant() + ": НАСТРОЙКА"));
        foreach (var option in setup.Kind.Options)
        {
            root.Add(Section("trainer_opt_title_" + option.Key, option.Title));
            var row = UI.Horizontal("trainer_opt_row_" + option.Key);
            var count = option.Choices.Length;
            var width = (inner - gap * (count - 1)) / count;
            for (var i = 0; i < count; i++)
            {
                var choice = option.Choices[i];
                row.Add(OptionButton($"trainer_opt_{option.Key}_{choice.Key}", choice.Name, "#ffffff", $"opt:{option.Key}:{choice.Key}", choice.Key == setup[option.Key], width + "px", i == count - 1));
            }
            root.Add(row);
            root.Add(Hint("trainer_opt_hint_" + option.Key, setup.Choice(option.Key).Description));
        }

        root.Add(PlainButton("trainer_btn_go", "Старт", "go", true).WithStyle("margin-top", "14px"));
        root.Add(PlainButton("trainer_btn_back", "Назад", "back:main"));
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

        root.Add(Title("trainer_res_title", "ИТОГИ ТРЕНИРОВКИ").WithStyle("font-size", "30px").WithStyle("margin-bottom", "4px"));
        root.Add(UI.Label("trainer_res_setup", view.Setup)
            .WithStyle("font-size", "20px")
            .WithStyle("color", "#ffffff"));
        root.Add(UI.Label("trainer_res_status", view.Status)
            .WithStyle("font-size", "17px")
            .WithStyle("margin-bottom", "10px")
            .WithStyle("color", view.Complete ? "#9fd3a8" : "#e5b97f"));
        if (view.Record)
        {
            root.Add(UI.Label("trainer_res_record", "НОВЫЙ РЕКОРД")
                .WithStyle("font-size", "24px")
                .WithStyle("font-weight", "bold")
                .WithStyle("margin-bottom", "8px")
                .WithStyle("color", "#f2d58a"));
        }

        root.Add(ResultRow("head", "", "Сейчас", "Лучший", true));
        for (var i = 0; i < view.Rows.Count; i++)
        {
            var (label, now, best) = view.Rows[i];
            root.Add(ResultRow(i.ToString(), label, now, best, false));
        }

        var buttons = UI.Horizontal("trainer_res_buttons").WithStyle("margin-top", "18px");
        buttons.Add(PlainButton("trainer_btn_again", "Повторить", "again", true, "220px").WithStyle("margin-right", "10px"));
        buttons.Add(PlainButton("trainer_btn_new", "Новая тренировка", "new", false, "220px").WithStyle("height", "48px").WithStyle("margin-right", "10px"));
        buttons.Add(PlainButton("trainer_btn_exit", "Выйти", "exit", false, "186px").WithStyle("height", "48px"));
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
            .WithStyle("background-color", header ? "#00000000" : "#1b232bcc")
            .WithStyle("border-radius", "4px");

        row.Add(
            UI.Label("trainer_res_label_" + id, label)
                .WithStyle("width", "290px")
                .WithStyle("vertical-align", "center")
                .WithStyle("font-size", "20px")
                .WithStyle("color", "#cfd8e0"),
            UI.Label("trainer_res_now_" + id, now)
                .WithStyle("width", "180px")
                .WithStyle("vertical-align", "center")
                .WithStyle("font-size", header ? "17px" : "26px")
                .WithStyle("font-weight", header ? "normal" : "bold")
                .WithStyle("color", header ? "#9fb3c4" : "#ffffff"),
            UI.Label("trainer_res_best_" + id, best)
                .WithStyle("width", "150px")
                .WithStyle("vertical-align", "center")
                .WithStyle("font-size", header ? "17px" : "22px")
                .WithStyle("color", header ? "#9fb3c4" : "#f2d58a"));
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
            .WithStyle("color", "#ff8f7a")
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
