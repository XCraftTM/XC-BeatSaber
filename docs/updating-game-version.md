# Auf eine neue Spielversion portieren

Kurzfassung von AGENTS.md §6.3, als Checkliste zum Abhaken:

- [ ] `version-matrix.md`: Mod-Versionen für die neue Spielversion über die BeatMods-API ermitteln
- [ ] Spiel per DepotDownloader/BSManager laden (Manifest-ID in `version-matrix.md` notieren)
- [ ] `Game/V<neu>/` in XC.Core und jedem Modul anlegen (Kopie von `V1_40_8`)
- [ ] Jeden Eintrag in `game-hooks.md` gegen die neuen DLLs prüfen, `Verified` ergänzen
- [ ] Manifeste (`gameVersion`, `dependsOn`) anpassen
- [ ] Alle Modul-Testlisten im Spiel durchlaufen, Ergebnis in `version-matrix.md`
- [ ] Server und Protokoll bleiben unverändert (außer ein Feature braucht neue Daten)
