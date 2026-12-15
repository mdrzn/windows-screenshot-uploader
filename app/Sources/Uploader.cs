// Upload con l'OpenSSH incluso in Windows (C:\Windows\System32\OpenSSH\ssh.exe).
// Una sola connessione crea la cartella remota, scrive il file letto dallo stdin e restituisce il
// percorso assoluto. Chiavi di ogni tipo, ~/.ssh/config e ssh-agent funzionano come in un terminale;
// BatchMode: mai una password chiesta; accept-new: host fidato al primo contatto e poi fissato.
using System.Diagnostics;
using System.Text;

namespace ScreenshotUploader;

static class Uploader
{
    static string SshExe => Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe");
    sealed record Result(int ExitCode, string Output, string Error);

    public static string NewName() => $"screenshot-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.png";

    // One foreground writer per app. Only the exact declared byte count belongs to a frame.
    static Process? session;
    static string? key;
    static readonly System.Windows.Forms.Timer idle = new() { Interval = 180000 };
    static Uploader() { idle.Tick += (_, _) => Disconnect(); }
    public static void Disconnect()
    {
        idle.Stop();
        var p = session;
        session = null;
        if (p == null) return;
        try { p.StandardInput.Close(); } catch { }
        _ = Task.Run(() =>
        {
            try { if (!p.WaitForExit(2000)) p.Kill(true); }
            catch { }
            finally { p.Dispose(); }
        });
    }

    static string Prepare(Server s)
    {
        var dir = Quote(RemoteDir(s));
        return $"mkdir -p -- {dir} && cd {dir} || exit 1; ";
    }
    // Never replace an existing file. The temporary file is in the destination directory.
    const string Write = """
        tmp=$(mktemp .suu.XXXXXXXXXX) || exit 1
        trap 'rm -f -- "$tmp"' EXIT
        head -c "$size" > "$tmp" && [ "$(wc -c < "$tmp")" -eq "$size" ] || exit 1
        chmod +r "$tmp" && ln -T -- "$tmp" "$name" || exit 1
        rm -f -- "$tmp"
        trap - EXIT
        """;
    internal static string Protocol(Server s) => Prepare(s) + """
        command -v head >/dev/null || exit 1
        printf 'SUU READY\n'
        while read -r size name; do
        """ + "\n" + Write + "\n" + """
        printf 'SUU %s/%s\n' "$(pwd -P)" "$name"
        done
        """;

    public static async Task<string> Upload(Server s, byte[] png, string name)
    {
        if (Store.Demo) return "/demo/" + name;
        idle.Stop();
        if (key != Features.Key(s) || !Features.Current.Warm || session?.HasExited == true) Disconnect();
        if (Features.Current.Warm)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var token = timeout.Token;
            bool payloadSent = false;
            try
            {
                if (session == null)
                {
                    key = Features.Key(s);
                    session = Process.Start(Start(s, Protocol(s)))!;
                    session.ErrorDataReceived += (_, _) => { };
                    session.BeginErrorReadLine();
                    if (await session.StandardOutput.ReadLineAsync(token) != "SUU READY") throw new IOException("SSH handshake failed");
                }
                var stream = session.StandardInput.BaseStream;
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"{png.Length} {name}\n"), token);
                await stream.WriteAsync(png, token);
                payloadSent = true;
                await stream.FlushAsync(token);
                var reply = await session.StandardOutput.ReadLineAsync(token);
                if (reply == null || !reply.StartsWith("SUU /") || !reply.EndsWith("/" + name, StringComparison.Ordinal))
                    throw new IOException("SSH upload not confirmed");
                idle.Start();
                return reply[4..];
            }
            catch (Exception e)
            {
                Disconnect();
                if (payloadSent) throw; // never replay an unacknowledged transfer
                Log.Warn(e.Message);
            }
        }
        var cmd = Prepare(s) + $"size={png.Length}; name={name}; " + Write + "\npwd -P";
        var r = await Run(s, cmd, png, 90);
        if (r.ExitCode == 255 && (r.Error.Contains("Connection refused") || r.Error.Contains("Connection timed out")))
        {
            await Task.Delay(750);
            r = await Run(s, cmd, png, 90);
        }
        if (r.ExitCode != 0) throw new Exception(Explain(r, s));
        return r.Output.Split('\n').Last().TrimEnd('/') + "/" + name;
    }

    internal static bool ValidReceipt(Receipt r) =>
        r.Remote.StartsWith('/') && !r.Remote.Contains('\n') &&
        System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(r.Remote), @"\Ascreenshot-[0-9]{8}-[0-9]{6}-[a-f0-9]{32}\.png\z") &&
        System.Text.RegularExpressions.Regex.IsMatch(r.Digest, @"\A[A-F0-9]{64}\z");

    internal static string RemoveCommand(Server s, Receipt r)
    {
        if (!ValidReceipt(r) || Features.Key(s) != r.Target || r.Remote.Contains('\\')) throw new InvalidDataException();
        var file = Path.GetFileName(r.Remote);
        var directory = r.Remote[..r.Remote.LastIndexOf('/')];
        if (directory.Length < 2) throw new InvalidDataException();
        return $"cd {Quote(RemoteDir(s))} && [ \"$(pwd -P)\" = {SingleQuote(directory)} ] || exit 1; " +
               $"f={file}; [ ! -L \"$f\" ] || exit 1; [ -e \"$f\" ] || exit 0; " +
               $"[ -f \"$f\" ] && [ \"$(sha256sum -- \"$f\")\" = '{r.Digest.ToLowerInvariant()}  {file}' ] && rm -- \"$f\"";
    }

    public static async Task<bool> Remove(Server s, Receipt r)
    {
        if (Store.Demo) return false;
        return (await Run(s, RemoveCommand(s, r), null, 20)).ExitCode == 0;
    }

    // Per il pulsante "Prova": stessa connessione dell'upload, controlla che la cartella sia scrivibile
    public static async Task<(bool ok, string message)> Test(Server s)
    {
        if (Store.Demo) { await Task.Delay(600); return (true, L("SSH connection works — {0} is writable", s.Path)); }
        try
        {
            var dir = Quote(RemoteDir(s));
            var r = await Run(s, $"mkdir -p {dir} && test -w {dir} && cd {dir} && pwd", null, 30);
            return r.ExitCode == 0
                ? (true, L("SSH connection works — {0} is writable", r.Output.Split('\n').Last().Trim()))
                : (false, Explain(r, s));
        }
        catch (Exception e) { return (false, e.Message); }
    }

    static ProcessStartInfo Start(Server s, string command)
    {
        if (s.Target.StartsWith('-')) throw new ArgumentException("Invalid SSH target");
        if (!File.Exists(SshExe))
            throw new Exception(L("The OpenSSH client isn't installed. Add it in Windows Settings → System → Optional features → OpenSSH Client."));
        var psi = new ProcessStartInfo(SshExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=accept-new", "-o", "ConnectTimeout=10",
                                  "-o", "ServerAliveInterval=5", "-o", "ServerAliveCountMax=3" })
            psi.ArgumentList.Add(a);
        if (s.Port is int port) { psi.ArgumentList.Add("-p"); psi.ArgumentList.Add(port.ToString()); }
        if (!string.IsNullOrWhiteSpace(s.IdentityFile))
        {
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(Environment.ExpandEnvironmentVariables(s.IdentityFile));
        }
        psi.ArgumentList.Add(s.Target);
        psi.ArgumentList.Add(command.Replace("\r\n", "\n"));

        return psi;
    }

    static async Task<Result> Run(Server s, string command, byte[]? input, int timeoutSeconds)
    {
        var psi = Start(s, command);
        using var p = Process.Start(psi) ?? throw new Exception("Can't start ssh.exe");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            try
            {
                if (input != null) await p.StandardInput.BaseStream.WriteAsync(input, timeout.Token);
                p.StandardInput.Close();
            }
            catch (IOException) { /* ssh e' gia' uscito (connessione fallita): il motivo e' su stderr */ }
            await p.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            return new Result(-1, "", L("No answer from the server after {0} seconds.", timeoutSeconds));
        }
        return new Result(p.ExitCode, (await stdout).Trim(), (await stderr).Trim());
    }

    // Messaggio comprensibile dall'errore di ssh
    static string Explain(Result r, Server s)
    {
        var lines = r.Error.Split('\n').Select(l => l.Trim())
            .Where(l => l != "" && !l.StartsWith("Warning: Permanently added") && !l.StartsWith("**"))
            .ToList();
        var all = string.Join("\n", lines);
        bool Has(string t) => all.Contains(t, StringComparison.OrdinalIgnoreCase);

        if (Has("REMOTE HOST IDENTIFICATION HAS CHANGED") || Has("Host key verification failed"))
            return L("The server's host key doesn't match the one saved in known_hosts. If you trust the change, remove the old key with: ssh-keygen -R {0}", s.Host);
        if (Has("Permission denied (publickey") || Has("Too many authentication failures"))
            return L("The server refused your SSH key (Permission denied). Install it with ssh-copy-id, or check the user name.");
        if (Has("Could not resolve hostname"))
            return L("Host not found: {0}", s.Host);
        if (Has("Connection timed out") || Has("timed out"))
            return L("{0} is not reachable (connection timed out).", s.Host);
        if (Has("Connection refused"))
            return L("{0} refused the connection: is SSH running on that port?", s.Host);
        if (r.ExitCode is not (255 or -1) && lines.Count == 0)
            return L("The remote folder {0} can't be created or isn't writable.", s.Path);
        return lines.LastOrDefault() ?? L("ssh exited with code {0}", r.ExitCode);
    }

    static string RemoteDir(Server s)
    {
        var d = s.Path.Trim().TrimEnd('/');
        return d == "" ? "/" : d;
    }

    // Percorso per la shell remota: ~ e ~/… restano espandibili, il resto tra apici singoli
    static string Quote(string path) =>
        path == "~" ? "\"$HOME\""
        : path.StartsWith("~/") ? "\"$HOME\"/" + SingleQuote(path[2..])
        : SingleQuote(path);

    static string SingleQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";
}
