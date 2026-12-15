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
    protected static readonly Color Ink = Color.FromArgb(239, 239, 241), Muted = Color.FromArgb(155, 157, 162),
        Card = Color.FromArgb(41, 43, 48), Blue = Color.FromArgb(125, 202, 255), Dark = Color.FromArgb(28, 29, 33);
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
                    int dark = 1, acrylic = 3;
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
        b.FlatAppearance.MouseOverBackColor = primary ? Color.LightBlue : Color.FromArgb(56, 67, 84);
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
        selected.Clear(); selecting = false;
        if (!pinned) Hide();
        else { RefreshRows(); app.Notify(T("Copied", "Copiato"), T("Ready to paste", "Pronto per incollare"), false); }
    }
    void SelectPath(Upload item)
    {
        selecting = true;
        if (!selected.Add(item.Remote)) selected.Remove(item.Remote);
        RefreshRows();
    }
    public void Prepare()
    {
        if (!Visible && !selecting) { page = 0; offset = 0; cursor = -1; strip = Math.Max(0, app.Paths.Count - 4); }
        RefreshRows();
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (page != 0 || e.Delta == 0) return;
        if (app.Collecting) { MoveStrip(-Math.Sign(e.Delta)); return; }
        ScrollTo(offset - Math.Sign(e.Delta));
    }
    readonly Func<string, bool, string> resolve;
    public Dashboard(TrayApp app, Func<string, bool, string>? resolve = null) : base(338, 376)
    {
        this.app = app;
        this.resolve = resolve ?? (Store.Demo ? (_, _) => string.Empty : Pictures.FileFor);
        Text = "Screenshot Uploader";
        Disposed += (_, _) => { tips.Dispose(); hover.Dispose(); };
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
                if (!pinned && Control.MouseButtons == MouseButtons.None) Hide();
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
            case Keys.F1: ChangePage(4); return true;
            case Keys.Control | Keys.D1: ChangePage(0); return true;
            case Keys.Control | Keys.D2: ChangePage(1); return true;
            case Keys.Control | Keys.D3: ChangePage(2); return true;
            case Keys.Control | Keys.S: ChangePage(3); return true;
            case Keys.Control | Keys.P: app.TogglePause(); return true;
            case Keys.Control | Keys.L: Hide(); app.OpenLog(); return true;
            case Keys.Control | Keys.V: Dismiss(); app.Run("upload"); return true;
            case Keys.Control | Keys.G: ToggleCollection(); return true;
            case Keys.Control | Keys.E: Dismiss(); app.ToggleEdit(); return true;
            case Keys.Control | Keys.O: ChooseFiles(); return true;
            case Keys.Control | Keys.A when page == 0 && !app.Collecting:
                selecting = true; selected.UnionWith(Store.History.Select(x => x.Remote)); RefreshRows(); return true;
            case Keys.Escape when selecting && page == 0:
                selected.Clear(); selecting = false; RefreshRows(); return true;
            case Keys.Escape when page != 0: ChangePage(0); return true;
            case Keys.PageDown when page == 0 && app.Collecting: MoveStrip(4); return true;
            case Keys.PageUp when page == 0 && app.Collecting: MoveStrip(-4); return true;
            case Keys.PageDown when page == 0: ScrollTo(offset + 4); return true;
            case Keys.PageUp when page == 0: ScrollTo(offset - 4); return true;
            case Keys.Down when page == 0: Navigate(1); return true;
            case Keys.Up when page == 0: Navigate(-1); return true;
            case Keys.Space when page == 0 && cursor >= 0 && cursor < Store.History.Count && !app.Collecting:
                var file = resolve(Store.History[cursor].Remote, false);
                if (File.Exists(file)) Preview(file);
                return true;
            case Keys.Enter when page == 0 && cursor >= 0 && cursor < Store.History.Count && !selecting && !app.Collecting:
                CopyPaths([Store.History[cursor]]); return true;
            case Keys.Enter when page == 0 && !app.Collecting && selecting && selected.Count > 0:
                CopyPaths(Store.History.Where(x => selected.Contains(x.Remote))); return true;
        }
        if (page == 0 && !app.Collecting && (int)key >= (int)Keys.D1 && (int)key <= (int)Keys.D4)
        {
            int index = offset + (int)key - (int)Keys.D1;
            if (index < Store.History.Count)
            {
                if (selecting) SelectPath(Store.History[index]); else CopyPaths([Store.History[index]]);
            }
            return true;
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
        cursor = Math.Min(cursor, Store.History.Count - 1);
        tips.RemoveAll();
        Clear(this);
        int height = page switch { 0 => app.Collecting ? 302 : 408, 3 => Math.Clamp(125 + Store.Servers.Count * 58, 210, 454), _ => 480 };
        ClientSize = new Size(D(338), D(height));
        string[] tabs = [T("History", "Cronologia"), T("Statistics", "Statistiche"), T("Options", "Opzioni"), L("Server"), T("Shortcuts", "Scorciatoie")];
        string[] icons = ["\uE81C", "\uE9D2", "\uE713"];
        var title = LabelAt(page == 0 ? T("Screenshots", "Screenshot") : tabs[page], 15, 7, 143, 32, Ink, 12, true);
        if (app.HasError && page == 0)
        {
            title.Text = L("Last upload failed"); title.ForeColor = Color.Salmon; title.Font = new Font("Segoe UI Semibold", 9);
            title.Cursor = Cursors.Hand; title.Click += (_, _) => { Hide(); app.OpenLog(); };
        }
        tips.SetToolTip(title, app.HasError ? app.StatusDetail : "Screenshot Uploader " + TrayApp.Version + "  ·  F1");
        for (int i = 0; i < 3; i++)
        {
            int tab = i;
            var button = Tool(icons[i], tabs[i], 164 + i * 33, 8, 31, () => ChangePage(tab), page == i);
            tips.SetToolTip(button, tabs[i] + "  Ctrl+" + (i + 1));
        }
        Tool(pinned ? "\uE77A" : "\uE718", pinned ? T("Unpin", "Sblocca") : T("Pin", "Fissa"), 266, 8, 29, () => { pinned = !pinned; RefreshRows(); }, pinned);
        Tool("\uE8BB", T("Close", "Chiudi"), 297, 8, 29, Close);
        var target = Btn(app.ActiveLabel + "   ▾", 14, 42, 138, () => ChangePage(page == 3 ? 0 : 3), false, null, 25);
        target.BackColor = page == 3 ? Accent : Card;
        target.ForeColor = Blue;
        tips.SetToolTip(target, (app.Destination ?? L("Add a server in Settings")) + "  ·  Ctrl+S");
        if (app.State == State.Uploading)
        {
            Add(new ActivityLine { ForeColor = Blue, BackColor = Card }, 14, 70, 310, 2);
            var status = LabelAt(L("Uploading…"), 162, 40, 162, 28, Blue, 9, true);
            status.TextAlign = ContentAlignment.MiddleRight;
            tips.SetToolTip(status, app.StatusDetail);
            status.Cursor = Cursors.Hand;
            status.Click += (_, _) => { Hide(); app.OpenLog(); };
        }
        else
        {
            var automatic = Add(new ToggleSwitch { Text = T("Auto upload", "Automatico"), Checked = !app.Paused, AccessibleName = T("Auto upload", "Invio automatico") }, 198, 39, 126, 30);
            tips.SetToolTip(automatic, app.StatusDetail + "  ·  Ctrl+P");
            automatic.CheckedChanged += (_, _) =>
            {
                app.SwitchAutomatic();
                if (!IsDisposed && !automatic.IsDisposed) tips.SetToolTip(automatic, app.StatusDetail + "  ·  Ctrl+P");
            };
        }
        body = Add(new Panel { BackColor = Dark }, 14, 74, 310, height - 80);
        if (page == 0) History(); else if (page == 1) Stats(); else if (page == 2) Options(); else if (page == 3) Servers(); else Shortcuts();
        ResumeLayout(true);
    }

    void Shortcuts()
    {
        var entries = new (string title, string key)[]{
            (T("History, stats, options","Cronologia, statistiche, opzioni"),"Ctrl + 1 / 2 / 3"),
            (T("Choose server","Cambia server"),"Ctrl + S"),
            (T("Toggle automatic upload","Invio automatico"),"Ctrl + P"),
            (T("Upload clipboard","Carica appunti"),"Ctrl + V"),
            (T("Choose files","Scegli file"),"Ctrl + O"),
            (T("Start or finish collection","Avvia o chiudi raccolta"),"Ctrl + G"),
            (T("Annotate","Annota"),"Ctrl + E"),
            (T("Copy row / select row","Copia o seleziona riga"),"1 – 4"),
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
    void History()
    {
        if (app.Collecting) { Filmstrip(); return; }
        var actions = Tile(0, 0, 310, 40);
        var send = Btn(T("Upload", "Invia"), 4, 4, 79, () => { Dismiss(); app.Run("upload"); }, true, actions, 32);
        tips.SetToolTip(send, T("Upload clipboard image", "Carica immagine dagli appunti") + "  ·  Ctrl+V  " + Store.Hotkey);
        var collect = Btn(app.BatchLabel, 84, 5, 87, ToggleCollection, false, actions, 30);
        tips.SetToolTip(collect, app.BatchLabel + "  ·  Ctrl+G");
        collect.ForeColor = app.Collecting ? Blue : Ink;
        string label = app.Annotating ? T("Cancel", "Annulla") : T("Annotate", "Annota");
        var edit = Btn(label, 172, 5, 98, () => { Dismiss(); app.ToggleEdit(); }, false, actions, 30);
        ((SurfaceButton)send).Symbol = "\uE898";
        ((SurfaceButton)collect).Symbol = "\uE8FD";
        ((SurfaceButton)edit).Symbol = app.Annotating ? "\uE711" : "\uE70F";
        edit.ForeColor = app.Annotating ? Blue : Ink;
        tips.SetToolTip(edit, (app.Annotating ? T("Cancel annotation", "Annulla annotazione") : app.Paused && Clip.ImageAvailable ? T("Edit clipboard", "Annota appunti") : T("Annotate next screenshot", "Annota il prossimo screenshot")) + "  ·  Ctrl+E");
        Tool("\uE710", T("Drop or choose files", "Trascina o scegli file") + "  ·  Ctrl+O", 270, 5, 36, ChooseFiles, false, actions);
        LabelAt(selecting ? T($"{selected.Count} selected", $"{selected.Count} selezionati") : T("Recent uploads", "Caricamenti recenti"), 2, 48, 200, 23, Muted, 9.2f, true, body);
        var pick = Btn(selecting ? T("Cancel", "Annulla") : T("Select", "Seleziona"), 225, 46, 85, () => { selecting = !selecting; selected.Clear(); RefreshRows(); }, false, body, 25);
        pick.BackColor = Dark; pick.ForeColor = Blue;
        var viewport = Tile(0, 76, 310, 208);
        stack = Add(new Panel { BackColor = Card }, 0, 0, 310, Math.Max(208, 52 * Store.History.Count), viewport);
        var rows = stack;
        selected.RemoveWhere(path => Store.History.All(x => x.Remote != path));
        offset = Math.Clamp(offset, 0, Math.Max(0, Store.History.Count - 4));
        int y = 0;
        stack.Top = -D(offset * 52);
        foreach (var item in Store.History)
        {
            var normal = selected.Contains(item.Remote) || y / 52 == cursor ? Accent : Card;
            var row = Add(new Panel { BackColor = normal }, 0, y, 310, 51, rows);
            var original = resolve(item.Remote, false);
            var preview = resolve(item.Remote, true);
            bool cached = File.Exists(original);
            var pic = Add(new PictureBox { SizeMode = PictureBoxSizeMode.Zoom }, 8, 6, 64, 39, row);
            if (File.Exists(preview))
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
            Motion.Round(pic, D(5));
            var date = DateTime.Now - item.Date < TimeSpan.FromHours(1) ? TrayApp.Ago(item.Date) :
                (item.Date.Date == DateTime.Today ? "" : item.Date.Date == DateTime.Today.AddDays(-1) ? T("Yesterday, ", "Ieri, ") : item.Date.ToString("dd MMM ")) + item.Date.ToString("HH:mm");
            var stamp = LabelAt(date, 81, 5, 148, 21, Ink, 9.3f, true, row);
            var meta = cached ? ImageInfo(original) : pic.Image == null ? T("Path only", "Solo percorso") : T("Preview only", "Solo anteprima");
            if (item.Server != app.ActiveLabel) meta = item.Server + " · " + meta;
            var host = LabelAt(meta, 81, 26, 179, 19, Muted, 8.2f, false, row);
            Button? secondary = null, copyButton = null;
            void Choose()
            {
                if (!selecting && !ModifierKeys.HasFlag(Keys.Control)) CopyPaths([item], copyButton);
                else SelectPath(item);
            }
            if (cached || pic.Image != null) hover.Attach(this, pic, cached ? original : preview);
            foreach (Control c in new Control[] { row, stamp, host, pic })
            {
                c.Cursor = Cursors.Hand;
                if (c != pic && c != row) tips.SetToolTip(c, item.Remote + "\n" + item.Server + "  ·  " + item.Date.ToString("G"));
                if (c != pic || !cached || selecting) c.Click += (_, _) => Choose();
            }
            if (selecting) Tool(selected.Contains(item.Remote) ? "\uE73D" : "\uE739", T("Select", "Seleziona"), 266, 10, 34, Choose, selected.Contains(item.Remote), row);
            else
            {
                copyButton = Tool("\uE8C8", T("Copy path", "Copia percorso"), 266, 10, 34, Choose, false, row);
                if (cached)
                {
                    secondary = Tool("\uEB9F", T("Copy image", "Copia immagine"), 230, 10, 34, () => CopyImage(original), false, row);
                    secondary.BringToFront(); secondary.Visible = false;
                    pic.Click += (_, _) => { if (ModifierKeys.HasFlag(Keys.Control)) SelectPath(item); else Preview(original); };
                }
            }
            void Tint(Color fill)
            {
                if (row.IsDisposed) return;
                row.BackColor = fill;
                if (secondary != null)
                {
                    secondary.Visible = fill != normal || normal == Accent;
                    host.Width = D(secondary.Visible ? 147 : 179);
                }
                foreach (Control child in row.Controls) if (child is SurfaceButton b && b.ForeColor != Blue) b.BackColor = fill;
            }
            foreach (var cell in row.Controls.Cast<Control>().Append(row))
            {
                cell.MouseEnter += (_, _) => Tint(selected.Contains(item.Remote) ? Accent : Color.FromArgb(52, 57, 64));
                cell.MouseLeave += (_, _) => { if (!row.IsDisposed && !row.ClientRectangle.Contains(row.PointToClient(Cursor.Position))) Tint(normal); };
            }
            y += 52;
            if (y < 52 * Store.History.Count) Add(new Panel { BackColor = Color.FromArgb(53, 56, 60) }, 81, y - 1, 217, 1, rows);
        }
        if (y == 0) LabelAt(T("Drop images here", "Trascina qui le immagini"), 20, 60, 270, 45, Muted, 10, false, rows);
        if (selecting)
        {
            Btn(T($"Copy selected ({selected.Count})", $"Copia selezione ({selected.Count})"), 0, 293, 175, () => CopyPaths(Store.History.Where(x => selected.Contains(x.Remote))), true, body, 28).Enabled = selected.Count > 0;
        }
        else
        {
            LabelAt(T("Copy last", "Copia ultimi"), 3, 292, 80, 30, Muted, 9, false, body);
            int i = 0;
            foreach (int n in new[] { 2, 3, 5 })
            {
                if (Store.History.Count >= n) Btn(n.ToString(), 84 + i++ * 33, 294, 29, () => CopyPaths(Store.History.Take(n)), false, body, 25);
            }
        }
        if (Store.History.Count > 4)
        {
            counter = LabelAt("", 210, 292, 96, 28, Muted, 8.5f, false, body);
            counter.TextAlign = ContentAlignment.MiddleRight;
            CountRows();
        }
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
    int feedback;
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
    async void CopyPaths(IEnumerable<Upload> items, Button? button = null)
    {
        var text = string.Join("\r\n", items.Reverse().Select(x => x.Remote));
        if (text.Length == 0) { app.Notify(L("Error"), T("Select images first", "Seleziona le immagini"), true); return; }
        if (app.Copy(text))
        {
            if (button == null || button.IsDisposed) { Copied(); return; }
            button.Tag = "\uE73E"; button.ForeColor = Color.MediumAquamarine; button.Invalidate();
            int id = ++feedback;
            await Task.Delay(pinned ? 1000 : 180);
            if (button.IsDisposed || IsDisposed) return;
            button.Tag = "\uE8C8"; button.ForeColor = Muted; button.Invalidate();
            if (!pinned && id == feedback) Hide();
        }
        else app.Notify(L("Error"), T("Clipboard busy. Try again.", "Appunti occupati. Riprova."), true);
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
