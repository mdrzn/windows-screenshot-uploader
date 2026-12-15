using System.Drawing.Drawing2D;

namespace ScreenshotUploader;

enum ToolKind { Select, Arrow, Box, Oval, Highlight, Cover, Step, Text }

sealed record Mark(ToolKind Tool, PointF A, PointF B, Color Ink, float Stroke, string Label = "", bool Plain = false)
{
    public RectangleF Box => RectangleF.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y));
    public bool CanResize => Tool is not (ToolKind.Step or ToolKind.Text);
    public bool Valid => Tool switch
    {
        ToolKind.Step => true,
        ToolKind.Text => !string.IsNullOrWhiteSpace(Label),
        ToolKind.Arrow => Box.Width + Box.Height >= 2,
        _ => Box.Width >= 1 && Box.Height >= 1
    };
    public Mark Shifted(PointF delta, Size size)
    {
        var r = Box;
        float dx = Math.Clamp(delta.X, -r.Left, Math.Max(-r.Left, size.Width - r.Right));
        float dy = Math.Clamp(delta.Y, -r.Top, Math.Max(-r.Top, size.Height - r.Bottom));
        return this with { A = new(A.X + dx, A.Y + dy), B = new(B.X + dx, B.Y + dy) };
    }
    public bool Contains(PointF point, float tolerance)
    {
        if (Tool != ToolKind.Arrow) return RectangleF.Inflate(Box, tolerance, tolerance).Contains(point);
        float dx = B.X - A.X, dy = B.Y - A.Y;
        var t = Math.Clamp(((point.X - A.X) * dx + (point.Y - A.Y) * dy) / Math.Max(1, dx * dx + dy * dy), 0, 1);
        float x = A.X + dx * t - point.X, y = A.Y + dy * t - point.Y;
        return x * x + y * y <= (Stroke + tolerance) * (Stroke + tolerance);
    }
    public void Paint(Graphics g)
    {
        if (!Valid) return;
        var r = Box;
        using var brush = new SolidBrush(Ink);
        using var pen = new Pen(Ink, Stroke) { LineJoin = LineJoin.Round };
        switch (Tool)
        {
            case ToolKind.Arrow:
                using (var tip = new AdjustableArrowCap(3.6f, 4.2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.CustomEndCap = tip;
                    g.DrawLine(pen, A, B);
                }
                break;
            case ToolKind.Box: g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height); break;
            case ToolKind.Oval: g.DrawEllipse(pen, r); break;
            case ToolKind.Highlight:
                using (var glow = new SolidBrush(Color.FromArgb(95, Ink))) g.FillRectangle(glow, r);
                break;
            case ToolKind.Cover:
                // Opaque, integer-aligned even when zoomed or drawn backwards.
                var mode = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(Brushes.Black, Rectangle.FromLTRB((int)Math.Floor(r.Left), (int)Math.Floor(r.Top),
                    (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom)));
                g.SmoothingMode = mode;
                break;
            case ToolKind.Text:
            case ToolKind.Step:
                bool circle = Tool == ToolKind.Step;
                if (circle) g.FillEllipse(brush, r); else if (!Plain) g.FillRectangle(brush, r);
                using (var font = new Font("Segoe UI", Math.Max(1, r.Height * (circle ? 0.51f : 0.60f)), FontStyle.Bold, GraphicsUnit.Pixel))
                using (var format = new StringFormat(StringFormat.GenericTypographic)
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    FormatFlags = StringFormatFlags.NoWrap
                })
                    g.DrawString(Label, font, Plain ? brush : Ink.R * 0.299 + Ink.G * 0.587 + Ink.B * 0.114 > 146 ? Brushes.Black : Brushes.White, r, format);
                break;
        }
    }
}

// Store annotation edits, never a bitmap per undo step.
sealed class MarkHistory
{
    readonly List<Mark> marks = [];
    readonly Stack<(int index, Mark? before, Mark? after)> undo = new(), redo = new();
    public IReadOnlyList<Mark> Items => marks;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public int NextStep => marks.Where(m => m.Tool == ToolKind.Step).Select(m => int.TryParse(m.Label, out int n) ? n : 0).DefaultIfEmpty().Max() + 1;
    public void Change(int index, Mark? next)
    {
        if (next != null && !next.Valid) return;
        Mark? old = index == marks.Count ? null : marks[index];
        if (old == next) return;
        Apply(index, old, next);
        undo.Push((index, old, next));
        redo.Clear();
    }
    void Apply(int index, Mark? from, Mark? to)
    {
        if (to == null) marks.RemoveAt(index);
        else if (from == null) marks.Insert(index, to);
        else marks[index] = to;
    }
    public void Undo()
    {
        if (!undo.TryPop(out var op)) return;
        Apply(op.index, op.after, op.before); redo.Push(op);
    }
    public void Redo()
    {
        if (!redo.TryPop(out var op)) return;
        Apply(op.index, op.before, op.after); undo.Push(op);
    }
}

sealed class ImageView
{
    public Size ImageSize { get; }
    public Size Frame { get; private set; }
    public float Scale { get; private set; } = 1;
    public PointF Origin { get; private set; }
    bool fit = true;
    public ImageView(Size image) { ImageSize = image; }
    public float FitScale => Math.Clamp(Math.Min((Frame.Width - 24f) / ImageSize.Width, (Frame.Height - 24f) / ImageSize.Height), 0.001f, 1f);
    public PointF Center => new(Frame.Width / 2f, Frame.Height / 2f);
    public PointF ToImage(PointF p) => new((p.X - Origin.X) / Scale, (p.Y - Origin.Y) / Scale);
    public PointF Constrain(PointF p) => new(Math.Clamp(p.X, 0, ImageSize.Width), Math.Clamp(p.Y, 0, ImageSize.Height));
    public PointF ToScreen(PointF p) => new(Origin.X + p.X * Scale, Origin.Y + p.Y * Scale);
    public void Resize(Size size)
    {
        var before = ToImage(Center);
        Frame = size;
        if (fit) Fit(); else Move(new(Center.X - before.X * Scale, Center.Y - before.Y * Scale));
    }
    public void Fit() { fit = true; Scale = FitScale; Move(PointF.Empty); }
    public void Zoom(float scale, PointF anchor)
    {
        var before = ToImage(anchor);
        Scale = Math.Clamp(scale, FitScale, 12f);
        fit = Scale == FitScale;
        Move(new(anchor.X - before.X * Scale, anchor.Y - before.Y * Scale));
    }
    public void Move(PointF origin)
    {
        static float Axis(float pos, float length, float space) => length <= space ? (space - length) / 2 : Math.Clamp(pos, space - length, 0);
        Origin = new(Axis(origin.X, ImageSize.Width * Scale, Frame.Width), Axis(origin.Y, ImageSize.Height * Scale, Frame.Height));
    }
}
