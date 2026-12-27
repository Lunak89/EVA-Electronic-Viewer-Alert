# EVA – Electronic Viewer Alert

<p align="center">
  <a href="https://github.com/Lunak89/EVA-Electronic-Viewer-Alert/releases/latest">
    <img src="https://img.shields.io/github/v/release/Lunak89/EVA-Electronic-Viewer-Alert?label=Download&style=for-the-badge&color=2ea04a" alt="Download EVA">
  </a>
  <br>
  <a href="https://github.com/Lunak89/EVA-Electronic-Viewer-Alert/releases/latest"><b>Download / Herunterladen</b></a>
</p>

EVA meldet Zuschauern unter Windows 10 und 11, sobald ein Twitch-Kanal live
geht. Dazu gibt es eine Windows-Meldung im Kommandozentralen-Stil und eine
kleine Anzeige direkt in der Taskleiste, ähnlich wie NetSpeedMonitor.

Ein Projekt von [Lunak89](https://www.twitch.tv/lunak89), der auf Twitch
Command & Conquer streamt.

*English summary below.*

## So sieht EVA aus

![Windows-Meldung von EVA, wenn lunak89 live geht](docs/images/notification.png)

![Anzeige in der Taskleiste: drei Kanäle live](docs/images/taskbar.png)

![Einstellungen von EVA mit Reitern](docs/images/settings.png)

## Funktionen

- Beliebig viele Kanäle, `lunak89` ist vorbelegt
- Live-Status ohne Anmeldung
- Windows-Meldung mit Banner, Profilbild, Spiel und Titel sowie den Knöpfen
  "Ansehen" und "Schließen"
- Pro Kanal: melden ja/nein, Stream automatisch öffnen ja/nein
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
- Optionale Twitch-Anmeldung, um gefolgte Kanäle zu importieren
- Deutsch und Englisch, folgt der Windows-Sprache

## Download und Start

Siehe [docs/LIESMICH.txt](docs/LIESMICH.txt). Die Datei liegt auch im ZIP.

## Datenschutz und Anmeldung

- Ohne Anmeldung fragt EVA dieselbe öffentliche Schnittstelle ab wie die
  Twitch-Webseite (`gql.twitch.tv`). Sie ist nicht offiziell dokumentiert.
  Ändert Twitch sie, zeigt EVA einen Hinweis und bietet die Anmeldung an.
- Die Anmeldung ist freiwillig und nutzt den
  [Device Code Flow](https://dev.twitch.tv/docs/authentication/getting-tokens-oauth/)
  von Twitch. Sie läuft im Browser auf twitch.tv, EVA sieht kein Passwort.
- Einziges Recht: `user:read:follows` (gefolgte Kanäle lesen).
- Das Token liegt mit Windows-DPAPI verschlüsselt in `%LOCALAPPDATA%\EVA`.
- EVA öffnet nur Adressen auf `twitch.tv` und die Release-Seiten dieses
  Repositorys.

## Updates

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
- Zum Veröffentlichen: Version in `src/EVA/EVA.csproj` erhöhen,
  `build.ps1` ausführen, Release mit Tag `vX.Y.Z` anlegen und die ZIP
  anhängen. GitHub erzeugt die SHA-256-Prüfsumme selbst.

## Hinweis zu Twitch und EA

EVA ist ein inoffizielles Fan-Projekt. Es steht in keiner Verbindung zu
Twitch Interactive oder zu Electronic Arts. "EVA" im Namen ist eine
Anspielung auf den Computer aus Command & Conquer.

## Lizenz

[MIT](LICENSE)

## Bauen

Voraussetzung: .NET SDK 6 oder neuer (für SDK-Projekte mit .NET Framework
4.8). Zielsystem braucht nur das in Windows enthaltene .NET Framework 4.8.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Ergebnis: `dist\EVA-<Version>.zip` mit `EVA.exe`, `EVA.exe.config`,
`sounds\` und `LIESMICH.txt`.

Für die Anmeldung muss in `src/EVA/Twitch/Model.cs` die Client-ID einer
Twitch-App stehen (`TwitchApp.ClientId`). Anlegen unter
[dev.twitch.tv/console](https://dev.twitch.tv/console), Client-Typ
"Öffentlich". Ohne Client-ID ist die Anmeldung ausgeblendet.

### Testschalter

- `EVA.exe --data <Ordner>`: eigener Datenordner, kein Autostart-Eintrag
- `--selftest <Ordner> [--logins a,b]`: Prüflauf ohne Oberfläche
- `--test-notification`, `--settings`, `--exit-after <Sekunden>`
- Umgebungsvariablen `EVA_TEST_GQL_BROKEN=1` und `EVA_TEST_POLL_MS=2500`
- Update-Test (nur zusammen mit `--data`):
  `EVA_TEST_UPDATE_API=http://127.0.0.1:<Port>/latest.json` und
  `EVA_TEST_UPDATE_AUTOCONFIRM=1`

## Aufbau

| Ordner | Inhalt |
|---|---|
| `src/EVA/Twitch` | Abfrage ohne Anmeldung, Helix-API, Anmeldung |
| `src/EVA/Notify` | Windows-Meldung, Banner, Profilbilder, Töne |
| `src/EVA/UI` | Taskleisten-Anzeige, Einstellungen, Dialoge |
| `sounds` | Platzhalter-Töne, durch eigene ersetzbar |
| `tools` | Skripte für Icon und Platzhalter-Töne |
| `docs` | Anleitung für Nutzer, Testliste für Windows 11 |

## English summary

EVA notifies viewers on Windows 10 and 11 when Twitch channels go live, with
a command-center style Windows notification and a small display embedded in
the taskbar. It works without signing in. An optional Twitch sign-in (device
code flow, scope `user:read:follows`) lets users import the channels they
follow. Built with C# and .NET Framework 4.8, so the target PC needs nothing
extra. Build with `build.ps1`.

A project by [Lunak89](https://www.twitch.tv/lunak89), who streams Command &
Conquer on Twitch.
