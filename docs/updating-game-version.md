# Porting to a New Game Version

Summary of AGENTS.md §6.3 as a checklist:

- [ ] `version-matrix.md`: look up mod versions for the new game version via the BeatMods API
- [ ] Download the game via DepotDownloader/BSManager (record the manifest ID in `version-matrix.md`)
- [ ] Create `Game/V<new>/` in XC.Core and each module (copied from `V1_40_8`)
- [ ] Verify every entry in `game-hooks.md` against the new DLLs and update `Verified`
- [ ] Update manifests (`gameVersion`, `dependsOn`)
- [ ] Run through all module test checklists in-game and record results in `version-matrix.md`
- [ ] Server and protocol remain unchanged (unless a feature requires new data)
