using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class SquadGeneratorWindow : EditorWindow
{
    const string WorkingKey="FootballPrompt.SquadDraft.v1";
    SquadRecipe squad;
    PlayerStudio player;
    PreviewRenderUtility preview;
    GameObject actor;
    readonly FaceBlend[] blends=new FaceBlend[SquadRecipe.Count];
    readonly string[] rows=new string[SquadRecipe.Count];
    readonly string[] originals=new string[PlayerLibrary.Count+1];
    int source,selected=1, batchSize=100;
    float angle=12;
    int view;
    bool full=>view==0;
    bool dirty;
    Material clay;
    Vector2 scroll;

    [MenuItem("Football/Squad Generator")]
    static void Open()
    {
        var window=GetWindow<SquadGeneratorWindow>("Squad Generator");
        window.minSize=new Vector2(740,560);
        window.Show();
    }
    void OnEnable()
    {
        var json=SessionState.GetString(WorkingKey,"");
        player=CreateInstance<PlayerStudio>();
        originals[0]="Selected squad member";
        for(int i=1;i<originals.Length;i++) originals[i]=$"{i:D2}   {PlayerLibrary.Name(i)}";
        player.hideFlags=HideFlags.HideAndDontSave;
        Change(json.Length==0?new SquadRecipe(SquadRecipe.ExampleSeed):SquadRecipe.Parse(json));
        EditorApplication.playModeStateChanged+=Mode;
    }
    void OnDisable()
    {
        EditorApplication.playModeStateChanged-=Mode;
        Cleanup();
        if(player) DestroyImmediate(player);
    }
    void Cleanup()
    {
        PlayerStudioReview.Release(actor);
        preview?.Cleanup();
        preview=null;
        if(clay) DestroyImmediate(clay);
        dirty=true;
    }
    void Mode(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.ExitingEditMode) Cleanup();
        Repaint();
    }
    void Change(SquadRecipe next)
    {
        source=0;
        squad=next;
        var json=next.ToJson();
        SessionState.SetString(WorkingKey,json);
        if(SessionState.GetString(SquadRecipe.PreviewKey,"").Length>0)
            SessionState.SetString(SquadRecipe.PreviewKey,json);
        for(int i=1;i<=rows.Length;i++)
        {
            squad.Fill(player,i);
            blends[i-1]=player.identity.blend;
            rows[i-1]=$"{i:D2}     {SquadRecipe.Role(i),-10}      {player.heightCm} cm     {player.HairStyle}";
        }
        dirty=true;
    }
    void Draw(Rect rect)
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
            actor=new GameObject("Generated player preview");
            preview.AddSingleGO(actor);
            if(source>0) PlayerLibrary.Original(player,source,full);
            else squad.Fill(player,selected,full);
            if(view==2) PlayerLibraryReview.ClearGroom(player);
            player.Assemble(actor);
            if(view==2)
            {
                if(!clay) clay=new Material(Shader.Find("Standard"))
                    {color=new Color(.65f,.59f,.52f),hideFlags=HideFlags.HideAndDontSave};
                actor.GetComponent<SkinnedMeshRenderer>().sharedMaterial=clay;
            }
            FootballerAppearanceReview.RelaxStance(actor.transform);
            dirty=false;
        }
        PlayerStudioReview.Frame(preview.camera,player.heightCm*.01f,angle,full);
        preview.camera.fieldOfView*=Mathf.Max(1f,(full?.40f:.77f)*rect.height/rect.width);
        preview.BeginPreview(rect,GUIStyle.none);
        preview.Render();
        GUI.DrawTexture(rect,preview.EndPreview(),ScaleMode.StretchToFill,false);
    }
    // Stream fresh squads from consecutive seeds. Keep edited squads separate.
    internal static void WriteBatch(TextWriter output,int firstSeed,int count)
    {
        for(int i=0;i<count;i++)
            output.WriteLine(new SquadRecipe(unchecked(firstSeed+i)).ToJson());
    }
    void OnGUI()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("Return to Edit Mode to change the squad.",MessageType.Info);
            return;
        }
        using(new EditorGUILayout.HorizontalScope())
        {
            using(new EditorGUILayout.VerticalScope(GUILayout.Width(320)))
            {
                GUILayout.Space(8);
                EditorGUILayout.LabelField($"Atlas FC   /   22 players   /   v{squad.Generation}",EditorStyles.boldLabel);
                if(squad.Generation<SquadRecipe.Version && GUILayout.Button("Upgrade to balanced face selection (v5)"))
                {
                    squad.UpgradeAppearance();
                    Change(squad);
                }
                int seed=EditorGUILayout.DelayedIntField("Squad seed",squad.Seed);
                if(seed!=squad.Seed) Change(new SquadRecipe(seed));
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("New squad")) Change(new SquadRecipe(Guid.NewGuid().GetHashCode()));
                    using(new EditorGUI.DisabledScope(squad.Revision(selected)>=SquadRecipe.MaxRevision))
                    if(GUILayout.Button($"Reroll #{selected:D2}"))
                    {
                        squad.Reroll(selected);
                        Change(squad);
                    }
                }
                scroll=EditorGUILayout.BeginScrollView(scroll);
                int next=GUILayout.SelectionGrid(selected-1,rows,1,EditorStyles.miniButton)+1;
                if(next!=selected && next>0){selected=next; source=0; dirty=true;}
                EditorGUILayout.EndScrollView();
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("Save JSON"))
                    {
                        string path=EditorUtility.SaveFilePanel("Save squad","","Squad-"+squad.Seed,"json");
                        if(path.Length>0) File.WriteAllText(path,squad.ToJson());
                    }
                    if(GUILayout.Button("Load JSON"))
                    {
                        string path=EditorUtility.OpenFilePanel("Load squad","","json");
                        if(path.Length>0)
                        {
                            try { Change(SquadRecipe.Parse(File.ReadAllText(path))); }
                            catch(Exception e){ShowNotification(new GUIContent(e.Message));}
                        }
                    }
                }
                using(new EditorGUILayout.HorizontalScope())
                {
                    batchSize=Mathf.Clamp(EditorGUILayout.DelayedIntField("Fresh squads",batchSize),1,1000000);
                    if(GUILayout.Button("Export JSONL"))
                    {
                        string path=EditorUtility.SaveFilePanel("Export squads","","Squads-"+squad.Seed,"jsonl");
                        if(path.Length>0)
                        {
                            using var output=new StreamWriter(path);
                            WriteBatch(output,squad.Seed,batchSize);
                            ShowNotification(new GUIContent($"Saved {batchSize} squads"));
                        }
                    }
                }
                bool enabled=SessionState.GetString(SquadRecipe.PreviewKey,"").Length>0;
                if(EditorGUILayout.ToggleLeft("Use for Atlas in this editor session",enabled)!=enabled)
                    SessionState.SetString(SquadRecipe.PreviewKey,enabled?"":squad.ToJson());
                EditorGUILayout.HelpBox("Matches use 01–11. The second eleven is available for preview. Save JSON to keep this squad after closing Unity.",MessageType.None);
            }
            using(new EditorGUILayout.VerticalScope())
            {
                GUILayout.Space(8);
                int original=EditorGUILayout.Popup("Compare original",source,originals);
                if(original!=source){source=original;dirty=true;}
                if(source>0) EditorGUILayout.LabelField("Unblended   /   "+originals[source],EditorStyles.boldLabel);
                else EditorGUILayout.LabelField($"#{selected:D2}   {SquadRecipe.Role(selected)}   /   Revision {squad.Revision(selected)}",EditorStyles.boldLabel);
                if(source==0 && squad.Generation>=3)
                {
                    var mix=blends[selected-1];
                    EditorGUILayout.LabelField($"Skull  {mix.Describe(mix.skull)}     Eyes  {mix.Describe(mix.eyes)}",EditorStyles.miniLabel);
                    EditorGUILayout.LabelField($"Nose  {mix.Describe(mix.nose)}     Mouth and jaw  {mix.Describe(mix.mouth)}",EditorStyles.miniLabel);
                }
                int next=GUILayout.Toolbar(view,new[]{"Match model","Portrait","Clay head"});
                if(next!=view){view=next;dirty=true;}
                if(!full)
                {
                    using(new EditorGUILayout.HorizontalScope())
                    {
                        if(GUILayout.Button("Front")) angle=0;
                        if(GUILayout.Button("35°")) angle=35;
                        if(GUILayout.Button("Profile")) angle=90;
                        if(GUILayout.Button("Rear")) angle=180;
                    }
                }
                var rect=GUILayoutUtility.GetRect(1,1,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
                angle=EditorGUILayout.Slider("View angle",angle,-180,180);
                if(Event.current.type==EventType.Repaint && rect.width>1 && rect.height>1) Draw(rect);
            }
        }
    }
}
