# <a href="https://github.com/mdrzn/windows-screenshot-uploader/releases"><img align="right" height="20" src="https://img.shields.io/github/downloads/mdrzn/windows-screenshot-uploader/total?color=2ea44f" alt="Download delle release"></a> <a href="README.it.md" title="Italiano"><img align="right" width="22" height="22" src="https://github.githubassets.com/images/icons/emoji/unicode/1f1ee-1f1f9.png?v8" alt="IT"></a><a href="README.md" title="English"><img align="right" width="22" height="22" src="https://github.githubassets.com/images/icons/emoji/unicode/1f1ec-1f1e7.png?v8" alt="EN"></a>&nbsp; 📸 Windows Screenshot Uploader

Fai uno screenshot su Windows e ottieni un percorso che puoi incollare direttamente in una sessione remota di Claude Code o Codex.

![Piattaforma](https://img.shields.io/badge/platform-Windows_10%2F11-blue.svg)
![Licenza](https://img.shields.io/badge/license-GPLv3-blue.svg)
![Versione](https://img.shields.io/badge/version-2.4.1-orange.svg)

> 🍎 **Su Mac?** L'equivalente per Mac è disponibile su [**mdrzn/macos-screenshot-uploader**](https://github.com/mdrzn/macos-screenshot-uploader).

Apri il pannello dall’area di notifica e digita `copy 7` per copiare gli ultimi sette percorsi, uno per riga. Passa il puntatore su una miniatura per ingrandirla. Il terminale a sinistra mostra il contenuto del primo screenshot.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/preview-light.png">
  <img src="docs/preview.png" alt="La miniatura nell’area di notifica di Windows apre a sinistra un’anteprima ingrandita della sessione Git">
</picture>

## 🤔 Perché

Quando usi Claude Code via SSH, l’assistente può leggere i file su *quel* server. L’immagine negli appunti di Windows rimane in locale. Per condividerla di solito devi salvarla, trasferirla con `scp`, individuare la destinazione e digitare il percorso nel terminale.

Screenshot Uploader riduce tutto in un solo passaggio. Fai uno screenshot (<kbd>Win</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd>, <kbd>PrtScn</kbd>, ShareX, Greenshot…): l'immagine viene caricata e il suo percorso remoto **viene copiato insieme all'immagine**, così l'unica cosa da fare è incollare.

```
You: have a look at this — /tmp/screenshots/screenshot-20261111-143012.png
Claude: [reads the image]
```

## Uso con Claude Code & Codex

Scegli il server dove gira il tuo agente e fai uno screenshot. Una volta finito il caricamento, incolla il percorso nella tua sessione remota e aggiungi una domanda.

```text
What caused the build to fail in /tmp/screenshots/build-error.png?
```

L'agente ha bisogno di permessi per leggere il file su quel server. Per condividere una sequenza, usa **Start collection** per ordinare gli screenshot e copiarne insieme i percorsi.

## ✨ Funzionalità

- ⚡ **Immediato** — Windows avvisa l’app appena cambiano gli appunti. Nessun controllo periodico, ~0% di CPU a riposo. Anche due screenshot a schermo intero scattati in sequenza vengono caricati entrambi.
- 🖥️ **Più server** — aggiungi, modifica e **verifica** le connessioni SSH nelle impostazioni. Cambia server dal menu nell’area di notifica.
- 🔒 **Usa la tua configurazione SSH** — l’app trasferisce i file con il client OpenSSH incluso in Windows. Supporta le chiavi ed25519, RSA, ECDSA e altri formati, `~/.ssh/config` e `ssh-agent`. Non chiede né salva password. Se la cartella remota manca, la crea.
- 🕘 **Recenti** — passa il mouse sopra un'anteprima per vederne una più grande. Clicca su una riga per copiare il percorso.
- ⌨️ **Scorciatoia** — <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>U</kbd> carica l'immagine negli appunti manualmente (funziona anche in pausa); scegli un'altra opzione o disattivala nelle Impostazioni.
- ⏸️ **Pausa / Ripresa** — disattiva **Automatico**. L'interruttore ricorda la tua scelta dopo uno riavvio.
- 🔔 **Notifiche della barra di sistema compatta** — per ogni upload, inclusi i fallimenti, così nulla viene ignorato silenziosamente.
- 📦 **Un singolo file** — un solo `.exe` con .NET incluso: nessun Python, nessun installatore, nessuna finestra di console. Inglese e italiano (segue la lingua del Windows).

L'icona della barra di sistema ti dice cosa sta succedendo:

<img src="docs/states.png" width="600" alt="Icona nell’area di notifica. Verde indica attività, arancione caricamento, grigio pausa e rosso un errore nell’ultimo caricamento">

## 🚀 Installazione

1. Scarica `ScreenshotUploader.exe` dalla [ultima versione](https://github.com/mdrzn/windows-screenshot-uploader/releases/latest).
2. Posizionalo in un luogo permanente, ad esempio `%LOCALAPPDATA%\Programs\ScreenshotUploader\`, e eseguilo.
3. Windows SmartScreen potrebbe avvisare che l'app proviene da un editore sconosciuto (non è firmata con codice): clicca su **Maggiori informazioni → Esegui comunque**.

Le nuove icone della barra di sistema sono spesso nascoste sotto la freccia **^**: trascina l'icona sulla barra delle applicazioni, o attivala in *Impostazioni → Personalizzazione → Barra delle applicazioni → Altre icone della barra di sistema*.

**Costruiscilo tu stesso** — richiede il [.NET 10 SDK](https://dotnet.microsoft.com/download):

```powershell
git clone https://github.com/mdrzn/windows-screenshot-uploader.git
cd windows-screenshot-uploader
powershell -ExecutionPolicy Bypass -File app\build.ps1   # -> dist\ScreenshotUploader.exe
```

## 📸 Utilizzo

1. Apri **Opzioni → Impostazioni** dall'icona della barra di sistema, aggiungi un server e clicca su **Test**.
2. Scatta uno screenshot. L’app lo carica subito e negli appunti trovi sia il percorso remoto sia l’immagine.
3. Incolla il percorso in Codex o Claude Code.

| Per… | Fatto |
|:--|:--|
| Carica manualmente l'immagine negli appunti | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>U</kbd>, oppure *Carica dagli appunti* nel pannello |
| Ricopia un percorso | Cliccalo sotto *Recenti* |
| Cambia server | Clicca sulla destinazione in basso a sinistra e seleziona un server |
| Ferma il caricamento per un po' | Disattiva *Automatico* (l'icona diventa grigia) |
| Avvia con Windows | *Avvia con Windows* nelle Impostazioni |
| Scriptalo | `ScreenshotUploader.exe --upload`, `--pause`, `--resume`, `--toggle`, `--server <name>`, `--settings`, `--menu`, `--collect`, `--annotate`, `--quit` (inviate all'app in esecuzione) |

L’app carica solo le immagini **nuove**. Ignora quelle già presenti negli appunti all’avvio, quelle copiate durante la pausa, il testo, i file copiati da Esplora file e il percorso generato dall’app stessa. Se copi altro durante un caricamento, gli appunti restano intatti. Puoi recuperare il percorso da *Recent*.

### Cerca e scorciatoie

Con qualsiasi tasto del mouse si apre lo stesso pannello della barra laterale. Inizia a digitare per filtrare per nome file, percorso remoto, orario o azione. Le prime cinque caricamenti per il server attivo appaiono sopra le azioni. Scorri per trovare corrispondenze precedenti. La cronologia memorizza gli ultimi 15 caricamenti su tutti i server.

Prova `stats`, `collect`, `annotate`, `pause` o `settings` e premi **Invio**. Usa `copy N` o `copia N` per copiare esattamente N percorsi dal server attivo in ordine di cattura. Se ce ne sono meno di N, il comando non è disponibile.

| Attività | Scorciatoia |
|:--|:--|
| Attiva il campo di ricerca o incolla una ricerca | Ctrl+F o Ctrl+V |
| Naviga o salta tra i risultati | ↑ / ↓ o PgUp / PgDn |
| Copia un percorso o esegui l'azione evidenziata | Invio |
| Anteprima di un'immagine locale con il campo di ricerca vuoto | Spazio |
| Seleziona più caricamenti, poi copia | Ctrl+clicca, poi Invio su un file |
| Seleziona tutti i caricamenti per questo server con il campo di ricerca vuoto | Ctrl+A |
| Copia gli ultimi tre percorsi | Ctrl+3 |
| Apri cronologia, statistiche o opzioni | Ctrl+1, Ctrl+2 o Ctrl+, |
| Cambia server, attiva/disattiva il caricamento automatico o apri il log | Ctrl+S, Ctrl+P o Ctrl+L |
| Scegli file, inizia o termina una raccolta, oppure annota | Ctrl+O, Ctrl+G o Ctrl+E |
| Mostra scorciatoie o torna indietro | F1 o Esc |

Passa il puntatore sul titolo di uno screenshot per vedere percorso, ora esatta e dettagli disponibili. Sulla destinazione trovi i dati della connessione. Il pannello e l’anteprima seguono il tema delle app di Windows.

### Anteprima e annotazioni

Passa il puntatore su una miniatura per ingrandirla accanto al pannello. Tieni premuto **Maiusc** e sposta il puntatore sulla miniatura per uno zoom **3×**. Con un clic apri il visualizzatore separato con zoom. L’anteprima usa solo i file locali. **Path only** indica che l’immagine non è disponibile sul PC.

Scegli **Annotate** prima di scattare uno screenshot. Se il caricamento automatico è disattivato, **Annotate** apre l’immagine presente negli appunti, se disponibile. Per annotare uno screenshot già caricato, fai clic sulla miniatura e scegli **Edit copy**. L’app carica una nuova copia e lascia intatto il file remoto precedente.

![Strumenti di annotazione con numero, freccia, evidenziatore e rettangolo](docs/editor.png)

| Azione | Scorciatoia |
| --- | --- |
| Freccia, rettangolo, ellisse | A, R, O |
| Evidenzia, oscuramento opaco | H, B |
| Numero, testo | N, T |
| Seleziona e sposta, ridimensiona con le maniglie, rimuovi | V, trascinamento, Cancella |
| Vincola una forma o aggancia una freccia | Mantieni premuto Shift mentre disegni |
| Modifica un segno | Doppio clic su di esso o usa V |
| Duplica una selezione | Ctrl+D |
| Annulla o ripeti | Ctrl+Z o Ctrl+Y |
| Zoom sul punto indicato e spostamento | Rotella, Spazio+trascinamento o trascinamento con il pulsante centrale |
| Adatta o pixel reali | Ctrl+0 o Ctrl+1 |
| Conferma caricamento | Ctrl+Invio |
| Annulla l'operazione corrente o chiudi | Esc |

La barra strumenti si adatta alla tua selezione. Usa **Aa** per alternare lo sfondo del testo e il pulsante di dimensione per ciclare tra S, M e L. L'editor ricorda l'ultimo colore di disegno e la larghezza dello spigolo.

### Collezioni

![Tre screenshot nella striscia di raccolta](docs/collection.png)

Scegli **Start collection** o premi **Ctrl+G**. Ogni screenshot viene caricato subito e aggiunge un percorso agli appunti. Se l’app è in pausa, avviare una raccolta riattiva temporaneamente l’acquisizione. Riapri il pannello o tienilo in primo piano per controllare il gruppo.

- Trascina le miniature per riordinarle. Tasto destro per **Sposta a sinistra** o **Sposta a destra**. Scorri per navigare tra gruppi più grandi.
- La matita apre un'immagine locale per annotarla. Confermare carica una nuova copia e sostituisce quell'ingresso nella lista. L'originale rimane sul server.
- **×** esclude un percorso. **Annulla** chiude la raccolta senza eliminare i caricamenti o pulire gli appunti.
- **Copia percorsi** termina e copia l'elenco nell'ordine visualizzato, un percorso per riga. La precedente impostazione di caricamento automatico viene ripristinata.

### Notifiche

![Notifica di caricamento con miniature](docs/toast.png)

I caricamenti rapidi sullo stesso server condividono una notifica. Passa il mouse per mantenerla visibile. Clicca per visualizzare l'ultima immagine locale o aprire la cronologia se il file non è disponibile. **Riprova** riinvia il trasferimento fallito alla sua destinazione originale. Se una connessione si interrompe dopo che il server ha salvato un file, riprovarne può creare un'altra copia.

### Flusso di lavoro

Fai clic con il tasto sinistro o destro sull’icona nell’area di notifica per aprire **History**, **Statistics** e **Options**. Fissa il pannello per trascinare file da Esplora file oppure scegli **Upload files** per selezionare immagini PNG, JPEG, BMP o GIF. Delle GIF viene importato il primo fotogramma. Usa **Explorer · Send to** per aggiungere o rimuovere il collegamento per l’utente Windows corrente.

- **Doppio formato negli appunti** — l’app copia testo Unicode, PNG e bitmap di Windows. L’applicazione in cui incolli sceglie il formato. Per forzarlo, passa su una riga della cronologia e usa **Copy** o l’icona dell’immagine. Fai clic su una miniatura per aprire l’anteprima. La modalità raccolta copia solo testo.
- **Original** conserva il PNG originale degli appunti. **Smart** cerca di ridurre il peso del PNG mantenendo identici i pixel per immagini fino a 12 MP e 12 MB. **AI** limita il lato lungo a 2560 pixel. La cronologia conserva l’immagine a dimensioni originali con le eventuali annotazioni.
- **I dati locali** includono contatori, percorsi recenti e ricevute di caricamento nella cartella dei dati dell'app. La cache locale delle immagini opzionale contiene fino a 15 immagini entro 100 MB più le miniature. Disattivare la cache cancella quelle immagini. Gli entry più vecchi senza immagini locali offrono ancora il copia del percorso.
- **Pulizia remota** è disattivata di default. Scegli 1, 7 o 30 giorni e rivedi la richiesta per attivarla per una destinazione configurata. Mentre quella destinazione è attiva, l'app controlla fino a 20 ricevute scadute ogni ora. Verifica il directory fisico, il nome generato, il tipo di file regolare e il digest SHA-256 prima di cancellare ogni file. Solo le ultime 5.000 ricevute da questa installazione sono tracciate. I file dalle versioni precedenti sono esclusi.
- **SSH** utilizza il client OpenSSH Windows e un guscio Linux con GNU coreutils, inclusi head, mktemp e ln con -T. Una connessione rimane disponibile per tre minuti di inattività di default. Il server non richiede un agente installato. La coda locale ammette fino a 24 caricamenti e 256 MB di input in coda. Il limite delle immagini è 48 MB.
- **Aggiornamenti** controlla l'endpoint pubblico GitHub release una volta al giorno. L'installazione rimane manuale. Le statistiche rimangono su questo PC.

Esegui `powershell -File tests\check.ps1` con l’SDK .NET 10 per i controlli locali. L'interfaccia utente e i controlli degli appunti girano su stazioni finestra Windows private con immagini sintetiche. Usa `-Benchmark` per misurazioni 4K e 8K o `-SoakSeconds 300` per controlli ripetuti di anteprima e editor. L'opzionale `-SshTest` richiede le impostazioni di porta SSH predefinita e identità e invia tre immagini sintetiche a un directory temporaneo unico sul server configurato, poi rimuove i file di test verificati.

## 🔧 Configurazione

Le impostazioni sono memorizzate in `%APPDATA%\ScreenshotUploader\config.json` (di solito le modifichi nell'app), nello stesso formato della versione Mac:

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

- `host` può essere un alias da `~/.ssh/config`; allora `user`, `port` e la chiave possono tutti provenire da lì.
- `port` e `identity_file` (percorso a una chiave privata) sono opzionali.
- `hotkey`: `""` disattiva l'abbreviazione. `notifications: false` mantiene solo le notifiche di errore.

Il registro è in `%APPDATA%\ScreenshotUploader\uploader.log` (**Opzioni → Apri registro**).

### 🔑 Chiavi SSH

I caricamenti non mai richiedono una password, quindi l'autenticazione per chiave deve funzionare prima. In PowerShell:

```powershell
ssh-keygen -t ed25519                     # if you don't already have a key
type $env:USERPROFILE\.ssh\id_ed25519.pub | ssh you@example.com "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys"
ssh you@example.com "echo ok"             # should print ok without asking for anything
```

Al primo collegamento l’app accetta la chiave del server e la memorizza in `~/.ssh/known_hosts`. Se la chiave cambia, il caricamento si interrompe con un avviso. Il pulsante **Test** nelle impostazioni esegue lo stesso controllo.

Le chiemie protette da una passphrase funzionano tramite il servizio Windows `ssh-agent` (*Servizi → OpenSSH Authentication Agent → Automatic*, poi `ssh-add`).

## 🐛 Risoluzione problemi

- **Caricamento fallito** — clicca **Test** accanto al server: la ragione è mostrata lì. Solitamente la chiave non è installata sul server, il nome utente è errato o l'host non è raggiungibile.
- **"The server's host key doesn't match"** — il server potrebbe essere stato reinstallato o l’indirizzo potrebbe ora puntare altrove. Solo dopo aver verificato la modifica, esegui `ssh-keygen -R <host>` e ripeti il **Test**.
- **"The OpenSSH client isn't installed"** — aggiungilo in *Impostazioni → Sistema → Funzionalità facoltative → Client OpenSSH*. È incluso per impostazione predefinita in Windows 10 dalla versione 1809 e in Windows 11.
- **Dopo uno screenshot non succede nulla** — verifica che l’icona non sia grigia (pausa) e che lo strumento copi l’immagine negli appunti. Strumento di cattura lo fa, mentre altri programmi salvano solo un file.
- **L'abbreviazione non funziona** — un altro programma potrebbe averla occupata: le Impostazioni mostrano
- **Nessuna notifica** — verifica le impostazioni delle notifiche nell’app. Gli avvisi compatti compaiono accanto all’area di notifica.

## 🧰 Aggiornamento da 1.x (Python)

La versione 2 è stata riscritta come app nativa. Al primo avvio importa i server da `config.json`. Se la vecchia versione parte ancora con Windows, propone di disattivarla spostando `ScreenshotUploader.vbs` in `%APPDATA%\ScreenshotUploader\legacy-backup` e di avviare la nuova versione all’accesso.

La versione Python vive in [`legacy/`](legacy) per riferimento, e nella [v1.1.0](https://github.com/mdrzn/windows-screenshot-uploader/releases/tag/v1.1.0).

## 📄 Licenza

GPL-3.0-or-later — realizzata da [mdrzn](https://github.com/mdrzn). Vedi [LICENSE](LICENSE).
