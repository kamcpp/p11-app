using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.Timeline;
using UnityEngine.Playables;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MidfieldReferenceExport
{
    internal const string ScenePath = "Assets/Football/Scenes/Midfield Reference.unity";
    internal const string StagingPath = "Assets/Football/Scenes/Midfield Staging.unity";
    const string ExportMenu = "Football/Export midfield reference MP4";

    [MenuItem("Football/Open midfield reference")]
    static void Open()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(ScenePath);
    }

    [MenuItem("Football/Open midfield staging")]
    static void OpenStaging()
    {
        if (EditorApplication.isPlaying) return;
        if (EditorSceneManager.GetActiveScene().path != StagingPath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(StagingPath);
        }
        var director = Object.FindAnyObjectByType<PlayableDirector>();
        Selection.activeGameObject = director.gameObject;
        var window = TimelineEditor.GetOrCreateWindow();
        window.SetTimeline(director);
        window.locked = true;
        if (!window.docked && window.position.width < 700 && SceneView.lastActiveSceneView)
        {
            var sceneView = SceneView.lastActiveSceneView.position;
            window.position = new Rect(sceneView.xMin, sceneView.yMax - 30,
                Mathf.Max(700, sceneView.width), 200);
        }
        window.Focus();
    }

    [MenuItem(ExportMenu, true)]
    static bool CanExport()
    {
        if (EditorSceneManager.GetActiveScene().path == StagingPath)
            return Object.FindAnyObjectByType<PlayableDirector>() != null;
        return EditorApplication.isPlaying && Object.FindAnyObjectByType<MidfieldReference>() != null;
    }

    [MenuItem(ExportMenu)]
    static void Export()
    {
        var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../artifacts"));
        bool staged = EditorSceneManager.GetActiveScene().path == StagingPath;
        var name = staged ? "Midfield Staging" : "Midfield Reference";
        var path = EditorUtility.SaveFilePanel("Export midfield reference", folder, name, "mp4");
        if (string.IsNullOrEmpty(path)) return;
        var director = staged ? Object.FindAnyObjectByType<PlayableDirector>() : null;
        var shot = staged ? null : Object.FindAnyObjectByType<MidfieldReference>();
        var camera = staged ? director.GetComponentInChildren<Camera>() : shot.ShotCamera;
        double previousTime = staged ? director.time : 0;
        bool hadGraph = staged && director.playableGraph.IsValid();
        var originalPosition = camera.transform.localPosition;
        var originalRotation = camera.transform.localRotation;
        const int width = 1280, height = 720, fps = 24;
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Default, Mathf.Max(1, QualitySettings.antiAliasing));
        var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
        // All timeline samples are rendered within one editor update. Refresh the
        // skinning matrices for each camera render just as the match reel does.
        var refreshSkins = Object.FindObjectsByType<SkinnedMeshRenderer>()
            .Where(skin => skin.gameObject.scene == camera.gameObject.scene &&
                !skin.forceMatrixRecalculationPerRender).ToArray();
        try
        {
            foreach (var skin in refreshSkins) skin.forceMatrixRecalculationPerRender = true;
            var track = new VideoTrackAttributes {
                width = width, height = height, frameRate = new MediaRational(fps)
            };
            using var encoder = new MediaEncoder(path, track);
            camera.targetTexture = target;
            camera.aspect = (float)width / height;
            int frames = Mathf.RoundToInt((staged ? (float)director.duration : shot.Duration) * fps);
            for (int i = 0; i < frames; i++)
            {
                if (staged)
                {
                    director.time = (double)i / fps;
                    director.Evaluate();
                }
                else shot.Seek((float)i / fps, 1f / fps);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                pixels.Apply(false, false);
                if (!encoder.AddFrame(pixels))
                    throw new IOException("Unable to encode reference frame " + i);
            }
        }
        finally
        {
            foreach (var skin in refreshSkins) skin.forceMatrixRecalculationPerRender = false;
            if (staged)
            {
                director.time = previousTime;
                if (hadGraph) director.Evaluate();
                else
                {
                    director.Stop();
                    director.time = previousTime;
                    camera.transform.SetLocalPositionAndRotation(originalPosition, originalRotation);
                }
            }
            camera.targetTexture = previousTarget;
            camera.ResetAspect();
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(pixels);
        }
        Debug.Log("Exported midfield reference to " + path);
    }
}
