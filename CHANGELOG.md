# Changelog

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
