using System.Drawing.Drawing2D;
using static ScreenshotUploader.TrayApp;

namespace ScreenshotUploader;

sealed class Editor : Form
{
    readonly Bitmap image;
    readonly PictureBox canvas = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 23, 29), Cursor = Cursors.Cross };
    readonly List<(int tool, Point a, Point b, Color color)> marks = [];
    Point? start;
    Point end;
    Color ink = Color.Tomato;
    int tool;
    public byte[]? Result { get; private set; }
    public Editor(byte[] png)
    {
        image = Pictures.Decode(png);
        Text = T("Annotate before upload", "Annota prima di caricare");
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1180, 800);
        WindowState = FormWindowState.Maximized;
        KeyPreview = true;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        Controls.Add(canvas); Controls.Add(bar);
        Button ActionButton(string text, Action action)
        {
            var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6), FlatStyle = FlatStyle.Flat };
            b.Click += (_, _) => action(); bar.Controls.Add(b); return b;
        }
        var buttons = new List<Button>();
        void SelectTool(int n)
        {
            tool = n;
            for (int i = 0; i < buttons.Count; i++) buttons[i].BackColor = i == n ? Color.SteelBlue : SystemColors.Control;
        }
        string[] labels = [T("Arrow", "Freccia"), T("Box", "Rettangolo"), T("Highlight", "Evidenzia"), T("Blackout", "Oscura")];
        for (int i = 0; i < labels.Length; i++) { int n = i; buttons.Add(ActionButton(labels[i], () => SelectTool(n))); }
        SelectTool(0);
        ActionButton(T("Color", "Colore"), () =>
        {
            using var dialog = new ColorDialog { Color = ink };
            if (dialog.ShowDialog(this) == DialogResult.OK) ink = dialog.Color;
        });
        void Undo() { if (marks.Count > 0) marks.RemoveAt(marks.Count - 1); canvas.Invalidate(); }
        ActionButton(T("Undo", "Annulla tratto"), Undo);
        ActionButton(T("Discard", "Scarta"), Close);
        ActionButton(T("Upload", "Carica"), () =>
        {
            try
            {
                using var output = new Bitmap(image);
                using (var g = Graphics.FromImage(output)) Render(g);
                Result = Pictures.Encode(output);
                DialogResult = DialogResult.OK;
            }
            catch (Exception e) { MessageBox.Show(this, e.Message); }
        }).BackColor = Color.SteelBlue;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); if (e.Control && e.KeyCode == Keys.Z) Undo(); };
        canvas.Resize += (_, _) => canvas.Invalidate();
        canvas.Paint += (_, e) =>
        {
            var (zoom, x, y) = View();
            e.Graphics.TranslateTransform(x, y); e.Graphics.ScaleTransform(zoom, zoom);
            e.Graphics.DrawImage(image, 0, 0, image.Width, image.Height);
            Render(e.Graphics);
        };
        canvas.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { start = end = Map(e.Location); canvas.Capture = true; } };
        canvas.MouseMove += (_, e) => { if (start != null) { end = Map(e.Location); canvas.Invalidate(); } };
        canvas.MouseUp += (_, e) =>
        {
            if (start is Point p && e.Button == MouseButtons.Left)
            {
                end = Map(e.Location);
                if (p != end) marks.Add((tool, p, end, ink));
                start = null; canvas.Capture = false; canvas.Invalidate();
            }
        };
        FormClosed += (_, _) => image.Dispose();
    }
    (float zoom, float x, float y) View()
    {
        float z = Math.Max(0.001f, Math.Min((float)canvas.Width / image.Width, (float)canvas.Height / image.Height));
        return (z, (canvas.Width - image.Width * z) / 2, (canvas.Height - image.Height * z) / 2);
    }
    Point Map(Point p)
    {
        var (z, x, y) = View();
        return new Point(Math.Clamp((int)((p.X - x) / z), 0, image.Width), Math.Clamp((int)((p.Y - y) / z), 0, image.Height));
    }
    void Render(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        void Draw(int kind, Point a, Point b, Color c)
        {
            if (a == b) return;
            var rect = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            using var pen = new Pen(c, Math.Max(2, Math.Max(image.Width, image.Height) / 400f));
            switch (kind)
            {
                case 0:
                    using (var arrow = new AdjustableArrowCap(4, 5)) { pen.CustomEndCap = arrow; g.DrawLine(pen, a, b); }
                    break;
                case 1: g.DrawRectangle(pen, rect); break;
                case 2: using (var brush = new SolidBrush(Color.FromArgb(95, Color.Gold))) g.FillRectangle(brush, rect); break;
                case 3: g.FillRectangle(Brushes.Black, rect); break;
            }
        }
        foreach (var m in marks) Draw(m.tool, m.a, m.b, m.color);
        if (start is Point p) Draw(tool, p, end, ink);
    }
}
