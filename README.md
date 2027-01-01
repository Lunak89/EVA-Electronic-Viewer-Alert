# EVA – Electronic Viewer Alert

<h2 align="center">
  <a href="https://github.com/Lunak89/EVA-Electronic-Viewer-Alert/releases/latest">📥 Download / Herunterladen</a>
</h2>

<p align="center">
  <a href="#deutsch">🇩🇪 Deutsch</a>
  &nbsp;·&nbsp;
  <a href="#english">🇬🇧 English</a>
</p>

<a id="deutsch"></a>

## Deutsch

EVA meldet Zuschauern unter Windows 10 und 11, sobald ein Twitch-Kanal live
geht. Dazu gibt es eine Windows-Meldung im Kommandozentralen-Stil und eine
kleine Anzeige direkt in der Taskleiste, ähnlich wie NetSpeedMonitor.

Ein Projekt von [Lunak89](https://www.twitch.tv/lunak89), der auf Twitch
Command & Conquer streamt.

### So sieht EVA aus

![Windows-Meldung von EVA, wenn lunak89 live geht](docs/images/notification.png)

![Anzeige in der Taskleiste: drei Kanäle live](docs/images/taskbar.png)

![Einstellungen von EVA mit Reitern](docs/images/settings.png)

### Funktionen

- Beliebig viele Kanäle, `lunak89` ist vorbelegt
- Live-Status ohne Anmeldung (bis 19 Kanäle)
- Windows-Meldung mit Banner, Profilbild, Spiel und Titel sowie den Knöpfen
  "Ansehen" und "Schließen"
- Pro Kanal: Live-Alarm ja/nein, Stream automatisch öffnen ja/nein
- Anzeige in der Taskleiste in Grün, Hintergrund wahlweise transparent
- Symbol im Infobereich mit der Zahl der Live-Kanäle
- Eigene Töne für Start, Live und Verbindungsverlust (WAV oder MP3)
- Bei Vollbild still: kein Ton und nichts öffnet sich automatisch
- Updates einmal am Tag prüfen, Installation erst nach Rückfrage
- "EVA entfernen" in den Einstellungen räumt Autostart, Daten,
  Verknüpfungen und Registry-Einträge auf
- Einrichtung beim ersten Start: Kopie nach `%LOCALAPPDATA%\Programs\EVA`,
  Startmenü-Eintrag, Autostart nach Rückfrage, Hinweis beim Start aus der ZIP
- Streams im gewählten Browser öffnen, auf Wunsch als neues Fenster
- Twitch-Anmeldung, um gefolgte Kanäle zu importieren, ab 20 Kanälen Pflicht
- Deutsch und Englisch, folgt der Windows-Sprache

### Download und Start

1. Oben auf **Download** klicken und `EVA-x.y.z.zip` herunterladen.
2. ZIP entpacken und `EVA.exe` starten. Es muss nichts installiert werden.
3. Windows warnt eventuell vor einer unbekannten App, weil EVA nicht
   digital signiert ist: "Weitere Informationen", dann "Trotzdem ausführen".
4. Beim ersten Start richtet EVA sich ein: Kopie nach
   `%LOCALAPPDATA%\Programs\EVA`, Startmenü-Eintrag und Autostart nach
   Rückfrage.

Mehr dazu in [docs/LIESMICH.txt](docs/LIESMICH.txt). Die Datei liegt auch
im ZIP.

### Datenschutz und Anmeldung

- Ohne Anmeldung fragt EVA dieselbe öffentliche Schnittstelle ab wie die
  Twitch-Webseite (`gql.twitch.tv`). Sie ist nicht offiziell dokumentiert.
  Ändert Twitch sie, zeigt EVA einen Hinweis und bietet die Anmeldung an.
- Mit Anmeldung fragt EVA ausschließlich die offizielle Twitch-API ab,
  nicht mehr `gql.twitch.tv`.
- Bis 19 Kanäle ist die Anmeldung freiwillig. Ab 20 Kanälen in der Liste ist
  sie Pflicht, ohne sie prüft EVA dann nicht, wer live ist.
- Die Anmeldung nutzt den
  [Device Code Flow](https://dev.twitch.tv/docs/authentication/getting-tokens-oauth/)
  von Twitch. Sie läuft im Browser auf twitch.tv, EVA sieht kein Passwort.
- Einziges Recht: `user:read:follows` (gefolgte Kanäle lesen).
- Das Token liegt mit Windows-DPAPI verschlüsselt in `%LOCALAPPDATA%\EVA`.
- EVA öffnet nur Adressen auf `twitch.tv` und die Release-Seiten dieses
  Repositorys.

### Updates

- EVA fragt höchstens einmal am Tag `api.github.com` nach dem neuesten
  Release dieses Repositorys. Entwürfe und Vorabversionen zählen nicht.
- Installiert wird erst nach Rückfrage. Bei Vollbild fragt EVA später.
- EVA lädt nur `EVA-x.y.z.zip` aus den Releases dieses Repositorys,
  vergleicht Größe und SHA-256 mit den Angaben von GitHub und prüft
  Produktname und Version der neuen `EVA.exe`.
- Aus der ZIP werden nur `EVA.exe`, `EVA.exe.config`, `LIESMICH.txt` und
  Dateien in `sounds/` übernommen. Vorhandene Töne werden nie ersetzt.
- Austausch ohne Hilfsprogramm: Die laufende `EVA.exe` wird in
  `EVA.exe.old` umbenannt, die neue eingesetzt und gestartet. Die alte
  Datei löscht die neue Version beim Start. Bei einem Fehler wird der
  alte Stand wiederhergestellt.

### Hinweis zu Twitch und EA

EVA ist ein inoffizielles Fan-Projekt. Es steht in keiner Verbindung zu
Twitch Interactive oder zu Electronic Arts. "EVA" im Namen ist eine
Anspielung auf den Computer aus Command & Conquer.

### Lizenz

[MIT](LICENSE)

### Bauen

Voraussetzung: .NET SDK 6 oder neuer (für SDK-Projekte mit .NET Framework
4.8). Zielsystem braucht nur das in Windows enthaltene .NET Framework 4.8.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Ergebnis: `dist\EVA-<Version>.zip` mit `EVA.exe`, `EVA.exe.config`,
`sounds\` und `LIESMICH.txt`.

Zum Veröffentlichen: Version in `src/EVA/EVA.csproj` erhöhen, `build.ps1`
ausführen, Release mit Tag `vX.Y.Z` anlegen und die ZIP anhängen. GitHub
erzeugt die SHA-256-Prüfsumme selbst.

Für die Anmeldung steht in `src/EVA/Twitch/Model.cs` die Client-ID einer
öffentlichen Twitch-App (`TwitchApp.ClientId`). Für eine eigene Fassung
eine eigene App unter [dev.twitch.tv/console](https://dev.twitch.tv/console)
anlegen, Client-Typ "Öffentlich".

#### Testschalter

- `EVA.exe --data <Ordner>`: eigener Datenordner, kein Autostart-Eintrag
- `--selftest <Ordner> [--logins a,b]`: Prüflauf ohne Oberfläche
- `--test-notification`, `--settings`, `--exit-after <Sekunden>`
- Umgebungsvariablen `EVA_TEST_GQL_BROKEN=1` und `EVA_TEST_POLL_MS=2500`
- Update-Test (nur zusammen mit `--data`):
  `EVA_TEST_UPDATE_API=http://127.0.0.1:<Port>/latest.json` und
  `EVA_TEST_UPDATE_AUTOCONFIRM=1`

### Aufbau

| Ordner | Inhalt |
|---|---|
| `src/EVA/Twitch` | Abfrage ohne Anmeldung, Helix-API, Anmeldung |
| `src/EVA/Notify` | Windows-Meldung, Banner, Profilbilder, Töne |
| `src/EVA/UI` | Taskleisten-Anzeige, Einstellungen, Dialoge |
| `src/EVA/Setup` | Einrichtung beim ersten Start, Verknüpfungen |
| `src/EVA/Open` | Stream im gewählten Browser öffnen |
| `src/EVA/Update` | Auto-Updater |
| `sounds` | Platzhalter-Töne, durch eigene ersetzbar |
| `tools` | Skripte für Icon und Platzhalter-Töne |
| `docs` | Anleitung für Nutzer, Testliste für Windows 11, Bilder |

<a id="english"></a>

## English

EVA notifies viewers on Windows 10 and 11 as soon as a Twitch channel goes
live. It shows a command-center style Windows notification and a small
display directly on the taskbar, similar to NetSpeedMonitor.

A project by [Lunak89](https://www.twitch.tv/lunak89), who streams Command &
Conquer on Twitch.

### What EVA looks like

![EVA's Windows notification when lunak89 goes live](docs/images/notification.png)

![Taskbar display: three channels live](docs/images/taskbar.png)

![EVA settings with tabs](docs/images/settings.png)

The screenshots show the German interface. EVA follows the Windows language
and can be switched to English in the settings.

### Features

- Any number of channels, `lunak89` is preset
- Live status without signing in (up to 19 channels)
- Windows notification with banner, profile picture, game and title, plus
  "Watch" and "Close" buttons
- Per channel: live alert yes/no, open stream automatically yes/no
- Taskbar display in green, background optionally transparent
- Notification area icon with the number of live channels
- Your own sounds for start, live and connection lost (WAV or MP3)
- Quiet in full screen: no sound and nothing opens automatically
- Checks for updates once a day, installs only after asking
- "Remove EVA" in the settings cleans up autostart, data, shortcuts and
  registry entries
- Setup on first start: copy to `%LOCALAPPDATA%\Programs\EVA`, Start menu
  entry, autostart after asking, hint when started from the ZIP
- Opens streams in the browser of your choice, optionally as a new window
- Twitch sign-in to import the channels you follow, required from 20 channels
- German and English, follows the Windows language

### Download and start

1. Click **Download** at the top and download `EVA-x.y.z.zip`.
2. Unzip it and run `EVA.exe`. Nothing needs to be installed.
3. Windows may warn about an unknown app because EVA is not digitally
   signed: "More info", then "Run anyway".
4. On first start, EVA sets itself up: copy to `%LOCALAPPDATA%\Programs\EVA`,
   Start menu entry and autostart after asking.

More in [docs/LIESMICH.txt](docs/LIESMICH.txt) (German and English). The
file is also in the ZIP.

### Privacy and sign-in

- Without signing in, EVA uses the same public interface as the Twitch
  website (`gql.twitch.tv`). It is not officially documented. If Twitch
  changes it, EVA shows a notice and offers the sign-in.
- When signed in, EVA only uses the official Twitch API, no longer
  `gql.twitch.tv`.
- Up to 19 channels, signing in is optional. From 20 channels in your list it
  is required; without it EVA does not check who is live.
- Signing in uses Twitch's
  [device code flow](https://dev.twitch.tv/docs/authentication/getting-tokens-oauth/).
  It happens in your browser on twitch.tv, EVA never sees a password.
- Only permission: `user:read:follows` (read followed channels).
- The token is stored encrypted with Windows DPAPI in `%LOCALAPPDATA%\EVA`.
- EVA only opens addresses on `twitch.tv` and the release pages of this
  repository.

### Updates

- At most once a day, EVA asks `api.github.com` for the latest release of
  this repository. Drafts and pre-releases don't count.
- Nothing is installed without asking. In full screen, EVA asks later.
- EVA only downloads `EVA-x.y.z.zip` from this repository's releases,
  compares size and SHA-256 with GitHub's data and checks the product name
  and version of the new `EVA.exe`.
- Only `EVA.exe`, `EVA.exe.config`, `LIESMICH.txt` and files in `sounds/`
  are taken from the ZIP. Existing sounds are never replaced.
- Swap without a helper program: the running `EVA.exe` is renamed to
  `EVA.exe.old`, the new one is put in place and started. The new version
  deletes the old file on start. If anything fails, the previous state is
  restored.

### Note on Twitch and EA

EVA is an unofficial fan project. It is not affiliated with Twitch
Interactive or Electronic Arts. "EVA" in the name is a nod to the computer
voice from Command & Conquer.

### License

[MIT](LICENSE)

### Building

Requirement: .NET SDK 6 or newer (for SDK-style projects targeting .NET
Framework 4.8). The target PC only needs the .NET Framework 4.8 that comes
with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Result: `dist\EVA-<version>.zip` with `EVA.exe`, `EVA.exe.config`,
`sounds\` and `LIESMICH.txt`.

To publish: raise the version in `src/EVA/EVA.csproj`, run `build.ps1`,
create a release with tag `vX.Y.Z` and attach the ZIP. GitHub computes the
SHA-256 checksum itself.

For sign-in, `src/EVA/Twitch/Model.cs` contains the client ID of a public
Twitch app (`TwitchApp.ClientId`). For your own build, create your own app
at [dev.twitch.tv/console](https://dev.twitch.tv/console), client type
"Public".

#### Test switches

- `EVA.exe --data <folder>`: separate data folder, no autostart entry
- `--selftest <folder> [--logins a,b]`: test run without UI
- `--test-notification`, `--settings`, `--exit-after <seconds>`
- Environment variables `EVA_TEST_GQL_BROKEN=1` and `EVA_TEST_POLL_MS=2500`
- Update test (only together with `--data`):
  `EVA_TEST_UPDATE_API=http://127.0.0.1:<port>/latest.json` and
  `EVA_TEST_UPDATE_AUTOCONFIRM=1`

### Project layout

| Folder | Contents |
|---|---|
| `src/EVA/Twitch` | Checks without sign-in, Helix API, sign-in |
| `src/EVA/Notify` | Windows notification, banner, profile pictures, sounds |
| `src/EVA/UI` | Taskbar display, settings, dialogs |
| `src/EVA/Setup` | Setup on first start, shortcuts |
| `src/EVA/Open` | Opening streams in the chosen browser |
| `src/EVA/Update` | Auto-updater |
| `sounds` | Placeholder sounds, replaceable with your own |
| `tools` | Scripts for the icon and placeholder sounds |
| `docs` | User guide, Windows 11 test list, images |
