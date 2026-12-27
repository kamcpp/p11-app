using UnityEngine;

/// <summary>One editable outfield identity. Source meshes and the roster stay immutable.</summary>
public sealed class PlayerStudio : ScriptableObject
{
    [System.NonSerialized] internal int generatedNumber;
    [System.NonSerialized] internal bool awayKit;
    [System.NonSerialized] internal bool spectator;
    internal bool GeneratedKeeper=>generatedNumber!=0 && SquadRecipe.Role(generatedNumber)==SquadRecipe.Position.Keeper;

    [System.NonSerialized] public SquadIdentity identity;
    public string HairStyle=>identity.active ? identity.style.ToString() : haircut.ToString();
    public enum Cut { Coils, Crop, Shaved }
    public const float SerranoSquint=.145f;
    public const string SerranoResource = "Serrano";
    [HideInInspector] public bool serrano;
    public const string Resource = "AtlasPlayerStudio";
    [Tooltip("Use this appearance for Atlas 3 the next time a full match loads.")]
    public bool useInMatches;
    [Header("Face")]
    [Range(-1,1)] public float faceWidth = .15f;
    [Range(-1,1)] public float jawWidth = .27f;
    [Range(-1,1)] public float chinDepth = .35f;
    [Range(-1,1)] public float chinLength = .12f;
    [Range(-1,1)] public float cheekbones = .16f;
    [Range(-1,1)] public float brow = .42f;
    [Range(-1,1)] public float eyeSpacing = -.2f;
    [Range(-1,1)] public float eyeSize = .24f;
    [Range(0,.27f)] public float restingLids = .082f;
    [Range(-1,1)] public float noseWidth = .16f;
    [Range(-1,1)] public float noseDepth = -.42f;
    [Range(-1,1)] public float mouthWidth = .15f;
    [Range(-1,1)] public float lipVolume = .12f;
    [Range(-1,1)] public float ears = -.32f;
    [Header("Skin and hair")]
    [Range(.7f,1.42f)] public float complexion = 1f;
    [Range(-1,1)] public float warmth;
    [Range(0,1)] public float perspiration = .35f;
    [Range(0,1)] public float stubble = .26f;
    public Cut haircut;
    [Range(0,1)] public float curlVolume = .45f;
    [ColorUsage(false)] public Color hair = new Color(.095f,.074f,.062f);
    [ColorUsage(false)] public Color iris = new Color(.28f,.155f,.07f);
    [Header("Build")]
    [Range(165,202)] public int heightCm = 190;
    [Range(.95f,1.06f)] public float torso = .991f;
    [Range(.005f,.053f)] public float shinOffset = .042f;
    [Range(.166f,.2f)] public float shoulders = .183f;
    [Range(.92f,1.08f)] public float chest = 1.02f;
    [Range(.93f,1.07f)] public float waist = .97f;
    [Range(.91f,1.1f)] public float arms = 1.03f;
    [Range(.92f,1.08f)] public float thighs = .99f;
    [Range(.93f,1.09f)] public float calves = 1f;
    [Header("Atlas kit")]
    [Range(.14f,.2f)] public float sleeves = .166f;
    [Range(.038f,.078f)] public float hem = .057f;
    [Range(.274f,.348f)] public float shorts = .302f;
    [Range(.04f,.074f)] public float sockDrop = .055f;
    [ColorUsage(false)] public Color boots = new Color(.84f,.87f,.82f);
    [ColorUsage(false)] public Color accent = new Color(.86f,.36f,.09f);

    internal SquadProfiles.Player Profile()
    {
        if(serrano)
            return new SquadProfiles.Player { studio=this,club="Atlas FC",number=3,name="Ivo Serrano",
                heightCm=heightCm,torsoLength=torso,lowerLegLengthOffset=shinOffset };
        var source = SquadProfiles.Find("Atlas FC",3);
        return new SquadProfiles.Player {
            name=source.name, club=source.club, number=source.number, portraitIndex=source.portraitIndex,
            heightCm=heightCm, torsoLength=torso, build=source.build, shirtFit=source.shirtFit,
            neckLengthOffset=source.neckLengthOffset, lowerLegLengthOffset=shinOffset,
            fitAtlasKit=true, detailLimbs=true, shortLength=shorts, studio=this, useBodyFit=true,
            bodyFit=new SquadProfiles.BodyFit {
                shoulderWidth=shoulders, chestScale=chest, waistScale=waist, armScale=arms,
                thighScale=thighs, calfScale=calves, sleeveLength=sleeves, shirtHemDrop=hem,
                sockBelowKnee=sockDrop, bootColour=ColorUtility.ToHtmlStringRGB(boots),
                bootAccent=ColorUtility.ToHtmlStringRGB(accent)
            }
        };
    }

#if UNITY_EDITOR
    public void AssembleStarter(GameObject actor,bool away)
    {
        awayKit=away;
        actor.AddComponent<FootballerVisual>().InitializeGenerated(generatedNumber-1+(away?11:0),this);
    }
#endif

    public void Assemble(GameObject actor)
    {
        var visual=actor.AddComponent<FootballerVisual>();
        if(generatedNumber!=0) visual.InitializeGenerated(generatedNumber-1,this);
        else visual.Initialize(2,true,false,3,false,Profile());
    }

    // Keep the selected tint in the recipe. A blended player's natural base
    // pigment still contributes at the roots and through short cuts.
    public Color HairPigment
    {
        get
        {
            var mix=identity.blend;
            if(mix.sources.x<=0 || mix.sources.x==mix.sources.y) return hair;
            var a=PlayerLibrary.Get(mix.sources.x);
            var b=PlayerLibrary.Get(mix.sources.y);
            var roots=PlayerLibrary.Colour(Vector4.Lerp(a.hair,b.hair,mix.skull.y));
            float weight=identity.style==SquadIdentity.Style.Buzz?.61f:.38f;
            return Color.Lerp(hair,roots,weight);
        }
    }

    internal void Apply(MaterialPropertyBlock block)
    {
        block.SetVector("_StudioSkin",new Vector4(complexion,warmth,perspiration,stubble));
        var pigment=HairPigment;
        block.SetVector("_StudioHair",new Vector4(pigment.r,pigment.g,pigment.b,(float)haircut));
        block.SetVector("_StudioIris",new Vector4(iris.r,iris.g,iris.b,1));
        if(serrano)
        {
            block.SetVector("_SquadKit",new Vector4(generatedNumber,GeneratedKeeper?1:0,awayKit?1:0,0));
            block.SetVector("_Identity",new Vector4(identity.active?1:0,(int)identity.style,(int)identity.beard,identity.hairline));
            block.SetVector("_SkinBalance",new Vector4(identity.tone.x,identity.tone.y,identity.tone.z,identity.freckles));
            PlayerLibrary.Bind(block,identity.blend);
            block.SetVector("_SkullMix",identity.blend.skull);
            block.SetVector("_NoseMix",identity.blend.nose);
            block.SetVector("_OrbitMix",identity.blend.eyes);
            block.SetVector("_LipMix",identity.blend.mouth);
            block.SetVector("_BrowShape",new Vector4(identity.arch,brow,identity.part,identity.tilt));
            block.SetVector("_Boot",new Vector4(boots.r,boots.g,boots.b,1));
            block.SetVector("_Accent",new Vector4(accent.r,accent.g,accent.b,1));
            return;
        }
        // Custom portraits do not sample the roster atlas. Reuse its sampler.
        block.SetTexture("_SquadFaceDetails",Resources.Load<Texture2D>("AtlasStudioReference"));
    }

    static float Ramp(float a,float b,float x) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
    static float Falloff(float d,float r) { float t=d/r; return Mathf.Exp(-t*t); }

    // Sculpt in head-local meters. Deform lids, eyeballs and the closed pose
    // through the same field, keeping the texture fixed to the rest surface.
    internal Vector3 Sculpt(Vector3 p, bool groom, float density=1f)
    {
        float x=Mathf.Abs(p.x), y=p.y, z=p.z, sign=Mathf.Sign(p.x);
        float skull=Ramp(-.02f,.06f,y);
        p.x*=1f+.065f*faceWidth*skull;
        float collar=1f-Ramp(-.08f,-.025f,y);
        p.x*=1f-.15f*collar;
        p.z*=1f-.13f*collar;
        if (groom)
        {
            // Pin the tapered edge to the skull even at maximum volume.
            float root=Ramp(.25f,.95f,density);
            float lift=Ramp(.163f,.232f,y)*root;
            float volume=haircut==Cut.Coils ? curlVolume : -.16f;
            // Break the cap silhouette into tight groups of coils.
            float clumps=Mathf.Sin(p.x*421+p.y*101)*Mathf.Sin(p.z*387-p.x*149)*Mathf.Sin(p.y*433+p.z*121);
            float relief=(.0014f+.0029f*clumps)*Ramp(.121f,.194f,y)*root;
            if(haircut==Cut.Coils) p+=(p-Vector3.up*.121f).normalized*relief;
            p.y+=lift*.032f*volume;
            p.x*=1+.1f*lift*volume;
            p.z*=1+.04f*lift*volume;
            p.y-=.0038f*Ramp(.055f,.090f,z)*(1-lift);
            return p;
        }
        float ear=Ramp(.067f,.086f,x)*Falloff(y-.091f,.043f);
        p.x+=sign*.009f*ears*ear;
        p.z+=.006f*ears*ear;
        float jaw=Falloff(y-.032f,.041f)*Ramp(-.025f,.034f,z)*Ramp(0,.05f,x);
        p.x+=sign*(.0057f+.009f*jawWidth)*jaw;
        float front=Ramp(.025f,.075f,z);
        float chin=front*Falloff(y-.008f,.025f);
        p.x*=1f-.046f*chin;
        p.y-=chin*.009f*chinLength;
        p.z+=chin*(.003f+.009f*chinDepth);
        if(front<=0) return p;
        p.y+=front*.0032f*Falloff(y-.047f,.012f)*Falloff(x-.028f,.0095f);
        float cheek=Falloff(x-.052f,.024f)*Falloff(y-.086f,.024f);
        float orbit=Falloff(x-.034f,.025f)*Falloff(y-.115f,.019f);
        float ridge=Falloff(x-.033f,.027f)*Falloff(y-.135f,.011f);
        float nose=Falloff(x,.024f)*Falloff(y-.086f,.021f);
        float lips=Falloff(x,.032f)*Falloff(y-.05f,.015f);
        float socket=Ramp(.009f,.021f,x)*(1-Ramp(.048f,.064f,x))*
                     Ramp(.084f,.102f,y)*(1-Ramp(.131f,.153f,y));
        p.x+=front*sign*(.005f*cheekbones*cheek+.37f*noseWidth*x*nose+
             .22f*mouthWidth*x*lips+socket*(.004f*eyeSpacing+(.125f*eyeSize+.055f)*(x-.034f)));
        p.y+=front*(socket*((y-.115f)*(.14f*eyeSize-.21f)+.00125f*Mathf.Clamp((x-.034f)/.014f,-1,1))+
            lips*(y-.05f)*.27f*lipVolume);
        p.z+=front*(.005f*cheekbones*cheek+.005f*brow*ridge+.002f*orbit+
            .011f*noseDepth*nose+.0045f*lipVolume*lips);
        return p;
    }

    internal static Vector3 Expression(Vector3 p)
    {
        float x=Mathf.Abs(p.x);
        float front=Ramp(.06f,.095f,p.z);
        float jaw=Ramp(-.017f,.009f,p.y)*(1-Ramp(.041f,.058f,p.y))*Falloff(x,.041f);
        float brow=Falloff(x-.023f,.021f)*Falloff(p.y-.135f,.009f);
        float flare=Falloff(x-.018f,.008f)*Falloff(p.y-.077f,.007f);
        return new Vector3(Mathf.Sign(p.x)*(.001f*flare-.0008f*brow),
            -.0038f*jaw-.0012f*brow,.0009f*flare-.0013f*jaw)*front;
    }

    internal Vector3 SculptNormal(Vector3 p,Vector3 n,Vector3 mapped)
    {
        Vector3 u=Vector3.Cross(n,Mathf.Abs(n.y)<.9f?Vector3.up:Vector3.right).normalized;
        Vector3 v=Vector3.Cross(n,u);
        return Vector3.Cross((Sculpt(p+.0002f*u,false)-mapped)*5000f,
                             (Sculpt(p+.0002f*v,false)-mapped)*5000f).normalized;
    }
}
