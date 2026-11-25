# Modulsystem (XC Core)

> Stand: Phase 1, umgesetzt in `src/XC.Core/Api` und `src/XC.Core/Modules`. Im Spiel geladen (Homelab, Sealskin-Container, fpfc): Modul wird gefunden und installiert.

## Idee
Jedes Modul ist ein **eigenes BSIPA-Plugin** (eigene DLL, `dependsOn: XC.Core`). Es enthält genau eine Klasse, die `IXcModule` implementiert. XC Core findet diese Klasse selbst, ein statisches Registrieren ist nicht nötig.

```
BSIPA lädt alle Plugins  →  XC.Core.Init  →  registriert je einen SiraUtil-Hook für App, Menü, Solo-Level
Aufbau App-Kontext       →  sucht in allen aktivierten Plugins nach IXcModule (erst hier, weil BSIPA
                            XC.Core vor den Modulen initialisiert)
                         →  ruft Configure(builder) je Modul (Fehler → Modul „Fehler")
                         →  bindet IXcModuleState<TModule> je Modul in den App-Container
Szenenwechsel (Menü/Spiel)  →  Installer aller Module laufen (außer Status „Fehler")
Schalter im XC-Menü         →  sofort: EnabledChanged → XcModuleBehaviour.OnModuleEnabled/-Disabled
```

### An/Aus sofort, ohne Szenenwechsel (wie BeatSaberPlus)
- Die Bindungen eines Moduls sind **immer installiert**, ein abgeschaltetes Modul ist geladen, aber untätig.
- Der Schalter speichert sofort in `UserData/XC/XC.Core.json` und löst `IXcModuleState.EnabledChanged` aus.
- Modul-Logik erbt von `XcModuleBehaviour<TModule>` und implementiert `OnModuleEnabled()` (Events abonnieren, UI zeigen …) und `OnModuleDisabled()` (alles rückgängig machen). Beides läuft auch beim Kontext-Start bzw. -Ende.
- **Affinity-Patches** bleiben aktiv, solange der Kontext lebt, und müssen deshalb selbst prüfen: `if (!_state.IsEnabled) return true;` (Original läuft unverändert).
- Pflicht für Modul-Autoren: Nach `OnModuleDisabled()` darf das Modul **keinen sichtbaren Effekt** mehr haben.

### Fehler-Isolation
- Wirft `Configure`, ein Installer oder `OnModuleEnabled/Disabled` eine Exception (oder meldet das Modul `ReportFailure`), wird **nur dieses Modul** als `Failed` markiert, sofort deaktiviert und bis zum Spielneustart nicht mehr installiert. Der Fehler steht im Log und im XC-Menü.

## API (`XC.Core.Api`)

```csharp
public interface IXcModule
{
    string Id { get; }            // "XC.Multiplayer" (= BSIPA-Plugin-Id)
    string DisplayName { get; }   // "Multiplayer"
    string Description { get; }
    void Configure(IXcModuleBuilder builder);
}

public interface IXcModuleBuilder
{
    void InstallInApp<TInstaller>() where TInstaller : Zenject.Installer;
    void InstallInMenu<TInstaller>() where TInstaller : Zenject.Installer;
    void InstallInGameplay<TInstaller>() where TInstaller : Zenject.Installer;   // Solo-Level (StandardGameplay)
}

public interface IXcModuleState<TModule> : IXcModuleState     // injizieren!
{
    string ModuleId { get; }
    bool IsEnabled { get; }
    event Action<bool>? EnabledChanged;
    void ReportFailure(string where, Exception exception);
}

public abstract class XcModuleBehaviour<TModule> : IInitializable, IDisposable
{
    protected abstract void OnModuleEnabled();
    protected abstract void OnModuleDisabled();
}
```
Binden: `Container.BindInterfacesAndSelfTo<MyBehaviour>().AsSingle();`

**Seiten im XC-Menü:** `builder.AddMenuPage<TFlowCoordinator>("Titel")` mit `TFlowCoordinator : XcPageFlowCoordinator`. Der Menü-Installer des Moduls bindet den Flow-Coordinator (`FromNewComponentOnNewGameObject().AsSingle()`). XC Core zeigt einen Knopf, solange das Modul aktiv ist; `Close()` bzw. der Zurück-Knopf führt ins XC-Menü zurück.

**Seiten von außerhalb öffnen:** `IXcPages.OpenFromMainMenu<TPage>()` (im Menü-Kontext injizieren) zeigt eine Seite direkt aus dem Hauptmenü; `Close()` kehrt dann dorthin zurück (z. B. XC Multiplayer auf dem Knopf „Online“).

**Einstellungen pro Modul:** `builder.AddSettingsView<TViewController>("Titel")` zeigt in der Modulzeile des XC-Menüs ein Zahnrad; es öffnet den View-Controller (vom Menü-Installer des Moduls gebunden, z. B. `FromNewComponentAsViewController`) im XC-Menü, Zurück führt in die Liste.

**Statuszeile:** `builder.SetStatusProvider<TStatus>()` mit `TStatus : IXcModuleStatus` (`StatusText`, `StatusChanged`) zeigt unter der Beschreibung eine Live-Zeile (Multiplayer: „● Online · private room · 3 player(s) · 12 ms"). `TStatus` wird im App-Installer des Moduls als es selbst gebunden.

## Neues Modul anlegen
1. `src/XC.<Name>/XC.<Name>.csproj` mit `<Import Project="../Client.Build.props" />`, Referenz auf `XC.Core`.
2. `manifest.json` (Embedded Resource) mit `"id": "XC.<Name>"`, `"dependsOn": { "XC.Core": "^0.1.0", … }`.
3. Eine BSIPA-Plugin-Klasse (`[Plugin]`, `[Init]` mit `zenjector.UseLogger(logger)`, sonst erscheinen Log-Zeilen des Moduls als `???`) und **eine** `IXcModule`-Klasse.
4. Eintrag unten in der Liste und eigene `docs/features/*.md`.

## Bekannte Module
| Id | DLL | Status |
|---|---|---|
| `XC.Core` | `XC.Core.dll` | Framework |
| `XC.Sample` | `XC.Sample.dll` | Vorlage/Test des Modulsystems |
| `XC.Multiplayer` | `XC.Multiplayer.dll` | Server + Protokoll fertig, Spiel-Teil in Arbeit |
