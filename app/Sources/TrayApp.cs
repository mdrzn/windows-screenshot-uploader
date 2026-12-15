// L'app nella tray: immagine nuova negli appunti -> upload -> il percorso remoto prende il suo posto.
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace ScreenshotUploader;

enum State { Ready, Uploading, Paused, Error }

sealed class TrayApp : ApplicationContext
{
    readonly SynchronizationContext ui;
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu = new() { ShowItemToolTips = true };
    readonly MessageWindow window = new();
    readonly System.Windows.Forms.Timer settle = new() { Interval = 115 };

    readonly Dictionary<State, Icon> icons = [];
    SettingsForm? settings;
    bool paused;
    int busy;
    string? lastError;
    uint lastSequence;
    public State State => busy > 0 ? State.Uploading : paused ? State.Paused : lastError != null ? State.Error : State.Ready;

    public TrayApp()
    {
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        ui = SynchronizationContext.Current!;
        Store.Load();
        foreach (var s in Enum.GetValues<State>()) icons[s] = Icons.Tray(s);

        // all'avvio non si carica quello che e' gia' negli appunti: conta solo cio' che cambia da adesso
        lastSequence = Clip.Sequence;
        window.ClipboardChanged += () =>
        {
            // alcune app (Strumento di cattura…) scrivono gli appunti in piu' passaggi: si legge quando si calmano
            if (paused && !annotate || editing || Store.Demo) return;
            settle.Stop();
            settle.Start();
        };
        settle.Tick += (_, _) => { settle.Stop(); OnClipboardChanged(); };
        window.HotkeyPressed += () => { Log.Info($"Shortcut {Store.Hotkey}"); UploadClipboard(); };

        tray = new NotifyIcon { ContextMenuStrip = menu };
        menu.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        tray.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) OpenPanel(); };
        UpdateState();
        tray.Visible = true;

        Log.Info($"Started {Version}, active server: {Store.ActiveServer?.Name ?? "none"}");
        if (!ApplyHotkey())
            Notify(L("Shortcut not available"), L("{0} is already used by another app: choose another one in Settings.", Store.Hotkey), true, ShowSettings);
        StartupNotice();
        maintenance.Tick += (_, _) => { CheckUpdates(false); Clean(); };
        maintenance.Start();
        ui.Post(_ => { CheckUpdates(false); Clean(); }, null);
    }

    public static string Version => Application.ProductVersion.Split('+')[0];

    void StartupNotice()
    {
        if (Store.Demo) return;
        if (Store.LoadError != null)
        {
            lastError = Store.LoadError;
            UpdateState();
            Notify(L("Settings file can't be read"), L("{0} — fix it or delete it, then restart the app.", Store.LoadError), true, OpenFolder);
        }
        else if (Legacy.Present)
            Notify(Store.ImportedFrom != null ? L("Servers imported from the previous version") : L("The previous version is still installed"),
                   L("Click here to turn off the Python version, so screenshots aren't uploaded twice."), false, AskDisableLegacy);
        else if (Store.Servers.Count == 0)
        {
            Notify(L("Screenshot Uploader is running"), L("Add a server to start uploading."), false, ShowSettings);
            ShowSettings();
        }
    }

    // ------------------------------------------------------------ comandi (menu, riga di comando)
    public void Run(string command) => ui.Post(_ => Execute(command), null);

    void Execute(string command)
    {
        if (command.StartsWith("files:"))
        {
            try { Import(System.Text.Json.JsonSerializer.Deserialize<string[]>(command[6..]) ?? []); }
            catch (Exception e) { Log.Warn(e.Message); }
            return;
        }
        Log.Info($"Command: {command}");
        switch (command)
        {
            case "settings": ShowSettings(); break;
            case "upload": UploadClipboard(); break;
            case "pause": SetPaused(true); break;
            case "resume": SetPaused(false); break;
            case "toggle": SetPaused(!paused); break;
            case "collect": ToggleBatch(); break;
            case "annotate": ToggleEdit(); break;
            case "menu": OpenPanel(); break;
            case "quit": Quit(); break;
            default:
                if (command.StartsWith("server:"))
                {
                    var name = command[7..];
                    var s = Store.Servers.FirstOrDefault(x => x.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
                            ?? Store.Servers.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (s != null) SwitchServer(s.Key);
                    else Notify(L("Server not found"), name, true);
                }
                break;
        }
    }

    // ------------------------------------------------------------ appunti
    readonly SemaphoreSlim queue = new(1, 1);
    long pending;
    string lastHash = "";
    long lastTime;
    string? lastPath;
    bool annotate, editing, pauseAfterBatch;
    string? editedHash;
    long editedAt;
    List<string>? batch;
    Server? batchServer;
    Dashboard? panel;
    Toast? toast;
    readonly Features prefs = Features.Current;
    bool cleaning;
    int importing;
    readonly System.Windows.Forms.Timer maintenance = new() { Interval = 3600000 };
    public static string T(string en, string it) => Italian ? it : en;
    public string? Available { get; private set; }
    public bool Collecting => batch != null;
    public bool Annotating => annotate;
    public bool Paused => paused;
    public string ActiveLabel => batchServer?.Name ?? Store.ActiveServer?.Name ?? "—";

    void OnClipboardChanged()
    {
        if ((!paused || annotate) && !editing && Clip.Sequence != lastSequence && !Store.Demo) Read(false);
    }
    void UploadClipboard() => Read(true);
    void Read(bool manual)
    {
        if (Store.Demo) return;
        try
        {
            var seq = Clip.Sequence;
            Bitmap? bitmap = null;
            var bytes = Clip.ReadImage(window.Handle, b => bitmap = b);
            if (bytes == null && bitmap == null)
            {
                if (manual) Notify(L("Nothing to upload"), L("The clipboard doesn't contain an image."), false);
                return;
            }
            lastSequence = seq;
            var edit = annotate;
            annotate = false;
            _ = Submit(bytes, bitmap, seq, manual, edit, batch);
        }
        catch (Exception e) { Notify(L("Upload failed"), e.Message, true); }
    }

    async Task Submit(byte[]? bytes, Bitmap? bitmap, uint seq, bool manual, bool edit, List<string>? group, Server? destination = null)
    {
        using var source = bitmap;
        var server = (destination ?? (group == batch ? batchServer : null) ?? Store.ActiveServer)?.Clone();
        if (server == null || server.Host.Length == 0) { Notify(L("No server configured"), L("Add a server in Settings first."), true, ShowSettings); return; }
        var cost = bytes?.Length ?? (long)bitmap!.Width * bitmap.Height * 4;
        if (pending + cost > 256L * 1024 * 1024 || busy >= 24) { Notify(L("Upload failed"), T("Queue full", "Coda piena"), true); return; }
        pending += cost;
        busy++;
        UpdateState();
        var mode = prefs.Mode;
        await queue.WaitAsync();
        try
        {
            var png = bytes ?? await Task.Run(() => Pictures.Encode(bitmap!));
            if (png.Length > Pictures.Limit) throw new InvalidDataException("Max 48 MB");
            var hash = Features.Key(server) + await Task.Run(() => Convert.ToHexString(SHA256.HashData(png)));
            if (!manual && !edit && hash == editedHash && Environment.TickCount64 - editedAt < 4000) return;
            if (!manual && !edit && group == null && hash == lastHash && Environment.TickCount64 - lastTime < 3000 && lastPath != null)
            {
                Copy(lastPath, prefs.Dual ? png : null, seq);
                return;
            }
            if (edit)
            {
                editing = true;
                try
                {
                    using var editor = new Editor(png);
                    if (editor.ShowDialog() != DialogResult.OK) return;
                    png = editor.Result!;
                }
                finally
                {
                    editing = false;
                    editedHash = hash;
                    editedAt = Environment.TickCount64;
                }
                hash = "";
            }
            var timer = Stopwatch.StartNew();
            var data = await Task.Run(() => Pictures.Optimize(png, mode));
            var digest = mode == 0 && hash.Length > 64 ? hash[64..] : await Task.Run(() => Convert.ToHexString(SHA256.HashData(data)));
            var remote = await Uploader.Upload(server, data, Uploader.NewName());
            var ms = timer.ElapsedMilliseconds;
            lastError = null;
            lastHash = hash;
            lastTime = Environment.TickCount64;
            lastPath = remote;
            Store.AddHistory(remote, server.Name);
            prefs.Add(server, remote, data.Length, png.Length, digest, ms);
            group?.Add(remote);
            var copied = Copy(group == null ? remote : string.Join("\r\n", group), group == null && prefs.Dual ? png : null, seq);
            Log.Info($"Uploaded {remote} ({data.Length} bytes, {ms} ms), copied={copied}");
            if (prefs.Cache) await Task.Run(() => Pictures.Cache(remote, png));
            if (Store.NotifySuccess || !copied)
                Notify(group != null ? T($"Collection · {group.Count}", $"Raccolta · {group.Count}") : T("Upload complete", "Upload completato"),
                    copied ? $"{server.Name}   ·   {Features.Size(data.Length)}   ·   {ms} ms" : T("Clipboard changed. Open history.", "Appunti cambiati. Apri cronologia."), false, OpenPanel);
        }
        catch (Exception e)
        {
            prefs.Errors++; prefs.Save();
            lastError = e.Message;
            Log.Error(e.Message);
            Notify(L("Upload failed"), e.Message, true, OpenLog);
        }
        finally
        {
            pending -= cost;
            busy--;
            queue.Release();
            UpdateState();
            if (panel?.Visible == true) panel.RefreshRows();
        }
    }

    public bool Copy(string text, byte[]? png = null, uint? seq = null)
    {
        if (Store.Demo || seq.HasValue && seq != Clip.Sequence) return false;
        if (!Clip.SetText(window.Handle, text, png, seq)) return false;
        lastSequence = Clip.Sequence;
        return true;
    }

    public void ToggleBatch()
    {
        if (batch == null)
        {
            lastHash = "";
            if (Store.ActiveServer == null) { ShowSettings(); return; }
            batchServer = Store.ActiveServer.Clone();
            batch = [];
            pauseAfterBatch = paused;
            if (paused) SetPaused(false);
            Notify(T("Collection started", "Raccolta avviata"), batchServer.Name, false);
        }
        else
        {
            if (busy > 0 || importing > 0 || settle.Enabled && Clip.HasImage) { Notify(L("Uploading…"), T("Try again shortly", "Riprova tra un attimo"), false); return; }
            if (!Store.Demo && batch.Count > 0 && !Copy(string.Join("\r\n", batch))) { Notify(L("Error"), T("Clipboard busy", "Appunti occupati"), true); return; }
            Notify(T("Collection closed", "Raccolta conclusa"), T($"{batch.Count} paths copied", $"{batch.Count} percorsi copiati"), false);
            batch = null; batchServer = null; lastHash = "";
            if (pauseAfterBatch) SetPaused(true);
            pauseAfterBatch = false;
        }
        UpdateState();
    }
    public void ToggleEdit()
    {
        annotate = !annotate;
        if (annotate && paused && Clip.HasImage) { Read(true); return; }

        UpdateState();
        if (annotate) Notify(T("Ready to annotate", "Pronto per annotare"), T("Take a screenshot to edit before upload", "Fai uno screenshot per modificarlo prima di inviarlo"), false);
    }

    public async void Import(string[] files)
    {
        if (Store.Demo || files.Length == 0) return;
        if (importing > 0) { Notify(L("Uploading…"), T("Finish the current import first", "Attendi la fine dell’importazione"), true); return; }
        var seq = Clip.Sequence;
        var dest = (batchServer ?? Store.ActiveServer)?.Clone();
        var group = batch ?? (files.Length > 1 ? new List<string>() : null);
        importing++;
        try
        {
            foreach (var file in files)
            {
                try
                {
                    if (!Path.IsPathFullyQualified(file) || !new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif" }.Contains(Path.GetExtension(file).ToLowerInvariant()))
                        throw new InvalidDataException(T("Select PNG, JPEG, GIF or BMP", "Seleziona PNG, JPEG, GIF o BMP"));
                    var png = await Task.Run(() =>
                    {
                        if (new FileInfo(file).Length > Pictures.Limit) throw new InvalidDataException("Max 48 MB");
                        var input = File.ReadAllBytes(file);
                        using var b = Pictures.Decode(input);
                        return Pictures.Encode(b);
                    });
                    var edit = annotate; annotate = false;
                    await Submit(png, null, seq, true, edit, group, dest);
                    if (Clip.IsOwn && Clip.Sequence == lastSequence) seq = lastSequence;
                }
                catch (Exception e) { Notify(L("Upload failed"), e.Message, true); }
            }
        }
        finally { importing--; }
    }

    public string BatchLabel => batch == null ? T("Collect", "Raccogli") : T($"Finish ({batch.Count})", $"Fine ({batch.Count})");
    public void OpenPanel()
    {
        toast?.Close();
        if (panel == null || panel.IsDisposed) panel = new Dashboard(this);
        panel.RefreshRows();
        Place(panel);
        panel.Show();
        Place(panel);
        panel.Activate();
    }
    public void Place(Form f)
    {
        var anchor = IconRect();
        if (anchor?.Width <= 0) anchor = null;
        var screen = anchor.HasValue ? Screen.FromRectangle(anchor.Value) : Screen.PrimaryScreen!;
        var a = screen.WorkingArea;
        bool top = anchor.HasValue ? anchor.Value.Top < screen.Bounds.Top + screen.Bounds.Height / 2 : a.Top > screen.Bounds.Top;
        var x = (anchor?.Right ?? a.Right) - f.Width;
        var y = top ? Math.Max(a.Top, anchor?.Bottom ?? a.Top) + 8 : Math.Min(a.Bottom, anchor?.Top ?? a.Bottom) - f.Height - 8;
        f.Location = new Point(Math.Max(a.Left, Math.Min(a.Right - f.Width - 6, x)), Math.Max(a.Top, Math.Min(a.Bottom - f.Height, y)));
    }

    public async void CheckUpdates(bool manual)
    {
        if (Store.Demo || !manual && (!prefs.Updates || DateTime.UtcNow - prefs.Checked < TimeSpan.FromDays(1))) return;
        prefs.Checked = DateTime.UtcNow; prefs.Save();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ScreenshotUploader/" + Version);
            using var release = System.Text.Json.JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/mdrzn/windows-screenshot-uploader/releases/latest"));
            var tag = release.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v');
            if (System.Version.Parse(tag) > System.Version.Parse(Version))
            {
                Available = tag;
                if (panel?.Visible == true) panel.RefreshRows();
                Notify(T("Update available", "Aggiornamento disponibile"), tag, false, Releases);
            }
            else if (manual) Notify(T("Up to date", "App aggiornata"), Version, false);
        }
        catch (Exception e) { if (manual) Notify(L("Error"), e.Message, true); }
    }
    public void Releases() => Process.Start(new ProcessStartInfo("https://github.com/mdrzn/windows-screenshot-uploader/releases/latest") { UseShellExecute = true });

    public async void Clean()
    {
        if (cleaning || Store.Demo || prefs.Days == 0 || Store.ActiveServer?.Clone() is not Server s) return;
        if (prefs.CleanupTarget != Features.Key(s)) return;
        cleaning = true;
        try
        {
            foreach (var item in prefs.Due(s, prefs.Days).Take(20).ToArray())
            {
                if (prefs.CleanupTarget != Features.Key(s) || !prefs.Due(s, prefs.Days).Contains(item)) break;
                if (await Uploader.Remove(s, item))
                {
                    prefs.Files.Remove(item);
                    prefs.Save();
                    Store.History.RemoveAll(u => u.Remote == item.Remote && u.Server == s.Name);
                    Store.SaveHistory();
                    if (panel?.Visible == true) panel.RefreshRows();
                }
            }
        }
        catch (Exception e) { Log.Warn(e.Message); }
        finally { cleaning = false; }
    }
    // ------------------------------------------------------------ stato
    public void TogglePause() { SetPaused(!paused); panel?.RefreshRows(); }
    void SetPaused(bool value)
    {
        paused = value;
        if (paused) annotate = false;
        // alla ripresa non si carica quello che e' stato copiato durante la pausa
        if (!paused) lastSequence = Clip.Sequence;
        Log.Info(paused ? "Paused" : "Resumed");
        UpdateState();
    }

    public void SwitchServer(string key)
    {
        var s = Store.Servers.FirstOrDefault(x => x.Key == key);
        if (s == null) return;
        Store.Active = key;
        Store.Save();
        lastError = null;
        Log.Info($"Active server: {s.Name} ({s.Target})");
        UpdateState();
        settings?.RefreshList();
        if (Store.NotifySuccess) Notify(L("Server switched"), L("Uploads now go to {0} ({1}).", s.Name, s.Target), false);
    }

    public void ServersChanged()
    {
        if (Store.ActiveServer is null || Store.ActiveServer.Key != Store.Active) Store.Active = Store.ActiveServer?.Key ?? "";
        UpdateState();
    }

    public bool ApplyHotkey()
    {
        if (Store.Demo) return true;
        var ok = window.SetHotkey(Store.Hotkey);
        if (!ok) Log.Warn($"Shortcut {Store.Hotkey} not available");
        else if (Store.Hotkey != "") Log.Info($"Shortcut {Store.Hotkey} registered");
        return ok;
    }

    public void ClearError()
    {
        lastError = null;
        UpdateState();
    }

    string StatusText => State switch
    {
        State.Uploading => L("Uploading…"),
        State.Paused => L("Paused — new images aren't uploaded"),
        State.Error => L("Last upload failed"),
        _ => Store.ActiveServer == null ? L("No server configured") : L("Active — new images are uploaded"),
    };

    void UpdateState()
    {
        tray.Icon = icons[State];
        var text = (Collecting ? BatchLabel + " · " : "") + $"Screenshot Uploader — {StatusText}" + (Store.ActiveServer is Server s ? $"\n{s.Name}" : "");
        tray.Text = text.Length > 127 ? text[..127] : text;
    }

    // ------------------------------------------------------------ menu
    void BuildMenu()
    {
        menu.Items.Clear();
        var size = SystemInformation.SmallIconSize.Width;
        menu.Items.Add(new ToolStripMenuItem("Screenshot Uploader…", null, (_, _) => OpenPanel()));

        // intestazione: stato (pallino colorato come l'icona) e server attivo. Etichette, non voci disattivate,
        // perche' una voce disattivata ingrigisce anche il pallino
        var dot = Icons.Dot(Icons.ColorOf(State), size);
        if (State == State.Error && lastError != null)
            menu.Items.Add(new ToolStripMenuItem(L("Last upload failed — click to open the log"), dot, (_, _) => OpenLog()) { ToolTipText = lastError });
        else
            menu.Items.Add(new ToolStripLabel(StatusText, dot) { ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 3, 0, 1) });
        // immagine trasparente grande quanto il pallino: il testo si allinea a quello dello stato
        menu.Items.Add(new ToolStripLabel(Store.ActiveServer is Server a ? $"{a.Name} — {a.Display}" : L("Add a server in Settings"), new Bitmap(size, size))
        {
            ForeColor = SystemColors.GrayText,
            ImageAlign = ContentAlignment.MiddleLeft,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 3),
        });
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(new ToolStripMenuItem(L("Upload clipboard image"), null, (_, _) => UploadClipboard())
        {
            ShortcutKeyDisplayString = Store.Hotkey,
            Enabled = Store.Demo || Clip.HasImage && Store.ActiveServer != null,
        });

        if (Store.History.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(L("Recent uploads — click to copy the path")) { Enabled = false });
            foreach (var u in Store.History.Take(10))
                menu.Items.Add(new ToolStripMenuItem(u.Remote.Split('/').Last(), null, (_, _) => CopyPath(u))
                {
                    ShortcutKeyDisplayString = Ago(u.Date),
                    ToolTipText = $"{u.Remote}\n{u.Server}",
                });
        }

        menu.Items.Add(new ToolStripSeparator());
        if (Store.Servers.Count > 0)
        {
            var servers = new ToolStripMenuItem(L("Server"));
            foreach (var s in Store.Servers)
            {
                var key = s.Key;
                servers.DropDownItems.Add(new ToolStripMenuItem(s.Name, null, (_, _) => SwitchServer(key))
                {
                    Checked = s.Key == Store.ActiveServer?.Key,
                    ShortcutKeyDisplayString = s.Target,
                });
            }
            menu.Items.Add(servers);
        }
        menu.Items.Add(new ToolStripMenuItem(paused ? L("Resume") : L("Pause"), null, (_, _) => SetPaused(!paused)));

        menu.Items.Add(new ToolStripSeparator());
        if (Legacy.Present)
            menu.Items.Add(new ToolStripMenuItem(L("Turn off the previous version (Python)…"), null, (_, _) => AskDisableLegacy()));
        menu.Items.Add(new ToolStripMenuItem(L("Settings…"), null, (_, _) => ShowSettings()));
        menu.Items.Add(new ToolStripMenuItem(L("Open log"), null, (_, _) => OpenLog()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(L("Quit"), null, (_, _) => Quit()));
    }

    static string Ago(DateTime d)
    {
        var t = DateTime.Now - d;
        return t.TotalMinutes < 1 ? L("just now")
             : t.TotalHours < 1 ? L("{0} min ago", (int)t.TotalMinutes)
             : t.TotalDays < 1 ? L("{0} h ago", (int)t.TotalHours)
             : L("{0} d ago", (int)t.TotalDays);
    }

    void CopyPath(Upload u)
    {
        if (Clip.SetText(window.Handle, u.Remote))
        {
            lastSequence = Clip.Sequence;
            Log.Info($"Copied again: {u.Remote}");
        }
    }

    Rectangle? IconRect()
    {
        try
        {
            var fields = typeof(NotifyIcon).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
            var id = fields.First(f => f.FieldType == typeof(uint) && f.Name.Contains("id", StringComparison.OrdinalIgnoreCase)).GetValue(tray);
            var w = fields.First(f => typeof(NativeWindow).IsAssignableFrom(f.FieldType)).GetValue(tray) as NativeWindow;
            var nid = new NOTIFYICONIDENTIFIER { cbSize = (uint)Marshal.SizeOf<NOTIFYICONIDENTIFIER>(), hWnd = w!.Handle, uID = (uint)id! };
            return Shell_NotifyIconGetRect(ref nid, out var rect) == 0 ? Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom) : null;
        }
        catch { return null; }
    }

    // --render-docs: immagini del README con i dati finti (menu, impostazioni, stati dell'icona), poi esce
    public void RenderDocs(string dir)
    {
        Directory.CreateDirectory(dir);
        var steps = new Queue<Action>();
        steps.Enqueue(() =>
        {
            var a = Screen.PrimaryScreen!.WorkingArea;
            BuildMenu();
            menu.Show(new Point(a.Left + a.Width / 2, a.Top + a.Height / 6));
        });
        steps.Enqueue(() =>
        {
            Capture(menu.Bounds, Path.Combine(dir, "menu.png"));
            menu.Close();
            ShowSettings();
            settings!.TopMost = true;
        });
        steps.Enqueue(() =>
        {
            Capture(WindowRect(settings!.Handle), Path.Combine(dir, "settings.png"));
            settings.Close();
            Icons.SaveStates(Path.Combine(dir, "states.png"), Enum.GetValues<State>().Select(s => (s, s switch
            {
                State.Ready => L("Active"),
                State.Uploading => L("Uploading…"),
                State.Paused => L("Paused"),
                _ => L("Error"),
            })));
            Quit();
        });
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => { if (steps.Count > 0) steps.Dequeue()(); else timer.Stop(); };
        timer.Start();
    }

    static void Capture(Rectangle r, string file)
    {
        using var b = new Bitmap(r.Width, r.Height);
        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        b.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }

    // Rettangolo visibile della finestra (senza i bordi invisibili di Windows 10/11)
    static Rectangle WindowRect(IntPtr hwnd) =>
        DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var r, Marshal.SizeOf<RECT>()) == 0
            ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
            : Control.FromHandle(hwnd)!.Bounds;

    // ------------------------------------------------------------ finestre e azioni
    public void ShowSettings()
    {
        if (settings == null || settings.IsDisposed) settings = new SettingsForm(this);
        settings.Show();
        if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
        settings.Activate();
    }

    void AskDisableLegacy()
    {
        var answer = MessageBox.Show(
            L("The Python version of Screenshot Uploader is still set to start with Windows, so screenshots would be uploaded twice.\n\nTurn it off? Its startup script is moved to %APPDATA%\\ScreenshotUploader\\legacy-backup (not deleted), the running copy is stopped, and this version starts with Windows instead."),
            "Screenshot Uploader", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        try
        {
            Legacy.Disable();
            settings?.RefreshGeneral();
            Notify(L("Previous version turned off"), L("This version now starts with Windows."), false);
        }
        catch (Exception e)
        {
            Log.Error($"Can't turn off the previous version: {e.Message}");
            Notify(L("Can't turn off the previous version"), e.Message, true);
        }
    }

    public void OpenLog()
    {
        if (!File.Exists(Log.File)) Log.Info("Log opened");
        Process.Start(new ProcessStartInfo(Log.File) { UseShellExecute = true });
    }

    void OpenFolder() => Process.Start(new ProcessStartInfo(Store.Dir) { UseShellExecute = true });

    public void Notify(string title, string text, bool error, Action? onClick = null)
    {
        if (Store.Demo) return;
        toast?.Close();
        toast = new Toast(title, text, error, onClick);
        Place(toast);
        toast.Show();
        Place(toast);
    }

    void Quit()
    {
        if (busy > 0 || importing > 0) { Notify(L("Uploading…"), T("Wait before quitting", "Attendi prima di uscire"), false); return; }
        Uploader.Disconnect();
        Log.Info("Quit");
        tray.Visible = false;
        window.Dispose();
        settings?.Close();
        ExitThread();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NOTIFYICONIDENTIFIER { public uint cbSize; public IntPtr hWnd; public uint uID; public Guid guidItem; }
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out RECT rect);

    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT rect, int size);
}
