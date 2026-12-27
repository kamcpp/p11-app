using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Registered studio views of the production roster for per-player likeness review.</summary>
public static class FootballerAppearanceReview
{
    const BindingFlags InternalStatic = BindingFlags.NonPublic | BindingFlags.Static;
    const BindingFlags InternalInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly Color Background = new(.43f, .45f, .47f);
    const string ReplayFlag = "FootballerAppearanceReview.Replay";
    static readonly (string name, float yaw)[] Views = {
        ("front", 0f), ("quarter", 35f), ("profile", 90f), ("rear", 180f)
    };

    [Serializable] sealed class Entry
    {
        public string club, name;
        public int number;
        public float heightCm;
    }

    [Serializable] sealed class Roster { public Entry[] players; }

    [Serializable] sealed class Shot
    {
        public string id, actor, kind;
        public float seconds;
    }

    [Serializable] sealed class ReplayPlan { public Shot[] shots; }
    static IEnumerator replay;

    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 == args.Length)
            throw new ArgumentException($"Pass {name} followed by its value.");
        return args[index + 1];
    }

    public static void Capture()
    {
        string output = Path.GetFullPath(Argument("-footballAppearanceOutput"));
        Directory.CreateDirectory(output);
        var asset = Resources.Load<TextAsset>("SquadProfiles");
        var roster = JsonUtility.FromJson<Roster>(asset.text).players;
        if (roster.Length != 21 ||
            roster.Select(p => (p.club, p.number)).Distinct().Count() != roster.Length)
            throw new InvalidDataException("The two starting elevens require 21 profiles and the Number 8 prefab.");

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Appearance review camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Background;
        camera.nearClipPlane = .05f;
        camera.farClipPlane = 9f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.49f, .51f, .54f);
        RenderSettings.ambientEquatorColor = new Color(.36f, .37f, .39f);
        RenderSettings.ambientGroundColor = new Color(.33f, .31f, .29f);
        QualitySettings.pixelLightCount = 4;
        Light("Front key", new Vector3(-.31f, -.54f, -.79f), 1.02f);
        Light("Profile fill", new Vector3(.76f, -.24f, -.40f), .43f);
        Light("Rear fill", new Vector3(.45f, -.62f, .63f), .57f);
        var clay = new Material(Shader.Find("Standard")) { color = new Color(.67f, .62f, .55f) };
        clay.SetFloat("_Glossiness", .22f);
        using (var textures = new StreamWriter(Path.Combine(output, "textures.csv")))
        {
            textures.WriteLine("texture,width,height,format,bytes");
            foreach (string name in new[] { "SquadPortraitUV", "SquadLimbDetails" })
            {
                var texture = Resources.Load<Texture2D>(name);
                if (texture)
                    textures.WriteLine($"{name},{texture.width},{texture.height},{texture.format}," +
                        UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture));
            }
        }

        var profileType = typeof(FootballerVisual).Assembly.GetType("SquadProfiles", true);
        var find = profileType.GetMethod("Find", InternalStatic);
        var initialize = typeof(FootballerVisual).GetMethods(InternalInstance)
            .Single(m => m.Name == "Initialize" && m.GetParameters().Length == 6);
        using var inventory = new StreamWriter(Path.Combine(output, "roster.csv"));
        inventory.WriteLine("team,number,name,heightCm,vertices,geometry,blink");
        foreach (var entry in roster)
        {
            bool atlas = entry.club == "Atlas FC";
            int index = (atlas ? 0 : 11) + entry.number - 1;
            var actor = new GameObject(entry.name);
            var visual = actor.AddComponent<FootballerVisual>();
            var profile = find.Invoke(null, new object[] { entry.club, entry.number });
            initialize.Invoke(visual, new object[] { index, atlas, entry.number == 1, entry.number, false, profile });
            RelaxStance(actor.transform);
            var renderers = actor.GetComponentsInChildren<SkinnedMeshRenderer>();
            try
            {
                var skin = actor.GetComponent<SkinnedMeshRenderer>();
                int blink = skin.sharedMesh.GetBlendShapeIndex("Eyelid closure");
                VerifyMesh(renderers, entry.name);
                if (blink < 0) throw new InvalidDataException($"Missing eyelid closure on {entry.name}.");
                inventory.WriteLine(FormattableString.Invariant(
                    $"{entry.club},{entry.number},{entry.name},{entry.heightCm},{renderers.Sum(r => r.sharedMesh.vertexCount)},{string.Join("|", renderers.Select(r => Hash128.Compute(r.sharedMesh.vertices)))},{blink}"));
                string dir = Path.Combine(output, $"{(atlas ? "atlas" : "nova")}-{entry.number:D2}");
                CapturePlayer(camera, dir, entry.heightCm * .01f, renderers, clay, skin, blink,
                    atlas && entry.number == 1 ? -45f : 45f);
            }
            finally
            {
                var meshes = renderers.Select(r => r.sharedMesh).Distinct().ToArray();
                UnityEngine.Object.DestroyImmediate(actor);
                foreach (var mesh in meshes)
                    if (mesh && !AssetDatabase.Contains(mesh)) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        var prefab = Resources.Load<GameObject>("Atlas/Number 8");
        var numberEight = UnityEngine.Object.Instantiate(prefab);
        numberEight.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        var hero = numberEight.GetComponent<AtlasMatchPlayer>().body;
        VerifyMesh(new[] { hero }, "Atlas Number 8");
        float heroHeight = hero.sharedMesh.bounds.max.y - hero.sharedMesh.bounds.min.y;
        inventory.WriteLine(FormattableString.Invariant(
            $"Atlas FC,8,Number 8,{heroHeight * 100f:F2},{hero.sharedMesh.vertexCount},{Hash128.Compute(hero.sharedMesh.vertices)},authored"));
        CapturePlayer(camera, Path.Combine(output, "atlas-08"), heroHeight, new[] { hero }, clay, null, -1, 45f);
        Debug.Log("Registered studio review captured all 22 production players.");
    }

    [InitializeOnLoadMethod]
    static void ResumeReplayCapture()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(ReplayFlag, false)) return;
            SessionState.EraseBool(ReplayFlag);
            replay = CaptureReplayFrames();
            EditorApplication.update += AdvanceReplay;
        };
    }

    public static void Replay()
    {
        Argument("-footballAppearanceOutput");
        Argument("-footballAppearanceShots");
        EditorSceneManager.OpenScene("Assets/Football/Scenes/Matchday.unity");
        SessionState.SetBool(ReplayFlag, true);
        EditorApplication.isPlaying = true;
    }

    static void AdvanceReplay()
    {
        try
        {
            if (replay.MoveNext()) return;
            EditorApplication.update -= AdvanceReplay;
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.update -= AdvanceReplay;
            EditorApplication.Exit(1);
        }
    }

    static IEnumerator CaptureReplayFrames()
    {
        string output = Path.GetFullPath(Argument("-footballAppearanceOutput"));
        var shots = JsonUtility.FromJson<ReplayPlan>(File.ReadAllText(Argument("-footballAppearanceShots"))).shots;
        if (shots.Length != 22 || shots.Select(s => s.actor).Distinct().Count() != 22)
            throw new InvalidDataException("The replay plan must identify a check for every match actor.");
        Directory.CreateDirectory(output);
        var director = UnityEngine.Object.FindAnyObjectByType<MatchDirector>();
        director.ManualPlayback = true;
        var camera = director.MatchCamera;
        const float dt = 1f / 30f;
        director.ShowMoment(0f, dt);
        using var lineup = new StreamWriter(Path.Combine(output, "lineup.csv"));
        using var poses = new StreamWriter(Path.Combine(output, "poses.csv"));
        lineup.WriteLine("actor,renderers,vertices,bones,geometry");
        poses.WriteLine("id,seconds,window,span,hingeMotion");
        foreach (var shot in shots)
        {
            var actor = director.transform.Find(shot.actor);
            if (!actor) throw new InvalidDataException($"Replay did not instantiate {shot.actor}.");
            var renderers = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();
            VerifyMesh(renderers, shot.actor);
            lineup.WriteLine(FormattableString.Invariant(
                $"{shot.actor},{renderers.Length},{renderers.Sum(r => r.sharedMesh.vertexCount)},{renderers.SelectMany(r => r.bones).Distinct().Count()},{string.Join("|", renderers.Select(r => Hash128.Compute(r.sharedMesh.vertices)))}"));
            string directory = Path.Combine(output, shot.id);
            Directory.CreateDirectory(directory);
            float start = Mathf.Max(0f, shot.seconds - 1f);
            var left = actor.Find("Pelvis/L hip/L knee");
            var right = actor.Find("Pelvis/R hip/R knee");
            for (int i = 0; i < 25; i++) director.ShowMoment(start + i * dt, dt);
            var from = actor.position;
            var leftStart = left.localRotation;
            var rightStart = right.localRotation;
            float hinge = 0f;
            for (int i = 25; i <= 38; i++)
            {
                director.ShowMoment(start + i * dt, dt);
                hinge = Mathf.Max(hinge, Quaternion.Angle(left.localRotation, leftStart),
                    Quaternion.Angle(right.localRotation, rightStart));
                if (i < 26 || (i - 26) % 4 != 0) continue;
                // Allow Unity to upload the new skinning buffer before reading
                // the same pose from a leading and a trailing camera.
                EditorApplication.QueuePlayerLoopUpdate();
                yield return null;
                foreach (int yaw in new[] { 65, 138 })
                {
                    var focus = actor.position + Vector3.up * .94f;
                    var away = Quaternion.Euler(0f, yaw, 0f) * actor.forward;
                    var eye = focus + away * 3.83f + Vector3.up * .42f;
                    camera.orthographic = false;
                    camera.fieldOfView = 35f;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
                    camera.GetComponent<PresentationLens>().Focus((focus - eye).magnitude, true, false);
                    Save(camera, 800, 900, directory, $"replay-{i-26:D2}-{yaw}");
                }
            }
            float span = (actor.position - from).magnitude;
            if (shot.kind == "stride" && (span < .30f || hinge < 9f))
                throw new InvalidDataException($"The planned replay window did not exercise {shot.actor}.");
            poses.WriteLine(FormattableString.Invariant($"{shot.id},{shot.seconds:F3},{shot.kind},{span:F3},{hinge:F2}"));
        }
        Debug.Log("Registered replay review captured all 22 players in the production fixture.");
    }

    internal static void VerifyMesh(IEnumerable<SkinnedMeshRenderer> renderers, string player)
    {
        foreach (var renderer in renderers)
        {
            var mesh = renderer.sharedMesh;
            if (!renderer.enabled || !mesh || renderer.bones.Length != mesh.bindposes.Length ||
                mesh.vertices.Any(v => !float.IsFinite(v.x + v.y + v.z)) ||
                mesh.normals.Length != mesh.vertexCount || renderer.bones.Any(bone => !bone) ||
                renderer.sharedMaterials.Length != mesh.subMeshCount || renderer.sharedMaterials.Any(material => !material))
                throw new InvalidDataException($"Invalid production skin or garment on {player}.");
            var weights = mesh.boneWeights;
            if (weights.Length != mesh.vertexCount || weights.Any(w =>
                    !float.IsFinite(w.weight0 + w.weight1 + w.weight2 + w.weight3) ||
                    Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f) > .01f))
                throw new InvalidDataException($"Invalid skinned vertex weights on {player}.");
        }
    }

    internal static void RelaxStance(Transform actor)
    {
        foreach (var (side, sign) in new[] { ("L", -1f), ("R", 1f) })
        {
            var arm = actor.Find($"Pelvis/Spine/{side} shoulder");
            var leg = actor.Find($"Pelvis/{side} hip");
            arm.localRotation = Quaternion.Euler(0f, 0f, sign * 5f);
            arm.Find($"{side} elbow").localRotation = Quaternion.Euler(-1.1f, 0f, sign * -1.8f);
            leg.localRotation = Quaternion.Euler(0f, 0f, sign * 3f);
            leg.Find($"{side} knee/{side} ankle").localRotation = Quaternion.Euler(0f, 0f, sign * -3f);
        }
    }

    internal static void CapturePlayer(Camera camera, string output, float height, SkinnedMeshRenderer[] renderers,
        Material clay, SkinnedMeshRenderer skin, int blink, float sheetYaw)
    {
        Directory.CreateDirectory(output);
        var materials = renderers.Select(r => r.sharedMaterials).ToArray();
        var body = new Vector3(0f, height * .486f, 0f);
        var head = new Vector3(0f, height - .185f, .021f);
        var knee = new Vector3(0f, height * .351f, .014f);
        var boots = new Vector3(0f, .137f, .042f);
        var hands = new Vector3(0f, height * .453f, .028f);
        for (int pass = 0; pass < 2; pass++)
        {
            string finish = pass == 0 ? "surface" : "clay";
            if (pass == 1)
                for (int i = 0; i < renderers.Length; i++)
                    renderers[i].sharedMaterials = Enumerable.Repeat(clay, materials[i].Length).ToArray();
            foreach (var (name, yaw) in Views)
            {
                View(camera, body, yaw, height * .557f, 390, 844, output, $"body-{name}-{finish}");
                View(camera, head, yaw, .232f, 624, 760, output, $"head-{name}-{finish}");
                if (name != "quarter")
                    View(camera, knee, yaw, .254f, 682, 778, output, $"knee-{name}-{finish}");
            }
            View(camera, head, 140f, .232f, 624, 760, output, $"head-rear-quarter-{finish}");
            if (pass == 0)
            {
                View(camera, head, sheetYaw, .232f, 624, 760, output, "head-sheet-oblique-surface");
                View(camera, boots, 67f, .160f, 640, 460, output, "boots");
                View(camera, hands, 32f, .240f, 850, 570, output, "hands-and-waist");
            }
            else if (skin)
                CaptureBald(camera, output, head, skin, clay);
        }
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].sharedMaterials = materials[i];

        if (!skin) return;
        // Measure the two required states directly on the production rig.
        var open = new Mesh { indexFormat = skin.sharedMesh.indexFormat };
        var closed = new Mesh { indexFormat = skin.sharedMesh.indexFormat };
        skin.BakeMesh(open);
        skin.SetBlendShapeWeight(blink, 100f);
        skin.BakeMesh(closed);
        skin.SetBlendShapeWeight(blink, 0f);
        var a = open.vertices;
        var b = closed.vertices;
        int changed = 0;
        float largest = 0f;
        for (int i = 0; i < a.Length; i++)
        {
            float delta = Vector3.Distance(a[i], b[i]);
            if (delta > .00005f) changed++;
            largest = Mathf.Max(largest, delta);
        }
        File.WriteAllText(Path.Combine(output, "blink.txt"),
            string.Format(CultureInfo.InvariantCulture, "{0} moving vertices, {1:F6} m maximum movement", changed, largest));
        UnityEngine.Object.DestroyImmediate(open);
        UnityEngine.Object.DestroyImmediate(closed);
        if (changed == 0 || largest < .0005f || !float.IsFinite(largest))
            throw new InvalidDataException($"The eyelid closure on {skin.name} did not deform.");
    }

    static void CaptureBald(Camera camera, string output, Vector3 head, SkinnedMeshRenderer skin, Material clay)
    {
        var baked = new Mesh { indexFormat = skin.sharedMesh.indexFormat };
        skin.BakeMesh(baked);
        var channels = new List<Vector4>();
        skin.sharedMesh.GetUVs(0, channels);
        // AthleteMesh.Surface values for Hair, PortraitHair and SculptedHair.
        bool IsHair(int index) => channels[index].w == 4f || channels[index].w == 10f || channels[index].w == 13f;
        var original = baked.triangles;
        var bald = new List<int>(original.Length);
        for (int i = 0; i < original.Length; i += 3)
        {
            if (IsHair(original[i]) || IsHair(original[i + 1]) || IsHair(original[i + 2])) continue;
            bald.Add(original[i]);
            bald.Add(original[i + 1]);
            bald.Add(original[i + 2]);
        }
        baked.SetTriangles(bald, 0);
        var profile = new GameObject("Bald geometry with eyes");
        profile.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
        profile.AddComponent<MeshFilter>().sharedMesh = baked;
        profile.AddComponent<MeshRenderer>().sharedMaterial = clay;
        skin.enabled = false;
        foreach (var (name, yaw) in Views)
            View(camera, head, yaw, .232f, 624, 760, output, $"head-{name}-bald");
        skin.enabled = true;
        UnityEngine.Object.DestroyImmediate(profile);
        UnityEngine.Object.DestroyImmediate(baked);
    }

    static void View(Camera camera, Vector3 center, float yaw, float extent, int width, int height, string dir, string name)
    {
        Vector3 outward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        camera.transform.SetPositionAndRotation(center + outward * 4f, Quaternion.LookRotation(-outward));
        camera.orthographicSize = extent;
        Save(camera, width, height, dir, name);
    }

    internal static void Save(Camera camera, int width, int height, string dir, string name)
    {
        camera.aspect = (float)width / height;
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        target.Create();
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
        pixels.Apply(false);
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), pixels.EncodeToPNG());
        camera.targetTexture = null;
        RenderTexture.active = previous;
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
        UnityEngine.Object.DestroyImmediate(pixels);
    }

    internal static void Light(string name, Vector3 direction, float intensity)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.type = LightType.Directional;
        light.renderMode = LightRenderMode.ForcePixel;
        light.transform.rotation = Quaternion.LookRotation(direction);
        light.intensity = intensity;
        light.shadows = LightShadows.None;
    }
}
