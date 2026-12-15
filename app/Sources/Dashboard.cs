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

        using var fill = new SolidBrush(color);
        g.FillPath(fill, shape);
        if (FlatAppearance.BorderSize > 0 || Focused && ShowFocusCues)
        {
            using var border = new Pen(Focused ? Color.White : FlatAppearance.BorderColor, 1);
            g.DrawPath(border, shape);
        }
        TextRenderer.DrawText(g, Tag as string ?? Text, Font, bounds, Enabled ? ForeColor : Color.FromArgb(145, 154, 170),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

class Flyout : Form
{
    protected static readonly Color Ink = Color.FromArgb(239, 239, 241), Muted = Color.FromArgb(155, 157, 162),
        Card = Color.FromArgb(41, 43, 48), Blue = Color.FromArgb(125, 202, 255), Dark = Color.FromArgb(28, 29, 33);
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
            Font = new Font("Segoe UI Semibold", 9f)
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
        LabelAt(body, 49, 36, 279, error ? 66 : 30, Muted, 9f);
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
    public Dashboard(TrayApp app) : base(338, 376)
    {
        this.app = app;
        Text = "Screenshot Uploader";
        Disposed += (_, _) => tips.Dispose();
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) { Hide(); app.Import(files); } };
        Deactivate += (_, _) => { if (!pinned && !IsDisposed && Visible && Control.MouseButtons == MouseButtons.None) Hide(); };
    }
    readonly ToolTip tips = new();
    int offset;
    bool selecting;
    static readonly Color Accent = Color.FromArgb(36, 61, 81);
    Button Tool(string glyph, string name, int x, int y, int width, Action run, bool active = false, Control? parent = null)
    {
        var b = Btn(name, x, y, width, run, false, parent, 30);
        b.Tag = glyph;
        b.AccessibleName = name;
        tips.SetToolTip(b, name);
        b.Font = new Font("Segoe MDL2 Assets", 11);
        b.BackColor = active ? Accent : (parent?.BackColor ?? Dark);
        b.ForeColor = active ? Blue : Muted;
        return b;
    }
    void ChangePage(int tab)
    {
        page = tab;
        RefreshRows();
        if (Visible && !Store.Demo) app.Place(this);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        switch (key)
        {
            case Keys.Control | Keys.D1: ChangePage(0); return true;
            case Keys.Control | Keys.D2: ChangePage(1); return true;
            case Keys.Control | Keys.D3: ChangePage(2); return true;
            case Keys.Control | Keys.S: ChangePage(3); return true;
            case Keys.Control | Keys.P: app.TogglePause(); return true;
            case Keys.Control | Keys.L: Hide(); app.OpenLog(); return true;
            case Keys.Control | Keys.V: Hide(); app.Run("upload"); return true;
            case Keys.Control | Keys.G: app.ToggleBatch(); Hide(); return true;
            case Keys.Control | Keys.E: Hide(); app.ToggleEdit(); return true;
            case Keys.PageDown when page == 0 && offset + 4 < Store.History.Count: offset += 4; RefreshRows(); return true;
            case Keys.PageUp when page == 0 && offset > 0: offset -= 4; RefreshRows(); return true;
            case Keys.Enter when page == 0 && selecting && selected.Count > 0:
                CopyPaths(Store.History.Where(x => selected.Contains(x.Remote))); return true;
        }
        if (page == 0 && (int)key >= (int)Keys.D1 && (int)key <= (int)Keys.D4)
        {
            int index = offset + (int)key - (int)Keys.D1;
            if (index < Store.History.Count) CopyPaths([Store.History[index]]);
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    public void RefreshRows()
    {
        if (IsDisposed) return;
        SuspendLayout();
        tips.RemoveAll();
        Clear(this);
        int height = page switch { 0 => 376, 3 => Math.Clamp(125 + Store.Servers.Count * 58, 210, 454), _ => 480 };
        ClientSize = new Size(D(338), D(height));
        string[] tabs = [T("History", "Cronologia"), T("Statistics", "Statistiche"), T("Options", "Opzioni"), L("Server")];
        string[] icons = ["\uE81C", "\uE9D2", "\uE713"];
        var title = LabelAt(page == 0 ? "Screenshots" : tabs[page], 15, 7, 143, 32, Ink, 12, true);
        tips.SetToolTip(title, "Screenshot Uploader " + TrayApp.Version);
        for (int i = 0; i < 3; i++)
        {
            int tab = i;
            var button = Tool(icons[i], tabs[i], 164 + i * 33, 8, 31, () => ChangePage(tab), page == i);
            tips.SetToolTip(button, tabs[i] + "  Ctrl+" + (i + 1));
        }
        Tool(pinned ? "\uE77A" : "\uE718", pinned ? T("Unpin", "Sblocca") : T("Pin", "Fissa"), 266, 8, 29, () => { pinned = !pinned; RefreshRows(); }, pinned);
        Tool("\uE8BB", T("Close", "Chiudi"), 297, 8, 29, Close);
        var target = Btn(app.ActiveLabel + "   ⌄", 12, 40, 142, () => ChangePage(page == 3 ? 0 : 3), false, null, 26);
        target.BackColor = page == 3 ? Accent : Card;
        target.ForeColor = Blue;
        tips.SetToolTip(target, (app.Destination ?? L("Add a server in Settings")) + "  ·  Ctrl+S");
        var state = app.State switch
        {
            State.Error => L("Error"),
            State.Uploading => L("Uploading…"),
            State.Paused => T("Paused", "In pausa"),
            _ => L("Active")
        };
        var status = LabelAt("●  " + state, 164, 39, 88, 28, app.State == State.Paused ? Color.FromArgb(239, 193, 111) : Icons.ColorOf(app.State), 8.6f, true);
        tips.SetToolTip(status, app.StatusDetail);
        if (app.State == State.Error) { status.Cursor = Cursors.Hand; status.Click += (_, _) => { Hide(); app.OpenLog(); }; }
        var toggle = Btn(app.Paused ? L("Resume") : L("Pause"), 251, 40, 75, app.TogglePause, false, null, 26);
        tips.SetToolTip(toggle, app.StatusDetail + "  ·  Ctrl+P");
        body = Add(new Panel { BackColor = Dark }, 14, 74, 310, height - 80);
        if (page == 0) History(); else if (page == 1) Stats(); else if (page == 2) Options(); else Servers();
        ResumeLayout(true);
    }

    void Servers()
    {
        var list = Add(new Panel { Name = "ServerList", AutoScroll = true }, 0, 0, 310, (int)(body.Height * 96d / DeviceDpi) - 43, body);
        int y = 0;
        foreach (var s in Store.Servers)
        {
            bool current = s.Key == Store.ActiveServer?.Key;
            var row = Add(new Panel { BackColor = current ? Accent : Card, Cursor = Cursors.Hand }, 0, y, 289, 53, list);
            var name = LabelAt((current ? "✓  " : "") + s.Name, 11, 3, 262, 23, current ? Blue : Ink, 10, true, row);
            var detail = LabelAt(s.Display, 11, 25, 262, 22, Muted, 8.5f, false, row);
            foreach (Control c in new Control[] { row, name, detail })
            {
                tips.SetToolTip(c, s.Display);
                c.Click += (_, _) =>
                {
                    if (app.Collecting) { app.Notify(T("Collection active", "Raccolta attiva"), T("Finish before switching", "Concludi prima di cambiare server"), false); return; }
                    if (!current) app.SwitchServer(s.Key);
                    ChangePage(0);
                };
            }
            y += 58;
        }
        Btn(L("Settings…"), 0, (int)(body.Height * 96d / DeviceDpi) - 38, 310, () => { Hide(); app.ShowSettings(); }, false, body);
    }
    Panel Tile(int x, int y, int width, int height)
    {
        var card = Add(new Panel { BackColor = Card }, x, y, width, height, body);
        using var shape = new System.Drawing.Drawing2D.GraphicsPath();
        shape.AddRoundedRectangle(card.ClientRectangle, new Size(D(9), D(9)));
        card.Region = new Region(shape);
        return card;
    }
    void History()
    {
        var actions = Tile(0, 0, 310, 40);
        var send = Btn(T("Upload", "Invia"), 5, 5, 72, () => { Hide(); app.Run("upload"); }, true, actions, 30);
        tips.SetToolTip(send, T("Upload clipboard image", "Carica immagine dagli appunti") + "  ·  Ctrl+V  " + Store.Hotkey);
        var collect = Btn(app.BatchLabel, 81, 5, 86, () => { app.ToggleBatch(); Hide(); }, false, actions, 30);
        tips.SetToolTip(collect, app.BatchLabel + "  ·  Ctrl+G");
        collect.ForeColor = app.Collecting ? Blue : Ink;
        string label = app.Annotating ? T("Cancel", "Annulla") : T("Annotate", "Annota");
        var edit = Btn(label, 167, 5, 96, () => { Hide(); app.ToggleEdit(); }, false, actions, 30);
        edit.ForeColor = app.Annotating ? Blue : Ink;
        tips.SetToolTip(edit, app.Paused && Clip.HasImage ? T("Edit clipboard", "Annota appunti") : T("Annotate next screenshot", "Annota il prossimo screenshot") + "  ·  Ctrl+E");
        Tool("\uE710", T("Drop or choose files", "Trascina o scegli file"), 268, 5, 36, () =>
        {
            Hide();
            using var dialog = new OpenFileDialog { Multiselect = true, Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp" };
            if (dialog.ShowDialog() == DialogResult.OK) app.Import(dialog.FileNames);
        }, false, actions);
        LabelAt(T("RECENT", "RECENTI"), 3, 49, 133, 22, Muted, 8, true, body);
        var pick = Btn(selecting ? T("Cancel", "Annulla") : T("Select", "Seleziona"), 225, 46, 85, () => { selecting = !selecting; selected.Clear(); RefreshRows(); }, false, body, 25);
        pick.BackColor = Dark; pick.ForeColor = Blue;
        var rows = Tile(0, 76, 310, 176);
        selected.RemoveWhere(path => Store.History.All(x => x.Remote != path));
        offset = Math.Clamp(offset, 0, Math.Max(0, (Store.History.Count - 1) / 4 * 4));
        int y = 0;
        foreach (var item in Store.History.Skip(offset).Take(4))
        {
            var row = Add(new Panel { BackColor = Card }, 0, y, 310, 43, rows);
            var original = Pictures.FileFor(item.Remote);
            var preview = Pictures.FileFor(item.Remote, true);
            bool cached = !Store.Demo && File.Exists(original);
            var pic = Add(new PictureBox { SizeMode = PictureBoxSizeMode.Zoom }, 10, 6, 43, 31, row);
            if (!Store.Demo && File.Exists(preview))
            {
                try
                {
                    pic.Image = Pictures.Decode(File.ReadAllBytes(preview));
                    pic.Disposed += (_, _) => pic.Image?.Dispose();
                }
                catch (Exception e) { Log.Warn(e.Message); }
            }
            if (pic.Image == null)
            {
                pic.Font = new Font("Segoe MDL2 Assets", 12);
                pic.Paint += (_, e) => TextRenderer.DrawText(e.Graphics, "\uEB9F", pic.Font, pic.ClientRectangle, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            var date = item.Date.Date == DateTime.Today ? T("Today", "Oggi") : item.Date.Date == DateTime.Today.AddDays(-1) ? T("Yesterday", "Ieri") : item.Date.ToString("dd MMM");
            var stamp = LabelAt($"{item.Date:HH:mm:ss}", 65, 6, 78, 31, Ink, 9.5f, true, row);
            var host = LabelAt(item.Server == app.ActiveLabel ? date : item.Server, 146, 6, 83, 31, Muted, 8.5f, false, row);
            void Choose()
            {
                if (!selecting) { CopyPaths([item]); return; }
                if (!selected.Add(item.Remote)) selected.Remove(item.Remote);
                RefreshRows();
            }
            foreach (Control c in new Control[] { row, stamp, host, pic })
            {
                c.Cursor = Cursors.Hand;
                tips.SetToolTip(c, item.Remote + "\n" + item.Server + "  ·  " + TrayApp.Ago(item.Date));
                if (c != pic || !cached || selecting) c.Click += (_, _) => Choose();
            }
            if (selecting) Tool(selected.Contains(item.Remote) ? "\uE73D" : "\uE739", T("Select", "Seleziona"), 266, 6, 34, Choose, selected.Contains(item.Remote), row);
            else
            {
                Tool("\uE8C8", T("Copy path", "Copia percorso"), 266, 6, 34, Choose, false, row);
                if (cached)
                {
                    Tool("\uEB9F", T("Copy image", "Copia immagine"), 230, 6, 34, () =>
                    {
                        try { if (app.Copy("", File.ReadAllBytes(original))) Hide(); }
                        catch (Exception e) { app.Notify(L("Error"), e.Message, true); }
                    }, false, row);
                    pic.Click += (_, _) => Preview(item, original);
                }
            }
            y += 44;
            if (y < 176) Add(new Panel { BackColor = Color.FromArgb(53, 56, 60) }, 62, y - 1, 238, 1, rows);
        }
        if (y == 0) LabelAt(T("Drop images here", "Trascina qui le immagini"), 20, 60, 270, 45, Muted, 10, false, rows);
        if (selecting)
        {
            Btn(T($"Copy selected ({selected.Count})", $"Copia selezione ({selected.Count})"), 0, 261, 175, () => CopyPaths(Store.History.Where(x => selected.Contains(x.Remote))), true, body, 28).Enabled = selected.Count > 0;
        }
        else
        {
            LabelAt(T("Copy last", "Copia ultimi"), 3, 260, 80, 30, Muted, 9, false, body);
            int i = 0;
            foreach (int n in new[] { 2, 3, 5 })
            {
                if (Store.History.Count >= n) Btn(n.ToString(), 84 + i++ * 33, 262, 29, () => CopyPaths(Store.History.Take(n)), false, body, 25);
            }
        }
        if (Store.History.Count > 4)
        {
            if (offset > 0) Tool("\uE76B", T("Newer", "Più recenti"), 214, 260, 29, () => { offset -= 4; RefreshRows(); }, false, body);
            LabelAt($"{offset / 4 + 1} / {(Store.History.Count + 3) / 4}", 249, 260, 34, 30, Muted, 8, false, body);
            if (offset + 4 < Store.History.Count) Tool("\uE76C", T("Older", "Precedenti"), 281, 260, 29, () => { offset += 4; RefreshRows(); }, false, body);
        }
    }
    void Preview(Upload item, string original)
    {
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
    }
    void CopyPaths(IEnumerable<Upload> items)
    {
        var text = string.Join("\r\n", items.Reverse().Select(x => x.Remote));
        if (text.Length == 0) { app.Notify(L("Error"), T("Select images first", "Seleziona le immagini"), true); return; }
        if (app.Copy(text)) { selected.Clear(); selecting = false; Hide(); }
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
            Add(new Panel { BackColor = count > 0 ? Blue : Card }, i * 22 + 4, 170 - h, 15, h, body);
            LabelAt(count.ToString(), i * 22 + 5, 147 - h, 28, 21, Ink, 8, true, body);
            LabelAt(date.ToString("dd"), i * 22 + 5, 174, 28, 22, Muted, 8, false, body);
        }
        var stats = new[]{(T("Uploads","Caricamenti"),$"{f.Count:N0}"),(T("Transferred","Trasferiti"),Features.Size(f.Bytes)),
            (T("Avg. transfer","Tempo medio"),$"{f.Millis/Math.Max(1,f.Count)} ms"),(T("Saved","Risparmiati"),Features.Size(f.Saved)),
            (T("Failures","Errori"),f.Errors.ToString()),(T("Today","Oggi"),(f.Trend.Find(d=>d.Date==DateTime.Today)?.Count??0).ToString())};
        for (int i = 0; i < stats.Length; i++)
        {
            int x = i % 2 * 158, y = 208 + i / 2 * 65;
            var tile = Tile(x, y, 151, 59);
            LabelAt(stats[i].Item1, 12, 4, 136, 22, Muted, 9, false, tile);
            LabelAt(stats[i].Item2, 12, 25, 136, 29, Ink, 14, true, tile);
        }
    }
    void Options()
    {
        void Toggle(string name, int y, bool value, Action<bool> apply)
        {
            var c = Add(new CheckBox { Text = name, Checked = value }, 3, y, 304, 28, body);
            c.CheckedChanged += (_, _) => { apply(c.Checked); f.Save(); };
        }
        Toggle(T("Copy both path and image", "Copia sia percorso sia immagine"), 0, f.Dual, v => f.Dual = v);
        Toggle(T("Keep SSH open for 3 minutes", "Mantieni SSH aperto per 3 minuti"), 30, f.Warm, v => f.Warm = v);
        Toggle(T("Local history cache · 100 MB", "Cache immagini locale · 100 MB"), 60, f.Cache, v => { f.Cache = v; Pictures.Prune(); });
        Toggle(T("Check GitHub daily", "Controlla GitHub ogni giorno"), 90, f.Updates, v => f.Updates = v);
        LabelAt(T("Upload quality", "Qualità di invio"), 0, 129, 135, 32, Muted, 10, false, body);
        var modes = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 135, 130, 175, 32, body);
        modes.Items.AddRange([T("Original", "Originale"), T("Smart · lossless", "Smart · lossless"), "AI · max 2560 px"]);
        modes.SelectedIndex = f.Mode;
        modes.SelectedIndexChanged += (_, _) => { f.Mode = modes.SelectedIndex; f.Save(); };
        LabelAt(T("Auto cleanup", "Pulizia remota"), 0, 169, 135, 32, Muted, 10, false, body);
        var days = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 135, 170, 175, 32, body);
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
        Btn(T("Servers & shortcuts", "Server e tasti"), 0, 215, 151, () => { Hide(); app.ShowSettings(); }, true, body);
        Btn(L("Server"), 159, 215, 151, () => ChangePage(3), false, body);
        Btn(T("Explorer · Send to", "Invia a…"), 0, 258, 151, () => SendTo.Toggle(this), false, body);
        Btn(app.Available ?? T("Check updates", "Aggiornamenti"), 159, 258, 151, () => { if (app.Available != null) app.Releases(); else app.CheckUpdates(true); }, false, body);
        Btn(L("Open log"), 0, 301, 151, () => { Hide(); app.OpenLog(); }, false, body);
        Btn(L("Quit"), 159, 301, 151, () => app.Run("quit"), false, body);
        if (Legacy.Present && !Store.Demo) Btn(L("Turn off the previous version (Python)…"), 0, 343, 310, app.AskDisableLegacy, false, body, 28);
        else if (app.Available != null) Btn(T("Open release", "Apri release") + " " + app.Available, 0, 343, 310, app.Releases, true, body);
        LabelAt("Screenshot Uploader  ·  " + TrayApp.Version, 0, 371, 310, 32, Muted, 9, false, body);
    }
}
