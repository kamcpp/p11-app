using UnityEditor;
using UnityEngine;


/// <summary>Isolated preview scene. Rebuild only when the appearance changes.</summary>
public sealed class PlayerStudioWindow : EditorWindow
{
    PreviewRenderUtility preview;
    GameObject actor;
    PlayerStudio settings;
    SerializedObject data;
    Vector2 scroll;
    float yaw=16;
    bool full,dirty;
    int group,identity;
    static readonly string[] Groups={"Face","Skin and hair","Build","Kit"};
    static readonly string[] Starts={"faceWidth","complexion","heightCm","sleeves"};

    [MenuItem("Football/Player Studio")]
    public static void Open()
    {
        var window=GetWindow<PlayerStudioWindow>("Player Studio");
        window.minSize=new Vector2(740,550);
        window.Show();
    }

    void OnEnable()
    {
        dirty=true;
        Undo.undoRedoPerformed+=Refresh;
        EditorApplication.playModeStateChanged+=Mode;
    }

    void OnDisable()
    {
        Undo.undoRedoPerformed-=Refresh;
        EditorApplication.playModeStateChanged-=Mode;
        Cleanup();
    }

    void Refresh() { dirty=true; Repaint(); }

    void Mode(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.ExitingEditMode) Cleanup();
        Refresh();
    }

    void Cleanup()
    {
        PlayerStudioReview.Release(actor);
        preview?.Cleanup();
        preview=null;
        data?.Dispose();
        data=null;
    }

    void OnGUI()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("Return to Edit Mode to customize Atlas 3.",MessageType.Info);
            return;
        }
        if(data==null || !settings)
        {
            settings=PlayerStudioReview.Settings(identity==1);
            data=new SerializedObject(settings);
            dirty=true;
        }
        using(new EditorGUILayout.HorizontalScope())
        {
            using(new EditorGUILayout.VerticalScope(GUILayout.Width(360)))
            {
                GUILayout.Space(10);
                int selected=EditorGUILayout.Popup("Atlas FC  /  03",identity,new[]{"Ivo Serrano","Malick Doruva"});
                if(selected!=identity)
                {
                    identity=selected;
                    data.Dispose();
                    settings=PlayerStudioReview.Settings(identity==1);
                    data=new SerializedObject(settings);
                    dirty=true;
                }
                data.Update();
                EditorGUILayout.PropertyField(data.FindProperty("useInMatches"));
                GUILayout.Space(8);
                int next=GUILayout.Toolbar(group,Groups);
                if(next!=group) { group=next; scroll=Vector2.zero; }
                scroll=EditorGUILayout.BeginScrollView(scroll);
                var field=data.FindProperty(Starts[group]);
                do
                {
                    if(group+1<Starts.Length && field.name==Starts[group+1]) break;
                    EditorGUILayout.PropertyField(field,true);
                } while(field.NextVisible(false));
                EditorGUILayout.EndScrollView();
                if(data.ApplyModifiedProperties())
                {
                    if(settings.useInMatches)
                    {
                        var other=PlayerStudioReview.Settings(identity==0);
                        if(other.useInMatches)
                        {
                            Undo.RecordObject(other,"Switch Atlas player");
                            other.useInMatches=false;
                            EditorUtility.SetDirty(other);
                            AssetDatabase.SaveAssetIfDirty(other);
                        }
                    }
                    dirty=true;
                }
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("Restore defaults"))
                    {
                        Undo.RecordObject(settings,"Reset footballer");
                        var original=CreateInstance<PlayerStudio>();
                        if(settings.serrano) PlayerStudioReview.SetSerranoDefaults(original);
                        original.useInMatches=settings.useInMatches;
                        EditorUtility.CopySerializedManagedFieldsOnly(original,settings);
                        DestroyImmediate(original);
                        EditorUtility.SetDirty(settings);
                        dirty=true;
                    }
                    if(GUILayout.Button("Save player")) AssetDatabase.SaveAssetIfDirty(settings);
                }
                EditorGUILayout.HelpBox("Use in Matches applies to Atlas 3 when a new 11v11 match loads. Changes support Undo.",MessageType.None);
            }
            using(new EditorGUILayout.VerticalScope())
            {
                full=GUILayout.Toolbar(full?1:0,new[]{"Portrait","Full player"})==1;
                Rect rect=GUILayoutUtility.GetRect(1,1,GUILayout.ExpandHeight(true),GUILayout.ExpandWidth(true));
                yaw=EditorGUILayout.Slider("View angle",yaw,-180,180);
                if(Event.current.type==EventType.Repaint && rect.width>1 && rect.height>1)
                    DrawPlayer(rect);
            }
        }
    }

    void Prepare()
    {
        if(preview==null)
        {
            preview=new PreviewRenderUtility();
            preview.ambientColor=new Color(.27f,.27f,.28f);
            preview.lights[0].transform.rotation=Quaternion.LookRotation(new Vector3(-.52f,-.52f,-.76f));
            preview.lights[0].intensity=1.12f;
            preview.lights[1].transform.rotation=Quaternion.LookRotation(new Vector3(.69f,-.17f,-.58f));
            preview.lights[1].intensity=.37f;
        }
        if(dirty || !actor)
        {
            PlayerStudioReview.Release(actor);
            actor=new GameObject("Atlas 03 preview");
            preview.AddSingleGO(actor);
            settings.Assemble(actor);
            FootballerAppearanceReview.RelaxStance(actor.transform);
            dirty=false;
        }
    }

    void Render(Rect rect)
    {
        PlayerStudioReview.Frame(preview.camera,settings.heightCm*.01f,yaw,full);
        preview.camera.fieldOfView*=Mathf.Max(1f,(full?.40f:.77f)*rect.height/rect.width);
        preview.Render();
    }

    void DrawPlayer(Rect rect)
    {
        Prepare();
        preview.BeginPreview(rect,GUIStyle.none);
        Render(rect);
        GUI.DrawTexture(rect,preview.EndPreview(),ScaleMode.StretchToFill,false);
    }

    internal static void VerifyPreview(PlayerStudio source,string output)
    {
        var window=CreateInstance<PlayerStudioWindow>();
        var copy=Instantiate(source);
        try
        {
            window.settings=copy;
            var rect=new Rect(0,0,500,600);
            foreach(var cut in new[]{PlayerStudio.Cut.Coils,PlayerStudio.Cut.Shaved})
            {
                copy.haircut=cut;
                window.dirty=true;
                window.Prepare();
                window.preview.BeginStaticPreview(rect);
                window.Render(rect);
                var texture=window.preview.EndStaticPreview();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,cut+".png"),texture.EncodeToPNG());
                DestroyImmediate(texture);
            }
        }
        finally
        {
            DestroyImmediate(window);
            DestroyImmediate(copy);
        }
    }
}
