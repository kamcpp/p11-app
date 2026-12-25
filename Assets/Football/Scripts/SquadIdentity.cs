using UnityEngine;

// Transient parameters for the generated geometry and shared material.
[System.Serializable]
public struct SquadIdentity
{
    public enum Style { Shaved, Buzz, Crop, Curls, RoundCoils, Quiff, SidePart, Crest, TopKnot, Twists, Waves }
    public enum Beard { Clean, Shadow, Moustache, Goatee, ShortBoxed }
    public bool active;
    public Style style;
    public Beard beard;
    public int shape;
    public FaceBlend blend;
    public float length, chinWidth, fullness, forehead, arch, tilt, noseLength, bridge, part, hairline;
    public Vector3 tone;
    public float freckles;
}

public sealed partial class SquadRecipe
{
    // One anchor per facial outline. Blend the anchors with independent
    // measurements so the same outline never fixes the features or colouring.
    // Width, lower face length, jaw flare, chin width.
    static readonly Vector4[] outlines={
        new(-.86f,.95f,-.41f,-.57f), new(.84f,-.64f,.95f,.89f),
        new(.9f,-.84f,-.47f,-.44f), new(-.42f,.38f,.94f,.85f),
        new(.47f,.21f,-.94f,-.95f), new(-.93f,-.45f,.13f,.23f),
        new(.39f,.94f,.56f,.37f), new(.83f,.05f,.19f,-.67f),
        new(.08f,-.3f,-.32f,.92f), new(-.14f,.6f,-.87f,.1f),
        new(.34f,-.89f,.52f,-.15f)
    };
    // Midtone targets in the same gamma space as the bind-space textures.
    static readonly Color32[] tones={
        new(91,56,43,255), new(109,68,51,255), new(127,81,60,255),
        new(145,91,67,255), new(161,110,80,255), new(179,122,91,255),
        new(188,140,111,255), new(197,142,107,255), new(208,151,131,255),
        new(211,162,132,255), new(219,169,149,255)
    };

    // Eleven is prime. Each nonzero stride visits all slots in a starting
    // eleven. Reserve a separate stream per attribute outside shirt IDs.
    int Variant(int number,int attribute)
    {
        var order=new Stream(seed,23+attribute,(number-1)/11);
        int start=order.Pick(11), stride=1+order.Pick(10);
        return (start+stride*((number-1)%11)+Revision(number)*(1+order.Pick(10)))%11;
    }

    void FillIdentity(PlayerStudio p,int number,ref Stream r)
    {
        var id=new SquadIdentity { active=true, shape=Variant(number,0),
            style=(SquadIdentity.Style)Variant(number,1) };
        var shape=outlines[id.shape];
        float Perturb(float v,float noise)=>Mathf.Clamp(v+noise,-1,1);
        p.faceWidth=Perturb(shape.x,r.Range(-.24f,.24f));
        p.jawWidth=Perturb(shape.z,r.Range(-.29f,.29f));
        id.length=Perturb(shape.y,r.Range(-.25f,.25f));
        id.chinWidth=Perturb(shape.w,r.Range(-.32f,.32f));
        id.fullness=r.Range(-1,1);
        id.forehead=r.Range(-1,1);
        id.arch=r.Range(-.52f,.83f);
        id.tilt=r.Range(-.78f,.91f);
        id.noseLength=r.Range(-1,1);
        id.bridge=r.Range(-1,1);
        id.part=r.Next()<.5f?-1:1;
        id.hairline=r.Range(-11,14);
        id.freckles=r.Next()<.27f?r.Range(.42f,1):0;
        p.noseWidth=r.Range(-1,1);
        p.mouthWidth=r.Range(-1,1);
        p.lipVolume=r.Range(-1,1);
        p.restingLids=r.Range(.005f,.25f);
        p.eyeSpacing=r.Range(-.92f,.92f);
        p.curlVolume=r.Range(.24f,1);
        int shade=Variant(number,2);
        Color target=tones[shade];
        p.complexion=1;
        p.warmth=r.Range(-.58f,.58f);
        id.tone=new Vector3(target.r/.705f,target.g/.493f,target.b/.385f)*r.Range(.962f,1.034f);
        int beard=r.Pick(9);
        id.beard=beard<3?SquadIdentity.Beard.Clean:beard<6?SquadIdentity.Beard.Shadow:
            (SquadIdentity.Beard)(beard-4);
        p.stubble=beard<3?0:beard<6?r.Range(.18f,.54f):r.Range(.79f,1);
        p.haircut=id.style==SquadIdentity.Style.Shaved?PlayerStudio.Cut.Shaved:
            id.style<=SquadIdentity.Style.Crop?PlayerStudio.Cut.Crop:PlayerStudio.Cut.Coils;
        // Dark roots are more frequent. Keep pigment independent of cut.
        int pigment=Variant(number,3);
        Color baseHair=hair[pigment<6?pigment:r.Pick(2)];
        p.hair=Color.Lerp(baseHair,hair[r.Pick(3)],r.Range(0,.26f));
        if(r.Next()<.54f) p.iris=Color.Lerp(new Color(.115f,.060f,.04f),new Color(.31f,.185f,.08f),r.Next());
        p.identity=id;
    }
}