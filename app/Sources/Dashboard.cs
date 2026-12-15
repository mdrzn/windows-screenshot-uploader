using System.Runtime.InteropServices;
using static ScreenshotUploader.TrayApp;

namespace ScreenshotUploader;

sealed class SurfaceButton : Button
{
    internal string? Symbol;
    float blend;
    int transition;
    void Fade(float target)
    {
        var from = blend;
        int id = ++transition;
        Motion.Animate(this, 115, t => { if (id == transition) { blend = from + t * (target - from); Invalidate(); } });
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Fade(1); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Fade(0); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.Black);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int radius = Math.Max(4, DeviceDpi / 14);
        var bounds = new Rectangle(1, 1, Width - 2, Height - 2);
        using var shape = new System.Drawing.Drawing2D.GraphicsPath();
        shape.AddRoundedRectangle(bounds, new Size(radius, radius));
        var over = FlatAppearance.MouseOverBackColor;
        int Mix(int a, int b) => (int)(a + (b - a) * blend);
        var color = Enabled && !over.IsEmpty ? Color.FromArgb(Mix(BackColor.R, over.R), Mix(BackColor.G, over.G), Mix(BackColor.B, over.B)) : BackColor;

        using var fill = new SolidBrush(color);
        g.FillPath(fill, shape);
        if (FlatAppearance.BorderSize > 0 || Focused && ShowFocusCues)
        {
            using var border = new Pen(Focused ? Color.White : FlatAppearance.BorderColor, 1);
            g.DrawPath(border, shape);
        }
        if (Tag is ToolKind kind)
        {
            ToolSymbols.Draw(g, bounds, kind, ForeColor, DeviceDpi);
            return;
        }
        if (Symbol != null)
        {
            using var glyph = new Font("Segoe MDL2 Assets", 10);
            int size = DeviceDpi * 16 / 96;
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            int width = TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags).Width;
            int left = (Width - width - size - DeviceDpi * 4 / 96) / 2;
            if (left >= 2)
            {
                TextRenderer.DrawText(g, Symbol, glyph, new Rectangle(left, 0, size, Height), ForeColor, flags);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(Width - left - width, 0, width + 2, Height), ForeColor, flags);
                return;
            }
        }
        TextRenderer.DrawText(g, Tag as string ?? Text, Font, bounds, Enabled ? ForeColor : Color.FromArgb(145, 154, 170),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

class Flyout : Form
{
    protected static Color Ink => PaletteTheme.Text;
    protected static Color Muted => PaletteTheme.Muted;
    protected static Color Card => PaletteTheme.Surface;
    protected static Color Blue => PaletteTheme.Violet;
    protected static Color Dark => PaletteTheme.Background;
    protected Flyout(int width, int height, bool activate = true)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        if (activate) TopMost = true;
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
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) && !SystemInformation.HighContrast)
                {
                    int dark = PaletteTheme.Light ? 0 : 1, acrylic = 3;
                    DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                    DwmSetWindowAttribute(Handle, 38, ref acrylic, 4);
                }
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
        b.FlatAppearance.MouseOverBackColor = primary ? Blue : PaletteTheme.Highlight;
        b.Click += (_, _) => action();
        return b;
    }
    protected static void Clear(Control c)
    {
        while (c.Controls.Count > 0) c.Controls[0].Dispose();
    }
}

sealed partial class Dashboard : Flyout
{
    readonly TrayApp app;
    readonly Features f = Features.Current;
    readonly HashSet<string> selected = [];
    int page;
    Panel body = null!;
    bool pinned;
    internal bool Pinned => pinned;
    void Dismiss() { if (!pinned) Hide(); }
    void Copied()
    {
        selected.Clear(); selecting = false; query = ""; cursor = offset = 0;
        if (!pinned) Hide();
        else { RefreshRows(); app.Notify(T("Copied", "Copiato"), T("Ready to paste", "Pronto per incollare"), false); }
    }
    void SelectPath(Upload item)
    {
        selecting = true;
        if (!selected.Add(item.Remote)) selected.Remove(item.Remote);
        selecting = selected.Count > 0; RenderResults(); FocusQuery();
    }
    public void Prepare()
    {
        PaletteTheme.Refresh();
        if (!Visible && !selecting) { page = 0; query = ""; offset = 0; cursor = 0; strip = Math.Max(0, app.Paths.Count - 4); }
        RefreshRows();
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (page != 0 || e.Delta == 0) return;
        if (app.Collecting) { MoveStrip(-Math.Sign(e.Delta)); return; }
        ScrollTo(offset - D(44) * Math.Sign(e.Delta));
    }
    readonly Func<string, bool, string> resolve;
    public Dashboard(TrayApp app, Func<string, bool, string>? resolve = null) : base(338, 376)
    {
        this.app = app;
        this.resolve = resolve ?? (Store.Demo ? (_, _) => string.Empty : Pictures.FileFor);
        Text = "Screenshot Uploader";
        Activated += (_, _) => FocusQuery();
        VisibleChanged += (_, _) => { if (Visible) FocusQuery(); };
        Disposed += (_, _) => { tips.Dispose(); hover.Dispose(); ClearThumbnails(); };
        VisibleChanged += (_, _) => { if (!Visible) hover.Cancel(); };
        LocationChanged += (_, _) => hover.Cancel();

        KeyDown += (_, e) => { if (e.KeyCode == Keys.ShiftKey) hover.Magnify(true); };
        KeyUp += (_, e) => { if (e.KeyCode == Keys.ShiftKey) hover.Magnify(false); };
        AllowDrop = true;
        DragEnter += (_, e) =>
        {
            bool files = e.Data?.GetDataPresent(DataFormats.FileDrop) == true;
            e.Effect = files ? DragDropEffects.Copy : DragDropEffects.None;
            if (files)
            {
                hover.Cancel();
                DropHint(true);
            }
        };
        DragLeave += (_, _) => DropHint(false);
        DragDrop += (_, e) =>
        {
            DropHint(false);
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) { Dismiss(); app.Import(files); }
        };
        Deactivate += (_, _) =>
        {
            if (!Visible || Disposing || !IsHandleCreated) return;
            BeginInvoke(() =>
            {
                if (IsDisposed || !Visible || ActiveForm == this || ActiveForm is PeekWindow or Toast) return;
                hover.Cancel();
                // An outside click deactivates us on mouse-down. Mouse-up goes to the other window.
                Dismiss();
            });
        };
    }
    Label? dropHint;
    void DropHint(bool show)
    {
        if (dropHint != null) { dropHint.Dispose(); dropHint = null; }
        if (!show || body.IsDisposed) return;
        dropHint = LabelAt(T("Drop to import", "Rilascia per importare") + "  ·  " + app.ActiveLabel,
            0, 0, 310, 40, Blue, 10, true, body);
        dropHint.TextAlign = ContentAlignment.MiddleCenter;
        dropHint.BackColor = Accent;
        dropHint.BringToFront();
    }
    readonly HoverPreview hover = new();
    readonly Hint tips = new();
    int offset;
    bool selecting;
    static Color Accent => PaletteTheme.Highlight;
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
        if (tab != page) { cursor = 0; offset = 0; query = ""; selected.Clear(); selecting = false; }
        page = tab;
        RefreshRows();
        if (Visible && !Store.Demo) app.Place(this);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (InPalette && HandlePaletteKey(key)) return true;
        switch (key)
        {
            case Keys.F1: ChangePage(4); return true;
            case Keys.Control | Keys.D1: ChangePage(0); return true;
            case Keys.Control | Keys.D2: ChangePage(1); return true;
            case Keys.Control | Keys.Oemcomma: ChangePage(2); return true;
            case Keys.Control | Keys.S: ChangePage(3); return true;
            case Keys.Control | Keys.P: app.TogglePause(); return true;
            case Keys.Control | Keys.L: Hide(); app.OpenLog(); return true;
            case Keys.Control | Keys.V when !InPalette: Dismiss(); app.Run("upload"); return true;
            case Keys.Control | Keys.G: ToggleCollection(); return true;
            case Keys.Control | Keys.E: Dismiss(); app.ToggleEdit(); return true;
            case Keys.Control | Keys.O: ChooseFiles(); return true;
            case Keys.Escape when page != 0: ChangePage(0); return true;
            case Keys.PageDown when page == 0 && app.Collecting: MoveStrip(4); return true;
            case Keys.PageUp when page == 0 && app.Collecting: MoveStrip(-4); return true;
            case Keys.Down when page == 0 && app.Collecting: MoveStrip(1); return true;
            case Keys.Up when page == 0 && app.Collecting: MoveStrip(-1); return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    public void RefreshRows()
    {
        if (IsDisposed) return;
        SuspendLayout();
        hover.Cancel();
        ++scrollId;
        stack = null;
        tips.RemoveAll();
        search = null;
        entries.Clear();
        Clear(this); ClearThumbnails();
        BackColor = Dark; ForeColor = Ink;
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        int height = page switch { 0 => app.Collecting ? 332 : 488, 3 => Math.Clamp(145 + Store.Servers.Count * 58, 240, 488), _ => 516 };
        height = Math.Min(height, Math.Max(240, screen.Height * 96 / DeviceDpi - 20));
        ClientSize = new Size(D(368), D(height));
        if (InPalette) BuildSearch();
        else
        {
            string[] tabs = [T("Collection", "Raccolta"), T("Statistics", "Statistiche"), T("Options", "Opzioni"), L("Server"), T("Shortcuts", "Scorciatoie")];
            if (page != 0) Tool("\uE72B", T("History", "Cronologia"), 9, 11, 34, () => ChangePage(0));
            LabelAt(tabs[page], page == 0 ? 17 : 49, 10, 193, 33, Ink, 12, true);
        }
        Tool(pinned ? "\uE77A" : "\uE718", pinned ? T("Unpin", "Sblocca") : T("Pin", "Fissa"), 290, 11, 32, () => { pinned = !pinned; RefreshRows(); }, pinned);
        if (page != 2) Tool("\uE713", T("Options", "Opzioni"), 325, 11, 32, () => ChangePage(2));
        Add(new Panel { BackColor = PaletteTheme.Line }, 1, 52, 366, 1);
        int start = 53;
        if (app.State == State.Uploading) Add(new ActivityLine { ForeColor = Blue, BackColor = Card }, 0, 51, 368, 2);
        if (app.HasError && page == 0)
        {
            var error = LabelAt(L("Last upload failed") + "  ·  " + L("Open log"), 17, 54, 335, 25, PaletteTheme.Light ? Color.Firebrick : Color.Salmon, 9, true);
            error.Cursor = Cursors.Hand; error.Click += (_, _) => { Hide(); app.OpenLog(); };
            tips.SetToolTip(error, app.StatusDetail); start += 27;
        }
        int foot = height - 45;
        Add(new Panel { BackColor = PaletteTheme.Line }, 1, foot, 366, 1);
        var target = Btn(app.ActiveLabel + "   ▾", 9, foot + 6, 172, () => ChangePage(page == 3 ? 0 : 3), false, null, 32);
        target.BackColor = page == 3 ? Accent : Dark;
        target.ForeColor = Ink;
        ((SurfaceButton)target).Symbol = "\uE968";
        tips.SetToolTip(target, (app.Destination ?? L("Add a server in Settings")) + "  ·  Ctrl+S");
        var automatic = Add(new ToggleSwitch { Text = T("Automatic", "Automatico"), Checked = !app.Paused, AccessibleName = T("Auto upload", "Invio automatico") }, 237, foot + 7, 116, 30);
        tips.SetToolTip(automatic, app.StatusDetail + "  ·  Ctrl+P");
        automatic.CheckedChanged += (_, _) => { app.SwitchAutomatic(); if (!automatic.IsDisposed) RefreshRows(); };
        if (InPalette)
        {
            body = Add(new Panel { BackColor = Dark }, 9, start, 350, foot - start);
            RenderResults();
        }
        else
        {
            body = Add(new Panel { BackColor = Dark, AutoScroll = true }, 29, start + 6, 329, foot - start - 10);
            if (page == 0) Filmstrip(); else if (page == 1) Stats(); else if (page == 2) Options(); else if (page == 3) Servers(); else Shortcuts();
        }
        ResumeLayout(true);
        FocusQuery();
    }

    void Shortcuts()
    {
        var entries = new (string title, string key)[]{
            (T("History, stats, options","Cronologia, statistiche, opzioni"),"Ctrl + 1 / 2 / ,"),
            (T("Choose server","Cambia server"),"Ctrl + S"),
            (T("Toggle automatic upload","Invio automatico"),"Ctrl + P"),
            (T("Upload clipboard","Carica appunti"),Store.Hotkey),
            (T("Choose files","Scegli file"),"Ctrl + O"),
            (T("Start or finish collection","Avvia o chiudi raccolta"),"Ctrl + G"),
            (T("Annotate","Annota"),"Ctrl + E"),
            (T("Copy last 3 paths","Copia ultimi 3 percorsi"),"Ctrl + 3"),
            (T("Select several","Selezione multipla"),"Ctrl + click"),
            (T("Select all / copy","Seleziona tutto / copia"),"Ctrl + A / Enter"),
            (T("Navigate / preview","Naviga / anteprima"),"↑ ↓ / Space"),
            (T("Scroll","Scorri"),"PgUp / PgDn"),
            (L("Open log"),"Ctrl + L"),
            (T("Back / close","Indietro / chiudi"),"Esc")
        };
        int y = 0;
        foreach (var (title, key) in entries)
        {
            LabelAt(title, 2, y, 211, 27, Ink, 9, false, body);
            LabelAt(key, 207, y, 100, 27, Blue, 9, true, body).TextAlign = ContentAlignment.MiddleRight;
            y += 25;
        }
        Btn(T("Back to history", "Torna alla cronologia"), 0, 361, 310, () => ChangePage(0), false, body);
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
    void ChooseFiles()
    {
        Dismiss();
        using var dialog = new OpenFileDialog { Multiselect = true, Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp" };
        if (dialog.ShowDialog() == DialogResult.OK) app.Import(dialog.FileNames);
    }
    async void CopyImage(string original)
    {
        if (opening) return;
        opening = true;
        var seq = Clip.Sequence;
        try
        {
            var bytes = await File.ReadAllBytesAsync(original);
            using var native = await Task.Run(() => new Clip.Prepared(bytes, true, false));
            if (IsDisposed) return;
            if (app.Copy("", bytes, seq, native)) Copied();
            else app.Notify(L("Error"), T("Clipboard changed. Try again.", "Appunti cambiati. Riprova."), true);
        }
        catch (Exception e) { app.Notify(L("Error"), e.Message, true); }
        finally { opening = false; }
    }
    internal void OpenUpload(string remote) => Preview(resolve(remote, false));
    bool opening;
    async void Preview(string original, string? replace = null, bool edit = false)
    {
        if (opening) return;
        opening = true;
        hover.Cancel();
        try
        {
            var bytes = await File.ReadAllBytesAsync(original);
            if (edit) { if (!IsDisposed && Visible) { Dismiss(); app.EditCopy(bytes, replace); } return; }
            var image = await Task.Run(() => Pictures.Decode(bytes));
            if (!Visible || IsDisposed) { image.Dispose(); return; }
            Dismiss();
            using var viewer = new Editor(image, true);
            if (viewer.ShowDialog() == DialogResult.OK && viewer.EditCopy) app.EditCopy(bytes, replace);
        }
        catch (Exception e) { app.Notify(L("Error"), e.Message, true); }
        finally { opening = false; }
    }
    void CopyPaths(IEnumerable<Upload> items)
    {
        var text = string.Join("\r\n", items.Reverse().Select(x => x.Remote));
        if (text.Length == 0) return;
        if (app.Copy(text)) Copied();
        else app.Notify(L("Error"), T("Clipboard busy. Try again.", "Appunti occupati. Riprova."), true);
    }
    void Stats()
    {
        var max = Math.Max(1, f.Trend.Where(d => d.Date >= DateTime.Today.AddDays(-13)).Select(d => d.Count).DefaultIfEmpty().Max());
        LabelAt(T("Last 14 days", "Ultimi 14 giorni"), 0, 0, 309, 32, Ink, 12, true, body);
        for (int i = 0; i < 14; i++)
        {
            var date = DateTime.Today.AddDays(i - 13);
            var count = f.Trend.Find(d => d.Date == date)?.Count ?? 0;
            int h = Math.Max(2, 106 * count / max);
            Add(new Panel { BackColor = count > 0 ? Blue : Card }, i * 22 + 4, 170 - h, 15, h, body);
            if (count > 0) LabelAt(count.ToString(), i * 22, 147 - h, 23, 21, Ink, 8, true, body).TextAlign = ContentAlignment.MiddleCenter;
            LabelAt(date.ToString("dd"), i * 22, 174, 23, 22, i == 13 ? Blue : Muted, 8, false, body).TextAlign = ContentAlignment.MiddleCenter;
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
            var c = Add(new ToggleSwitch { Text = name, Checked = value }, 3, y, 304, 28, body);
            c.CheckedChanged += (_, _) => { apply(c.Checked); f.Save(); };
        }
        Toggle(T("Copy both path and image", "Copia sia percorso sia immagine"), 0, f.Dual, v => f.Dual = v);
        Toggle(T("Keep SSH open for 3 minutes", "Mantieni SSH aperto per 3 minuti"), 30, f.Warm, v => f.Warm = v);
        Toggle(T("Local history cache · 100 MB", "Cache immagini locale · 100 MB"), 60, f.Cache, v => { f.Cache = v; Pictures.Prune(); });
        Toggle(T("Check GitHub daily", "Controlla GitHub ogni giorno"), 90, f.Updates, v => f.Updates = v);
        LabelAt(T("Upload quality", "Qualità di invio"), 0, 129, 135, 32, Muted, 10, false, body);
        var modes = Add(new ChoiceBox(), 135, 130, 175, 32, body);
        modes.Items.AddRange([T("Original", "Originale"), T("Smart · lossless", "Smart · lossless"), "AI · max 2560 px"]);
        modes.SelectedIndex = f.Mode;
        modes.SelectedIndexChanged += (_, _) => { f.Mode = modes.SelectedIndex; f.Save(); };
        LabelAt(T("Auto cleanup", "Pulizia remota"), 0, 169, 135, 32, Muted, 10, false, body);
        var days = Add(new ChoiceBox(), 135, 170, 175, 32, body);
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
        Btn(T("Settings", "Impostazioni"), 0, 215, 151, () => { Hide(); app.ShowSettings(); }, true, body);
        Btn(T("Shortcuts", "Scorciatoie"), 159, 215, 151, () => ChangePage(4), false, body);
        Btn(T("Explorer · Send to", "Invia a…"), 0, 258, 151, () => SendTo.Toggle(this), false, body);
        Btn(app.Available ?? T("Check updates", "Aggiornamenti"), 159, 258, 151, () => { if (app.Available != null) app.Releases(); else app.CheckUpdates(true); }, false, body);
        Btn(L("Open log"), 0, 301, 151, () => { Hide(); app.OpenLog(); }, false, body);
        Btn(L("Quit"), 159, 301, 151, () => app.Run("quit"), false, body);
        if (Legacy.Present && !Store.Demo) Btn(L("Turn off the previous version (Python)…"), 0, 343, 310, app.AskDisableLegacy, false, body, 28);
        else if (app.Available != null) Btn(T("Open release", "Apri release") + " " + app.Available, 0, 343, 310, app.Releases, true, body);
        LabelAt("Screenshot Uploader  ·  " + TrayApp.Version, 0, 371, 310, 32, Muted, 9, false, body);
    }
}
