using UnityEngine;

public sealed partial class FootballerVisual
{
    MatchFeed.TackleLoss tackleLoss;
    int tackleLossTick=-1;
    Vector3 tackleLossDirection;
    float tackleLossSide, tackleLossWeight, tackleCheckStep, tackleLossAge;

    Vector3 TackleLossShift(bool reset)
    {
        if(reset) tackleLossTick=-1;
        tackleLossWeight=tackleCheckStep=0f;
        if(keeper || official || !tackleLoss.valid) return Vector3.zero;
        if(tackleLossTick!=tackleLoss.tick)
        {
            tackleLossTick=tackleLoss.tick;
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
        tackleLossSide=Mathf.Clamp(Vector3.Dot(transform.right,tackleLossDirection)*1.6f,-1f,1f);
        float catchWeight=Ease(.076f,.196f,age)*(1f-Ease(.216f,.40f,age))*room;
        return new Vector3(-.047f*tackleLossSide,-.039f,-.034f)*tackleLossWeight+
            new Vector3(.025f*tackleLossSide,-.020f,.031f)*catchWeight;
    }

    void PoseTackleLossUpperBody()
    {
        float recover=Ease(.072f,.23f,tackleLossAge);
        var ribs=Quaternion.Euler(Mathf.Lerp(-11f,9f,recover),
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
        goal.ankle-=localTravel*(weight*Mathf.Lerp(.049f,.096f,near));
        goal.ankle.x+=side*.035f*(1f-near)*weight;
    }

    void PoseTackleLossArm(int armIndex)
    {
        float side=armIndex*2-1;
        float near=.5f+.5f*side*tackleLossSide;
        float sweep=Ease(.047f,.223f,tackleLossAge);
        var start=CurrentArmPose(armIndex);
        var wrist=hips.localPosition+new Vector3(side*Mathf.Lerp(.40f,.26f,near),
            Mathf.Lerp(.19f,.04f,sweep)+.065f*near,
            Mathf.Lerp(.18f,-.12f,sweep)+.16f*near);
        var elbow=new Vector3(side*.82f,-.64f,-.45f).normalized;
        var hand=new Vector3(-side*.24f,-.41f,.88f).normalized;
        ReachWithArm(armIndex,Vector3.Lerp(start.wrist,wrist,tackleLossWeight),
            Vector3.Slerp(start.elbow.normalized,elbow,tackleLossWeight),
            Vector3.Slerp(start.fingers,hand,tackleLossWeight),1f);
    }
}
