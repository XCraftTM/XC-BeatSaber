# Modulsystem (XC Core)

> Stand: Phase 1, umgesetzt in `src/XC.Core/Api` und `src/XC.Core/Modules`. Im Spiel geladen (Homelab, Sealskin-Container, fpfc): Modul wird gefunden und installiert.

## Idee
Jedes Modul ist ein **eigenes BSIPA-Plugin** (eigene DLL, `dependsOn: XC.Core`). Es enthält genau eine Klasse, die `IXcModule` implementiert. XC Core findet diese Klasse selbst, ein statisches Registrieren ist nicht nötig.

```
BSIPA lädt alle Plugins  →  XC.Core.Init  →  registriert je einen SiraUtil-Hook für App, Menü, Solo-Level
Aufbau App-Kontext       →  sucht in allen aktivierten Plugins nach IXcModule (erst hier, weil BSIPA
                            XC.Core vor den Modulen initialisiert)
                         →  ruft Configure(builder) je Modul (Fehler → Modul „Fehler")
Szenenwechsel (Menü/Spiel)  →  Wrapper fragt: Modul aktiviert?  ja → Installer des Moduls läuft
                                                                nein → nichts passiert
```

### An/Aus ohne Neustart
- Der Schalter im XC-Menü speichert sofort in `UserData/XC/XC.Core.json`.
- Wirksam wird er **beim nächsten Aufbau des jeweiligen Zenject-Kontexts** (Menü neu laden, nächstes Level). So steht es im Plan (§3.2): robuster als ein Hot-Unload.
- Weil Affinity-Patches an den Zenject-Container gebunden sind, verschwinden die Patches eines abgeschalteten Moduls mit dem nächsten Kontext.

### Fehler-Isolation
- Wirft `Configure` oder ein Installer eine Exception, wird **nur dieses Modul** als `Failed` markiert und bis zum Spielneustart nicht mehr installiert. Der Fehler steht im Log und im XC-Menü.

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
```

Einstellungs-Views pro Modul folgen, wenn das XC-Menü steht (`AddSettingsView<T>()`).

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
