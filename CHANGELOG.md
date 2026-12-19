# Changelog

## 0.3.0 (2026-12-19)

- **Joint sequences:** files named `<stem>_a`, `_b`, ... are the impacts of consecutive wheels on one joint, which
  differ from wheel to wheel. The axles of a train are grouped across cars: two trucks whose facing axles are within
  6 m (coupled car ends, short cars) form a pair and play a four-sample sequence a-b-c-d; a lone truck plays a
  two-sample one. The n-th axle of a group to hit a joint plays the n-th sample, in either direction. Two thirds of
  the joints in the low band and three quarters in the mid band (fixed per joint) play sequences, the rest solo cuts;
  adjustable per band. At a sequence joint every axle of a vehicle plays from one recording, chosen for its main group (drivers or a
  truck pair): single axles play a, a lone two-axle truck plays a-b or c-d; a group longer than a
  two-sample sequence plays solo instead of stretching it. A steam locomotive's driver group is one rigid group: three
  drivers play a-b-c, four a-b-c-d, five a-b-b-c-d or a-b-c-c-d (per joint); pony and trailing trucks play alone,
  three-axle trucks a-b-c, and only two-axle trucks pair up.
- **New samples** (from videos by Mihail Cioinica): Joint_Low sequences `low1` and `low6` and solo `low_spd2`;
  Joint_Mid sequences `med2`, `med2x` and `med3` and solo `med_spd1`. Resampled from 96 to 44.1 kHz and
  level-matched by `build/import_samples.py`. The old samples stay.
- **Flange squeal** (new `Squeal` folder, three cuts): between 8 and 64 mph, a truck in a curve of 6° or sharper
  (from the game's curvature) or on the diverging route of a switch (points to heel) squeals on average once every
  210 m; a steam locomotive's rigid drivers three times as often, pony and trailing trucks never. Only the 5 trucks
  nearest the camera can squeal, each with its own chance, so some squeal and others do not. The squeal rides on the
  truck. Every value adjustable.
- **Per-axle variation:** every axle hits a joint slightly louder or softer and higher or lower (±1 dB, ±2 %), so a
  train crossing a solo joint no longer repeats one identical hit; the joint keeps its sample.
- **Joint samples level-matched** across the low, mid and high bands (`build/normalize_joints.py`): every impact at
  the same loudness (-16 dBFS over its loudest 50 ms; the letters of a sequence share one gain), so the hand-over
  into the high band no longer jumps up (the high band was 3 dB louder on average, two own recordings 7-9 dB).
  The quieter old low-speed cuts were raised two thirds of the way.
- **Retuned defaults** from in-game tuning: band crossovers and pitch steps, speed level drop, driven axle boost.
- **Hand brakes** drive the low-speed brake sound like an air application of the same brake force (the game's hand
  brake percent x its hand brake force multiplier, against cylinder pressure / 64 psi). Adjustable weight.
- **Tuning window rebuilt** with the game's own UI: opaque, takes the mouse, remembers its place and size. Opens with
  **Ctrl+Shift+X** (was Ctrl+Shift+A, which also moved the camera; set `Ui.Hotkey` to change it) or from
  **Preferences > Mods**, a tab shared with other mods.
- **Sound log** (Debug > Open sound log): a scrolling window with every sound of the trucks nearest the camera:
  file, volume, pitch, distance, reason (joint/frog/heel, sequence letter, curve degrees) and outcome (played,
  masked, cab mix, dropped), plus the trucks' speed, curvature, brakes and brake loops. Copy to clipboard.

## 0.2.1 (2026-12-06)

- **Rattle removed for now:** the synthetic rattle placeholders are replaced by silent files until real recordings
  are found.
- **Cab mix:** with the camera in a car, the next car's near truck (its two axles closest to you) gets only part of
  that car's level cut, in dB (shipped share 65%, so about -6.4 dB instead of -10 dB). Adjustable.
- **Retuned defaults** from in-game tuning: rail length 18.9 / 24.1 / 32.2 / 40 m on track classes 2-5.

## 0.2.0 (2026-12-06)

- **Three joint speed bands:** Joint_Low, the new Joint_Mid and Joint_High, with two crossover sliders.
  - Joint_Low: steady pitch up to the auto-pitch start, then rising in steps to its max at the mid crossover.
  - Joint_Mid: starts at its own pitch at the mid crossover and rises in steps to its max at the high crossover.
  - Joint_High: fixed pitch, as before.
- **New samples:**
  - Joint_Low: three new low-speed joint sounds (clank, rattle, ring).
  - Joint_Mid: `soller_021.27s` (moved from Joint_Low) and a new mid-speed joint sound.
  - Switch frog/heel: `bxl_020.71s` and a new frog sound. The other bxl and soller cuts were removed.
- **Masking:** a loud impact now buries quieter impacts at the same moment and for about 100 ms after it, as the ear
  does. Threshold, depth and duration are adjustable.
- **Distance falloff:** outside cameras now use a realistic falloff, with full volume up to 10 m, then -6 dB per
  doubling of distance, fading smoothly to silence over the last 20% of the audible range. It was linear before. The
  full-volume distance is adjustable.
- **instructions.txt:** explains every control of the tuning window.
- **Retuned defaults** from in-game tuning:
  - mid crossover at 19.3 km/h;
  - low band from pitch 0.73, auto-pitch from 3.2 km/h, max 1.05;
  - mid band from 1.00 to 1.14 in 8 steps;
  - cab mix 1.00 / 0.32 / 0.14;
  - audible range 176 m.

## 0.1.1 (2026-12-06)

- **Fix:** `System.MissingMethodException: HarmonyLib.AccessTools.MethodDelegate` on world load.
  - All mods share whichever `0Harmony.dll` loads first. When a mod with Harmony 2.3.3 loaded first, the overload this mod was compiled against did not exist.
  - The mod now uses plain .NET delegates there. Every remaining Harmony call exists in 2.3.3 and newer.
- **Retuned defaults** (from in-game tuning):
  - Crossover to the high-speed joints at 49.6 km/h (31 mph).
  - Auto-pitch starts at 6.2 km/h and rises in 10 steps to pitch 1.25.
  - High-speed joints at pitch 0.92.
  - Speed level drop 2 dB.
  - Driven axle boost +17%, frog volume 1.44.
  - Class 5 rails 36.1 m.

## 0.1.0 (2026-12-05)

First playable release.

- **Joints:**
  - Every axle of every car within 300 m of the camera clacks at every rail joint. Axle positions come from the real car geometry: trucks, or the wheelsets of a steam locomotive.
  - The game's own clacks are muted.
- **Track class:**
  - Taken from the map editor class (`startingClass` in the active map's Map.json) when a segment has one, otherwise from the MOW posted class.
  - Rail lengths are 12.5 / 15 / 18 / 25 / 30 m for classes 1-5.
  - The joint grid runs on across track segments.
- **Joint sound:**
  - Joint_Low (bxl + soller) up to the crossover, with stepped auto-pitch: steady up to 5 mph, then 8 steps up to the max pitch at the crossover.
  - Joint_High (cust + dart) above the crossover.
  - Fixed per-joint level and pitch variation.
  - The level drops 4 dB between 20 and 35 mph.
- **Switches:** frog and heel impacts (frog louder). Rattle plays on the diverging route.
- **Bridges and tunnels:**
  - Every bridge is +3 dB with a small reverb.
  - Steel bridges are also pitched down.
  - Tunnels get a low-pass filter and reverb.
- **Low-speed brakes:**
  - Four speed-band loops ending on the screech-end loop.
  - Fade-in starting 3 mph above the first band.
  - Fade-out over the last metre before the stop, predicted from the deceleration.
- **Camera:**
  - Cab mix of own car / next car / second car.
  - 3D with a 100 m cutoff for outside cameras.
  - Doppler depends on the camera mode.
- **In-game tuning window (Ctrl+Shift+A):**
  - Live sliders for rail length and volume per class, variation, speed level drop, pitch steps, cab mix, bridges and tunnels, and brake fades.
  - Save, Reload and Defaults buttons.
- **Diagnostics:** `DebugJoints` logs joint crossings, measured spacing and stock clack counters to Player.log (off by default).

### Known gaps

- Rattle sounds are placeholders. Settle_Clunk is a silent file until a real clunk is found.
- Sound licences are listed in `CREDITS.md`:
  - One source is CC0. Three are CC BY 4.0 and need attribution, which `CREDITS.md` gives.
  - One source (brake loops `*_sample2`, freesound #737335) is CC BY-NC 4.0, so this build is non-commercial only.
  - `cust1-hi` and `cust2-hi` are the author's own recordings (MIT).
