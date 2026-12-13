# AGENTS.md – Guide for Humans and AI Assistants

> This file is the **binding working guide** for everyone working on XC: Erik, friends, Claude Code, and other AI assistants.
> If you are new: read this file first, then [`PLAN.md`](./PLAN.md) (current phase), then the relevant file in `docs/`.
> `CLAUDE.md` imports this file. **Maintain rules only here**, never duplicate them.

---

## 1. Project in 30 Seconds

| | |
|---|---|
| **What** | **XC Core**: modular mod framework for Beat Saber (custom menu, modules toggled live on/off). **XC Multiplayer**: custom MP module + server. **XC Voice**: game-wide & MP voice chat |
| **Target versions** | PC **1.40.8** & **1.44.1** · Meta Quest **1.40.8** & **1.45.3** (C++/Scotland2, see `docs/quest-architecture.md`) |
| **Client** | C#, **net472**, BSIPA 4.3.6 · SiraUtil 3.2.1 · BSML 1.12.5 · SongCore 3.15.3 |
| **Server** | C#, **.NET 10**, ASP.NET Core Minimal API + ENet (UDP), Docker |
| **Shared** | `XC.Protocol` (netstandard2.0) – packets for both client **and** server |
| **Not used** | Vanilla Multiplayer, MultiplayerCore, BeatTogether, ChatPlexSDK (read for inspiration only) |

---

## 2. Golden Rules (Non-Negotiable)

1. **Readability over cleverness.** Short methods, descriptive names, no tricks without a comment.
2. **Game internals only in `Game/V<Version>/`.** Everything else uses interfaces from `Game/Abstractions/`. Game types never leave the adapter.
3. **Modules only know the public XC Core API:** `XC.Core.Api` (module system, `XcModuleBehaviour`, `XcPageFlowCoordinator`), `XC.Core.Networking` (game-independent client `XcConnection`), and `XC.Core.Config` (`JsonConfigStore`). Modules never reference each other directly.
4. **Client and server share `XC.Protocol`.** Packets are never defined twice.
5. **The server does not trust the client:** It validates permissions, sizes, and value ranges, and only the server makes authoritative decisions (start, host, rules).
6. **Every game touchpoint is documented:** patch header (§5.3) + entry in `docs/game-hooks.md`.
7. **Every packet is documented and tested:** `docs/protocol.md` + roundtrip test + size test.
8. **Documentation in the same commit as the code.**
9. **No game DLLs, no decompiled game source code, no secrets in the repo.**
10. **Never guess.** Game signatures, version numbers, and APIs are verified (decompiler, `game-hooks.md`, official docs) or explicitly marked as "unverified".
11. **Failures stay isolated:** A broken feature/module disables itself and crashes neither the game nor other modules.

---

## 3. Repository Map

```
AGENTS.md · CLAUDE.md · PLAN.md · README.md · CHANGELOG.md
deploy/docker-compose.yml
docs/
  architecture.md · module-system.md · protocol.md · game-hooks.md
  version-matrix.md · server-operations.md · updating-game-version.md
  test-harness.md · windows-dev.md · quest-architecture.md
  features/*.md                 ← specification BEFORE code
src/
  Client.Build.props · Client.Build.targets
  XC.Protocol/                  ← netstandard2.0: packets, models, constants
  XC.Core/                      ← net472, BSIPA plugin "XC.Core"
    Api/                        ← public API for modules (IXcModule, services)
    Modules/                    ← registry, lifecycle, fault isolation
    UI/                         ← XC menu, theme (Aqua), navigation
    Config/ · Installers/ · Networking/ · Time/
  XC.Multiplayer/               ← net472, BSIPA plugin "XC.Multiplayer" (module)
    Session/ · Lobby/ · Gameplay/ · Avatars/ · UI/ · Config/ · Installers/
    Game/Abstractions/ · Game/V1_40_8/
  XC.Sample/                    ← sample module
  XC.Server/                    ← .NET 10 + Dockerfile
quest/                          ← Native C++ clients for Meta Quest
third_party/enet/               ← MIT, `enet.h` (parity with `ENet-CSharp 2.4.8` for Quest C++)
tests/  XC.Protocol.Tests/ · XC.Server.Tests/
tools/  XC.FakeClient/ · XC.TestHarness/ · harness/ · scripts/
```

**Allowed dependencies (in arrow direction only):**
```
XC.Multiplayer ──► XC.Core.Api ──► XC.Protocol
XC.Server ───────────────────────► XC.Protocol
XC.Core.Networking ──► ENet-CSharp       (only here!)
Features ──► Game/Abstractions ◄── Game/V1_40_8
```

---

## 4. Building, Running, Testing

### 4.1 Prerequisites (Windows Gaming PC)
- Beat Saber 1.40.8 via BSManager, modded (BSIPA + dependencies from §1)
- Visual Studio 2022 or Rider with BeatSaberModdingTools; .NET SDK
- One `*.csproj.user` per client project (not tracked in Git):
  ```xml
  <Project>
    <PropertyGroup>
      <BeatSaberDir>D:\BSManager\BSInstances\1.40.8</BeatSaberDir>
    </PropertyGroup>
  </Project>
  ```

### 4.2 Commands
```powershell
dotnet build src/XC.Core -c Debug              # Client, copies to Plugins/
dotnet build src/XC.Multiplayer -c Debug
dotnet test                                      # Protocol + server tests (no game required)
dotnet run --project src/XC.Server               # Server locally
dotnet run --project tools/XC.FakeClient -- --room ABCD --bots 2
docker build -f src/XC.Server/Dockerfile -t xc-server .
```

### 4.2a Linux / Homelab / Without Game
- Development and testing take place on Erik's **homelab** (Linux). The server will only move to the dedicated root server at the end.
- Without game files: `dotnet test XC.NoGame.slnf` (protocol, server, FakeClient, tests).
- With game files (homelab: `/home/CodeProjects/BeatSaber-1.40.8`, downloaded via DepotDownloader, never committed to the repo): `dotnet build XC.sln` additionally builds the game plugins and copies them to `Plugins/`/`Libs/` in the game folder. The game cannot be launched directly there (no Windows, no GPU/VR): Erik runs game tests on Windows.
- Run `bash tools/scripts/test_quest_native.sh` for Quest protocol, core, multiplayer and voice tests on Linux. Only explicit `--live` invocations of individual binaries run live-server tests.
- Shared build logic for the game plugins: `src/Client.Build.props` + `src/Client.Build.targets`.
- End-to-end without the game: start the server, then `dotnet run --project tools/XC.FakeClient -- --scenario smoke --bots 3` (exit code 0 = passed).
- `src/XC.Core/Networking/**` and `src/XC.Core/Time/LocalClock.cs` are also compiled into FakeClient and server tests (linked files). **Game and Unity types are forbidden there.**

### 4.2b Game on the Homelab (Sealskin Container)
- Test installation: host `/opt/sealskin/storage/admin/xcrafttm/Games/BeatSaber-1.40.8` = inside container `/config/Games/BeatSaber-1.40.8` (BSIPA configured manually, `steam_appid.txt`). The `*.csproj.user` files on the homelab point there.
- Container: Sealskin "Gaming Desktop" (name changes per session, `docker ps --filter ancestor=ghcr.io/xcrafttm/sealskin-gaming:latest`). Steam must be running and signed in.
- Launch: `docker exec -u abc -d -e DISPLAY=:1 -e HOME=/config <container> /config/Games/run-beatsaber.sh` (GE-Proton, fpfc). Log: `<game-dir>/Logs/_latest.log`.
- Screenshot: `xwd -id <window>` inside the container, then `python3 /home/CodeProjects/tools/scripts/xwd2png.py` on the host.
- **Automated tests:** `tools/harness/xcharness.py` + plugin `XC.TestHarness` (see `docs/test-harness.md`). Every game change gets a scenario that must pass before committing.
- Limitations: Radeon 740M, no VR. Good for menus, flows, and logs; not for VR feel and timing.

### 4.3 Testing In-Game
- Without VR: launch argument `fpfc`. Log: `<BeatSaberDir>\Logs\_latest.log`, our lines start with `[XC.`
- Simulate other players: `XC.FakeClient`

### 4.4 For AI Assistants
- You cannot launch the game. After making changes: build/test what you can and write down **concrete test steps for Erik** (what to click, what should appear in the log).
- If a build is not possible due to missing game DLLs, state that clearly instead of claiming success.
- Always back up server/protocol logic with tests; there is no excuse not to.

---

## 5. Code Style

### 5.1 Naming & Structure
- **Name collisions:** The game defines many types in the global namespace (e.g., `MultiplayerMenuInstaller`) that shadow identically named custom types. Before every commit, run `python3 tools/scripts/check_name_clashes.py` (checks against the local decompilation). Previous cases: `MultiplayerMenuInstaller` (→ `Mp*Installer`), `ResultsViewController` (→ `RoundResultsViewController`, which broke the game's main menu), `SongSelectionMode` from BGNetCore (→ `SongPickMode`; therefore the script also checks `XC.Protocol`).
- **Never** use methods named `Start`, `Update`, `Awake`, etc. in MonoBehaviours (including ViewControllers) for your own purposes: Unity invokes them automatically.
- C# standard: `PascalCase` (types, methods, properties), `_camelCase` (private fields), `I` prefix (interfaces), `Async` suffix.
- No Hungarian notation (`m_`, `l_`, `p_`).
- One type per file; filename = type name; namespace = folder path (`XC.Multiplayer.Features.Spectate`).
- Keep methods < 40 lines where possible.
- No magic numbers → named constants/config **with units**: `private const int PoseSendRateHz = 30;`
- Never reference member names as strings: use `nameof(...)`.
- Dependency injection (client: Zenject/SiraUtil, server: Microsoft.Extensions.DependencyInjection). No static singletons except the plugin logger at startup.
- `#nullable enable` everywhere.
- Time: **server time always as `long` milliseconds**, and name variables with unit suffixes (`startTimeServerMs`, `songTimeSec`).

### 5.2 Comments & Language (English)
- Code, comments, commits, and all repository documentation (`README.md`, `docs/`, `PLAN.md`, `CHANGELOG.md`) are written in **English**.
- `/// <summary>` for every type and every non-private member; `<remarks>` for the *why*.
- Inline comments explain the **why**:
  ```csharp
  // Spectators run ~120 ms behind real time so that interpolated remote
  // sabers and locally spawned notes line up.
  ```
- `TODO` only with scope: `// TODO(spectate): Support Noodle player-track animations.`
- No commented-out code in commits.

### 5.3 Template: Game Patch (only in `Game/V<x>/Patches/`)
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
- Prefer SiraUtil **Affinity** (bound to Zenject context). Because modules can be toggled off live, every patch checks `IXcModuleState.IsEnabled` (see `docs/module-system.md`). Direct Harmony only with a justification in the header.
- Patches contain **no feature logic**; they forward to an adapter event.

### 5.4 Template: Adapter Interface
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
`LevelRef`, `LevelStartOptions`, and `LevelResult` are **our** types.

### 5.5 Template: XC Module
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
(See [`docs/module-system.md`](./docs/module-system.md) for the full `IXcModuleBuilder` API including `AddMenuPage` and `SetStatusProvider`.)

### 5.6 Template: Packet (in `XC.Protocol/Packets/`)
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
- **Only append** new fields and increment `Version`; `Read` must handle all older versions.
- The server enforces limits (`MaxForbiddenMods`) while reading and discards invalid packets.

### 5.7 Logging
- Client: SiraUtil `SiraLog` (injected); server: `ILogger<T>`.
- `Error` = broken feature · `Warn` = unexpected, but handled · `Info` = lifecycle · `Debug` = details.
- Never log per frame or per pose packet. Log user IDs truncated.

### 5.8 Error Handling
- Event handlers, packet handlers, and module startup catch exceptions, log them, and disable **only** the affected feature/module.
- Missing game member (after an update) → clear message: `"XC.Multiplayer/Spectate disabled: target X not found"`.

---

## 6. Workflows (Checklists)

### 6.1 New Feature
1. `docs/features/<name>.md`: behavior, config, packets, adapter, server logic, test steps → get Erik's approval
2. Packets in `XC.Protocol` + tests (§6.2)
3. Server logic + tests (FakeClient scenario where possible)
4. Adapter interfaces/implementation (`Game/…`), then feature folder with installer, config, UI
5. Feature toggle in module settings
6. Update `game-hooks.md`, `protocol.md`, `CHANGELOG.md`; write test steps for Erik

### 6.2 New Packet
1. Class following §5.6, entry in the `PacketId` enum (never reuse numbers)
2. `docs/protocol.md`: Id, Version, direction, channel, fields, max size
3. Roundtrip, size, and "read older version" tests
4. Register handlers in server and client

### 6.3 New Game Version (e.g., 1.44.1)
1. `version-matrix.md`: dependency versions for the new game version (check BeatMods)
2. Create `Game/V1_44_1/` in XC.Core and every module (starting from a copy of `V1_40_8/`)
3. Verify **every** entry in `game-hooks.md` against the new DLLs; update `Verified:` or adjust hooks
4. Update manifests (`gameVersion`, `dependsOn`)
5. Run through the complete test checklist for all modules; record results in `version-matrix.md`
6. Server and protocol remain unchanged (custom protocol!), unless a feature requires new data.

### 6.4 New XC Module
1. New project `src/XC.<Name>/` (net472), BSIPA manifest with `dependsOn: XC.Core`
2. Implement `IXcModule` (§5.5); use only `XC.Core.Api`
3. Update `docs/module-system.md` (module list) + add dedicated `docs/features/*.md`

### 6.5 Adding a Dependency
Only after checking with Erik. Add an entry in both the manifest/`.csproj` **and** `docs/version-matrix.md`.

---

## 7. Notes Specifically for AI Assistants
- **Load context:** `AGENTS.md` → `PLAN.md` (current phase) → `docs/features/<feature>.md` → `docs/game-hooks.md` / `docs/protocol.md`.
- **Never invent game signatures.** If something is missing from `game-hooks.md`, ask Erik specifically (class + method) to inspect it in the decompiler.
- **Follow the existing structure;** before creating new files, check whether something suitable already exists.
- **Small steps**, each with a brief explanation: which files, and why.
- **State uncertainty openly** ("not tested in-game").
- **Do not modify anything outside the repo** (the game folder only via the build copy step, the server only after approval).
- **Language:** Code, comments, commits, and all repository documentation (`README.md`, `docs/`, `PLAN.md`, `CHANGELOG.md`) are written in **English**.

---

## 8. Git
- Branches: `main` (always runs), `feature/<name>`, `port/<version>`
- Commits: `<scope>: <what>` – e.g., `server: reject ready when forbidden mods are enabled`
- One commit = one logical step including documentation. Never commit: game DLLs, `.csproj.user`, logs, secrets/`.env`.

---

## 9. Glossary

| Term | Meaning |
|---|---|
| **XC Core** | Our framework plugin: module system, menu, shared services |
| **XC Module** | Standalone plugin (e.g., XC.Multiplayer) that registers with XC Core and can be toggled on/off |
| **BSIPA** | Mod loader for Beat Saber (PC) |
| **SiraUtil / Zenject** | Dependency injection + patch system (Affinity) |
| **BSML** | UI framework (XML layouts `.bsml`) |
| **Adapter** | Version-specific implementation of an interface from `Game/Abstractions` |
| **Server time** | Shared clock across all clients (ms), determined via time sync |
| **Live replay** | Spectating by playing the map locally + applying poses/note events from the target player |
| **FPFC** | Launch the game without VR (mouse/keyboard) |
| **FakeClient** | Bot client for testing the server and lobby without real players |
