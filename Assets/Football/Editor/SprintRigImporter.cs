using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

// Build the animation-only rig from the same prefab as the visible Atlas player.
// Keep its bone order, contact points and clip without pulling the skin into every match.
[ScriptedImporter(1, "p11sprint")]
public sealed class SprintRigImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext context)
    {
        var path = AssetDatabase.GUIDToAssetPath(System.IO.File.ReadAllText(context.assetPath).Trim());
        context.DependsOnArtifact(path);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var rig = Instantiate(source);
        rig.name = "Sprint";
        var player = rig.GetComponent<AtlasMatchPlayer>();
        player.body.sharedMesh = null;
        player.body.sharedMaterials = System.Array.Empty<Material>();
        player.body.enabled = false;
        player.jog = player.receive = player.carry = player.pass = player.jockey = null;
        player.bootRim = player.leftSurface = player.rightSurface = null;
        context.AddObjectToAsset("rig", rig);
        context.SetMainObject(rig);
    }
}
