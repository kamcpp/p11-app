using UnityEngine;

public sealed partial class FootballerVisual
{
    // Staff use fixed identities independent of substitutions and replay seeds.
    internal System.Collections.Generic.IEnumerable<object> InitializeCoach(int team)
    {
        bool home=team==0;
        var s=ScriptableObject.CreateInstance<PlayerStudio>();
        new SquadRecipe(home ? 48161 : 87041).Fill(s,6,true);
        s.awayKit=!home;
        s.heightCm=home ? 179 : 186;
        s.waist=1.07f;
        s.chest=1.06f;
        s.hem=.078f;
        s.thighs=1;
        s.shorts=.30f;
        s.perspiration=.08f;
        s.haircut=PlayerStudio.Cut.Crop;
        s.hair=home ? new Color(.36f,.335f,.31f) : new Color(.107f,.091f,.081f);
        s.identity.style=home ? SquadIdentity.Style.SidePart : SquadIdentity.Style.Buzz;
        s.identity.beard=home ? SquadIdentity.Beard.Shadow : SquadIdentity.Beard.ShortBoxed;
        SetupRig(80+team,home,false,0,false,s.shinOffset);
        try
        {
            yield return null;
            foreach (var part in SerranoParts(s, false, true)) yield return part;
        }
        finally { Destroy(s); }
        studioProperties.SetFloat("_Coach",1);
        hips.localPosition=new Vector3(home ? -.024f : .024f,.931f,0);
        for(int i=0;i<2;i++)
        {
            int side=2*i-1;
            var ankle=new Vector3(side*.176f,-HeelStud.y,side*(home ? .087f : -.061f));
            SolveLegAim(i,ankle,Quaternion.Euler(0,side*12,0),new Vector3(side*.2f,0,1));
        }
    }

    internal void SetCoachCrest(bool home)
    {
        var crest = AthleteAppearance.CrestTexture(home);
        if (crest) studioProperties.SetTexture("_ClubCrest", crest);
    }

    internal void CoachFromTouchline(int team,Vector3 ball,float seconds)
    {
        wind=startWind+seconds*1.48f;
        float shift=Mathf.Sin(wind*.52f);
        var local=transform.InverseTransformPoint(ball);
        float yaw=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-63,63);
        float lean=3.5f+1.6f*shift+.55f*Mathf.Sin(wind);
        chest.localRotation=Quaternion.Euler(lean,yaw*.25f,(team==0 ? 2 : -2)+1.4f*shift);
        neck.localRotation=Quaternion.Euler(2-lean+2*Mathf.Sin(wind*.7f),yaw*.72f+3*shift,-shift);
        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            // One manager watches with hands behind his back. The other
            // intermittently opens a hand towards the passing lane.
            float signal=team==1 && i==0 ? Ease(.34f,.93f,Mathf.Sin(seconds*.95f)) : 0;
            var rest=team==0 ? new Vector3(side*.068f,.047f+side*.022f,-.197f) :
                new Vector3(side*.237f,-.076f,.088f);
            var wrist=Vector3.Lerp(rest,new Vector3(-.32f,.32f,.425f),signal);
            wrist=transform.InverseTransformPoint(chest.TransformPoint(wrist));
            var fingers=team==0 ? new Vector3(-side,-.16f,.12f) :
                Vector3.Lerp(new Vector3(-side*.08f,-1,.14f),new Vector3(-.23f,.22f,1),signal);
            var pole=team==0 ? new Vector3(side*1.35f,.2f,-1) : new Vector3(side*.47f,-.6f,-1);
            ReachWithArm(i,wrist,pole,fingers.normalized,1);
            handMotion[i].Step(arms[i].end,side,.2f,0,.52f-.4f*signal,.32f,true,0);
        }
        worldBall=ball;
        ballAvailable=true;
        SetEyeBlink();
        UpdateStudioFace(true,0);
        skinRenderer.SetPropertyBlock(studioProperties);
    }
}
