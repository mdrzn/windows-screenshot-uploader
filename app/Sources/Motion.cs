using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ScreenshotUploader;

static class Motion
{
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint arg, out int value, uint flags);
    internal static bool Enabled => !SystemInformation.HighContrast && SystemParametersInfo(0x1042, 0, out int enabled, 0) && enabled != 0;
    internal static void Round(Control c, int radius)
    {
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(c.ClientRectangle, new Size(radius, radius));
        c.Region = new Region(path);
    }
    internal static void Animate(Control control, int ms, Action<float> apply)
    {
        if (!Enabled || !control.Visible) { apply(1); return; }
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        long start = Environment.TickCount64;
        void End(object? sender, EventArgs args)
        {
            control.Disposed -= End;
            timer.Dispose();
        }
        control.Disposed += End;
        timer.Tick += (_, _) =>
        {
            float t = Math.Min(1, (Environment.TickCount64 - start) / (float)ms);
            if (t >= 1) End(null, EventArgs.Empty);
            apply(1 - MathF.Pow(1 - t, 3));
        };
        timer.Start();
    }
}

sealed class ActivityLine : Control
{
    readonly System.Windows.Forms.Timer clock = new() { Interval = 32 };
    public ActivityLine()
    {
        DoubleBuffered = true;
        clock.Tick += (_, _) => Invalidate();
        VisibleChanged += (_, _) => clock.Enabled = Visible && Motion.Enabled;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        int x = clock.Enabled ? (int)((Environment.TickCount64 % 1250) * Width / 950) - Width / 4 : 0;
        using var ink = new SolidBrush(ForeColor);
        e.Graphics.FillRectangle(ink, x, 0, clock.Enabled ? Width / 4 : Width, Height);
    }
    protected override void Dispose(bool disposing) { if (disposing) clock.Dispose(); base.Dispose(disposing); }
}
