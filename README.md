# <a href="https://github.com/mdrzn/windows-screenshot-uploader/releases"><img align="right" height="20" src="https://img.shields.io/github/downloads/mdrzn/windows-screenshot-uploader/total?color=2ea44f" alt="Release downloads"></a> <a href="README.it.md" title="Italiano"><img align="right" width="22" height="22" src="https://github.githubassets.com/images/icons/emoji/unicode/1f1ee-1f1f9.png?v8" alt="IT"></a><a href="README.md" title="English"><img align="right" width="22" height="22" src="https://github.githubassets.com/images/icons/emoji/unicode/1f1ec-1f1e7.png?v8" alt="EN"></a>&nbsp; 📸 Windows Screenshot Uploader

Take a screenshot on Windows, get a path you can paste straight into a remote Claude Code or Codex session.

![Platform](https://img.shields.io/badge/platform-Windows_10%2F11-blue.svg)
![License](https://img.shields.io/badge/license-GPLv3-blue.svg)
![Version](https://img.shields.io/badge/version-2.4.1-orange.svg)

> 🍎 **On a Mac?** The Mac equivalent is at [**mdrzn/macos-screenshot-uploader**](https://github.com/mdrzn/macos-screenshot-uploader).

Open the tray and type `copy 7` to copy the last seven paths, one per line. Hover over a thumbnail for a larger preview. The terminal on the left shows the contents of the first screenshot.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/preview-light.png">
  <img src="docs/preview.png" alt="A thumbnail in the Windows tray panel opens a larger preview of a Git session on the left">
</picture>

## 🤔 Why

When Claude Code runs on a remote server over SSH, it can read files on *that* server — not the image sitting in your Windows clipboard. Pasting a screenshot into the terminal does nothing useful, so you end up repeating the same steps by hand: save the image, `scp` it up, work out where it landed, type the path.

Screenshot Uploader collapses that into one step. Take a screenshot (<kbd>Win</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd>, <kbd>PrtScn</kbd>, ShareX, Greenshot…): the image is uploaded and its remote path **is copied alongside the image**, so the only thing left to do is paste.

```
You: have a look at this — /tmp/screenshots/screenshot-20261111-143012.png
Claude: [reads the image]
```

## Using with Claude Code & Codex

Choose the server where your agent runs and take a screenshot. Once the upload finishes, paste the path into your remote session and add a question.

```text
What caused the build to fail in /tmp/screenshots/build-error.png?
```

The agent needs permission to read the file on that server. To share a sequence, use **Start collection** to arrange your screenshots and copy their paths together.

## ✨ Features

- ⚡ **Instant** — Windows tells the app the moment the clipboard changes (no polling, ~0% CPU when idle), and every new image counts: two full-screen screenshots in a row are both uploaded.
- 🖥️ **Multiple servers** — add, edit and **test** SSH connections in Settings, switch from the tray menu.
- 🔒 **Your SSH setup, as is** — uploads go through the OpenSSH client built into Windows, so every key type (ed25519, RSA, ECDSA…), `~/.ssh/config` and `ssh-agent` just work. No passwords asked for or stored. The remote folder is created if it's missing.
- 🕘 **Recent** — hover a thumbnail for a larger preview. Click a row to copy the path.
- ⌨️ **Shortcut** — <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>U</kbd> uploads the image in the clipboard by hand (works while paused too); choose another one or turn it off in Settings.
- ⏸️ **Pause / Resume** — turn **Automatic** off. The switch remembers your choice after a restart.
- 🔔 **Compact tray notifications** — for every upload, including failures, so nothing fails silently.
- 📦 **One file** — a single `.exe` with .NET included: no Python, no installer, no console window. English and Italian (follows the Windows language).

The tray icon tells you what's going on:

<img src="docs/states.png" width="600" alt="Tray icon: green = active, orange = uploading, gray = paused, red = last upload failed">

## 🚀 Install

1. Download `ScreenshotUploader.exe` from the [latest release](https://github.com/mdrzn/windows-screenshot-uploader/releases/latest).
2. Put it somewhere permanent, for example `%LOCALAPPDATA%\Programs\ScreenshotUploader\`, and run it.
3. Windows SmartScreen may warn that the app is from an unknown publisher (it isn't code-signed): click **More info → Run anyway**.

New tray icons are often hidden under the **^** arrow: drag the icon onto the taskbar, or turn it on in *Settings → Personalization → Taskbar → Other system tray icons*.

**Build it yourself** — needs the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```powershell
git clone https://github.com/mdrzn/windows-screenshot-uploader.git
cd windows-screenshot-uploader
powershell -ExecutionPolicy Bypass -File app\build.ps1   # -> dist\ScreenshotUploader.exe
```

## 📸 Usage

1. Open **Options → Settings** from the tray icon, add a server and click **Test**.
2. Take a screenshot — it's uploaded right away and the clipboard offers both the remote path and image.
3. Paste the path into Codex or Claude Code.

| To… | Do |
|:--|:--|
| Upload the image in the clipboard by hand | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>U</kbd>, or *Upload from clipboard* in the panel |
| Re-copy a path | Click it under *Recent* |
| Switch server | Click the destination at the bottom left and select a server |
| Stop uploading for a while | Turn off *Automatic* (the icon turns gray) |
| Start with Windows | *Start with Windows* in Settings |
| Script it | `ScreenshotUploader.exe --upload`, `--pause`, `--resume`, `--toggle`, `--server <name>`, `--settings`, `--menu`, `--collect`, `--annotate`, `--quit` (sent to the running app) |

Only **new** images are uploaded: whatever is already in the clipboard when the app starts, or what you copy while it's paused, is left alone. Text, files copied in Explorer and the path the app writes itself are ignored. If you copy something else while an upload is running, the clipboard isn't touched: the path is still under *Recent*.

### Search and shortcuts

Either mouse button opens the same tray panel. Start typing to filter by filename, remote path, time or action. The first five uploads for the active server appear above the actions. Scroll for earlier matches. History stores the latest 15 uploads across all servers.

Try `stats`, `collect`, `annotate`, `pause` or `settings` and press **Enter**. Use `copy N` or `copia N` to copy exactly N paths from the active server in capture order. If there are fewer than N, the command is unavailable.

| Task | Shortcut |
|:--|:--|
| Focus search or paste a query | Ctrl+F or Ctrl+V |
| Navigate or jump through results | ↑ / ↓ or PgUp / PgDn |
| Copy a path or run the highlighted action | Enter |
| Preview a local image with the search field empty | Space |
| Select several uploads, then copy | Ctrl+click, then Enter on a file |
| Select all uploads for this server with the search field empty | Ctrl+A |
| Copy the last three paths | Ctrl+3 |
| Open history, statistics or options | Ctrl+1, Ctrl+2 or Ctrl+, |
| Switch servers, toggle automatic upload or open the log | Ctrl+S, Ctrl+P or Ctrl+L |
| Choose files, start or finish a collection, or annotate | Ctrl+O, Ctrl+G or Ctrl+E |
| Show shortcuts or go back | F1 or Esc |

Hover a screenshot title for its path, exact time and available image details. Hover the destination for connection details. The panel and thumbnail preview follow the Windows app theme.

### Preview and annotate

Hover a thumbnail to see a larger image beside the panel. Hold **Shift** and move over the thumbnail for a **3×** close-up. Click for a separate zoomable viewer. The preview uses local files only. **Path only** means that the image is unavailable locally.

Choose **Annotate** before taking a screenshot. With automatic upload off, **Annotate** opens the current clipboard image if one is available. To work on a previous upload, click its thumbnail and choose **Edit copy**. This creates a new upload and leaves the previous remote file unchanged.

![Annotation tools with a numbered step, arrow, highlight and rectangle](docs/editor.png)

| Action | Shortcut |
| --- | --- |
| Arrow, rectangle, ellipse | A, R, O |
| Highlight, opaque blackout | H, B |
| Number, text | N, T |
| Select and move, resize using handles, remove | V, drag, Delete |
| Constrain a shape or snap an arrow | Hold Shift while drawing |
| Edit a mark | Double-click it or use V |
| Duplicate a selection | Ctrl+D |
| Undo or redo | Ctrl+Z or Ctrl+Y |
| Zoom at cursor, pan | Wheel, Space+drag or middle drag |
| Fit or actual pixels | Ctrl+0 or Ctrl+1 |
| Confirm upload | Ctrl+Enter |
| Cancel the current operation or close | Esc |

The toolbar adapts to your selection. Use **Aa** to toggle the text background and the size button to cycle through S, M and L. The editor remembers your last drawing color and stroke width.

### Collections

![Three screenshots in the collection strip](docs/collection.png)

Choose **Start collection** or press **Ctrl+G**. Each screenshot uploads immediately and adds a path to the clipboard. Starting a collection while paused temporarily enables capture. Reopen the tray or pin the panel to review the group.

- Drag thumbnails to reorder them. Right-click for **Move left** or **Move right**. Scroll to browse larger groups.
- The pencil opens a local image for annotation. Confirming uploads a new copy and replaces that entry in the list. The original remains on the server.
- **×** excludes one path. **Cancel** closes the collection without deleting uploads or clearing the clipboard.
- **Copy paths** finishes and copies the list in its displayed order, one path per line. The previous automatic upload setting is restored.

### Notifications

![Upload notification with thumbnail](docs/toast.png)

Quick uploads to the same server share a notification. Hover to keep it visible. Click to preview the latest local image or open history if the file is unavailable. **Retry** resends the failed transfer to its original destination. If a connection drops after the server saves a file, retrying may create another copy.

### Workflow

Left-click or right-click the tray icon for **History**, **Statistics** and **Options**. Pin the panel to keep it open while dragging files from Explorer, or choose **Upload files** to pick PNG, JPEG, BMP or GIF files. GIF imports use the first frame. Use **Explorer · Send to** to install or remove the shortcut for the current Windows user.

- **Dual clipboard** publishes Unicode text, PNG and a Windows bitmap. The receiving app chooses the format. Hover a history row and use **Copy** or the image icon to force one format. Click a thumbnail to preview. Collection mode writes text only.
- **Original** keeps the original clipboard PNG. **Smart** tries a smaller PNG with matching pixels on images up to 12 MP and 12 MB. **AI** limits the longest side to 2560 pixels. History keeps the full-size version, including any annotations.
- **Local data** includes counters, recent paths and upload receipts in the app data directory. The optional local image cache holds up to 15 images within 100 MB plus thumbnails. Turning the cache off clears those pictures. Older entries without local images still offer path copying.
- **Remote cleanup** is off by default. Choose 1, 7 or 30 days and review the prompt to enable it for one configured destination. While that destination is active, the app checks up to 20 expired receipts each hour. It verifies the physical directory, generated name, regular file type and SHA-256 digest before deleting each file. Only the latest 5,000 receipts from this installation are tracked. Files from older versions are excluded.
- **SSH** uses the Windows OpenSSH client and a Linux shell with GNU coreutils, including head, mktemp and ln with -T. A connection stays available for three idle minutes by default. The server needs no installed agent. The local queue admits up to 24 uploads and 256 MB of queued input. The image limit is 48 MB.
- **Updates** checks the public GitHub release endpoint once a day. Installation remains manual. Statistics stay on this PC.

Run `powershell -File tests\check.ps1` with the .NET 10 SDK for local checks. The UI and clipboard checks run on private Windows window stations with synthetic images. Use `-Benchmark` for 4K and 8K measurements or `-SoakSeconds 300` for repeated preview and editor checks. The optional `-SshTest` requires default SSH port and identity settings and sends three synthetic images to a unique temporary directory on the configured server, then removes the verified test files.

## 🔧 Configuration

Settings are stored in `%APPDATA%\ScreenshotUploader\config.json` (you normally edit them in the app), in the same format as the Mac version:

```json
{
  "active": "main",
  "servers": {
    "main": { "name": "Production", "host": "example.com", "user": "root", "path": "/tmp/screenshots" },
    "dev": { "name": "Dev box", "host": "dev", "user": "", "path": "~/screenshots", "port": 2222 }
  },
  "hotkey": "Ctrl+Alt+U",
  "notifications": true
}
```

- `host` can be an alias from `~/.ssh/config`; then `user`, `port` and the key can all come from there.
- `port` and `identity_file` (path to a private key) are optional.
- `hotkey`: `""` turns the shortcut off. `notifications: false` keeps only the error notifications.

The log is in `%APPDATA%\ScreenshotUploader\uploader.log` (**Options → Open log**).

### 🔑 SSH keys

Uploads never prompt for a password, so key authentication has to work first. In PowerShell:

```powershell
ssh-keygen -t ed25519                     # if you don't already have a key
type $env:USERPROFILE\.ssh\id_ed25519.pub | ssh you@example.com "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys"
ssh you@example.com "echo ok"             # should print ok without asking for anything
```

A host's key is trusted on first contact and pinned in `~/.ssh/known_hosts` after that, so if it later changes the upload fails loudly instead of going through quietly. The **Test** button in Settings runs the same check.

Keys protected by a passphrase work through the Windows `ssh-agent` service (*Services → OpenSSH Authentication Agent → Automatic*, then `ssh-add`).

## 🐛 Troubleshooting

- **Upload failed** — click **Test** next to the server: the reason is shown there. Usually the key isn't installed on the server, the user name is wrong or the host is unreachable.
- **"The server's host key doesn't match"** — the server was reinstalled or its address now points somewhere else. If you trust the change: `ssh-keygen -R <host>`, then **Test** again.
- **"The OpenSSH client isn't installed"** — add it in *Settings → System → Optional features → OpenSSH Client* (it's there by default on Windows 10 1809+ and 11).
- **Nothing happens after a screenshot** — check the icon isn't gray (paused), and that your screenshot tool copies to the clipboard (Snipping Tool does; some tools only save a file).
- **The shortcut doesn't work** — another app may own it: Settings shows "already used by another app"; pick a different one.
- **No notifications** — check the notification setting in the app. Compact notifications appear next to the tray.

## 🧰 Upgrading from 1.x (Python)

Version 2 is a native rewrite. On first launch it imports the servers from the old `config.json`; if the old version still starts with Windows, it offers to turn it off (its `ScreenshotUploader.vbs` is moved to `%APPDATA%\ScreenshotUploader\legacy-backup`, not deleted) and to start the new one with Windows instead.

The Python version lives in [`legacy/`](legacy) for reference, and in the [v1.1.0](https://github.com/mdrzn/windows-screenshot-uploader/releases/tag/v1.1.0) tag.

## 📄 License

GPL-3.0-or-later — made by [mdrzn](https://github.com/mdrzn). See [LICENSE](LICENSE).
