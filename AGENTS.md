# AGENTS.md – Leitfaden für Menschen und KIs

> Diese Datei ist die **verbindliche Arbeitsanleitung** für alle, die an XC arbeiten: Erik, Freunde, Claude Code und andere KI-Assistenten.
> Wer neu ist: zuerst diese Datei lesen, dann [`PLAN.md`](./PLAN.md) (aktuelle Phase), dann die passende Datei in `docs/`.
> `CLAUDE.md` importiert diese Datei. **Regeln nur hier pflegen**, nicht doppelt.

---

## 1. Projekt in 30 Sekunden

| | |
|---|---|
| **Was** | **XC Core**: modulares Mod-Framework für Beat Saber (eigenes Menü, Module live an/aus). **XC Multiplayer**: eigenes MP-Modul + Server. **XC Voice** (geplant): spielweiter & MP-Voice-Chat |
| **Zielversionen** | PC **1.40.8** (aktiv) & **1.44.1** (geplant) · Meta Quest **1.40.8** & **1.45.3** (C++/Scotland2, geplant – siehe `docs/quest-architecture.md`) |
| **Client** | C#, **net472**, BSIPA 4.3.6 · SiraUtil 3.2.1 · BSML 1.12.5 · SongCore 3.15.3 |
| **Server** | C#, **.NET 10**, ASP.NET Core Minimal API + LiteNetLib (UDP), Docker |
| **Gemeinsam** | `XC.Protocol` (netstandard2.0) – Pakete für Client **und** Server |
| **Nicht verwendet** | Vanilla-Multiplayer, MultiplayerCore, BeatTogether, ChatPlexSDK (nur als Inspiration gelesen) |

---

## 2. Goldene Regeln (nicht verhandelbar)

1. **Lesbarkeit vor Cleverness.** Kurze Methoden, sprechende Namen, keine Tricks ohne Kommentar.
2. **Spiel-Interna nur in `Game/V<Version>/`.** Alles andere nutzt Interfaces aus `Game/Abstractions/`. Spiel-Typen verlassen den Adapter nie.
3. **Module kennen nur die öffentliche XC-Core-API:** `XC.Core.Api` (Modulsystem, `XcModuleBehaviour`, `XcPageFlowCoordinator`), `XC.Core.Networking` (spielunabhängiger Client `XcConnection`) und `XC.Core.Config` (`JsonConfigStore`). Module referenzieren sich nie gegenseitig direkt.
4. **Client und Server teilen sich `XC.Protocol`.** Pakete werden nie doppelt definiert.
5. **Der Server vertraut dem Client nicht:** Er prüft Rechte, Größen und Wertebereiche, und Entscheidungen (Start, Host, Regeln) trifft nur der Server.
6. **Jeder Spiel-Berührungspunkt ist dokumentiert:** Patch-Header (§5.3) + Eintrag in `docs/game-hooks.md`.
7. **Jedes Paket ist dokumentiert und getestet:** `docs/protocol.md` + Roundtrip-Test + Größentest.
8. **Doku im selben Commit wie der Code.**
9. **Keine Spiel-DLLs, keine dekompilierten Spiel-Quelltexte, keine Secrets ins Repo.**
10. **Nichts raten.** Spiel-Signaturen, Versionsnummern und APIs werden geprüft (Decompiler, `game-hooks.md`, offizielle Doku) oder ausdrücklich als „unverifiziert" markiert.
11. **Fehler bleiben lokal:** Ein kaputtes Feature/Modul deaktiviert sich selbst und crasht weder das Spiel noch andere Module.

---

## 3. Repository-Karte

```
AGENTS.md · CLAUDE.md · PLAN.md · README.md · CHANGELOG.md
deploy/docker-compose.yml
docs/
  architecture.md · module-system.md · protocol.md · game-hooks.md
  version-matrix.md · server-operations.md · updating-game-version.md
  test-harness.md · windows-dev.md · quest-architecture.md
  features/*.md                 ← Spezifikation VOR dem Code
src/
  Client.Build.props · Client.Build.targets
  XC.Protocol/                  ← netstandard2.0: Pakete, Modelle, Konstanten
  XC.Core/                      ← net472, BSIPA-Plugin "XC.Core"
    Api/                        ← öffentliche API für Module (IXcModule, Dienste)
    Modules/                    ← Registry, Lebenszyklus, Fehler-Isolation
    UI/                         ← XC-Menü, Theme (Aqua), Navigation
    Config/ · Installers/ · Networking/ · Time/
  XC.Multiplayer/               ← net472, BSIPA-Plugin "XC.Multiplayer" (Modul)
    Session/ · Lobby/ · Gameplay/ · Avatars/ · UI/ · Config/ · Installers/
    Game/Abstractions/ · Game/V1_40_8/
  XC.Sample/                    ← Beispielmodul
  XC.Server/                    ← .NET 10 + Dockerfile
quest/                          ← (geplant, Phase 14) C++20-Clients für Meta Quest
third_party/LiteNetLib/         ← MIT, gebaut als Assembly "XC.LiteNetLib" (Ablösung durch ENet in Phase 11)
tests/  XC.Protocol.Tests/ · XC.Server.Tests/
tools/  XC.FakeClient/ · XC.TestHarness/ · harness/ · scripts/
```

**Erlaubte Abhängigkeiten (nur in Pfeilrichtung):**
```
XC.Multiplayer ──► XC.Core.Api ──► XC.Protocol
XC.Server ───────────────────────► XC.Protocol
XC.Core.Networking ──► XC.LiteNetLib     (nur hier!)
Features ──► Game/Abstractions ◄── Game/V1_40_8
```

---

## 4. Bauen, Starten, Testen

### 4.1 Voraussetzungen (Windows-Gaming-PC)
- Beat Saber 1.40.8 über BSManager, gemoddet (BSIPA + Abhängigkeiten aus §1)
- Visual Studio 2022 oder Rider mit BeatSaberModdingTools; .NET SDK
- Je Client-Projekt eine `*.csproj.user` (nicht im Git):
  ```xml
  <Project>
    <PropertyGroup>
      <BeatSaberDir>D:\BSManager\BSInstances\1.40.8</BeatSaberDir>
    </PropertyGroup>
  </Project>
  ```

### 4.2 Befehle
```powershell
dotnet build src/XC.Core -c Debug              # Client, kopiert nach Plugins/
dotnet build src/XC.Multiplayer -c Debug
dotnet test                                      # Protocol- + Server-Tests (ohne Spiel)
dotnet run --project src/XC.Server               # Server lokal
dotnet run --project tools/XC.FakeClient -- --room ABCD --bots 2
docker build -f src/XC.Server/Dockerfile -t xc-server .
```

### 4.2a Linux / Homelab / ohne Spiel
- Entwickelt und getestet wird auf Eriks **Homelab** (Linux). Der Server zieht erst am Ende auf den Rootserver um.
- Ohne Spiel-Dateien: `dotnet test XC.NoGame.slnf` (Protokoll, Server, FakeClient, Tests).
- Mit Spiel-Dateien (Homelab: `/home/CodeProjects/BeatSaber-1.40.8`, per DepotDownloader geladen, nie ins Repo): `dotnet build XC.sln` baut zusätzlich die Spiel-Plugins und kopiert sie nach `Plugins/`/`Libs/` des Spielordners. Starten lässt sich das Spiel dort nicht (kein Windows, keine GPU/VR): Spieltests macht Erik unter Windows.
- Gemeinsame Build-Logik der Spiel-Plugins: `src/Client.Build.props` + `src/Client.Build.targets`.
- Ende-zu-Ende ohne Spiel: Server starten, dann `dotnet run --project tools/XC.FakeClient -- --scenario smoke --bots 3` (Exit-Code 0 = bestanden).
- `src/XC.Core/Networking/**` und `src/XC.Core/Time/LocalClock.cs` werden zusätzlich in FakeClient und Server-Tests kompiliert (verlinkte Dateien). **Dort sind Spiel- und Unity-Typen verboten.**

### 4.2b Spiel auf dem Homelab (Sealskin-Container)
- Testinstallation: Host `/opt/sealskin/storage/admin/xcrafttm/Games/BeatSaber-1.40.8` = im Container `/config/Games/BeatSaber-1.40.8` (BSIPA manuell eingerichtet, `steam_appid.txt`). Die `*.csproj.user` auf dem Homelab zeigen dorthin.
- Container: Sealskin „Gaming Desktop" (Name wechselt pro Sitzung, `docker ps --filter ancestor=ghcr.io/xcrafttm/sealskin-gaming:latest`). Steam muss laufen und angemeldet sein.
- Start: `docker exec -u abc -d -e DISPLAY=:1 -e HOME=/config <container> /config/Games/run-beatsaber.sh` (GE-Proton, fpfc). Log: `<Spielordner>/Logs/_latest.log`.
- Screenshot: `xwd -id <fenster>` im Container, dann `python3 /home/CodeProjects/tools/scripts/xwd2png.py` auf dem Host.
- **Automatische Tests:** `tools/harness/xcharness.py` + Plugin `XC.TestHarness` (siehe `docs/test-harness.md`). Jede Spiel-Änderung bekommt ein Szenario, das vor dem Commit grün sein muss.
- Grenzen: Radeon 740M, kein VR. Für Menüs, Abläufe und Logs gut, für Gefühl und Timing im VR nicht.

### 4.3 Im Spiel testen
- Ohne VR: Startargument `fpfc`. Log: `<BeatSaberDir>\Logs\_latest.log`, unsere Zeilen beginnen mit `[XC.`
- Mitspieler simulieren: `XC.FakeClient`

### 4.4 Für KIs
- Du kannst das Spiel nicht starten. Nach Änderungen: bauen/testen, was geht, und **konkrete Testschritte für Erik** aufschreiben (was klicken, was im Log stehen sollte).
- Wenn ein Build mangels Spiel-DLLs nicht möglich ist, das klar sagen statt Erfolg zu behaupten.
- Server-/Protokoll-Logik immer mit Tests absichern; dafür gibt es keine Ausrede.

---

## 5. Code-Stil

### 5.1 Benennung & Struktur
- **Namenskollisionen:** Das Spiel hat viele Typen im globalen Namespace (z. B. `MultiplayerMenuInstaller`), die gleichnamige eigene Typen überdecken. Vor jedem Commit `python3 tools/scripts/check_name_clashes.py` ausführen (prüft gegen das lokale Dekompilat). Bisherige Fälle: `MultiplayerMenuInstaller` (→ `Mp*Installer`), `ResultsViewController` (→ `RoundResultsViewController`, hatte das Hauptmenü des Spiels zerstört), `SongSelectionMode` aus BGNetCore (→ `SongPickMode`; das Skript prüft deshalb auch `XC.Protocol`).
- Methoden namens `Start`, `Update`, `Awake` usw. in MonoBehaviours (auch ViewControllern) **nie** für eigene Zwecke verwenden: Unity ruft sie automatisch auf.
- C#-Standard: `PascalCase` (Typen, Methoden, Properties), `_camelCase` (private Felder), `I`-Präfix (Interfaces), `Async`-Suffix.
- Keine ungarische Notation (`m_`, `l_`, `p_`).
- Ein Typ pro Datei; Dateiname = Typname; Namespace = Ordnerpfad (`XC.Multiplayer.Features.Spectate`).
- Methoden möglichst < 40 Zeilen.
- Keine magischen Zahlen → benannte Konstanten/Config, **mit Einheit**: `private const int PoseSendRateHz = 30;`
- Member-Namen nie als String: `nameof(...)`.
- Dependency Injection (Client: Zenject/SiraUtil, Server: Microsoft.Extensions.DependencyInjection). Keine statischen Singletons außer dem Plugin-Logger beim Start.
- `#nullable enable` überall.
- Zeit: **Serverzeit immer als `long` Millisekunden** und Variablen mit Suffix benennen (`startTimeServerMs`, `songTimeSec`).

### 5.2 Kommentare (Englisch)
- `/// <summary>` für jeden Typ und jedes nicht-private Member; `<remarks>` für das Warum.
- Inline-Kommentare erklären das **Warum**:
  ```csharp
  // Spectators run ~120 ms behind real time so that interpolated remote
  // sabers and locally spawned notes line up.
  ```
- `TODO` nur mit Bereich: `// TODO(spectate): Support Noodle player-track animations.`
- Kein auskommentierter Code im Commit.

### 5.3 Vorlage: Spiel-Patch (nur in `Game/V<x>/Patches/`)
```csharp
namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// Short description of what this patch changes.
    /// </summary>
    /// <remarks>
    /// Target   : TargetGameClass.TargetMethod(ParamType)  (docs/game-hooks.md#anchor)
    /// Kind     : Prefix | Postfix | Transpiler
    /// Purpose  : Why it is needed and which feature uses it.
    /// Verified : 1.40.8
    /// On update: What to check if the target changes.
    /// </remarks>
    internal sealed class ExamplePatch : IAffinity
    {
        private readonly IXcModuleState<MultiplayerModule> _state;

        public ExamplePatch(IXcModuleState<MultiplayerModule> state) => _state = state;

        [AffinityPrefix]
        [AffinityPatch(typeof(TargetGameClass), nameof(TargetGameClass.TargetMethod))]
        private bool BeforeTargetMethod(/* exact original parameters */)
        {
            // Modules can be switched off live, so every patch checks the state.
            // Returning true runs the original method; false skips it.
            return !_state.IsEnabled;
        }
    }
}
```
- SiraUtil-**Affinity** bevorzugen (an Zenject-Kontext gebunden). Weil Module live abschaltbar sind, prüft jeder Patch `IXcModuleState.IsEnabled` (siehe docs/module-system.md). Direktes Harmony nur mit Begründung im Header.
- Patches enthalten **keine Feature-Logik**; sie leiten an ein Adapter-Event weiter.

### 5.4 Vorlage: Adapter-Interface
```csharp
namespace XC.Core.Api.Game
{
    /// <summary>
    /// Starts a beatmap as a regular solo level. Implemented once per game version.
    /// </summary>
    public interface ILevelLauncher
    {
        /// <summary>
        /// Starts the level. <paramref name="options"/> controls start time
        /// (practice), forced modifiers and whether score submission is allowed.
        /// </summary>
        void StartLevel(LevelRef level, LevelStartOptions options);

        /// <summary>Raised when the level ended (cleared, failed, quit).</summary>
        event Action<LevelResult>? LevelFinished;
    }
}
```
`LevelRef`, `LevelStartOptions` und `LevelResult` sind **unsere** Typen.

### 5.5 Vorlage: XC-Modul
```csharp
namespace XC.Multiplayer
{
    /// <summary>
    /// Registers XC Multiplayer with XC Core. Contains no gameplay logic itself.
    /// </summary>
    internal sealed class MultiplayerModule : IXcModule
    {
        public string Id => "XC.Multiplayer";
        public string DisplayName => "Multiplayer";
        public string Description => "Play together on XC servers.";

        /// <summary>Called by XC Core; installers bind module behaviours (which stay idle while disabled).</summary>
        public void Configure(IXcModuleBuilder builder)
        {
            builder.InstallInApp<MpAppInstaller>();
            builder.InstallInMenu<MpMenuInstaller>();
            builder.InstallInGameplay<MpGameplayInstaller>();
            builder.AddSettingsView<MultiplayerSettingsViewController>("Settings");
        }
    }
}
```
(Siehe [`docs/module-system.md`](./docs/module-system.md) für die vollständige `IXcModuleBuilder`-API inkl. `AddMenuPage` und `SetStatusProvider`.)

### 5.6 Vorlage: Paket (in `XC.Protocol/Packets/`)
```csharp
namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: the room's rules changed.</summary>
    /// <remarks>
    /// Id: RoomRules (see PacketId enum) · Version: 1 · Channel: ReliableOrdered
    /// Max size: ~400 bytes (32 mod ids) · Docs: docs/protocol.md#roomrules
    /// </remarks>
    public sealed class RoomRulesPacket : IXcPacket
    {
        public const int MaxForbiddenMods = 32;

        public PacketId Id => PacketId.RoomRules;
        public byte Version => 1;

        /// <summary>BSIPA plugin ids that must not be enabled to get ready.</summary>
        public List<string> ForbiddenModIds { get; } = new();

        public void Write(XcWriter writer) { /* ... */ }

        /// <summary>Must accept every older version of this packet.</summary>
        public void Read(XcReader reader, byte version) { /* ... */ }
    }
}
```
- Neue Felder **nur anhängen** und `Version` erhöhen; `Read` versteht alle älteren Versionen.
- Server prüft beim Lesen Limits (`MaxForbiddenMods`) und verwirft ungültige Pakete.

### 5.7 Logging
- Client: SiraUtil `SiraLog` (injiziert); Server: `ILogger<T>`.
- `Error` = Feature kaputt · `Warn` = unerwartet, aber behandelt · `Info` = Lebenszyklus · `Debug` = Details.
- Keine Logs pro Frame bzw. pro Posen-Paket. User-IDs gekürzt loggen.

### 5.8 Fehlerbehandlung
- Event-Handler, Paket-Handler und Modul-Start fangen Exceptions, loggen sie und deaktivieren **nur** das betroffene Feature/Modul.
- Fehlt ein Spiel-Member (nach Update) → klare Meldung „XC.Multiplayer/Spectate disabled: target X not found".

---

## 6. Abläufe (Checklisten)

### 6.1 Neues Feature
1. `docs/features/<name>.md`: Verhalten, Config, Pakete, Adapter, Server-Logik, Testschritte → von Erik freigeben lassen
2. Pakete in `XC.Protocol` + Tests (§6.2)
3. Server-Logik + Tests (FakeClient-Szenario wenn möglich)
4. Adapter-Interfaces/Implementierung (`Game/…`), dann Feature-Ordner mit Installer, Config, UI
5. Feature-Schalter in den Modul-Einstellungen
6. `game-hooks.md`, `protocol.md`, `CHANGELOG.md` aktualisieren; Testschritte für Erik

### 6.2 Neues Paket
1. Klasse nach §5.6, Eintrag im `PacketId`-Enum (Nummern nie wiederverwenden)
2. `docs/protocol.md`: Id, Version, Richtung, Kanal, Felder, Max-Größe
3. Roundtrip-, Größen- und „alte Version lesen"-Test
4. Handler im Server und Client registrieren

### 6.3 Neue Spielversion (z. B. 1.44.1)
1. `version-matrix.md`: Abhängigkeits-Versionen für die neue Spielversion (BeatMods prüfen)
2. `Game/V1_44_1/` in XC.Core und jedem Modul anlegen (Start: Kopie von `V1_40_8/`)
3. **Jeden** Eintrag in `game-hooks.md` gegen die neuen DLLs prüfen; `Verified:` ergänzen oder anpassen
4. Manifeste (`gameVersion`, `dependsOn`) anpassen
5. Komplette Testliste aller Module durchlaufen; Ergebnis in `version-matrix.md`
6. Server und Protokoll bleiben unverändert (eigenes Protokoll!), außer ein Feature braucht neue Daten.

### 6.4 Neues XC-Modul
1. Neues Projekt `src/XC.<Name>/` (net472), BSIPA-Manifest mit `dependsOn: XC.Core`
2. `IXcModule` implementieren (§5.5); nur `XC.Core.Api` verwenden
3. `docs/module-system.md` (Modul-Liste) + eigene `docs/features/*.md`

### 6.5 Abhängigkeit hinzufügen
Nur nach Rückfrage bei Erik. Eintrag in Manifest/`.csproj` **und** `docs/version-matrix.md`.

---

## 7. Hinweise speziell für KI-Assistenten
- **Kontext laden:** `AGENTS.md` → `PLAN.md` (aktuelle Phase) → `docs/features/<feature>.md` → `docs/game-hooks.md` / `docs/protocol.md`.
- **Spiel-Signaturen nie erfinden.** Fehlt etwas in `game-hooks.md`, Erik konkret bitten (Klasse + Methode), es im Decompiler nachzusehen.
- **Bestehende Struktur einhalten;** vor neuen Dateien prüfen, ob es Passendes gibt.
- **Kleine Schritte**, jeweils mit kurzer Erklärung: welche Dateien, warum.
- **Unsicherheit offen sagen** („nicht im Spiel getestet").
- **Nichts außerhalb des Repos ändern** (Spielordner nur über den Build-Kopierschritt, Server nur nach Freigabe).
- Erik spricht Deutsch: Erklärungen und Doku auf **Deutsch**, Code und Kommentare auf **Englisch**.

---

## 8. Git
- Branches: `main` (läuft immer), `feature/<name>`, `port/<version>`
- Commits: `<bereich>: <was>` – z. B. `server: reject ready when forbidden mods are enabled`
- Ein Commit = ein logischer Schritt inkl. Doku. Nie: Spiel-DLLs, `.csproj.user`, Logs, Secrets/`.env`.

---

## 9. Glossar

| Begriff | Bedeutung |
|---|---|
| **XC Core** | Unser Framework-Plugin: Modulsystem, Menü, gemeinsame Dienste |
| **XC-Modul** | Eigenes Plugin (z. B. XC.Multiplayer), das sich bei XC Core registriert und an/aus schaltbar ist |
| **BSIPA** | Mod-Loader für Beat Saber (PC) |
| **SiraUtil / Zenject** | Dependency Injection + Patch-System (Affinity) |
| **BSML** | UI-Framework (XML-Layouts `.bsml`) |
| **Adapter** | Versionsspezifische Implementierung eines Interfaces aus `Game/Abstractions` |
| **Serverzeit** | Gemeinsame Uhr aller Clients (ms), per Zeit-Sync ermittelt |
| **Live-Replay** | Zuschauen durch lokales Abspielen der Map + Posen/Noten-Ereignisse des Zielspielers |
| **FPFC** | Spiel ohne VR starten (Maus/Tastatur) |
| **FakeClient** | Bot-Client zum Testen von Server und Lobby ohne echte Mitspieler |
