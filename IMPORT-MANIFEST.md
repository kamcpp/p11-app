# The import manifest (ADR-0288, ADR-0296)

The earlier lab's three Unity copies of the Stadium Viewer compared file by file: each file taken from the copy that changed it last (its last commit, else its file time), its `.meta` with it; the lab's repos only read.

- Files imported: 301 (vexus 293, vexus-player 4, vexus-unity 4).
- The same in every copy that has it: 229, not listed below.
- Differing, or in only some copies: 72, listed below.
- Dropped (ADR-0296): 244, listed at the end.

## Differing, or in only some copies

| File | Taken from | Why |
|---|---|---|
| `Assets/Football/Editor/MatchdayTools.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Resources/AdSlot.shader` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Resources/AthleteKit.shader` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Resources/DialloIris.png` | vexus-player | the same in vexus-player only |
| `Assets/Football/Resources/DialloLimbDetail.png` | vexus-player | the same in vexus-player only |
| `Assets/Football/Resources/DialloNeck.png` | vexus-player | the same in vexus-player only |
| `Assets/Football/Resources/DialloSkin.png` | vexus-player | the same in vexus-player only |
| `Assets/Football/Resources/DoruvaIris.png` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Resources/DoruvaLimbDetail.png` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Resources/DoruvaNeck.png` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Resources/DoruvaSkin.png` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Resources/SquadProfiles.json` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-08 14:59 (commit), vexus-player 2026-12-01 20:43 (commit) |
| `Assets/Football/Scripts/AdClicks.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/AdCreatives.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/AdExposure.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/AssistantRefereePose.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/AthleteAppearance.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-15 11:15 (commit) |
| `Assets/Football/Scripts/BowlGraphics.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/FootballerVisual.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/MatchDirector.cs` | vexus-unity | newest: vexus-unity 2026-12-20 03:36 (commit), vexus 2026-12-20 01:13 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/MatchFeed.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/MatchHud.cs` | vexus-unity | newest: vexus-unity 2026-12-20 03:36 (commit), vexus 2026-12-20 01:13 (commit), vexus-player 2026-12-01 20:43 (commit) |
| `Assets/Football/Scripts/MatchListPanel.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/MatchPresentation.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/MatchRadar.cs` | vexus-unity | newest: vexus-unity 2026-12-20 03:36 (commit), vexus 2026-12-20 01:13 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/MemoryReport.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/PerimeterAds.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/PitchAudio.cs` | vexus-unity | newest: vexus-unity 2026-12-20 03:36 (commit), vexus 2026-12-20 01:13 (commit), vexus-player 2026-12-01 20:43 (commit) |
| `Assets/Football/Scripts/PlayerTagsOverlay.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/ReplayBar.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/StadiumBowl.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/StadiumScoreboard.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/TeamLook.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/TouchlineCast.cs` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-19 17:09 (commit) |
| `Assets/Football/Scripts/VexusCredential.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Scripts/VexusSource.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/Football/Showcase/FullPlayerStudy/PlayerSurface.shader` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/FullPlayerStudy/Reference surface • limbs.mat` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/FullPlayerStudy/Reference surface • shorts.mat` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/FullPlayerStudy/Reference surface • socks.mat` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/FullPlayerStudy/jersey.png` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/FullPlayerStudy/shorts.png` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/FullPlayerStudy/socks.png` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Football/Showcase/PlayerMotion/Sprint.anim` | vexus | the same in vexus, vexus-unity, vexus-player; a Showcase asset the viewer uses |
| `Assets/Resources/PerimeterAds.json` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/AdCatalogueTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/AdLinksTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/AdRotationTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/BallHeightTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/ProtocolTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/RecordingReaderTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/StadiumWorldTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/TeamColorsTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/VexusViewer.Tests.asmdef` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer.Tests/EditMode/ViewerScreensTests.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/Net/GrpcWeb.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/Net/StreamCall.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/Net/VexusClient.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/Protobuf/Messages.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/Protobuf/Wire.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/VexusViewer.asmdef` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/AdCatalogue.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/AdLinks.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/AdRotation.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/StadiumWorld.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/TeamColors.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/ViewerScreens.cs` | vexus | the same in vexus, vexus-unity only |
| `Assets/VexusViewer/World/WorldDoc.cs` | vexus | the same in vexus, vexus-unity only |
| `Packages/manifest.json` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-15 11:25 (commit) |
| `Packages/packages-lock.json` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-20 00:51 (commit), vexus-player 2026-12-15 11:25 (commit) |
| `ProjectSettings/EditorBuildSettings.asset` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-08 14:59 (commit), vexus-player 2026-12-01 20:43 (commit) |
| `ProjectSettings/ProjectSettings.asset` | vexus | newest: vexus 2026-12-20 01:13 (commit), vexus-unity 2026-12-09 07:33 (commit), vexus-player 2026-12-01 20:43 (commit) |

## Dropped (desktop and mobile only, ADR-0296)

| File | Why | In |
|---|---|---|
| `Assets/Football/Scenes/ScenarioLab.unity` | the lab's engine (P11's replaces it) | vexus-player |
| `Assets/Football/Scripts/FootballerContactMotion.cs.orig` | a leftover | vexus, vexus-unity, vexus-player |
| `Assets/Football/Scripts/FrameTimingProbe.cs` | a probe | vexus, vexus-unity, vexus-player |
| `Assets/Football/Scripts/LocalBaselineJs.cs` | the lab's engine (P11's replaces it) | vexus-player |
| `Assets/Football/Scripts/ScenarioLab.cs` | the lab's engine (P11's replaces it) | vexus-player |
| `Assets/Football/Showcase/Editor/Number8Capture.cs` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Editor/Number8StudioShadow.cs` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/01  Anatomy.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/02  Bald head.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/03  Hair and fade.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/04  Jersey.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/05  Shorts.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/06  Socks.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/07  Boots.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Assembled player.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Boot lining • brushed black.001.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Boot trim • charcoal leather.001.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Boot • dark full-grain leather.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/BootContact.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Brows • dark brown fibres.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Collar and binding • ecru.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Contact.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Hair • clipped undercoat.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Hair • dark umber.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Hair • espresso.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Hair • reflected brown.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Hair • warm black.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Iris • radial hazel brown.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Laces • woven graphite.001.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Lacrimal tissue.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Lashes • espresso.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Lids • registered periorbital skin.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Lids • tear margin.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Mouth • vermilion and stubble.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Pinna • original ear.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Pupil • deep umber.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Reference surface • head.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Reference surface • jersey.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Sclera • warm ivory.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Arm and leg skin.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/AthleteSkin.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Hands and limbs.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Limb normals.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Limb roughness.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Limb tone.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Nail plate • natural keratin.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/Nail • free margin.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/mesh1.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/mesh2.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/mesh3.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Skin/mesh4.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Stitch • dark waxed thread.001.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Stud tips.001.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Undercoat • Black.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Undercoat • Sienna.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/FullPlayerStudy/Undercoat • Umber.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/01 Teal jersey and socks.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/02 Teal rib and seams.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/03 Ivory knit and print.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/04 Charcoal shorts.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/05 Warm skin.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/06 Boot leather.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/07 Boot panels.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/08 Cleat soleplate.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/09 Braided laces.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/10 Dark stubble.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/10 Number 8 portrait.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/11 Ball ivory.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/12 Ball black.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/13 Ball seams.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/14 Hair roots.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/15 Curl bundles.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/16 Curled fibres.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/17 Curl accents.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/18 Dark brown irises.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/19 Teal sock knit.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/20 Teal sock cuff.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/21 Teal mesh panels and seams.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/22 Ivory heat transfer number.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/23 Shorts hem tape.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/24 Teal topstitch thread.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/25 Ivory collar weave.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/26 Ivory collar thread.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/27 Cleat stitching and studs.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/28 Worn stud tips.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/29 Reference curl clusters.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/30 Natural nail plates.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/31 Corneal tear film.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/32 Tapered curl roots.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/Chalk paint.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/Sculpted short hair.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/Training turf.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/brown_eye.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/eyebrow001.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Materials/young_darkskinned_male_diffuse.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8.fbx` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8BootDetail.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Cornea.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8CurlCards.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Curls.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Fabric.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Face.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Iris.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8LimbStudy.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8PortraitSurface.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Print.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8ShortsStudy.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Showcase.cs` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8StudioFloor.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Surface.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Turf.shader` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Twill.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/Number8Undercoat.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerHeadStudy/Clay head.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerHeadStudy/Clay.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerHeadStudy/Sculpt.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Deforming surfaces.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Dribble.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Football animations.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Footballer.controller` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/FootballerMotionReview.cs` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Full-body match pass.anim` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Full-body pass comparison.unity` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Full-body pass credits.txt` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Idle.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Inside-foot pass comparison.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Inside-foot pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Jog and check left shoulder.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Jog into space.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Jog, shoulder check, receive and VU pass.anim` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Match ball.asset` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Accelerate and brake.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Accumulated-foul free kick.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Acknowledge teammate.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Backpedal.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Body block and deflection.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Carry and cut left.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Carry and cut right.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Chest cushion.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Chest-height catch.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Clear under pressure.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Close alternating touches.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Close angle and retreat to set.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Curved through ball.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Cut left off the ball.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Cut right off the ball.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Defensive jockey.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Defensive wall set and jump.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Direct free kick.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Driven ground pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Drop and punt.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/First-time layoff.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/First-time strike.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Fouled fall and get up.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Futsal kick-in.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Goal kick.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Ground scoop.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/High claim.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/High dive left and recover.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/High dive right and recover.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Indirect free kick.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Intercept a ground pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Jumping header and landing.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Keeper ready stance.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Keeper shuffle across goal.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Kickoff tap.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Lifted finish.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Lofted corner.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Lofted pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Long diagonal switch.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Long hand distribution.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Low dive left and recover.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Low dive right and recover.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Low gather left.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Low gather right.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Missed poke and recover.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Missed slide and recover.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Open onto left foot.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Partners/Shoulder challenge - carrier - partner.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Partners/Shoulder challenge - challenger - partner.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Partners/Training partner.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Penalty run-up and strike.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Placed finish.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/React to conceding.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Scan left.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Scan right.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Scorer celebration.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Secure and carry ball.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Shield and turn away.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Short corner.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Short hand distribution.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Short left-foot pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Shoulder challenge - carrier.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Shoulder challenge - challenger.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Shuffle left.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Shuffle right.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Slide tackle left and get up.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Slide tackle right and get up.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Sole stop.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Sprint knock-on and chase.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Standing header.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Standing parry.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Standing tackle left.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Standing tackle right.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Tackled stumble and recovery.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Thigh cushion.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Through ball.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Trap with left instep.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Trap with right instep.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Turn in place.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Two-handed throw-in.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Match library/Wide cross.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Number 8 match library.unity` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Number8MatchLibrary.cs` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Panel 1.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Panel 2.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Panel 3.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Panel 4.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Panel 5.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/PassComparison.cs` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Pitch markings.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Receive on the turn into VU pass.unity` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Receive on the turn.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Rigged footballer.prefab` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Shoot.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Short inside-foot pass - upper-body edit.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Short inside-foot pass.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Short pass comparison.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Training grass.png` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/Training pitch.mat` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/VU pass shoulder comparison.unity` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/VU pass upper-body comparison.unity` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Football/Showcase/PlayerMotion/VU short pass - shoulders and arms.anim` | the Showcase study (unused by the viewer) | vexus-player |
| `Assets/Football/Showcase/PlayerMotion/Walk.anim` | the Showcase study (unused by the viewer) | vexus |
| `Assets/Resources/LocalBaseline.js.txt` | the lab's engine (P11's replaces it) | vexus-player |
| `Assets/Resources/LocalScenarioLibrary.bytes` | the lab's engine (P11's replaces it) | vexus-player |
| `Assets/VexusViewer/Net/WebGlFetch.cs` | the WebGL build | vexus, vexus-unity |
| `Assets/VexusViewer/Plugins/WebGL/AdLinks.jslib` | the WebGL build | vexus, vexus-unity |
| `Assets/VexusViewer/Plugins/WebGL/GrpcWebFetch.jslib` | the WebGL build | vexus, vexus-unity |
| `Assets/VexusViewer/Plugins/WebGL/PageCredential.jslib` | the WebGL build | vexus, vexus-unity |
| `Assets/VexusViewer/World/RecordingReader.cs` | the recorded-match reader | vexus, vexus-unity |
| `Assets/WebGLTemplates/Vexus/index.html` | the WebGL build | vexus, vexus-unity |

## The rig tool's sources (2026-12-26, P11 todo 1.5.39)

kam: "copy NOTICE.md into the p11-app and fix the rig tool". `Football/Editor/AtlasMatchRigBuilder.cs` loads its
sources from `Assets/Football/Showcase/`, left out of the first import; these files, each with its `.meta` (the same
GUIDs), came from the earlier lab's Unity project, the VU short pass clip from its other copy (the web viewer
repo's `unity/FootballPrompt`). Their `.anim`, `.asset` and `.prefab` are in LFS (`.gitattributes`). The lab's
`NOTICE.md` is copied as is to `NOTICE.md`.

- `Assets/Football/Showcase/FullPlayerStudy/02  Bald head.asset`
- `Assets/Football/Showcase/FullPlayerStudy/03  Hair and fade.asset`
- `Assets/Football/Showcase/FullPlayerStudy/07  Boots.asset`
- `Assets/Football/Showcase/FullPlayerStudy/Boot lining • brushed black.001.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Boot trim • charcoal leather.001.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Boot • dark full-grain leather.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Brows • dark brown fibres.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Collar and binding • ecru.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Hair • clipped undercoat.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Hair • dark umber.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Hair • espresso.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Hair • reflected brown.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Hair • warm black.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Iris • radial hazel brown.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Laces • woven graphite.001.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Lacrimal tissue.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Lashes • espresso.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Lids • registered periorbital skin.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Lids • tear margin.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Mouth • vermilion and stubble.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Pinna • original ear.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Pupil • deep umber.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Reference surface • head.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Reference surface • jersey.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Sclera • warm ivory.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/Arm and leg skin.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/AthleteSkin.shader`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/Limb normals.png`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/Limb roughness.png`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/Limb tone.png`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/Nail plate • natural keratin.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Skin/Nail • free margin.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Stitch • dark waxed thread.001.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Stud tips.001.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Undercoat • Black.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Undercoat • Sienna.mat`
- `Assets/Football/Showcase/FullPlayerStudy/Undercoat • Umber.mat`
- `Assets/Football/Showcase/PlayerMotion/Deforming surfaces.asset`
- `Assets/Football/Showcase/PlayerMotion/Dribble.anim`
- `Assets/Football/Showcase/PlayerMotion/Footballer.controller`
- `Assets/Football/Showcase/PlayerMotion/Idle.anim`
- `Assets/Football/Showcase/PlayerMotion/Jog into space.anim`
- `Assets/Football/Showcase/PlayerMotion/Match ball.asset`
- `Assets/Football/Showcase/PlayerMotion/Match library/Close alternating touches.anim`
- `Assets/Football/Showcase/PlayerMotion/Match library/Defensive jockey.anim`
- `Assets/Football/Showcase/PlayerMotion/Panel 1.mat`
- `Assets/Football/Showcase/PlayerMotion/Panel 2.mat`
- `Assets/Football/Showcase/PlayerMotion/Panel 3.mat`
- `Assets/Football/Showcase/PlayerMotion/Panel 4.mat`
- `Assets/Football/Showcase/PlayerMotion/Panel 5.mat`
- `Assets/Football/Showcase/PlayerMotion/Pass.anim`
- `Assets/Football/Showcase/PlayerMotion/Receive on the turn.anim`
- `Assets/Football/Showcase/PlayerMotion/Rigged footballer.prefab`
- `Assets/Football/Showcase/PlayerMotion/Shoot.anim`
- `Assets/Football/Showcase/PlayerMotion/VU short pass - shoulders and arms.anim`
- `Assets/Football/Showcase/PlayerMotion/Walk.anim`

## The editor tools guide (2026-12-26, P11 ADR-0347)

The earlier lab's `PlayerStudio.md`, the guide to the imported editor tools, copied as is to `PlayerStudio.md`
(kam: "Copy it in (Recommended)").

## The pass clip's credits (2026-12-26)

The lab's `Full-body pass credits.txt` (the SkillCorner MIT notice, the VU CC BY 4.0 credit) beside the VU short
pass clip, with its `.meta`; NOTICE.md says the clip came in (kam: "Keep it, add the notice").
