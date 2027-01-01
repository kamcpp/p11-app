using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class FootballerVisual
{
    // Match locomotion, contact IK and pose channels remain common to the team.
    // No squad mesh, kit prefab or legacy portrait is loaded by this path.
    bool serranoRig;
    float shortsWidth;
    float exertionLidFraction;
    int[] shortsPoses;

    ShortsMotion[] shortsMotion;
    static readonly int ShortsLoad=Shader.PropertyToID("_ShortsLoad");

    void SetShortsPose(Vector3 velocity,bool reset,float dt)
    {
        if(shortsPoses==null) return;
        Vector4 load=Vector4.zero;
        for(int i=0;i<2;i++)
        {
            var thigh=legs[i].upper;
            var direction=thigh.localRotation*Vector3.down;
            float angle=Mathf.Atan2(direction.z,-direction.y)*Mathf.Rad2Deg;
            skinRenderer.SetBlendShapeWeight(shortsPoses[2*i],100*Ease(13,63,angle));
            skinRenderer.SetBlendShapeWeight(shortsPoses[2*i+1],100*Ease(9,57,-angle));
            load[i]=shortsMotion[i].Step(skinRenderer,direction,thigh.InverseTransformDirection(velocity)/scale,
                angle,reset,dt);
        }
        studioProperties.SetVector(ShortsLoad,load);
    }

    // Change the outward component without stretching the joint or losing
    // the forward/backward arc and twist of the captured limb.
    static void SweepJoint(Transform joint,Transform end,Vector3 outward,float shift)
    {
        if(Mathf.Abs(shift)<.0002f) return;
        Vector3 segment=end.position-joint.position;
        float lateral=Vector3.Dot(segment,outward);
        float across=Mathf.Clamp(lateral+shift,-segment.magnitude,segment.magnitude);
        Vector3 plane=segment-outward*lateral;
        Vector3 target=outward*across+plane.normalized*
            Mathf.Sqrt(Mathf.Max(0,segment.sqrMagnitude-across*across));
        joint.rotation=Quaternion.FromToRotation(segment,target)*joint.rotation;
    }

    void FitSprintArm(int i,float weight)
    {
        var arm=arms[i];
        var outward=chest.right*(i*2-1);
        float width=Vector3.Dot(arm.lower.position-arm.upper.position,outward);
        // Keep the crossing arm free. Only draw in the flared backswing.
        SweepJoint(arm.upper,arm.lower,outward,-.54f*weight*Mathf.Max(0,width-.023f*scale));
    }

    // The sprint capture crosses the forearm in front of the ribs. Let
    // it slide over the fitted shirt, keeping the elbow bend and roll.
    void ClearSerranoShirt(int i)
    {
        var arm=arms[i];
        var elbow=chest.InverseTransformPoint(arm.lower.position);
        var wrist=chest.InverseTransformPoint(arm.end.position);
        float most=0;
        Vector3 normal=Vector3.zero;
        for(int j=0;j<=4;j++)
        {
            float t=j*.25f;
            Vector3 p=Vector3.Lerp(elbow,wrist,t);
            float taper=Mathf.Lerp(.003f,-.016f,t*t);
            float width=.218f+taper+.016f*(1-Ease(-.04f,.05f,p.y));
            float depth=.183f+taper;
            float x=p.x/width,z=p.z/depth;
            float gap=(1-Mathf.Sqrt(x*x+z*z))*width*Ease(-.092f,-.03f,p.y);
            if(gap<=most) continue;
            most=gap;
            normal=new Vector3(x,0,z*1.25f).normalized;
        }
        SweepJoint(arm.upper,arm.lower,chest.TransformDirection(normal),Mathf.Min(.064f,most)*scale);
    }

    void ClearSerranoShorts(int i,Vector3 palm,Vector3 origin,Vector3 thigh,float region)
    {
        int side=i*2-1;
        var arm=arms[i];
        var outward=hips.right*side;
        // Approach the side seam on a shallow arc. Follow the skinned
        // finger pads so the hand can close as it clears the shorts.
        float Clearance(Vector3 point,float margin)
        {
            Vector3 fromHip=point-origin;
            float along=Mathf.Clamp01(Vector3.Dot(fromHip,thigh)/thigh.sqrMagnitude);
            Vector3 d=fromHip-thigh*along;
            // The waistband is pinned to the hips while the hem lifts
            // with the thigh. Account for both when the knee comes up.
            float seat=shortsWidth+margin-side*fromHip.x-2.7f*fromHip.z*fromHip.z
                -Mathf.Max(0,-fromHip.y-.18f)*.55f;
            float leg=shortsWidth+margin-side*d.x-2.65f*(d.y*d.y+d.z*d.z);
            return Mathf.Max(seat,leg);
        }
        float gap=Clearance(palm,.038f);
        for(int f=0;f<5;f++)
        {
            var pad=hips.InverseTransformPoint(handMotion[i].Pad(f));
            gap=Mathf.Max(gap,Clearance(pad,f==4?.028f:.016f));
        }
        float wristGap=Clearance(hips.InverseTransformPoint(arm.end.position),.041f);
        float correction=.5f*(gap+Mathf.Sqrt(gap*gap+.000256f))*region;
        if(correction<.0002f && wristGap<=0f) return;
        // Let the hand follow the forearm through the restricted part of the
        // swing. Share the rest with the forearm, barely moving the elbow.
        var rotation=arm.end.rotation;
        var before=arm.end.position;
        float turn=Mathf.Min(.024f,.45f*correction);
        float shift=Mathf.Max(correction-turn,wristGap*region)*scale;
        SweepJoint(arm.upper,arm.lower,outward,.14f*shift);
        float remainder=shift-Vector3.Dot(arm.end.position-before,outward);
        SweepJoint(arm.lower,arm.end,outward,remainder);
        var axis=rotation*Vector3.down;
        arm.end.rotation=Quaternion.FromToRotation(axis,axis+outward*(turn/.14f))*rotation;
    }

    void BuildSerrano(PlayerStudio s, bool seated = false)
    {
        foreach (var part in SerranoParts(s, seated, false)) { }
    }

    // The daylight managers use the same detailed rig. Let match entry yield
    // between face, clothing, limb and mesh work without changing their order.
    IEnumerable<object> SerranoParts(PlayerStudio s, bool seated, bool coach)
    {
        neck=Joint(chest,"Neck",new Vector3(0,.505f*s.torso,0));
        head=Joint(neck,"Head",new Vector3(0,.004f,.016f));
        scale=s.heightCm*.01f/(.948f+neck.localPosition.y+.004f+SerranoMesh.Crown);
        transform.localScale=Vector3.one*scale;
        // Fit the elbow and wrist to the full-figure reference at 186 cm.
        serranoRig=true;
        shortsWidth=.092f*s.thighs;
        upperArmLength=.281f;
        forearmLength=.233f;
        handMotion=new SerranoHand[2];
        var model=new SerranoMesh(s,transform,hips,chest,head,coach);
        model.Face();
        yield return null;
        model.Trunk();
        yield return null;
        for(int i=0;i<2;i++)
        {
            int side=i*2-1;
            string label=i==0?"L ":"R ";
            var arm=arms[i]; var leg=legs[i];
            leg.upper=Joint(hips,label+"hip",Vector3.right*(side*HipSpacing));
            leg.lower=Joint(leg.upper,label+"knee",Vector3.down*femur);
            leg.end=Joint(leg.lower,label+"ankle",Vector3.down*tibia);
            arm.upper=Joint(chest,label+"shoulder",new Vector3(side*s.shoulders,.416f*s.torso,0));
            arm.lower=Joint(arm.upper,label+"elbow",Vector3.down*upperArmLength);
            arm.end=Joint(arm.lower,label+"wrist",Vector3.down*forearmLength);
            model.Leg(side,leg.upper,leg.lower,leg.end);
            handMotion[i]=new SerranoHand(arm.end,side);
            model.Arm(side,arm.upper,arm.lower,arm.end,handMotion[i].joints);
            yield return null;
        }
        headContactSamples=model.headSamples.ToArray();
        chestContactSamples=model.chestSamples.ToArray();
        skinRenderer=gameObject.AddComponent<SkinnedMeshRenderer>();
        geometry=model.Install(skinRenderer,seated);
        studioProperties=new MaterialPropertyBlock();
        s.Apply(studioProperties);
        var crest=AthleteAppearance.CrestTexture(!s.awayKit);
        if(crest) studioProperties.SetTexture("_ClubCrest",crest);
        skinRenderer.SetPropertyBlock(studioProperties);
        exertionLidFraction=SerranoMesh.Squint;
        eyeBlink=geometry.GetBlendShapeIndex(AthleteMesh.BlinkShape);
        exertion=geometry.GetBlendShapeIndex(AthleteMesh.ExertionShape);
        if(coach) yield break;
        if(seated)
        {
            for(int i=0;i<2;i++)
                skinRenderer.SetBlendShapeWeight(geometry.GetBlendShapeIndex(SerranoMesh.ShortsPoseName(i,true)),100);
            yield break;
        }
        shortsMotion=new[]{new ShortsMotion(geometry,0,s.shorts),new ShortsMotion(geometry,1,s.shorts)};
        shortsPoses=new int[4];
        for(int i=0;i<4;i++)
            shortsPoses[i]=geometry.GetBlendShapeIndex(SerranoMesh.ShortsPoseName(i/2,i%2==0));
        jerseyTrail=geometry.GetBlendShapeIndex(AthleteMesh.JerseyTrailShape);
        jerseyLeft=geometry.GetBlendShapeIndex(AthleteMesh.JerseyLeftShape);
        jerseyRight=geometry.GetBlendShapeIndex(AthleteMesh.JerseyRightShape);
        bootFlex[0]=geometry.GetBlendShapeIndex(AthleteMesh.LeftBootShape);
        bootFlex[1]=geometry.GetBlendShapeIndex(AthleteMesh.RightBootShape);
    }
}

internal sealed partial class SerranoMesh
{
    readonly Transform root,hips,chest,head;
    readonly PlayerStudio s;
    readonly List<Transform> bones=new();
    readonly List<BoneWeight> weights=new();
    readonly List<Vector3> pos=new(),lid=new(),effort=new(),bend=new();
    readonly List<Vector4> surface=new();
    readonly List<int> indices=new();
    internal readonly List<Vector3> headSamples=new(),chestSamples=new();
    static Material material;
    internal static void ReleaseMaterial() => material = null;
    const int Skin=1,Neck=2,Top=3,Hair=4,Rib=5,Short=6,Sock=7,Shoe=8,FaceSkin=9,Eye=11,Ear=12,
              Sole=14,Orange=15,Sleeve=16,Lace=17,MouthLining=18,LidMargin=19,Digit=20,ArmSkin=21;
    internal const float Squint=PlayerStudio.SerranoSquint;
    const float Tau=2*Mathf.PI;
    static float G(float x,float r) => Mathf.Exp(-x*x/(r*r));
    static float F(float a,float b,float x) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
    readonly bool coach;
    readonly bool fittedHead;
    internal SerranoMesh(PlayerStudio recipe,Transform root,Transform hips,Transform chest,Transform head,bool coach=false)
    {
        this.coach=coach;
        fittedHead=recipe.identity.blend.Active && recipe.identity.blend.sources.x>0;
        s=recipe; this.root=root; this.hips=hips; this.chest=chest; this.head=head;
    }
    int Bone(Transform t)
    {
        int i=bones.IndexOf(t);
        if(i>=0) return i;
        bones.Add(t); return bones.Count-1;
    }
    // Bind coordinates are expressed in the local space of the first joint.
    void Add(Transform bone,Vector3 p,int kind,Vector3 uv,Transform other=null,float blend=0,
             Vector3 blink=default,Vector3 strain=default,Vector3 flex=default)
    {
        pos.Add(root.InverseTransformPoint(bone.TransformPoint(p)));
        surface.Add(new Vector4(uv.x,uv.y,uv.z,kind));
        int a=Bone(bone),b=other?Bone(other):a;
        weights.Add(blend<=.5f
            ? new BoneWeight{boneIndex0=a,weight0=1-blend,boneIndex1=b,weight1=blend}
            : new BoneWeight{boneIndex0=b,weight0=blend,boneIndex1=a,weight1=1-blend});
        lid.Add(blink); effort.Add(strain); bend.Add(flex);
    }
    // Reduce independent surfaces at match distance. Keep the end rings
    // and leave all shared seams and cloth correction grids intact.
    void DetailGrid(int columns,int rows,int farColumns,int farRows,Action<int,int> vertex,bool reverse=false)
    {
        if(!s.spectator) { Grid(columns,rows,vertex,reverse); return; }
        Grid(farColumns,farRows,(i,j)=>vertex(i*columns/farColumns,
            Mathf.RoundToInt(j*(rows-1f)/(farRows-1))),reverse);
    }

    // Periodic first dimension, open second dimension. Signed winding switches
    // between top-down sections and bottom-up sections.
    void Grid(int columns,int rows,Action<int,int> vertex,bool reverse=false,bool wrap=true,
              Func<int,int,bool> skip=null)
    {
        int start=pos.Count;
        for(int y=0;y<rows;y++)
        for(int x=0;x<columns;x++)
        {
            vertex(x,y);
            if(y==0 || (!wrap && x==columns-1) || (skip!=null && skip(x,y))) continue;
            int a=start+(y-1)*columns+x,b=start+(y-1)*columns+(x+1)%columns;
            int c=a+columns,d=b+columns;
            if(reverse) (b,c)=(c,b);
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(c); indices.Add(b); indices.Add(d);
        }
    }

    void BlendHeadNormals(Mesh mesh)
    {
        var normals=mesh.normals;
        // The two eyelid rows coincide over the bridge of the nose and
        // around the temples. Weld only their shading, never the moving lids.
        for(int i=upperLidRow;i<upperLidRow+faceColumns;i++)
        {
            int j=i+faceColumns;
            if((pos[i]-pos[j]).sqrMagnitude>1e-12f) continue;
            normals[i]=normals[j]=(normals[i]+normals[j]).normalized;
        }
        // The head and neck must rotate separately, but the normal on each
        // side of the overlap should follow the same cross section at rest.
        for(int i=0;i<pos.Count;i++)
        {
            var uv=surface[i];
            if(uv.w!=Neck && uv.w!=FaceSkin) continue;
            var p=head.InverseTransformPoint(root.TransformPoint(pos[i]));
            float back=F(.002f,-.027f,p.z);
            float weight=back*F(.043f,.074f,p.y)*F(.127f,.098f,p.y);
            if(s.identity.blend.sources.x>0)
                weight=Mathf.Max(weight,F(.014f,-.015f,p.z)*F(.031f,.059f,p.y)*F(.135f,.102f,p.y));
            if(weight<=0) continue;
            Vector3 shared=new Vector3(p.x,-.012f,p.z-.003f).normalized;
            normals[i]=Vector3.Lerp(normals[i],shared,weight).normalized;
        }
        mesh.normals=normals;
    }

    internal static void PrepareMaterial()
    {
        if(!material)
        {
            material=new Material(Resources.Load<Shader>("SerranoSurface")){name="Serrano • custom surfaces"};
            material.SetTexture("_HeadForms",Resources.Load<Texture2D>("HeadForms"));
            material.SetTexture("_SquadNumerals",Resources.Load<Texture2D>("Atlas/Squad shirt panels"));
            foreach(string atlas in new[]{"Sheet","Skull","Kit","Jersey","Dermis","Arm","LowerKit"})
                material.SetTexture("_"+atlas,Resources.Load<Texture2D>("Serrano"+atlas));
        }
    }

    internal Mesh Install(SkinnedMeshRenderer skin,bool seated=false)
    {
        PrepareMaterial();
        var mesh = new Mesh {
            name = s.generatedNumber == 0 ? "Ivo Serrano • independent match mesh" : "Atlas generated " + s.generatedNumber,
            indexFormat = pos.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16
        };
        mesh.SetVertices(pos); mesh.SetUVs(0,surface); mesh.SetTriangles(indices,0);
        mesh.boneWeights=weights.ToArray();
        mesh.bindposes=bones.ConvertAll(b=>b.worldToLocalMatrix*root.localToWorldMatrix).ToArray();
        mesh.RecalculateNormals();
        BlendHeadNormals(mesh);
        mesh.AddBlendShapeFrame(AthleteMesh.BlinkShape,100,lid.ToArray(),null,null);
        mesh.AddBlendShapeFrame(AthleteMesh.ExertionShape,100,effort.ToArray(),null,null);
        // A seated player never runs or kicks. Omit the dynamic fabric and boot shapes.
        if(!coach && seated)
        {
            for(int i=0;i<2;i++) FitShortsPose(mesh,i,true);
        }
        else if(!coach) AddMatchShapes(mesh);
        skin.sharedMesh=mesh; skin.bones=bones.ToArray(); skin.rootBone=hips;
        skin.quality=SkinQuality.Bone2; skin.sharedMaterial=material;
        skin.localBounds=new Bounds(Vector3.zero,Vector3.one*3.4f);
        return mesh;
    }

    void AddMatchShapes(Mesh mesh)
    {
        for(int i=0;i<2;i++)
        {
            FitShortsPose(mesh,i,true);
            FitShortsPose(mesh,i,false);
            var delta=bend.ToArray();
            for(int j=0;j<delta.Length;j++) if((pos[j].x<0)!=(i==0)) delta[j]=Vector3.zero;
            mesh.AddBlendShapeFrame(i==0?AthleteMesh.LeftBootShape:AthleteMesh.RightBootShape,100,delta,null,null);
        }
        AddShortsMotion(mesh);
        // Animate the free cloth below the ribs with the match controller's
        // acceleration and turn channels. Pin all three deltas at the armholes.
        var trail=new Vector3[pos.Count];
        var left=new Vector3[pos.Count];
        var right=new Vector3[pos.Count];
        for(int i=0;i<pos.Count;i++)
        {
            Vector4 uv=surface[i];
            if(uv.w!=Top || uv.y>=.53f) continue;
            float loose=F(.53f,.02f,uv.y);
            float rear=F(.36f,-.79f,uv.z);
            float ripple=Mathf.Sin(19*uv.x+24*uv.y+uv.z);
            trail[i]=loose*new Vector3(.003f*uv.x,.002f+.005f*rear+.002f*ripple,
                -.010f*rear+.0021f*ripple*uv.z);
            left[i]=loose*new Vector3(-.004f,.003f*(1-uv.x),.002f*ripple);
            right[i]=loose*new Vector3(.004f,.003f*(1+uv.x),-.002f*ripple);
        }
        mesh.AddBlendShapeFrame(AthleteMesh.JerseyTrailShape,100,trail,null,null);
        mesh.AddBlendShapeFrame(AthleteMesh.JerseyLeftShape,100,left,null,null);
        mesh.AddBlendShapeFrame(AthleteMesh.JerseyRightShape,100,right,null,null);
    }
}
