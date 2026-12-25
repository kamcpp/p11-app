using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Batch smoke test of the actual touchline actors on the bundled Matchday replay.</summary>
[InitializeOnLoad]
public static class OfficialReview
{
    const string Key = "Football.OfficialReview";
    static readonly string[] Names = { "Referee", "Near assistant referee", "Far assistant referee" };
    static readonly string[] Roles = { "Centre", "Near", "Far" };

    static OfficialReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
                EditorApplication.update += Capture;
        };
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run the official review in batch mode.");
        EditorSceneManager.OpenScene("Assets/Football/Scenes/Matchday.unity");
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    static void Capture()
    {
        EditorApplication.update -= Capture;
        SessionState.EraseBool(Key);
        try
        {
            var director = UnityEngine.Object.FindAnyObjectByType<MatchDirector>();
            director.ManualPlayback = true;
            director.GetComponent<MatchFeed>().UseRecordedSample = true;
            var cast = director.GetComponent<TouchlineCast>();
            var actors = Names.Select(n => cast.transform.Find(n)).ToArray();
            var skins = actors.Select(t => t.GetComponent<SkinnedMeshRenderer>()).ToArray();
            FootballerAppearanceReview.VerifyMesh(skins,"Officials");
            if (cast.GetComponentsInChildren<Transform>().Count(t => t.name=="Assistant's flag") != 2)
                throw new InvalidDataException("Expected one flag per assistant.");
            var material = skins[0].sharedMaterial;
            if (ShaderUtil.ShaderHasError(material.shader))
                throw new InvalidDataException(string.Join(" / ",ShaderUtil.GetShaderMessages(material.shader).Select(m=>m.message)));
            var camera = director.MatchCamera;
            camera.enabled = false;
            string output = Directory.CreateDirectory("Builds/OfficialReview").FullName;
            for (int i=0; i<3; ++i)
            {
                var skin = skins[i];
                var props = new MaterialPropertyBlock();
                skin.GetPropertyBlock(props);
                if (skin.bones.Length != 17 || skin.sharedMaterial != material ||
                    props.GetTexture("_Head").name != Roles[i]+"Head" ||
                    props.GetTexture("_Body").name != Roles[i]+"Body" ||
                    skin.bones[16].parent != skin.bones[15])
                    throw new InvalidDataException("Invalid role or hand attachment for " + Names[i]);
                skin.forceMatrixRecalculationPerRender = true;
                Debug.Log($"{Names[i]}: {skin.sharedMesh.vertexCount} vertices, {skin.bones.Length} joints");
            }
            var baked = new Mesh();
            for (int frame=0; frame<=120; frame++)
            {
                director.ShowMoment(12f + frame / 30f, 1f/30);
                if (frame==120)
                    Shoot(camera,camera.transform.position,camera.transform.position+camera.transform.forward,
                        camera.fieldOfView,output,"Matchday",1600,900);
                if (frame%15 != 0) continue;
                for (int i=0; i<3; ++i)
                {
                    var skin = skins[i];
                    skin.BakeMesh(baked);
                    var size = baked.bounds.size;
                    if (!float.IsFinite(size.sqrMagnitude) || size.y<1.38f || size.y>2.3f || size.x>2.4f || size.z>2.4f)
                        throw new InvalidDataException("Deformed bounds outside standing range: " + Names[i]+" "+size);
                    if (frame!=30 && frame!=120) continue;
                    var actor = actors[i];
                    var aim = actor.position + Vector3.up*.92f;
                    var view = Quaternion.AngleAxis(frame==30 ? 23f : -12f,Vector3.up)*actor.forward;
                    Shoot(camera,aim+view*(frame==30 ? 3.9f : 3.45f)+Vector3.up*.16f,aim,38,output,Roles[i]+frame,640,960);
                    if (frame==120)
                    {
                        var head = skin.bones[3];
                        aim = head.TransformPoint(0,.106f,.017f);
                        Shoot(camera,aim+head.forward*1.1f,aim,21,output,Roles[i]+"Head",640,640);
                    }
                }
            }
            UnityEngine.Object.Destroy(baked);
            Debug.Log("Verified three match officials across 121 Matchday replay frames.");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    static void Shoot(Camera cam,Vector3 eye,Vector3 aim,float fov,string dir,string name,int w,int h)
    {
        var position = cam.transform.position;
        var rotation = cam.transform.rotation;
        var clip = cam.nearClipPlane;
        var aspect = cam.aspect;
        var field = cam.fieldOfView;
        var original = cam.targetTexture;
        cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
        cam.nearClipPlane=.04f;
        cam.fieldOfView=fov;
        cam.aspect=(float)w/h;
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var previous=RenderTexture.active;
        var image=new Texture2D(w,h,TextureFormat.RGB24,false);
        try
        {
            cam.targetTexture=target;
            cam.Render();
            RenderTexture.active=target;
            image.ReadPixels(new Rect(0,0,w,h),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(dir,name+".png"),image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active=previous;
            cam.targetTexture=original;
            cam.transform.SetPositionAndRotation(position,rotation);
            cam.nearClipPlane=clip;
            cam.aspect=aspect;
            cam.fieldOfView=field;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(image);
        }
    }
}
