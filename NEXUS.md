# Nexus Mods page: Dynamic Track & Brake Acoustics v0.3.0

Copy only what is inside each fenced block, never the headings or the ``` lines. Nexus renders BBCode, not Markdown.

---

## Brief overview

The short summary field (plain text, at most 350 characters; this one is 265).

```
Per-axle rail joint, switch, flange squeal and low-speed brake sounds, driven by real car geometry, track class, curves, bridges and tunnels. Recorded wheel-by-wheel joint sequences, hand brake sounds and a native tuning window (Ctrl+Shift+X or Preferences > Mods).
```

## Detailed description

The whole mod page: paste it into the description editor in one go (switch the editor to BBCode/source mode first if it has one).

```
Physics-based rail joint, switch, flange squeal and low-speed brake sounds for Railroader. Sounds are computed per axle from the real car geometry, the track class (map editor class or MOW class 1-5), switches, curves, bridges and tunnels, and the camera position. Recorded wheel-by-wheel joint sequences make every truck, car end and steam driver group sound like the real thing.

Native MOW mod (no external loader needed). The code is MIT licensed: modders and the Railroader developers may reuse any of it. The sounds keep the licences of their freesound sources (CC0, CC BY 4.0, CC BY-NC 4.0); the samples cut from YouTube videos (dulevoz, TC Rail, Trains, Tractors & More, and [url=https://www.youtube.com/@mihailcioinica]Mihail Cioinica[/url] for the joint sequences and flange squeal) remain the property of their channel owners and are used with credit. Everything is listed in [b]CREDITS.md[/b] in the mod folder. Because one source is CC BY-NC, this mod is for [b]non-commercial use only[/b].

[size=5][b]Installation[/b][/size]

1. Copy the [b]DynamicTrackAcoustics[/b] folder into [b]Documents\Railroader\Mods[/b].
2. In Railroader, enable the mod and turn on [b]Allow Unsafe DLL Mods[/b].
3. Restart Railroader.

To uninstall, delete the [b]DynamicTrackAcoustics[/b] folder. Your settings live in [b]TrackAcoustics.settings.json[/b] inside that folder; keep a copy if you want them back later.

[size=5][b]Features[/b][/size]

[b]Rail joints, per axle[/b]
[list]
[*]Every axle of every car within 300 m of the camera clacks at every rail joint, positioned from the real car geometry (trucks, or every wheelset of a steam locomotive).
[*]Rail length follows the track class: 12.5 / 18.9 / 24.1 / 32.2 / 40 m for classes 1-5. The class set in the map editor is used when a segment has one; otherwise the game's MOW class.
[*]The joint pattern runs on across track segments, and every joint has its own fixed character.
[*]Joint sequences: two trucks close together (coupled car ends, short cars) play recorded wheel-by-wheel sequences a-b-c-d; a lone truck plays a-b or c-d. Steam drivers play as one rigid group: a-b-c, a-b-c-d, or a-b-b-c-d / a-b-c-c-d for five. At a sequence joint the whole vehicle plays from one recording: a 2-8-2 plays a | a-b-c-d | a.
[*]Two thirds of the joints at low speed and three quarters at mid speed play sequences, the rest solo impacts.
[*]Every axle hits a joint slightly louder or softer and higher or lower, so a train never repeats one identical hit.
[*]Heavier axles hit harder and deeper; driven axles get a small boost.
[*]The game's own joint clacks are muted.
[/list]

[b]Speed-dependent sound[/b]
[list]
[*]Three speed bands, each with its own samples: low (up to 15 mph), mid (15-37 mph) and high (above 37 mph). All samples are level-matched, so the hand-over between bands does not jump in loudness.
[*]Masking: a loud impact buries quieter ones at the same moment and just after it, as the ear does.
[*]The joint level drops 2 dB between 22 and 35 mph, so fast running becomes a rhythm, not hammering.
[/list]

[b]Switches[/b]
[list]
[*]Frog and heel impacts, frog louder.
[*]Extra rattle on the diverging route (silent for now).
[/list]

[b]Flange squeal[/b]
[list]
[*]Between 8 and 64 mph, trucks in curves of 6° and sharper or on the diverging route of a switch squeal now and then (on average once every 210 m); only the 5 trucks nearest the camera, each with its own chance. The squeal rides on the truck.
[*]Steam locomotives squeal three times as often: rigid driver frame.
[/list]

[b]Bridges and tunnels[/b]
[list]
[*]Every bridge: +3 dB and a small reverb. Steel bridges are also slightly pitched down.
[*]Tunnels: low-pass filter and a longer, darker reverb.
[/list]

[b]Low-speed brakes[/b]
[list]
[*]Brake shoe squeal in four speed bands (15-10, 10-6, 6-3, 3-0 km/h), crossfading as the train slows and ending on the characteristic "screech end".
[*]Fade-in from 3 mph above the first band: longer under gentle braking, shorter under hard braking.
[*]Fade-out over the last metre before the stop, predicted from the actual deceleration; even a sudden stop fades instead of cutting.
[*]Up to three cars brake audibly at once, the nearest to the camera.
[*]Hand brakes count too: a car dragged with its hand brake on sounds like an air application of the same force.
[/list]

[b]Camera-aware mix[/b]
[list]
[*]In the cab or on a car: your own car is loudest, the next two cars much quieter, the rest of the train silent.
[*]Orbit and trackside cameras: 3D sound with Doppler. Full volume up to 10 m, then -6 dB per doubling of distance, fading out smoothly at the audible limit.
[*]The game's [b]Wheels[/b] volume slider controls these sounds.
[/list]

[b]In-game tuning window: Ctrl+Shift+X, or Preferences > Mods[/b] (every control is explained in [b]instructions.txt[/b])
[list]
[*]A normal game window: opaque, takes the mouse, remembers its place. The key combination can be changed in the settings file.
[*]Live sliders: joint sequences (share per speed band) and flange squeal; hand brakes; rail length, joint volume, pitch variation and rattle per class; level variation per joint and per axle, and speed level drop; crossover, auto-pitch start, max pitch and pitch steps; frog, heel and rattle volume; cab mix; bridge and tunnel effects; brake fades.
[*]Sound log (Debug section): every sound of the nearest trucks with file, volume breakdown, pitch, distance and reason; Copy to clipboard for bug reports.
[*]Save, Reload and Defaults buttons. Everything is also in [b]TrackAcoustics.settings.json[/b].
[/list]

[b]Known limitations[/b]
[list]
[*]Rattle and the brake "settle clunk" at the stop are silent for now, until real recordings are found.
[*]Not yet tested in multiplayer or with the US (staggered joint) preset.
[/list]

[b]To-do[/b]
[list]
[*]Real rattle recordings (empty and loaded cars)
[*]A real settle clunk when a braked train comes to rest
[*]More joint samples, ideally own recordings
[*]Separate character for wooden trestles vs. steel bridges
[*]Different joint sound per car type (freight, passenger, locomotive)
[*]Test and tune the US preset; test multiplayer and long consists
[/list]

[size=5][b]Requirements[/b][/size]

[list]
[*]Railroader 0.6 or newer.
[*][b]Allow Unsafe DLL Mods[/b] must be enabled in the game's mod list (the mod is a native DLL mod).
[*]No external mod loader needed. Harmony is included in the download.
[*]Optional: to use per-segment track classes from the map editor, the map must store them with the map customizer's [b]startingClass[/b] field. Without it, the game's MOW track class is used.
[/list]

[size=5][b]Credits and thanks[/b][/size]

[list]
[*]The freesound.org recordists whose recordings became the joint and brake sounds: [b]2hear[/b], [b]keng-wai-chane-chick-te[/b], [b]Tomas_Mulcahy[/b], [b]ozvuk[/b] and [b]LG[/b]. Full credits and licences are in [b]CREDITS.md[/b] in the mod folder.
[*]Giraffe Lab, for Railroader and its native modding support.
[*]traincody, whose map customizer stores the per-segment track classes this mod reads.
[*]Andreas Pardeike, for Harmony.
[/list]
```

## Changelog

Nexus asks for the changelog one version at a time, one change per line, in plain text (no BBCode).

Version 0.3.0
```
Joint sequences: recorded wheel-by-wheel sequences (a, b, c, d) play on two trucks close together (coupled car ends, short cars), in the order their wheels hit the joint; single trucks play two-wheel sequences; steam drivers play as one rigid group (3 axles a-b-c, 4 a-b-c-d, 5 a-b-b-c-d or a-b-c-c-d), three-axle trucks a-b-c. Mixed with solo impacts; share adjustable.
New low- and mid-speed joint samples, from videos by Mihail Cioinica.
Flange squeal between 8 and 64 mph in curves of 6° and sharper and on the diverging route of switches, about once every 210 m per truck; steam locomotives three times as often. Only the 5 trucks nearest the camera can squeal, each with its own chance. The squeal rides on the truck.
At a sequence joint every axle of a vehicle plays from one recording: a 2-8-2 plays a | a-b-c-d | a. Two thirds of the joints play sequences at low speed, three quarters at mid speed.
Every axle hits a joint slightly louder or softer and higher or lower, so a train crossing one joint no longer repeats one identical hit.
Joint samples of the low, mid and high speed bands level-matched: no more jump in loudness when the high band takes over.
Sound log window (Debug section of the tuning window): every sound of the trucks nearest the camera, with the file, volume breakdown, pitch, distance and reason. Copy to clipboard for bug reports.
Hand brakes now make the low-speed brake sound, like an air application of the same brake force.
New tuning window in the game's own style: opaque, takes the mouse, remembers its place. Opens with Ctrl+Shift+X (configurable) or from Preferences > Mods.
```

Version 0.2.1
```
Rattle sounds removed for now: the synthetic placeholders are replaced by silence until real recordings are found.
With the camera in a car, the next car's near truck (its two axles closest to you) is now cut less than the rest of that car. Adjustable in the cab mix section of the tuning window.
Retuned defaults: longer rails on track classes 2-5 (18.9 / 24.1 / 32.2 / 40 m).
```

Version 0.2.0
```
Joint sounds now use three speed bands (low, mid, high) instead of two, each with its own samples.
New low-speed joint sounds (clank, rattle, ring), a new mid-speed joint sound and a new frog sound at switches.
Low and mid bands rise in pitch in steps as the train speeds up; both crossover speeds are adjustable.
Masking: a loud impact now buries quieter impacts at the same moment and just after it, as the ear does.
Realistic distance falloff for outside cameras: full volume up to 10 m, then 6 dB quieter per doubling of distance, fading out smoothly at the audible limit.
New sliders in the tuning window (Ctrl+Shift+A) for the mid band, masking and full-volume distance.
Added instructions.txt explaining every control of the tuning window.
Retuned defaults: softer cab mix for neighbouring cars, audible range 176 m.
Note: your old TrackAcoustics.settings.json is replaced by the new defaults when you install over 0.1.x. Keep a copy if you tuned it.
```

Version 0.1.1
```
Fixed a crash on world load (MissingMethodException in HarmonyLib.AccessTools.MethodDelegate) when another mod loaded an older Harmony first.
Retuned defaults from in-game tuning.
```

Version 0.1.0
```
First release: per-axle rail joint, switch and low-speed brake sounds, bridges and tunnels, camera-aware mix and the in-game tuning window (Ctrl+Shift+A).
```

## Shout outs

```
[list]
[*]The freesound.org recordists whose recordings became the joint and brake sounds: [b]2hear[/b], [b]keng-wai-chane-chick-te[/b], [b]Tomas_Mulcahy[/b], [b]ozvuk[/b] and [b]LG[/b]. and licences in CREDITS.md.
[*]Giraffe Lab, for Railroader and its native modding support.
[*]traincody, whose map customizer stores the per-segment track classes this mod reads.
[*]Andreas Pardeike, for Harmony.
[/list]
```
