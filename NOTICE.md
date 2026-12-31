# The Stadium Viewer — notice

The Stadium Viewer's Unity project (`Assets/`, `Packages/`, `ProjectSettings/`) and its art
sources (`Art/`) come from vexus-player (`github.com/kamcpp/vexus-player`), commit `3886be9`
("Add the 2D football game and Unity 3D match experience"), copied without its history on
2026-12-08.

## Author

The project, its code and most of its art are **Soheil Bagheri's** work. vexus-player carries no
licence file of its own. Kam Amini confirmed on 2026-12-08 that VEXUS may take and change it.

## Changes made in the copy

- Left out: vexus-player's JavaScript match engine (`LocalBaselineJs`, `LocalBaseline.js.txt`,
  `LocalScenarioLibrary.bytes`) and the Scenario Lab (`ScenarioLab.cs`, its scene and menu
  entries); the code that named them changed to play recorded clips only.
- Left out: the SkillCorner motion (`Art/MotionSources/SkillCorner/`, `Art/number8_match_pass.py`)
  and the Showcase clips and scenes made from it ("Full-body match pass", "VU short pass -
  shoulders and arms", "Jog, shoulder check, receive and VU pass", their comparison scenes and
  credits, and the "Number 8 match library" scene, which plays them).
- The made player "Amadou Diallo" renamed "Malick Doruva", in his name, his files and the kit
  shader's parameters; his face kept.

## Brought up to vexus-player's `f32a357` (2026-12-20, v7 Phase 1.5)

kam, 2026-12-20: "we need to update the studio viewer with whatever it has new". vexus-player's five commits of
2026-12-15 to 2026-12-19 (`0c6636a` to `f32a357`), Soheil Bagheri's: 189 new files (the Player Studio and its
reviews, the face library, the generated squads, the officials, the Midfield Reference and Staging scenes and the
"Nova 8 cross and 10 finish" Timeline), 32 changed only there and taken, 15 changed on both sides and merged by
hand (each keeping the Stadium Viewer's own changes: the World's feed, the rename, the web build's samplers).

- **The face library** (`Art/FaceLibrary`, `Resources/FootballFaces`): eleven portrait plates its README calls
  "original generated depictions of fictional adult footballers", 44 fictional identities (Nico Valero, Idris
  Sako, ...); "No full-head scans or profile photographs were used". The generator is not named in vexus-player.
- **Still left out**: the JavaScript engine, the Scenario Lab (the new scene choice in `MatchdayTools` without
  it) and the SkillCorner motion; none of the new files names them, nor "Diallo".

## Third-party sources

**CMU Graphics Lab Motion Capture Database** (takes 35_02, 127_08, 10_01, 10_03; `Art/MotionSources`,
and the walk, sprint, shot and inside-foot pass retargeted from them). The data used in this
project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF
EIA-0196217. The motion data is not resold, in its own or a converted form.

**Erik Wilmes (2020), *Inertial Sensor-Based Motion Tracking in Football with Movement Intensity
Quantification – Data*, Vrije Universiteit Amsterdam**, https://doi.org/10.5281/zenodo.3732988,
participant PP03, Vicon trial 16 (`Art/MotionSources/VU/PP03_trial16.c3d`). Licensed under
Creative Commons Attribution 4.0 International, https://creativecommons.org/licenses/by/4.0/.
Changes: the pelvis, knee and ankle markers mapped to the "Number 8" rig at 60 fps; boot roll,
ball contact, the ball's ground roll and the upper body fitted or authored.

**"WWS FootballAustriavs.Sweden.ogg" by Torsten Nilsson for Work With Sounds**, Wikimedia
Commons (`Assets/Resources/StadiumCrowd.wav`). Licensed under Creative Commons Attribution 4.0
International, https://creativecommons.org/licenses/by/4.0/. Changes: "Adapted … as a 33-second
stereo loop. Excerpted, filtered, level-adjusted, crossfaded and converted to 24 kHz PCM"
(`Assets/StreamingAssets/StadiumCrowd-Credits.txt`).

**"metal whistle.wav" by strongbot**, Freesound (`Assets/Resources/RefereeWhistle.wav`). CC0.

**MPFB** (github.com/makehumancommunity/mpfb2): its base mesh, for the heads, the arms and the
shorts (`Art/PlayerHeads.blend`, `Art/PlayerBody.blend`). MPFB's assets are released under
CC0 1.0 Universal; its GPLv3 code is not included.

**The MakeHuman system asset pack**: assets of the faces. CC0.

**Generated images**: the texture references in `Art/TextureSources` (see its `Prompts.md`) and
the maps baked from them, and the made faces and their maps, were made with an image generator
("the built-in ImageGen tool"); its terms of use are not stated.

**Unity**: the project uses Unity's own modules only (`Packages/manifest.json`), under Unity's
terms.

## Taken into the p11-app later (P11, 2026-12-26)

- **"VU short pass - shoulders and arms"** (`Assets/Football/Showcase/PlayerMotion/`), one of the clips "left out"
  above, came in with the rig builder's sources (P11 todo 1.5.39); kam: "Keep it, add the notice". It adapts the
  shoulder, arm and palm poses of **SkillCorner Open Data** (released by SkillCorner with PySport; Brisbane Roar v
  Perth Glory, 21 December 2024, match 1925299, pass event 8_460) onto the VU PP03 trial 16 retarget (Erik Wilmes,
  Vrije Universiteit Amsterdam, CC BY 4.0). The SkillCorner data is under the MIT License, © 2020 SkillCorner; its
  notice and both credits are in `Assets/Football/Showcase/PlayerMotion/Full-body pass credits.txt`, beside the clip.
  The other SkillCorner clips and scenes stay out.
- The rest of the rig builder's sources (P11 todo 1.5.39, listed in `IMPORT-MANIFEST.md`) and the editor tools'
  guide `PlayerStudio.md` (P11 ADR-0347).

## P11 UI fonts

Archivo, Inter, Kode Mono, [Noto Sans Arabic](https://github.com/google/fonts/tree/main/ofl/notosansarabic)
and [Noto Sans Japanese](https://github.com/google/fonts/tree/main/ofl/notosansjp) are distributed under
the SIL Open Font License 1.1. Copyright notices and licenses ship in `Assets/StreamingAssets/P11FontLicenses`.
The P11 font files contain static instances for the UI. P11Sprint880 applies a six-degree slant to
the Archivo display face. Unity builds dynamic glyph atlases from the packaged fonts.
