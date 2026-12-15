using System.Drawing.Drawing2D;

namespace ScreenshotUploader;

sealed class ToggleSwitch : CheckBox
{
    float position;
    int version;
    internal ToggleSwitch()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        AutoSize = false;
        Font = new Font("Segoe UI", 9.25f);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        float dpi = DeviceDpi / 96f;
        int track = (int)Math.Round(34 * dpi), h = (int)Math.Round(18 * dpi);
        var bounds = new Rectangle(Width - track - 2, (Height - h) / 2, track, h);
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(bounds, new Size(h / 2, h / 2));
        Color color = Checked ? Color.FromArgb(123, 80, 233) : PaletteTheme.Light ? Color.FromArgb(165, 165, 175) : Color.FromArgb(79, 83, 91);
        if (!Enabled) color = Color.FromArgb(56, 58, 65);
        using var fill = new SolidBrush(color);
        g.FillPath(fill, shape);
        int inset = Math.Max(2, (int)Math.Round(3 * dpi));
        g.FillEllipse(Brushes.White, bounds.Left + inset + (int)((track - h) * position), bounds.Top + inset, h - 2 * inset, h - 2 * inset);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, bounds.Left - 3, Height),
            Enabled ? ForeColor : SystemColors.GrayText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle, ForeColor, BackColor);
    }
    protected override void OnCheckedChanged(EventArgs e)
    {
        float from = position, to = Checked ? 1 : 0;
        int change = ++version;
        if (!IsHandleCreated) position = to;
        else Motion.Animate(this, 135, t => { if (change == version) { position = from + (to - from) * t; Invalidate(); } });
        base.OnCheckedChanged(e);
    }
}

sealed class Hint : ToolTip
{
    internal Hint()
    {
        OwnerDraw = true;
        InitialDelay = 550;
        ReshowDelay = 140;
        AutoPopDelay = 6000;
        Popup += (_, e) =>
        {
            int dpi = e.AssociatedControl?.DeviceDpi ?? 96;
            var text = GetToolTip(e.AssociatedControl);
            var max = (int)(360 * dpi / 96f);
            var size = TextRenderer.MeasureText(text, SystemFonts.MessageBoxFont, new Size(max, 1000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int pad = (int)(9 * dpi / 96f);
            e.ToolTipSize = new Size(Math.Min(size.Width, max) + 2 * pad, size.Height + pad * 2);
        };
        Draw += (_, e) =>
        {
            using var brush = new SolidBrush(Color.FromArgb(45, 48, 55));
            e.Graphics.FillRectangle(brush, e.Bounds);
            int pad = (int)(9 * (e.AssociatedControl?.DeviceDpi ?? 96) / 96f);
            var box = Rectangle.Inflate(e.Bounds, -pad, -pad);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, SystemFonts.MessageBoxFont, box, Color.WhiteSmoke,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.PathEllipsis | TextFormatFlags.VerticalCenter);
        };
    }
}

// One owner-drawn drop list. Keeps the native keyboard and accessibility behavior.
sealed class ChoiceBox : ComboBox
{
    public ChoiceBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        BackColor = PaletteTheme.Surface;
        ForeColor = PaletteTheme.Text;
        Font = new Font("Segoe UI", 9.25f);
        ItemHeight = (int)Math.Round(23 * DeviceDpi / 96f);
    }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        using var fill = new SolidBrush(e.State.HasFlag(DrawItemState.Selected) && !e.State.HasFlag(DrawItemState.ComboBoxEdit)
            ? PaletteTheme.Highlight : BackColor);
        e.Graphics.FillRectangle(fill, e.Bounds);
        var bounds = Rectangle.Inflate(e.Bounds, -4, 0);
        TextRenderer.DrawText(e.Graphics, Items[e.Index]?.ToString(), Font, bounds, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int Paint = 0xF, PrintClient = 0x318, Print = 0x317;
        if (!IsHandleCreated || Width < 30 || Height < 8 || m.Msg is not (Paint or PrintClient or Print)) return;
        using var g = m.Msg == Paint || m.WParam == IntPtr.Zero ? CreateGraphics() : Graphics.FromHdc(m.WParam);
        int right = Width - SystemInformation.VerticalScrollBarWidth - 4;
        using var fill = new SolidBrush(BackColor);
        g.FillRectangle(fill, right, 0, Width - right, Height);
        g.FillRectangle(fill, 0, 0, Width, 3);
        g.FillRectangle(fill, 0, Height - 3, Width, 3);
        g.FillRectangle(fill, 0, 0, 3, Height);
        using var outline = new Pen(Focused ? Color.FromArgb(125, 202, 255) : Color.FromArgb(77, 81, 91));
        g.DrawRectangle(outline, 0, 0, Width - 1, Height - 1);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = (Width + right) / 2, y = Height / 2, d = Math.Max(3, DeviceDpi / 26);
        using var pen = new Pen(PaletteTheme.Muted, Math.Max(1f, DeviceDpi / 90f));
        g.DrawLines(pen, new Point[] { new(x - d, y - d / 2), new(x, y + d / 2), new(x + d, y - d / 2) });
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (DroppedDown) base.OnMouseWheel(e);
        else if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }
}

// Resolution-independent tool symbols. Coordinates use a 24 x 24 view box.
static class ToolSymbols
{
    internal static void Draw(Graphics g, Rectangle bounds, ToolKind kind, Color color, int dpi)
    {
        var state = g.Save();
        float size = Math.Min(bounds.Height - 4, 20 * dpi / 96f);
        g.TranslateTransform(bounds.Left + (bounds.Width - size) / 2, bounds.Top + (bounds.Height - size) / 2);
        g.ScaleTransform(size / 24f, size / 24f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = new Pen(color, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var brush = new SolidBrush(color);
        switch (kind)
        {
            case ToolKind.Select:
                g.DrawPolygon(p, new Point[] { new(5, 3), new(20, 14), new(13, 14), new(9, 21) }); break;
            case ToolKind.Arrow:
                g.DrawLine(p, 4, 20, 20, 4); g.DrawLines(p, new Point[] { new(10, 4), new(20, 4), new(20, 14) }); break;
            case ToolKind.Box: g.DrawRectangle(p, 3, 5, 18, 14); break;
            case ToolKind.Oval: g.DrawEllipse(p, 3, 3, 18, 18); break;
            case ToolKind.Highlight:
                g.DrawPolygon(p, new Point[] { new(6, 12), new(15, 3), new(21, 9), new(12, 18) });
                g.FillPolygon(brush, new Point[] { new(4, 17), new(8, 13), new(11, 16), new(7, 20), new(3, 20) });
                g.DrawLine(p, 12, 21, 21, 21); break;
            case ToolKind.Cover:
                g.DrawRectangle(p, 3, 4, 18, 16);
                g.FillRectangle(brush, 3, 9, 18, 6); break;
            case ToolKind.Step:
                g.DrawEllipse(p, 2, 2, 20, 20);
                g.DrawLines(p, new Point[] { new(9, 10), new(12, 7), new(12, 17) });
                g.DrawLine(p, 9, 17, 15, 17); break;
            case ToolKind.Text:
                g.DrawLines(p, new Point[] { new(4, 8), new(4, 4), new(20, 4), new(20, 8) });
                g.DrawLine(p, 12, 5, 12, 20); g.DrawLine(p, 8, 20, 16, 20); break;
        }
        g.Restore(state);
    }
}
