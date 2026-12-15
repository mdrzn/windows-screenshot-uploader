using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
namespace ScreenshotUploader;

static class Checks
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowStation(string name, uint flags, uint access, IntPtr security);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetProcessWindowStation(IntPtr station);
    static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
        Console.WriteLine("OK " + name);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--ssh-test"))
        {
            Store.Load();
            var server = Store.ActiveServer!.Clone();
            server.Path = "/tmp/suu-check-" + Guid.NewGuid().ToString("N");
            return CheckSsh(server).GetAwaiter().GetResult();
        }
        Store.Demo = true;
        PaletteTheme.Light = args.Contains("--light");
        if (args.Contains("--isolated"))
        {
            var station = CreateWindowStation("suu" + Guid.NewGuid().ToString("N"), 0, 0xF037F, IntPtr.Zero);
            Check(station != IntPtr.Zero && SetProcessWindowStation(station), "private clipboard station");
            using var handle = new MessageWindow();
            using var b = new Bitmap(48, 24);
            using (var g = Graphics.FromImage(b)) g.Clear(Color.SkyBlue);
            var png = Pictures.Encode(b);
            Check(Clip.SetText(handle.Handle, "/tmp/example.png", png), "set text and image");
            Check(Clipboard.GetText() == "/tmp/example.png" && Clipboard.ContainsImage() && Clipboard.ContainsData("PNG") && Clip.IsOwn && !Clip.HasImage, "dual formats and self suppression");
            var seq = Clip.Sequence;
            string[] paths = ["/tmp/a.png", "/tmp/b.png", "/tmp/c.png"];
            Check(Clip.SetText(handle.Handle, string.Join("\r\n", paths), null, seq) && Clipboard.GetText().Split("\r\n").SequenceEqual(paths) && !Clipboard.ContainsImage(), "collection text only");
            Check(!Clip.SetText(handle.Handle, "stale", null, seq), "stale writer rejected");
            CheckClipboardSpeed(handle.Handle, 960, 540, 3);
            if (args.Contains("--benchmark"))
            {
                CheckClipboardSpeed(handle.Handle, 3840, 2160, 5);
                CheckClipboardSpeed(handle.Handle, 7680, 4320, 5);
            }
            return 0;
        }
        var isolate = CreateWindowStation("suu-ui-" + Guid.NewGuid().ToString("N"), 0, 0xF037F, IntPtr.Zero);
        Check(isolate != IntPtr.Zero && SetProcessWindowStation(isolate), "test-only station");
        ApplicationConfiguration.Initialize();
        if (args.Length == 2 && args[0] == "--soak") return Soak(int.Parse(args[1]));
        Italian = !args.Contains("--english");
        using var img = new Bitmap(3000, 300);
        using (var g = Graphics.FromImage(img)) g.Clear(Color.Orange);
        var original = Pictures.Encode(img);
        Check(Pictures.Optimize(original, 0) == original, "original");
        Check(Pictures.Optimize(original, 1).Length <= original.Length, "smart");
        using var reduced = Pictures.Decode(Pictures.Optimize(original, 2));
        Check(reduced.Size == new Size(2560, 256), "AI resize");
        var s = new Server { Host = "demo", Path = "/tmp" };
        var r = new Receipt(Features.Key(s), "/tmp/" + Uploader.NewName(), new string('F', 64), DateTime.UtcNow.AddDays(-3));
        var f = Features.Current;
        f.Files.Add(r);
        Check(!f.Due(s, 0).Any() && f.Due(s, 1).Count() == 1 && !f.Due(s, 7).Any(), "retention age and disabled");
        Check(!Uploader.ValidReceipt(r with { Remote = "/tmp/example.png" }) && !Uploader.ValidReceipt(r with { Digest = "bad" }), "unmanaged paths and invalid hashes");
        s.Host = "other";
        Check(!f.Due(s, 1).Any(), "different server");
        using var app = new TrayApp();
        app.Run("pause"); Application.DoEvents();
        Check(app.Paused, "start paused");
        app.ToggleBatch();
        Check(!app.Paused, "temporary collection while paused");
        var binding = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var collection = (List<string>)typeof(TrayApp).GetField("batch", binding)!.GetValue(app)!;
        var submit = typeof(TrayApp).GetMethod("Submit", binding)!;
        var uploads = Enumerable.Range(0, 3).Select(i => (Task)submit.Invoke(app, [original, null, (uint)i, false, false, collection, null])!).ToArray();
        var wait = Stopwatch.StartNew();
        while (uploads.Any(t => !t.IsCompleted) && wait.ElapsedMilliseconds < 8000) { Application.DoEvents(); Thread.Sleep(10); }
        Check(collection.Count == 3 && collection.SequenceEqual(Store.History.Take(3).Reverse().Select(u => u.Remote)), "three queued uploads in capture order");
        var ordered = collection.ToArray();
        app.Adjust(ordered[0], ordered[2]);
        Check(collection.SequenceEqual(new[] { ordered[1], ordered[2], ordered[0] }), "reorder collection");
        app.Adjust(ordered[1], null);
        Check(collection.Count == 2 && Store.History.Any(u => u.Remote == ordered[1]), "exclude keeps history");
        app.ToggleBatch();
        Check(app.Paused, "restore pause after collection");
        CheckEditor(args.Contains("--benchmark"));
        for (int i = 0; i < Store.History.Count; i++)
            Store.History[i] = Store.History[i] with { Date = DateTime.Now.AddMinutes(-11 * i) };
        using var panel = new Dashboard(app, (key, thumb) =>
        {
            int index = Store.History.FindIndex(u => u.Remote == key);
            if (app.Collecting && index == 2) index = 0;
            return index is 0 or 1 ? $"fixture{index}{(thumb ? ".thumb" : "")}.png" : "";
        });
        panel.RefreshRows();
        panel.Opacity = 0;
        typeof(TrayApp).GetField("panel", binding)!.SetValue(app, panel);
        var icon = (NotifyIcon)typeof(TrayApp).GetField("tray", binding)!.GetValue(app)!;
        Check(icon.ContextMenuStrip == null, "no classic tray menu");
        foreach (var mouse in new[] { MouseButtons.Left, MouseButtons.Right })
        {
            panel.Hide();
            typeof(NotifyIcon).GetMethod("OnMouseUp", binding)!.Invoke(icon, [new MouseEventArgs(mouse, 1, 0, 0, 0)]);
            Check(panel.Visible, mouse + " opens the shared dashboard");
        }
        using (var outside = new Form { ShowInTaskbar = false, Opacity = 0 })
        {
            void Pin() => panel.Controls.OfType<Button>().Single(b => b.AccessibleName is "Pin" or "Fissa" or "Unpin" or "Sblocca").PerformClick();
            outside.Show();
            outside.Activate();
            Application.DoEvents();
            Check(!panel.Visible, "outside focus closes dashboard");
            app.OpenPanel();
            Pin();
            outside.Activate();
            Application.DoEvents();
            Check(panel.Pinned && panel.Visible, "pinned dashboard survives outside focus");
            panel.Activate();
            Pin();
            outside.Activate();
            Application.DoEvents();
            Check(!panel.Pinned && !panel.Visible, "unpin restores dismissal");
        }
        app.OpenPanel();
        var picker = panel.Controls.OfType<Button>().Single(b => b.Text.StartsWith(app.ActiveLabel));
        picker.PerformClick();
        Check(panel.Controls.Find("ServerList", true).Length == 1, "server picker");
        panel.Update();
        foreach (var tab in Italian ? new[] { "Cronologia", "Statistiche", "Opzioni" } : new[] { "History", "Statistics", "Options" })
        {
            SendKey(panel, Keys.Control | (tab switch { "Cronologia" or "History" => Keys.D1, "Statistics" or "Statistiche" => Keys.D2, _ => Keys.Oemcomma }));
            if (tab is "History" or "Cronologia") CheckRowPreview(panel);
            using var bmp = new Bitmap(panel.Width, panel.Height);
            panel.DrawToBitmap(bmp, panel.ClientRectangle);
            bmp.Save(tab + ".png", System.Drawing.Imaging.ImageFormat.Png);
        }
        TestHover(panel, original);
        TrayInteraction(panel, app);
        app.ToggleBatch();
        var film = (List<string>)app.Paths;
        film.AddRange(Store.History.Take(3).Reverse().Select(u => u.Remote));
        panel.RefreshRows();
        using (var rendered = new Bitmap(panel.Width, panel.Height))
        {
            panel.DrawToBitmap(rendered, panel.ClientRectangle);
            rendered.Save("collection.png", System.Drawing.Imaging.ImageFormat.Png);
        }
        app.CancelBatch();
        Check(app.Paused && !app.Collecting, "cancel collection restores manual mode");
        using (var setup = new SettingsForm(app) { Opacity = 0 })
        {
            setup.Show(); Application.DoEvents();
            using var bitmap = new Bitmap(setup.Width, setup.Height);
            setup.DrawToBitmap(bitmap, new Rectangle(Point.Empty, setup.Size));
            bitmap.Save("setup.png", System.Drawing.Imaging.ImageFormat.Png);
            setup.Close();
        }
        using var editor = new Editor(original);
        using var toast = new Toast("Upload complete", "Demo · 16 KB · 0.4s · Copied", false, null, File.ReadAllBytes("fixture0.thumb.png"));
        panel.Show(); toast.Opacity = 0; toast.Show(); Application.DoEvents();
        using (var shot = new Bitmap(toast.Width, toast.Height))
        {
            toast.DrawToBitmap(shot, toast.ClientRectangle);
            shot.Save("toast.png", System.Drawing.Imaging.ImageFormat.Png);
        }
        Check(panel.Visible && toast.Visible, "toast leaves dashboard open");
        toast.Close();
        bool retried = false;
        using var failed = new Toast("Upload failed", "Connection interrupted", true, null, null, () => retried = true) { Opacity = 0 };
        failed.Show();
        failed.Controls.OfType<Button>().Single().PerformClick();
        Check(retried && !failed.Visible, "explicit retry closes failed toast");
        return 0;
    }
    static void SendKey(Control target, Keys key)
    {
        var fn = target.GetType().GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        fn.Invoke(target, [new Message(), key]);
    }
    static void TrayInteraction(Dashboard panel, TrayApp app)
    {
        SendKey(panel, Keys.Control | Keys.D1);
        var search = panel.Controls.OfType<TextBox>().Single();
        search.Text = "stats";
        Check(panel.Controls.Find("ServerList", true).Length == 0, "search keeps the panel open");
        SendKey(panel, Keys.Enter);
        Check(panel.Controls.OfType<Label>().Any(l => l.Text is "Statistics" or "Statistiche"), "stats command");
        SendKey(panel, Keys.Escape);
        search = panel.Controls.OfType<TextBox>().Single();
        Store.History.Add(new Upload("/hiddenfile.png", "Staging", DateTime.Now));
        search.Text = "hiddenfile";
        Check(Descendants(panel).Any(x => x.Text is "No results" or "Nessun risultato"), "hide other server history");
        Store.History.RemoveAt(Store.History.Count - 1);
        search.Text = "copy 7";
        Check(Descendants(panel).Any(x => x.Text is "Copy last 7 paths" or "Copia ultimi 7 percorsi"), "copy N command");
        search.Text = "copy 9";
        Check(Descendants(panel).Any(x => x.Text is "No results" or "Nessun risultato"), "unavailable count refused");
        SendKey(panel, Keys.Escape);
        Check(search.Text == "", "escape clears query");
        SendKey(panel, Keys.Down);
        Check((int)typeof(Dashboard).GetField("cursor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(panel)! == 1, "keyboard history navigation");
        SendKey(panel, Keys.PageDown);
        Check((int)typeof(Dashboard).GetField("offset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(panel)! > 0, "scroll to actions");
        SendKey(panel, Keys.Control | Keys.A);
        Check(Descendants(panel).Any(x => x.Text.StartsWith("Copy selected (") || x.Text.StartsWith("Copia selezione (")), "select all returns to copy header");
        Check((int)typeof(Dashboard).GetField("offset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(panel)! == 0, "selection visible after scrolling");
        SendKey(panel, Keys.Escape);
        static IEnumerable<Control> Descendants(Control c) => c.Controls.Cast<Control>().SelectMany(k => Descendants(k).Prepend(k));
        SendKey(panel, Keys.F1);
        Check(panel.Controls.OfType<Label>().Any(l => l.Text is "Shortcuts" or "Scorciatoie"), "shortcut help");
        SendKey(panel, Keys.Escape);
        var control = panel.Controls.OfType<ToggleSwitch>().Single();
        control.Checked = true;
        Check(!app.Paused, "automatic upload toggle resumes");
        panel.Controls.OfType<ToggleSwitch>().Single().Checked = false;
        Check(app.Paused, "automatic upload toggle pauses");
    }
    static void CheckClipboardSpeed(IntPtr owner, int width, int height, int rounds)
    {
        byte[] png;
        using (var bitmap = new Bitmap(width, height))
        {
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(43, 54, 76));
                for (int i = 0; i < width; i += 100)
                    g.FillRectangle(i % 200 == 0 ? Brushes.SkyBlue : Brushes.MediumPurple, i, i % 370, 88, height - i % 600);
            }
            png = Pictures.Encode(bitmap);
        }
        List<double> synchronous = [], publish = [], preparation = [];
        for (int i = 0; i < rounds; i++)
        {
            var clock = Stopwatch.StartNew();
            if (!Clip.SetText(owner, "/test/synchronous", png)) throw new Exception("synchronous copy");
            synchronous.Add(clock.Elapsed.TotalMilliseconds);
            var expected = Clip.Sequence;
            clock.Restart();
            using var prepared = Task.Run(() => new Clip.Prepared(png, true, true)).GetAwaiter().GetResult();
            preparation.Add(clock.Elapsed.TotalMilliseconds);
            clock.Restart();
            if (!Clip.SetText(owner, "/test/async", png, expected, prepared)) throw new Exception("prepared copy");
            publish.Add(clock.Elapsed.TotalMilliseconds);
            if (!Clipboard.ContainsImage() || prepared.Thumb == null || Clipboard.GetText() != "/test/async") throw new Exception("async data");
            if (Clip.ReadImage(owner) != null || Clip.ReadImage(owner, manual: true) is not byte[] manual || manual.Length < png.Length) throw new Exception("manual read");
        }
        double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
        Console.WriteLine($"{width}x{height}, {rounds} rounds: sync {Median(synchronous):F2}ms, prepared publish {Median(publish):F2}ms, worker {Median(preparation):F2}ms");
        Clip.SetText(owner, "done");
    }

    static void CheckRowPreview(Dashboard panel)
    {
        static IEnumerable<Control> Children(Control c) => c.Controls.Cast<Control>().SelectMany(k => Children(k).Prepend(k));
        var pics = Children(panel).OfType<PictureBox>().Where(p => p.Image != null).OrderBy(p => p.PointToScreen(Point.Empty).Y).ToList();
        Check(pics.Count == 2, "two cached previews and path-only history");
        static void Mouse(Control c, string name) => typeof(Control).GetMethod("OnMouse" + name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(c, [EventArgs.Empty]);
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        for (int i = 0; i < 25; i++)
        {
            Mouse(pics[i % 2], "Enter"); Mouse(pics[i % 2], "Leave");
        }
        Mouse(pics[0], "Enter");
        var timer = Stopwatch.StartNew();
        while (!panel.OwnedForms.OfType<PeekWindow>().Any(w => w.Loaded) && timer.ElapsedMilliseconds < 3000) { Application.DoEvents(); Thread.Sleep(6); }
        var popup = panel.OwnedForms.OfType<PeekWindow>().Single();
        Check(popup.Loaded && panel.Visible, "only last thumbnail opens after rapid crossings");
        using var bmp = new Bitmap(panel.Width + popup.Width + 10, Math.Max(panel.Height, popup.Height));
        using (var g = Graphics.FromImage(bmp)) g.Clear(PaletteTheme.Light ? Color.FromArgb(224, 230, 246) : Color.FromArgb(43, 50, 62));
        popup.DrawToBitmap(bmp, new Rectangle(0, (bmp.Height - popup.Height) / 2, popup.Width, popup.Height));
        panel.DrawToBitmap(bmp, new Rectangle(bmp.Width - panel.Width, 0, panel.Width, panel.Height));
        // DrawToBitmap does not include the mouse pointer.
        var thumb = panel.PointToClient(pics[0].PointToScreen(Point.Empty));
        using (var g = Graphics.FromImage(bmp))
        {
            g.TranslateTransform(bmp.Width - panel.Width + thumb.X + pics[0].Width / 2, thumb.Y + pics[0].Height / 2);
            g.ScaleTransform(panel.DeviceDpi / 96f, panel.DeviceDpi / 96f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Point[] pointer = [new(0, 0), new(1, 21), new(6, 16), new(11, 25), new(15, 23), new(10, 14), new(18, 14)];
            g.FillPolygon(Brushes.White, pointer);
            g.DrawPolygon(Pens.Black, pointer);
        }
        bmp.Save(PaletteTheme.Light ? "preview-light.png" : "preview.png", System.Drawing.Imaging.ImageFormat.Png);
        popup.Magnify(true, new PointF(.38f, .69f));
        using var zoom = new Bitmap(popup.Width, popup.Height);
        popup.DrawToBitmap(zoom, popup.ClientRectangle);
        zoom.Save("detail.png", System.Drawing.Imaging.ImageFormat.Png);
        Mouse(pics[0], "Leave");
        Check(popup.IsDisposed, "leaving thumbnail disposes preview");
    }
    static void CheckEditor(bool benchmark)
    {
        foreach (var dpi in new[] { 96, 120, 144, 192 })
            foreach (var area in new[] { new Rectangle(-1920, 48, 1920, 1032), new Rectangle(0, 0, 1366, 720), new Rectangle(0, 60, 7680, 4260) })
                foreach (var size in new[] { new Size(90, 60), new Size(7680, 4320), new Size(700, 3000) })
                {
                    var bounds = Editor.WindowBounds(area, size, dpi, false);
                    if (!area.Contains(bounds) || bounds.Width >= area.Width || bounds.Height >= area.Height) throw new Exception("editor exceeds work area");
                }
        Check(true, "windowed layout across display sizes and DPI");
        var view = new ImageView(new Size(7680, 4320));
        view.Resize(new Size(960, 540));
        var spot = new PointF(343, 222);
        var original = view.ToImage(spot);
        view.Zoom(.8f, spot);
        var pos = view.ToScreen(original);
        Check(Math.Abs(pos.X - spot.X) < .01 && Math.Abs(pos.Y - spot.Y) < .01, "zoom anchored at cursor");
        view.Move(new PointF(-100000, 100000));
        Check(view.Origin.Y == 0 && Math.Abs(view.Origin.X + 7680 * .8f - 960) < .01, "pan limits");
        var mask = new Mark(ToolKind.Cover, new PointF(235.2f, 195.1f), new PointF(52.6f, 40.5f), Color.Red, 3);
        var history = new MarkHistory();
        history.Change(0, mask);
        history.Change(0, mask.Shifted(new PointF(25, 10), new Size(640, 480)));
        history.Undo(); Check(history.Items.Single() == mask, "undo move");
        history.Redo(); Check(history.Items.Single().A.X > 250, "redo move");
        history.Change(0, null); history.Undo(); history.Undo();
        history.Change(1, mask with { Tool = ToolKind.Step, Label = "1" });
        Check(!history.CanRedo && history.NextStep == 2, "new edit invalidates redo");
        using var img = new Bitmap(980, 540);
        using (var g = Graphics.FromImage(img))
        {
            // Self-contained Windows Terminal example. No shell or user data involved.
            g.Clear(Color.FromArgb(12, 12, 12));
            using var bar = new SolidBrush(Color.FromArgb(39, 39, 39));
            using var tab = new SolidBrush(Color.FromArgb(12, 12, 12));
            using var title = new Font("Segoe UI", 21, GraphicsUnit.Pixel);
            using var mono = new Font("Cascadia Mono", 26, GraphicsUnit.Pixel);
            g.FillRectangle(bar, 0, 0, img.Width, 62);
            g.FillRectangle(tab, 12, 10, 315, 52);
            g.FillRectangle(Brushes.RoyalBlue, 32, 24, 32, 24);
            g.DrawString(">_", title, Brushes.White, 31, 19);
            g.DrawString("PowerShell", title, Brushes.White, 76, 20);
            g.DrawString("×       +    ⌄", title, Brushes.WhiteSmoke, 281, 19);
            g.DrawString("─       □       ×", title, Brushes.WhiteSmoke, 814, 17);
            void Line(int y, string value, Brush color) => g.DrawString(value, mono, color, 31, y);
            Line(92, "PowerShell 7", Brushes.WhiteSmoke);
            Line(158, @"PS C:\Projects\demo> git status", Brushes.WhiteSmoke);
            Line(201, "On branch main", Brushes.WhiteSmoke);
            Line(256, "Changes not staged for commit:", Brushes.WhiteSmoke);
            Line(311, "    modified:   README.md", Brushes.Salmon);
            Line(354, "    modified:   src/app.ts", Brushes.Salmon);
            Line(443, @"PS C:\Projects\demo> ", Brushes.WhiteSmoke);
            g.FillRectangle(Brushes.WhiteSmoke, 348, 449, 3, 29);
        }
        var png = Pictures.Encode(img);
        var modified = Editor.Flatten(img, [mask]);
        using (var output = Pictures.Decode(modified))
        {
            Check(output.Size == img.Size && output.GetPixel(52, 40).ToArgb() == Color.Black.ToArgb() &&
                output.GetPixel(235, 195).ToArgb() == Color.Black.ToArgb() && output.GetPixel(236, 196) == img.GetPixel(236, 196), "opaque mask, original resolution and unchanged surroundings");
        }
        using var editor = new Editor(png);
        Check(editor.WindowState == FormWindowState.Normal, "normal editor window");
        editor.History.Change(0, new(ToolKind.Box, new(274, 350), new(460, 396), Color.DeepSkyBlue, 4));
        editor.History.Change(1, new(ToolKind.Arrow, new(650, 276), new(472, 371), Color.DeepSkyBlue, 5));
        editor.History.Change(2, new(ToolKind.Step, new(651, 236), new(701, 286), Color.DeepSkyBlue, 3, "1"));
        editor.History.Change(3, new(ToolKind.Highlight, new(358, 156), new(527, 195), Color.Gold, 3));
        for (int i = 0; i < 2; i++)
        {
            var bytes = i == 1 ? Editor.Flatten(img, editor.History.Items) : png;
            File.WriteAllBytes($"fixture{i}.png", bytes);
            using var shot = Pictures.Decode(bytes);
            using var thumb = Pictures.Scale(shot, 180);
            File.WriteAllBytes($"fixture{i}.thumb.png", Pictures.Encode(thumb));
        }
        editor.SetTool(ToolKind.Box);
        editor.PerformLayout();
        editor.Opacity = 0; editor.Show(); editor.Update();
        using var screenshot = new Bitmap(editor.Width, editor.Height);
        editor.DrawToBitmap(screenshot, new Rectangle(Point.Empty, editor.Size));
        screenshot.Save("editor.png", System.Drawing.Imaging.ImageFormat.Png);
        void Drag(string name, int x, int y)
        {
            var p = Point.Round(editor.View.ToScreen(new Point(x, y)));
            typeof(Control).GetMethod("OnMouse" + name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(editor.Surface, [new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0)]);
        }
        Drag("Down", 100, 110); Drag("Move", 280, 180); Drag("Up", 280, 180);
        Check(editor.History.Items.Count == 5 && editor.History.Items.Last().Tool == ToolKind.Box, "editor drag commits one box");
        SendKey(editor, Keys.Control | Keys.Z);
        Check(editor.History.Items.Count == 4, "undo via keyboard");
        SendKey(editor, Keys.Control | Keys.Y);
        SendKey(editor, Keys.T);
        Drag("Down", 220, 80);
        editor.Surface.Controls.OfType<TextBox>().Single().Text = "release";
        SendKey(editor, Keys.Enter);
        Check(editor.History.Items.Count == 6 && editor.History.Items.Last().Label == "release", "redo and text via keyboard");
        Drag("Down", 226, 87);
        editor.Surface.Controls.OfType<TextBox>().Single().Text = "build";
        SendKey(editor, Keys.Enter);
        Check(editor.History.Items.Count == 6 && editor.History.Items.Last().Label == "build", "edit text in place");
        SendKey(editor, Keys.V);
        Drag("Down", 226, 87); Drag("Up", 226, 87);
        SendKey(editor, Keys.Control | Keys.D);
        Check(editor.History.Items.Count == 7, "duplicate selected text");
        SendKey(editor, Keys.Delete);
        Check(editor.History.Items.Count == 6, "delete duplicate");
        editor.Close();
        Check(editor.Result == null, "close discards draft");
        if (benchmark)
        {
            var large = new Bitmap(7680, 4320);
            using (var g = Graphics.FromImage(large)) g.DrawImage(img, new Rectangle(Point.Empty, large.Size));
            using var big = new Editor(large);
            big.Opacity = 0; big.Show(); big.Update();
            var surface = big.Surface;
            using var dest = new Bitmap(surface.Width, surface.Height);
            var frames = new List<double>();
            for (int j = 0; j < 45; j++)
            {
                var watch = Stopwatch.StartNew();
                surface.DrawToBitmap(dest, surface.ClientRectangle);
                frames.Add(watch.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"8k {surface.Size} first measured {frames[0]:F2}ms median {frames.Order().ElementAt(22):F2}ms");
            big.Close();
        }
        using var confirm = new Editor(png) { Opacity = 0 };
        confirm.History.Change(0, mask);
        // A private window station cannot run a modal dialog. Pump the same delivery path.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        confirm.Show();
        SendKey(confirm, Keys.Control | Keys.Enter);
        var timeout = Stopwatch.StartNew();
        while (confirm.DialogResult == DialogResult.None && timeout.ElapsedMilliseconds < 8000) { Application.DoEvents(); Thread.Sleep(6); }
        Check(confirm.DialogResult == DialogResult.OK && confirm.Result != null, "explicit export");
        confirm.Close();
        using (var exported = Pictures.Decode(confirm.Result!)) Check(exported.GetPixel(66, 88).ToArgb() == Color.Black.ToArgb(), "export contains blackout");
        using var viewer = new Editor(png, true);
        Check(viewer.WindowState == FormWindowState.Normal && viewer.Result == null, "preview does not upload");
    }

    static int Soak(int seconds)
    {
        Store.Demo = true;
        using var timer = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        using var proc = Process.GetCurrentProcess();
        using var image = new Bitmap(3840, 2160);
        using (var g = Graphics.FromImage(image)) { g.Clear(Color.MidnightBlue); g.DrawLine(Pens.Aqua, 30, 50, 3180, 1650); }
        var png = Pictures.Encode(image);
        var path = Path.Combine(Environment.CurrentDirectory, "suu-synthetic.png");
        File.WriteAllBytes(path, png);
        int loops = 0;
        var start = Stopwatch.StartNew();
        var times = new List<double>();
        int baseline = 0;
        try
        {
            do
            {
                var watch = Stopwatch.StartNew();
                var (preview, pixels) = HoverPreview.Read(path, new Size(840, 650), CancellationToken.None);
                using (preview)
                {
                    if (preview.Width != 840 || pixels != image.Size) throw new Exception("preview");
                }
                times.Add(watch.Elapsed.TotalMilliseconds);
                using (var editor = new Editor(png))
                {
                    editor.View.Resize(new Size(1120, 700));
                    editor.View.Zoom(1, new Point(320, 270));
                    editor.History.Change(0, new(ToolKind.Box, new Point(100, 300), new Point(470, 600), Color.Gold, 6));
                    editor.History.Undo();
                    editor.History.Redo();
                    using var render = new Bitmap(editor.Width, editor.Height);
                    editor.DrawToBitmap(render, editor.ClientRectangle);
                }
                if (loops % 10 == 0)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); proc.Refresh();
                    int objects = GetGuiResources(proc.Handle, 0);
                    if (loops == 0) baseline = objects;
                    Console.WriteLine($"{start.Elapsed.TotalSeconds:F0}s {loops + 1} iterations GDI {objects} handles {proc.HandleCount} private {proc.PrivateMemorySize64 / 1048576} MiB mean preview {times.Average():F1}ms");
                    if (objects > baseline + 40) throw new Exception("GDI growth");
                }
                loops++;
            } while (!timer.Token.WaitHandle.WaitOne(5000));
            Console.WriteLine($"PASS {loops} iterations, median {times.Order().ElementAt(loops / 2):F1}ms p95 {times.Order().ElementAt((int)(loops * .95)):F1}ms");
        }
        finally { File.Delete(path); }
        return 0;
    }
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int flags);

    static void TestHover(Form panel, byte[] png)
    {
        foreach (int dpi in new[] { 96, 120, 144, 192 })
            foreach (var area in new[] { new Rectangle(-1920, 48, 1920, 1032), new Rectangle(0, 0, 1366, 720), new Rectangle(0, 60, 3840, 2100) })
                foreach (int side in new[] { 0, 1 })
                {
                    int width = 368 * dpi / 96;
                    var bounds = new Rectangle(side == 0 ? area.Left : area.Right - width, area.Top, width, Math.Min(488 * dpi / 96, area.Height));
                    var space = PeekWindow.Space(area, bounds, dpi);
                    var expected = PeekWindow.Fit(new Size(7680, 4320), space, 1);
                    var size = expected + new Size(20 * dpi / 96, 44 * dpi / 96);
                    var box = PeekWindow.Position(area, bounds, bounds, size, dpi);
                    if (!area.Contains(box) || box.IntersectsWith(bounds)) throw new Exception("preview outside working area");
                }
        Check(true, "preview placement at 4 DPI scales, left/right, negative coordinates");
        File.WriteAllBytes("sample.png", png);
        var (small, pixels) = HoverPreview.Read("sample.png", new Size(560, 438), CancellationToken.None);
        using (small) Check(pixels.Width == 3000 && small.Width == 560 && small.Height == 56, "preview aspect and downsampling");
        using var hover = new HoverPreview();
        using var thumb = new PictureBox();
        panel.Controls.Add(thumb);
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        hover.Show(panel, thumb, "sample.png");
        hover.Cancel();
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 250) { Application.DoEvents(); Thread.Sleep(8); }
        Check(!hover.Visible, "cancelled hover cannot resurface");
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        hover.Show(panel, thumb, "sample.png");
        timer.Restart();
        while (!hover.Loaded && timer.ElapsedMilliseconds < 2500) { Application.DoEvents(); Thread.Sleep(6); }
        Check(hover.Loaded && hover.Visible && panel.Visible, "hover shows decoded image without hiding dashboard");
        var peek = panel.OwnedForms.OfType<PeekWindow>().Single();
        Check(!panel.Bounds.IntersectsWith(peek.Bounds), "popup clear of history");
        hover.Cancel(); Check(!hover.Visible && panel.OwnedForms.Length == 0, "hover releases window");
        panel.Controls.Remove(thumb);
        File.Delete("sample.png");
    }

    static async Task<int> CheckSsh(Server server)
    {
        if (server.Port != null || server.IdentityFile != null || server.Target.StartsWith("-")) throw new InvalidOperationException("Requires default SSH configuration");
        var times = new List<long>();
        var paths = new List<string>();
        var sessionField = typeof(Uploader).GetField("session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        object? first = null;
        var digest = "";
        using var b = new Bitmap(480, 240);
        for (int i = 0; i < 3; i++)
        {
            using (var g = Graphics.FromImage(b)) g.Clear(Color.FromArgb(30 + i, 100, 150));
            var png = Pictures.Encode(b);
            digest = Convert.ToHexString(SHA256.HashData(png));
            var watch = Stopwatch.StartNew();
            var path = await Uploader.Upload(server, png, Uploader.NewName());
            times.Add(watch.ElapsedMilliseconds);
            first ??= sessionField.GetValue(null); Check(first != null && ReferenceEquals(first, sessionField.GetValue(null)), "SSH session reused");
            paths.Add(path);
            Check(path.StartsWith(server.Path + "/"), "test destination");
            var receipt = new Receipt(Features.Key(server), path, digest, DateTime.UtcNow);
            if (i == 0) Check(!await Uploader.Remove(server, receipt with { Digest = new string('0', 64) }), "digest mismatch refused");
            Check(await Uploader.Remove(server, receipt), "remove exact test upload");
        }
        Console.WriteLine("Repeated upload timing");
        Check(paths.Distinct().Count() == 3, "unique paths");
        Console.WriteLine(string.Join(" ms, ", times) + " ms");
        Uploader.Disconnect();
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe")) { UseShellExecute = false };
        foreach (var arg in new[] { "-T", "-o", "BatchMode=yes", server.Target, "rmdir -- " + server.Path }) psi.ArgumentList.Add(arg);
        using var p = Process.Start(psi)!;
        await p.WaitForExitAsync();
        return p.ExitCode;
    }
}
