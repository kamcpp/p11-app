using UnityEngine;

public sealed partial class FootballerVisual
{
    MatchFeed.TackleLoss tackleLoss;
    int tackleLossTick=-1;
    bool lostToSlide;
    float hopSpeed, slideLift;
    bool InterruptedReception => !lostToSlide && cue==MatchFeed.ContactKind.Touch && receiving;
    Vector3 tackleLossDirection;
    float tackleLossSide, tackleLossWeight, tackleCheckStep, tackleLossAge;

    Vector3 TackleLossShift(bool reset)
    {
        if(reset) tackleLossTick=-1;
        slideLift=tackleLossWeight=tackleCheckStep=0f;
        if(keeper || official || !tackleLoss.valid) return Vector3.zero;
        if(tackleLossTick!=tackleLoss.tick)
        {
            tackleLossTick=tackleLoss.tick;
            hopSpeed=lostToSlide ? Ease(1.7f,4.2f,move) : 0f;
            var contact=tackleLoss.point-transform.position;
            contact.y=0f;
            tackleLossDirection=contact.sqrMagnitude>.0025f ? contact.normalized : transform.forward;
        }

        // The carrier checks their weight as the ball goes. A new touch or
        // release has priority if they recover it during the next stride.
        float age=tackleLossAge=tackleLoss.age;
        float room=(1f-Mathf.Max(tackleBrace,Mathf.Max(shotWeight,passWeight))) * (1f-cushionWeight);
        float load=Ease(.006f,.105f,age)*(1f-Ease(.123f,.392f,age))*room;
        tackleLossWeight=load*Mathf.Lerp(.72f,1f,Ease(.6f,4.6f,move));
        tackleCheckStep=Ease(.034f,.108f,age)*(1f-Ease(.135f,.258f,age))*room;
        // Let a runner clear the sliding leg before bringing the foot down.
        // With a standing challenge the receiver instead needs a short catch step.
        if(lostToSlide)
        {
            tackleCheckStep=Ease(0f,.066f,age)*(1f-Ease(.154f,.28f,age))*room;
            // Keep the takeoff speed fixed through the flight. The last
            // support foot leaves after contact and returns on the next step.
            if(!AtlasFootwork && !ReactingToFoul && slideWeight<.01f && !wallMember)
            {
                float duration=Mathf.Lerp(.21f,.357f,hopSpeed);
                float t=Mathf.Clamp(age-.045f,0f,duration);
                slideLift=.5f*9.81f*t*(duration-t)*hopSpeed*room;
            }
        }
        tackleLossSide=Mathf.Clamp(Vector3.Dot(transform.right,tackleLossDirection)*1.6f,-1f,1f);
        float catchWeight=Ease(.076f,.196f,age)*(1f-Ease(.216f,.40f,age))*room;
        return new Vector3(-.047f*tackleLossSide,-.039f,-.034f)*tackleLossWeight+
            new Vector3(.025f*tackleLossSide,-.020f,.031f)*catchWeight;
    }

    void PoseTackleLossUpperBody()
    {
        float recover=Ease(.072f,.23f,tackleLossAge);
        float recoil=InterruptedReception ? 6f : -11f;
        var ribs=Quaternion.Euler(Mathf.Lerp(recoil,9f,recover),
            tackleLossSide*Mathf.Lerp(-9f,7f,recover),tackleLossSide*Mathf.Lerp(12f,-4f,recover));
        chest.localRotation*=Quaternion.Slerp(Quaternion.identity,ribs,tackleLossWeight);
        neck.localRotation*=Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(ribs),.68f*tackleLossWeight);
        head.localRotation*=Quaternion.Euler(4f*tackleLossWeight,11f*tackleLossSide*tackleLossWeight,0f);
    }

    void PoseTackleLossStep(int foot)
    {
        // Shorten only an airborne step. The ordinary plant retains its mark,
        // and the player continues on the controller's ground trajectory.
        ref var goal=ref legGoals[foot];
        float swing=Ease(.018f,.123f,goal.ankle.y-goal.floorY);
        float side=foot*2-1;
        float near=.5f+.5f*side*tackleLossSide;
        float weight=tackleCheckStep*swing;
        if(InterruptedReception && foot==strikingSide)
        {
            // Recover under the moving hip. Keep the standing foot on its
            // toe until the receiving boot starts taking the load again.
            float catchStep=weight*Ease(.046f,.134f,tackleLossAge);
            var step=goal.ankle;
            float forward=Mathf.Lerp(.04f,.22f,Ease(.09f,.285f,tackleLossAge));
            step.z=Mathf.Lerp(step.z,Mathf.Max(step.z,forward),catchStep);
            step.y=Mathf.Lerp(step.y,-BootSoleHeight(goal.boot)/scale+.018f,.62f*catchStep);
            var hip=transform.InverseTransformPoint(legs[foot].upper.position);
            if(StepClearance(foot,hip,step,goal.boot)>0f) goal.ankle=step;
            return;
        }
        if(lostToSlide)
        {
            var hip=transform.InverseTransformPoint(legs[foot].upper.position);
            // Set a minimum clearance rather than adding lift to the last
            // corrected pose. Carry the knee forward over the obstacle.
            var over=goal.ankle;
            over.y=Mathf.Lerp(over.y,Mathf.Max(over.y,.46f),weight);
            over.z=Mathf.Lerp(over.z,Mathf.Max(over.z,-.17f),.65f*weight);
            over.x=Mathf.Lerp(over.x,side*.18f,.40f*weight);
            if(StepClearance(foot,hip,over,goal.boot)>0f) goal.ankle=over;
            return;
        }
        goal.ankle-=localTravel*(weight*Mathf.Lerp(.049f,.096f,near));
        goal.ankle.x+=side*.035f*(1f-near)*weight;
        goal.ankle.y+=weight*Ease(1.7f,4f,move)*Mathf.Lerp(.055f,.16f,near);
    }

    void PoseTackleLossArm(int armIndex)
    {
        float side=armIndex*2-1;
        // The ball can go one way as the opponent crosses the other.
        // Fold the arm facing the opponent and extend the free arm.
        float brace=Mathf.Lerp(tackleLossSide,pressureSide,Ease(.12f,.58f,Mathf.Abs(pressureSide)));
        float near=.5f+.5f*side*brace;
        // The elbow on the contact side folds first. Delay the free hand
        // slightly so it catches the recoil after the torso starts to turn.
        float lag=.036f*(1f-near);
        float sweep=Ease(.047f,.247f,tackleLossAge-lag);
        float catchWeight=tackleLossWeight*Ease(0f,.10f,tackleLossAge-lag);
        var start=CurrentArmPose(armIndex);
        var wrist=hips.localPosition+new Vector3(side*Mathf.Lerp(.64f,.22f,near),
            Mathf.Lerp(.28f,.09f,sweep)+.11f*near,
            Mathf.Lerp(.16f,-.15f,sweep)+.23f*near);
        if(lostToSlide)
        {
            wrist.y+=.135f*(1f-near)*(1f-sweep)+slideLift*.48f*(1f-near);
            wrist.x+=side*slideLift*.55f*(1f-near);
        }
        var elbow=new Vector3(side*.82f,-.64f,-.45f).normalized;
        var hand=new Vector3(-side*.24f,-.41f,.88f).normalized;
        wrist=Vector3.Lerp(start.wrist,wrist,catchWeight);
        if(lostToSlide)
        {
            // Fold the elbow progressively as the hand comes up. A straight
            // interpolation of the wrist collapses the forearm too quickly.
            var shoulder=transform.InverseTransformPoint(arms[armIndex].upper.position);
            float bend=Mathf.Lerp(55f,136f,Ease(.012f,.19f,tackleLossAge));
            float reach=Mathf.Sqrt(upperArmLength*upperArmLength+forearmLength*forearmLength+
                2f*upperArmLength*forearmLength*Mathf.Cos(bend*Mathf.Deg2Rad));
            var delta=wrist-shoulder;
            if(delta.magnitude<reach) wrist=shoulder+delta.normalized*reach;
        }
        ReachWithArm(armIndex,wrist,
            Vector3.Slerp(start.elbow.normalized,elbow,catchWeight),
            Vector3.Slerp(start.fingers,hand,catchWeight),1f,keepTwist:true);
    }
}
