using static ScreenshotUploader.TrayApp;
namespace ScreenshotUploader;

sealed class Toast : Flyout
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x8 | 0x80; return p; } }
    public Toast(string title, string body, bool error, Action? click, byte[]? thumb = null, Action? retry = null)
        : base(342, error ? 104 : 76, false)
    {
        int left = 46;
        if (thumb != null)
        {
            try
            {
                var image = Pictures.Decode(thumb);
                var pic = Add(new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.Zoom }, 10, 9, 76, 58);
                pic.Disposed += (_, _) => image.Dispose();
                Motion.Round(pic, D(6)); left = 97;
            }
            catch (Exception e) { Log.Warn(e.Message); }
        }
        if (left == 46) LabelAt(error ? "!" : "✓", 12, 11, 30, 31, error ? Color.Salmon : Color.MediumAquamarine, 16, true);
        LabelAt(title, left, 8, 330 - left, 27, Ink, 10, true);
        LabelAt(body, left, 34, 330 - left, error ? 36 : 33, Muted, 8.7f);
        void Run(Action? action) { Close(); action?.Invoke(); }
        foreach (Control c in Controls)
        {
            c.Cursor = click == null ? Cursors.Default : Cursors.Hand;
            c.Click += (_, _) => Run(click);
        }
        if (retry != null) Btn(T("Retry", "Riprova"), left, 71, 100, () => Run(retry), true, null, 26);
        int remaining = error ? 90 : 32;
        timer.Tick += (_, _) =>
        {
            if (Bounds.Contains(Cursor.Position) || --remaining > 0) return;
            timer.Stop();
            Motion.Animate(this, 125, t => { Opacity = 1 - t; if (t >= 1) Close(); });
        };
        Shown += (_, _) =>
        {
            if (Motion.Enabled && !Store.Demo)
            {
                Opacity = .12;
                Motion.Animate(this, 145, t => Opacity = .12 + .88 * t);
            }
            timer.Start();
        };
    }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}
