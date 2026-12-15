using System.Drawing.Drawing2D;
using static ScreenshotUploader.TrayApp;

namespace ScreenshotUploader;

// One preview per dashboard. Image decoding is serialized so sweeping across
// several 8K captures cannot leave a queue of full-sized bitmaps in memory.
sealed class HoverPreview : IDisposable
{
    static readonly SemaphoreSlim decoder = new(1, 1);
    CancellationTokenSource? active;
    PeekWindow? popup;
    bool disposed;
    PointF focus = new(.5f, .5f);
    public void Magnify(bool enabled) => popup?.Magnify(enabled, focus);

    internal bool Visible => popup?.Visible == true;
    internal bool Loaded => popup?.Loaded == true;

    public void Attach(Form owner, PictureBox pic, string path)
    {
        pic.MouseEnter += (_, _) => { focus = new(.5f, .5f); Show(owner, pic, path); };
        pic.MouseMove += (_, e) =>
        {
            var src = pic.Image?.Size ?? pic.ClientSize;
            var fit = PeekWindow.Fit(src, pic.ClientSize, 8);
            focus = new(Math.Clamp((e.X - (pic.Width - fit.Width) / 2f) / fit.Width, 0f, 1f),
                Math.Clamp((e.Y - (pic.Height - fit.Height) / 2f) / fit.Height, 0f, 1f));
            Magnify(Control.ModifierKeys.HasFlag(Keys.Shift));
        };
        pic.MouseLeave += (_, _) => Cancel();
        pic.MouseDown += (_, _) => Cancel();
        pic.Disposed += (_, _) => Cancel();
    }

    internal async void Show(Form owner, PictureBox picture, string path)
    {
        Cancel();
        if (disposed || !owner.Visible || !picture.Visible) return;
        var source = active = new CancellationTokenSource();
        var token = source.Token;
        Bitmap? scaled = null;
        try
        {
            await Task.Delay(170, token);
            if (owner.IsDisposed || picture.IsDisposed || !owner.Visible || token.IsCancellationRequested) return;
            var bounds = owner.Bounds;
            var area = Screen.FromRectangle(bounds).WorkingArea;
            var pivot = picture.RectangleToScreen(picture.ClientRectangle);
            var dpi = owner.DeviceDpi;
            var max = PeekWindow.Space(area, bounds, dpi);
            if (max.Width < 80 || max.Height < 70) return;
            var preview = popup = new PeekWindow();
            if (owner.Opacity == 0) preview.Opacity = 0;
            if (picture.Image is Image thumb)
                preview.Present(owner, thumb, area, bounds, pivot, max, dpi, null);
            await decoder.WaitAsync(token);
            Size pixels;
            try
            {
                (scaled, pixels) = await Task.Run(() => Read(path, new Size(Math.Min(2240, max.Width * 3), Math.Min(1752, max.Height * 3)), token), token);
            }
            finally { decoder.Release(); }
            if (token.IsCancellationRequested || owner.IsDisposed || !owner.Visible || picture.IsDisposed || preview.IsDisposed) return;
            preview.Present(owner, scaled, area, bounds, pivot, max, dpi, pixels);
            Magnify(Control.ModifierKeys.HasFlag(Keys.Shift));
            scaled = null; // ownership transferred to the preview
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) Log.Warn("Preview: " + ex.Message); }
        finally { scaled?.Dispose(); }
    }

    internal static (Bitmap picture, Size pixels) Read(string file, Size maximum, CancellationToken token)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var original = Image.FromStream(stream);
        token.ThrowIfCancellationRequested();
        if ((long)original.Width * original.Height > 50_000_000) throw new InvalidDataException("Image exceeds 50 MP");
        var size = PeekWindow.Fit(original.Size, maximum, 1);
        var picture = new Bitmap(size.Width, size.Height);
        try
        {
            using var g = Graphics.FromImage(picture);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(original, 0, 0, size.Width, size.Height);
            return (picture, original.Size);
        }
        catch { picture.Dispose(); throw; }
    }

    public void Cancel()
    {
        active?.Cancel();
        active?.Dispose();
        active = null;
        popup?.Dispose();
        popup = null;
    }
    public void Dispose() { disposed = true; Cancel(); }
}

sealed class PeekWindow : Form
{
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8; return p; }
    }
    Image? picture;
    Bitmap? owned;
    internal bool Loaded => owned != null;
    string caption = "";
    int pad, foot;
    PointF focus;
    bool magnified;
    public void Magnify(bool enabled, PointF at)
    {
        if (!enabled && !magnified) return;
        focus = at;
        magnified = enabled;
        Invalidate();
    }


    public PeekWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        BackColor = PaletteTheme.Background;
        Font = new Font("Segoe UI", 8.5f);
        AutoScaleMode = AutoScaleMode.None;
    }
    static int Px(int units, int dpi) => (int)Math.Round(units * dpi / 96d);
    internal static Size Fit(Size size, Size available, double upscale)
    {
        var scale = Math.Min(upscale, Math.Min(available.Width / (double)size.Width, available.Height / (double)size.Height));
        return new Size(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)));
    }
    internal static Size Space(Rectangle area, Rectangle panel, int dpi)
    {
        int side = Math.Max(panel.Left - area.Left, area.Right - panel.Right);
        int vertical = Math.Max(panel.Top - area.Top, area.Bottom - panel.Bottom);
        bool beside = side >= Px(232, dpi) || vertical < Px(172, dpi);
        return new Size(Math.Min(Px(560, dpi), (beside ? side : area.Width) - Px(36, dpi)),
            Math.Min(Px(438, dpi), (beside ? area.Height : vertical) - Px(62, dpi)));
    }
    internal static Rectangle Position(Rectangle area, Rectangle panel, Rectangle pivot, Size size, int dpi)
    {
        int gap = Px(10, dpi);
        int left = panel.Left - area.Left, right = area.Right - panel.Right;
        int x, y;
        if (Math.Max(left, right) >= size.Width + gap)
        {
            x = left >= right ? panel.Left - size.Width - gap : panel.Right + gap;
            y = pivot.Top + (pivot.Height - size.Height) / 2;
        }
        else
        {
            x = panel.Left + (panel.Width - size.Width) / 2;
            y = panel.Top - area.Top > area.Bottom - panel.Bottom ? panel.Top - size.Height - gap : panel.Bottom + gap;
        }
        return new Rectangle(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - size.Width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - size.Height)), size.Width, size.Height);
    }

    public void Present(Form owner, Image image, Rectangle area, Rectangle panel, Rectangle pivot, Size max, int dpi, Size? pixels)
    {
        pad = Px(10, dpi);
        foot = Px(24, dpi);
        var target = Fit(image.Size, max, pixels == null ? 8 : 2);
        picture = image;
        if (pixels is Size original)
        {
            owned = (Bitmap)image;
            caption = $"{original.Width} × {original.Height}";
        }
        else caption = T("Preview", "Anteprima");
        var size = new Size(Math.Max(Math.Min(Px(145, dpi), max.Width), target.Width) + 2 * pad, target.Height + 2 * pad + foot);
        Bounds = Position(area, panel, pivot, size, dpi);
        Motion.Round(this, Px(12, dpi));
        if (!Visible) { Owner = owner; Show(); }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (picture == null) return;
        var imageBox = Fit(picture.Size, new Size(Width - 2 * pad, Height - 2 * pad - foot), 8);
        var r = new Rectangle((Width - imageBox.Width) / 2, pad, imageBox.Width, imageBox.Height);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        if (magnified && owned != null)
        {
            float w = picture.Width / 3f, h = picture.Height / 3f;
            float x = Math.Clamp(picture.Width * focus.X - w / 2f, 0, picture.Width - w);
            float y = Math.Clamp(picture.Height * focus.Y - h / 2f, 0, picture.Height - h);
            g.DrawImage(picture, r, x, y, w, h, GraphicsUnit.Pixel);
        }
        else g.DrawImage(picture, r);
        string label = caption;
        if (owned != null && Width > 240 * DeviceDpi / 96) label += magnified ? "   ·   3×" : "   ·   Shift + " + T("move to zoom", "muovi per ingrandire");
        TextRenderer.DrawText(g, label, Font, new Rectangle(pad, Height - foot - pad, Width - 2 * pad, foot + pad),
            PaletteTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using var border = new Pen(PaletteTheme.Line);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { owned?.Dispose(); owned = null; picture = null; }
        base.Dispose(disposing);
    }
}
