using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed record AimRun(DateTime Time, string Target, string Move, string Location, bool Complete, double Seconds, int Shots, int Hits, double Accuracy, double HeadRate, int Damage, int ZonePercent);

public static class AimOptions
{
    public static readonly (string Text, string Value)[] Targets = [("Абрамс", "abrams"), ("Венатор", "venator"), ("Хейз", "haze")];
    public static readonly (string Text, string Value)[] Moves = [("лёгкий", "easy"), ("средний", "medium"), ("сложный", "hard")];
    public static readonly (string Text, string Value)[] Locations = [("мид-босс", "mid"), ("жёлтая линия", "yellow"), ("синяя линия", "blue"), ("зелёная линия", "green")];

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

public sealed class ResultsPage : Control
{
    const string Empty = "Результатов пока нет. Они появятся здесь после первой тренировки.";
    const string AimKey = "aim";
    const int Recent = 5;

    readonly LauncherSettings _settings;
    readonly Label _subtitle = new();
    readonly Label _empty = new();
    readonly Picker _target = new("Цель");
    readonly Picker _move = new("Бот");
    readonly Picker _drill = new("Режим");
    readonly DrillTiles _drillTiles = new();
    readonly DrillTable _drillTable = new();
    List<DrillRun> _drills = new();
    readonly ResultTiles _tiles = new();
    readonly Panel _panel = new();
    readonly ResultTable _table = new();
    List<AimRun> _runs = new();

    public ResultsPage(LauncherSettings settings, Size size, int padding)
    {
        _settings = settings;
        Size = size;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        var inner = size.Width - padding * 2;

        Controls.Add(new Label { Text = "Результаты", Font = Ui.Title, AutoSize = true, Location = new Point(padding - Theme.S(4), Theme.S(14)) });

        _drill.Size = new Size(Theme.S(200), Theme.S(26));
        _drill.Location = new Point(padding + inner - _drill.Width, Theme.S(24));
        _drill.SetOptions(TrainingMode.All.Where(m => m.Available).Select(m => (m.Title, m.Key)), AimKey);
        _drill.Changed += Render;
        Controls.Add(_drill);
        _move.Size = new Size(Theme.S(130), Theme.S(26));
        _move.Location = new Point(_drill.Left - _move.Width - Theme.S(8), Theme.S(24));
        _move.SetOptions(new[] { ("все", "") }.Concat(AimOptions.Moves), "");
        _move.Changed += Render;
        Controls.Add(_move);
        _target.Size = new Size(Theme.S(130), Theme.S(26));
        _target.Location = new Point(_move.Left - _target.Width - Theme.S(8), Theme.S(24));
        _target.SetOptions(new[] { ("все", "") }.Concat(AimOptions.Targets), "");
        _target.Changed += Render;
        Controls.Add(_target);

        _subtitle.ForeColor = Theme.Muted;
        _subtitle.Font = Ui.Text;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.AutoEllipsis = true;
        _subtitle.Location = new Point(padding + Theme.S(190), Theme.S(22));
        _subtitle.Size = new Size(_target.Left - padding - Theme.S(200), Theme.S(30));
        Controls.Add(_subtitle);

        _empty.Text = Empty;
        _empty.Font = new Font("Segoe UI", 11f);
        _empty.ForeColor = Theme.Muted;
        _empty.Location = new Point(padding, Theme.S(90));
        _empty.Size = new Size(Math.Min(inner, Theme.S(620)), Theme.S(80));
        Controls.Add(_empty);

        _tiles.Location = new Point(padding, Theme.S(66));
        _tiles.Size = new Size(inner, Theme.S(68));
        Controls.Add(_tiles);
        _drillTiles.Location = _tiles.Location;
        _drillTiles.Size = _tiles.Size;
        Controls.Add(_drillTiles);

        var top = Theme.S(146);
        _panel.Location = new Point(padding, top);
        _panel.Size = new Size(inner, size.Height - top - Theme.S(14));
        _panel.AutoScroll = true;
        _panel.BackColor = Theme.Back;
        Ui.DarkScroll(_panel);
        _table.Width = inner - SystemInformation.VerticalScrollBarWidth - Theme.S(6);
        _panel.Controls.Add(_table);
        _drillTable.Width = _table.Width;
        _panel.Controls.Add(_drillTable);
        Controls.Add(_panel);

        Reload();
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
        var aim = _drill.Value == AimKey;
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
        _subtitle.Text = any ? $"до конца {complete.Count}, прервано {runs.Count - complete.Count}" : "";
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
        _subtitle.Text = $"до конца {complete.Count}, прервано {runs.Count - complete.Count}";
        _drillTiles.Display(complete, Recent, mode?.ScoreTitle ?? "Счёт");
        _panel.AutoScrollPosition = Point.Empty;
        _drillTable.Display(runs, mode?.ScoreTitle ?? "Счёт");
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
        Blocks.Tile(g, Cell(0), "Тренировок до конца", _runs.Count.ToString(), _runs.Count > 0 ? $"минут {_runs.Sum(r => r.Seconds) / 60:0}" : "", Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(1), $"{_score}: рекорд", best == null ? "—" : $"{best.Score:0}", best == null ? "" : $"{best.Time:dd.MM HH:mm}", Theme.AccentHover, ValueFont);
        var average = last.Count == 0 ? 0 : last.Average(r => r.Score);
        var change = before.Count == 0 ? "раньше данных нет" : $"{average - before.Average(r => r.Score):+0.0;−0.0} к прошлым {before.Count}";
        Blocks.Tile(g, Cell(2), $"{_score}, последние {Math.Max(1, last.Count)}", last.Count == 0 ? "—" : $"{average:0.#}", last.Count == 0 ? "" : change, Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(3), "Последняя", latest == null ? "—" : $"{latest.Score:0}", latest == null ? "" : $"{latest.Time:dd.MM HH:mm}", Theme.Gold, ValueFont);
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
        void Head(string text, int x) => TextRenderer.DrawText(g, text.ToUpperInvariant(), Ui.Caps, new Point(x, Theme.S(4)), Theme.Muted, TextFormatFlags.NoPadding);
        Head("Дата", pad);
        Head("Настройки и подробности", setupLeft);
        Head(_score, scoreLeft);

        if (_runs.Count == 0)
        {
            TextRenderer.DrawText(g, "Этой тренировки в результатах пока нет.", Ui.Text, new Point(pad, Header + Theme.S(8)), Theme.Muted, TextFormatFlags.NoPadding);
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
            TextRenderer.DrawText(g, run.Setup, Ui.Strong, new Rectangle(setupLeft, top, wide, Line), color, Ui.Plain | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, $"{run.Score:0}", Ui.Heading, new Rectangle(scoreLeft, top - Theme.S(2), ScoreWidth, Line + Theme.S(8)), run == _best ? Theme.Gold : color, Ui.Plain | TextFormatFlags.VerticalCenter);
            var tail = run == _best ? "рекорд" : run.Complete ? "" : $"прервано, {run.Seconds:0} с";
            if (tail.Length > 0) TextRenderer.DrawText(g, tail, Ui.Small, new Rectangle(scoreLeft, top + Line + Theme.S(8), ScoreWidth, Line), run == _best ? Theme.Gold : Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);

            var details = run.Rows.Skip(1).Select(r => $"{r.Label}: {r.Value}").ToList();
            var half = Math.Min(3, (details.Count + 1) / 2);
            TextRenderer.DrawText(g, string.Join("    ", details.Take(half)), Ui.Small, new Rectangle(setupLeft, top + Line, wide, Line), Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, string.Join("    ", details.Skip(half)), Ui.Small, new Rectangle(setupLeft, top + Line * 2, wide, Line), Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);
        }
    }
}

sealed class ResultTiles : Control
{
    static readonly Font ValueFont = new("Segoe UI Semibold", 17f);
    static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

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
        Blocks.Tile(g, Cell(0), "Тренировок до конца", _runs.Count.ToString(), _runs.Count > 0 ? $"выстрелов {_runs.Sum(r => r.Shots).ToString("N0", Russian)}" : "", Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(1), "Лучшая меткость", best == null ? "—" : $"{best.Accuracy:0}%", best == null ? "" : $"{best.Time:dd.MM} · {AimOptions.Name(AimOptions.Targets, best.Target)}, {AimOptions.Name(AimOptions.Moves, best.Move)}", Theme.AccentHover, ValueFont);
        var average = last.Count == 0 ? 0 : last.Average(r => r.Accuracy);
        var change = before.Count == 0 ? "раньше данных нет" : $"{(average - before.Average(r => r.Accuracy)).ToString("+0.0;−0.0", Russian)} п.п. к прошлым {before.Count}";
        Blocks.Tile(g, Cell(2), $"Меткость, последние {Math.Max(1, last.Count)}", last.Count == 0 ? "—" : $"{average:0}%", last.Count == 0 ? "" : change, Theme.Gold, ValueFont);
        Blocks.Tile(g, Cell(3), $"В голову, последние {Math.Max(1, last.Count)}", last.Count == 0 ? "—" : $"{last.Average(r => r.HeadRate):0}%", _runs.Count == 0 ? "" : $"лучшее {_runs.Max(r => r.HeadRate):0}%", Theme.Gold, ValueFont);
    }
}

sealed class ResultTable : Control
{
    static readonly (string Title, int Width)[] Columns = [("Дата", 108), ("Цель", 84), ("Бот", 84), ("Место", 116), ("Меткость", 170), ("В голову", 78), ("Попадания", 100), ("Урон", 0)];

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
        var lefts = new int[Columns.Length];
        for (var i = 0; i < Columns.Length; i++)
        {
            lefts[i] = x;
            TextRenderer.DrawText(g, Columns[i].Title.ToUpperInvariant(), Ui.Caps, new Point(x, Theme.S(4)), Theme.Muted, TextFormatFlags.NoPadding);
            x += Theme.S(Columns[i].Width);
        }

        if (_runs.Count == 0)
        {
            TextRenderer.DrawText(g, "По этому отбору тренировок нет.", Ui.Text, new Point(pad, Header + Theme.S(8)), Theme.Muted, TextFormatFlags.NoPadding);
            return;
        }

        for (var i = 0; i < _runs.Count; i++)
        {
            var run = _runs[i];
            var y = Header + Row * i;
            if (y > e.ClipRectangle.Bottom || y + Row < e.ClipRectangle.Top) continue;
            Ui.Card(g, new Rectangle(0, y + Theme.S(2), Width - 1, Row - Theme.S(4)), run.Complete ? Theme.Card : Theme.CardDisabled);
            var color = run.Complete ? Theme.Text : Theme.Muted;
            void Cell(int column, string text, Color fore) => TextRenderer.DrawText(g, text, Ui.Text, new Rectangle(lefts[column], y, Theme.S(Columns[column].Width) - Theme.S(8), Row), fore, Ui.Plain | TextFormatFlags.VerticalCenter);

            Cell(0, $"{run.Time:dd.MM HH:mm}", color);
            Cell(1, AimOptions.Name(AimOptions.Targets, run.Target), color);
            Cell(2, AimOptions.Name(AimOptions.Moves, run.Move), color);
            Cell(3, AimOptions.Name(AimOptions.Locations, run.Location), color);
            var grade = run.Complete ? Ui.Grade(run.Accuracy) : Theme.Border;
            Ui.Bar(g, new Rectangle(lefts[4], y + (Row - Theme.S(8)) / 2, Theme.S(96), Theme.S(8)), run.Accuracy, grade, false);
            TextRenderer.DrawText(g, $"{run.Accuracy:0}%", Ui.Strong, new Rectangle(lefts[4] + Theme.S(104), y, Theme.S(52), Row), run.Complete ? grade : Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            Cell(5, $"{run.HeadRate:0}%", color);
            Cell(6, $"{run.Hits} / {run.Shots}", color);
            var tail = run == _best ? "рекорд" : run.Complete ? "" : $"прервано, {run.Seconds:0} с";
            TextRenderer.DrawText(g, run.Damage.ToString(), Ui.Text, new Rectangle(lefts[7], y, Theme.S(60), Row), color, Ui.Plain | TextFormatFlags.VerticalCenter);
            if (tail.Length > 0) TextRenderer.DrawText(g, tail, Ui.Small, new Rectangle(lefts[7] + Theme.S(56), y, Width - lefts[7] - Theme.S(66), Row), run == _best ? Theme.Gold : Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }
}
