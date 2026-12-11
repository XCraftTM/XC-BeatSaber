# Developing on a Windows PC

Guide for Erik and for the local Claude Code session on the Windows PC.
As of: 2026-11-25, commit `e8dc02d` (all 18 harness scenarios passing on the homelab).

---

## 1. Prompt to Paste into the Local Chat

Paste the following block as the first message in Claude Code (inside the `XC-BeatSaber` folder):

```text
We are continuing development on XC (Beat Saber mod framework + custom multiplayer server).
Read AGENTS.md, PLAN.md, and docs/windows-dev.md first – everything is documented there.

Workflow:
- Work autonomously and make technical decisions yourself (document them in docs/ and
  CHANGELOG.md). Only ask about externally visible or risky actions (opening public ports,
  deploying to the root server, deleting user data, pushing to external repos).
- Documentation, code, comments, and commits in English. Update docs in the same commit as the code.
- Before every commit: tools/scripts/check_name_clashes.py, dotnet test XC.NoGame.slnf.
- Git: run `git pull` before starting work, and `git push` after every commit (remote = homelab, over SSH).
- I test in VR on this PC; tell me specifically what to verify in-game.

First, set up the development environment following docs/windows-dev.md Section 2
(check what is already present, create the *.csproj.user files with my Beat Saber path, build
the solution, start the server), and then tell me what to test in-game (Section 4).
My Beat Saber 1.40.8 folder is: <ENTER PATH HERE, e.g. D:\BSManager\BSInstances\1.40.8>
```

---

## 2. Setup (One-Time)

### 2.1 Tools
- **Git** and **.NET 10 SDK** (`dotnet --version` ≥ 10.0). Visual Studio 2022 / Rider are optional.
- The game plugins target .NET Framework 4.7.2; reference assemblies are pulled via NuGet, so no Developer Pack is required.

### 2.2 Beat Saber 1.40.8 with Mods
- Install the game via **BSManager** (version 1.40.8).
- **Required** (BeatMods, versions from `docs/version-matrix.md`): BSIPA 4.3.6, SiraUtil 3.2.1,
  BSML 1.12.5, SongCore 3.15.3 (+ System.IO.Compression). BSManager can install them.
- **Optional, but tested** (zips are hosted on the homelab, see below): BetterSongSearch,
  Counters+, Chroma/Noodle/MappingExtensions (+ Heck, CustomJSONData, LookupID), BeatLeader,
  ScoreSaber, IntroSkip, BeatSaberPlus, etc.
- Fetch zips from the homelab (PowerShell):
  ```powershell
  scp -r xcrafttm@<homelab-host>:/home/CodeProjects/tools/beatmods .\mods-required
  scp -r xcrafttm@<homelab-host>:/home/CodeProjects/tools/compat/zips .\mods-optional
  ```
  To install: extract the zip contents into the game folder (preserving the `Plugins\` and `Libs\` directory structure).
  Run BSIPA once afterward (`IPA.exe` in the game folder) if BSManager did not already do so.

### 2.3 Game Path (`*.csproj.user`, not tracked in Git)
Create a file named `<Project>.csproj.user` in each of these directories:
`src\XC.Core\XC.Core.csproj.user`, `src\XC.Multiplayer\XC.Multiplayer.csproj.user`,
`src\XC.Sample\XC.Sample.csproj.user`, and optionally `tools\XC.TestHarness\XC.TestHarness.csproj.user`.

```xml
<Project>
  <PropertyGroup>
    <BeatSaberDir>D:\BSManager\BSInstances\1.40.8</BeatSaberDir>
  </PropertyGroup>
</Project>
```

`XC.TestHarness` is strictly for automated tests (it opens a local control interface);
do **not** build or install it for normal play — omit its `.csproj.user` file or delete its DLL from `Plugins\`.

### 2.4 Building
```powershell
dotnet build XC.sln -c Debug     # builds everything and copies XC.Core/XC.Multiplayer/XC.Sample to Plugins\
dotnet test XC.NoGame.slnf       # protocol and server tests (no game required), 221 + 97 tests
```
The game must be closed while building (otherwise the DLLs are locked).

### 2.5 Running the Server Locally
```powershell
dotnet run --project src\XC.Server
```
- REST on `http://127.0.0.1:5180`, UDP 7650. Windows Firewall: allow "Private networks".
- In-game, `ServerUrl` defaults to `http://127.0.0.1:5180`
  (`UserData\XC\XC.Multiplayer.json`, also editable via XC menu → Multiplayer → gear icon → *Server*).
- Simulate other players:
  ```powershell
  # Bots join your room (get the room code from the lobby via the eye icon)
  dotnet run --project tools\XC.FakeClient -- --room ABCDE --bots 2
  # Bots host a room themselves and play a real map (swinging at notes on beat)
  dotnet run --project tools\XC.FakeClient -- --bots 2 --level custom_level_823B4E880BAAC024728AE96A7C20E28026C4585D --song-name Gloom --note-map .\d7fa.zip --note-difficulty Hard --min-players 3
  ```
  `d7fa.zip` = BeatSaver download of Gloom (https://beatsaver.com/maps/d7fa). The room code is printed in the output ("Created room …"). All options: `dotnet run --project tools\XC.FakeClient -- --help`.

---

## 3. Collaboration: Homelab ↔ PC
- Remote `origin` = `ssh://xcrafttm@<homelab-host>/home/CodeProjects/git/XC-BeatSaber.git`
  (bare repo on the homelab). The homelab session works in the same repository.
- Run `git pull` before starting work and `git push` after every commit. On conflicts, rebase rather than merge (`git pull --rebase`).
- Without an SSH key, Git prompts for a password every time. One-time setup:
  run `ssh-keygen -t ed25519`, then append the contents of `~\.ssh\id_ed25519.pub` to `/home/xcrafttm/.ssh/authorized_keys` on the homelab.
- **Automated in-game tests** (`tools/harness/xcharness.py`) only run on the homelab
  (game inside the Sealskin container, Linux paths). On the PC, testing is done manually in VR; the homelab session can run the regression suite afterward.
- Server/protocol tests (`dotnet test XC.NoGame.slnf`) run everywhere.

---

## 4. What to Test in VR (Never Tested in VR Yet)

Flow: start the server, launch the game, Main Menu → **Online** (opens XC Multiplayer).

| # | Check | Expected |
|---|---|---|
| 1 | Online button, mode selection, *Create Server* | Vanilla multiplayer screens, XC settings on the left |
| 2 | Lobby: select song, difficulty, modifiers, icon bar next to title, song card | Everything reachable in the center, nothing clipped into the floor, tooltips work |
| 3 | Have bots join (2.5) | Player list with ping, avatars arranged around you (real game avatars) |
| 4 | *Start*: gong, 5 s countdown, level loads, READY/SET/GO | Synchronized start, gong plays only in the lobby |
| 5 | In-level (*Lanes* layout) | Other players on left/right with **real sabers + trails**, their notes fly down their lanes (real models), misses flash red; with `--note-map`, bots swing on beat |
| 6 | Pause (menu button) | **Vanilla pause menu**, song keeps playing, no *Restart*; *Continue* → back on beat |
| 7 | Live leaderboard (Counters+ "XC Live" or floating panel) | Values update live |
| 8 | Results screen, back to lobby | Vanilla results, song selection available again |
| 9 | Spectating: let a round run without you, click *Watch* | Level runs ~0.75 s delayed, watched player front-left, their hits dissolve notes |
| 10 | Quick Play (*Join* without suggesting, with bot `--quickplay 31`) | Server picks a song from its pool |
| 11 | Sync feel | Bots/lanes feel on beat; log line `Sync: song … ms` (in `Logs\_latest.log`) stays within ±30 ms |

Share any issues with Claude along with a screenshot/log (`Logs\_latest.log`); XC log lines start with `XC Multiplayer/` or `XC Core/`.

---

## 5. Other Open Items
- **Root server migration** (`docs/server-operations.md`, see checklist there): only after VR testing and with Erik's approval; requires SSH access to the root server, proxy host with `client_max_body_size 60m;`, and UDP 7650 open.
- Future ideas: `PLAN.md`, section "Later".
