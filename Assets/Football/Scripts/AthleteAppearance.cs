using UnityEngine;
using Finish = AthleteMesh.Surface;
using S = AthleteMesh.Slice;

internal sealed class AthleteAppearance
{
    readonly AthleteMesh mesh;
    readonly PlayerStudio studio;
    readonly bool keeper, home, official, atlasKit, detailLimbs, useAuthoredAtlasKit;
    readonly int variant, number;
    readonly Color shirt, panel, trim, shorts, sock, skin, hair, boot, sole, ink;

    /// <summary>The shirt's color as worn (P11: the circle under an outfield Player in it).</summary>
    public Color Shirt => shirt;
    readonly float shirtFit, shortLength, build;
    readonly SquadProfiles.BodyFit fit;
    readonly PlayerHeads.Head portrait;
    readonly PlayerBody body;
    static Texture2D atlasCrest, novaCrest;
    static Mesh[] glove;
    internal static Texture2D CrestTexture(bool home) =>
        CrestOverride[home ? 0 : 1] ?? (home
            ? atlasCrest ??= Resources.Load<Texture2D>("MatchMaterials/AtlasCrest")
            : novaCrest ??= Resources.Load<Texture2D>("MatchMaterials/NovaCrest"));

    /// <summary>v6 Phase 4 (UP12, kam: "Team's colours, stand-in faces (Recommended)"): a match of
    /// this platform's look, set before its bodies are built: each side's kit colours (primary,
    /// secondary; null for a clip's own kits) and crest, and its players' faces handed out by
    /// shirt number from the 22 made faces, the same face for the same number in every match.</summary>
    internal static readonly (Color primary, Color secondary)?[] SideKits = new (Color, Color)?[2];
    /// <summary>Whether each side is a Bot, its kits' trim black (ADR-0285).</summary>
    internal static readonly bool[] SideBots = new bool[2];
    internal static readonly Texture2D[] CrestOverride = new Texture2D[2];
    internal static bool FacesByNumber;
    const int MadeFaces = 22;
    public float ShoulderWidth => fit?.shoulderWidth ?? (atlasKit ? .169f+build*.122f :
        .184f+(body != null && !keeper ? build*.19f : 0f));
    public float TorsoLength { get; }
    public float ScalpHeight => portrait?.scalpHeight ?? .229f;
    static readonly Color chalk = Hex(0xf2f2db), dark = Hex(0x142435);
    static readonly int[] complexion = {0xb27755,0x91583f,0xd39b75,0x764733,0xe5bd9a,0x623f33,0xbe8662,0xdfae8b,0x90674c,0xb78667,0x7b513a};
    static readonly int[] hairColors = {0x2a211f,0x2d241e,0x4b3327,0x231c19,0x8c6c4f,0x302624,0x49362b};
    static readonly int[] boots = {0xe3e9df,0xf78645,0x172638,0xe4ed95,0xf5eae2,0x232635,0x8ce1d9};
    static readonly float[] faceLevels = {-.085f,-.070f,-.055f,-.040f,-.025f,-.012f,0f,.012f,.023f,.032f,
        .041f,.048f,.052f,.056f,.060f,.064f,.068f,.073f,.079f,.085f,.091f,.097f,.103f,.109f,.115f,
        .120f,.125f,.130f,.135f,.140f,.146f,.153f,.161f,.170f,.181f,.192f,.205f,.217f,.228f,.235f,.241f};
    static Color Hex(int hex) => new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);
    static Color Shade(Color c,float factor) => new Color(c.r*factor,c.g*factor,c.b*factor);

    public AthleteAppearance(AthleteMesh mesh, int index, bool home, bool keeper, int number,
        bool official=false, SquadProfiles.Player profile=null, bool useAuthoredAtlasKit=false)
    {
        this.mesh=mesh; this.keeper=keeper; this.home=home; this.number=number; this.official=official;
        fit=profile?.Fit;
        studio=profile?.studio;
        atlasKit=!keeper && !official && profile != null && profile.fitAtlasKit && profile.club == "Atlas FC";
        detailLimbs=profile?.detailLimbs ?? false;
        this.useAuthoredAtlasKit=useAuthoredAtlasKit;
        variant=Mathf.Abs(index*19 + (home ? 2 : 13))%113;
        portrait=official ? null :
            (profile == null
                ? (FacesByNumber && number > 0 ? PlayerHeads.SelectSquad((number - 1) % MadeFaces) : null)
                : PlayerHeads.SelectSquad(profile.portraitIndex)) ?? PlayerHeads.Select(index,home);
        body=official ? null : PlayerBody.Shared;
        if (keeper)
            glove ??= AuthoredScenery.Load("KeeperGlove","Latex fingers and palm","Molded backhand pads",
                "Fitted wrist knit","Palm grip and strap trim");
        shirtFit=profile?.shirtFit ?? (.88f+.075f*(variant%5));
        shortLength=profile?.shortLength ?? ((keeper?.289f:official?.304f:body == null?.271f:.291f)+.010f*((variant/5)%4));
        build=profile?.build ?? (official ? 0f : ((variant/3)%5-2)*.044f);
        TorsoLength=profile?.torsoLength ?? (body == null || keeper ? 1f : 1f+((variant/7)%5-2)*.022f);
        skin=portrait == null ? Hex(complexion[variant%complexion.Length]) : (Color)portrait.skin;
        hair=Hex(hairColors[variant%hairColors.Length]);
        // (the keepers in P11's light blue and pink, kam: "light blue for the blue gk", "pink colors for the red gk")
        shirt=keeper ? (home?Hex(0x7fd3ff):Hex(0xff8fc8)) : (home?Hex(0x087b72):Hex(0xe5463d));
        panel=keeper ? Shade(shirt,.72f) : (home?Hex(0x123c46):Hex(0x512538));
        trim=keeper ? (home?Hex(0x272d31):Hex(0xe5e2fc)) : (home?Hex(0xcde6b5):Hex(0xffce91));
        shorts=keeper ? (home?Hex(0x454036):Hex(0x373750)) : (home?Hex(0xe6e9dc):Hex(0x1f3046));
        sock=keeper ? Shade(shirt,.85f) : (home?Hex(0x097d72):Hex(0xd5403a));
        ink=keeper && home ? dark:chalk;
        boot=Hex(boots[variant%boots.Length]); sole=Hex(0x252a30);
        if (atlasKit)
        {
            shirt=Hex(0x11646b); panel=Hex(0x0b4048); trim=Hex(0x154d53);
            shorts=Hex(0xcec8b8); sock=Hex(0x12565f); boot=Hex(0x242626);
            sole=Hex(0x282725); ink=Hex(0xedebdb);
        }
        if (fit != null)
        {
            if (ColorUtility.TryParseHtmlString("#"+fit.bootColour,out Color matchedBoot))
                boot=matchedBoot;
            if (keeper)
            {
                trim=home ? Hex(0x292a29) : Hex(0x3c344e);
                shorts=home ? Hex(0x313136) : Hex(0x242633);
                sock=home ? Hex(0xc59c35) : Hex(0x7865a3);
            }
            else if (!home)
            {
                shirt=Hex(0xc7343e); panel=Hex(0x792933); trim=Hex(0x90242e);
                shorts=Hex(0x202c43); sock=Hex(0xb62636);
            }
        }
        // (a Team of this platform's colours: the shirt its primary, the trim and the shorts its
        // secondary; a goalkeeper keeps its own kit, set apart from both sides)
        var side=SideKits[home ? 0 : 1];
        if (side.HasValue && !keeper && !official && !atlasKit)
        {
            var (primary, secondary) = side.Value;
            shirt=primary; panel=Shade(primary,.72f); trim=secondary;
            shorts=secondary; sock=primary;
            ink=primary.grayscale > .55f ? dark : chalk;
        }
        // (a Bot's side: its kit's trim black, P11's band for a Bot, ADR-0285)
        if (!official && SideBots[home ? 0 : 1]) trim=Hex(0x0a0a0a);
        if(official)
        {
            // (the officials in black: kam, 2026-12-09, "use black color for the referees")
            shirt=Hex(0x141518); panel=Hex(0x222428); trim=Hex(0x4a4e55);
            shorts=Hex(0x111214); sock=Hex(0x141518); boot=Hex(0x1c1e21);
        }
    }

    static readonly S[] waist = {
        new S(-.053f,.176f,.128f,-.010f),new S(.026f,.174f,.124f,-.009f),new S(.108f,.156f,.104f,-.006f),
        new S(.177f,.159f,.111f,-.005f),new S(.246f,.176f,.125f,-.003f),new S(.323f,.194f,.137f,.005f),
        new S(.376f,.201f,.136f,.006f),new S(.426f,.193f,.117f,-.004f),new S(.460f,.160f,.096f,-.003f),
        new S(.484f,.101f,.081f,.005f)
    };

    // Club pattern in garment space. Build, torso length and drape are fitted per player.
    static readonly S[] atlasJersey = {
        new S(-.057f,.163f,.109f,-.009f), new S(.020f,.163f,.109f,-.009f),
        new S(.104f,.138f,.100f,-.007f), new S(.176f,.128f,.101f,-.004f),
        new S(.240f,.147f,.106f,.000f), new S(.320f,.169f,.122f,.005f),
        new S(.376f,.182f,.123f,.006f), new S(.423f,.186f,.115f,-.002f),
        new S(.460f,.153f,.092f,-.004f), new S(.492f,.114f,.075f,-.002f),
        new S(.516f,.077f,.063f,.001f)
    };

    static float JerseyFeature(float position,float centre,float width)
    {
        float offset=(position-centre)/width;
        return Mathf.Exp(-offset*offset);
    }

    static float JerseyFade(float value,float low,float high) =>
        Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(low,high,value));

    static float AtlasRaglan(float y)
    {
        float down=Mathf.InverseLerp(.515f,.317f,y);
        return .57f+.79f*Mathf.Pow(down,.81f);
    }

    static float AtlasRail(float y) => .90f+.16f*Mathf.Sin(4.1f*(y+.038f));

    static float AtlasHem(float angle,int variation) => -.066f
        -.011f*Mathf.Max(0f,-Mathf.Cos(angle))+
        .004f*Mathf.Sin(2*angle+.6f)+.0023f*Mathf.Sin(5*angle+variation);

    Vector3 Jersey(float angle,float y)
    {
        var ring=RingAt(atlasKit ? atlasJersey : waist,y);
        float s=Mathf.Sin(angle), c=Mathf.Cos(angle);
        float lowerEase=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.040f,.236f,y));
        float hangingFold=.0044f*Mathf.Sin(4f*angle+10f*y+.62f*Mathf.Sin(2f*angle)+variant*.49f);
        float hemEase=.0045f*Mathf.Sin(7f*angle-17f*y+variant*.26f)*
            (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.036f,.114f,y)));
        float flank=Mathf.Abs(s);
        float tension=flank*flank*Mathf.Exp(-Mathf.Pow((y-(.205f+.040f*c))/.082f,2f))*
            .0032f*Mathf.Sin(36f*y+3.8f*angle);
        float fold=shirtFit*(lowerEase*hangingFold+hemEase+tension);
        float longitudinal=y;
        if (fit != null && !atlasKit)
        {
            float rise=JerseyFade(y,.13f,.45f);
            float bellow=(.0068f*JerseyFeature(y,.15f+.11f*flank,.037f) -
                .0039f*JerseyFeature(y,.188f+.11f*flank,.024f))*
                Mathf.Sin(2.4f*angle+variant*.12f);
            float shoulderFold=.0034f*JerseyFeature(y,.400f-.046f*(1-flank),.037f)*flank;
            fold+=shirtFit*(bellow+shoulderFold);
            float contour=Mathf.Lerp(fit.waistScale*.91f,fit.chestScale*.96f,rise);
            contour=Mathf.Lerp(contour,1f,JerseyFade(y,.443f,.484f));
            ring=new S(y,ring.rx*contour,ring.rz*Mathf.Lerp(.93f,1f,rise),ring.z);
        }
        if (atlasKit)
        {
            float across=Mathf.Asin(flank);
            float armWeight=JerseyFade(flank,.31f,.68f);
            float bias=.029f*s+.014f*Mathf.Max(0f,-c);
            float foldHeight=.101f+.175f*flank+bias;
            float diagonal=.0112f*JerseyFeature(y,foldHeight,.028f)
                -.0072f*JerseyFeature(y,foldHeight-.034f,.022f)
                +.0049f*JerseyFeature(y,foldHeight-.075f,.023f);
            float belly=.0048f*JerseyFeature(flank,.45f,.34f)*JerseyFeature(y,.041f,.026f)*Mathf.Sin(3f*angle+.8f);
            float armhole=.0039f*JerseyFeature(y,.347f-.041f*(1f-flank),.029f)*armWeight;
            float seam=.0019f*JerseyFeature(across,AtlasRail(y)+.087f,.018f)*
                (1f-JerseyFade(y,.307f,.361f));
            seam+=.0017f*JerseyFeature(across,AtlasRaglan(y)-.083f,.022f)*
                JerseyFade(y,.317f,.350f);
            float hem=AtlasHem(angle,variant);
            seam+=.0029f*JerseyFeature(y,hem+.0095f,.0057f)
                +.0015f*JerseyFeature(y,hem+.017f,.0028f);
            fold+=shirtFit*(armWeight*diagonal+belly+armhole)+seam;
            longitudinal+=.0021f*armWeight*JerseyFeature(y,foldHeight,.054f)*Mathf.Sin(3f*angle);
        }
        var point=ring.At(angle)+new Vector3(s,0f,c)*fold;
        point.y=longitudinal;
        if (!official && PlayerFit.Jersey != null)
        {
            float turn=angle/(2f*Mathf.PI), height=Mathf.InverseLerp(-.060f,.484f,y);
            point+=PlayerFit.Jersey.Sample(turn,height)*(atlasKit?.25f:.62f);
            if (!keeper && PlayerFit.JerseyDrape != null)
                point+=PlayerFit.JerseyDrape.Sample(turn,height)*shirtFit*(atlasKit?.54f:1f);
        }
        point.x*=TorsoWidth(y);
        point.y*=TorsoLength;
        point.z*=1f+build*(atlasKit?.23f:.58f);
        return point;
    }

    public void Body(Transform hips,Transform chest, Transform neck)
    {
        if (useAuthoredAtlasKit)
        {
            if (fit != null) AtlasCollarStand(chest,neck);
            return;
        }
        // The collar and shirt graphics share the garment surface.
        float Opening(float angle)
        {
            float front=Mathf.Max(0,Mathf.Cos(angle));
            if (atlasKit)
                return .515f-.044f*front*Mathf.Max(0f,1f-Mathf.Abs(Mathf.Sin(angle)));
            if (fit != null && !keeper)
                return .488f-.036f*front*Mathf.Max(0f,1f-Mathf.Abs(Mathf.Sin(angle)));
            return .484f-(official?.012f:keeper?.008f:home?.038f:.029f)*Mathf.Pow(front,home?8f:5f);
        }
        mesh.Finish = atlasKit ? Finish.AtlasJersey :
            keeper || official ? Finish.Fabric : home ? Finish.HomeShirt : Finish.AwayShirt;
        int garmentSides=atlasKit?96:fit!=null?72:48, garmentRows=atlasKit?70:fit!=null?56:32;
        float JerseyHeight(float angle,int row)
        {
            float t=row/(float)(garmentRows-1);
            float hem=atlasKit ? AtlasHem(angle,variant) :
                -(fit?.shirtHemDrop ?? .057f)-.015f*Mathf.Max(0f,-Mathf.Cos(angle))+
                .011f*Mathf.Sin(2*angle+.6f)+.0038f*Mathf.Sin(5*angle+variant);
            return Mathf.Lerp(hem,Opening(angle),t);
        }
        Vector3 JerseyPoint(int col,int row)
        {
            float angle=col*2*Mathf.PI/garmentSides;
            return Jersey(angle,JerseyHeight(angle,row));
        }
        Color JerseyColor(int col,int row)
        {
            float angle=col*2*Mathf.PI/garmentSides, t=row/(float)(garmentRows-1);
            float flank=Mathf.Abs(Mathf.Sin(angle));
            if (atlasKit)
            {
                float y=JerseyHeight(angle,row);
                float across=Mathf.Asin(flank);
                float raglanAngle=AtlasRaglan(y);
                float railAngle=AtlasRail(y);
                float raglan=(1f-JerseyFade(Mathf.Abs(across-raglanAngle),.072f,.113f))*
                    JerseyFade(y,.300f,.337f);
                float rail=(1f-JerseyFade(Mathf.Abs(across-railAngle),.070f,.108f))*
                    (1f-JerseyFade(y,.279f,.362f));
                var cloth=Color.Lerp(shirt,panel,Mathf.Max(raglan,rail*.96f));
                float seamShade=JerseyFeature(across,raglanAngle-.087f,.019f)*raglan+
                    JerseyFeature(across,railAngle+.084f,.022f)*rail;
                float hemShade=.16f*JerseyFeature(y,AtlasHem(angle,variant)+.017f,.0033f);
                return Shade(cloth,.99f-.15f*seamShade-hemShade);
            }
            float vent=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.86f,.95f,flank-.11f*t));
            var color=Color.Lerp(shirt,panel,vent*(fit!=null?.48f:.9f));
            return row==0 ? Shade(color,.88f) : row==1 ? Shade(color,.96f) : color;
        }
        int jersey=mesh.Wrap(chest,garmentSides,garmentRows,JerseyPoint,JerseyColor,hips,
            row=>1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.105f,.35f,row/(garmentRows-1f))));
        if (!official && !keeper && PlayerFit.JerseyTrail != null && PlayerFit.JerseySweep != null)
            mesh.AddJerseyFlex(jersey,garmentSides,garmentRows,(col,row) =>
            {
                float turn=col/(float)garmentSides;
                float y=JerseyHeight(turn*2f*Mathf.PI,row);
                float height=Mathf.InverseLerp(-.060f,.484f,y);
                return (PlayerFit.JerseyTrail.Sample(turn,height)*shirtFit,PlayerFit.JerseySweep.Sample(turn,height)*shirtFit);
            });
        mesh.Finish=atlasKit ? Finish.AtlasRib : Finish.Knit;
        Vector3 CollarPoint(int col,int row)
        {
            float angle=col*2*Mathf.PI/garmentSides, y=Opening(angle);
            if(row<4)
            {
                var outer=Jersey(angle,y-(3-row)*(atlasKit?.0023f:.003f));
                if(row!=3)return outer+new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*(atlasKit?.0024f:.0017f);
                return outer;
            }
            var lip=new Vector3(.067f*Mathf.Sin(angle),(y+.004f)*TorsoLength,.062f*Mathf.Cos(angle)+.003f);
            return row==4?Vector3.Lerp(Jersey(angle,y),lip,.48f)+Vector3.up*.0008f:lip;
        }
        mesh.Wrap(chest,garmentSides,6,CollarPoint,
            (col,row)=>atlasKit ? Shade(trim,row==1?.87f:row==2?1.15f:1f) :
                row==2?Color.Lerp(Shade(shirt,.78f),trim,.39f):row>0?Color.Lerp(panel,shirt,.19f):shirt);
        if (portrait != null)
        {
            // The lining sits below the opening and closes the view into the shirt
            // when the narrower part of the neck leans away from the collar.
            var liningCenter=new Vector3(0,(atlasKit?.465f:.443f)*TorsoLength,.003f);
            var inset=Vector3.down*.0015f;
            for (int col=0; col<garmentSides; col++)
                mesh.Patch(chest,Shade(panel,.67f),liningCenter,
                    CollarPoint(col,5)+inset,CollarPoint((col+1)%garmentSides,5)+inset);
        }
        float Surface(float x,float y, bool front)
        {
            float lo=-Mathf.PI*.5f, hi=Mathf.PI*.5f;
            Vector3 point=Vector3.zero;
            for (int step=0; step<12; step++)
            {
                float a=(lo+hi)*.5f;
                point=Jersey(front?a:Mathf.PI-a,y/TorsoLength);
                if (point.x<x) lo=a;
                else hi=a;
            }
            return point.z+(front?.0032f:-.0032f);
        }
        mesh.Finish=Finish.Fabric;
        if(official)
        {
            // Stitched flaps on the law-book and notebook pockets.
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 Pocket(float x,float y) => new Vector3(side*x,y*TorsoLength,Surface(side*x,y*TorsoLength,true)+.001f);
                var a=Pocket(.045f,.355f); var b=Pocket(.117f,.355f);
                var c=Pocket(.114f,.366f); var d=Pocket(.046f,.366f);
                if(side>0)mesh.Patch(chest,panel,a,b,c,d); else mesh.Patch(chest,panel,d,c,b,a);
            }
            return;
        }
        mesh.Finish=Finish.Print;
        if (fit == null)
        {
            mesh.Number(chest,number,.277f*TorsoLength,.180f*TorsoLength,false,(x,y)=>Surface(x,y,false),ink,
                strokeScale:atlasKit?1.46f:1f);
            mesh.Number(chest,number,(atlasKit?.316f:.228f)*TorsoLength,
                (atlasKit?.081f:.073f)*TorsoLength,true,(x,y)=>Surface(x,y,true),ink,
                strokeScale:atlasKit?1.63f:1f);
        }
        // The reference kit has a plain chest with just the front number.
        if (atlasKit) return;
        // Small fictional club escutcheon and a single contrasting inset.
        Vector3 Crest(float x,float y,float extra=0) =>
            new Vector3(x,y*TorsoLength,Surface(x,y*TorsoLength,true)+extra);
        if (CrestTexture(home))
            mesh.AddCrest(chest,home,(u,v)=>Crest(Mathf.Lerp(-.128f,-.057f,u),Mathf.Lerp(.343f,.413f,v),.001f));
        else
        {
            mesh.Patch(chest,trim,Crest(-.109f,.357f),Crest(-.092f,.347f),Crest(-.075f,.359f),Crest(-.072f,.388f),Crest(-.113f,.384f));
            mesh.Patch(chest,panel,Crest(-.095f,.357f,.0015f),Crest(-.084f,.380f,.0015f),Crest(-.104f,.379f,.0015f));
        }
        mesh.Finish=Finish.Print;
        mesh.Patch(chest,trim,Crest(.079f,.369f),Crest(.113f,.377f),Crest(.102f,.381f),Crest(.077f,.375f));
    }

    void AtlasCollarStand(Transform chest,Transform neck)
    {
        // The folded ecru leaves sit on this close teal stand, so the neck
        // cannot show a view into the hollow jersey from a three-quarter angle.
        mesh.Finish=Finish.AtlasRib;
        var rings=new[]{
            new S(-.085f,.074f,.066f,-.003f),new S(-.065f,.069f,.062f,-.003f),
            new S(-.051f,.062f,.060f,-.003f),new S(-.044f,.058f,.058f,-.004f),
            new S(-.046f,.055f,.054f,-.004f)
        };
        mesh.Wrap(chest,52,rings.Length,(column,row) =>
        {
            float theta=2f*Mathf.PI*column/52f;
            var point=rings[row].At(theta);
            float front=Mathf.Max(0f,Mathf.Cos(theta));
            point.y+=neck.localPosition.y-.018f*front*front;
            return point;
        },(column,row)=>Shade(Hex(0x1f3c40),row>=3?.93f:1f));
    }

    float TorsoWidth(float y) =>
        1f+build*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.418f,.482f,y)))*
            Mathf.Lerp(.58f,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.11f,.34f,y)));

    static S RingAt(S[] rings,float y)
    {
        int upper=1;
        while(upper<rings.Length-1 && y>rings[upper].y) upper++;
        S lo=rings[upper-1], hi=rings[upper];
        float t=Mathf.InverseLerp(lo.y,hi.y,y);
        return new S(y,Mathf.Lerp(lo.rx,hi.rx,t),Mathf.Lerp(lo.rz,hi.rz,t),Mathf.Lerp(lo.z,hi.z,t));
    }

    public void Head(Transform head)
    {
        if (portrait != null)
        {
            mesh.AddPortrait(head,portrait,studio:studio);
            return;
        }
        var fit = official ? null : PlayerFit.Face;
        var face = new[] {new S(-.085f,.082f,.077f,-.004f),new S(-.063f,.069f,.071f,-.005f),
            new S(-.037f,.058f,.062f,-.006f),new S(-.008f,.055f,.059f,-.007f),
            new S(.005f,.058f,.063f,-.004f),new S(.015f,.063f,.076f,.003f),new S(.028f,.073f,.082f,.007f),
            new S(.056f,.083f,.085f,.008f),new S(.095f,.094f,.095f,.003f),new S(.136f,.100f,.099f,-.001f),
            new S(.174f,.099f,.097f,-.008f),new S(.208f,.089f,.089f,-.012f),new S(.232f,.059f,.064f,-.013f),new S(.241f,.019f,.026f,-.015f)};
        float jaw = .87f + .035f * (variant % 6);
        float cheek = .94f + .018f * ((variant / 3) % 6);
        float noseBridge=.84f+.074f*((variant/7)%5);
        float noseWidth=.87f+.048f*((variant/13)%5);
        for (int i = 0; i < face.Length; i++)
        {
            var ring = face[i];
            float width = Mathf.Lerp(jaw, cheek, Mathf.SmoothStep(0, 1, ring.y / .13f));
            float temple=1-.047f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.134f,.180f,ring.y)) *
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.195f,.228f,ring.y)));
            face[i] = new S(ring.y, ring.rx * width * temple, ring.rz, ring.z);
        }
        // A continuous face includes the bridge, brows, eye sockets, cheekbones and chin.
        // All the facial detailing below uses that same profile for placement.
        const int columns=64;
        float FaceY(int row) => faceLevels[row];
        float Bump(float x,float y,float sx,float sy) => Mathf.Exp(-x*x/(sx*sx)-y*y/(sy*sy));
        float mouthWidth=.019f+.0012f*((variant/2)%4);
        float mouthTilt=((variant%5)-2)*.0005f;
        float MouthY(float x)
        {
            float t=Mathf.Clamp(x/mouthWidth,-1,1);
            return .061f + mouthTilt*t + .0011f*t*t - .0017f*Mathf.Abs(t);
        }
        Vector3 Surface(float a,float y,float offset)
        {
            var p=RingAt(face,y).At(a);
            float x=Mathf.Abs(p.x);
            float relief=noseBridge*(.014f*Bump(x,y-.110f,.0125f*noseWidth,.038f)
                       +.016f*Bump(x,y-.092f,.016f*noseWidth,.014f))
                       +.0052f*Bump(x-.014f*noseWidth,y-.090f,.0080f,.0060f)
                       +.0055f*Bump(x-.036f,y-.142f,.028f,.013f)
                       -.0055f*Bump(x-.041f,y-.124f,.023f,.013f)
                       +.0026f*Bump(x-.041f,y-.116f,.021f,.008f)
                       +.0061f*Bump(x-.056f,y-.101f,.028f,.021f)
                       -.0018f*Bump(x-.058f,y-.074f,.024f,.019f)
                       +.007f*Bump(x,y-.064f,.028f,.014f)
                       +.011f*Bump(x,y-.032f,.031f,.015f);
            float mouthY=MouthY(p.x);
            relief+=.0031f*Bump(p.x,y-mouthY+.004f,mouthWidth,.0044f)
                   +.0025f*Bump(p.x,y-mouthY-.004f,mouthWidth*.93f,.0036f)
                   -.0028f*Bump(p.x,y-mouthY,mouthWidth,.0018f);
            // The mandible rises toward the ears. A soft hollow beneath its front
            // gives the chin a contour without a horizontal cut around the throat.
            float jawLine=Bump(0,y-.019f,1,.030f);
            p.y+=.023f*jawLine*(1-Mathf.Max(0,Mathf.Cos(a)));
            p.z+=relief*Mathf.SmoothStep(0,1,Mathf.Max(0,Mathf.Cos(a)));
            if (fit != null) p += fit.Sample(a/(2*Mathf.PI),Mathf.InverseLerp(-.085f,.241f,y));
            return p+new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*offset;
        }
        Vector3 SkinPoint(int col,int row) => Surface(col*2*Mathf.PI/columns,FaceY(row),0);
        Color SkinColor(int col,int row)
        {
            float a=col*2*Mathf.PI/columns, y=FaceY(row);
            var point=RingAt(face,y).At(a);
            var x=Mathf.Abs(point.x);
            float front=Mathf.Max(Mathf.Cos(a),0);
            float orbit=.27f*Bump(x-.040f,y-.124f,.025f,.017f)*front;
            float nostril=.58f*Bump(x-.012f*noseWidth,y-.085f,.006f,.0042f)*front;
            float throat=.24f*Bump(x-.020f,y+.016f,.035f,.025f)*front;
            Color c=Color.Lerp(skin,Shade(skin,.79f),Mathf.Clamp01(orbit+nostril+throat));
            float cheekColor=.28f*Bump(x-.052f,y-.097f,.034f,.019f)*front;
            c=Color.Lerp(c,Shade(Color.Lerp(skin,Hex(0xb96454),.41f),.94f),cheekColor);
            float mouth=Bump(x,y-MouthY(point.x),mouthWidth,.0068f)*front;
            c=Color.Lerp(c,Color.Lerp(skin,Hex(0x984d49),.32f),mouth*.76f);
            float beardTop=.046f+.068f*(1-front)+.008f*Mathf.Sin(2*a)*Mathf.Sin(2*a);
            float beard=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(beardTop-.019f,beardTop+.005f,y)));
            beard*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.004f,.030f,y));
            if(variant%4<2) c=Color.Lerp(c,hair,beard*(variant%4==0?.50f:.34f));
            return c;
        }
        mesh.Finish=Finish.Face;
        mesh.Wrap(head,columns,faceLevels.Length,SkinPoint,SkinColor,head.parent.parent,
            row=>1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.080f,.014f,FaceY(row))));
        Vector3 Landmark(float x,float y,float offset=0)
        {
            var ring=RingAt(face,y);
            return Surface(Mathf.Asin(Mathf.Clamp(x/ring.rx,-1,1)),y,offset);
        }
        Color brow=Color.Lerp(Shade(skin,.57f),hair,.39f);
        Color eyeWhite=Color.Lerp(Hex(0xb9aca0),skin,.52f);
        Color crease=Color.Lerp(Shade(skin,.55f),Hex(0x773f37),.51f);
        Color iris=Shade(Color.Lerp(hair,Hex(0x67523c),.23f),.69f);
        Color upperLid=Color.Lerp(Shade(skin,.81f),brow,.27f);
        for(int i=0;i<10;i++)
        {
            float x0=mouthWidth*(i/5f-1), x1=mouthWidth*((i+1)/5f-1);
            float width=.0011f*Mathf.Sin(Mathf.PI*(i+.5f)/10);
            Vector3 Mouth(float x,float delta) => Landmark(x,MouthY(x)+delta,.00185f);
            mesh.Patch(head,crease,Mouth(x0,-width),Mouth(x1,-width),Mouth(x1,width),Mouth(x0,width));
        }
        for(int side=-1;side<=1;side+=2)
        {
            float earX=Mathf.Abs(Surface(side*1.57f,.110f,0).x)*.935f;
            mesh.Oval(head,new Vector3(side*earX,.105f,-.008f),new Vector3(.014f,.029f,.017f),skin,12,7,-side*12);
            mesh.Oval(head,new Vector3(side*(earX+.010f),.108f,-.002f),new Vector3(.006f,.015f,.009f),Shade(skin,.80f),10,5);
            mesh.Oval(head,new Vector3(side*(earX+.006f),.093f,-.003f),new Vector3(.007f,.011f,.010f),skin,10,5);
            float eyeX=side*(.038f+.0008f*(variant%3)), eyeY=.125f;
            Vector3 Eye(float x,float y,float depth) => Landmark(eyeX+x,eyeY+y+side*x*.078f,depth);
            var left=Eye(-.0122f,0,.0024f);
            var lowerLeft=Eye(-.0062f,-.0026f,.0028f);
            var lowerRight=Eye(.0059f,-.0025f,.0028f);
            var right=Eye(.0124f,0,.0024f);
            var upperRight=Eye(.006f,.0034f,.0028f);
            var upperLeft=Eye(-.006f,.0034f,.0028f);
            var eyeCenter=Eye(-side*.0009f,0,.0040f);
            mesh.Patch(head,eyeWhite,left,lowerLeft,lowerRight,right,upperRight,upperLeft);
            mesh.Oval(head,eyeCenter,new Vector3(.0037f,.0029f,.0014f),iris,12,5,side*4);
            mesh.Patch(head,upperLid,left,upperLeft,
                Eye(-.006f,.0047f,.0021f),Eye(-.011f,.0012f,.0020f));
            mesh.Patch(head,upperLid,upperLeft,upperRight,
                Eye(.006f,.0047f,.0021f),Eye(-.006f,.0047f,.0021f));
            mesh.Patch(head,upperLid,upperRight,right,
                Eye(.011f,.0012f,.0020f),Eye(.006f,.0047f,.0021f));
            Color lowerLid=Color.Lerp(skin,crease,.20f);
            mesh.Patch(head,lowerLid,Eye(-.010f,-.0021f,.0020f),Eye(-.0062f,-.0038f,.0022f),
                Eye(.0059f,-.0037f,.0022f),Eye(.010f,-.0019f,.0020f),lowerRight,lowerLeft);
            // Curved lids and brows carry around the orbit rather than floating in front of it.
            for(int j=0;j<5;j++)
            {
                float x0=side*(.019f+j*.0082f), x1=x0+side*.0082f;
                float h0=.138f+.0045f*Mathf.Sin(j*Mathf.PI/5);
                float h1=.138f+.0045f*Mathf.Sin((j+1)*Mathf.PI/5);
                Vector3 l=Landmark(x0,h0-.0020f,.0016f),r=Landmark(x1,h1-.0014f,.0016f);
                Vector3 u=Landmark(x0,h0+.0024f,.0016f),v=Landmark(x1,h1+.0017f,.0016f);
                if(side>0) mesh.Patch(head,brow,l,r,v,u); else mesh.Patch(head,brow,r,l,u,v);
            }
        }
        mesh.Finish=Finish.Hair;
        Hair(head, Surface);
    }

    void Hair(Transform head, System.Func<float,float,float,Vector3> scalp)
    {
        int style=variant%5;
        float height=style==0?.003f:style==2?.023f:style==3?.017f:.011f;
        const int n=48, rows=16;
        Vector3 At(int i,int row)
        {
            float a=i*2*Mathf.PI/n, s=Mathf.Sin(a),c=Mathf.Cos(a);
            float front=Mathf.Max(c,0);
            float line=.102f+.076f*Mathf.Pow(front,.60f)-.027f*Mathf.Max(-c,0);
            line+=.0036f*Mathf.Sin(3*a+variant*.53f)+(style==2?.008f*s*front:0);
            line+=.010f*Mathf.Exp(-Mathf.Pow((Mathf.Abs(s)-.74f)/.14f,2))*front;
            line+=.0011f*Mathf.Sin(17*a+variant*.8f)+.0008f*Mathf.Sin(23*a);
            float t=row/(rows-1f);
            float crown=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.13f,.88f,t));
            float irregular=(Mathf.Sin(7*a+12*t)*Mathf.Sin(11*a-7*t)+.35f*Mathf.Sin(21*a+16*t))
                * Mathf.Sin(t*Mathf.PI)*(style==3?.0039f:style==0?.0012f:.0023f);
            float y=Mathf.Lerp(line,.241f,t);
            var point=scalp(a,y,.0012f+.0017f*crown+height*.25f*Mathf.Sin(t*Mathf.PI)+irregular*.4f);
            point.y+=height*crown+irregular;
            return point;
        }
        Color Tint(int col,int row)
        {
            float t=row/(rows-1f), a=2*Mathf.PI*col/n;
            float front=Mathf.Max(Mathf.Cos(a),0);
            float edge=Mathf.SmoothStep(Mathf.Lerp(.11f,.51f,front),1,
                Mathf.InverseLerp(0,style==0?.24f:.19f,t));
            Color baseColor=Color.Lerp(skin,hair,edge);
            float grain=.55f*Mathf.Sin(a*17+14*t)+.45f*Mathf.Sin(a*23-9*t+variant*.6f);
            return Shade(baseColor,1+.09f*grain*edge);
        }
        mesh.Wrap(head,n,rows,At,Tint);
        mesh.Oval(head,new Vector3(0,.234f+height,-.015f),new Vector3(.026f,.010f,.033f),hair,24,8);
        if(style==3)
        {
            for(int i=0;i<15;i++)
            {
                float a=i*2.39996f,r=.069f*Mathf.Sqrt((i+.5f)/15);
                float curl=.94f+.16f*Mathf.Sin(i*4.83f);
                mesh.Oval(head,new Vector3(Mathf.Sin(a)*r,.225f+height-.022f*r/.069f,Mathf.Cos(a)*r-.012f),
                    new Vector3(.021f,.015f,.023f)*curl,Shade(hair,1.0f+.10f*Mathf.Sin(i*3.7f)),12,6,11*i);
            }
        }
        if(style==1 || style==2 || style==4)
        {
            // Swept locks follow the crown from front to back. Each tapered ribbon
            // meets the hair cap along both edges, with a raised central ridge.
            int locks=style==2?7:5;
            for(int lockIndex=0;lockIndex<locks;lockIndex++)
            {
                float lane=(lockIndex+.5f)/locks*2-1;
                float irregular=.75f+.27f*Mathf.Sin(lockIndex*4f+variant);
                Color tint=Shade(hair,1.06f+.08f*Mathf.Sin(lockIndex+variant));
                Vector3 LockPoint(int col,int row)
                {
                    float t=row/9f, a=col*Mathf.PI/4;
                    float envelope=.45f+.55f*Mathf.Sin(t*Mathf.PI);
                    float sweep=Mathf.Sin(t*Mathf.PI)*(.009f+.006f*lane);
                    float cx=lane*.069f+(style==2?1.4f:.8f)*sweep;
                    float z=Mathf.Lerp(.067f+.008f*lane,-.078f,t)*Mathf.Sqrt(1-.48f*lane*lane);
                    float dome=Mathf.Sqrt(Mathf.Max(.005f,1-cx*cx/.0104f-z*z/.0101f));
                    float radius=(style==4?.0045f:.0065f)*envelope*irregular;
                    return new Vector3(cx+Mathf.Sin(a)*radius,
                        .188f+(.049f+height)*dome+Mathf.Cos(a)*radius*.42f,z-.010f);
                }
                mesh.Wrap(head,8,10,LockPoint,(col,row)=>tint);
            }
        }
        if(style==4)
        {
            mesh.Oval(head,new Vector3(0,.211f,-.102f),new Vector3(.037f,.036f,.037f),hair,12,6);
            mesh.Oval(head,new Vector3(0,.208f,-.087f),new Vector3(.028f,.027f,.022f),Shade(hair,.6f),12);
        }
    }

    void Sleeve(Transform upper,int side)
    {
        // The sleeve terminates in an oval armhole cut on the side of the shirt.
        // Anchor its high lip into the yoke while the cuff stays on the humerus.
        const int sides=20;
        var profile=new[] {new S(-.172f,.068f,.072f),new S(-.148f,.072f,.075f),
            new S(-.091f,.072f,.077f),new S(-.052f,.073f,.078f),new S(-.018f,.073f,.077f),
            new S(.008f,.069f,.074f),new S(.020f,.055f,.061f)};
        float[] inset={0,0,0,.035f,.165f,.63f,1};
        float[] chestWeight={0,0,0,.035f,.15f,.68f,1};
        Vector3 Point(int col,int row)
        {
            float a=2*Mathf.PI*col/sides;
            var p=profile[row].At(a);
            float fabric=(row==1||row==2)?(.0037f*Mathf.Cos(3*a+row*1.5f)) : 0f;
            p.x+=Mathf.Sin(a)*fabric;
            p.z+=Mathf.Cos(a)*fabric;
            if(inset[row]==0)return p;
            float y=.397f+.072f*side*Mathf.Sin(a);
            var torso=RingAt(waist,y);
            float z=torso.z+.101f*Mathf.Cos(a);
            float depth=(z-torso.z)/torso.rz;
            float x=side*(torso.rx*TorsoWidth(y)*Mathf.Sqrt(Mathf.Max(0,1-depth*depth))-.006f);
            var armhole=new Vector3(x,y,z)-upper.localPosition;
            return Vector3.Lerp(p,armhole,inset[row]);
        }
        Color Dye(int col,int row)
        {
            float underside=-side*Mathf.Sin(col*2*Mathf.PI/sides);
            float gusset=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,.98f,underside));
            float upperArm=Mathf.Clamp01((row-1)*.34f);
            float shoulder=Mathf.SmoothStep(0f,1f,upperArm)*.94f;
            float dye=official || keeper ? gusset*(row<5?.72f:.32f) : Mathf.Max(shoulder,gusset*.52f);
            return Color.Lerp(shirt,panel,dye);
        }
        mesh.Wrap(upper,sides,profile.Length,Point,Dye,upper.parent,row=>chestWeight[row]);
    }

    static readonly S[] KeeperSleeve = {
        new S(-.575f,.032f,.036f),new S(-.553f,.034f,.038f),new S(-.508f,.036f,.040f),
        new S(-.468f,.041f,.046f),new S(-.431f,.045f,.051f),new S(-.401f,.047f,.053f),
        new S(-.366f,.047f,.050f),new S(-.341f,.046f,.049f),new S(-.316f,.045f,.048f),
        new S(-.291f,.047f,.051f),new S(-.259f,.050f,.055f),new S(-.232f,.052f,.057f),
        new S(-.205f,.054f,.060f)
    };

    void FittedSleeve(Transform upper,int side,Transform elbow=null)
    {
        int sides=atlasKit?56:fit!=null?44:32, rows=atlasKit?28:fit!=null?26:20;
        int extension=elbow?KeeperSleeve.Length:0;
        int transitionRow=(fit!=null?17:13)+extension;
        int totalRows=rows+extension;
        float Level(int row) => Mathf.Clamp01((row-extension-1f)/(rows-2f));
        float SeamAngle(float angle) => side*(Mathf.PI*.5f-Mathf.Asin(.79f*Mathf.Cos(angle)));
        float SeamHeight(float angle) => atlasKit
            ? .376f+.084f*side*Mathf.Sin(angle)
            : .369f+.078f*side*Mathf.Sin(angle);
        Vector3 Point(int col,int row)
        {
            float a=2f*Mathf.PI*col/sides, s=Mathf.Sin(a), c=Mathf.Cos(a), t=Level(row);
            if (row<extension)
            {
                var forearm=KeeperSleeve[row].At(a);
                float wrinkle=(.0027f*Mathf.Sin(3f*a+97f*forearm.y)+.0011f*Mathf.Sin(5f*a-26f*forearm.y))*
                    JerseyFeature(forearm.y,-.333f,.109f);
                forearm.x+=s*wrinkle;
                forearm.z+=c*wrinkle;
                return forearm;
            }
            float lean=side*s;
            float radius=Mathf.Lerp(atlasKit?.052f:.053f,atlasKit?.058f:.067f,t)+build*.041f;
            float depth=Mathf.Lerp(.060f,atlasKit?.068f:.075f,t)+build*.031f;
            float cuff=(atlasKit?-.151f:-.168f)+(atlasKit?.010f:.020f)*Mathf.Max(0f,lean)+.005f*c;
            float ease=(.0028f*Mathf.Sin(3f*a+4f*t)+.0015f*Mathf.Cos(a*6f-5f*t))*
                Mathf.Sin(Mathf.PI*t);
            if (fit != null)
            {
                cuff+=.168f-(keeper?.188f:fit.sleeveLength);
                float sizing=Mathf.Lerp(Mathf.Sqrt(fit.armScale),fit.chestScale,t);
                float cuffDrape=(1f-JerseyFade(t,.07f,.44f))*(keeper?.0015f:.0035f);
                radius=radius*sizing+cuffDrape;
                depth=depth*sizing+.78f*cuffDrape;
                ease+=.0021f*JerseyFeature(t,.47f-.13f*c,.14f)*Mathf.Sin(5f*a-6f*t);
            }
            if (atlasKit)
            {
                float load=JerseyFeature(t,.40f-.16f*c,.20f);
                ease+=.0044f*load*Mathf.Sin(5f*a-8.4f*t)*Mathf.Sin(Mathf.PI*t);
            }
            float tuck=row==0 && !elbow?.0045f:0f;
            var cloth=new Vector3(s*(radius+ease-tuck),Mathf.Lerp(cuff,.027f,t)+tuck,c*(depth+ease-tuck));
            var seam=Jersey(SeamAngle(a),SeamHeight(a))-upper.localPosition;
            seam.x-=side*.0025f;
            if (fit != null)
            {
                float turn=SeamAngle(a);
                seam-=new Vector3(Mathf.Sin(turn),.09f,Mathf.Cos(turn))*.008f;
            }
            float inset=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.52f,1f,t));
            return Vector3.Lerp(cloth,seam,inset);
        }
        Color Thread(int col,int row)
        {
            float t=Level(row);
            if (atlasKit)
                return Shade(shirt,.96f+.05f*Mathf.Sin(col*2f*Mathf.PI/sides)*side);
            if (fit != null)
            {
                float underside=Mathf.Max(0f,-side*Mathf.Sin(col*2f*Mathf.PI/sides));
                return Shade(Color.Lerp(shirt,panel,.17f*underside*underside),row<2?.84f:.98f);
            }
            if (row==0) return Shade(panel,.72f);
            if (row==2) return Color.Lerp(shirt,trim,.56f);
            if (row==3) return Color.Lerp(shirt,trim,.28f);
            if (number==4 && side<0 && row>=5 && row<=9)
                return row==6 ? panel : Hex(0xeac54f);
            float a=2f*Mathf.PI*col/sides;
            float seam=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.26f,.84f,t));
            float under=Mathf.Max(0f,-side*Mathf.Sin(a));
            return Color.Lerp(shirt,panel,Mathf.Max(seam*.91f,under*.36f));
        }
        float ForearmBlend(int row) => row < extension ?
            1f-JerseyFade(KeeperSleeve[row].y,-.365f,-.263f) : 0f;
        int start=mesh.Wrap(upper,sides,totalRows,Point,Thread,upper.parent,
            row=>Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.55f,.98f,Level(row))),elbow,ForearmBlend);
        var normals=new Vector3[(totalRows-transitionRow)*sides];
        for (int row=transitionRow; row<totalRows; row++)
        for (int column=0; column<sides; column++)
        {
            float angle=column*2f*Mathf.PI/sides;
            float turn=SeamAngle(angle), height=SeamHeight(angle);
            var across=Point((column+1)%sides,row)-Point((column+sides-1)%sides,row);
            var along=Point(column,Mathf.Min(row+1,totalRows-1))-Point(column,row-1);
            var sleeveNormal=Vector3.Cross(across,along).normalized;
            var bodyAcross=Jersey(turn+.011f,height)-Jersey(turn-.011f,height);
            var bodyAlong=Jersey(turn,height+.003f)-Jersey(turn,height-.003f);
            var shirtNormal=Vector3.Cross(bodyAcross,bodyAlong).normalized;
            float match=Mathf.SmoothStep(0f,.88f,Mathf.InverseLerp(.73f,1f,Level(row)));
            normals[(row-transitionRow)*sides+column]=Vector3.Slerp(sleeveNormal,shirtNormal,match);
        }
        // The edge is stitched into chest-weighted fabric. Match the lighting
        // across that interface while the free part of the sleeve follows the arm.
        mesh.SetSurfaceNormals(start+transitionRow*sides,normals);
        if (atlasKit || (fit != null && !keeper))
        {
            // Turn the free edge into the sleeve down to the upper arm. Its
            // understitch is visible on the front where the arm exits the cuff.
            mesh.Finish=Finish.AtlasRib;
            Vector3 Cuff(int col,int row)
            {
                float angle=col*2f*Mathf.PI/sides;
                var radial=new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle));
                var lip=Point(col,1);
                if (row==0) return new Vector3(lip.x*.14f,lip.y+.016f,lip.z*.14f);
                if (row==1) return lip-radial*.026f+Vector3.up*.004f;
                if (row==2) return lip+radial*.0008f-Vector3.up*.0015f;
                var upperCuff=Point(col,2);
                return Vector3.Lerp(lip,upperCuff,row==3?.70f:1f)+radial*(row==3?.0024f:.0004f);
            }
            mesh.Wrap(upper,sides,5,Cuff,(col,row)=>Shade(atlasKit?trim:shirt,row<2?.55f:row==3?.88f:.95f));
        }
    }

    public void Arm(Transform upper, Transform fore, Transform hand, int side)
    {
        if (body != null && !keeper)
        {
            mesh.AddArm(body.arm,upper,fore,hand,side,build,skin,detailLimbs,
                useAuthoredAtlasKit || fit != null, fit?.armScale ?? 1f);
            if (useAuthoredAtlasKit) return;
        }
        else if (!keeper || fit == null || glove == null)
        {
            // A fitted keeper's skin is fully covered by the sleeve and the
            // authored glove, so the legacy placeholder arm would only clip.
            mesh.Finish=Finish.Skin;
            mesh.LoftWeighted(upper,fore,new[]{1f,1f,1f,1f,.86f,.48f,.13f,0,0,0},skin,18,
                new S(-.573f,.026f,.029f),new S(-.508f,.030f,.034f),new S(-.407f,.043f,.048f),
                new S(-.369f,.044f,.049f),new S(-.333f,.039f,.043f),new S(-.313f,.039f,.041f),
                new S(-.285f,.041f,.047f),new S(-.252f,.046f,.052f),new S(-.194f,.052f,.058f,.001f),
                new S(-.143f,.057f,.063f));
        }
        mesh.Finish=atlasKit ? Finish.AtlasJersey : Finish.Fabric;
        if (keeper && fit != null) FittedSleeve(upper,side,fore);
        else if (body != null && !keeper) FittedSleeve(upper,side);
        else
        {
            Sleeve(upper,side);
            mesh.Finish=Finish.Knit;
            mesh.Loft(upper,trim,20,new S(-.175f,.0685f,.073f),new S(-.169f,.070f,.074f),new S(-.152f,.072f,.076f));
        }
        mesh.Finish=Finish.Fabric;
        if(!official && number==4 && side<0 && (body == null || keeper))
        {
            mesh.Loft(upper,Hex(0xeac54f),20,new S(-.139f,.073f,.077f),new S(-.094f,.074f,.079f));
            mesh.Loft(upper,panel,20,new S(-.131f,.074f,.078f),new S(-.126f,.074f,.078f));
        }
        if(keeper)
        {
            if (fit == null)
            {
                mesh.LoftWeighted(upper,fore,new[]{1f,1f,.99f,.92f,.58f,.22f,0,0},shirt,20,
                    new S(-.564f,.031f,.035f),new S(-.501f,.036f,.039f),
                    new S(-.404f,.047f,.053f),new S(-.352f,.049f,.054f),
                    new S(-.315f,.046f,.047f),new S(-.278f,.048f,.053f),
                    new S(-.218f,.054f,.060f),new S(-.146f,.062f,.068f));
                mesh.Oval(fore,new Vector3(side*.025f,-.039f,-.035f),
                    new Vector3(.028f,.065f,.024f),panel,14,7,side*11);
                mesh.Loft(fore,dark,18,new S(-.270f,.036f,.042f),new S(-.216f,.038f,.043f));
                mesh.Loft(fore,Hex(0x55d0b1),18,new S(-.247f,.038f,.044f),new S(-.239f,.038f,.044f));
            }
            else
            {
                mesh.Finish=Finish.AtlasRib;
                mesh.Loft(fore,trim,36,new S(-.276f,.038f,.044f),new S(-.264f,.037f,.042f),
                    new S(-.239f,.035f,.040f),new S(-.234f,.034f,.039f));
            }
            if (glove!=null)
            {
                Color foam=home ? Hex(0xe4e8d8) : Hex(0xe3e0ef);
                Color padding=home ? Hex(0x66b9a5) : Hex(0xac9cd5);
                Color grip=home ? Hex(0x6e978f) : Hex(0x8e87a6);
                var finishes=fit==null ? new[]{foam,padding,dark,grip} :
                    new[]{Hex(0x303435),Hex(0x282b2d),Hex(0x222627),Hex(0x414548)};
                mesh.AddKeeperGlove(hand,fore,side,glove,finishes);
                return;
            }
        }
        else if(!official && !atlasKit && fit==null && variant%3==1 && side>0)
            mesh.Loft(fore,chalk,14,new S(-.267f,.032f,.036f),new S(-.224f,.033f,.038f));
        if (body != null && !keeper) return;
        mesh.Finish=keeper?Finish.Leather:Finish.Skin;
        float swell=keeper?1.34f:1;
        Color handColor=keeper?Hex(0xe6ebde):skin;
        mesh.LoftWeighted(hand,fore,new[]{0f,0f,.05f,.37f,.75f,1f},handColor,16,
            new S(-.091f,.019f*swell,.030f*swell,.004f),
            new S(-.073f,.0225f*swell,.036f*swell,.004f),
            new S(-.045f,.026f*swell,.037f*swell,.005f),
            new S(-.018f,.025f*swell,.030f*swell,.002f),
            new S(.004f,.025f,.028f),new S(.024f,.0265f,.0295f));
        mesh.Oval(hand,new Vector3(-side*.025f,-.043f,.034f),new Vector3(.014f,.028f,.017f),handColor,10,5,-side*22);
        for(int i=0;i<4;i++)
            mesh.Oval(hand,new Vector3(side*(.010f-i*.003f),-.081f-.005f*Mathf.Sin(i),.031f-i*.017f),
                new Vector3(.014f,.027f,.010f)*swell,handColor,8,4);
        if(keeper)
        {
            Color aquamarine=Hex(0x65cbb6), inkBlue=Hex(0x234953);
            mesh.Oval(hand,new Vector3(side*.028f,-.047f,.003f),
                new Vector3(.010f,.041f,.039f),inkBlue,14,7);
            mesh.Oval(hand,new Vector3(side*.036f,-.043f,.003f),
                new Vector3(.009f,.033f,.032f),aquamarine,14,6);
            for(int i=0;i<4;i++)
            {
                float z=.033f-i*.020f;
                mesh.Oval(hand,new Vector3(side*.023f,-.078f,z),
                    new Vector3(.010f,.015f,.009f),aquamarine,10,5);
                mesh.Oval(hand,new Vector3(side*.015f,-.096f,z),
                    new Vector3(.011f,.012f,.009f),inkBlue,10,4);
            }
        }
    }

    public void Leg(Transform thigh, Transform shin, Transform foot, int side)
    {
        mesh.Finish=Finish.Skin;
        float kneeLift=FootballerVisual.Femur+shin.localPosition.y;
        float lowerLegGain=-foot.localPosition.y-FootballerVisual.Tibia;
        float hemOverlap=-shortLength+.019f;
        var thighProfile=new[]{
            new S(-.560f,.058f,.068f,-.009f),new S(-.514f,.057f,.064f,-.006f),new S(-.472f,.056f,.062f),
            new S(-.442f,.057f,.066f,.006f),new S(-.413f,.061f,.068f,.003f),
            new S(-.366f,.066f,.074f,.002f),new S(-.338f,.071f,.080f,.002f),
            new S(hemOverlap,.076f,.084f,-.003f),new S(hemOverlap+.035f,.068f,.076f,-.005f),
            new S(hemOverlap+.071f,.034f,.043f,-.006f)};
        float[] kneeBlend={1f,1f,.92f,.55f,.18f,.025f,0,0,0,0};
        int legSides=detailLimbs?38:22;
        Vector3 ThighPoint(int col,int row)
        {
            float angle=2*Mathf.PI*col/legSides;
            var p=thighProfile[row].At(angle);
            float inside=Mathf.Max(0,-side*Mathf.Sin(angle));
            float upper=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.397f,-.251f,p.y));
            // The inner muscle slopes away from the opposite shorts during a crossover.
            p.x+=side*.021f*upper*inside*inside;
            p.z-=Mathf.Cos(angle)*.007f*upper*inside;
            if (body != null)
            {
                float front=Mathf.Max(0f,Mathf.Cos(angle));
                float knee=Mathf.Exp(-Mathf.Pow((p.y+.436f)/.027f,2f));
                float quad=Mathf.Exp(-Mathf.Pow((p.y+.345f)/.058f,2f));
                p.z+=front*front*((atlasKit || fit!=null?.0046f:.0078f)*knee+
                    (atlasKit || fit!=null?.006f:.0070f)*quad*(1f-.45f*inside));
                p.z+=Mathf.Max(0f,-Mathf.Cos(angle))*(fit==null?.0065f:.0052f)*knee;
                p.x*=1f+build*.69f*upper;
            }
            if (atlasKit || fit != null)
            {
                // Tuck the hidden upper rings under the shorts so that both
                // cloth and skin keep their own surfaces during a stride.
                float hidden=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-shortLength-.025f,hemOverlap,p.y));
                p.x*=1f-.23f*hidden;
                p.z=Mathf.Lerp(p.z,-.008f,.25f*hidden);
            }
            if (detailLimbs)
            {
                float front=Mathf.Max(0,Mathf.Cos(angle));
                float innerVolume=JerseyFeature(p.y,-.368f,.054f)*
                    JerseyFeature(side*Mathf.Sin(angle),-.40f,.43f);
                float outerVolume=JerseyFeature(p.y,-.328f,.083f)*
                    JerseyFeature(side*Mathf.Sin(angle),.48f,.41f);
                float patella=JerseyFeature(p.y,-.438f,.023f)*
                    JerseyFeature(Mathf.Sin(angle),0f,.48f);
                float ridge=fit==null?1f:.72f;
                p.z+=front*(.0061f*innerVolume+.0051f*outerVolume+.0023f*patella)*ridge;
                p.x+=side*.0022f*outerVolume;
            }
            if (fit != null)
            {
                float section=Mathf.Lerp(.99f,fit.thighScale,JerseyFade(p.y,-.480f,-.320f));
                p.x*=section;
                p.z*=Mathf.Sqrt(section);
            }
            p.y+=kneeLift*Mathf.InverseLerp(-.269f,-.442f,p.y);
            if (useAuthoredAtlasKit || fit != null)
            {
                // Keep the visible skin full until it enters the sloped sock
                // opening. Below that line there is room for the inner knit.
                float cuff=shin.localPosition.y-(fit?.sockBelowKnee ?? .055f)-.234f*p.z;
                float underCuff=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(cuff-.003f,cuff-.039f,p.y));
                p.x*=1f-.25f*underCuff;
                p.z*=1f-.30f*underCuff;
            }
            return p;
        }
        // Smooth the patella and upper calf after applying the kit clearances.
        // Interpolate the joint weights at the same stations as the geometry.
        int subdivisions=studio ? 4 : 1;
        int stations=(thighProfile.Length-1)*subdivisions+1;
        Vector3 LegSurface(int col,int row)
        {
            if(subdivisions==1) return ThighPoint(col,row);
            int i=row/subdivisions, last=thighProfile.Length-1;
            float t=(row%subdivisions)/(float)subdivisions;
            var a=ThighPoint(col,Mathf.Max(0,i-1));
            var b=ThighPoint(col,i);
            var c=ThighPoint(col,Mathf.Min(last,i+1));
            var d=ThighPoint(col,Mathf.Min(last,i+2));
            return Vector3.Lerp(b,c,t)+((a-2*b+c)*(1-t)*(1-t)*(1-t)+(b-2*c+d)*t*t*t)/6f;
        }
        float ShinWeight(int row)
        {
            int i=row/subdivisions;
            return Mathf.Lerp(kneeBlend[i],kneeBlend[Mathf.Min(i+1,kneeBlend.Length-1)],
                (row%subdivisions)/(float)subdivisions);
        }
        int thighStart=mesh.Wrap(thigh,legSides,stations,LegSurface,(col,row)=>skin,shin,ShinWeight);
        if (detailLimbs)
        {
            float bottom=fit==null?-.50f:shin.localPosition.y-fit.sockBelowKnee-.007f;
            float top=fit==null?-.28f:-shortLength+.023f;
            mesh.SetLimbSurface(thighStart,legSides*stations,side<0?3:4,bottom,top);
        }
        if (useAuthoredAtlasKit)
        {
            Boot(foot,side);
            return;
        }
        if (fit != null)
        {
            FittedSock(shin,lowerLegGain);
            Boot(foot,side);
            return;
        }
        if (body == null) Shorts(thigh,side);
        mesh.Finish=atlasKit ? Finish.AtlasRib : Finish.Knit;
        var socks=new[]{new S(-.432f,.037f,.045f,-.003f),new S(-.409f,.039f,.046f,-.006f),
            new S(-.397f,.038f,.045f,-.004f),new S(-.382f,.042f,.046f),new S(-.307f,.047f,.054f,-.005f),
            new S(-.251f,.051f,.060f,-.010f),new S(-.199f,.056f,.066f,-.014f),
            new S(-.160f,.061f,.073f,-.014f),new S(-.126f,.065f,.077f,-.015f),new S(-.096f,.064f,.074f,-.009f),
            new S(-.079f,.064f,.073f,-.007f),new S(-.072f,.062f,.069f,-.006f)};
        var sockFit = official ? null : PlayerFit.Sock;
        Vector3 Shape(Vector3 p,float angle)
        {
            float height=Mathf.InverseLerp(-.432f,-.072f,p.y);
            p+=sockFit?.Sample(angle/(2*Mathf.PI),height) ?? Vector3.zero;
            // Lengthen the sock with the shin, leaving the textile at the
            // same ankle point. Seat the cuff close below the knee.
            p.y-=lowerLegGain*(1f-height);
            if (atlasKit)
            {
                p.y+=.018f*height;
                float compression=.024f*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.82f,1f,height));
                p.x*=1f-compression;
                p.z*=1f-compression;
                float ankleGather=.0029f*JerseyFeature(height,.11f,.103f)*
                    Mathf.Sin(5f*angle+height*37f);
                p.x+=Mathf.Sin(angle)*ankleGather;
                p.z+=Mathf.Cos(angle)*ankleGather;
            }
            return p;
        }
        mesh.LoftShaped(shin,sock,24,Shape,socks);
        if (atlasKit)
        {
            mesh.LoftShaped(shin,Shade(sock,.96f),48,Shape,
                new S(-.108f,.0658f,.0777f,-.011f),new S(-.104f,.0682f,.0790f,-.010f),
                new S(-.102f,.0674f,.0780f,-.010f),new S(-.080f,.0653f,.0752f,-.007f),
                new S(-.075f,.0644f,.0740f,-.006f),new S(-.072f,.0625f,.0695f,-.006f));
        }
        else
        {
            mesh.LoftShaped(shin,official?Shade(sock,1.12f):trim,24,Shape,
                new S(-.126f,.066f,.078f,-.015f),new S(-.115f,.067f,.079f,-.013f),
                new S(-.096f,.065f,.075f,-.009f));
            mesh.LoftShaped(shin,official?Shade(sock,.77f):panel,24,Shape,
                new S(-.093f,.065f,.0755f,-.009f),new S(-.076f,.0647f,.074f,-.007f));
        }
        Boot(foot,side);
    }

    void FittedSock(Transform shin,float lowerLegGain)
    {
        const int sides=48;
        var rings=new[]{
            new S(0f,.036f,.045f,-.003f),new S(.058f,.038f,.046f,-.007f),
            new S(.13f,.039f,.046f,-.006f),new S(.21f,.043f,.049f,-.007f),
            new S(.34f,.048f,.055f,-.012f),new S(.48f,.055f,.062f,-.014f),
            new S(.60f,.062f,.069f,-.013f),new S(.72f,.064f,.074f,-.012f),
            new S(.82f,.063f,.072f,-.007f),new S(.89f,.062f,.070f,-.005f),
            new S(.935f,.062f,.070f,-.005f),new S(.977f,.061f,.069f,-.004f),
            new S(1f,.060f,.068f,-.004f),new S(1f,.057f,.065f,-.004f),
            new S(.986f,.055f,.061f,-.004f)
        };
        const int baseLast=12;
        float bottom=-.431f-lowerLegGain;
        mesh.Finish=Finish.AtlasRib;
        Vector3 Point(int column,int row)
        {
            var ring=rings[row];
            float angle=2f*Mathf.PI*column/sides;
            var point=ring.At(angle);
            float stocking=JerseyFade(ring.y,.28f,.76f);
            float gather=.0018f*JerseyFeature(ring.y,.17f,.11f)*
                Mathf.Sin(19f*ring.y-3f*angle+.42f*Mathf.Sin(angle));
            point.x=point.x*Mathf.Lerp(1f,fit.calfScale,stocking)+Mathf.Sin(angle)*gather;
            point.z=point.z*Mathf.Lerp(1f,Mathf.Sqrt(fit.calfScale),stocking)+Mathf.Cos(angle)*gather;
            point.y=Mathf.Lerp(bottom,-fit.sockBelowKnee,ring.y)
                - .234f*point.z*JerseyFade(ring.y,.75f,1f);
            return point;
        }
        Color Dyed(int column,int row)
        {
            float knit=row==baseLast?.94f:row>baseLast?.79f:row>=10?.97f:1f;
            return Shade(sock,knit);
        }
        mesh.Wrap(shin,sides,rings.Length,Point,Dyed);
    }

    public void ConnectShorts(Transform pelvis, Transform left, Transform right)
    {
        if (body != null && !useAuthoredAtlasKit)
            mesh.AddShorts(body.shorts,pelvis,left,right,build,shortLength,shorts,
                atlasKit || fit!=null ? Shade(shorts,.86f) : keeper?shirt:panel,
                atlasKit || fit!=null,fit);
    }

    void Shorts(Transform thigh,int side)
    {
        // Each leg opens into exactly half of the waistband. The two shells share
        // the same centre seam and follow the pelvis continuously above the crotch.
        const int sides=40, rows=16;
        var fit = official ? null : PlayerFit.Shorts;
        mesh.Finish=Finish.Fabric;
        float Level(int r) => Mathf.Lerp(-shortLength,.025f,r/(rows-1f));
        Vector3 Section(int i,int r)
        {
            float a=2*Mathf.PI*i/sides,y=Level(r),s=Mathf.Sin(a),c=Mathf.Cos(a);
            float junction=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.16f,-.044f,y));
            float hip=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.09f,.025f,y));
            float radius=Mathf.Lerp(.176f,.148f,hip), depth=Mathf.Lerp(.110f,.095f,hip);
            float waistX=side*Mathf.Max(0,side*s)*radius;
            float waistZ=c*depth-.008f;
            float bottom=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-shortLength,-.125f,y));
            float pleat=5*a + y*10 + variant*.17f + .8f*Mathf.Sin(2*a+y*9);
            float fold=(.0045f*Mathf.Sin(pleat)+.002f*Mathf.Sin(2*pleat+.8f)+(bottom*.003f*Mathf.Sin(a*8-y*15)))*(1-junction);
            float thighX=s*(.093f+.080f*build+fold+bottom*(.002f+.002f*Mathf.Max(0,side*s)));
            float thighZ=c*(.102f+fold+bottom*.006f)-.005f;
            // Local coordinates are centred on the hip socket, not the pelvis.
            float x=Mathf.Lerp(thighX,waistX-thigh.localPosition.x,junction);
            float z=Mathf.Lerp(thighZ,waistZ,junction);
            float hemLift=(.008f*(1+side*s) + .004f*Mathf.Sin(3*a+variant*.15f)) *
                (1-Mathf.SmoothStep(0,1,r/3f));
            var point=new Vector3(x,y+hemLift,z);
            if (fit != null)
            {
                var offset=fit.Sample(side*a/(2*Mathf.PI),r/(rows-1f));
                offset.x*=side;
                point+=offset;
            }
            return point;
        }
        Color Dye(int i,int r)
        {
            float a=2*Mathf.PI*i/sides, outside=side*Mathf.Sin(a);
            float taper=Mathf.Lerp(.68f,.94f,r/(rows-1f));
            float stripe=Mathf.SmoothStep(0,1,Mathf.InverseLerp(taper,taper+.044f,outside));
            stripe*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.090f,.010f,Level(r)));
            var c=Color.Lerp(shorts,official?Shade(shorts,1.12f):keeper?shirt:panel,stripe*.82f);
            if(r==0)c=Shade(c,.78f);
            return c;
        }
        mesh.Wrap(thigh,sides,rows,Section,Dye,thigh.parent,
            r=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.18f,-.047f,Level(r))));
        // A turned-under hem has a small dark lining visible from below the bent leg.
        Vector3 Lining(int col,int row)
        {
            var hem=Section(col,0);
            float inset=(2-row)*.5f;
            return new Vector3(hem.x*(1-.35f*inset),hem.y+.023f*inset,
                Mathf.Lerp(hem.z,-.004f,.35f*inset));
        }
        mesh.Wrap(thigh,sides,3,Lining,(col,row)=>Shade(Dye(col,0),.61f+.15f*row));
    }

    internal const int BootColumns=24;
    static readonly float[] bootDepth={-.075f,-.069f,-.045f,-.016f,.018f,.054f,.095f,.135f,.169f,.186f,.192f};
    static readonly float[] bootWidth={.013f,.034f,.044f,.044f,.043f,.046f,.053f,.054f,.043f,.025f,.006f};
    static readonly float[] bootRoof={-.042f,.006f,.022f,.020f,.008f,-.009f,-.025f,-.036f,-.044f,-.047f,-.052f};
    static readonly float[] studDepth={-.041f,-.016f,.092f,.139f};
    const float StudHeight=.0085f, StudLength=.012f, StudCentreY=-.081f;
    const float PlateOffset=.005f, PlateEdge=.006f;
    internal static int BootRows => bootDepth.Length;

    static float BootFloor(int row) => -.071f+.014f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.132f,.192f,bootDepth[row]));
    static float BootMedial(int side,int row) => -.010f*side*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.070f,.180f,bootDepth[row]));

    internal static Vector3 BootUpper(int side,int column,int row,bool fitted=true)
    {
        float a=column*2*Mathf.PI/BootColumns, ring=.5f+.5f*Mathf.Cos(a);
        var point=new Vector3(BootMedial(side,row)-Mathf.Sin(a)*bootWidth[row],
            Mathf.Lerp(BootFloor(row),bootRoof[row],Mathf.Pow(ring,.82f)),bootDepth[row]);
        var fit=fitted ? PlayerFit.Boot : null;
        if (fit != null)
        {
            var offset=fit.Sample(side*column/(float)BootColumns,row/(BootRows-1f));
            offset.x*=side;
            point+=offset;
        }
        return point;
    }

    // The lowest point of the outsole or a stud when the boot pitches.
    internal static float BootBottom(float pitch)
    {
        float angle=pitch*Mathf.Deg2Rad;
        float sin=Mathf.Sin(angle), cos=Mathf.Cos(angle);
        float projectedHeel=-studDepth[0]*sin, projectedToe=-studDepth[studDepth.Length-1]*sin;
        float height=StudHeight*cos, length=StudLength*sin;
        float bottom=StudCentreY*cos+Mathf.Min(projectedHeel,projectedToe)-Mathf.Sqrt(height*height+length*length);
        for(int row=0;row<BootRows;row++)
            bottom=Mathf.Min(bottom,(BootFloor(row)-PlateOffset-PlateEdge)*cos-sin*bootDepth[row]);
        return bottom;
    }

    void Boot(Transform foot,int side)
    {
        mesh.Finish=Finish.Leather;
        // Last sections run from heel to toe. The forefoot is wider than the heel
        // and the big-toe side extends further. The raised toe clears the turf.
        var z=bootDepth;
        var w=bootWidth;
        float Floor(int row) => BootFloor(row);
        float Medial(int row) => BootMedial(side,row);
        var fittings=official ? null : MatchBoot.Shared;
        Color overlay=official?sole:Color.Lerp(boot,boot.grayscale>.40f?sole:chalk,fittings==null?.62f:.23f);
        if (atlasKit && !studio) overlay=Hex(0x4a4b46);
        const int around=BootColumns;
        Vector3 Upper(int column,int row)
        {
            var p=BootUpper(side,column,row,!official);
            if (!detailLimbs) return p;
            float angle=column*2f*Mathf.PI/around;
            float toe=Mathf.Max(0f,Mathf.Cos(angle));
            float bend=.0019f*toe*JerseyFeature(p.z,.135f,.043f)*Mathf.Sin(6.7f*angle+175f*p.z);
            p.y+=bend;
            return p;
        }
        Color UpperColor(int column,int row)
        {
            float angle=column*2*Mathf.PI/around;
            float height=.5f+.5f*Mathf.Cos(angle);
            Color heel=Color.Lerp(sole,boot,.30f);
            float counter=(1-Mathf.SmoothStep(0,1,row/4f))*(1-Mathf.SmoothStep(0,1,height));
            var color=Color.Lerp(boot,heel,Mathf.Clamp01(counter*1.6f));
            float instep=Mathf.Abs(Mathf.Sin(angle));
            float forward=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.028f,.064f,z[row])) *
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.136f,.179f,z[row])));
            float edge=1-Mathf.SmoothStep(.18f,.55f,Mathf.Abs(height-.62f+.78f*z[row]));
            color=Color.Lerp(color,overlay,edge*instep*forward);
            float heelEdge=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.055f,.005f,z[row])))*
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(.7f,1f,instep));
            return Color.Lerp(color,heel,heelEdge*.55f);
        }
        int cageStart=mesh.Wrap(foot,around,z.Length,Upper,UpperColor);
        if (fittings!=null)
        {
            bool lightBoot=boot.grayscale>.47f;
            Color accent=lightBoot ? home?Hex(0x0e625e):Hex(0x522438) :
                home?Hex(0x92d9bb):Hex(0xf7a05a);
            if (fit != null)
                accent=ColorUtility.TryParseHtmlString("#"+fit.bootAccent,out Color matchedAccent)
                    ? matchedAccent : lightBoot?Hex(0x30373b):Color.Lerp(boot,Hex(0x48494d),.44f);
            Color heel=Color.Lerp(boot,sole,lightBoot?.64f:.26f);
            Color[] finishes={
                sole, heel, accent, Color.Lerp(boot,lightBoot?Hex(0xf5f4e2):chalk,.69f),
                Color.Lerp(heel,sole,.61f), Color.Lerp(accent,sole,.28f),
                Color.Lerp(accent,lightBoot?sole:chalk,.29f), Color.Lerp(boot,sole,.23f)
            };
            if (atlasKit && !studio)
                finishes=new[]{sole,Hex(0x252523),Hex(0xaaa99e),Hex(0x2d2d2b),
                    Hex(0x282725),Hex(0x4c4740),Hex(0x2f2e2a),Hex(0x393733)};
            Vector3 Welt(int column,int row)
            {
                float angle=column*2f*Mathf.PI/around;
                float sine=Mathf.Sin(angle), cosine=Mathf.Cos(angle);
                float upper=Floor(row)+.71f*(bootRoof[row]-Floor(row));
                return new Vector3(Medial(row)-sine*w[row]*.96f,
                    Mathf.Lerp(Floor(row)-.006f,upper,Mathf.Pow((1f+cosine)*.5f,.78f)),z[row]);
            }
            mesh.AddBootFittings(foot,fittings,side,cageStart,finishes,atlasKit || fit!=null ? Welt : null);
            return;
        }
        Vector3 Plate(int col,int row)
        {
            float a=col*2*Mathf.PI/around;
            return new Vector3(Medial(row)-Mathf.Sin(a)*(w[row]+.001f),
                Floor(row)-PlateOffset+Mathf.Cos(a)*PlateEdge,z[row]);
        }
        mesh.Wrap(foot,around,z.Length,Plate,(col,row)=>sole);
        Vector3 Top(float x,float depth,float lift)
        {
            int i=1;
            while(i<z.Length-1 && depth>z[i]) i++;
            float t=Mathf.InverseLerp(z[i-1],z[i],depth);
            Vector3 Sample(int column) => Vector3.Lerp(Upper(column,i-1),Upper(column,i),t);
            Vector3 inner=Sample(0);
            int direction=x<inner.x ? 1 : -1;
            for (int step=1; step<=around/4; step++)
            {
                Vector3 outer=Sample((around+direction*step)%around);
                if ((x-outer.x)*direction>=0 || step==around/4)
                    return Vector3.Lerp(inner,outer,Mathf.InverseLerp(inner.x,outer.x,x))+Vector3.up*lift;
                inner=outer;
            }
            return inner+Vector3.up*lift;
        }
        // Layer the tongue and laces on the actual fitted vamp.
        Color tongue=Color.Lerp(boot,sole,official?.46f:.26f);
        Color lace=Color.Lerp(boot,boot.grayscale>.42f?sole:chalk,official?.12f:.53f);
        for (int i=0; i<7; i++)
        {
            float z0=.006f+i*.013f, z1=z0+.013f;
            float width=Mathf.Lerp(.019f,.016f,i/6f);
            for (int col=-2; col<2; col++)
            {
                float a=col*width*.5f, b=(col+1)*width*.5f;
                mesh.Patch(foot,tongue,Top(a,z0,.0012f),Top(a,z1,.0012f),
                    Top(b,z1,.0012f),Top(b,z0,.0012f));
            }
        }
        for(int i=0;i<5;i++)
        {
            float depth=.019f+i*.014f;
            for(int dir=-1;dir<=1;dir+=2)
            {
                Vector3 l=Top(-.019f,depth-dir*.005f,.003f),r=Top(.019f,depth+dir*.005f,.003f);
                Vector3 mid=Top(0,depth,.0038f);
                var tape=Vector3.forward*.0016f;
                mesh.Patch(foot,lace,l-tape,l+tape,mid+tape,mid-tape);
                mesh.Patch(foot,lace,mid-tape,mid+tape,r+tape,r-tape);
            }
        }
        for(int i=0;i<8;i++)
        {
            mesh.Oval(foot,new Vector3(((i&1)==0?-1:1)*.030f,StudCentreY,studDepth[i/2]),
                new Vector3(.008f,StudHeight,StudLength),Color.Lerp(sole,boot,.32f),8,4);
        }
    }
}
