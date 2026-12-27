using UnityEngine;
using static UnityEngine.Mathf;

internal sealed partial class SerranoMesh
{
    // Rest pose in wrist space. The surface and the joint pivots must use
    // the same curved centerline, including the thumb's opposed direction.
    internal static Vector3 FingerCentre(int side,int f,float t)
    {
        if(f==4) return new Vector3(side*(-.006f-.034f*t),
            -.026f-.069f*t,.024f+.034f*Sin(2.17f*t));
        float length=f==3?.069f:f==1?.094f:.086f;
        float turn=.105f*t+.52f*Max(0,t-.405f)+.32f*Max(0,t-.695f);
        return new Vector3(side*(.004f-length*(.88f+.125f*f)*turn),
            -.079f-length*(t-.21f*Max(0,t-.405f)-.35f*Max(0,t-.695f)),
            .031f-.0205f*f+.002f*t*(1.5f-f));
    }
}

public sealed partial class FootballerVisual
{
    SerranoHand[] handMotion;

    sealed class SerranoHand
    {
        internal readonly Transform[] joints=new Transform[15];
        static readonly string[] names={"Index","Middle","Ring","Little","Thumb"};
        readonly float[] bend=new float[5],tipBend=new float[5];
        readonly Vector3[] endPads=new Vector3[5];
        float swing,grip;

        internal SerranoHand(Transform wrist,int side)
        {
            for(int f=0;f<5;f++)
            {
                Vector3 Centre(float t)=>SerranoMesh.FingerCentre(side,f,t);
                int n=f*3;
                joints[n]=Joint(wrist,names[f],Centre(0));
                joints[n+1]=Joint(joints[n],"Middle",Centre(.405f)-Centre(0));
                joints[n+2]=Joint(joints[n+1],"Tip",Centre(.695f)-Centre(.405f));
                endPads[f]=Centre(.94f)-Centre(.695f);
            }
        }

        internal Vector3 Pad(int finger)=>joints[3*finger+2].TransformPoint(endPads[finger]);

        internal void Step(Transform wrist,int side,float forward,float lift,float active,float run,bool reset,float dt)
        {
            // Derive the trailing motion from the actual arm, including the
            // captured sprint. A cut resets both filters to the new pose.
            swing=reset ? forward : Lerp(swing,forward,Damp(15f,dt));
            float follow=Clamp((forward-swing)*6f,-1,1)*active;
            float rising=Max(Ease(.05f,.28f,forward),Ease(-.015f,.16f,lift));
            float target=active*Lerp(.21f,.98f,run)*(.15f+.85f*rising);
            grip=reset ? target : Lerp(grip,target,Damp(25f,dt));
            wrist.localRotation*=Quaternion.Euler(8f*follow-4f*grip,side*(6f*grip-3f*follow),-side*3f*grip);
            for(int f=0;f<5;f++)
            {
                bool thumb=f==4;
                // The little and ring fingers close more than the index.
                // The thumb settles toward them, with a shorter arc.
                float rate=thumb?14f:22f-2.7f*f;
                float curl=bend[f]=reset ? grip : Lerp(bend[f],grip,Damp(rate,dt));
                float tip=tipBend[f]=reset ? curl : Lerp(tipBend[f],curl,Damp(26f,dt));
                int n=3*f;
                if(thumb)
                {
                    joints[n].localRotation=Quaternion.Euler(18f*curl,side*9f*curl,-side*6f*curl);
                    joints[n+1].localRotation=Quaternion.Euler(9f*tip,0,-side*5f*tip);
                    joints[n+2].localRotation=Quaternion.Euler(6f*tip,0,-side*4f*tip);
                }
                else
                {
                    float arc=-side*(.74f+.14f*f);
                    float fan=(f-1.5f)*(1.5f*active-1.2f*curl);
                    joints[n].localRotation=Quaternion.Euler(fan,0,24f*arc*curl);
                    joints[n+1].localRotation=Quaternion.Euler(0,0,25f*arc*tip);
                    joints[n+2].localRotation=Quaternion.Euler(0,0,12f*arc*tip);
                }
            }
        }
    }

    void PoseSerranoHand(int i,bool reset,float dt)
    {
        var arm=arms[i];
        var reach=transform.InverseTransformVector(arm.end.position-arm.upper.position);
        float lift=transform.InverseTransformVector(arm.end.position-hips.position).y;
        float active=Ease(.25f,1.4f,move)*(1f-Max(slideWeight,Max(tackleLossWeight,tackleBrace)));
        if(ReactingToFoul || cue==MatchFeed.ContactKind.ThrowSetup || cue==MatchFeed.ContactKind.ThrowIn)
            active=0;
        handMotion[i].Step(arm.end,i*2-1,reach.z,lift,active,Ease(1.35f,4.7f,move),reset,dt);
    }
}
