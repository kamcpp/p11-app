using UnityEngine;

/// <summary>Approaches confirmed receptions from the boot's current world pose.</summary>
public sealed partial class FootballerVisual
{
    const float SprintReceptionPitch=-8f;
    const float SprintReceptionRelease=.19f;
    const float SprintTapTravel=.105f;
    const float SprintTapThrough=.10f;
    MatchFeed.TouchPreview sprintPreview;
    bool sprintControlPreview, sprintControl;
    float sprintPitch, sprintStretch;
    readonly Vector3[] sprintLastAnkles = new Vector3[2], sprintAnkles = new Vector3[2];
    readonly float[] sprintYaws = new float[2];
    Vector3 sprintStart, sprintTangent, sprintTarget, sprintLane;
    float sprintTime, sprintDuration, sprintStartYaw, sprintTargetYaw, sprintStartPitch, sprintStepSeconds;
    int sprintFoot=-1, sprintEvent=-1;

    void ReadSprintTouch(MatchFeed.TouchPreview preview,bool control)
    {
        if (keeper || official) return;
        sprintPreview=preview;
        sprintControlPreview=control;
        for(int i=0;i<2;i++)
        {
            sprintLastAnkles[i]=sprintAnkles[i];
            sprintAnkles[i]=legs[i].end.position;
            sprintYaws[i]=Mathf.Atan2(legs[i].end.forward.x,legs[i].end.forward.z)*Mathf.Rad2Deg;
        }
    }

    void PrepareSprintTouch(Vector3 velocity,float cadence,float dt,bool reset)
    {
        sprintStepSeconds=dt;
        if(dt<=0) return;
        if(reset || official || keeper)
        {
            sprintFoot=sprintEvent=-1;
            return;
        }

        bool continuing=false;
        if(sprintFoot>=0)
        {
            sprintTime+=dt;
            float age=sprintTime-sprintDuration;
            if(age>SprintReceptionRelease)
                sprintFoot=-1;
            else if(age<.020f || sprintPreview.tick==sprintEvent ||
                    (!sprintControl && (age<.064f || sprintPreview.tick-sprintEvent<6)))
                return;
            else continuing=true;
        }

        float remaining=sprintPreview.remaining;
        bool control=sprintControlPreview;
        // A knock-on preview can arrive before an already committed tap.
        // Let that contact finish, then start the next swing from its exit.
        if(!AtlasFootwork && !control && dribbleTap.valid && !dribbleTap.knockOn &&
            dribbleTap.strength>.25f && dribbleTap.tick+3<=sprintPreview.tick &&
            dribbleTap.Age(matchSampleTime)<=.001f) return;
        float limit=control?.405f:.23f;
        // Leave the running gait in charge until the final step. The feed can
        // see successive close-control touches before the first step has landed.
        if(!control && (remaining>.21f || (sprintEvent>=0 && sprintPreview.tick-sprintEvent<6)))
            return;
        float lead=control && AtlasFootwork ? .108f : Mathf.Max(.062f,.108f-dt);
        if(!ballAvailable || preparing || (strikeTime<(control?.12f:.19f) && !continuing) ||
            sprintPreview.tick<=sprintEvent || remaining<(continuing?.071f:lead) || sprintPreview.point.y>limit)
            return;
        var travel=sprintPreview.playerVelocity.normalized;
        if(control && sprintPreview.playerVelocity.sqrMagnitude<.49f) travel=transform.forward;
        if(!control && Vector3.Dot(velocity.normalized,travel)<.76f) return;

        var lane=sprintPreview.point-sprintPreview.playerPosition;
        lane.y=0;
        float distance=lane.magnitude;
        if(distance<(control?.11f:.39f) || distance>(control?1.30f:1.23f) ||
            (!control && Vector3.Dot(lane,travel)<.036f)) return;
        // Load the last step of a stretched trap, leaving the previous
        // stride free until the receiving boot needs to swing.
        float stretch=control?Ease(.88f,1.16f,distance/scale):0f;
        if(remaining>Mathf.Lerp(.39f,.21f,stretch)) return;
        sprintLane=lane/distance;
        sprintStretch=stretch;

        var right=Vector3.Cross(Vector3.up,control?transform.forward:travel);
        float lateral=Vector3.Dot(right,lane);
        float toward=Mathf.Atan2(sprintLane.x,sprintLane.z)*Mathf.Rad2Deg;
        float expected=control?yaw:Mathf.Atan2(travel.x,travel.z)*Mathf.Rad2Deg;
        float bias=control?.095f:.13f;
        if(!continuing || !control || Mathf.Abs(lateral)>.23f)
        {
            if(Mathf.Abs(lateral)>bias) sprintFoot=lateral<0?0:1;
            else if(!control)
            {
                // For a centered ball, let the foot expected to bear weight at
                // contact keep its step and use the other boot for the touch.
                float atTouch=Mathf.Repeat(phase+cadence*remaining-.14f,1f);
                sprintFoot=atTouch<.25f || atTouch>=.75f ? 1 : 0;
            }
            else sprintFoot=(sprintAnkles[0]-sprintPreview.point).sqrMagnitude<
                (sprintAnkles[1]-sprintPreview.point).sqrMagnitude?0:1;
        }
        int side=sprintFoot*2-1;
        sprintControl=control;
        sprintPitch=control?Mathf.Lerp(SprintReceptionPitch,-14f,Ease(.16f,.39f,sprintPreview.point.y)):SprintReceptionPitch;
        float opening=control?Mathf.Lerp(31f,14f,Ease(38f,108f,Mathf.Abs(Mathf.DeltaAngle(expected,toward)))):24f;
        sprintTargetYaw=expected+Mathf.Clamp(Mathf.DeltaAngle(expected,toward),-63f,63f)+side*opening;
        Vector3 ball=transform.InverseTransformPoint(sprintPreview.point);
        var localLane=transform.InverseTransformDirection(sprintLane);
        Vector3 futureRoot=transform.InverseTransformPoint(sprintPreview.playerPosition);
        Vector3 hip=transform.InverseTransformPoint(legs[sprintFoot].upper.position)+futureRoot;
        float localYaw=Mathf.DeltaAngle(yaw,sprintTargetYaw);
        var ankle=InstepAnkle(ball,localLane,localYaw,sprintPitch,side);
        if(control)
            ankle=FitKickReach(ankle,ball,localLane,localYaw,sprintPitch,side,hip,Femur+Tibia-.018f);
        else if ((ankle-hip).sqrMagnitude > .79f*.79f)
        {
            float forwardYaw=Mathf.DeltaAngle(yaw,toward+side*7f);
            var toe=InstepAnkle(ball,localLane,forwardYaw,SprintReceptionPitch,side,.029f);
            if(ContactGap(hip,toe,ball,forwardYaw,SprintReceptionPitch,side) <
               ContactGap(hip,ankle,ball,localYaw,SprintReceptionPitch,side))
            {
                ankle=toe;
                sprintTargetYaw=yaw+forwardYaw;
            }
        }
        sprintTarget=transform.TransformPoint(ankle+Vector3.up*BootRock(sprintPitch));
        sprintStart=sprintAnkles[sprintFoot];
        sprintStartYaw=sprintYaws[sprintFoot];
        sprintStartPitch=-Mathf.Asin(legs[sprintFoot].end.forward.y)*Mathf.Rad2Deg;
        // sprintStart was sampled before the root advanced. Include that
        // step in the approach rather than freezing the ankle for a frame.
        sprintDuration=remaining+dt;
        sprintTime=dt;
        sprintEvent=sprintPreview.tick;
        sprintTangent=Vector3.ClampMagnitude((sprintStart-sprintLastAnkles[sprintFoot])/Mathf.Max(.008f,dt),11f);
        if(sprintStart.y<.13f) sprintTangent.y=Mathf.Max(0,sprintTangent.y);
        // A planted boot waits at its mark instead of extrapolating a stance slide.
        if(sprintStart.y<.13f && sprintTangent.sqrMagnitude<4f) sprintTangent=Vector3.zero;
    }

    float SprintTouchHandoff()
    {
        if(sprintFoot<0) return 0f;
        if(preparing)
        {
            // Let the current touch finish before the next release takes the
            // leg. Both are timed by the feed even when their windows overlap.
            if(AtlasFootwork) return 0f;
            // A one-touch release can start loading before the receipt.
            // Carry the trap into that load and yield to the kick by launch.
            if(sprintControl)
            {
                float untilTouch=sprintDuration-sprintTime;
                return Ease(.006f,.075f,plannedIn)*(1f-Ease(0f,.075f,-untilTouch));
            }
            return Ease(.006f,.145f,plannedIn);
        }
        return shotWeight<=.001f && passWeight<=.001f ? 1f : 0f;
    }

    bool SprintTouchActive=>SprintTouchHandoff()>.001f;

    Vector3 SprintTouchHipOffset()
    {
        float handoff=SprintTouchHandoff();
        if (handoff<=.001f) return Vector3.zero;
        float age=sprintTime-sprintDuration;
        float load=Ease(-.16f,-.021f,age)*(1-Ease(.024f,.13f,age));
        if(!sprintControl) load*=Ease(0f,.074f,sprintTime);
        // Put the pelvis over the next step so the ankle can reach at contact
        // without drawing the knee straight and lifting the support foot.
        float forward=sprintControl ? .045f+.155f*sprintStretch : .083f;
        float drop=sprintControl ? .039f+.10f*sprintStretch : .065f;
        return (transform.InverseTransformDirection(sprintLane)*forward-Vector3.up*drop)*(load*handoff);
    }

    void PoseSprintTouch(int foot,ref Vector3 goal,ref float footYaw,ref float pitch)
    {
        float handoff=SprintTouchHandoff();
        if(handoff<=.001f) return;
        float age=sprintTime-sprintDuration;
        if(foot!=sprintFoot)
        {
            // A sprint trap can move the next support target in front of a
            // boot which is still behind the hip. Limit that correction to
            // the speed of an ordinary running swing, including the exit.
            float limit=Mathf.Lerp(sprintControl?9.6f:14.3f,sprintControl?18f:26f,
                Ease(.12f,SprintReceptionRelease,age))*sprintStepSeconds;
            Vector3 posed=transform.TransformPoint(goal+Vector3.up*BootRock(pitch));
            Vector3 step=posed-sprintAnkles[foot];
            Vector3 support=transform.InverseTransformPoint(sprintAnkles[foot]+Vector3.ClampMagnitude(step,limit))
                -Vector3.up*BootRock(pitch);
            support.y=Mathf.Max(support.y,Ankle);
            if(sprintControl && contactLocal.y<.50f)
                support=KeepKickBootClear(foot,support,footYaw,pitch);
            goal=Vector3.Lerp(goal,support,handoff);
            return;
        }
        Vector3 position;
        float hold,angle;
        Vector3 tapThrough=sprintControl?Vector3.zero:sprintLane*SprintTapTravel;
        if(age<=0)
        {
            float t=Mathf.Clamp01(sprintTime/sprintDuration);
            float blend=t*t*(3f-2f*t);
            float lift=Mathf.Sin(Mathf.PI*t);
            position=Vector3.Lerp(sprintStart,sprintTarget,blend)+
                sprintTangent*(sprintDuration*t*(1f-t)*(1f-t))+
                Vector3.up*((sprintControl?.081f:.028f)*lift*lift);
            // A running knock-on carries forward through contact. Match the
            // follow-through velocity on arrival at the same contact mark.
            position-=tapThrough*(2f*sprintDuration/SprintTapThrough)*t*t*(1f-t);
            angle=Mathf.LerpAngle(sprintStartYaw,sprintTargetYaw,blend);
            hold=1f;
        }
        else
        {
            float t=Ease(0,.112f,age);
            angle=sprintTargetYaw;
            if(sprintControl)
            {
                position=sprintTarget-sprintLane*(.10f*t)+Vector3.up*(.045f*Mathf.Sin(Mathf.PI*t));
                hold=1f-Ease(.050f,SprintReceptionRelease,age);
            }
            else
            {
                float through=Mathf.Clamp01(age/SprintTapThrough);
                position=sprintTarget+tapThrough*(through*(2f-through))+Vector3.up*(.026f*t);
                hold=1f-Ease(.032f,SprintReceptionRelease,age);
            }
        }
        hold*=handoff;
        float aim=Mathf.DeltaAngle(yaw,angle);
        float contactPitch=sprintPitch;
        if(!sprintControl && age<0f)
            contactPitch=Mathf.Lerp(sprintStartPitch,sprintPitch,Ease(0f,.82f,sprintTime/sprintDuration));
        float toePitch=Mathf.Lerp(pitch,contactPitch,hold);
        Vector3 ankle=transform.InverseTransformPoint(position)-Vector3.up*BootRock(toePitch);
        if(!sprintControl && Mathf.Abs(age)>.001f && contactLocal.y<.25f)
            ankle=ClearSprintTouch(foot,ankle,aim,toePitch);
        goal=Vector3.Lerp(goal,ankle,hold);
        goal.y=Mathf.Max(goal.y,Ankle);
        pitch=toePitch;
        footYaw=Mathf.LerpAngle(footYaw,aim,hold);
        if(sprintControl && Mathf.Abs(age)>.001f && contactLocal.y<.50f)
            goal=KeepKickBootClear(foot,goal,footYaw,pitch);
    }

    Vector3 ClearSprintTouch(int foot,Vector3 ankle,float yaw,float pitch)
    {
        var posed=ankle+Vector3.up*BootRock(pitch);
        var fromBall=posed-contactLocal;
        if(fromBall.sqrMagnitude>.37f*.37f) return ankle;
        var direction=Vector3.ProjectOnPlane(fromBall,Vector3.up).normalized;
        if (direction.sqrMagnitude<.01f) direction=-transform.InverseTransformDirection(sprintLane);
        var rotation=Quaternion.Euler(pitch,yaw,0);
        float radius=.11f/scale;
        float retreat=0, lift=0;
        bool overlap=false;
        foreach(var vertex in bootContactSamples[foot])
        {
            Vector3 point=fromBall+rotation*vertex;
            overlap|=point.sqrMagnitude < radius*radius;
            float along=Vector3.Dot(point,direction);
            float cross=radius*radius-(point.sqrMagnitude-along*along);
            if(cross>0) retreat=Mathf.Max(retreat,Mathf.Sqrt(cross)-along);
            float vertical=radius*radius-(point.x*point.x+point.z*point.z);
            if(vertical>0) lift=Mathf.Max(lift,Mathf.Sqrt(vertical)-point.y);
        }
        if(!overlap) return ankle;
        return retreat<lift*.90f?ankle+direction*Mathf.Min(.13f,retreat)
                                  :ankle+Vector3.up*Mathf.Min(.13f,lift);
    }
}
