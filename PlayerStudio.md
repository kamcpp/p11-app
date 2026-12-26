# Player Studio

## Match actions and goalkeepers

The [action review](../artifacts/action-review/index.html) links 15 match excerpts, 22 staged drills, six side-by-side comparisons and the 93 original Number 8 takes. The original library remains a historical reference. The live controller uses the generated player's limb lengths, step timing and contact cues. The staged header under pressure assigns one touch, with a second player marking. It does not simulate two simultaneous headers.

To reproduce the checks, run the following from the repository root with `UNITY` set to the editor executable and a fresh output directory. The capture samples the bundled recording at 30 Hz including its end hold. The excerpt times in `ActionReview.Replay` and the counts in `check_actions.py` are specific to this recording.

```sh
OUT=$(mktemp -d)
node --import tsx scripts/preview-squads.ts 11081 22073 "$OUT/match.json"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod ActionReview.Drills -footballAppearanceOutput "$OUT/drills" -logFile "$OUT/drills.log"
"$UNITY" -batchmode -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerStudioReplay.Capture -footballReplay -actionReview \
  -studioSquadRecording "$OUT/match.json" 11081 22073 \
  -footballAppearanceOutput "$OUT/replay" -logFile "$OUT/replay.log"
python3 unity/Art/check_actions.py "$OUT/drills" "$OUT/replay" "$OUT/drills.log"
```

Add `-studioSamples` to either Unity invocation to render every fifth frame while still recording all pose samples. Each CSV includes both feet. The hand check measures palm centres at the catch or parry frame. It cannot certify exact surface contact. The recovery measurements use successive head positions in actor coordinates. The boot checks use heel and toe markers in world coordinates.

## Movement review

Open the [Unity motion review](../artifacts/motion-review/index.html) for the revised [11v11 replay](../artifacts/motion-review/Match.mp4), [side-by-side video](../artifacts/motion-review/Compare.mp4) and [44 studio runs](../artifacts/motion-review/Runs.mp4). The videos in `players-44-refined` preserve the previous movement for comparison. The studio runs use the authored gait path. The staged change of pace and generated match squads also exercise the captured sprint.

The shared outfield rig now fits stance time to distance travelled each cycle. Foot roll, heel recovery, pelvis height and knee extension use the same stride phase. A step toward an interception has a limited recovery speed, and the timed contact can still place the boot at the ball. Shoulders and wrists transition independently of hip turns. Dedicated saves, slides, fouls and throws retain their own animation paths.

The [motion source notes](Art/MotionSources/README.md) identify CMU takes 35_02 and 127_08 and SkillCorner event 8_460. Walk and sprint knee timing informed the procedural curves. The game still samples the retargeted CMU sprint. The short pass uses authored arm angles informed by the tracked wrist paths. The original source notices remain with the data.

### Repeat the movement checks

Run these commands from the repository root with the Unity project closed. The `-motionFilm` option adds the staged acceleration frames. The default sampling frequency is 60 Hz. Use `-motion30` for 30 Hz. Add `-motionTrace` to the squad replay command below to record both feet for all 22 starters.

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.6.9f1/Unity.app/Contents/MacOS/Unity
OUT="$(mktemp -d)"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod MotionReview.Generate -motionFilm -footballAppearanceOutput "$OUT/run" -logFile "$OUT/run.log"
python3 unity/Art/check_motion.py "$OUT/run/motion.csv"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod MotionReview.Generate -motion30 -footballAppearanceOutput "$OUT/half" -logFile "$OUT/half.log"
python3 unity/Art/check_motion.py --fps 30 "$OUT/half/motion.csv"
C=artifacts/motion-review/Checks
python3 unity/Art/check_motion.py --match "$C/MatchAfter.csv" --before "$C/MatchBefore.csv"
```

The [measurement table](../artifacts/motion-review/Checks/Motion.txt) reports differences between successive samples. Pelvis height and forward wrist travel use the player's local coordinates. The near-ground measure follows the same heel or toe stud in world space while both readings are within 15 mm of the turf. Knee counts include both legs and exclude the first sample. Near extension can be intentional. The checks are regression indicators for these sequences.

## Generate a squad

Open **Football → Squad Generator** in Edit Mode. The sample seed is **11081**. Select a row to inspect the match model or portrait and rotate it. **New squad** picks a new seed. **Reroll** changes only the selected player. Entering a different seed creates a fresh squad with zero rerolls. Use **Save JSON** and **Load JSON** to keep an edited squad across Unity sessions.

Matchday starts with Atlas seed **11081** and Nova seed **22073**. Each team fields shirts 1–11. Shirts 12–22 are available in the generator as reserves. This prototype does not implement substitutions.

Enable **Use for Atlas in this editor session** before pressing Play to preview a different Atlas squad or its rerolls. Nova keeps its generated lineup. Turn off the checkbox to restore the default Atlas squad and any saved Player Studio override for shirt 3. Explicit single-player command-line overrides take precedence.

Set **Fresh squads** and choose **Export JSONL** to write one fresh recipe per line, starting at the displayed seed and counting up. Batch export omits individual rerolls. The sample [100-team file](../artifacts/players-44/TeamA/Squads.jsonl) covers seeds 11081–11180, or 2,200 players. Each line can be loaded individually with `SquadRecipe.Parse`. Allocate non-overlapping seed ranges for different batches.

### What gets stored

Each recipe records a version, a signed 32-bit seed and 22 reroll counts. The [example](../artifacts/players-44/TeamA/Squad.json) takes 84 bytes before any database overhead. Keep the recipe with the team. Build only visible players when a match or preview loads. Do not generate or store a mesh per account. The team API uses the permanent numeric club ID as its seed. Gameplay player IDs remain separate. Reusing the same seed and counters deliberately recreates the same appearances.

### Blended heads in version 5

To inspect the geometry in **Football → Squad Generator**, choose **Compare original** or a squad member and select **Clay head**. Use **Front**, **35°**, **Profile** and **Rear** to compare silhouettes. Switch to **Portrait** to see skin and hair from the same angle. The clay preview clears the groom on the temporary model only. It leaves the saved recipe and match appearance unchanged.

New squads draw from [44 original footballers](../artifacts/players-44-refined/index.html). Choose **Compare original** in the generator to inspect each one separately. Select **Selected squad member** to return. For an older draft, use **Upgrade to balanced face selection (v5)**, then save a new copy. Seeds, rerolls, physiques, shirt numbers, clothing sizes and boots carry over. Loading a v1 through v4 file preserves its generation until you upgrade. Version 4 retains the old contributor IDs and weights. Both library versions use the current face art.

Each shirt has a pair of sources from a deterministic team shuffle. Rerolls swap their roles for the skull and eyes. A rotation assigns each shirt one contributor from the opposite eleven for the nose. Every second reroll switches which member of that pair contributes. A dominant source supplies 61-93% of each feature. The primary head supplies continuous skin colour. Local contrast at the eyes, nose and lips follows the regional weights.

Shirts 1-11 and 12-22 each use 33 distinct sources, including after individual rerolls. Across all 22 players every source appears once or twice. A lineup combining the two groups can share sources. The guarantee applies within a team, and different clubs can draw the same faces. See the [fit and rebuild notes](Art/FaceLibrary/README.md).

The [side-by-side review](../artifacts/players-44-refined/Review.pdf) pairs the earlier and revised Unity models with generated design references. The interactive viewer can switch between those sheets and the original face plates. Inspect [both blended rosters](../artifacts/players-44-refined/Squads.html) and the [11v11 replay](../artifacts/players-44-refined/Match.mp4) separately. Studio and spectator models share the same rig. Spectator hair uses fewer guides and ribbon segments.

Watch [all 44 originals running](../artifacts/players-44-refined/Runs.mp4) in groups of four or select **Watch run** in the [gallery](../artifacts/players-44-refined/index.html). The staged run uses the match pose controller, accelerating from 4.2 to 6.1 m/s while the camera shifts from front to side. The stride review writes 90 PNG frames per player at 30 fps by default. Use `-firstId`, `-lastId` and `-strideFrames` to change the capture range and length.

### Team creation and matches

Call `teamSquad(id)` from the account service when allocating a team or use `GET /api/teams/11081/squad` on the local server. A permanent unique integer from 1 through 2147483647 maps directly to one stable recipe. If your account keys are UUIDs, allocate a separate unique integer in your database. Renaming a club or changing opponents leaves its appearance intact. This checkout has no account lifecycle or persistence layer. The endpoint is a stateless recipe generator. Save edited recipes separately.

For `POST /api/matches`, add `"teamIds":[11081,22073]` to the ordinary 11v11 config. Both clubs need distinct IDs. Use any eleven shirt numbers from 1–22, with one keeper at 1 or 12 per club. The existing wire field `squadV4` carries only the team seed. Fresh matches use the current generator version. Unity builds the selected shirt from that team's fresh recipe and applies home or away colours. An explicit player override takes precedence, followed by network team IDs, then the local Atlas preview. The API currently serves fresh squads only. Editor rerolls are local. Neither match statistics nor player ability determine appearance. Recipes differ across keys, but physical resemblance remains possible.

[Scale review](../artifacts/players-44-refined/Scale.txt) exercises Unity's actual parameter generator. It checks slot assignments, source separation, normalized weights, height range and cut distribution. Rendering each player is intentionally outside that loop. Build meshes on demand, cache visible players and profile the actual target device. The result does not benchmark signup traffic, prove global visual uniqueness or establish a frame rate.

### Earlier version 3 comparisons

**Head construction** uses four original head shapes in `Scripts/HeadForms.cs`. Each has 24 corresponding cross sections from crown to chin, plus its own orbit, brow, cheek, nose and lip landmarks. A has a long vault and projecting chin, B a broad mandible, C a rounded forehead and fuller midface, and D a tapered jaw with higher cheekbones. The heads share vertex order so the same rig and expression seams work for all of them. The generator builds one head per player.

**Regional blending** in `Scripts/FaceBlend.cs` selects separate pairs for the skull and cheeks, eyes and brows, nose, and mouth and jaw. The primary contribution ranges from 61% to 93%. Each fresh eleven uses 11 different primary skull and eye pairings out of 12. Individual rerolls keep the other 21 slots stable and can repeat a pairing. Players across teams can resemble each other.

**Surface detail** comes from four original generated portrait references in `Resources/HeadForms.png` in A, B, C, D reading order. The shared shader registers the features on each portrait, blends local detail according to the shape weights and adjusts the result for the selected skin tone. The visible eyes are separate moving geometry. The four references are frontal, so profile depth comes from the authored 3D sections. All players share the same rig, expression controls and supporting detail maps.

[See the four neutral heads](../artifacts/squad-generator-v3/Bares-35.png), [the A to B blend in 25% steps](../artifacts/squad-generator-v3/BareBlend.png) and [all 22 blends under identical conditions](../artifacts/squad-generator-v3/Blends.png). The neutral comparisons hold non-blend settings fixed. [Blends.csv](../artifacts/squad-generator-v3/Blends.csv) lists the weights rounded to whole percentages. The recipe regenerates them at full precision.

- **Hair** includes shaved, buzz, crop, curls, round coils, quiff, side part, crest, topknot, twists and waves. The match mesh keeps the large shapes and uses fewer strands. Clean, shadow, moustache, goatee and short boxed beard finishes vary independently.
- **Skin** uses per-player colour balance and warmth on the face, eyelids, ears, neck, hands, arms and knees. The shader also varies brows, freckles and facial hair. Players still share the same source skin detail maps.

Each eleven has one keeper, four defenders, three midfielders and three attackers. Roles influence height. One build parameter links shoulder width, trunk and limb sizes. These choices affect presentation only. Keep the existing draw order, shapes, palette and shader paths stable when adding later versions.

[Compare the same six players](../artifacts/squad-generator-v3/BeforeAfter.png) with v2 on top and v3 below. [View all 22 portraits](../artifacts/squad-generator-v3/Heads-35.png) in shirt order, 1–11 above 12–22.

```csharp
var squad = SquadRecipe.Parse(savedJson);
var settings = ScriptableObject.CreateInstance<PlayerStudio>();
squad.Fill(settings, 7, spectator: true);
settings.Assemble(new GameObject("Atlas 7"));
UnityEngine.Object.Destroy(settings); // Runtime assembly copies the settings immediately.
```

In the earlier v3 sample, 11 match meshes total 449,626 vertices versus 2,022,418 for the studio versions. They share a material and use per-player properties. The sum of the 11 match assembly times in the editor review was about 0.97 seconds, excluding loading and rendering. Generation is synchronous. Budget for loading and profile target devices before shipping. The prototype does not include account storage, network delivery or a production load test.

### Reproduce the sample

Run from the repository root with this project closed in Unity. The review checks upgrades from versions 1 through 4, normalized weights, distinct primary pairings, agreement between geometry and shader weights, deterministic regeneration, isolated rerolls, parameter ranges, kit numbers, goalkeeper gloves, mesh integrity and the batch export. The recording command uses the server roster for both sides with the bundled motion.

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.6.9f1/Unity.app/Contents/MacOS/Unity
OUT="$PWD/artifacts/squad-review-v5"
mkdir -p "$OUT/frames"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerLibraryReview.Generate -footballAppearanceOutput "$OUT/originals" -logFile "$OUT/library.log"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerStrideReview.Generate -footballAppearanceOutput "$OUT/runs" -logFile "$OUT/stride.log"
ffmpeg -y -framerate 30 -i "$OUT/runs/Run01/%04d.png" -c:v libx264 -crf 15 -pix_fmt yuv420p "$OUT/Run01.mp4"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod SquadScaleReview.Generate -firstTeam 1 -teamCount 1000000 \
  -footballAppearanceOutput "$OUT" -logFile "$OUT/scale.log"
node --import tsx scripts/preview-squads.ts 11081 22073 "$OUT/match.json"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod SquadReview.Generate -footballSquadSeed 11081 \
  -footballAppearanceOutput "$OUT" -logFile "$OUT/review.log"
"$UNITY" -batchmode -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerStudioReplay.Capture -studioSquadRecording "$OUT/match.json" 11081 22073 -footballReplay -studioSupersample \
  -footballAppearanceOutput "$OUT/frames" -logFile "$OUT/match.log"
ffmpeg -y -framerate 30 -i "$OUT/frames/%04d.jpg" -i "$OUT/frames/Pitch.wav" \
  -c:v libx264 -preset fast -crf 15 -pix_fmt yuv420p -c:a aac -b:a 160k -movflags +faststart "$OUT/Match.mp4"
```

## Edit a single player

Open the FootballPrompt Unity project in Edit Mode and choose **Football → Player Studio**. Choose **Ivo Serrano** in the Atlas FC 03 selector. The preview scene is separate from Matchday. Switch between **Portrait** and **Full player** and rotate the view to check the silhouette. The four tabs edit the same appearance.

- **Face** changes the shape of the head, eye sockets, eyelids, ears, cheeks, nose, jaw, chin and lips.
- **Skin and hair** controls skin tone, warmth, perspiration, stubble, iris colour and the groom. Curl volume controls the height of the crop or coils.
- **Build** sets height in centimetres, leg and torso proportions, shoulders and limb and trunk scales.
- **Kit** adjusts the lengths and openings of the Atlas garments and the two boot colours.

Enable **Use in Matches**, click **Save player**, and start a fresh 11v11 Atlas match to see the appearance on number 3. Clear that option to return to the generated lineup. It is off by default. Serrano’s settings live in `Assets/Football/Resources/Serrano.asset`. Amadou Diallo remains available separately in `AtlasPlayerStudio.asset`. Enabling either one in the editor clears the other’s match switch. The controls support Undo. **Restore defaults** resets the appearance and preserves the match switch.

### Single-player scope

Ivo Serrano is a fictional 186 cm Atlas FC centre-back. The 37 controls adjust his visual appearance within a fitted range. The number, team colours and simulation attributes stay fixed. Only Atlas 3 is replaced. Other footballers, match logic and the shared animation system stay in place.

Serrano’s mesh is generated in Unity from his own measurements. `SerranoFace.cs` builds the cranium, facial features, eyelids, eyeballs, ears and hair. `SerranoBody.cs` builds the visible body, garments and boots. `SerranoMesh.cs` constructs the skeleton, skin weights and expression and boot deformations for the existing match controller. `SerranoSurface.shader` samples the three original generated sheets and dedicated textures for the shirt, face, arms and lower kit in the undeformed model’s coordinates. This keeps details attached as he moves. Match playback adds ball tracking, blinking, an effort-dependent squint and a running expression. The sleeves share their boundary with the torso. Three extra blend shapes let the hem respond to acceleration and turns.

The **default crop** has 201,546 vertices and 269,862 triangles in one skinned renderer. It serves as a visual benchmark. The Squad Generator builds a lower-detail version for matches.

## Visual review

The original design is in `artifacts/serrano/Serrano-sheet.png`. The neutral fit, leg comparison and studio motion study are in `artifacts/serrano-legs/`. The shorts motion review is in `artifacts/serrano-fabric/`.

| File in the shorts motion review | What to look for |
| --- | --- |
| `Compare.mp4` and `Compare.gif` | Matched crops at half speed, previous pass on the left and dynamic fabric on the right |
| `Tracking.mp4` and `Legs.mp4` | Low camera on the updated player at normal speed and half speed |
| `Serrano.mp4` | Nine seconds of the 11v11 replay at 30 fps |
| `BeforeAfter.png` and `Checks/ClayComparison.png` | Same stride with surfaces and in clay |
| `StrideLegs.png` and `StrideLegsRear.png` | Two angles on the open hems and seat |
| `Checks/fabric.csv` | Maximum additional displacement in millimetres on each rim per frame, followed by the signed motion weights |
| `Checks/replay.csv` | Player and ball positions and playback times |

### Hand motion

The hand review is in `artifacts/serrano-hands/`. `Hands.mp4` pairs the full stride with a tracking shot of the right wrist at playing speed. `Compare.mp4` shows the previous hand on the left and the revised hand on the right at half speed, starting at frame 76 of the staged acceleration. `Serrano.mp4` shows the same player in the bundled 11v11 replay. `BeforeAfter.png` compares the matching sprint frame with the previous arm review.

`SerranoHands.cs` adds three joints per digit, bringing the skinned rig to 45 joints. The fingers flex independently according to the wrist's forward travel and height relative to the hips. The thumb moves toward the fingers as they close. The wrist follows changes in swing direction and the tips lag behind the knuckles. The filters reset on a cut. This is procedural hand motion layered onto the existing stride. It does not use a finger motion capture file. The shorts clearance check follows the five moving finger pads.

The `-studioHands` option in the stride review records the local joint angles in degrees from the bind pose and checks that all 30 finger joints are skinned and active. The separate mesh checks in `Checks/` sampled the shirt, shorts, arm and finger triangles on the default player and tested contact between fingers beyond the webbing. They apply to the two captured sequences.

### Walking and running

The earlier arm swing review is in `artifacts/serrano-swing/`. `Compare.mp4` pairs the previous walk and run on the left with the new motion on the right. `WalkToRun.mp4` shows front and oblique side views of the same staged acceleration from 1.42 to 5.6 m/s. This uses the forward gait controller. The recorded match in `Serrano.mp4` also exercises the sprint capture, contact poses and camera changes. `BeforeAfter.png` pairs the same approach step at frame 145.

At 186 cm the combined upper arm and forearm length decreased another 1.66 cm. The fingers curl less, the upper arms hang closer to the ribs and elbow bend builds as the player speeds up. A separate adjustment brings in the backswing during captured sprints. To keep the elbows from swinging wide, the wrist and forearm share the movement around the shorts. The hand checks the waistband and thigh independently. The forearm follows the rounded profile of the shirt.

In `Checks/stride.csv` and `Checks/arms.csv`, elbow and wrist widths are the distances from the centre of the torso along the chest's sideways axis, in metres. The review also checked the baked arm and hand triangles against the shirt body and shorts on each sampled frame. The counts in `Checks/StrideIntersections.csv` and `Checks/MatchIntersections.csv` come from a separate geometry check on the default player. They cover these sequences only.

### Previous arm proportion review

The arm comparison is in `artifacts/serrano-reach/`. Read `Proportions.png` from left to right as the kit reference, the previous Unity model and the revised model. The fingertips now sit above the hem. The shorts on the Unity player are still cut higher than in the kit reference. `Checks/ClayComparison.png` shows the old and new silhouettes from the front and side.

Serrano uses fitted shoulder-to-elbow and elbow-to-wrist lengths. The mesh maps the source skin landmarks onto those segments while preserving the wrist loop, sleeve opening and hand size. As each hand passes the shorts the shoulder rotates to clear the thigh, preserving elbow flexion. During short forward steps his arm swing blends in the jog at the current stride phase. This leaves foot timing and the other players' proportions unchanged.

`BeforeAfter.png` compares frame 145 of the replay. `Compare.mp4` shows the approach with the previous version on the left. `Serrano.mp4` contains the complete nine-second passage at playing speed. With `-studioFit`, the replay checks both arm segments and saves elbow flexion, shoulder-to-wrist distance, wrist height relative to the hips and forward offset from the shoulder to `arms.csv`. Zero degrees means a straight elbow.

### Shorts motion

`SerranoFabric.cs` uses six damped springs on each leg. Hip flexion and extension gather the front and back panels. Thigh swing and travel through the air drive the hem's drag and flare. A delayed response allows the crease to travel along the fabric as the leg reverses. The controller substeps the springs, accounts for the selected shorts length and clears their history on a pose reset. Each motion shape carries its own normal changes. The shader reduces the fixed crease shading as these shapes take over. Signed motion weights use the project's unclamped blend shape setting.

The new shapes taper to zero at the waist and inseam. The fit check verifies this on the mesh and records movement relative to the thigh, excluding the existing hip corrections. The bundled run reached 30.7 mm at the left rim and 24.8 mm at the right. Player and ball positions matched the previous capture at all 270 samples. This is a reduced cloth model without general collision detection or self-collision.

Frame 228 (7.6 seconds into the clip) is the wide sprint pose. The `-studioFit` option captures the same pose in clay and with the regular material from four closer cameras. The `-studioLegs` option also captures two seconds from the lower camera. The two clips come from the same replay.

The lower kit uses `Resources/SerranoLowerKit.png`, a 1774 × 887 generated front and rear apparel plate. Separate samples follow each knee from the quadriceps to the sock cuff. A fine texture sample from the arm adds short hairs at a similar scale. The model includes patella, tendon and quadriceps contours. The shorts have two folded hems and matching edges at the centre seam. Four blend shapes ease the folds independently as each leg extends or lifts. The correction is calculated when the mesh is built and its weight follows the local thigh angle in play.

The arm and hand now share a wrist loop. The arm surface uses `Resources/SerranoArm.png` with elbow, wrist and knuckle landmarks, including a second texture projection near the sides of the forearm. The same plate is fitted to both arms. These checks cover the default appearance and the bundled replay. Extreme combinations of body and clothing settings can still produce intersections.

The shirt uses a generated fabric source saved in `Resources/SerranoJersey.png`. The number remains a separate procedural print. The hair consists of deterministic, tapered ribbon clusters. Specular highlights follow their direction. Head and neck share their texture coordinates and surface normals over the rear overlap. Facial detail contributes to pore relief and roughness. The shader approximates scattering with channel-dependent wrap lighting and a thin-surface transmission term.

The face texture in `Resources/SerranoDermis.png` is registered to the design using landmarks around the eyes, brow, nose and lips. The eyelid rims, lashes, inner mouth and stubble deform with the face. The resting pose closes the lips. In motion, running speed controls the range of jaw movement, and the lids follow a downward gaze. Blink weights account for the existing squint to prevent overclosure.

The original 37 appearance settings are unchanged. The portrait pass checks a temporary 174 cm alternate, three hairstyles, partial and closed blinks, and gaze in both directions. The matched panels use parallel projection. Their front eye line is at row 376 of the 1024-pixel design sheet.

The individual hair tips can shimmer at native match resolution. The optional `-studioSupersample` flag writes additional high-resolution studio panels and renders the replay at twice the width and height before resolving to 1600 × 900. This option affects offline capture only. It adds substantial rendering cost. Some folds and shadows from the source textures remain fixed as the player turns.

## Reproduce the captures

Run from the repository root with Unity closed on this project. The portrait pass checks skin weights and the blink deformation, captures dressed and clay views, and renders variants using temporary copies of the saved settings. The replay pass verifies that all 22 players and Serrano’s own mesh, shader and textures are present. It captures nine seconds of the bundled Atlas versus Nova recording beginning at 175.8 seconds. The command-line override leaves the saved match switch unchanged.

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.6.9f1/Unity.app/Contents/MacOS/Unity
OUT="$PWD/artifacts/serrano-hands"
mkdir -p "$OUT/frames"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerLibraryReview.Generate -footballAppearanceOutput "$OUT/originals" -logFile "$OUT/library.log"
node --import tsx scripts/preview-squads.ts 11081 22073 "$OUT/match.json" "$OUT/studio" "$OUT/stride" "$OUT/Checks"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerStudioReview.Stride -studioHands -footballAppearanceOutput "$OUT/stride" -logFile "$OUT/stride.log"
cp "$OUT/stride/stride.csv" "$OUT/stride/fingers.csv" "$OUT/Checks/"
ffmpeg -framerate 30 -i "$OUT/stride/Side%04d.png" -framerate 30 -i "$OUT/stride/Hand%04d.png" \
  -filter_complex '[1]crop=474:640:83:0,scale=640:864,setsar=1[b];[0][b]hstack=inputs=2' \
  -c:v libx264 -preset fast -crf 15 -pix_fmt yuv420p -movflags +faststart "$OUT/Hands.mp4"
ffmpeg -framerate 30 -i "$OUT/stride/Front%04d.png" -framerate 30 -i "$OUT/stride/Side%04d.png" \
  -filter_complex 'hstack=inputs=2' -c:v libx264 -preset fast -crf 15 -pix_fmt yuv420p -movflags +faststart "$OUT/WalkToRun.mp4"
"$UNITY" -batchmode -quit -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerStudioReview.Portrait -studioReview -studioSupersample \
  -studioMotionOutput "$OUT/studio" -footballAppearanceOutput "$OUT" -logFile "$OUT/portrait.log"
"$UNITY" -batchmode -projectPath "$PWD/unity/FootballPrompt" \
  -executeMethod PlayerStudioReplay.Capture -footballSerrano -footballReplay -studioFit -studioLegs -studioSupersample \
  -footballAppearanceOutput "$OUT/frames" -logFile "$OUT/match.log"
ffmpeg -framerate 30 -i "$OUT/studio/%04d.png" -c:v libx264 -preset fast -crf 15 \
  -pix_fmt yuv420p -movflags +faststart "$OUT/Studio.mp4"
cp "$OUT/frames/arms.csv" "$OUT/frames/fabric.csv" "$OUT/frames/replay.csv" "$OUT/Checks/"
ffmpeg -framerate 30 -i "$OUT/frames/Legs%03d.png" -c:v libx264 -preset fast -crf 15 \
  -pix_fmt yuv420p -movflags +faststart "$OUT/Tracking.mp4"
ffmpeg -framerate 15 -i "$OUT/frames/Legs%03d.png" -c:v libx264 -preset fast -crf 15 \
  -pix_fmt yuv420p -movflags +faststart "$OUT/Legs.mp4"
ffmpeg -framerate 30 -i "$OUT/frames/%04d.jpg" -i "$OUT/frames/Pitch.wav" \
  -c:v libx264 -preset fast -crf 15 -pix_fmt yuv420p -c:a aac -b:a 160k \
  -movflags +faststart "$OUT/Serrano.mp4"
```

To reproduce the earlier Diallo comparison, set `OUT` to a separate directory, add `-legacyStudio` to the portrait command and replace `-footballSerrano` with `-footballCustomPlayer` in the replay command. Use a distinct video filename.
