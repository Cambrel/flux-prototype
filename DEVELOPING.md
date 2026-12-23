# FLUX PROTOTYPE: notes for working on the code

A fan-made PC mod for Beat Saber 1.40.8 that recreates the FLUX mode announced on 23 September 2026
(official release: spring 2027). Built only from the announcement text, press pictures and the trailer;
it contains no code or assets from the real mode.

- Main menu, MODS list: **FLUX PROTOTYPE** opens the song list in FLUX mode. The normal Solo button stays normal.
- Red / blue orbs: punch with that hand. Pink: both hands together. Rods: cut with the beam between the hands.
- Jolt = the yellow string: hands at least 0.9 m apart (`Hands.YellowAt`) turn the wire yellow, it cuts yellow wires only, and normal rods need the normal string (`FluxChart.Yellow` places them every 5 to 9 s and clears everything around them). Setting "Yellow wires". Short check: `tools/check-all.sh yellow`.
- Notes come to where the player stands (`Stand()` in `src/Controller.cs`), not to the middle of the play space.
- Maps with their own world (Vivify prefabs / Chroma environments) keep it; only the front ring of the tunnel stays. Setting: World.
- Bare hands in every menu (`src/HandMenu.cs`): the ray comes from the arm, a pinch clicks, pinch and move scrolls. Controllers keep the normal pointer.
- Settings: song list, left panel, MODS, FLUX.
- FLUX scores are kept in `UserData/FluxPrototype.scores.json`. Normal records and leaderboards are never touched.

## Work on it
- `tools/build.sh install` builds and copies `FluxPrototype.dll` into the game's Plugins folder.
- `tools/test.sh` plays a song with a bot in a hidden session. `FLUX_PLAN=flow` walks the menus, pause and results;
  `FLUX_PLAN=normal` checks normal mode, One Saber maps and failing. Pictures and logs land in `test*/`.
- `tools/check-all.sh old-way stand lifelike flow normal menu all` runs every check; `all` plays each installed custom level for a few seconds.
- `tools/make-icon.py release/icon.png` draws the icon; `tools/release.sh` makes the public zip.
- `tools/make_hand.py` generates the hand mesh (`assets/hand.bin`).
- Remove the mod: delete `Plugins/FluxPrototype.dll`.

- Hand colors (`src/LevelColors.cs`): from the level's color scheme (= what the sabers would get), then from single notes painted by the map (Chroma `color`/`_color`). Not followed: colors animated through Chroma tracks.

- Intro (`src/Intro.cs`, sound `assets/intro.wav` from `intro/sound.py heavy|soft|clean`, built from CC0 recordings in `intro/samples`, timing = `intro/motion.py`): plays before every FLUX level inside the game's own waiting state, setting "Intro". Hidden check: `tools/check-all.sh intro`.
- Hand colors ignore the player's "override colors" option on purpose (setting "My colors" follows it). Both hands must never look alike: real play showed that all misses in a grey/white map were hits with the wrong hand.

- Notes (since 0.5.0): `src/Chart.cs` reads the beats of any map, `src/Moves.cs` (the choreographer) gives each phrase one of 11 hand-made moves, played twice (second time mirrored), and brings a move back when the same rhythm returns. Test without the game: `tools/lab/maps.py <CustomLevels> maps.txt`, then `tools/lab` with `maps.txt 1.3 [name]`. After playing, the log line "FLUX moves, hit/all" shows which moves go well.
