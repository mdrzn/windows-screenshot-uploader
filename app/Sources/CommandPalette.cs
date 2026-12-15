using static ScreenshotUploader.TrayApp;

namespace ScreenshotUploader;

sealed partial class Dashboard
{
    // Intercept navigation before the native edit control consumes arrows and Enter.
    sealed class SearchBox : TextBox
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // Draw the hint even with keyboard focus, including WM_PRINTCLIENT for previews.
            if (m.Msg is not (0xF or 0x318 or 0x317) || !IsHandleCreated || TextLength != 0) return;
            using var g = m.Msg == 0xF || m.WParam == IntPtr.Zero ? CreateGraphics() : Graphics.FromHdc(m.WParam);
            TextRenderer.DrawText(g, AccessibleName, Font, new Rectangle(2, 0, Width - 2, Height), PaletteTheme.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
        internal Func<Keys, bool>? HandleKey;
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
            => HandleKey?.Invoke(key) == true || base.ProcessCmdKey(ref msg, key);
        protected override bool IsInputKey(Keys key) => key is Keys.Up or Keys.Down or Keys.Enter or Keys.Escape ? false : base.IsInputKey(key);
    }
    sealed record Entry(Panel Row, Action Run, Action<bool> Highlight, Upload? File, PictureBox? Picture);
    sealed record Command(string Title, string Aliases, string Symbol, string Keys, Action Run);
    readonly List<Entry> entries = [];
    // A search rebuilds the rows on each edit. Reuse decoded thumbnails until the next dashboard refresh.
    readonly Dictionary<string, Bitmap> thumbnails = new();
    void ClearThumbnails()
    {
        foreach (var image in thumbnails.Values) image.Dispose();
        thumbnails.Clear();
    }
    bool movingList;
    string query = "";
    SearchBox? search;
    bool InPalette => page == 0 && !app.Collecting;
    Upload[] Recent() => Store.History.Where(x => x.Server == app.ActiveLabel).ToArray();
    void FocusQuery()
    {
        if (Visible && search is { IsDisposed: false } box && !box.Focused)
        {
            box.Focus(); box.SelectionStart = box.TextLength;
        }
    }
    void BuildSearch()
    {
        var icon = LabelAt("\uE721", 15, 10, 26, 32, Blue);
        icon.Font = new Font("Segoe MDL2 Assets", 13);
        icon.Click += (_, _) => FocusQuery();
        string hint = T("Search screenshots or actions…", "Cerca scatti o azioni…");
        var box = search = Add(new SearchBox
        {
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 11.5f),
            BackColor = Dark,
            ForeColor = Ink,
            AccessibleName = hint,
            Text = query,
            MaxLength = 256,
            HandleKey = HandlePaletteKey
        }, 44, 15, 219, 28);
        var clear = Tool("\uE711", T("Clear search", "Cancella ricerca"), 261, 11, 28, () => { box.Clear(); FocusQuery(); });
        void Hint() { clear.Visible = box.TextLength > 0; box.Width = D(box.TextLength == 0 ? 243 : 215); box.Invalidate(); }
        Hint();
        box.TextChanged += (_, _) =>
        {
            if (search != box || box.IsDisposed) return;
            query = box.Text; cursor = offset = 0;
            Hint(); RenderResults();
        };
    }

    static string Title(Upload file)
    {
        string name = Path.GetFileName(file.Remote);
        if (!name.StartsWith("screenshot-", StringComparison.OrdinalIgnoreCase)) return name;
        string time = file.Date.ToString("HH:mm:ss");
        return file.Date.Date == DateTime.Today ? "Screenshot  ·  " + time : $"Screenshot  ·  {file.Date:dd MMM}  {time}";
    }
    static string Age(DateTime date)
    {
        var span = DateTime.Now - date;
        return span.TotalMinutes < 1 ? T("now", "ora") : span.TotalHours < 1 ? $"{(int)span.TotalMinutes} min" :
            span.TotalDays < 1 ? $"{(int)span.TotalHours} h" : date.ToString("dd MMM");
    }
    void CopyLast(int n)
    {
        var recent = Recent();
        if (n < 1 || n > recent.Length) return;
        CopyPaths(recent.Take(n));
    }
    IEnumerable<Command> Commands(int count, string q)
    {
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2 && (words[0].Equals("copy", StringComparison.OrdinalIgnoreCase) || words[0].Equals("copia", StringComparison.OrdinalIgnoreCase)))
        {
            if (words.Length == 2 && int.TryParse(words[1], out int n) && n > 0 && n <= count)
                yield return CopyCommand(n);
            yield break;
        }
        Command CopyCommand(int n) => new(n == 1 ? T("Copy latest path", "Copia ultimo percorso") : T($"Copy last {n} paths", $"Copia ultimi {n} percorsi"), "copy copia paths percorsi", "\uE8C8", n == 3 ? "Ctrl+3" : "", () => CopyLast(n));
        yield return new(T("Upload from clipboard", "Carica dagli appunti"), "upload clipboard appunti", "\uE77F", Store.Hotkey, () => { Dismiss(); app.Run("upload"); });
        if (count >= 3) yield return CopyCommand(3);
        yield return new(T("Start collection", "Avvia raccolta"), "collect raccolta", "\uE8FD", "Ctrl+G", ToggleCollection);
        yield return new(app.Annotating ? T("Cancel annotation", "Annulla annotazione") : T("Annotate", "Annota"), "annotate annota", "\uE70F", "Ctrl+E", () => { Dismiss(); app.ToggleEdit(); });
        yield return new(T("Upload files…", "Carica file…"), "files upload scegli", "\uE8E5", "Ctrl+O", ChooseFiles);
        if (count >= 2) yield return CopyCommand(2);
        if (count >= 5) yield return CopyCommand(5);
        yield return new(app.Paused ? T("Resume automatic upload", "Riprendi invio automatico") : T("Pause automatic upload", "Sospendi invio automatico"), app.Paused ? "resume riprendi" : "pause pausa", "\uE768", "Ctrl+P", () => { ResetQuery(); app.TogglePause(); });
        yield return new(T("Statistics", "Statistiche"), "stats statistics", "\uE9D2", "Ctrl+2", () => ChangePage(1));
        yield return new(T("Switch server", "Cambia server"), "server", "\uE968", "Ctrl+S", () => ChangePage(3));
        yield return new(T("Options", "Opzioni"), "options settings impostazioni", "\uE713", "Ctrl+,", () => ChangePage(2));
        yield return new(T("Server settings", "Impostazioni server"), "settings config", "\uE8B7", "", () => { Hide(); app.ShowSettings(); });
        yield return new(T("Keyboard shortcuts", "Scorciatoie"), "help shortcuts aiuto", "\uE765", "F1", () => ChangePage(4));
        yield return new(L("Open log"), "log", "\uE8A5", "Ctrl+L", () => { Hide(); app.OpenLog(); });
    }
    void ResetQuery() { query = ""; offset = cursor = 0; if (search != null) search.Clear(); }
    void RenderResults()
    {
        if (!InPalette || body.IsDisposed) return;
        hover.Cancel(); ++scrollId; movingList = false;
        body.SuspendLayout();
        Clear(body); entries.Clear();
        var recent = Recent();
        selected.RemoveWhere(path => !recent.Any(u => u.Remote == path));
        selecting = selected.Count != 0;
        var q = query.Trim();
        bool Match(string value) => value.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        var files = recent.Where(u => Match(Title(u)) || Match(u.Remote)).ToList();
        var commands = Commands(recent.Length, q).Where(c => Match(c.Title) || Match(c.Aliases) || q.StartsWith("copy ", StringComparison.OrdinalIgnoreCase) || q.StartsWith("copia ", StringComparison.OrdinalIgnoreCase)).ToList();
        int y = 0;
        stack = Add(new Panel { BackColor = Dark }, 0, 0, 350, 1, body);
        void Header(string title)
        {
            LabelAt(title.ToUpperInvariant(), 9, y + 3, 315, 23, Muted, 8, true, stack);
            y += 28;
        }
        if (selecting)
        {
            var copy = LabelAt(T($"Copy selected ({selected.Count})   ↵", $"Copia selezione ({selected.Count})   ↵"), 9, y + 3, 315, 23, Blue, 9, true, stack);
            copy.Cursor = Cursors.Hand;
            copy.Click += (_, _) => CopySelection();
            y += 28;
        }
        if (files.Count > 0)
        {
            if (!selecting) Header(T("Recent", "Recenti"));
            foreach (var file in files.Take(5)) { AddEntry(null, file, y); y += 44; }
        }
        if (commands.Count > 0)
        {
            Header(T("Actions", "Azioni"));
            foreach (var command in commands.Take(5)) { AddEntry(command, null, y); y += 38; }
        }
        if (files.Count > 5)
        {
            Header(T("Earlier", "Precedenti"));
            foreach (var file in files.Skip(5)) { AddEntry(null, file, y); y += 44; }
        }
        if (commands.Count > 5)
        {
            Header(T("More actions", "Altre azioni"));
            foreach (var command in commands.Skip(5)) { AddEntry(command, null, y); y += 38; }
        }
        if (entries.Count == 0)
        {
            var empty = LabelAt(T("No results", "Nessun risultato"), 12, 57, 326, 34, Muted, 11, false, stack);
            empty.TextAlign = ContentAlignment.MiddleCenter;
            string help = recent.Length > 0 ? T($"Try “copy 3” or “stats” · {recent.Length} recent uploads", $"Prova “copia 3” o “stats” · {recent.Length} caricamenti") : T("No uploads on this server", "Nessun caricamento su questo server");
            LabelAt(help, 8, 90, 334, 32, Muted, 9, false, stack).TextAlign = ContentAlignment.MiddleCenter;
        }
        stack.Height = Math.Max(body.Height, D(y + 5));
        cursor = Math.Clamp(cursor, 0, Math.Max(0, entries.Count - 1));
        if (entries.Count > 0) entries[cursor].Highlight(true);
        offset = Math.Clamp(offset, 0, stack.Height - body.Height); stack.Top = -offset;
        body.ResumeLayout(true);
    }

    void AddEntry(Command? command, Upload? file, int y)
    {
        int index = entries.Count;
        int height = file == null ? 37 : 43;
        var row = Add(new Panel { Cursor = Cursors.Hand, BackColor = Dark }, 0, y, 350, height, stack);
        Motion.Round(row, D(8));
        bool chosen = file != null && selected.Contains(file.Remote);
        PictureBox? pic = null;
        Button? imageButton = null;
        string label, shortcut;
        bool cached = false;
        string path = "";
        if (file != null)
        {
            label = Title(file); shortcut = Age(file.Date);
            path = resolve(file.Remote, false);
            string thumb = resolve(file.Remote, true);
            cached = File.Exists(path);
            pic = Add(new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Card }, 8, 6, 48, 31, row);
            Motion.Round(pic, D(5));
            if (File.Exists(thumb))
            {
                try
                {
                    if (!thumbnails.TryGetValue(thumb, out var image))
                        thumbnails[thumb] = image = Pictures.Decode(File.ReadAllBytes(thumb));
                    pic.Image = image;
                }
                catch (Exception e) { Log.Warn(e.Message); }
            }
            if (pic.Image == null)
            {
                pic.Font = new Font("Segoe MDL2 Assets", 11);
                pic.Paint += (_, e) => TextRenderer.DrawText(e.Graphics, "\uEB9F", pic.Font, pic.ClientRectangle, Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (cached || pic.Image != null) hover.Attach(this, pic, cached ? path : thumb);
            if (cached)
            {
                imageButton = Tool("\uEB9F", T("Copy image", "Copia immagine"), 239, 6, 29, () => CopyImage(path), false, row);
                imageButton.Visible = false;
            }
        }
        else
        {
            label = command!.Title; shortcut = command.Keys;
            var symbol = LabelAt(command.Symbol, 10, 0, 24, height, Muted, 11, false, row);
            symbol.Font = new Font("Segoe MDL2 Assets", 11);
        }
        var name = LabelAt(label, file == null ? 39 : 65, 0, file == null ? 194 : 172, height, Ink, 9.6f, true, row);
        var badge = LabelAt("", 250, (height - 22) / 2, 92, 22, Muted, 8.4f, false, row);
        badge.TextAlign = ContentAlignment.MiddleCenter;
        if (file != null) tips.SetToolTip(name, file.Remote + "\n" + file.Date.ToString("G") + "  ·  " + (cached ? ImageInfo(path) : T("Path only", "Solo percorso")));
        void Highlight(bool active)
        {
            if (row.IsDisposed) return;
            row.BackColor = active || chosen ? Accent : Dark;
            name.ForeColor = Ink;
            string text = active ? (file == null ? T("Run ↵", "Esegui ↵") : selecting ? (chosen ? T("Remove", "Escludi") : T("Select", "Seleziona")) : T("Copy ↵", "Copia ↵")) : chosen ? "✓" : shortcut;
            badge.Text = text;
            badge.Width = Math.Min(D(file == null ? 108 : 72), TextRenderer.MeasureText(text, badge.Font).Width + D(9));
            badge.Left = row.Width - badge.Width - D(9);
            badge.BackColor = active ? Dark : file == null && text.Length > 0 ? Card : row.BackColor;
            badge.ForeColor = active ? Ink : Muted;
            Motion.Round(badge, D(5));
            if (imageButton != null) { imageButton.Visible = active && !selecting; imageButton.BackColor = Accent; imageButton.Left = badge.Left - D(32); }
            name.Width = Math.Max(0, (imageButton != null && active && !selecting ? imageButton.Left : badge.Left) - name.Left - D(4));
        }
        void Run()
        {
            if (file == null) command!.Run();
            else if (selecting || ModifierKeys.HasFlag(Keys.Control)) SelectPath(file);
            else CopyPaths([file]);
        }
        row.AccessibleName = label;
        entries.Add(new(row, Run, Highlight, file, pic));
        Highlight(false);
        foreach (Control cell in row.Controls.Cast<Control>().Append(row))
        {
            cell.MouseEnter += (_, _) => { if (!movingList && !row.IsDisposed) PointAt(index); };
            if (cell == imageButton) continue;
            cell.Click += (_, _) =>
            {
                if (cell == pic && cached && !selecting && !ModifierKeys.HasFlag(Keys.Control)) Preview(path);
                else Run();
            };
        }
    }

    void PointAt(int index)
    {
        if (index == cursor || index < 0 || index >= entries.Count) return;
        if (cursor >= 0 && cursor < entries.Count) entries[cursor].Highlight(false);
        cursor = index; entries[index].Highlight(true);
    }
    void ScrollTo(int target)
    {
        if (stack is not { IsDisposed: false } list) return;
        offset = Math.Clamp(target, 0, list.Height - body.Height);
        hover.Cancel();
        int id = ++scrollId, start = list.Top;
        movingList = true;
        Motion.Animate(list, 120, t =>
        {
            if (id != scrollId || list.IsDisposed) return;
            list.Top = start + (int)Math.Round((-offset - start) * t);
            movingList = t < 1;
        });
    }
    void Navigate(int delta)
    {
        if (entries.Count == 0) return;
        hover.Cancel();
        int index = delta is 1 or -1 ? (cursor + delta + entries.Count) % entries.Count : Math.Clamp(cursor + delta, 0, entries.Count - 1);
        PointAt(index);
        var row = entries[index].Row;
        if (row.Top < offset) ScrollTo(index == 0 ? 0 : row.Top);
        else if (row.Bottom > offset + body.Height) ScrollTo(row.Bottom - body.Height);
    }
    void CopySelection() => CopyPaths(Recent().Where(u => selected.Contains(u.Remote)));
    bool keyboardPreview;
    bool HandlePaletteKey(Keys key)
    {
        if (!InPalette) return false;
        switch (key)
        {
            case Keys.Control | Keys.D3: CopyLast(3); return true;
            case Keys.Control | Keys.F: FocusQuery(); search?.SelectAll(); return true;
            case Keys.Control | Keys.A when query.Length == 0:
                cursor = offset = 0; selected.UnionWith(Recent().Select(u => u.Remote)); RenderResults(); return true;
            case Keys.Escape:
                if (hover.Visible && keyboardPreview) { hover.Cancel(); keyboardPreview = false; }
                else if (query.Length > 0) ResetQuery();
                else if (selecting) { selected.Clear(); RenderResults(); }
                else Hide();
                return true;
            case Keys.Up: Navigate(-1); return true;
            case Keys.Down: Navigate(1); return true;
            case Keys.PageDown: Navigate(7); return true;
            case Keys.PageUp: Navigate(-7); return true;
            case Keys.Enter:
                if (selecting && (entries.Count == 0 || entries[cursor].File != null)) CopySelection();
                else if (entries.Count > 0) entries[cursor].Run();
                return true;
            case Keys.Space when query.Length == 0 && entries.Count > 0 && entries[cursor].File is Upload item:
                if (keyboardPreview && hover.Visible) { hover.Cancel(); keyboardPreview = false; return true; }
                var path = resolve(item.Remote, false);
                if (!File.Exists(path)) path = resolve(item.Remote, true);
                if (File.Exists(path)) { hover.Show(this, entries[cursor].Picture!, path); keyboardPreview = true; }
                return true;
        }
        return false;
    }
}
