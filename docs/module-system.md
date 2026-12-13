# Module System (XC Core)

> As of: Phase 1, implemented in `src/XC.Core/Api` and `src/XC.Core/Modules`. Loaded in-game (Homelab, Sealskin container, fpfc): module is discovered and installed.

## Concept
Each module is its **own BSIPA plugin** (own DLL, `dependsOn: XC.Core`). It contains exactly one class implementing `IXcModule`. XC Core discovers this class automatically; no static registration is needed.

```
BSIPA loads all plugins    →  XC.Core.Init  →  registers one SiraUtil hook each for App, Menu, Solo level
App context construction   →  searches all enabled plugins for IXcModule (only here, because BSIPA
                              initializes XC.Core before the modules)
                           →  calls Configure(builder) per module (error → module marked "Failed")
                           →  binds IXcModuleState<TModule> per module in the App container
Scene change (Menu/Game)   →  installers of all modules run (except status "Failed")
Toggle in XC menu          →  immediately: EnabledChanged → XcModuleBehaviour.OnModuleEnabled/-Disabled
```

### Instant On/Off Without Scene Reload (like BeatSaberPlus)
- A module's bindings are **always installed**; a disabled module is loaded, but idle.
- The toggle saves immediately to `UserData/XC/XC.Core.json` and fires `IXcModuleState.EnabledChanged`.
- Module logic inherits from `XcModuleBehaviour<TModule>` and implements `OnModuleEnabled()` (subscribe to events, show UI, …) and `OnModuleDisabled()` (undo everything). Both also run on context start and shutdown.
- **Affinity patches** stay active for the lifetime of the context and must therefore check themselves: `if (!_state.IsEnabled) return true;` (original runs unchanged).
- Requirement for module authors: after `OnModuleDisabled()`, the module must have **no visible effect**.

### Fault Isolation
- If `Configure`, an installer, or `OnModuleEnabled/Disabled` throws an exception (or the module calls `ReportFailure`), **only that module** is marked `Failed`, immediately disabled, and not installed again until the game restarts. The error appears in the log and in the XC menu.

## API (`XC.Core.Api`)

```csharp
public interface IXcModule
{
    string Id { get; }            // "XC.Multiplayer" (= BSIPA plugin id)
    string DisplayName { get; }   // "Multiplayer"
    string Description { get; }
    void Configure(IXcModuleBuilder builder);
}

public interface IXcModuleBuilder
{
    void InstallInApp<TInstaller>() where TInstaller : Zenject.Installer;
    void InstallInMenu<TInstaller>() where TInstaller : Zenject.Installer;
    void InstallInGameplay<TInstaller>() where TInstaller : Zenject.Installer;   // Solo level (StandardGameplay)
}

public interface IXcModuleState<TModule> : IXcModuleState     // inject!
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
Binding: `Container.BindInterfacesAndSelfTo<MyBehaviour>().AsSingle();`

**Pages in the XC menu:** `builder.AddMenuPage<TFlowCoordinator>("Title")` with `TFlowCoordinator : XcPageFlowCoordinator`. The module's menu installer binds the FlowCoordinator (`FromNewComponentOnNewGameObject().AsSingle()`). XC Core shows a button while the module is active; `Close()` or the Back button returns to the XC menu.

**Opening pages from outside:** `IXcPages.OpenFromMainMenu<TPage>()` (injected in the menu context) opens a page directly from the main menu; `Close()` then returns there (e.g. XC Multiplayer on the "Online" button).

**Per-module settings:** `builder.AddSettingsView<TViewController>("Title")` displays a gear icon in the module's row in the XC menu; it opens the ViewController (bound by the module's menu installer, e.g. `FromNewComponentAsViewController`) inside the XC menu, and Back returns to the list.

**Status line:** `builder.SetStatusProvider<TStatus>()` with `TStatus : IXcModuleStatus` (`StatusText`, `StatusChanged`) shows a live line below the description (Multiplayer: "● Online · private room · 3 player(s) · 12 ms"). `TStatus` is bound as itself in the module's app installer.

## Creating a New Module
1. `src/XC.<Name>/XC.<Name>.csproj` with `<Import Project="../Client.Build.props" />`, referencing `XC.Core`.
2. `manifest.json` (Embedded Resource) with `"id": "XC.<Name>"`, `"dependsOn": { "XC.Core": "^0.2.0", … }`.
3. One BSIPA plugin class (`[Plugin]`, `[Init]` with `zenjector.UseLogger(logger)`, otherwise log lines from the module show up as `???`) and **one** `IXcModule` class.
4. Add an entry to the list below and a dedicated `docs/features/*.md`.

## Known Modules
| Id | DLL | Status |
|---|---|---|
| `XC.Core` | `XC.Core.dll` | Framework |
| `XC.Sample` | `XC.Sample.dll` | Template/test for the module system |
| `XC.Multiplayer` | `XC.Multiplayer.dll` | Server + protocol complete, game side in progress |
