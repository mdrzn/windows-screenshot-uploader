using System.Runtime.InteropServices;
using static ScreenshotUploader.TrayApp;

namespace ScreenshotUploader;

sealed class SurfaceButton : Button
{
    bool hover;
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.Black);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int radius = Math.Max(4, DeviceDpi / 14);
        var bounds = new Rectangle(1, 1, Width - 2, Height - 2);
        using var shape = new System.Drawing.Drawing2D.GraphicsPath();
        shape.AddRoundedRectangle(bounds, new Size(radius, radius));
        var color = Enabled && hover ? FlatAppearance.MouseOverBackColor : BackColor;
        if (color == Parent?.BackColor) color = Color.FromArgb(48, 55, 67);
        using var fill = new SolidBrush(color);
        g.FillPath(fill, shape);
        if (FlatAppearance.BorderSize > 0 || Focused && ShowFocusCues)
        {
            using var border = new Pen(Focused ? Color.White : FlatAppearance.BorderColor, 1);
            g.DrawPath(border, shape);
        }
        TextRenderer.DrawText(g, Text, Font, bounds, Enabled ? ForeColor : Color.FromArgb(145, 154, 170),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

class Flyout : Form
{
    protected static readonly Color Ink = Color.FromArgb(240, 244, 251), Muted = Color.FromArgb(166, 181, 201),
        Card = Color.FromArgb(38, 42, 51), Blue = Color.FromArgb(142, 207, 255), Dark = Color.FromArgb(23, 26, 33);
    protected Flyout(int width, int height)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = Dark;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(D(width), D(height));
        DoubleBuffered = true;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Paint += (_, e) => e.Graphics.DrawRectangle(Pens.DimGray, 0, 0, Width - 1, Height - 1);
        HandleCreated += (_, _) =>
        {
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                int value = 2;
                DwmSetWindowAttribute(Handle, 33, ref value, 4);
            }
        };
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    protected int D(int n) => (int)Math.Round(n * DeviceDpi / 96d);
    protected C Add<C>(C c, int x, int y, int w, int h, Control? parent = null) where C : Control
    {
        c.SetBounds(D(x), D(y), D(w), D(h));
        (parent ?? this).Controls.Add(c);
        return c;
    }
    protected Label LabelAt(string text, int x, int y, int w, int h, Color color, float size = 10, bool bold = false, Control? parent = null) =>
        Add(new Label
        {
            Text = text,
            UseMnemonic = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = color,
            Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size)
        }, x, y, w, h, parent);
    protected Button Btn(string text, int x, int y, int w, Action action, bool primary = false, Control? parent = null, int height = 34)
    {
        var b = Add(new SurfaceButton
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            UseMnemonic = false,
            Cursor = Cursors.Hand,
            BackColor = primary ? Blue : Card,
            ForeColor = primary ? Dark : Ink,
            Font = new Font("Segoe UI Semibold", 9.5f)
        }, x, y, w, height, parent);
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = primary ? Color.LightBlue : Color.FromArgb(56, 67, 84);
        b.Click += (_, _) => action();
        return b;
    }
    protected static void Clear(Control c)
    {
        while (c.Controls.Count > 0) c.Controls[0].Dispose();
    }
}

sealed class Toast : Flyout
{
    readonly System.Windows.Forms.Timer timer = new();
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } }
    public Toast(string title, string body, bool error, Action? click) : base(342, error ? 112 : 78)
    {
        timer.Interval = error ? 8500 : 2800;
        timer.Tick += (_, _) => Close();
        FormClosed += (_, _) => timer.Dispose();
        Shown += (_, _) => timer.Start();
        var accent = error ? Color.Salmon : Color.FromArgb(112, 229, 178);
        LabelAt(error ? "!" : "✓", 16, 10, 30, 31, accent, 16, true);
        LabelAt(title, 49, 9, 277, 28, Ink, 11, true);
        LabelAt(body, 49, 36, 279, error ? 66 : 30, Muted, 9.5f);
        foreach (Control c in Controls) c.Click += (_, _) => { Close(); click?.Invoke(); };
    }
}

sealed class Dashboard : Flyout
{
    readonly TrayApp app;
    readonly Features f = Features.Current;
    readonly HashSet<string> selected = [];
    int page;
    Panel body = null!;
    bool pinned;
    public Dashboard(TrayApp app) : base(446, 566)
    {
        this.app = app;
        Text = "Screenshot Uploader";
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) { Hide(); app.Import(files); } };
        Deactivate += (_, _) => { if (!pinned && !IsDisposed && Visible && Control.MouseButtons == MouseButtons.None) Hide(); };
    }
    public void RefreshRows()
    {
        if (IsDisposed) return;
        SuspendLayout();
        Clear(this);
        LabelAt("Screenshot Uploader", 18, 11, 245, 32, Ink, 14, true);
        LabelAt("●  " + app.ActiveLabel, 19, 42, 280, 22, Icons.ColorOf(app.State), 9, true);
        Btn(pinned ? T("Unpin", "Sblocca") : T("Pin", "Fissa"), 302, 16, 76, () => { pinned = !pinned; RefreshRows(); }, pinned);
        Btn("×", 385, 16, 42, Close);
        string[] tabs = [T("History", "Cronologia"), T("Statistics", "Statistiche"), T("Options", "Opzioni")];
        for (int i = 0; i < 3; i++)
        {
            int tab = i;
            Btn(tabs[i], 18 + i * 139, 76, 132, () => { page = tab; RefreshRows(); }, page == i);
        }
        body = Add(new Panel(), 18, 123, 410, 424);
        if (page == 0) History(); else if (page == 1) Stats(); else Options();
        ResumeLayout(true);
    }
    void History()
    {
        Btn(app.BatchLabel, 0, 0, 128, () => { app.ToggleBatch(); Hide(); }, app.Collecting, body);
        Btn(app.Annotating ? T("Cancel edit", "Disattiva") : app.Paused && Clip.HasImage ? T("Edit clipboard", "Annota appunti") : T("Annotate next", "Annota prossimo"), 134, 0, 153, () => { Hide(); app.ToggleEdit(); }, app.Annotating, body);
        Btn(app.Paused ? L("Resume") : L("Pause"), 293, 0, 117, () => { app.Run("toggle"); Hide(); }, false, body);
        if (app.Paused)
            Btn(T("Upload clipboard", "Invia appunti"), 0, 43, 165, () => { Hide(); app.Run("upload"); }, true, body, 40);
        var drop = Btn(app.Paused ? T("Drop or choose files", "Trascina o scegli file") : T("Drop images here or choose files", "Trascina qui le immagini o scegli file"), app.Paused ? 172 : 0, 43, app.Paused ? 238 : 410, () =>
        {
            Hide();
            using var dialog = new OpenFileDialog { Multiselect = true, Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp" };
            if (dialog.ShowDialog() == DialogResult.OK) app.Import(dialog.FileNames);
        }, false, body, 40);
        drop.ForeColor = Blue;
        drop.FlatAppearance.BorderSize = 1; drop.FlatAppearance.BorderColor = Color.FromArgb(64, 92, 120);
        var rows = Add(new Panel { AutoScroll = true }, 0, 94, 410, 280, body);
        selected.RemoveWhere(path => Store.History.All(x => x.Remote != path));
        int y = 0;
        foreach (var item in Store.History)
        {
            var row = Add(new Panel { BackColor = Card }, 0, y, 388, 82, rows);
            var chk = Add(new CheckBox { Checked = selected.Contains(item.Remote), AccessibleName = item.Remote }, 9, 25, 20, 32, row);
            chk.CheckedChanged += (_, _) => { if (chk.Checked) selected.Add(item.Remote); else selected.Remove(item.Remote); };
            var pic = Add(new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Dark }, 34, 9, 92, 64, row);
            var original = Pictures.FileFor(item.Remote);
            try
            {
                var preview = Pictures.FileFor(item.Remote, true);
                if (!Store.Demo && File.Exists(preview))
                {
                    pic.Image = Pictures.Decode(File.ReadAllBytes(preview));
                    pic.Disposed += (_, _) => pic.Image?.Dispose();
                }
                else
                {
                    pic.Paint += (_, e) => TextRenderer.DrawText(e.Graphics, "PNG", Font, pic.ClientRectangle, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            catch (Exception e) { Log.Warn(e.Message); }
            LabelAt($"{item.Date:dd/MM  HH:mm}    ·    {item.Server}", 137, 4, 243, 29, Ink, 9.5f, true, row);
            Btn(T("Path", "Percorso"), 137, 38, 104, () => CopyPaths([item]), false, row);
            var image = Btn(T("Image", "Immagine"), 248, 38, 130, () =>
            {
                try { if (app.Copy("", File.ReadAllBytes(original))) Hide(); }
                catch (Exception e) { app.Notify(L("Error"), e.Message, true); }
            }, false, row);
            image.Enabled = !Store.Demo && File.Exists(original);
            pic.Cursor = Cursors.Hand;
            pic.Click += (_, _) =>
            {
                if (!image.Enabled) return;
                try
                {
                    using var b = Pictures.Decode(File.ReadAllBytes(original));
                    using var viewer = new Form
                    {
                        Text = item.Remote,
                        StartPosition = FormStartPosition.CenterScreen,
                        BackColor = Dark,
                        Size = new Size(Math.Min(1200, b.Width + 36), Math.Min(800, b.Height + 62)),
                        TopMost = true
                    };
                    viewer.Controls.Add(new PictureBox { Dock = DockStyle.Fill, Image = b, SizeMode = PictureBoxSizeMode.Zoom });
                    viewer.ShowDialog(this);
                }
                catch (Exception e) { app.Notify(L("Error"), e.Message, true); }
            };
            y += 89;
        }
        if (y == 0) LabelAt(T("No uploads yet", "Nessun caricamento"), 10, 80, 360, 40, Muted, 11, false, rows);
        Btn(T("Copy selection", "Copia selezione"), 0, 389, 162, () => CopyPaths(Store.History.Where(x => selected.Contains(x.Remote))), true, body);
        LabelAt(T("Latest", "Ultimi"), 180, 389, 57, 34, Muted, 9, false, body);
        for (int i = 0; i < 3; i++)
        {
            int count = new[] { 2, 3, 5 }[i];
            Btn(count.ToString(), 240 + i * 58, 389, 54, () => CopyPaths(Store.History.Take(count)), false, body).Enabled = Store.History.Count >= count;
        }
    }
    void CopyPaths(IEnumerable<Upload> items)
    {
        var text = string.Join("\r\n", items.Reverse().Select(x => x.Remote));
        if (text.Length == 0) { app.Notify(L("Error"), T("Select images first", "Seleziona le immagini"), true); return; }
        if (app.Copy(text)) { selected.Clear(); Hide(); }
    }
    void Stats()
    {
        var max = Math.Max(1, f.Trend.Where(d => d.Date >= DateTime.Today.AddDays(-13)).Select(d => d.Count).DefaultIfEmpty().Max());
        LabelAt(T("Last 14 days", "Ultimi 14 giorni"), 0, 0, 400, 32, Ink, 12, true, body);
        for (int i = 0; i < 14; i++)
        {
            var date = DateTime.Today.AddDays(i - 13);
            var count = f.Trend.Find(d => d.Date == date)?.Count ?? 0;
            int h = Math.Max(2, 106 * count / max);
            Add(new Panel { BackColor = count > 0 ? Blue : Card }, i * 29 + 4, 170 - h, 20, h, body);
            LabelAt(count.ToString(), i * 29 + 5, 147 - h, 28, 21, Ink, 8, true, body);
            LabelAt(date.ToString("dd"), i * 29 + 5, 174, 28, 22, Muted, 8, false, body);
        }
        var stats = new[]{(T("Uploads","Caricamenti"),$"{f.Count:N0}"),(T("Transferred","Trasferiti"),Features.Size(f.Bytes)),
            (T("Avg. transfer","Tempo medio"),$"{f.Millis/Math.Max(1,f.Count)} ms"),(T("Saved","Risparmiati"),Features.Size(f.Saved)),
            (T("Failures","Errori"),f.Errors.ToString()),(T("Today","Oggi"),(f.Trend.Find(d=>d.Date==DateTime.Today)?.Count??0).ToString())};
        for (int i = 0; i < stats.Length; i++)
        {
            int x = i % 2 * 207, y = 208 + i / 2 * 72;
            var tile = Add(new Panel { BackColor = Card }, x, y, 201, 66, body);
            LabelAt(stats[i].Item1, 12, 4, 179, 22, Muted, 9, false, tile);
            LabelAt(stats[i].Item2, 12, 25, 182, 34, Ink, 14, true, tile);
        }
    }
    void Options()
    {
        void Toggle(string name, int y, bool value, Action<bool> apply)
        {
            var c = Add(new CheckBox { Text = name, Checked = value }, 3, y, 404, 28, body);
            c.CheckedChanged += (_, _) => { apply(c.Checked); f.Save(); };
        }
        Toggle(T("Copy both path and image", "Copia sia percorso sia immagine"), 0, f.Dual, v => f.Dual = v);
        Toggle(T("Keep SSH open for 3 minutes", "Mantieni SSH aperto per 3 minuti"), 30, f.Warm, v => f.Warm = v);
        Toggle(T("Local history cache · 100 MB", "Cache immagini locale · 100 MB"), 60, f.Cache, v => { f.Cache = v; Pictures.Prune(); });
        Toggle(T("Check GitHub daily", "Controlla GitHub ogni giorno"), 90, f.Updates, v => f.Updates = v);
        LabelAt(T("Upload quality", "Qualità di invio"), 0, 129, 160, 32, Muted, 10, false, body);
        var modes = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 162, 130, 248, 32, body);
        modes.Items.AddRange([T("Original", "Originale"), T("Smart · lossless", "Smart · senza perdita"), "AI · max 2560 px"]);
        modes.SelectedIndex = f.Mode;
        modes.SelectedIndexChanged += (_, _) => { f.Mode = modes.SelectedIndex; f.Save(); };
        LabelAt(T("Auto cleanup", "Pulizia remota"), 0, 169, 160, 32, Muted, 10, false, body);
        var days = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 162, 170, 248, 32, body);
        days.Items.AddRange([T("Off", "Disattivata"), T("24 hours", "24 ore"), T("7 days", "7 giorni"), T("30 days", "30 giorni")]);
        int[] values = [0, 1, 7, 30];
        days.SelectedIndex = Store.ActiveServer is Server active && f.CleanupTarget == Features.Key(active) ? Array.IndexOf(values, f.Days) : 0;
        var previous = days.SelectedIndex;
        days.SelectionChangeCommitted += (_, _) =>
        {
            int d = values[days.SelectedIndex];
            if (d > 0)
            {
                if (Store.ActiveServer is not Server server) { days.SelectedIndex = previous; return; }
                var due = f.Due(server, d).ToArray();
                var msg = T($"Enable automatic removal after {d} days for the active server? Only verified uploads. Candidates now on {server.Name}: {due.Length}",
                    $"Attivare la rimozione automatica dopo {d} giorni sul server attivo? Solo upload verificati. Candidati ora su {server.Name} · {due.Length}");
                if (MessageBox.Show(this, msg + "\n\n" + string.Join("\n", due.Take(6).Select(r => r.Remote)) + (due.Length > 6 ? "\n…" : ""), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    days.SelectedIndex = previous; return;
                }
            }
            previous = days.SelectedIndex;
            f.CleanupTarget = d > 0 ? Features.Key(Store.ActiveServer!) : null;
            f.Days = d; f.Save(); app.Clean();
        };
        Btn(T("Servers & shortcuts", "Server e scorciatoie"), 0, 215, 200, () => { Hide(); app.ShowSettings(); }, true, body);
        Btn(T("Clipboard upload", "Invia appunti"), 210, 215, 200, () => { Hide(); app.Run("upload"); }, false, body);
        Btn(T("Explorer · Send to", "Esplora file · Invia a"), 0, 258, 200, () => SendTo.Toggle(this), false, body);
        Btn(app.Available ?? T("Check updates", "Controlla aggiornamenti"), 210, 258, 200, () => { if (app.Available != null) app.Releases(); else app.CheckUpdates(true); }, false, body);
        Btn(L("Open log"), 0, 301, 200, () => { Hide(); app.OpenLog(); }, false, body);
        Btn(L("Quit"), 210, 301, 200, () => app.Run("quit"), false, body);
        if (app.Available != null) Btn(T("Open release", "Apri release") + " " + app.Available, 0, 343, 410, app.Releases, true, body);
        LabelAt("Screenshot Uploader  ·  " + TrayApp.Version, 0, 376, 400, 32, Muted, 9, false, body);
    }
}
