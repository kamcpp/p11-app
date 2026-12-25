using UnityEngine;

public sealed partial class FootballerVisual
{
    // Match the victim's recovery interval in the outdoor restart motor.
    const float FoulRecoverySeconds = 1.65f;
    public static bool ShowingFoulFall(MatchFeed.RestartState restart) =>
        restart.Active && restart.cause==MatchFeed.RestartCause.ContactFoul &&
        restart.age<FoulRecoverySeconds && !(restart.setup && restart.kind==MatchFeed.RestartKind.Penalty);

    int foulTick = -1;
    float foulAge, foulSide, foulMomentum;
    Quaternion foulFacing;
    Vector3 foulMark;
    bool foulHasStride, clearingFoulMark;
    readonly (Vector3 ankle, Quaternion boot, Vector3 knee)[] foulStride =
        new (Vector3, Quaternion, Vector3)[2];
    readonly (Vector3 wrist, Vector3 elbow, Vector3 fingers)[] foulHands =
        new (Vector3, Vector3, Vector3)[2];
    bool ReactingToFoul => foulTick >= 0;

    void ReadFoul(MatchFeed.Frame frame,int index)
    {
        var restart=frame.restart;
        clearingFoulMark=restart.kind==MatchFeed.RestartKind.Direct && restart.setup &&
            restart.cause==MatchFeed.RestartCause.ContactFoul && restart.victim==index;
        if(!ShowingFoulFall(restart) || restart.victim!=index)
        {
            foulTick=-1;
            return;
        }

        if(foulTick!=restart.tick || restart.age<foulAge)
        {
            var victim=frame.players[index];
            // Start the trip from the visible stride, before a lost possession
            // clears the running and ball-contact targets.
            foulHasStride=posed && restart.age<.12f && (transform.position-victim.position).sqrMagnitude<.64f;
            if(foulHasStride)
            {
                for(int i=0;i<2;i++)
                {
                    foulHands[i]=CurrentArmPose(i);
                    var leg=legs[i];
                    var bend=Vector3.ProjectOnPlane(leg.lower.position-leg.upper.position,
                        leg.end.position-leg.upper.position);
                    foulStride[i]=(leg.end.position,leg.end.rotation,bend.normalized);
                }
            }
            Vector3 forward=Vector3.ProjectOnPlane(victim.facing,Vector3.up);
            if(forward.sqrMagnitude<.001f) forward=transform.forward;
            var travel=Vector3.ProjectOnPlane(victim.velocity,Vector3.up);
            foulMomentum=Ease(.6f,4.2f,travel.magnitude);
            Vector3 away=restart.offender>=0 && restart.offender<frame.players.Length ?
                restart.point-frame.players[restart.offender].position : Vector3.zero;
            away.y=0f;
            // Keep the direction of travel through the stumble. A side hit
            // puts more load on one arm without spinning the whole body.
            Vector3 lane=Vector3.RotateTowards(forward.normalized,travel.normalized,.85f*foulMomentum,0f);
            float side=Vector3.Dot(away,Vector3.Cross(Vector3.up,lane));
            foulSide=Mathf.Abs(side)>.045f ? Mathf.Sign(side) : (strikingSide==0?-1f:1f);
            foulFacing=Quaternion.LookRotation(lane+away.normalized*.24f,Vector3.up);
        }
        foulTick=restart.tick;
        foulAge=restart.age;
        foulMark=restart.point;
    }

    void PoseFoulFall()
    {
        if(!ReactingToFoul) return;
        float age=foulAge;
        float finish=Ease(1.34f,FoulRecoverySeconds,age);
        float weight=Ease(0f,.31f,age)*(1f-finish);
        bool tripping=foulHasStride && age<.31f;
        if(weight<=.001f && (!foulHasStride || finish>0f)) return;
        Quaternion fromWorld=Quaternion.Inverse(transform.rotation);
        Quaternion direction=fromWorld*foulFacing;
        var leftAnkle=transform.InverseTransformPoint(legs[0].end.position);
        var rightAnkle=transform.InverseTransformPoint(legs[1].end.position);
        var leftHand=tripping?foulHands[0]:CurrentArmPose(0);
        var rightHand=tripping?foulHands[1]:CurrentArmPose(1);
        Vector3 mark=Quaternion.Inverse(foulFacing)*(foulMark-transform.position)/scale;
        Quaternion leftBoot=fromWorld*legs[0].end.rotation;
        Quaternion rightBoot=fromWorld*legs[1].end.rotation;

        // The knees give way first. The hands catch the upper body, the
        // elbows absorb the impact, then the hips come over the planted boot.
        float drop=Ease(0f,.48f,age);
        float catchBody=Ease(.03f,.505f,age);
        float compress=Ease(.37f,.52f,age)*(1f-Ease(.52f,.72f,age));
        float press=Ease(.62f,.98f,age);
        float kneel=Ease(.72f,1.10f,age);
        float rise=Ease(1.09f,1.58f,age);
        float upright=Ease(1.24f,1.62f,age);
        // At walking speed the knees take more of the load. A running
        // trip carries the chest farther forward and down onto the arms.
        float checkedFall=(1f-foulMomentum)*drop*(1f-kneel);
        float kneelingCatch=(1f-foulMomentum)*Ease(.07f,.42f,age)*(1f-Ease(.73f,1.10f,age));
        float shift=foulSide*(.045f+.064f*drop-.135f*kneel)*(1f-rise);
        float height=.925f-.68f*drop-.045f*compress+.27f*kneel+.404f*rise+.155f*checkedFall;
        float travel=(.195f+.07f*foulMomentum)*drop-.32f*kneel+.14f*rise-.083f*checkedFall;
        float bank=foulSide*(7f+10f*catchBody+7f*compress-12f*press)*(1f-rise);
        var pelvis=direction*Quaternion.Euler(12f+41f*drop-25f*kneel-20f*rise,0f,-bank*.68f);
        var torso=direction*Quaternion.Euler(13f+62f*catchBody+6f*compress-25f*checkedFall-34f*press-32f*upright,
            -foulSide*(9f*(1f-rise)+14f*kneelingCatch),-bank-foulSide*12f*kneelingCatch);
        Quaternion originalTorso=hips.localRotation*chest.localRotation;
        hips.localPosition=Vector3.Lerp(hips.localPosition,direction*new Vector3(shift,height,travel),weight);
        hips.localRotation=Quaternion.Slerp(hips.localRotation,pelvis,weight);
        chest.localRotation=Quaternion.Inverse(hips.localRotation)*Quaternion.Slerp(originalTorso,torso,weight);
        neck.localRotation=Quaternion.Slerp(neck.localRotation,Quaternion.Euler(-17f*catchBody+12f*compress,
            foulSide*10f,bank*.55f),weight);
        head.localRotation=Quaternion.Slerp(head.localRotation,Quaternion.Euler(7f*compress,0f,bank*.28f),weight);

        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            bool support=side==foulSide;
            // Leave one shin down while the other boot steps out and forward.
            float step=support ? Ease(1.15f,1.51f,age) : Ease(.705f,1.145f,age);
            float swing=Mathf.Sin(Mathf.PI*step);
            float fold=Ease(.63f,1.04f,age);
            float trailing=(support ? -.632f : -.56f)+.07f*foulMomentum;
            float depth=Mathf.Lerp(trailing,-.56f,fold);
            float toe=Ease(.08f,.40f,age)*(1f-(support ? step : Ease(.72f,.98f,age)));
            var sole=direction*Quaternion.Euler(70f*toe,side*(7f+12f*toe),side*5f*toe);
            var start=tripping ? transform.InverseTransformPoint(foulStride[i].ankle) :
                (i==0?leftAnkle:rightAnkle);
            var prior=tripping ? fromWorld*foulStride[i].boot : (i==0?leftBoot:rightBoot);
            var boot=Quaternion.Slerp(prior,sole,weight);
            var target=new Vector3(side*(.15f+.105f*swing),.092f+.12f*toe+.04f*swing,
                Mathf.Lerp(depth,support?-.12f:.175f,step));
            // The ball returns to the foul spot during the get-up. Leave
            // room beside it when planting a boot close to that mark.
            float nearMark=1f-Ease(.13f,.34f,Mathf.Max(Mathf.Abs(target.z-mark.z),Mathf.Abs(target.x-mark.x)));
            if(support) nearMark=Mathf.Max(nearMark,1f-Ease(.16f,.45f,mark.magnitude));
            float widen=Mathf.Clamp(.235f-side*(target.x-mark.x),0f,.16f);
            target.x+=side*widen*nearMark*Ease(.35f,.78f,age);
            var ankle=Vector3.Lerp(start,direction*target,weight);
            ankle.y=Mathf.Max(ankle.y,-BootSoleHeight(boot)/scale);
            var hip=transform.InverseTransformPoint(legs[i].upper.position);
            Vector3 axis=ankle-hip;
            // Keep a little flex as the rear boot is pulled out of the
            // stride. A fully locked knee snaps as the hip passes over it.
            float flex=Ease(.02f,.19f,age)*(1f-Ease(.33f,.49f,age));
            axis=Vector3.ClampMagnitude(axis,femur+tibia-.032f*flex);
            ankle=hip+axis;
            var knee=Vector3.Cross(axis,direction*Vector3.right).normalized+
                direction*Vector3.right*(side*(.10f+.46f*swing));
            if(tripping) knee=Vector3.Slerp(fromWorld*foulStride[i].knee,knee,weight);
            SolveLegAim(i,ankle,boot,knee);

            float reach=Ease(.01f,support?.355f:.408f,age);
            float release=Ease(support?.82f:.67f,support?1.22f:1.04f,age);
            var brace=new Vector3(side*.31f+foulSide*.085f,.046f,
                (support?.73f:.62f)+.15f*foulMomentum);
            // A checked stride can be caught on one hand and a knee.
            // Let the free arm balance the roll instead of planting both
            // palms in unison on every trip.
            if(!support)
                brace=Vector3.Lerp(brace,new Vector3(side*.53f,.52f,.25f),kneelingCatch);
            var hand=i==0?leftHand:rightHand;
            var recovery=new Vector3(side*.36f,(support?.45f:.54f)+.25f*rise,.28f-.19f*rise);
            var wrist=Vector3.Lerp(hand.wrist,direction*Vector3.Lerp(brace,recovery,release),reach*(1f-finish));
            var elbow=direction*new Vector3(side*.68f,.12f,-.87f);
            var palmAxis=Vector3.Lerp(new Vector3(side*.24f,.045f,1f),
                new Vector3(side*.32f,-.79f,.50f),support?0f:kneelingCatch);
            var fingers=direction*Vector3.Lerp(palmAxis,new Vector3(side*.15f,-.92f,.40f),release).normalized;
            ReachWithArm(i,wrist,Vector3.Lerp(hand.elbow,elbow,weight),
                Vector3.Slerp(hand.fingers,fingers,weight),1f,.073f);
            PlantPalm(i,fingers,reach*(1f-release)*(support?1f:1f-kneelingCatch));
        }
    }

    // Once the player stands, the next stride can pass straight over
    // the stationary ball. Give the supporting foot space to either side
    // and lift a crossing boot clear of the ball.
    Vector3 ClearFoulMark(int i,Vector3 ankle,Quaternion boot)
    {
        Vector3 ball=transform.InverseTransformPoint(worldBall);
        if((ankle-ball).sqrMagnitude>.43f*.43f) return ankle;
        // Push away from the ball on the nearest side of the shoe,
        // even after the player has turned to walk past it.
        Vector3 axis=boot*Vector3.forward;
        Vector3 nearest=ankle+axis*Mathf.Clamp(Vector3.Dot(ball-ankle,axis),-.055f,.16f);
        Vector3 outside=Vector3.ProjectOnPlane(nearest-ball,Vector3.up);
        float sole=ankle.y+BootSoleHeight(boot)/scale;
        float crossing=Mathf.Max(Ease(.005f,.08f,sole),1f-Ease(.025f,.105f,outside.magnitude));
        // Swing in a continuous arc. Switching between a lateral step
        // and a vertical lift at the top of the ball makes the ankle pop.
        var away=crossing>=1f ? Vector3.up : Vector3.Slerp(outside.normalized,Vector3.up,crossing);
        var (step,_)=BootBallShift(ankle,ball,boot,i,away,.145f/scale);
        // The leg can be angled behind a planted heel. Reserve room for
        // the lower shin too, which the shoe samples do not cover.
        float behind=Ease(.02f,.14f,Vector3.Dot(ankle-ball,axis));
        float heelRoom=(.225f+.036f*behind)/scale-Vector3.Distance(ball,ankle);
        step=Mathf.Max(step,heelRoom*(1f-crossing));
        return ankle+away*Mathf.Min(.23f,step);
    }

    // The rig curls fingers towards the inside of each wrist. Roll
    // that surface onto the grass, with the thumbs pointing inward.
    void PlantPalm(int i,Vector3 fingers,float weight)
    {
        var palm=Quaternion.LookRotation(Vector3.Cross(Vector3.down,fingers)*(i*2-1),-fingers);
        arms[i].end.rotation=Quaternion.Slerp(arms[i].end.rotation,transform.rotation*palm,weight);
    }

    static Vector3 GroundedBend(Vector3 direction,Vector3 limbAxis,Vector3 center,float radius,float floor)
    {
        if(center.y+direction.y*radius>=floor || radius<.001f) return direction;
        Vector3 up=Vector3.ProjectOnPlane(Vector3.up,limbAxis).normalized;
        if(up.y<.001f) return direction;
        // Keep the bend on its IK circle while choosing the closest joint
        // angle that leaves enough room for the knee or elbow above the turf.
        Vector3 across=Vector3.ProjectOnPlane(direction,up).normalized;
        if(across.sqrMagnitude<.001f) across=Vector3.Cross(limbAxis,up).normalized;
        float lift=Mathf.Clamp((floor-center.y)/(radius*up.y),-1f,1f);
        return across*Mathf.Sqrt(1f-lift*lift)+up*lift;
    }
}
