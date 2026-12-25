using UnityEngine;

public sealed partial class FootballerVisual
{
    bool daylightPose;
    Quaternion baseSpine,baseNeck,baseHead;
    readonly Quaternion[] baseShoulder=new Quaternion[2],baseElbow=new Quaternion[2];

    // Apply after the match pose, including when a paused frame changes look.
    // Leave the pelvis, legs and stud contacts completely in the stride solver.
    internal void SetDaylightPosture(bool enabled)
    {
        if(daylightPose==enabled) return;
        if(!enabled)
        {
            chest.localRotation=baseSpine;
            neck.localRotation=baseNeck;
            head.localRotation=baseHead;
            for(int i=0;i<2;i++)
            {
                arms[i].upper.localRotation=baseShoulder[i];
                arms[i].lower.localRotation=baseElbow[i];
            }
            daylightPose=false;
            return;
        }
        if(!serranoRig || keeper || !ballAvailable || preparing || ReactingToFoul ||
           cue==MatchFeed.ContactKind.ThrowSetup || cue==MatchFeed.ContactKind.ThrowIn) return;
        // Yield to authored tackles, contacts and sprint capture.
        float weight=(1-MocapPoseWeight)*(1-Ease(2.6f,5.5f,move))*
            (1-Ease(0,.35f,slideWeight+tackleWeight+tackleRecovery+tackleLossWeight+
                tackleBrace+shotWeight+passWeight+cushionWeight+shield+press));
        if(weight<.001f) return;
        daylightPose=true;
        baseSpine=chest.localRotation;
        baseNeck=neck.localRotation;
        baseHead=head.localRotation;
        var target=transform.InverseTransformPoint(worldBall);
        float facePlay=Mathf.Clamp(Mathf.Atan2(target.x,Mathf.Max(1f,target.z))*Mathf.Rad2Deg,-50,50);
        float quiet=1-Ease(.3f,2.4f,move);
        float loadSide=Mathf.Clamp((legs[1].end.position.y-legs[0].end.position.y)*8,-1,1);
        float settle=quiet*(.63f*Mathf.Sin(startWind)+.37f*Mathf.Sin(wind*.52f));
        float roll=weight*(2.9f*loadSide+3.1f*settle);
        float pitch=weight*(8f+1.6f*Mathf.Cos(startWind)+.85f*Mathf.Sin(wind))*(1-.65f*attention);
        float twist=weight*(.14f*facePlay+4*settle);
        chest.localRotation*=Quaternion.Euler(pitch,twist,roll);
        neck.localRotation*=Quaternion.Euler(-.62f*pitch,-twist*.6f,-.79f*roll);
        // Keep the eyes on play without pulling the head around behind the neck.
        var gaze=head.InverseTransformDirection(worldBall-head.position);
        float watch=weight*Ease(0,.55f,gaze.normalized.z);
        head.localRotation*=Quaternion.Euler(Mathf.Clamp(-gaze.normalized.y*24,-8,9)*watch,
            Mathf.Clamp(gaze.normalized.x*25,-14,14)*watch,-settle*2);
        for(int i=0;i<2;i++)
        {
            var arm=arms[i];
            baseShoulder[i]=arm.upper.localRotation;
            baseElbow[i]=arm.lower.localRotation;
            float side=2*i-1;
            float flex=quiet*weight*(20+side*10*Mathf.Sin(startWind+wind*.31f));
            arm.upper.localRotation*=Quaternion.Euler(.32f*flex-.85f*pitch,0,side*(1.4f*weight+.11f*flex));
            arm.lower.localRotation*=Quaternion.Euler(-flex,0,0);
        }
    }
}
