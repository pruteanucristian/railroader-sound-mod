# Dynamic Track & Brake Acoustics: v0.2.1

Rail joint, switch and low-speed brake sounds for Railroader. Every sound is driven by what is actually happening on the track: which axle hits which joint, the track class under it, the car's speed and weight, bridges and tunnels, and where your camera is.

## Features

### Rail joints, per axle
- Every axle of every car within 300 m of the camera clacks at every rail joint. Axle positions come from the real car geometry: the trucks, or every wheelset of a steam locomotive. A 4-axle car gives the familiar "ta-dum … ta-dum".
- Rail length follows the track class: 12.5 / 18.9 / 24.1 / 32.2 / 40 m for classes 1–5.
  - The class set in the map editor is used when a segment has one. Otherwise the game's MOW class is used.
- The joint pattern runs on across track segments. Joints do not restart at every segment.
- Each joint has its own fixed character. It always sounds the same, for every axle and every pass.
- Heavier axles hit harder and deeper. Driven axles get a small boost.
- The game's own joint clacks are muted.

### Speed-dependent sound
- Three speed bands, each with its own samples:
  - **High** (above 31 mph): sharper high-speed joint samples.
- The joint level drops 2 dB between 20 and 35 mph, so fast running sounds like a rhythm, not hammering.

### Switches
- Frog and heel impacts, with the frog louder.
- Extra rattle when running through the diverging route (silent for now, see Known issues).

### Bridges and tunnels
- Every bridge is +3 dB with a small reverb. Steel bridges are also slightly pitched down.
- Tunnels get a low-pass filter and a longer, darker reverb.

### Low-speed brakes
- Brake shoe squeal in four speed bands (15–10, 10–6, 6–3, 3–0 km/h), crossfading as the train slows. It ends on the characteristic "screech end".
- Fade-in starts 3 mph above the first band, so it lasts longer under gentle braking and is shorter under hard braking.
- Fade-out over the last metre before the stop, predicted from the actual deceleration. Even a sudden stop fades instead of cutting.
- Up to three cars brake audibly at once: the nearest to the camera.

### Camera-aware mix
- **In the cab or on a car:** your own car is loudest, the next two cars are much quieter, and the rest of the train is silent.
- **Orbit and trackside cameras:** 3D sound with Doppler. Full volume up to 10 m, then -6 dB per doubling of distance, fading out smoothly at the audible limit (176 m).

### In-game tuning window: Ctrl+Shift+A
- Live sliders for:
  - rail length, joint volume, pitch variation and rattle chance per class;
  - level variation and speed level drop;
  - crossover, auto-pitch start, max pitch and number of pitch steps;
  - frog, heel and rattle volume;
  - cab mix;
  - bridge and tunnel effects;
  - brake fades and band volumes.
- **Save** writes your values to the settings file. **Reload** and **Defaults** are one click away.

## Installation
1. Unzip into `Documents\Railroader\Mods\` (you should get `Mods\DynamicTrackAcoustics\`).
2. In the game's mod list, enable **Dynamic Track & Brake Acoustics** and **Allow Unsafe DLL Mods**.
3. Restart Railroader.

Requires Railroader 0.6 or newer. No external mod loader is needed.

## Settings
Everything in the tuning window is also in `TrackAcoustics.settings.json` in the mod folder. Your in-game volume slider for **Wheels** controls these sounds too.

## Known limitations
- Rattle and the brake "settle clunk" at the stop are silent for now, until real recordings are found.
- The tuning window is a simple overlay. Clicks on it can also reach the game (for example, rotating the camera). It is easiest to use from the orbit camera.
- Map editor classes are read from the map customizer's `startingClass` field. Maps without it use the MOW class.
- Not yet tested in multiplayer or with the US (staggered joint) preset.

## To-do
- [ ] Real rattle recordings (empty and loaded cars)
- [ ] A real settle clunk when a braked train comes to rest
- [ ] More joint samples, ideally own recordings, for more variety
- [ ] Separate character for wooden trestles vs. steel bridges
- [ ] Different joint sound per car type (freight, passenger, locomotive)
- [ ] Tuning window in the game's own UI style, with a configurable hotkey
- [ ] Test and tune the US preset (39 ft staggered rails)
- [ ] Test in multiplayer and with long consists (performance)

## Credits and licence
- **Code:** Cristian Pruteanu, MIT licence.
- **Sounds:** from freesound.org: 2hear, keng-wai-chane-chick-te, Tomas_Mulcahy, ozvuk and LG. Two high-speed joint samples are own recordings. The newer low-speed, mid-speed and frog samples are cut from YouTube videos by dulevoz, TC Rail and Trains, Tractors & More (TTM). Full list with licences in `CREDITS.md`.
- One brake source is CC BY-NC 4.0, so **this mod is for non-commercial use only**.
