using UnityEngine;
using static UnityEngine.Mathf;

// Local cloth modes share the skinned mesh and are sparse outside the shorts.
// Signed shapes use the project's unclamped blend shape weights.
internal enum FabricMode { Front, Seat, Drag, Flare, Fold, Return, Count }

public sealed partial class FootballerVisual
{
    sealed class ShortsMotion
    {
        struct Spring
        {
            public float value;
            float velocity;

            public void Step(float target,float frequency,float damping,float dt)
            {
                float omega=2*PI*frequency;
                velocity+=(omega*omega*(target-value)-2*damping*omega*velocity)*dt;
                value+=velocity*dt;
            }
        }

        readonly int[] shapes=new int[(int)FabricMode.Count];
        readonly int side;
        readonly float length,rate;
        Vector3 lastDirection;
        Spring front,seat,drag,flare,fold,returnFold;

        public ShortsMotion(Mesh mesh,int leg,float shortsLength)
        {
            side=leg*2-1;
            length=shortsLength;
            rate=Sqrt(.29f/length);
            for(int j=0;j<shapes.Length;j++)
            {
                string name=SerranoMesh.FabricName(leg,(FabricMode)j);
                shapes[j]=mesh.GetBlendShapeIndex(name);
                if(shapes[j]<0) throw new System.InvalidOperationException("Missing cloth shape "+name);
            }
        }

        public float Step(SkinnedMeshRenderer skin,Vector3 direction,Vector3 travel,
            float pitch,bool reset,float dt)
        {
            if(reset)
            {
                lastDirection=direction;
                front=seat=drag=flare=fold=returnFold=default;
            }
            if(dt>0)
            {
                // Velocity of the bottom of the panel relative to the hip.
                // Avoid a kick when playback seeks or changes direction abruptly.
                Vector3 swing=Vector3.ClampMagnitude((direction-lastDirection)*(length/dt),4.5f);
                lastDirection=direction;
                float air=Clamp(travel.z/7f,-1,1);
                float sweep=Clamp(swing.z/2.75f,-1,1);
                float turn=Clamp(side*(swing.x+.29f*travel.x)/2.9f,-1,1);
                float loading=Clamp01(.72f*Abs(air)+.52f*Abs(sweep)+.23f*Abs(turn));
                float lift=Ease(3,56,pitch),reach=Ease(3,46,-pitch);
                // The hip-side folds respond first. Two coupled, damped modes
                // carry the crease down the panel and relax after foot plant.
                int steps=CeilToInt(dt*180);
                float h=dt*rate/steps;
                for(int n=0;n<steps;n++)
                {
                    front.Step(lift,6.7f,.73f,h);
                    seat.Step(reach,6.4f,.70f,h);
                    drag.Step(Clamp(-.44f*air-.78f*sweep,-1,1),4.3f,.55f,h);
                    flare.Step(Clamp01(.49f*loading+.50f*Abs(sweep)+.30f*Max(0,-turn)
                        +.23f*Max(0,-swing.y)),4.9f,.53f,h);
                    fold.Step(.78f*sweep+.3f*turn+.28f*(lift-reach),5.6f,.49f,h);
                    returnFold.Step(fold.value,4.2f,.53f,h);
                }
            }
            for(int j=0;j<shapes.Length;j++)
            {
                float value=(FabricMode)j switch
                {
                    FabricMode.Front=>Clamp01(front.value),
                    FabricMode.Seat=>Clamp01(seat.value),
                    FabricMode.Drag=>drag.value,
                    FabricMode.Flare=>Clamp01(flare.value),
                    FabricMode.Fold=>fold.value,
                    _=>returnFold.value
                };
                skin.SetBlendShapeWeight(shapes[j],100*Clamp(value,-1,1));
            }
            return Clamp01(flare.value+.46f*(front.value+seat.value));
        }
    }
}

internal sealed partial class SerranoMesh
{
    internal static string FabricName(int leg,FabricMode mode)=>
        (leg==0?"Left fabric ":"Right fabric ")+mode;

    // Displacements in mm. The turned-in facing follows the hem exactly.
    // Motion dies away before the waistband and where the two panels join.
    static Vector3 FabricOffset(Vector4 uv,FabricMode mode)
    {
        float arc=uv.x,side=uv.z;
        float a=PI*arc,outer=Cos(a),front=-Sin(a);
        float h=Max(0,uv.y);
        float free=(1-F(104,222,h))*(1-F(.68f,.985f,Abs(arc)));
        if(free<=0) return Vector3.zero;
        float hem=1-F(0,129,h);
        float panel=F(.06f,.91f,Abs(front));
        float radial=0,lift=0,shift=0;
        float line=h-90+37*outer+15*front+8*side+7*Sin(3*a);
        switch(mode)
        {
            case FabricMode.Front:
            case FabricMode.Seat:
                float sign=mode==FabricMode.Front?1:-1;
                float face=F(-.46f,.92f,front*sign);
                float gather=line-18*sign;
                float upper=gather-47+20*outer-9*side;
                radial=face*(6.3f*G(gather,15)-3.1f*G(gather-19,11)
                    +5.6f*G(upper,16)-2.5f*G(upper-19,12));
                lift=(sign>0?16:12)*face*(1-F(16,186,h));
                radial+=hem*face*(2.7f+2.2f*Sin(6*a+side));
                break;
            case FabricMode.Drag:
                shift=hem*(6.2f+1.5f*outer);
                lift=hem*front*(7+2*Sin(4*a+side));
                radial=front*3.4f*G(h-64+22*outer,40);
                break;
            case FabricMode.Flare:
                // The reinforced side seam carries the edge up as the
                // looser fabric on either side fans out.
                radial=hem*(4.4f+3.6f*outer+2.7f*Sin(5*a+side+.012f*h))
                    +G(h-43,58)*(3.1f*G(arc-.12f,.068f)-2.5f*G(arc,.052f));
                lift=hem*(4.5f+4.9f*outer+3.1f*Sin(3*a-.7f*side));
                break;
            case FabricMode.Fold:
            case FabricMode.Return:
                bool late=mode==FabricMode.Return;
                float phase=line+(late?31:2)+12*outer;
                float ripple=G(phase,17)-.63f*G(phase-22,13);
                radial=(5.2f*front*ripple+3.8f*Sin(5*a+side+.029f*h+(late?1.52f:0))
                    *G(h-(late?29:76),65))*(.78f+.22f*panel);
                lift=(late?6.2f:3.1f)*hem*Sin(3*a+.48f*side+(late?1.52f:0));
                break;
        }
        return .001f*free*new Vector3(side*outer*radial,lift,front*radial+shift);
    }

    void AddShortsMotion(Mesh mesh)
    {
        // Reuse scratch space across the sparse shapes. Include normal
        // changes so a crease moves its highlights as well as its outline.
        var delta=new Vector3[pos.Count];
        var normals=new Vector3[pos.Count];
        int count=PanelRows*PanelWidth;
        for(int leg=0;leg<2;leg++)
        {
            int start=shortsStart[leg];
            for(int m=0;m<(int)FabricMode.Count;m++)
            {
                var mode=(FabricMode)m;
                for(int i=start;i<start+count;i++) delta[i]=FabricOffset(surface[i],mode);
                for(int i=start;i<start+count;i++)
                {
                    int u=(i-start)%PanelWidth,v=(i-start)/PanelWidth;
                    int l=u>0?i-1:i,r=u<PanelWidth-1?i+1:i;
                    int b=v>0?i-PanelWidth:i,t=v<PanelRows-1?i+PanelWidth:i;
                    Vector3 across=pos[r]-pos[l],up=pos[t]-pos[b];
                    // Cross products at the folded edge can measure less than
                    // Unity's normalization threshold when expressed in metres.
                    Vector3 before=Vector3.Cross(across*1000,up).normalized;
                    Vector3 after=Vector3.Cross((across+delta[r]-delta[l])*1000,up+delta[t]-delta[b]).normalized;
                    normals[i]=(leg*2-1)*(after-before);
                }
                mesh.AddBlendShapeFrame(FabricName(leg,mode),100,delta,normals,null);
            }
            System.Array.Clear(delta,start,count);
            System.Array.Clear(normals,start,count);
        }
    }
}
