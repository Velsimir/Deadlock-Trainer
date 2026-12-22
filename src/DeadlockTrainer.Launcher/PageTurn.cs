using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

sealed class PageTurn : Control, IMotion
{
    const float Duration = 170f;
    const int LayeredStyle = 0x00080000;
    const uint UseAlpha = 2;

    readonly Bitmap _picture;
    float _passed;

    PageTurn(Bitmap picture)
    {
        _picture = picture;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        SetStyle(ControlStyles.Selectable, false);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= LayeredStyle;
            return parameters;
        }
    }

    public static void Play(Form form, Control page, Action change)
    {
        if (!Motion.Allowed || !form.Visible || form.WindowState == FormWindowState.Minimized || !page.Visible || page.Width == 0)
        {
            change();
            return;
        }

        foreach (var old in form.Controls.OfType<PageTurn>().ToList()) old.Dispose();
        var picture = new Bitmap(page.Width, page.Height);
        page.DrawToBitmap(picture, new Rectangle(Point.Empty, page.Size));
        var turn = new PageTurn(picture) { Bounds = page.Bounds };
        try
        {
            form.Controls.Add(turn);
        }
        catch (Win32Exception)
        {
            turn.Dispose();
            change();
            return;
        }
        form.Controls.SetChildIndex(turn, form.Controls.GetChildIndex(page));
        turn.SetOpacity(1f);
        turn.Update();
        change();
        Motion.Start(turn);
    }

    public bool Step(float milliseconds)
    {
        if (IsDisposed) return false;
        _passed += milliseconds;
        if (_passed < Duration)
        {
            SetOpacity(1f - Motion.Smooth(_passed / Duration));
            return true;
        }
        Dispose();
        return false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SetOpacity(1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(_picture, 0, 0);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WmNcHitTest)
        {
            m.Result = Native.HitTransparent;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _picture.Dispose();
    }

    void SetOpacity(float value)
    {
        SetLayeredWindowAttributes(Handle, 0, (byte)Math.Clamp(value * 255, 0, 255), UseAlpha);
    }

    [DllImport("user32.dll")]
    static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
}
