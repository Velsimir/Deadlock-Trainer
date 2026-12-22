using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed record AimRun(DateTime Time, string Target, string Move, string Location, bool Complete, double Seconds, int Shots, int Hits, double Accuracy, double HeadRate, int Damage, int ZonePercent);

public static class AimOptions
{
    public static (string Text, string Value)[] Targets => [(L.Stored("Абрамс"), "abrams"), (L.Stored("Венатор"), "venator"), (L.Stored("Хейз"), "haze")];
    public static (string Text, string Value)[] Moves => [(L.T("лёгкий", "easy"), "easy"), (L.T("средний", "medium"), "medium"), (L.T("сложный", "hard"), "hard")];
    public static (string Text, string Value)[] Locations => [(L.T("мид-босс", "mid boss"), "mid"), (L.T("жёлтая линия", "yellow lane"), "yellow"), (L.T("синяя линия", "blue lane"), "blue"), (L.T("зелёная линия", "green lane"), "green")];

    public static string Name((string Text, string Value)[] list, string key)
    {
        return list.FirstOrDefault(i => i.Value == key).Text ?? "—";
    }
}

public sealed record DrillRun(DateTime Time, string Drill, string Setup, bool Complete, double Seconds, double Score, List<(string Label, string Value)> Rows);

public static class TrainingResults
{
    const string FileName = "results.jsonl";

    public static List<DrillRun> ReadDrills(string dataDir)
    {
        var result = new List<DrillRun>();
        string[] lines;
        try
        {
            var path = Path.Combine(dataDir, FileName);
            if (!File.Exists(path)) return result;
            lines = File.ReadAllLines(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return result;
        }

        foreach (var line in lines)
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (!root.TryGetProperty("rows", out var list) || list.ValueKind != JsonValueKind.Array) continue;
                var rows = new List<(string, string)>();
                foreach (var row in list.EnumerateArray())
                    if (row.ValueKind == JsonValueKind.Array && row.GetArrayLength() == 2) rows.Add((row[0].GetString() ?? "", row[1].GetString() ?? ""));
                DateTime.TryParseExact(Json.Text(root, "time"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
                result.Add(new DrillRun(time, Json.Text(root, "drill"), Json.Text(root, "setupText"), Json.Text(root, "reason") == "time", Real(root, "seconds"), Real(root, "score"), rows));
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
            }
        }
        return result.OrderByDescending(r => r.Time).ToList();
    }

    public static List<AimRun> Read(string dataDir)
    {
        var result = new List<AimRun>();
        string[] lines;
        try
        {
            var path = Path.Combine(dataDir, FileName);
            if (!File.Exists(path)) return result;
            lines = File.ReadAllLines(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return result;
        }

        foreach (var line in lines)
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                var shots = Json.Int(root, "shots");
                if (Json.Text(root, "drill") != "aim" || shots <= 0) continue;
                DateTime.TryParseExact(Json.Text(root, "time"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
                result.Add(new AimRun(time, Json.Text(root, "hero").ToLowerInvariant(), Json.Text(root, "move"), Json.Text(root, "location"), Json.Text(root, "reason") == "time",
                    Real(root, "seconds"), shots, Json.Int(root, "hitShots"), Real(root, "accuracy"), Real(root, "headRate"), Json.Int(root, "damage"), root.TryGetProperty("zonePercent", out _) ? Json.Int(root, "zonePercent") : -1));
            }
            catch (JsonException)
            {
            }
        }
        return result.OrderByDescending(r => r.Time).ToList();
    }

    static double Real(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;
    }
}

public sealed class ResultsPage : PageBase
{
    const int Recent = 5;

    readonly LauncherSettings _settings;
    readonly Label _empty = new() { UseMnemonic = false, Font = new Font("Segoe UI", 11f), ForeColor = Theme.Muted };
    readonly Picker _target = new(L.T("Цель", "Target"));
    readonly Picker _move = new(L.T("Бот", "Bot"));
    readonly Picker _drill = new(L.T("Режим", "Mode"));
    readonly DrillTiles _drillTiles = new();
    readonly DrillTable _drillTable = new();
    readonly ResultTiles _tiles = new();
    readonly Panel _panel = new() { AutoScroll = true, BackColor = Theme.Back };
    readonly ResultTable _table = new();
    List<DrillRun> _drills = new();
    List<AimRun> _runs = new();

    public ResultsPage(LauncherSettings settings) : base(L.T("Результаты", "Results"))
    {
        _settings = settings;
        var all = L.T("все", "all");
        _drill.Width = Theme.S(240);
        _drill.SetOptions(TrainingMode.All.Where(m => m.Available).Select(m => (m.Title, m.Key)), TrainingMode.AimKey);
        _drill.Changed += Render;
        _target.Width = Theme.S(150);
        _target.SetOptions(new[] { (all, "") }.Concat(AimOptions.Targets), "");
        _target.Changed += Render;
        _move.Width = Theme.S(150);
        _move.SetOptions(new[] { (all, "") }.Concat(AimOptions.Moves), "");
        _move.Changed += Render;
        _empty.Text = L.T("Результатов пока нет. Они появятся здесь после первой тренировки.", "No results yet. They will appear here after your first training.");
        Ui.DarkScroll(_panel);
        _panel.Controls.AddRange([_table, _drillTable]);
        Controls.AddRange([_drill, _target, _move, _empty, _tiles, _drillTiles, _panel]);
        Reload();
    }

    protected override void Place()
    {
        var left = Pad;
        foreach (var picker in new[] { _drill, _target, _move })
        {
            picker.Location = new Point(left, Top1);
            left = picker.Right + Theme.S(8);
        }
        var top = Top1 + Theme.ControlHeight + Theme.S(12);
        _empty.SetBounds(Pad, top + Theme.S(14), Math.Min(Inner, Theme.S(620)), Theme.S(80));
        _tiles.SetBounds(Pad, top, Inner, Theme.S(68));
        _drillTiles.Bounds = _tiles.Bounds;
        top = _tiles.Bottom + Theme.S(12);
        _panel.SetBounds(Pad, top, Inner, Height - top - Theme.S(14));
        _table.Width = Inner - SystemInformation.VerticalScrollBarWidth - Theme.S(6);
        _drillTable.Width = _table.Width;
    }

    public void Reload()
    {
        _runs = TrainingResults.Read(_settings.DataDir);
        _drills = TrainingResults.ReadDrills(_settings.DataDir);
        Render();
    }

    public void Select(string drill)
    {
        _drill.Value = drill;
        Render();
    }

    void Render()
    {
        var aim = _drill.Value == TrainingMode.AimKey;
        _table.Visible = aim;
        _drillTable.Visible = !aim;
        if (!aim)
        {
            RenderDrill();
            return;
        }

        _drillTiles.Visible = false;
        var runs = _runs.Where(r => (_target.Value.Length == 0 || r.Target == _target.Value) && (_move.Value.Length == 0 || r.Move == _move.Value)).ToList();
        var any = _runs.Count > 0;
        _target.Visible = any;
        _move.Visible = any;
        _tiles.Visible = any;
        _panel.Visible = any;
        _empty.Visible = !any;
        var complete = runs.Where(r => r.Complete).ToList();
        Subtitle(any ? Finished(runs.Count, complete.Count) : "");
        _tiles.Display(complete, Recent);
        _panel.AutoScrollPosition = Point.Empty;
        _table.Display(runs);
    }

    void RenderDrill()
    {
        var mode = TrainingMode.Find(_drill.Value);
        var runs = _drills.Where(r => r.Drill == _drill.Value).ToList();
        var complete = runs.Where(r => r.Complete).ToList();
        _target.Visible = false;
        _move.Visible = false;
        _tiles.Visible = false;
        _empty.Visible = false;
        _drillTiles.Visible = true;
        _panel.Visible = true;
        Subtitle(Finished(runs.Count, complete.Count));
        _drillTiles.Display(complete, Recent, mode?.ScoreTitle ?? "");
        _panel.AutoScrollPosition = Point.Empty;
        _drillTable.Display(runs, mode?.ScoreTitle ?? "");
    }

    static string Finished(int all, int complete)
    {
        return L.T($"до конца {complete}, прервано {all - complete}", $"finished {complete}, interrupted {all - complete}");
    }
}

sealed class DrillTiles : Control
{
    static readonly Font ValueFont = new("Segoe UI Semibold", 17f);

    List<DrillRun> _runs = new();
    int _recent;
    string _score = "";

    public DrillTiles()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void Display(List<DrillRun> runs, int recent, string score)
    {
        _runs = runs;
        _recent = recent;
        _score = score;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);

        var gap = Theme.S(10);
        var width = (Width - gap * 3) / 4;
        Rectangle Cell(int index) => new((width + gap) * index, 0, width - 1, Height - 1);

        var last = _runs.Take(_recent).ToList();
        var before = _runs.Skip(_recent).Take(_recent).ToList();
        var best = _runs.MaxBy(r => r.Score);
        var latest = _runs.FirstOrDefault();
        Blocks.Tile(g, Cell(0), L.T("Тренировок до конца", "Finished trainings"), _runs.Count.ToString(), _runs.Count > 0 ? L.T($"минут {_runs.Sum(r => r.Seconds) / 60:0}", $"{_runs.Sum(r => r.Seconds) / 60:0} min") : "", Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(1), _score + L.T(": рекорд", ": record"), best == null ? "—" : $"{best.Score:0}", best == null ? "" : $"{best.Time:dd.MM HH:mm}", Theme.AccentHover, ValueFont);
        var average = last.Count == 0 ? 0 : last.Average(r => r.Score);
        var change = before.Count == 0 ? L.T("раньше данных нет", "no earlier data") : (average - before.Average(r => r.Score)).ToString("+0.0;−0.0", L.Culture) + L.T($" к прошлым {before.Count}", $" vs previous {before.Count}");
        Blocks.Tile(g, Cell(2), _score + L.T($", последние {Math.Max(1, last.Count)}", $", last {Math.Max(1, last.Count)}"), last.Count == 0 ? "—" : $"{average:0.#}", last.Count == 0 ? "" : change, Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(3), L.T("Последняя", "Latest"), latest == null ? "—" : $"{latest.Score:0}", latest == null ? "" : $"{latest.Time:dd.MM HH:mm}", Theme.Gold, ValueFont);
    }
}

sealed class DrillTable : Control
{
    static int Row => Theme.S(76);
    static int Header => Theme.S(26);
    static int DateWidth => Theme.S(108);
    static int ScoreWidth => Theme.S(150);
    static int Line => Theme.S(21);

    List<DrillRun> _runs = new();
    DrillRun? _best;
    string _score = "";

    public DrillTable()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void Display(List<DrillRun> runs, string score)
    {
        _runs = runs;
        _score = score;
        _best = runs.Where(r => r.Complete).MaxBy(r => r.Score);
        Height = Header + Row * Math.Max(1, runs.Count);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);

        var pad = Theme.S(14);
        var setupLeft = pad + DateWidth;
        var scoreLeft = Width - ScoreWidth - pad;
        var wide = scoreLeft - setupLeft - Theme.S(10);
        void Head(string text, int x) => TextRenderer.DrawText(g, text.ToUpperInvariant(), Ui.Caps, new Point(x, Theme.S(4)), Theme.Muted, Ui.Raw);
        Head(L.T("Дата", "Date"), pad);
        Head(L.T("Настройки и подробности", "Setup and details"), setupLeft);
        Head(_score, scoreLeft);

        if (_runs.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("Этой тренировки в результатах пока нет.", "No results for this training yet."), Ui.Text, new Point(pad, Header + Theme.S(8)), Theme.Muted, Ui.Raw);
            return;
        }

        for (var i = 0; i < _runs.Count; i++)
        {
            var run = _runs[i];
            var y = Header + Row * i;
            if (y > e.ClipRectangle.Bottom || y + Row < e.ClipRectangle.Top) continue;
            Ui.Card(g, new Rectangle(0, y + Theme.S(2), Width - 1, Row - Theme.S(4)), run.Complete ? Theme.Card : Theme.CardDisabled);
            var color = run.Complete ? Theme.Text : Theme.Muted;
            var top = y + Theme.S(7);
            TextRenderer.DrawText(g, $"{run.Time:dd.MM HH:mm}", Ui.Text, new Rectangle(pad, top, DateWidth, Line), color, Ui.Plain | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, L.Stored(run.Setup), Ui.Strong, new Rectangle(setupLeft, top, wide, Line), color, Ui.Plain | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, $"{run.Score:0}", Ui.Heading, new Rectangle(scoreLeft, top - Theme.S(2), ScoreWidth, Line + Theme.S(8)), run == _best ? Theme.Gold : color, Ui.Plain | TextFormatFlags.VerticalCenter);
            var tail = run == _best ? L.T("рекорд", "record") : run.Complete ? "" : L.T($"прервано, {run.Seconds:0} с", $"interrupted, {run.Seconds:0} s");
            if (tail.Length > 0) TextRenderer.DrawText(g, tail, Ui.Small, new Rectangle(scoreLeft, top + Line + Theme.S(8), ScoreWidth, Line), run == _best ? Theme.Gold : Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);

            var details = run.Rows.Skip(1).Select(r => $"{L.Stored(r.Label)}: {L.Stored(r.Value)}").ToList();
            var half = Math.Min(3, (details.Count + 1) / 2);
            TextRenderer.DrawText(g, string.Join("    ", details.Take(half)), Ui.Small, new Rectangle(setupLeft, top + Line, wide, Line), Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, string.Join("    ", details.Skip(half)), Ui.Small, new Rectangle(setupLeft, top + Line * 2, wide, Line), Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);
        }
    }
}

sealed class ResultTiles : Control
{
    static readonly Font ValueFont = new("Segoe UI Semibold", 17f);

    List<AimRun> _runs = new();
    int _recent;

    public ResultTiles()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void Display(List<AimRun> runs, int recent)
    {
        _runs = runs;
        _recent = recent;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);

        var gap = Theme.S(10);
        var width = (Width - gap * 3) / 4;
        Rectangle Cell(int index) => new((width + gap) * index, 0, width - 1, Height - 1);

        var last = _runs.Take(_recent).ToList();
        var before = _runs.Skip(_recent).Take(_recent).ToList();
        var best = _runs.MaxBy(r => r.Accuracy);
        Blocks.Tile(g, Cell(0), L.T("Тренировок до конца", "Finished trainings"), _runs.Count.ToString(), _runs.Count > 0 ? L.T("выстрелов ", "shots ") + _runs.Sum(r => r.Shots).ToString("N0", L.Culture) : "", Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(1), L.T("Лучшая меткость", "Best accuracy"), best == null ? "—" : $"{best.Accuracy:0}%", best == null ? "" : $"{best.Time:dd.MM} · {AimOptions.Name(AimOptions.Targets, best.Target)}, {AimOptions.Name(AimOptions.Moves, best.Move)}", Theme.AccentHover, ValueFont);
        var average = last.Count == 0 ? 0 : last.Average(r => r.Accuracy);
        var change = before.Count == 0 ? L.T("раньше данных нет", "no earlier data") : (average - before.Average(r => r.Accuracy)).ToString("+0.0;−0.0", L.Culture) + L.T($" п.п. к прошлым {before.Count}", $" pp vs previous {before.Count}");
        Blocks.Tile(g, Cell(2), L.T($"Меткость, последние {Math.Max(1, last.Count)}", $"Accuracy, last {Math.Max(1, last.Count)}"), last.Count == 0 ? "—" : $"{average:0}%", last.Count == 0 ? "" : change, Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(3), L.T($"В голову, последние {Math.Max(1, last.Count)}", $"Headshots, last {Math.Max(1, last.Count)}"), last.Count == 0 ? "—" : $"{last.Average(r => r.HeadRate):0}%", _runs.Count == 0 ? "" : L.T("лучшее ", "best ") + $"{_runs.Max(r => r.HeadRate):0}%", Theme.Gold, ValueFont);
    }
}

sealed class ResultTable : Control
{
    static readonly int[] Widths = [108, 84, 84, 116, 170, 82, 100, 0];

    static string[] Titles => L.English
        ? ["Date", "Target", "Bot", "Place", "Accuracy", "Head", "Hits", "Damage"]
        : ["Дата", "Цель", "Бот", "Место", "Меткость", "В голову", "Попадания", "Урон"];

    static int Row => Theme.S(34);
    static int Header => Theme.S(26);

    List<AimRun> _runs = new();
    AimRun? _best;

    public ResultTable()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void Display(List<AimRun> runs)
    {
        _runs = runs;
        _best = runs.Where(r => r.Complete).MaxBy(r => r.Accuracy);
        Height = Header + Row * Math.Max(1, runs.Count);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);

        var pad = Theme.S(14);
        var x = pad;
        var titles = Titles;
        var stretch = Math.Max(1f, (Width - Theme.S(190)) / (float)Theme.S(Widths.Sum()));
        int Wide(int column) => (int)(Theme.S(Widths[column]) * stretch);
        var lefts = new int[titles.Length];
        for (var i = 0; i < titles.Length; i++)
        {
            lefts[i] = x;
            TextRenderer.DrawText(g, titles[i].ToUpperInvariant(), Ui.Caps, new Point(x, Theme.S(4)), Theme.Muted, Ui.Raw);
            x += Wide(i);
        }

        if (_runs.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("По этому отбору тренировок нет.", "No trainings for this filter."), Ui.Text, new Point(pad, Header + Theme.S(8)), Theme.Muted, Ui.Raw);
            return;
        }

        for (var i = 0; i < _runs.Count; i++)
        {
            var run = _runs[i];
            var y = Header + Row * i;
            if (y > e.ClipRectangle.Bottom || y + Row < e.ClipRectangle.Top) continue;
            Ui.Card(g, new Rectangle(0, y + Theme.S(2), Width - 1, Row - Theme.S(4)), run.Complete ? Theme.Card : Theme.CardDisabled);
            var color = run.Complete ? Theme.Text : Theme.Muted;
            void Cell(int column, string text, Color fore) => TextRenderer.DrawText(g, text, Ui.Text, new Rectangle(lefts[column], y, Wide(column) - Theme.S(8), Row), fore, Ui.Plain | TextFormatFlags.VerticalCenter);

            Cell(0, $"{run.Time:dd.MM HH:mm}", color);
            Cell(1, AimOptions.Name(AimOptions.Targets, run.Target), color);
            Cell(2, AimOptions.Name(AimOptions.Moves, run.Move), color);
            Cell(3, AimOptions.Name(AimOptions.Locations, run.Location), color);
            var grade = run.Complete ? Ui.Grade(run.Accuracy) : Theme.Border;
            Ui.Bar(g, new Rectangle(lefts[4], y + (Row - Theme.S(8)) / 2, Theme.S(96), Theme.S(8)), run.Accuracy, grade, false);
            TextRenderer.DrawText(g, $"{run.Accuracy:0}%", Ui.Strong, new Rectangle(lefts[4] + Theme.S(104), y, Theme.S(52), Row), run.Complete ? grade : Theme.Muted, Ui.Raw | TextFormatFlags.VerticalCenter);
            Cell(5, $"{run.HeadRate:0}%", color);
            Cell(6, $"{run.Hits} / {run.Shots}", color);
            var tail = run == _best ? L.T("рекорд", "record") : run.Complete ? "" : L.T($"прервано, {run.Seconds:0} с", $"interrupted, {run.Seconds:0} s");
            TextRenderer.DrawText(g, run.Damage.ToString(), Ui.Text, new Rectangle(lefts[7], y, Theme.S(60), Row), color, Ui.Plain | TextFormatFlags.VerticalCenter);
            if (tail.Length > 0) TextRenderer.DrawText(g, tail, Ui.Small, new Rectangle(lefts[7] + Theme.S(56), y, Width - lefts[7] - Theme.S(66), Row), run == _best ? Theme.Gold : Theme.Muted, Ui.Raw | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }
}
