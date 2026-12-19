# Dynamic Track & Brake Acoustics (Railroader)

Physics-based rail joint, switch and low-speed brake sounds for Railroader. Sounds are computed per axle from the real
car geometry, the MOW track class (1-5), switches, tunnels and steel bridges, and the camera position.
Native MOW mod (no external loader). The code is MIT licensed: modders and the Railroader developers may reuse any of it. The sounds keep the licences
of their freesound sources (CC0, CC BY 4.0, CC BY-NC 4.0), listed in `mod/CREDITS.md`.

> Status: **pre-alpha**. The game-independent core is complete and tested. The game adapters (cars, axles, track
> class, switches, tunnels/bridges, camera) and the stock joint mute are implemented against the real game API but
> have not been tested in game yet.

## Install (players)

1. Copy the `DynamicTrackAcoustics` folder into `Documents\Railroader\Mods`.
2. In Railroader, enable the mod and turn on **Allow Unsafe DLL Mods**.
3. Restart Railroader.

Settings live in `TrackAcoustics.settings.json` next to the DLL (region preset EU/US, voice budgets, interior mix,
brake thresholds, MOW class profiles, tunnel/bridge effects). The track class comes from the map editor
(`startingClass` in the active map's Map.json) when a segment has one, otherwise from the game's MOW posted class.
**In-game tuning window: Ctrl+Shift+X** (`Ui.Hotkey`), or Preferences > Mods. A native game window: sliders for rail
length and volume per class, level variation, the speed level drop, pitch bands, joint sequences, flange squeal, cab
mix, bridges/tunnels, hand brakes and brake fades apply live. "Save to settings file" writes the
JSON in the mod folder; the next `package.ps1 -Deploy` copies a newer in-game file back into `mod/` (old copy `build/TrackAcoustics.settings.json.bak`).
`DebugJoints: true` logs the first `DebugJointCount` joint crossings of the camera's car (measured spacing, class,
stock clack counters) to Player.log; turn it off once tuning is done.

## Repository layout

| Path | What |
| --- | --- |
| `mod/` | Files shipped as-is: `Info.json` (native manifest), settings, `Sounds/<category>/*.wav` |
| `src/Core/` | Game-independent logic (netstandard2.0): joint/switch detection per axle, deterministic joint hash, MOW class profiles, load and speed modulation, tunnel/bridge effects, low-speed brake model, camera modes and Doppler, voice budgets, WAV reader, `AcousticsEngine` |
| `src/Plugin/` | Game plugin (net48): `TrackAcousticsMod` entry point (`IModEntryPoint`, `IWorldLifecycle`), Unity audio backend, game adapters |
| `tests/Core.Tests/` | Unit tests for the core (dependency-free runner) |
| `build/` | `run-tests.ps1`, `package.ps1` |
| `info.md` | Design & handover document |

## Develop

Run the tests (PowerShell 7, no .NET SDK needed):

```powershell
./build/run-tests.ps1
```

or, with a .NET SDK: `dotnet run --project tests/Core.Tests`.

Build and package the mod (needs a .NET SDK and the game installed):

```powershell
./build/package.ps1 -RailroaderDir "C:\Program Files (x86)\Steam\steamapps\common\Railroader" -Deploy
```

### Sounds

Mono, 44.1 kHz, 16-bit `.wav` (24-bit and 32-bit float also load; stereo is downmixed). Any number of variants per
folder; files are taken in name order, and each joint picks its variant from a deterministic hash, so renaming or
adding files changes which joint gets which sample. Files named `<stem>_a`, `<stem>_b`, ... (consecutive letters from
`a`) form a **sequence**: consecutive wheels of one recording, played on consecutive axles of a truck or of two trucks
close together (`Sequences` in the settings). Every other file is a solo cut. `build/import_samples.py` resamples,
level-matches and renames a batch from `samples/<batch>/` into these folders; `build/normalize_joints.py` then brings
every joint sample of the three speed bands to one impact loudness (run it after adding joint samples).

| Folder | Content |
| --- | --- |
| `Joint_Low` / `Joint_Mid` / `Joint_High` | One-shots 0.15-0.7 s: below 15 mph / up to 31 mph / above (`MidBankSpeedKmh`, `HighBankSpeedKmh`) |
| `Switch_Low` / `Switch_High` | Frog and heel one-shots |
| `Rattle/Empty` / `Rattle/Loaded` | Rigging rattle one-shots 0.3-0.7 s (currently silent files until real recordings are found) |
| `Brakes/Loop_15-10` | Seamless loop: braking between 15 and 10 km/h |
| `Brakes/Loop_10-6` | Seamless loop: 10 to 6 km/h |
| `Brakes/Loop_6-3` | Seamless loop: 6 to 3 km/h |
| `Brakes/Loop_3-Stop` | Seamless loop: 3 km/h to the stop (the "screech end" the stop finishes on) |
| `Brakes/Settle_Clunk` | One-shot ~0.15 s at standstill (currently a silent file until a real clunk is found) |
| `Squeal` | Flange squeal one-shots 0.7-1.2 s, riding on the truck (`Squeal` in the settings) |

Braking plays one loop per speed band, cut from the matching stretch of a recording of a train braking from ~15 km/h
to a stop; neighbouring bands crossfade over about 1 km/h (`LowSpeedBrakes.Layers` in the settings). Real brake noise
does not glide in pitch, so the change comes from the band loops, not from pitch-shifting. The first band fades in over
3 mph above it (`FadeInKmh`), and the sound fades to silence over the last metre before the wheels stop
(`StopFadeDistanceM`, distance predicted as v²/2a); both fades are done in code, so the loops need none. Put the cuts of one
recording under the same file name order in every band folder: a car uses the same variant index in every band, so
it stays on one recording for the whole stop.

The brake loops are cut from freesound recordings (621089, 737335) and the joint one-shots come from `review/Joint`
(freesound 100264 and 872008, plus two custom cuts); licences still to be checked before a public release.
`Joint_Low` holds the three own `low_*` recordings, `Joint_Mid` `soller_021.27s` and the own `mid_hi`, `Joint_High`
`cust1-hi`, `cust2-hi` and the 8 `dart_*` cuts, and both switch folders `bxl_020.71s` and the own `frog` (the frog plays 1.3x louder than a joint). The rattle folders
hold one silent file each, so rattle is inaudible for now. To use real recordings, put them in the same folders and
delete the `silent_*` files.

### Porting to another game or to the base game

Everything in `src/Core` talks to the game only through `ITrainSource`, `ITrackInfo`, `ICameraSource`,
`ISoundBank` and `IAudioOutput` (`src/Core/Engine/Interfaces.cs`). Implement those five and call
`AcousticsEngine.Update(deltaTime)` once per frame.
