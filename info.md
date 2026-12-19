# Railroader – Dynamic Track & Brake Acoustics (Design & Handover Document)

## 1. Scopul proiectului & Licențiere
* **Obiectiv:** Înlocuirea sunetelor generice de joante și frânare la viteză mică din *Railroader* cu un sistem acustic bazat pe fizică, calculat per osie, în funcție de geometria reală a vehiculelor, starea/clasa șinei (MOW), macazuri, structuri (tuneluri/poduri) și poziția camerei.
* **Delimitare (Single Responsibility):** Modul tratează exclusiv interacțiunea mecanică **roată – șină – macaz – sabot – structură**. Zgomotele interne ale locomotivei (focar, injectoare, abur) rămân în sarcina modurilor de fizică a aburului.
* **Încărcare nativă:** Modul se încarcă **nativ, prin mecanismele de modding introduse în update-ul MOW** al jocului (fără loader extern de tip Railloader/BepInEx). Manifestul (`Info.json`) și punctul de intrare (`IModEntryPoint`) sunt descrise în §5.
* **Licențiere Open-Source:** Codul sursă va fi publicat sub licență **MIT** (sau **CC0**), permițând atât altor modderi, cât și dezvoltatorilor *Railroader* să preia și să integreze arhitectura direct în jocul de bază fără restricții.

---

## 2. Arhitectura sistemului (5 piloni)

### A. Fizica Joantelor & Ampatamentul Real (Per Osie)
* Fiecare vehicul (`Car`) își calculează poziția exactă pe șină pentru **fiecare osie individuală** (în funcție de ampatamentul real al boghiurilor/osiilor motoare/alergătoare), nu doar pentru centrul vagonului.
* **Detecția trecerii peste joantă:** Împărțirea distanței parcurse de osie la lungimea barei de șină (`Mathf.FloorToInt(axleDistance / railLength)`). La schimbarea indexului barei, se declanșează impactul acustic.
* **Preset Regional (`RegionPreset`):**
  * **`EU`:** Joante paralele (`Staggered = false`), lungimi standard `12.5m / 15m / 18m / 25m / 30m`.
  * **`US`:** Joante decalate la jumătate de bară (`Staggered = true`), lungime standard `39 ft (11.88m)` cu al doilea impact la `+0.5 × RailLength`.
* **Persistență deterministă:** Alegerea variației audio și a șansei de zăngănit folosește un *hash* determinist bazat pe `(TrackSegmentID, JointIndex)`. Astfel, o joantă „lăsată” va suna identic pentru toate osiile garniturii care trec peste ea și la fiecare cursă ulterioară.
* **Modulare după sarcină:** Volumul și tonalitatea (`pitch`) se ajustează în funcție de greutatea pe osie (osiile motoare și vagoanele încărcate sună mai grav și mai puternic; vagoanele goale sună mai sec și mai ascuțit).

### B. Schimbătoarele de cale (Macazuri)
* Se ignoră vârful acelor; se modelează acustic doar **2 zone** pe nodurile de tip macaz:
  1. **Inima de încrucișare (`Frog`):** Impact metalic pronunțat. Pe **abatere (`Reversed`)** se aplică `+25%` volum suplimentar la zăngănitul de timonerie (*Rattle*) față de mersul pe **directă (`Normal`)**.
  2. **Călcâiul macazului (`Heel`):** Joantele de ieșire din macaz.

### C. Integrarea cu Clasele de Cale MOW (1–5)
Fiecare segment de șină citește proprietatea `TrackClass` (1–5) din update-ul MOW și aplică automat profilul corespunzător:

| Clasa Liniei (MOW) | Lungime Bară (`RailLengthM`) | Volum Joantă | Șansă Zăngănit (`Rattle`) | Variație Tonalitate (`PitchJitter`) |
| :--- | :---: | :---: | :---: | :---: |
| **Class 1** (Forestier / Triaj) | `12.5 m` | `1.15` | `85%` | `±12%` |
| **Class 2** (Secundară slabă) | `15.0 m` | `1.00` | `60%` | `±8%` |
| **Class 3** (Secundară standard) | `18.0 m` | `0.85` | `35%` | `±5%` |
| **Class 4** (Magistrală) | `25.0 m` | `0.70` | `15%` | `±3%` |
| **Class 5** (Mare viteză) | `30.0 m` | `0.55` | `5%` | `±2%` |

*Lungimile au fost mărite (de la 9/10.5/12/15/18 m) după testul din joc: logul a confirmat 18 m pe clasa 5, dar o locomotivă cu 4 osii pe 6.8 m lasă doar ~11 m de pauză între grupurile de lovituri, așa că ritmul părea de 10–12 m.*

### D. Acustica Ambientală (Tuneluri & Poduri de Oțel)
Evaluată individual per osie (permițând tranziții progresive pe lungimea trenului):
* **Tunel:** Filtrare *Low-Pass* (~3800 Hz), amplificare joase + reverb de spațiu închis (`DecayTime ~ 0.9–1.2s`).
* **Pod de oțel:** Lipsa balastului + rezonanță metalică (`+3 dB` volum joante = ×1.413, `pitch -5%`, reverb scurt metalic `DecayTime ~ 0.4s` cu frecvențe înalte accentuate, nivel reverb `BridgeReverbLevelMb = -1200` = mic).
* **Orice alt pod (estacadă de lemn etc., doar flag-ul `Bridge`):** același `+3 dB` și același reverb mic, fără schimbare de pitch și fără accent pe frecvențele înalte.
* **Auto-pitch pe joante:** Joint_Low stă la `LowBankPitch` până la `AutoPitchStartKmh` (5 mph), apoi urcă în `AutoPitchSteps` (8) trepte egale în semitonuri până la `AutoPitchMax` (1.12 ≈ +2 st), atinsă în ultima treaptă dinaintea crossover-ului (`HighBankSpeedKmh`). De la crossover în sus: Joint_High la `HighBankPitch`. Treptele urmăresc sliderul de crossover. Schimbătoarele nu sunt afectate.

### E. Frânarea pe Benzi de Viteză (`< 15 km/h`)
Fiecare bandă de viteză are propria buclă (*seamless loop*). Buclele sunt tăiate din porțiunea corespunzătoare a unei înregistrări în care trenul frânează de la ~15 km/h până la oprire. Benzile vecine se suprapun cu ~1 km/h, deci trec una în alta prin crossfade. Straturile sunt active doar cât timp roata se învârte (`> 0.15 km/h`) și există presiune în cilindru. Volumul urmează presiunea și decelerația, cu atac/eliberare rapide la manevre.

| Folder `Brakes/…` | Bandă (km/h) | Crossfade la granițe |
| --- | --- | --- |
| `Loop_15-10` | 15 → 10 | intră 15.5 → 14.5; predă 10.5 → 9.5 |
| `Loop_10-6` | 10 → 6 | predă 6.5 → 5.5 |
| `Loop_6-3` | 6 → 3 | predă 3.3 → 2.7 |
| `Loop_3-Stop` | 3 → oprire | – |

* **Nu există un gemet grav la final:** ambele înregistrări se termină exact la oprirea trenului.
* **Pitch-ul nu alunecă:** sunetul frânei sună pe rezonanțe fixe, așa că schimbarea vine din buclele benzilor, nu din transpunere. Variația de pitch în interiorul unei benzi e de cel mult 1%.
* **Pulsația stick-slip** e sincronizată cu rotația roții și crește ușor spre oprire (5% → 15%), peste modulația naturală din înregistrare.
* **Un vagon rămâne pe aceeași înregistrare pe toată oprirea:** folosește același indice de variantă în fiecare bandă.
* **Opțional, per bandă:** `MinPressureFraction` (doar la aplicări puternice) și `Chance` (o parte din aplicări, determinist per vagon și per aplicare). Implicit sunt dezactivate.
* **Sfârșitul frânării:** banda `Loop_3-Stop` folosește bucla *screech end* (`1b_ScreechEnd_Loop_sample1/2` din `review/Brakes_phases`), deci frânarea se termină pe scârțâitul de final.
* **Fade-in (`FadeInKmh`, implicit 4.83 km/h = 3 mph):** prima bandă pornește cu 3 mph mai sus decât înainte: de la 20.3 km/h volumul crește liniar până la plin la 14.5 km/h. Fiind o rampă pe viteză, durează mai mult la o decelerație lină și mai puțin la una puternică (la 0.5 m/s² ≈ 3.2 s, la 1 m/s² ≈ 1.6 s).
* **Fade la oprire (`StopFadeDistanceM`, implicit 1 m):** intensitatea coboară liniar la zero pe ultimul metru înainte de oprire, modelat în joc, nu în fișier. Distanța rămasă se estimează din viteză și decelerație (`v² / 2a`). Dacă oprirea vine mai devreme decât s-a estimat, restul fade-ului se termină liniar în `StopReleaseSeconds` (0.12 s) după oprire, deci sunetul nu se taie niciodată brusc. La 0.5 m/s² ultimul metru începe la ~3.6 km/h și durează ~2 s.
* **Oprire completă (`< 0.15 km/h`):** după fade buclele se opresc și se redă un impuls scurt `Settle_Clunk` (așezarea suspensiei/saboților), scalat după decelerația finală. Până găsim un clunk real, folderul conține un fișier mut (`silent_settle_clunk.wav`, 0.15 s).

---

## 3. Regimuri de Cameră, Efect Doppler & Buget de Voci

### Cele 3 Moduri de Cameră
1. **Interior Vehicul (Cabină / Vagon / Caboose):**
   * Vehiculul curent: **`100%`** volum
   * Vehiculul imediat vecin (`±1`): **`15%`** volum (-16.5 dB)
   * Al doilea vehicul vecin (`±2`): **`4%`** volum (-28 dB)
   * Restul trenului (`> 2`): **`0%`** (ignorat)
2. **Orbită / Exterior atașat de tren:** Audio 3D spațial calculat per osie în funcție de distanța reală (cutoff la `100 m`).
3. **Cameră Statică la Sol (Trackside):** Sursa de joantă/macaz este plasată în coordonatele fixe ale șinei; volumul variază după distanța dintre cameră și joantă.

### Regula Efectului Doppler (Inversată între Joante și Frâne)
* **Joante & Macazuri (surse fixe pe șină):**
  * Față de **camera statică la sol**: `Doppler = 0.0` (ambele sunt staționare).
  * Față de **camera în mișcare (cabină/orbită)**: `Doppler = 0.25` (sursa se deplasează față de cameră).
* **Saboți de frână (surse atașate de vagon):**
  * Față de **camera statică la sol**: `Doppler = 0.50` (sursa se mișcă față de cameră).
  * Față de **camera în mișcare (cabină/orbită)**: `Doppler = 0.0` (viteză relativă zero).

### Buget Strict de Voci Audio (Optimizare CPU)
* **Joante / Macazuri / Rattle:** Maximum **`16 voci`** simultane (*voice stealing* cu prioritate pe distanța minimă față de cameră).
* **Frâne (`< 15 km/h`):** Pool fix de maximum **`3 voci`** active simultan (cele mai apropiate 3 vehicule care frânează, cu ușor decalaj de `pitch` de `-4% / 0% / +5%` pentru efect de garnitură).

---

## 4. Configurare recomandată (`TrackAcoustics.settings.json`)

```json
{
  "RegionPreset": "EU",
  "MuteStockJoints": true,
  "MuteStockLowSpeedBrakes": true,
  "MaxJointVoices": 16,
  "MaxBrakeVoices": 3,
  "InteriorMix": {
    "CurrentCarVolume": 1.0,
    "AdjacentCar1Volume": 0.15,
    "AdjacentCar2Volume": 0.04
  },
  "LowSpeedBrakes": {
    "StopThresholdKmh": 0.15,
    "Layers": { "Band15To10": { ... }, "Band10To6": { ... }, "Band6To3": { ... }, "Band3ToStop": { ... } }
  },
  "TrackClasses": {
    "1": { "RailLengthM": 12.5, "JointVolume": 1.15, "RattleChance": 0.85, "PitchJitter": 0.12 },
    "2": { "RailLengthM": 15.0, "JointVolume": 1.00, "RattleChance": 0.60, "PitchJitter": 0.08 },
    "3": { "RailLengthM": 18.0, "JointVolume": 0.85, "RattleChance": 0.35, "PitchJitter": 0.05 },
    "4": { "RailLengthM": 25.0, "JointVolume": 0.70, "RattleChance": 0.15, "PitchJitter": 0.03 },
    "5": { "RailLengthM": 30.0, "JointVolume": 0.55, "RattleChance": 0.05, "PitchJitter": 0.02 }
  }
}
```

---

## 5. Formatul Nativ de Mod MOW (din analiza mod-ului de referință)

Sursa: *Real Steam Physics for Stock Locomotives 1.4.5 MOW* (doar metadate, DLL-ul nu a fost rulat sau decompilat).

### Instalare & încărcare
* Folderul mod-ului se copiază în **`Documents\Railroader\Mods\<NumeMod>\`**.
* Un mod cu DLL necesită opțiunea **„Allow Unsafe DLL Mods”** în joc + **restart** după activare. Fără ea, partea DLL nu se încarcă (partea de scripturi `.rl` / date merge oricum).
* În multiplayer, toți jucătorii trebuie să aibă mod-ul.

### Manifest: `Info.json`
```json
{
  "identifier": "<autor>/<id-mod>",
  "version": "1.0.0",
  "name": "Dynamic Track & Brake Acoustics",
  "author": "...",
  "description": "... Needs Allow Unsafe DLL Mods.",
  "dependencies": { "required": [ "rr/game >=0.6.0" ] },
  "license": "MIT",
  "scope": "unscoped",
  "exports": {},
  "assemblies": [ "DynamicTrackAcoustics.dll" ]
}
```
* Conținutul stock e referit ca `rr/<id>` (ex. `rr/game`, `rr/ls-060-s23`).
* `assemblies` listează DLL-urile mod-ului care se încarcă.

### Entry point C#
* Clasa principală implementează **`Railroader.Modding.IModEntryPoint`** și **`Railroader.Modding.IWorldLifecycle`**:
  * `OnModLoad(IModContext ctx)` / `OnModUnload()`: aici se creează/distruge instanța `Harmony` (`PatchAll` / `UnpatchAll`) și `GameObject`-ul cu `MonoBehaviour`-urile proprii.
  * `OnWorldLoad(...)` / `OnWorldUnload(...)`: inițializare/curățare per hartă.
* `IModContext` oferă `ModDirectory` (de unde citim `TrackAcoustics.settings.json` și `Sounds/`) și `Log` (`IModLogger.Info/Warning`).
* **Harmony nu e furnizat de joc:** mod-ul de referință livrează propriul `0Harmony.dll` (v2.3.6) lângă DLL. Facem la fel.
* Setările se citesc cu `Newtonsoft.Json` (deja prezent în joc).

### Scripturi `.rl` (opțional)
* Limbaj de scripting nativ (`Scripts/*.rl`), ex. `func onWorldLoad(ctx)` și `func modifyDefinitions(definitions)`.
* Poate extinde UI-ul jocului fără C#, ex. `ui.extend("carInspector.equipment.customize").matching({...}).with(builder)` + `uiExt.fieldPropertyDropdown(...)`, care scrie în `car.properties["cheie"]`. DLL-ul citește aceleași chei prin `Car.KeyValueObject`.
* **Utilizare posibilă la noi:** setări per vagon din Car Inspector (ex. „Acoustics: on/off”, „Rattle profile”). Nu e obligatoriu pentru v1.

### Referințe de compilare (din `<joc>\Railroader_Data\Managed\`)
* **`Railroader.dll`**: codul jocului (*nu* `Assembly-CSharp.dll`), **`Railroader.Modding.dll`** (interfețele mod) și `KeyValue.Runtime.dll` (proprietăți per vagon).
* `UnityEngine.CoreModule.dll`, `UnityEngine.AudioModule.dll`, `Newtonsoft.Json.dll`, `0Harmony.dll`.
* Target: `.NET Framework 4.x` (referința la `mscorlib 4.0.0.0`).

### API-uri din joc relevante pentru noi (văzute în referințe)
* `TrainController.Shared.Cars`, `TrainController.SelectedLocomotive`: enumerarea vehiculelor.
* `Model.Car`: `velocity`, `Definition`, `DefinitionInfo`, `BodyTransform`, `CoupledTo`, `air` (sistem de aer → presiunea în cilindrul de frână), `KeyValueObject`.
* `Model.Definition.Data.CarDefinition.LoadSlots` + `CarOpsExtensions.GetLoadInfo`: vagon gol/încărcat (pentru Rattle Empty/Loaded și modularea după sarcină).
* `Audio.IAudioSource` (`volume`, `pitch`) și `Audio.SpectralMorph.SpectralMorphSynth` (`dopplerRatio`, `outputGain`): abstracția audio a jocului.
* **`RollingStock.Chuff.ApplyDistanceMoved`**: patch-uit în mod-ul de referință; arată că jocul are hook-uri bazate pe distanța parcursă, același mecanism de care avem nevoie pentru joante.
* `Game.State.StateManager.IsHost`: logica audio rulează local pe fiecare client, nu doar la host.

---

## 6. Stadiul implementării (4 decembrie 2026)

### Ce există
* **`src/Core/`**: logica independentă de joc (netstandard2.0), **completă și testată (58/58 teste)**. Cuprinde:
  * detecția joantelor per osie (EU paralel / US decalat), a granițelor de segment, a inimii și călcâiului de macaz;
  * hash-ul determinist per joantă, profilurile claselor MOW 1–5 și modularea după sarcină și viteză;
  * efectele de tunel și pod de oțel;
  * frânarea pe benzi de viteză sub 15 km/h (15–10 → 10–6 → 6–3 → 3–oprire → Settle Clunk);
  * cele 3 moduri de cameră + Doppler inversat, bugetul de 16 voci (cu voice stealing) și de 3 voci de frână (cu sloturi stabile);
  * cititorul WAV și orchestratorul `AcousticsEngine`.
* **`src/Plugin/`**: entry point nativ MOW (`TrackAcousticsMod`), încărcarea setărilor (Newtonsoft), backend audio Unity (pool-uri de `AudioSource` cu low-pass + reverb), banca de sunete (WAV → `AudioClip`). Compilat doar contra unor stub-uri, nu contra DLL-urilor reale ale jocului.
* **Stub-uri până la inspecția ILSpy:** `GameTrainSource`, `GameTrackInfo`, `GameCameraSource` (`src/Plugin/Adapters/GameAdapters.cs`) și `StockAudioSuppressor`. În joc, mod-ul se încarcă și rulează, dar nu aude încă niciun vagon.
* **`mod/`**: `Info.json`, `TrackAcoustics.settings.json` și `Sounds/` cu **22 de sample-uri provizorii sintetizate** (`ph_*.wav`: joante, macaze, rattle și clunk). Le generează `build/generate_placeholders.py` (Python + numpy) și ies identice la fiecare rulare. Nu sunt înregistrări reale: servesc doar ca mod-ul să poată fi testat cap-coadă. **Buclele de frână sunt reale:** 8 bucle, câte una pe bandă din fiecare dintre cele două mostre izolate de utilizator (din înregistrările freesound 621089 și 737335). Licențele acestor înregistrări trebuie verificate înainte de o lansare publică.
* **`build/run-tests.ps1`**: rulează testele fără .NET SDK, prin compilatorul din PowerShell 7.
* **`build/package.ps1`**: compilează, împachetează în `dist/` și, opțional, instalează în `Documents\Railroader\Mods`.

### Decizii de implementare (de validat la test în joc)
* **US:** lungimea barei e fixă, 39 ft, indiferent de clasă. Clasa MOW dă în continuare volumul, șansa de rattle și jitter-ul. Un impact pe o singură șină are volum `0.75`.
* **Grila de joante e continuă peste segmente** (5 dec 2026). Înainte, joantele porneau de la zero la fiecare segment și fiecare graniță de segment era și ea joantă, așa că pe segmentele scurte ale jocului distanța dintre joante ieșea la fel pe class 2 și class 5. Acum `GameTrackInfo` parcurge tot graful o dată (BFS) și dă fiecărui segment un *chainage* (distanța cumulată pe linie) la capătul A și un sens; joantele stau unde chainage-ul e multiplu de lungimea barei clasei. Pe o buclă închisă un singur nod are o bară mai scurtă/lungă. Granițele nu mai sunt joante (`JointAtSegmentBoundaries` = false), iar o joantă chiar pe nod se aude o singură dată. La încărcarea lumii log-ul scrie lungimile segmentelor (p10/mediană/p90) și distribuția claselor MOW (încă o dată după 30 s, după ce MOW a sincronizat clasele).
* **Nivelul joantelor variază ±15%** de la o joantă la alta (`VolumeJitter`, ≈ ±1.3 dB, fix per joantă prin hash).
* **Rattle-ul se declanșează o dată pe vagon per joantă,** pe osia din față în sensul de mers. Sursa e atașată de vagon (Doppler ca la frâne). Nu se declanșează pe călcâi.
* **Volumul impactului față de viteză:** crește cu `0.35 + 0.65·√(v/40)` până la 20 mph (32.2 km/h), apoi scade liniar în dB cu 4 dB până la 35 mph (56.3 km/h) și rămâne acolo (`SpeedAttenuationStartKmh` / `EndKmh` / `Db`). Sub `1 km/h` nu se emit impacturi. Banca `*_High` se folosește de la 25 km/h.
* **Volumul inimii de macaz** e de `1.3 ×` joanta.
* **În modul interior, mixul e 2D** (100/15/4/0%), fără atenuare 3D. Pe orbită și la sol e 3D cu rolloff liniar până la 100 m.
* **Frânele:**
  * presiunea de `50 psi` în cilindru = volum maxim;
  * pulsația stick-slip e de 4 pe rotație de roată, limitată la 2–12 Hz;
  * împărțirea mostrelor pe benzi presupune o decelerație constantă de la 15 km/h la 0 pe toată durata înregistrării (viteza reală nu e cunoscută). Benzile și volumele trebuie reglate după ureche în joc;
  * Clunk-ul apare doar dacă frâna a lucrat în ultima secundă înainte de oprire.
* **Doar WAV,** nu OGG, ca să nu depindem de module Unity suplimentare. Fișierele stereo sunt convertite în mono.

---

## 7. Structura de Foldere

```text
sound-mod/
 ├── info.md                          (acest document)
 ├── README.md, LICENSE (MIT), .gitignore
 ├── mod/                             (se livrează ca atare)
 │    ├── Info.json                   (manifest nativ MOW – identifier/author încă TODO)
 │    ├── TrackAcoustics.settings.json
 │    └── Sounds/
 │         ├── Joint_Low/  Joint_High/  Switch_Low/  Switch_High/
 │         ├── Rattle/Empty/  Rattle/Loaded/
 │         └── Brakes/Loop_15-10/ Loop_10-6/ Loop_6-3/ Loop_3-Stop/ Settle_Clunk/
 ├── src/
 │    ├── Core/                       (netstandard2.0, independent de joc)
 │    │    ├── Settings/  Track/  Acoustics/  Brakes/  Routing/  Audio/
 │    │    └── Engine/                (Interfaces.cs = suprafața de contact cu jocul, AcousticsEngine.cs)
 │    └── Plugin/                     (net48, DynamicTrackAcoustics.dll)
 │         ├── TrackAcousticsMod.cs   (IModEntryPoint + IWorldLifecycle, Harmony)
 │         ├── SettingsLoader.cs, StockAudioSuppressor.cs (TODO)
 │         ├── Unity/                 (AcousticsRunner, UnityAudioOutput, UnitySoundBank)
 │         └── Adapters/              (GameAdapters.cs – TODO după ILSpy)
 ├── tests/Core.Tests/                (58 teste, runner fără dependențe)
 └── build/                           (run-tests.ps1, package.ps1, generate_placeholders.py)
```

Pachetul final (`dist/DynamicTrackAcoustics/`): `Info.json`, `DynamicTrackAcoustics.dll`, `0Harmony.dll`, `TrackAcoustics.settings.json`, `Sounds/`, `LICENSE`, `README.md`.

Sample-uri: **Mono, 44.1 kHz, 16-bit `.wav`**. Variantele se iau în ordinea numelui fișierului, iar fiecare joantă își alege varianta după hash.

---

## 8. Pașii următori la PC-ul cu jocul
1. ~~**Instalarea unui .NET SDK**~~ – făcut (5 dec 2026): .NET SDK 10.0.404. Pluginul compilează contra DLL-urilor reale ale jocului (folderul jocului, dat prin `-RailroaderDir`). Pentru că Unity-ul jocului folosește `ReadOnlySpan<T>`, csproj-ul înlocuiește `mscorlib`/`System`/`System.Core` din reference assemblies net48 cu cele din `Railroader_Data\Managed` (target `UseGameBaseLibrary`).
2. ~~**Implementarea celor 3 adaptoare**~~ – scrise (5 dec 2026) după §9, compilează, **netestate în joc**. Aproximări: distanța dintre osiile unui boghiu e fixă (1.73 m), inima de macaz e măsurată cu `MeasureRailApproach` (rezervă 20 m), vagoanele la peste 300 m de cameră nu sunt urmărite, iar la locomotivele articulate se folosesc doar `Wheelsets` din definiția principală. Lista inițială de cerințe:
   * `GameTrainSource`:
     * vagoanele din `TrainController.Shared.Cars`;
     * id-ul garniturii și indexul vagonului în ea;
     * viteza și masa;
     * starea gol/încărcat (`GetLoadInfo`);
     * presiunea din cilindrul de frână (`Car.air`);
     * diametrul roții;
     * pentru fiecare osie: segmentul, distanța pe segment, poziția în lume și dacă e motoare.
   * `GameTrackInfo`:
     * clasa MOW (1–5) și lungimea segmentului;
     * pozițiile inimii și călcâiului la macazuri și starea `Normal`/`Reversed`;
     * tunelurile și podurile de oțel.
   * `GameCameraSource`: modul camerei (cabină cu vagonul curent / orbită / sol).
   * **Important:** ID-urile segmentelor trebuie să fie stabile între sesiuni, ca hash-ul joantelor să rămână același.
3. ~~**`StockAudioSuppressor`**~~ – făcut: `Prefix` pe `WheelClackAudio.Roll` (respectă `MuteStockJoints`); jocul nu are scârțâit de frână de oprit. Vocile noastre ies prin grupurile de mixer `Wheels/Clack` (one-shots) și `Wheels/Squeal` (buclele de frână). Inițial: găsirea sunetelor de joantă și de frânare ale jocului (de căutat întâi în `Audio.*`, `RollingStock.*`, lângă `Chuff.ApplyDistanceMoved`) și oprirea lor prin patch-uri `Prefix` Harmony.
4. **Joante și macazuri: făcut (5 dec 2026)** cu tăieturile din `review/Joint`: `Joint_Low` = 4 `bxl_*` + 3 `soller_*`; `Joint_High` = `cust1-hi`, `cust2-hi` + 8 `dart_*`; `Switch_Low` și `Switch_High` = cele 4 `bxl_*` (inima la `FrogVolume` 1.30 × joanta, călcâiul la `HeelVolume` 1.00). `cust*-hi` sunt la 48 kHz cu vârf la 0 dBFS. Rămân de înlocuit rattle-ul și clunk-ul. Inițial: **înregistrarea sample-urilor reale** în `mod/Sounds/` (Mono, 44.1 kHz) și ștergerea fișierelor `ph_*.wav`. Până atunci se testează cu placeholder-ele.
5. **`build/package.ps1 -RailroaderDir "<joc>" -Deploy`**, apoi test în joc (activare mod + „Allow Unsafe DLL Mods” + restart). Reglaj fin pe valorile din „Decizii de implementare”.
6. ~~**Completarea `identifier` / `author` în `mod/Info.json`.**~~ – `cristian.pruteanu/dynamic-track-acoustics`. Jocul respinge identificatorii cu majuscule („malformed”): doar litere mici, cifre, `-` și `.`, fiecare parte începe cu o literă.

---

## 9. API-ul jocului (din ILSpy, 5 decembrie 2026)

Decompilat cu `ilspycmd` din `Railroader.dll`. Unități: distanțe și viteze SI (m, m/s), **greutăți în livre (lb)**, presiuni în **psi**. Toate pozițiile din graful de cale sunt în **coordonate de joc**; în Unity se convertesc cu `Helpers.WorldTransformer.GameToWorld(v)` (origine flotantă, se mută din 500 în 500 m).

### Vagoane (`GameTrainSource`)
* **Enumerare:** `TrainController.Shared.CarsOnRailroad` (sare peste vagoanele „in bardo”, care nu au poziție pe cale).
* **Id:** `Model.Car.id` (string, stabil).
* **Garnitură:** nu există clasă Train/Consist. `car.EnumerateCoupled(Car.LogicalEnd.A)` dă lanțul cuplat în aceeași ordine de la orice vagon → id garnitură = id-ul primului vagon, index = poziția în listă. `IntegrationSet` *nu* e garnitura (poate conține tăieturi necuplate care se ating).
* **Viteză:** `car.velocity` (m/s, pozitiv spre capătul fizic **F**), actualizată în FixedUpdate. `Car.End { F, R }` e fizic, `LogicalEnd { A, B }` e ordinea în garnitură (`FrontIsA`).
* **Masă:** `car.Weight` (lb, gol + încărcătură) × 0.45359237 → kg. `car.LoadFraction` (0–1).
* **Gol/încărcat:** nu există helper; `CarOpsExtensions.GetLoadInfo(car, slot)?.Quantity > 0` pe `Definition.LoadSlots`, sau `LoadFraction` peste un prag. Atenție: la locomotive/tendere combustibilul și apa contează ca încărcătură.
* **Presiune cilindru frână:** `car.air.BrakeCylinder.Pressure` (psi; jocul consideră „aplicat” > 2 psi, maxim afișat 72).
* **Diametru roată:** vagoane: `TruckDefinition.Diameter` (m, via `Definition.TruckIdentifier`; câmpul `Wheelset.diameterInInches` e internal); abur: `WheelsetDefinition.Diameter` / `SteamLocomotive.GetDriverDiameter`; diesel: `DieselLocomotiveDefinition.WheelDiameterIn` (inci).
* **Osii:** jocul nu ține nicio poziție per osie, doar centrele boghiurilor.
  * Vagoane și diesel: boghiul din față = `car.TruckLocationA` (e capătul **F**, nu A logic), cel din spate = `Graph.Shared.LocationByMoving(TruckLocationA, -car.truckSeparation)`. Osiile = centru ± jumătate din ampatamentul boghiului (`TruckDefinition.NumberOfAxles`, din `WheelTransforms`).
  * Abur: `TruckLocationA` rămâne **invalid**. Pozițiile vin din `SteamLocomotiveDefinition.Wheelsets` (`Offset` față de centru, + spre F; `Length`; `NumberOfAxles`): `LocationByMoving(car.WheelBoundsF, ws.Offset - PositionHead + car.wheelInsetF)`, iar în grup osiile pornesc de la `-Length/2` cu pasul `Length/(N-1)`.
  * Motoare: abur = grupul `MainDriverIndex`; diesel = toate osiile boghiurilor; restul niciuna.
* **`Track.Location`:** `segment`, `distance` (m, măsurată de la capătul `end`), `end` (A/B). `loc.DistanceTo(TrackSegment.End.A)` = distanța de la capătul A (ce așteaptă `AxleSnapshot.DistanceAlongSegmentM`).
* **Poziție în lume:** `Graph.Shared.GetPosition(loc).GameToWorld()`.

### Cale (`GameTrackInfo`)
* **Segment:** `Track.TrackSegment.id` e stabil între sesiuni (salvările MOW și pozițiile vagoanelor sunt indexate după el). Căutare: `Graph.Shared.GetSegment(id)`. Lungime: `segment.GetLength()` (m). Segmentele `Ephemeral` sunt previzualizări – de ignorat.
* **Clasa MOW:** `segment.PostedTrackClass` (1–5, implicit 5 înainte de inițializarea MOW). E clasa pe care o folosesc și jocul (avarii, AutoEngineer). Viteze maxime pe clasă: 10/25/40/60/80 mph.
  * **Clasa din editor are prioritate:** clasele puse în editor (mod-ul customizer al hărții) stau în Map.json la `"traincody.pathTerrainMask".tracks.<segmentId>.startingClass` (uneori și `graph.segments.<id>.startingClass`). Jocul nu le citește, așa că MOW le arată pe toate ca 5. `GameTrackInfo` citește o dată fișierul `Game.ActiveMapDefinition.MapDataAbsolutePath` (din orice secțiune de top cu `tracks`, plus `graph.segments`); segmentele fără `startingClass` folosesc `PostedTrackClass`. Log: „track: map editor classes for N segments …”.
* **Macazuri:** nu există clasă dedicată; un `TrackNode` cu 3 segmente (`Graph.Shared.IsSwitch(node)`). `Graph.Shared.DecodeSwitchAt(node, out enter, out normal, out reversed)`; ruta activă = `node.isThrown ? reversed : normal`. Un segment e abaterea dacă e `reversed` la acel nod.
  * Pozițiile inimii/călcâiului nu sunt stocate. Aproximare publică: distanța inimii de la nod ≈ `SwitchGeometry.MeasureRailApproach(normal, reversed).Station`; călcâiul = inima + 1.5 m (constantă hard-codată în `SwitchGeometry.LayOutLegs`). Pe fiecare picior, capătul dinspre nod e `seg.EndForNode(node)`.
* **Tuneluri și poduri:** doar flag-uri pe segment, `TrackSegment.Flags`: `Bridge = 2`, `BridgeSupportsSteel = 4`, `Tunnel = 8`, `Yard = 16`. Pod de oțel = `Bridge | BridgeSupportsSteel`; doar `Bridge` = estacadă de lemn. Tunelurile n-au volume/triggere; e la nivel de segment întreg.

### Cameră (`GameCameraSource`)
* `CameraSelector.shared.CurrentCameraIdentifier` ∈ `FirstPerson, Strategy, Dispatcher, Fly`. Poziția pentru audio: `Camera.main.transform.position` (așa face și jocul).
* **Interior:** `FirstPerson` și personajul e pe/în vagon: `character.character.IsSeated` + `Seat.GetComponentInParent<Car>()`, sau `PlayerController.GetRelativeCar()` (internal; logica: rigidbody-ul de care e atașat `motor` → `GetComponentInParent<Car>()`). Nu există flag „în cabină”.
* **Orbită:** `Strategy` cu `strategyCamera.FollowCar != null`, sau `Fly` cu `Mode == Follow`.
* **La sol:** `Strategy` fără `FollowCar`, `Fly` cu `Mode == Free` sau `Track` (fixă, doar se rotește spre tren), `FirstPerson` pe jos.

### Sunetele originale (`StockAudioSuppressor`)
* **Joante:** `RollingStock.WheelClackAudio.Roll(float, float, float, in Track.Location)` → `ClackVoicePool.Play`. Patch `Prefix` pe `WheelClackAudio.Roll` cu `return false` (ultimul parametru: `typeof(Location).MakeByRefType()`). Animația roților nu e afectată (se face înainte, în `Wheelset.Roll`). Jocul folosește o grilă uniformă de joante (`WheelClackProfile.jointDistance`) per segment. Bug în joc: la locomotivele cu abur clack-urile nu se aud deloc (primesc `TruckLocationA` invalid).
* **Rulare + scârțâit în curbă:** un singur synth, `Audio.Rolling.RollingSynthVoice.Drive(...)`; scârțâitul vine din curbură, nu din frâne. Nu-l atingem (nu e treaba noastră); dacă vreodată, `Prefix` care pune `squealGain = 0`.
* **Frâne:** jocul **nu are** scârțâit de saboți. Există doar sunete de aer (`Car.UpdateBrakeExhaust`, furtune, robinete). `MuteStockLowSpeedBrakes` nu are ce opri.
* **Fereastra de reglaj din joc (0.3.0, `TuningWindow` + `SettingsPanel`, Ctrl+Shift+X sau Preferences > Mods):** fereastră nativă a jocului (`UI.Windows.BuilderWindowBase`, creată cu `WindowManager.Shared.CreateWindowWithComponent<T>()`, conținut cu `UI.Builder.UIPanelBuilder`), deci opacă, prinde mouse-ul și își ține poziția. Tasta vine din `Ui.Hotkey` (citită de `ConfigHotkey` în `OnGUI`). Ctrl+Shift+Z e Redo în joc, deci nu se folosește. Secțiunea din Preferences > Mods respectă convenția comună a modurilor: listă de acțiuni în slotul AppDomain `ashenmare.preferences-mods.v1` și postfix pe `PreferencesBuilder.BuildTabs`; tab-ul `ashenmare.mods` îl adaugă modul al cărui draw e primul în listă. Sliderele modifică direct `TrackAcousticsMod.Settings`, deci se aplică live; la schimbarea lungimii șinei se cheamă `AcousticsEngine.ResetTracking()`. „Save” serializează setările în `TrackAcoustics.settings.json`; „Reload” și „Defaults” înlocuiesc obiectul, reconstruiesc engine-ul și redesenează panoul. Numărul de voci și `DebugJoints` se aplică abia la următoarea încărcare a lumii.
* **Secvențe, scrâșnet, frână de mână (0.3.0):** `AxleGroups` grupează osiile pe tren (boghiuri sub `BogieMaxGapM`, perechi de boghiuri sub `PairMaxGapM`); `SampleSet` citește secvențele din numele fișierelor (`<stem>_a`, `_b`, ...). Curbura vine din `Graph.CurvatureAtLocation(Location)` (grade de curbă, 5 eșantioane pe segment). Frâna de mână: jocul calculează forța de frânare ca `max(handbrakePercent * Car.BrakeForceMultiplierHandbrake, BrakeCylinder.Pressure / 64)` (`CarAirSystem.CalculateTargetBrakePercent`); modul trimite modelului de frână echivalentul în psi.
* **Diagnostic (`DebugJoints`, `DebugJointCount`):** loghează primele N joante trecute de osia 0 a vagonului camerei (altfel locomotiva cea mai apropiată, altfel vagonul cel mai apropiat): segment, clasă, lungime șină, chainage, distanța parcursă de la joanta precedentă, timpul dintre joante × viteza, distanța în linie dreaptă între cele două poziții și lista lovituri ale celorlalte osii ale vagonului între timp (`a{osie}@{metri}`), plus contoare `stock Roll calls` (apeluri `WheelClackAudio.Roll`) și `stock clacks played` (`ClackVoicePool.Play`; cu MuteStockJoints trebuie să rămână 0). Linii „[TrackAcoustics] debug joint #…” în Player.log.
* **Mixer:** `Audio.AudioController.Group.WheelsClack` („Wheels/Clack”) și `Group.WheelsSqueal` („Wheels/Squeal”, nefolosit de joc) – de pus pe `AudioSource.outputAudioMixerGroup` ca sunetele noastre să urmeze sliderul „Wheels” (`VolWheels`).
