using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static ScreenshotUploader.TrayApp;

namespace ScreenshotUploader;

sealed class Editor : Form
{
    static readonly Color Ink = Color.FromArgb(239, 242, 248), Muted = Color.FromArgb(171, 180, 193),
        PanelColor = Color.FromArgb(34, 36, 41), Accent = Color.FromArgb(126, 205, 255), Active = Color.FromArgb(40, 66, 87);
    readonly Bitmap image;
    // Keep a single reduced layer for large captures. Marks always use source coordinates.
    Bitmap? reduced;
    bool resizing;
    readonly ImageView view;
    readonly MarkHistory history = new();
    readonly Hint tips = new() { InitialDelay = 380, ReshowDelay = 100 };
    readonly Panel rail = new() { Dock = DockStyle.Top, BackColor = Color.FromArgb(19, 21, 25) };
    readonly Panel top = new() { BackColor = PanelColor };
    Button duplicate = null!, remove = null!, background = null!;
    bool plain;
    int editingText = -1;
    readonly Panel bottom = new() { Dock = DockStyle.Bottom, BackColor = PanelColor };
    sealed class Canvas : Control
    {
        public Canvas() { DoubleBuffered = true; ResizeRedraw = true; TabStop = true; Dock = DockStyle.Fill; BackColor = Color.FromArgb(19, 21, 25); }
    }
    readonly Canvas canvas = new();
    readonly Label scaleLabel = new() { ForeColor = Ink, TextAlign = ContentAlignment.MiddleCenter };
    readonly Label detail = new() { ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    readonly List<Button> tools = [];
    readonly List<InkChoice> colors = [];
    Button undo = null!, redo = null!, weight = null!, accept = null!, cancel = null!;
    readonly string[] labels = [T("Select and move","Seleziona e sposta"),T("Arrow","Freccia"),T("Rectangle","Rettangolo"),T("Ellipse","Ellisse"),
        T("Highlight","Evidenzia"),T("Blackout","Oscura"),T("Number","Numero"),T("Text","Testo")];
    readonly Color[] palette = [Color.FromArgb(255, 87, 82), Color.FromArgb(255, 211, 65), Color.FromArgb(63, 225, 172), Color.FromArgb(91, 179, 255), Color.White];
    readonly bool viewing;
    ToolKind kind = ToolKind.Arrow;
    Color ink, previousInk;
    int stroke = 1, selected = -1;
    PointF? origin;
    PointF panOrigin;
    Point pointer;
    bool panning, space, exporting;
    int endpoint;
    Mark? draft;
    TextBox? text;
    PointF textAt;
    bool textCancelled;
    public byte[]? Result { get; private set; }
    public bool EditCopy { get; private set; }
    internal ImageView View => view;
    internal MarkHistory History => history;
    internal Control Surface => canvas;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    int D(int n) => (int)Math.Round(n * DeviceDpi / 96d);

    public Editor(byte[] png, bool preview = false) : this(Pictures.Decode(png), preview) { }
    public Editor(Bitmap source, bool preview = false)
    {
        image = source;
        viewing = preview;
        view = new ImageView(image.Size);
        ink = Features.Current.InkArgb is int saved ? Color.FromArgb(saved) : palette[0];
        stroke = Math.Clamp(Features.Current.Stroke, 0, 2);
        Text = (preview ? T("Preview", "Anteprima") : T("Annotate", "Annota")) + "   ·   Screenshot Uploader";
        Icon = Icons.App();
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = PanelColor;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 9.25f);
        KeyPreview = true;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var rect = WindowBounds(area, image.Size, DeviceDpi, preview);
        MinimumSize = new Size(Math.Min(rect.Width, D(preview ? 475 : 618)), Math.Min(rect.Height, D(315)));
        Bounds = rect;
        HandleCreated += (_, _) =>
        {
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            }
        };
        Controls.Add(canvas); Controls.Add(bottom);
        if (!preview) { Controls.Add(rail); rail.Controls.Add(top); BuildToolbar(); }
        BuildFooter();
        canvas.Paint += (_, e) => PaintCanvas(e.Graphics);
        canvas.Resize += (_, _) => { view.Resize(canvas.ClientSize); UpdateInfo(); };
        canvas.MouseDown += Begin;
        canvas.MouseMove += MovePointer;
        canvas.MouseUp += End;
        canvas.MouseWheel += (_, e) => Zoom(view.Scale * (float)Math.Pow(1.2, e.Delta / 120d), e.Location);
        canvas.MouseDoubleClick += (_, e) => { if (viewing && e.Button == MouseButtons.Left) Zoom(view.Scale <= view.FitScale ? 1 : view.FitScale, e.Location); };
        canvas.MouseDoubleClick += (_, e) =>
        {
            if (viewing || e.Button != MouseButtons.Left || kind is ToolKind.Text or ToolKind.Step) return;
            var point = view.ToImage(e.Location);
            for (int i = history.Items.Count - 1; i >= 0; i--)
            {
                var mark = history.Items[i];
                if (!mark.Contains(point, 4 / view.Scale)) continue;
                CancelStroke(); SetTool(ToolKind.Select); selected = i; PickStyle(mark);
                if (mark.Tool == ToolKind.Text)
                {
                    editingText = i; StartText(mark.A); text!.Text = mark.Label; text.SelectAll();
                }
                UpdateInfo(); return;
            }
        };
        canvas.MouseCaptureChanged += (_, _) => { if (!canvas.Capture && (origin.HasValue || panning)) CancelStroke(); };
        Deactivate += (_, _) => { space = false; CancelStroke(); };
        KeyUp += (_, e) => { if (e.KeyCode == Keys.Space) { space = false; UpdateCursor(); } };
        FormClosing += (_, e) => { if (exporting) e.Cancel = true; };
        DpiChanged += (_, _) => LayoutBars();
        ResizeBegin += (_, _) => resizing = true;
        ResizeEnd += (_, _) => { resizing = false; canvas.Invalidate(); };
        ClientSizeChanged += (_, _) => LayoutBars();
        LayoutBars();
        view.Resize(canvas.ClientSize);
        UpdateInfo();
        Shown += (_, _) => canvas.Focus();
    }

    internal static Rectangle WindowBounds(Rectangle area, Size image, int dpi, bool preview)
    {
        int Px(int value) => (int)Math.Round(value * dpi / 96d);
        int width = Math.Min((int)(area.Width * 0.88), Math.Clamp(image.Width + Px(40), Px(preview ? 540 : 715), Px(1000)));
        int height = Math.Min((int)(area.Height * 0.84), Math.Clamp((int)(image.Height * Math.Min(1d, (width - Px(32)) / (double)image.Width)) + Px(preview ? 108 : 168), Px(365), Px(746)));
        return new Rectangle(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    Button Command(Panel parent, string title, string face, Action run, bool glyph = false)
    {
        var b = new SurfaceButton
        {
            FlatStyle = FlatStyle.Flat,
            Text = title,
            AccessibleName = title,
            Tag = face,
            Cursor = Cursors.Hand,
            BackColor = PanelColor,
            ForeColor = Ink,
            Font = new Font(glyph ? "Segoe MDL2 Assets" : "Segoe UI Semibold", glyph ? 11 : 9)
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(58, 65, 75);
        b.Click += (_, _) => run();
        tips.SetToolTip(b, title);
        parent.Controls.Add(b);
        return b;
    }

    void BuildToolbar()
    {
        string[] keys = ["V", "A", "R", "O", "H", "B", "N", "T"];
        for (int i = 0; i < keys.Length; i++)
        {
            var n = i;
            var button = Command(top, labels[i] + "  ·  " + keys[i], "", () => SetTool((ToolKind)n), true);
            button.Tag = (ToolKind)n;
            button.Name = "tool" + n;
            tools.Add(button);
        }
        foreach (var c in palette)
        {
            var swatch = new InkChoice(c);
            swatch.Click += (_, _) => SetInk(c);
            tips.SetToolTip(swatch, T("Color", "Colore") + "  " + ColorTranslator.ToHtml(c));
            colors.Add(swatch); top.Controls.Add(swatch);
        }
        var custom = Command(top, T("Custom color", "Colore personalizzato"), "\uE790", () =>
        {
            using var dialog = new ColorDialog { Color = ink, FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK) SetInk(dialog.Color);
        }, true);
        custom.Name = "custom";
        weight = Command(top, T("Stroke width", "Spessore"), "2×", () =>
        {
            stroke = (stroke + 1) % 3;
            SaveStyle();
            if (selected >= 0 && SelectedMark.Tool == ToolKind.Text) ResizeText(SelectedMark);
            else if (selected >= 0 && SelectedMark.CanResize) history.Change(selected, SelectedMark with { Stroke = WidthOfStroke });
            UpdateInfo();
        });
        duplicate = Command(top, T("Duplicate", "Duplica") + " · Ctrl+D", "\uE8C8", Duplicate, true);
        remove = Command(top, T("Delete", "Elimina") + " · Del", "\uE74D", Delete, true);
        background = Command(top, T("Text background", "Sfondo testo"), "Aa", () =>
        {
            plain = !plain;
            if (selected >= 0) history.Change(selected, SelectedMark with { Plain = plain });
            UpdateInfo();
        });
        undo = Command(top, T("Undo", "Annulla") + "  ·  Ctrl+Z", "\uE7A7", Undo, true);
        redo = Command(top, T("Redo", "Ripristina") + "  ·  Ctrl+Y", "\uE7A6", Redo, true);
    }
    void BuildFooter()
    {
        bottom.Controls.Add(detail);
        bottom.Controls.Add(scaleLabel);
        Command(bottom, T("Zoom out", "Riduci") + "  −", "\uE738", () => Zoom(view.Scale / 1.2f, view.Center), true).Name = "minus";
        Command(bottom, T("Zoom in", "Ingrandisci") + "  +", "\uE710", () => Zoom(view.Scale * 1.2f, view.Center), true).Name = "plus";
        Command(bottom, T("Fit image", "Adatta") + "  ·  Ctrl+0", T("Fit", "Adatta"), Fit).Name = "fit";
        scaleLabel.Cursor = Cursors.Hand;
        tips.SetToolTip(scaleLabel, "100%  ·  Ctrl+1");
        scaleLabel.Click += (_, _) => Zoom(1, view.Center);
        cancel = Command(bottom, T("Close", "Chiudi") + "  ·  Esc", viewing ? T("Close", "Chiudi") : T("Discard", "Scarta"), Close);
        accept = Command(bottom, viewing ? T("Annotate a new copy", "Annota una nuova copia") : T("Upload", "Carica") + "  ·  Ctrl+Enter",
            viewing ? T("Edit copy", "Modifica copia") : T("Upload", "Carica"), Finish);
        accept.BackColor = Accent; accept.ForeColor = Color.FromArgb(17, 34, 48);
        accept.FlatAppearance.MouseOverBackColor = Color.LightBlue;
        accept.Name = "confirm";
    }

    void LayoutBars()
    {
        int w = ClientSize.Width;
        rail.Height = D(58); bottom.Height = D(50);
        void Place(Control c, int x, int width, int h = 32) => c.SetBounds(x, D(9), D(width), D(h));
        if (!viewing) LayoutTools();
        Place(bottom.Controls["minus"]!, D(6), 30);
        Place(scaleLabel, D(36), 56);
        Place(bottom.Controls["plus"]!, D(92), 30);
        bottom.Controls["fit"]!.Visible = w >= D(400);
        Place(bottom.Controls["fit"]!, D(125), 62);
        Place(cancel, w - D(207), 84); Place(accept, w - D(118), 108);
        detail.SetBounds(D(204), D(10), Math.Max(0, w - D(420)), D(30));
        detail.Visible = w > D(550);
        tips.SetToolTip(detail, T("Mouse wheel to zoom · Space + drag to pan · Shift to constrain", "Rotella per zoom · Spazio e trascina per spostare · Maiusc per vincolare"));
    }

    void LayoutTools()
    {
        if (undo == null) return;
        var tool = selected >= 0 ? SelectedMark.Tool : kind;
        bool color = tool is not (ToolKind.Cover or ToolKind.Select);
        bool size = tool is ToolKind.Text or ToolKind.Box or ToolKind.Arrow or ToolKind.Oval;
        int available = Math.Max(1, ClientSize.Width * 96 / DeviceDpi - 12);
        int fixedWidth = 84 + (color ? 33 : 0) + (size ? 40 : 0) + (tool == ToolKind.Text ? 33 : 0) + (selected >= 0 ? 64 : 0);
        bool showColors = color && available >= fixedWidth + 8 * 27 + 115;
        if (showColors) fixedWidth += 115;
        int step = Math.Clamp((available - fixedWidth) / 8, 20, 37);
        int width = D(step * 8 + fixedWidth);
        top.SetBounds((ClientSize.Width - width) / 2, D(7), width, D(45));
        if (top.Region == null || top.Tag is not Size old || old != top.Size) { Motion.Round(top, D(10)); top.Tag = top.Size; }
        int x = 6;
        void Slot(Control button, int span, bool show = true)
        {
            button.Visible = show;
            if (!show) return;
            button.SetBounds(D(x), D(6), D(span - 1), D(33)); x += span;
        }
        foreach (var b in tools) Slot(b, step);
        x += 4;
        foreach (var c in colors) Slot(c, 23, showColors);
        Slot(top.Controls["custom"]!, 33, color);
        Slot(weight, 40, size);
        Slot(background, 33, tool == ToolKind.Text);
        background.BackColor = plain ? PanelColor : Active;
        Slot(duplicate, 32, selected >= 0); Slot(remove, 32, selected >= 0);
        x += 4; Slot(undo, 32); Slot(redo, 32);
    }

    void PickStyle(Mark mark)
    {
        ink = mark.Ink; plain = mark.Plain;
        float unit = Math.Max(1.5f, Math.Max(image.Width, image.Height) / 460f);
        stroke = Math.Clamp((int)Math.Round(mark.Stroke * 2 / unit) - 1, 0, 2);
    }
    void SaveStyle()
    {
        var f = Features.Current;
        if ((selected >= 0 ? SelectedMark.Tool : kind) != ToolKind.Highlight) f.InkArgb = ink.ToArgb();
        f.Stroke = stroke;
        f.Save();
    }
    void Duplicate()
    {
        if (selected < 0) return;
        CommitText(); CancelStroke();
        var copy = SelectedMark.Shifted(new(18 / view.Scale, 18 / view.Scale), image.Size);
        if (copy.Tool == ToolKind.Step) copy = copy with { Label = history.NextStep.ToString() };
        selected = history.Items.Count; history.Change(selected, copy); UpdateInfo();
    }
    void Delete()
    {
        if (selected < 0) return;
        CommitText(); CancelStroke(); history.Change(selected, null); selected = -1; UpdateInfo();
    }

    sealed class InkChoice : Button
    {
        readonly Color value;
        public bool Active;
        public InkChoice(Color c)
        {
            value = c; Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat;
            AccessibleName = ColorTranslator.ToHtml(c);
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(PanelColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int edge = Width - 4;
            int y = (Height - edge) / 2;
            using var fill = new SolidBrush(value);
            e.Graphics.FillEllipse(fill, 5, y + 3, edge - 6, edge - 6);
            if (Active || Focused && ShowFocusCues)
            {
                using var ring = new Pen(Active ? value : Muted, Math.Max(1, DeviceDpi / 72f));
                e.Graphics.DrawEllipse(ring, 2, y, edge, edge);
            }
        }
    }

    float WidthOfStroke => Math.Max(1.5f, Math.Max(image.Width, image.Height) / 460f) * new[] { .5f, 1f, 1.5f }[stroke];
    Mark SelectedMark => history.Items[selected];
    void SetInk(Color value)
    {
        ink = value; SaveStyle();
        if (selected >= 0 && SelectedMark.Tool != ToolKind.Cover) history.Change(selected, SelectedMark with { Ink = value });
        UpdateInfo();
    }

    internal void SetTool(ToolKind next)
    {
        CommitText();
        CancelStroke();
        selected = -1;
        if (next == ToolKind.Highlight && kind != next) { previousInk = ink; ink = palette[1]; }
        else if (kind == ToolKind.Highlight && next != kind) ink = previousInk;
        kind = next;
        canvas.Focus();
        UpdateInfo();
    }

    void UpdateCursor() => canvas.Cursor = panning || space || viewing ? Cursors.Hand :
        kind == ToolKind.Select ? Cursors.Arrow : kind == ToolKind.Text ? Cursors.IBeam : Cursors.Cross;
    void UpdateInfo()
    {
        UpdateCursor();
        scaleLabel.Text = $"{view.Scale * 100:0.#}%";
        detail.Text = $"{view.ImageSize.Width} × {view.ImageSize.Height}" + (viewing ? "" : "    ·    " + labels[(int)kind]);
        if (!viewing)
        {
            LayoutTools();
            undo.Enabled = history.CanUndo;
            redo.Enabled = history.CanRedo;
            bool isText = (selected >= 0 ? SelectedMark.Tool : kind) == ToolKind.Text;
            weight.Tag = isText ? new[] { "S", "M", "L" }[stroke] : new[] { "1×", "2×", "3×" }[stroke];
            tips.SetToolTip(weight, isText ? T("Text size", "Dimensione testo") : T("Stroke width", "Spessore")); weight.Invalidate();
            for (int i = 0; i < tools.Count; i++)
            {
                tools[i].BackColor = i == (int)kind ? Active : PanelColor;
                tools[i].ForeColor = i == (int)kind ? Accent : Ink;
            }
            for (int i = 0; i < colors.Count; i++) { colors[i].Active = ink == palette[i] && kind != ToolKind.Cover; colors[i].Invalidate(); }
            top.Controls["custom"]!.ForeColor = ink;
        }
        canvas.Invalidate();
    }

    void Undo() { CommitText(); CancelStroke(); selected = -1; history.Undo(); UpdateInfo(); }
    void Redo() { CommitText(); CancelStroke(); selected = -1; history.Redo(); UpdateInfo(); }
    void Fit() { CommitText(); CancelStroke(); view.Fit(); UpdateInfo(); }
    void Zoom(float scale, PointF anchor)
    {
        if (text != null || origin.HasValue || panning) return;
        view.Zoom(scale, anchor);
        UpdateInfo();
    }
    static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    void Begin(object? sender, MouseEventArgs e)
    {
        if (exporting) return;
        CommitText();
        canvas.Focus();
        if (e.Button == MouseButtons.Middle || e.Button == MouseButtons.Left && (space || viewing))
        {
            panning = true; panOrigin = view.Origin; pointer = e.Location; canvas.Capture = true; UpdateCursor(); return;
        }
        if (e.Button != MouseButtons.Left || viewing) return;
        var point = view.ToImage(e.Location);
        if (point != view.Constrain(point)) return;
        if (kind == ToolKind.Text)
        {
            for (int i = history.Items.Count - 1; i >= 0; i--)
            {
                var label = history.Items[i];
                if (label.Tool != ToolKind.Text || !label.Contains(point, 1 / view.Scale)) continue;
                PickStyle(label); editingText = i; StartText(label.A); text!.Text = label.Label; text.SelectAll(); UpdateInfo(); return;
            }
            StartText(point); return;
        }
        if (kind == ToolKind.Step)
        {
            var radius = WidthOfStroke * 6;
            var mark = new Mark(kind, new(point.X - radius, point.Y - radius), new(point.X + radius, point.Y + radius), ink, WidthOfStroke, history.NextStep.ToString());
            history.Change(history.Items.Count, mark.Shifted(PointF.Empty, image.Size));
            UpdateInfo(); return;
        }
        if (kind == ToolKind.Select)
        {
            endpoint = 0;
            if (selected >= 0 && SelectedMark.CanResize)
            {
                if (Distance(point, SelectedMark.A) * view.Scale < 9) endpoint = 1;
                else if (Distance(point, SelectedMark.B) * view.Scale < 9) endpoint = 2;
            }
            if (endpoint == 0)
            {
                selected = -1;
                for (int i = history.Items.Count - 1; i >= 0; i--)
                    if (history.Items[i].Contains(point, 4 / view.Scale)) { selected = i; break; }
            }
            if (selected >= 0) PickStyle(SelectedMark);
            UpdateInfo();
            if (selected < 0) return;
        }
        origin = point; canvas.Capture = true;
    }
    void MovePointer(object? sender, MouseEventArgs e)
    {
        if (panning)
        {
            view.Move(new(panOrigin.X + e.X - pointer.X, panOrigin.Y + e.Y - pointer.Y));
            canvas.Invalidate(); return;
        }
        if (origin is not PointF first) return;
        var current = view.Constrain(view.ToImage(e.Location));
        float dx = current.X - first.X, dy = current.Y - first.Y;
        if (kind == ToolKind.Select)
        {
            if (selected < 0) return;
            draft = endpoint switch
            {
                1 => SelectedMark with { A = current },
                2 => SelectedMark with { B = current },
                _ => SelectedMark.Shifted(new(dx, dy), image.Size)
            };
        }
        else
        {
            if (ModifierKeys.HasFlag(Keys.Shift))
            {
                if (kind == ToolKind.Arrow)
                {
                    var angle = MathF.Round(MathF.Atan2(dy, dx) / (MathF.PI / 4)) * MathF.PI / 4;
                    var length = Distance(first, current);
                    current = view.Constrain(new(first.X + length * MathF.Cos(angle), first.Y + length * MathF.Sin(angle)));
                }
                else
                {
                    float side = Math.Min(Math.Abs(dx), Math.Abs(dy));
                    current = new(first.X + Math.Sign(dx) * side, first.Y + Math.Sign(dy) * side);
                }
            }
            draft = new Mark(kind, first, current, ink, WidthOfStroke);
        }
        canvas.Invalidate();
    }
    void End(object? sender, MouseEventArgs e)
    {
        if (panning) { CancelStroke(); return; }
        if (!origin.HasValue || e.Button != MouseButtons.Left) return;
        MovePointer(sender, e);
        if (draft is { Valid: true }) history.Change(selected >= 0 ? selected : history.Items.Count, draft);
        CancelStroke();
        UpdateInfo();
    }

    void CancelStroke()
    {
        draft = null; origin = null; panning = false; endpoint = 0;
        if (canvas.Capture) canvas.Capture = false;
        UpdateCursor(); canvas.Invalidate();
    }

    void StartText(PointF point)
    {
        textAt = point; textCancelled = false;
        var at = view.ToScreen(point);
        int width = Math.Min(canvas.Width, D(270));
        text = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 11),
            PlaceholderText = T("Type a label · Enter", "Scrivi · Invio"),
            Width = width,
            MaxLength = 100,
            Left = Math.Clamp((int)at.X, 0, canvas.Width - width),
            Top = Math.Clamp((int)at.Y, 0, Math.Max(0, canvas.Height - D(38)))
        };
        canvas.Controls.Add(text);
        text.BringToFront(); text.Focus();
    }
    void CommitText()
    {
        if (text == null) return;
        var input = text;
        text = null;
        var value = input.Text.Trim();
        input.Dispose();
        var index = editingText; editingText = -1;
        if (value.Length == 0 || textCancelled) return;
        history.Change(index >= 0 ? index : history.Items.Count, TextMark(value, textAt));
        UpdateInfo();
    }
    void ResizeText(Mark existing) => history.Change(selected, TextMark(existing.Label, existing.A));
    Mark TextMark(string value, PointF textAt)
    {
        float height = Math.Min(image.Height, Math.Max(10 * (stroke + 1), WidthOfStroke * 10));
        using var font = new Font("Segoe UI", height * .60f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var g = canvas.CreateGraphics();
        float width = g.MeasureString(value, font, 99999, StringFormat.GenericTypographic).Width + height * .65f;
        if (width > image.Width) { height *= image.Width / width; width = image.Width; }
        var m = new Mark(ToolKind.Text, textAt, new(textAt.X + width, textAt.Y + height), ink, WidthOfStroke, value, plain);
        return m.Shifted(PointF.Empty, image.Size);
    }

    void PaintCanvas(Graphics g)
    {
        var state = g.Save();
        g.TranslateTransform(view.Origin.X, view.Origin.Y);
        g.ScaleTransform(view.Scale, view.Scale);
        g.InterpolationMode = view.Scale > 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        var r = new Rectangle(Point.Empty, view.ImageSize);
        g.SetClip(r);
        lock (image)
        {
            int edge = Math.Max(r.Width, r.Height);
            if (edge > 2600 && view.Scale == view.FitScale && view.Scale < 0.7f && edge * view.Scale <= 2560)
            {
                int target = Math.Max(1, (int)Math.Round(edge * view.Scale));
                if (reduced == null || !resizing && Math.Max(reduced.Width, reduced.Height) != target)
                {
                    reduced?.Dispose();
                    reduced = null;
                    reduced = Pictures.Scale(image, target);
                }
                if (resizing) g.DrawImage(reduced, r, 0, 0, reduced.Width, reduced.Height, GraphicsUnit.Pixel);
                else
                {
                    var projection = g.Save();
                    g.ResetTransform();
                    g.ResetClip();
                    g.DrawImageUnscaled(reduced, Point.Round(view.Origin));
                    g.Restore(projection);
                }
            }
            else
            {
                var min = view.Constrain(view.ToImage(PointF.Empty));
                var max = view.Constrain(view.ToImage(new(view.Frame.Width, view.Frame.Height)));
                var visible = Rectangle.FromLTRB((int)min.X, (int)min.Y, (int)Math.Ceiling(max.X), (int)Math.Ceiling(max.Y));
                if (visible.Width > 0 && visible.Height > 0) g.DrawImage(image, visible, visible, GraphicsUnit.Pixel);
            }
        }
        g.PixelOffsetMode = PixelOffsetMode.Default;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < history.Items.Count; i++)
            if (i != selected || draft == null) history.Items[i].Paint(g);
        draft?.Paint(g);
        g.Restore(state);
        if (selected >= 0)
        {
            var m = draft ?? SelectedMark;
            var a = view.ToScreen(m.A); var b = view.ToScreen(m.B);
            using var border = new Pen(Accent, 1) { DashStyle = DashStyle.Dash };
            var box = m.Box;
            var corner = view.ToScreen(box.Location);
            g.DrawRectangle(border, corner.X - 3, corner.Y - 3, box.Width * view.Scale + 6, box.Height * view.Scale + 6);
            if (m.CanResize) foreach (var p in new[] { a, b })
            {
                g.FillEllipse(Brushes.White, p.X - 5, p.Y - 5, 10, 10);
                g.DrawEllipse(Pens.DodgerBlue, p.X - 5, p.Y - 5, 10, 10);
            }
        }
    }

    internal static byte[] Flatten(Bitmap input, IEnumerable<Mark> marks)
    {
        // Clone before encoding so the UI can safely repaint while the worker exports.
        Bitmap Snapshot()
        {
            lock (input) return input.Clone(new Rectangle(Point.Empty, input.Size), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }
        using var result = Snapshot();
        using (var g = Graphics.FromImage(result))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var m in marks) m.Paint(g);
        }
        return Pictures.Encode(result);
    }

    async void Finish()
    {
        if (exporting) return;
        if (viewing) { EditCopy = true; DialogResult = DialogResult.OK; return; }
        CommitText();
        CancelStroke();
        exporting = true;
        top.Enabled = bottom.Enabled = canvas.Enabled = false;
        UseWaitCursor = true;
        try
        {
            var snapshot = history.Items.ToArray();
            Result = await Task.Run(() => Flatten(image, snapshot));
            if (Result.Length > Pictures.Limit) throw new InvalidDataException(T("Image exceeds 48 MB", "Immagine oltre 48 MB"));
            exporting = false;
            DialogResult = DialogResult.OK;
        }
        catch (Exception e)
        {
            exporting = false;
            top.Enabled = bottom.Enabled = canvas.Enabled = true;
            UseWaitCursor = false;
            MessageBox.Show(this, e.Message);
        }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (exporting) return true;
        if (text != null)
        {
            if (key == (Keys.Control | Keys.Enter)) { Finish(); return true; }
            if (key is Keys.Escape or Keys.Enter)
            {
                textCancelled = key == Keys.Escape; CommitText(); canvas.Focus(); return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }
        switch (key)
        {
            case Keys.Escape:
                if (origin != null || panning) CancelStroke();
                else if (selected >= 0) { selected = -1; UpdateInfo(); }
                else Close();
                return true;
            case Keys.Control | Keys.D0: Fit(); return true;
            case Keys.Control | Keys.D1: Zoom(1, view.Center); return true;
            case Keys.Add: case Keys.Oemplus: case Keys.Control | Keys.Oemplus: Zoom(view.Scale * 1.2f, view.Center); return true;
            case Keys.Subtract: case Keys.OemMinus: case Keys.Control | Keys.OemMinus: Zoom(view.Scale / 1.2f, view.Center); return true;
            case Keys.Space: space = true; UpdateCursor(); return true;
        }
        if (viewing) return base.ProcessCmdKey(ref msg, key);
        switch (key)
        {
            case Keys.Control | Keys.Enter: Finish(); return true;
            case Keys.Control | Keys.Z: Undo(); return true;
            case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: Redo(); return true;
            case Keys.Control | Keys.D: Duplicate(); return true;
            case Keys.Delete when selected >= 0: Delete(); return true;
            case Keys.V: SetTool(ToolKind.Select); return true;
            case Keys.A: SetTool(ToolKind.Arrow); return true;
            case Keys.R: SetTool(ToolKind.Box); return true;
            case Keys.O: SetTool(ToolKind.Oval); return true;
            case Keys.H: SetTool(ToolKind.Highlight); return true;
            case Keys.B: SetTool(ToolKind.Cover); return true;
            case Keys.N: SetTool(ToolKind.Step); return true;
            case Keys.T: SetTool(ToolKind.Text); return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { tips.Dispose(); reduced?.Dispose(); image.Dispose(); }
        base.Dispose(disposing);
    }
}
