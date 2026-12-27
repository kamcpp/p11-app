using UnityEngine;

public sealed partial class FootballerVisual
{
    // Keep the seat and soles fixed in meters even for different player heights.
    // Only the upper body needs solving again as the player follows the ball.
    internal void SitOnBench(int index,bool bib)
    {
        hips.localPosition=new Vector3(0,.532f,.022f)/scale;
        for(int i=0;i<2;i++)
        {
            int side=2*i-1;
            float spread=.17f+.026f*((index+2*i)%4);
            float forward=.349f+.044f*((index*3+i*2)%5);
            var ankle=new Vector3(side*spread,0,forward)/scale;
            ankle.y=-HeelStud.y;
            SolveLegAim(i,ankle,Quaternion.Euler(0,side*(9+index%4*4),0),new Vector3(side*.16f,.45f,1));
        }
        studioProperties.SetFloat("_TrainingBib",bib ? 1 : 0);
    }

    internal void WatchFromBench(int index,Vector3 ball,float seconds)
    {
        float beat=startWind+seconds*(1.21f+.05f*(index%5));
        int pose=index%7;
        float tilt=pose switch { 0=>30, 1=>3, 2=>19, 3=>11, 4=>25, 5=>7, _=>16 };
        var local=transform.InverseTransformPoint(ball);
        float yaw=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-56,56);
        float shift=Mathf.Sin(beat*.34f);
        tilt+=1.3f*Mathf.Sin(beat)+2*shift;
        chest.localRotation=Quaternion.Euler(tilt,.15f*yaw+3*shift,(index%3-1)*3);
        neck.localRotation=Quaternion.Euler(-tilt+3+3*shift,.78f*yaw+6*Mathf.Sin(beat*.6f),-2*shift);
        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            var knee=transform.InverseTransformPoint(legs[i].lower.position);
            bool together=pose==0 || pose==4;
            bool chin=pose==2 && i==(index<7?1:0);
            float reach=pose==1 ? -.175f : pose==5 ? -.12f : -.066f;
            var wrist=together ? new Vector3(side*.076f,knee.y+.087f,pose==0 ? .465f : .385f) :
                knee+new Vector3(side*.012f,.095f,reach);
            var fingers=together ? new Vector3(-side*.36f,-.83f,1) : new Vector3(-side*.15f,-.12f,1);
            if(chin)
            {
                wrist=transform.InverseTransformPoint(head.TransformPoint(.062f*side,-.06f,.135f));
                fingers=new Vector3(-side*.33f,1,-.05f);
            }
            ReachWithArm(i,wrist,new Vector3(side*.52f,-1,chin ? .85f : -.45f),fingers.normalized,1);
            if(!chin && !together) arms[i].end.localRotation*=Quaternion.Euler(0,-side*76f,0);
            if(chin) handMotion[i].Step(arms[i].end,side,.3f,0,1,.85f,true,0);
        }
        worldBall=ball;
        ballAvailable=true;
        wind=beat;
        SetEyeBlink();
        UpdateStudioFace(true,0);
        skinRenderer.SetPropertyBlock(studioProperties);
    }
}
