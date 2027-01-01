using System;
using UnityEngine;

// One-based permanent source IDs. The row order in Library.json and the
// portrait quadrants are part of the v4 appearance format.
public static class PlayerLibrary
{
    public const int Count=44;
    [Serializable] internal sealed class Model
    {
        public string name,style,beard;
        public Vector4 orbitFit,noseFit,jawFit;
        public Vector4[] rings;
        public Vector4 socket,lid,nose,mouth,cheek,detail,profile,groom,relief,mark,center,span,tone,hair,iris;
    }
    [Serializable] sealed class Catalog { public Model[] players; }
    static Model[] library;
    static readonly Texture2D[] plates=new Texture2D[Count/4];

    internal static void ReleasePortraits() => Array.Clear(plates, 0, plates.Length);

    internal static Model Get(int id)
    {
        if(id<1 || id>Count) throw new ArgumentOutOfRangeException(nameof(id));
        if(library==null)
        {
            var json=Resources.Load<TextAsset>("FootballFaces/Library");
            var list=JsonUtility.FromJson<Catalog>(json.text).players;
            if(list.Length!=Count || Array.Exists(list,p=>p.rings.Length!=24))
                throw new InvalidOperationException("Incomplete player library.");
            library=list;
        }
        return library[id-1];
    }
    public static string Name(int id)=>Get(id).name;
    public static void Original(PlayerStudio player,int id,bool spectator=false)
    {
        var face=Get(id);
        new SquadRecipe(41387+(id-1)/22).Fill(player,(id-1)%22+1,spectator);
        var blend=FaceBlend.Uniform(new Vector4(1,0,0,0));
        blend.sources=new Vector3Int(id,id,id);
        player.identity.blend=blend;
        player.faceWidth=player.jawWidth=player.identity.chinWidth=0;
        player.eyeSpacing=player.noseWidth=player.noseDepth=player.mouthWidth=0;
        player.chinDepth=player.cheekbones=player.brow=0;
        player.ears=0;
        player.restingLids=.055f;
        player.warmth=player.identity.freckles=0;
        player.identity.arch=0;
        player.identity.beard=Enum.Parse<SquadIdentity.Beard>(face.beard);
        player.stubble=player.identity.beard==SquadIdentity.Beard.Clean?0:
            player.identity.beard==SquadIdentity.Beard.Shadow?.45f:.93f;
        player.identity.style=Enum.Parse<SquadIdentity.Style>(face.style);
        player.haircut=player.identity.style==SquadIdentity.Style.Shaved?PlayerStudio.Cut.Shaved:
            player.identity.style<=SquadIdentity.Style.Crop?PlayerStudio.Cut.Crop:PlayerStudio.Cut.Coils;
        player.identity.tone=Balance(face.tone);
        player.curlVolume=face.groom.x;
        player.identity.hairline=face.groom.y;
        player.identity.part=face.groom.z;
        player.boots=new Color32(234,232,224,255);
        player.accent=new Color32(231,82,19,255);
        player.hair=ColorOf(face.hair);
        player.iris=ColorOf(face.iris);
    }
    internal static Vector3 Balance(Vector4 tone)=>new Vector3(tone.x/.705f,tone.y/.493f,tone.z/.385f);
    internal static Color ColorOf(Vector4 rgb)=>new Color(rgb.x,rgb.y,rgb.z);
    internal static void Bind(MaterialPropertyBlock block,FaceBlend blend)
    {
        block.SetVector("_SourceIds",new Vector4(blend.sources.x,blend.sources.y,blend.sources.z,0));
        if(blend.sources.x==0) return;
        Vector4 eye=default;
        for(int i=0;i<3;i++)
        {
            int id=blend.sources[i], index=(id-1)/4;
            if(!plates[index]) plates[index]=Resources.Load<Texture2D>($"FootballFaces/Plate{index+1:D2}");
            if(!plates[index]) throw new InvalidOperationException("Missing head reference "+id);
            var data=Get(id);
            eye+=data.socket*blend.eyes[i];
            block.SetTexture("_Portrait"+i,plates[index]);
            block.SetVector("_Mark"+i,data.mark);
            block.SetVector("_Center"+i,data.center);
            block.SetVector("_Span"+i,data.span);
            block.SetVector("_Relief"+i,data.relief);
            block.SetVector("_Tone"+i,data.tone);
        }
        block.SetVector("_SocketFit",eye);
    }
}
