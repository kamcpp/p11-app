using UnityEngine;

public sealed partial class FootballerVisual
{
    static Transform Joint(Transform parent,string name,Vector3 offset)
    {
        var t=new GameObject(name).transform;
        t.SetParent(parent,false); t.localPosition=offset; return t;
    }

    /// <summary>The shirts' crests as the sides now have them (UP12): a match of this platform's
    /// Teams', else the clip's own.</summary>
    internal static void RefreshCrests()
    {
        if (!kit) return;
        kit.SetTexture("_AtlasCrest",AthleteAppearance.CrestTexture(true));
        kit.SetTexture("_NovaCrest",AthleteAppearance.CrestTexture(false));
    }

    // After destroying a hidden stadium let UnloadUnusedAssets reclaim the kit
    // textures. Any active renderer retains its own reference to its material.
    public static void ReleaseKitCaches()
    {
        kit = null;
        doruvaSkin = null;
        officialsKit = null;
        SerranoMesh.ReleaseMaterial();
        PlayerLibrary.ReleasePortraits();
    }

    internal static Material SharedKit()
    {
        if(kit) return kit;
        var shader=Resources.Load<Shader>("AthleteKit");
        if(!shader) shader=Shader.Find("FootballPrompt/Athlete Kit");
        kit=new Material(shader){name="Footballers • dyed cloth, skin and leather"};
        kit.SetTexture("_PortraitAtlas",Resources.Load<Texture2D>("PlayerPortraits"));
        var squadFaces=Resources.Load<Texture2D>("SquadPortraitUV");
        kit.SetFloat("_SquadUvAtlas",squadFaces ? 1f : 0f);
#if UNITY_EDITOR
        // Keep the older atlas available for authoring without shipping a second copy.
        if (!squadFaces)
            squadFaces=UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Football/SquadFaceDetails.png");
#endif
        if (squadFaces) kit.SetTexture("_SquadFaceDetails",squadFaces);
        doruvaSkin=Resources.Load<Texture2D>("DoruvaSkin");
        if (doruvaSkin) kit.SetTexture("_DoruvaSkin",doruvaSkin);
        var doruvaNeck=Resources.Load<Texture2D>("DoruvaNeck");
        if (doruvaNeck) kit.SetTexture("_DoruvaNeck",doruvaNeck);
        var doruvaIris=Resources.Load<Texture2D>("DoruvaIris");
        if (doruvaIris) kit.SetTexture("_DoruvaIris",doruvaIris);
        var doruvaLimbDetail=Resources.Load<Texture2D>("DoruvaLimbDetail");
        if (doruvaLimbDetail) kit.SetTexture("_DoruvaLimbDetail",doruvaLimbDetail);
        var squadLimbDetails=Resources.Load<Texture2D>("SquadLimbDetails");
        if (squadLimbDetails) kit.SetTexture("_SquadLimbDetails",squadLimbDetails);
        var shirtNumbers=Resources.Load<Texture2D>("Atlas/Squad shirt panels");
        if (shirtNumbers) kit.SetTexture("_SquadNumerals",shirtNumbers);
        kit.SetTexture("_AtlasCrest",AthleteAppearance.CrestTexture(true));
        kit.SetTexture("_NovaCrest",AthleteAppearance.CrestTexture(false));
        var knit=Resources.Load<Texture2D>("MatchMaterials/JerseyKnit");
        var leather=Resources.Load<Texture2D>("MatchMaterials/SyntheticLeather");
        var skin=Resources.Load<Texture2D>("MatchMaterials/SkinPores");
        var curls=Resources.Load<Texture2D>("MatchMaterials/CurlFibers");
        var prints=Resources.Load<Texture2D>("MatchMaterials/ClubPrints");
        if (knit)
        {
            kit.SetTexture("_KnitSurface",knit);
            kit.SetFloat("_KnitBlend",1f);
        }
        if (leather)
        {
            kit.SetTexture("_LeatherSurface",leather);
            kit.SetFloat("_LeatherBlend",1f);
        }
        if (skin)
        {
            kit.SetTexture("_SkinSurface",skin);
            kit.SetFloat("_SkinBlend",1f);
        }
        if (curls)
        {
            kit.SetTexture("_CurlSurface",curls);
            kit.SetFloat("_CurlBlend",1f);
        }
        if (prints)
        {
            kit.SetTexture("_ClubPrints",prints);
            kit.SetFloat("_PrintBlend",1f);
        }
        return kit;
    }

    public void Initialize(int index,bool home,bool keeper,int shirtNumber,bool official=false)
        => Initialize(index, home, keeper, shirtNumber, official, null);

    internal void InitializeGenerated(int index, PlayerStudio player, bool seated=false)
    {
        if(hips) return;
        if(!player.serrano || player.generatedNumber<1)
            throw new System.ArgumentException("Expected a generated squad player.");
        SetupRig(index,!player.awayKit,player.GeneratedKeeper,player.generatedNumber,false,player.shinOffset);
        BuildSerrano(player,seated);
    }

    int SetupRig(int index,bool home,bool keeper,int shirtNumber,bool official,float lowerLegOffset)
    {
        this.keeper=keeper;
        this.official=official;
        femur=Femur-lowerLegOffset;
        tibia=Tibia+lowerLegOffset;
        int seed=Mathf.Abs(index*17+shirtNumber*3+(home?1:28));
        scale=(keeper?1.075f:1.02f)+(seed%11)*.006f;
        transform.localScale=Vector3.one*scale;
        phase=startPhase=(seed*.618034f)%1;
        wind=startWind=(seed*.7548777f)%1*Mathf.PI*2;
        strikingSide=(seed&1);
        hips=Joint(transform,"Pelvis",Vector3.up*.948f);
        chest=Joint(hips,"Spine",Vector3.zero);
        return seed;
    }

    internal void Initialize(int index,bool home,bool keeper,int shirtNumber,bool official,SquadProfiles.Player profile)
    {
        if(hips) return;
        int seed=SetupRig(index,home,keeper,shirtNumber,official,profile?.lowerLegLengthOffset ?? 0f);
        if(profile?.studio != null && profile.studio.serrano)
        {
            BuildSerrano(profile.studio);
            return;
        }
        var mesh=new AthleteMesh(transform);
        var authoredKit = !keeper && !official && profile != null && profile.fitAtlasKit && profile.club == "Atlas FC"
            ? AuthoredAtlasKit.Shared : null;
        var authoredShorts = authoredKit == null && !official && profile?.Fit != null
            ? AuthoredAtlasKit.Shared : null;
        var appearance=new AthleteAppearance(mesh,index,home,keeper,shirtNumber,official,profile,authoredKit != null);
        ShirtColor=appearance.Shirt; IsKeeper=keeper;
        float neckHeight=.529f*appearance.TorsoLength+(profile?.neckLengthOffset ?? 0f);
        neck=Joint(chest,"Neck",new Vector3(0,neckHeight,-.001f));
        head=Joint(neck,"Head",new Vector3(0,.004f,.002f));
        head.localScale=new Vector3(.965f+.009f*(seed%8),.976f+.007f*(seed%7),.980f+.006f*(seed%8));
        if (profile != null)
        {
            float restHeight = hips.localPosition.y + neck.localPosition.y +
                head.localPosition.y + appearance.ScalpHeight * head.localScale.y;
            scale = profile.heightCm / (100f * restHeight);
            transform.localScale = Vector3.one * scale;
        }
        appearance.Body(hips,chest,neck);
        appearance.Head(head);
        if (!keeper && !official)
        {
            headContactSamples = mesh.HeadContactSamples(head,profile?.studio != null);
            if (authoredKit == null) chestContactSamples = mesh.ChestContactSamples(chest);
        }
        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            string prefix=side<0?"L ":"R ";
            var leg=legs[i]; var arm=arms[i];
            leg.upper=Joint(hips,prefix+"hip",new Vector3(side*HipSpacing,0,0));
            leg.lower=Joint(leg.upper,prefix+"knee",Vector3.down*femur);
            leg.end=Joint(leg.lower,prefix+"ankle",Vector3.down*tibia);
            arm.upper=Joint(chest,prefix+"shoulder",new Vector3(side*appearance.ShoulderWidth,.418f*appearance.TorsoLength,-.001f));
            arm.lower=Joint(arm.upper,prefix+"elbow",Vector3.down*upperArmLength);
            arm.end=Joint(arm.lower,prefix+"wrist",Vector3.down*forearmLength);
            appearance.Leg(leg.upper,leg.lower,leg.end,side);
            appearance.Arm(arm.upper,arm.lower,arm.end,side);
        }
        if (authoredShorts == null)
            appearance.ConnectShorts(hips,legs[0].upper,legs[1].upper);
        skinRenderer=gameObject.AddComponent<SkinnedMeshRenderer>();
        geometry=mesh.Install(skinRenderer,SharedKit(),hips);
        if (authoredKit != null)
            authoredKitRenderer=authoredKit.Fit(transform,hips,chest,neck,profile,shirtNumber,out chestContactSamples);
        else if (authoredShorts != null)
            authoredKitRenderer=authoredShorts.Fit(transform,hips,chest,neck,profile,shirtNumber,out _,shortsOnly:true);
        if (profile != null)
        {
            var properties = new MaterialPropertyBlock();
            properties.SetFloat(SquadFaceIndex, profile.portraitIndex + 1);
            if (profile.Fit != null)
            {
                properties.SetFloat(RefinedKit, 1f);
                if (authoredKit == null)
                {
                    properties.SetFloat(KitNumber, Mathf.Clamp(shirtNumber,1,99));
                    properties.SetFloat(DarkKitNumber, keeper && home ? 1f : 0f);
                }
            }
            if (doruvaSkin && profile.club == "Atlas FC" && profile.number == 3)
                properties.SetFloat(DoruvaLikeness, 1f);
            if (profile.studio)
            {
                profile.studio.Apply(properties);
                studioProperties=properties;
                exertion=geometry.GetBlendShapeIndex(AthleteMesh.ExertionShape);
            }
            skinRenderer.SetPropertyBlock(properties);
        }
        jerseyTrail=geometry.GetBlendShapeIndex(AthleteMesh.JerseyTrailShape);
        if (jerseyTrail>=0)
        {
            jerseyLeft=geometry.GetBlendShapeIndex(AthleteMesh.JerseyLeftShape);
            jerseyRight=geometry.GetBlendShapeIndex(AthleteMesh.JerseyRightShape);
        }
        eyeBlink=geometry.GetBlendShapeIndex(AthleteMesh.BlinkShape);
        bootFlex[0]=geometry.GetBlendShapeIndex(AthleteMesh.LeftBootShape);
        bootFlex[1]=geometry.GetBlendShapeIndex(AthleteMesh.RightBootShape);
    }
}
