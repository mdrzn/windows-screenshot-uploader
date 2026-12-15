using static ScreenshotUploader.TrayApp;
using System.Buffers.Binary;

namespace ScreenshotUploader;

sealed partial class Dashboard
{
    string? dragPath;
    Panel? stack;
    Label? counter;
    int cursor = -1, scrollId, strip, lastCount;
    static string ImageInfo(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            Span<byte> header = stackalloc byte[24];
            stream.ReadExactly(header);
            int w = BinaryPrimitives.ReadInt32BigEndian(header[16..]);
            int h = BinaryPrimitives.ReadInt32BigEndian(header[20..]);
            return $"{w} × {h}  ·  {Features.Size(stream.Length)}";
        }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    void CountRows()
    {
        if (counter is { IsDisposed: false }) counter.Text = $"{offset + 1}–{Math.Min(offset + 4, Store.History.Count)}   /   {Store.History.Count}";
    }
    void ScrollTo(int target)
    {
        if (stack is not { IsDisposed: false } list) return;
        offset = Math.Clamp(target, 0, Math.Max(0, Store.History.Count - 4));
        CountRows();
        hover.Cancel();
        if (cursor >= 0 && (cursor < offset || cursor >= offset + 4)) { cursor = -1; RefreshRows(); return; }
        int id = ++scrollId, start = list.Top, end = -D(52 * offset);
        Motion.Animate(list, 145, t => { if (id == scrollId && !list.IsDisposed) list.Top = start + (int)Math.Round((end - start) * t); });
    }
    void Navigate(int delta)
    {
        if (app.Collecting) { MoveStrip(delta); return; }
        if (Store.History.Count == 0) return;
        cursor = cursor < 0 ? offset : Math.Clamp(cursor + delta, 0, Store.History.Count - 1);
        offset = Math.Clamp(offset, Math.Max(0, cursor - 3), cursor);
        RefreshRows();
    }

    void ToggleCollection()
    {
        bool finishing = app.Collecting;
        selecting = false; selected.Clear(); cursor = -1; strip = 0;
        app.ToggleBatch();
        if (finishing && !app.Collecting) Dismiss();
        else ChangePage(0);
    }
    void MoveStrip(int step)
    {
        int next = Math.Clamp(strip + step, 0, Math.Max(0, app.Paths.Count - 4));
        if (strip == next) return;
        strip = next; RefreshRows();
    }
    void Filmstrip()
    {
        var items = app.Paths;
        var count = items.Count;
        if (count > lastCount && strip >= lastCount - 4) strip = count - 4;
        lastCount = count;
        strip = Math.Clamp(strip, 0, Math.Max(0, count - 4));
        LabelAt(T($"Collecting  ·  {count}", $"Raccolta  ·  {count}"), 2, 3, 200, 30, Blue, 11, true, body);
        Tool("\uE76B", T("Previous", "Precedenti"), 236, 3, 32, () => MoveStrip(-1), false, body).Enabled = strip > 0;
        Tool("\uE76C", T("Next", "Successivi"), 274, 3, 32, () => MoveStrip(1), false, body).Enabled = strip + 4 < count;
        if (count == 0) LabelAt(T("Take screenshots or drop images here", "Cattura o trascina qui le immagini"), 8, 47, 298, 66, Muted, 10, false, body);
        for (int i = strip; i < Math.Min(count, strip + 4); i++)
        {
            int index = i;
            var path = items[index];
            var original = resolve(path, false);
            var thumb = resolve(path, true);
            var tile = Tile((i - strip) * 79, 40, 73, 91);
            var pic = Add(new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand }, 4, 4, 65, 52, tile);
            if (File.Exists(thumb))
            {
                try { pic.Image = Pictures.Decode(File.ReadAllBytes(thumb)); pic.Disposed += (_, _) => pic.Image?.Dispose(); }
                catch (Exception ex) { Log.Warn(ex.Message); }
            }
            if (pic.Image == null) pic.Paint += (_, e) => TextRenderer.DrawText(e.Graphics, "#" + (index + 1), Font, pic.ClientRectangle, Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            bool cached = File.Exists(original);
            if (cached || pic.Image != null) hover.Attach(this, pic, cached ? original : thumb);
            tips.SetToolTip(LabelAt((index + 1).ToString(), 5, 59, 19, 25, Blue, 8, true, tile), path);
            var edit = Tool("\uE70F", T("Annotate a copy", "Annota copia"), 20, 57, 26, () => Preview(original, path, true), false, tile);
            edit.Enabled = cached && app.CanAdjust;
            Tool("\uE711", T("Exclude path", "Escludi percorso"), 46, 57, 26, () => app.Adjust(path, null), false, tile).Enabled = app.CanAdjust;
            Point? origin = null;
            pic.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) origin = e.Location; };
            pic.MouseMove += (_, e) =>
            {
                if (origin is not Point p || e.Button != MouseButtons.Left || !app.CanAdjust || Math.Abs(p.X - e.X) + Math.Abs(p.Y - e.Y) < D(6)) return;
                origin = null; hover.Cancel();
                dragPath = path;
                try { pic.DoDragDrop(new DataObject("ScreenshotUploader.Item", "move"), DragDropEffects.Move); }
                finally { dragPath = null; }
            };
            pic.MouseUp += (_, e) => { if (origin != null && cached && e.Button == MouseButtons.Left) Preview(original, path); origin = null; };
            pic.AllowDrop = true;
            void Drag(object? _, DragEventArgs e)
            {
                if (dragPath != null && e.Data?.GetDataPresent("ScreenshotUploader.Item") == true) e.Effect = DragDropEffects.Move;
                else if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
            }
            pic.DragEnter += Drag;
            pic.DragDrop += (_, e) =>
            {
                if (dragPath is string moving)
                {
                    BeginInvoke(() => { if (!IsDisposed) app.Adjust(moving, path); });
                }
                else if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) app.Import(files);
            };
            pic.MouseClick += (_, e) =>
            {
                if (e.Button != MouseButtons.Right || !app.CanAdjust) return;
                var menu = new ContextMenuStrip();
                var left = index > 0 ? items[index - 1] : path;
                var right = index < count - 1 ? items[index + 1] : path;
                menu.Items.Add(T("Move left", "A sinistra"), null, (_, _) => app.Adjust(path, left)).Enabled = index > 0;
                menu.Items.Add(T("Move right", "A destra"), null, (_, _) => app.Adjust(path, right)).Enabled = index < count - 1;
                menu.Closed += (_, _) => { if (IsHandleCreated) BeginInvoke(menu.Dispose); else menu.Dispose(); };
                menu.Show(pic, e.Location);
            };
        }
        LabelAt(T("Drag to reorder · Originals stay on server", "Trascina per ordinare · Originali sul server"), 2, 135, 308, 31, Muted, 8.5f, false, body);
        Btn(T("Cancel", "Annulla"), 0, 176, 88, () => app.CancelBatch(), false, body).Enabled = app.CanAdjust;
        Tool("\uE710", T("Add files", "Aggiungi file"), 97, 178, 38, ChooseFiles, false, body);
        Btn(T($"Copy paths ({count})", $"Copia percorsi ({count})"), 145, 176, 165, ToggleCollection, true, body).Enabled = count > 0 && app.CanAdjust;
    }
}
