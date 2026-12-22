namespace DeadlockTrainer.Launcher;

public sealed class ModeCard : Painted
{
    static readonly Font TitleFont = new("Segoe UI Semibold", 15f);

    readonly FlatButton _run;

    public ModeCard(TrainingMode mode, Action<TrainingMode> run)
    {
        Mode = mode;
        BackColor = Theme.Card;
        _run = mode.Link == null
            ? Ui.Flat(L.T("Запустить", "Start"), Theme.Accent, Theme.AccentHover, Theme.Text, Ui.Strong)
            : Ui.Flat(L.T("Открыть сайт", "Open website"), Theme.Link, Theme.LinkHover, Theme.Text, Ui.Strong);
        _run.Size = new Size(Theme.S(132), Theme.S(36));
        _run.Click += (_, _) => run(Mode);
        Controls.Add(_run);
        Height = Theme.S(78);
    }

    public TrainingMode Mode { get; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool CanRun
    {
        get => _run.Enabled;
        set => _run.Enabled = value;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _run.Location = new Point(Width - _run.Width - Theme.S(18), (Height - _run.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Back);
        Ui.Card(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Card);
        var width = _run.Left - Theme.S(32);
        TextRenderer.DrawText(g, Mode.Title, TitleFont, new Rectangle(Theme.S(18), Theme.S(12), width, Theme.S(30)), Theme.Text, Ui.Plain);
        TextRenderer.DrawText(g, Mode.Description, Ui.Text, new Rectangle(Theme.S(19), Theme.S(44), width, Theme.S(24)), Theme.Muted, Ui.Plain);
    }
}
