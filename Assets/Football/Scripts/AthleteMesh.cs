using System;
using System.Collections.Generic;
using UnityEngine;

// Original ring lofts and jersey graphics. Everything is assembled in bind pose into
// one skinned draw per footballer, including printed numbers and facial features.
internal sealed class AthleteMesh
{
    internal readonly struct Slice
    {
        public readonly float y, rx, rz, z;
        public Slice(float height, float radiusX, float radiusZ, float forward = 0)
        {
            y = height; rx = radiusX; rz = radiusZ; z = forward;
        }
        public Vector3 At(float angle)
        {
            return new Vector3(Mathf.Sin(angle) * rx, y, Mathf.Cos(angle) * rz + z);
        }
    }

    internal enum Surface
    {
        Fabric, HomeShirt, AwayShirt, Skin, Hair, Leather, Knit, Print, Face,
        PortraitSkin, PortraitHair, PortraitEyes, PortraitBrows, SculptedHair,
        AtlasCrest, NovaCrest, GloveLatex, AtlasJersey, AtlasShorts, AtlasRib, Nail
    }
    internal const string JerseyTrailShape="Jersey hem in stride";
    internal const string JerseyLeftShape="Jersey lag left";
    internal const string JerseyRightShape="Jersey lag right";
    internal const string ExertionShape="Running expression";
    internal const string BlinkShape="Eyelid closure";
    internal const string LeftBootShape="Left forefoot roll";
    internal const string RightBootShape="Right forefoot roll";
    public Surface Finish { get; set; }
    readonly List<Vector4> materialCoordinates = new List<Vector4>(8000);
    readonly List<Vector3> surfaceTextureCoordinates = new List<Vector3>(8000);
    bool hasSurfaceTextureCoordinates, hasThreeBoneWeights;
    readonly List<(int start, Vector3[] normals)> normalOverrides = new List<(int,Vector3[])>();
    readonly Transform root;
    readonly List<Transform> bones = new List<Transform>();
    readonly Dictionary<Transform, int> index = new Dictionary<Transform, int>();
    readonly List<Vector3> vertices = new List<Vector3>(4600);
    readonly List<int> triangles = new List<int>(20000);
    readonly List<Color32> colors = new List<Color32>(4600);
    readonly List<BoneWeight> weights = new List<BoneWeight>(4600);
    Matrix4x4 matrix;
    BoneWeight weight;
    readonly List<(string name,int start,Vector3[] delta)> shapes = new List<(string,int,Vector3[])>();

    public AthleteMesh(Transform root) { this.root = root; }

    public Vector3[] HeadContactSamples(Transform head, bool sculpted=false)
    {
        var samples = new List<Vector3>();
        int bone = index[head];
        var toHead=head.worldToLocalMatrix*root.localToWorldMatrix;
        for (int i=0;i<weights.Count;i+=2)
        {
            var skin = weights[i];
            var point = materialCoordinates[i];
            // Transparent hair cards can sit well outside the skull.
            if (point.w >= (int)Surface.PortraitHair) continue;
            if (skin.boneIndex0 == bone && skin.weight0 > .995f && point.y > .103f && (point.z > -.042f || point.y > .18f))
                samples.Add(sculpted ? toHead.MultiplyPoint3x4(vertices[i]) : new Vector3(point.x,point.y,point.z));
        }
        return samples.ToArray();
    }

    public Vector3[] ChestContactSamples(Transform chest)
    {
        var samples = new List<Vector3>();
        int bone = index[chest];
        for (int i=0;i<weights.Count;i++)
        {
            var skin = weights[i];
            var point = materialCoordinates[i];
            if (skin.boneIndex0 == bone && skin.weight0 > .995f && point.y > .12f && point.y < .50f && point.z > .035f)
                samples.Add(new Vector3(point.x,point.y,point.z));
        }
        return samples.ToArray();
    }

    void Select(Transform bone)
    {
        if (!index.TryGetValue(bone, out int id))
        {
            id = bones.Count;
            bones.Add(bone);
            index.Add(bone, id);
        }
        weight = new BoneWeight { boneIndex0 = id, weight0 = 1 };
        matrix = root.worldToLocalMatrix * bone.localToWorldMatrix;
    }

    int Vertex(Vector3 point, Color color)
    {
        int id = vertices.Count;
        vertices.Add(matrix.MultiplyPoint3x4(point));
        materialCoordinates.Add(new Vector4(point.x, point.y, point.z, (int)Finish));
        surfaceTextureCoordinates.Add(Vector3.zero);
        colors.Add(color);
        weights.Add(weight);
        return id;
    }

    void Tri(int a, int b, int c) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }

    int Bone(Transform bone)
    {
        Select(bone);
        return weight.boneIndex0;
    }

    static BoneWeight BlendBones(int first, int second, float blend)
    {
        return blend > .5f
            ? new BoneWeight {boneIndex0=second,weight0=blend,boneIndex1=first,weight1=1f-blend}
            : new BoneWeight {boneIndex0=first,weight0=1f-blend,boneIndex1=second,weight1=blend};
    }

    public void AddBootFittings(Transform foot,MatchBoot boot,int side,int cageStart,Color[] colors,
        Func<int,int,Vector3> welt=null)
    {
        Select(foot);
        int start=vertices.Count;
        for (int i=0; i<boot.positions.Length; i++)
        {
            var point=boot.positions[i];
            point.x*=side;
            int channel=boot.channels[i];
            Finish=channel==3 || channel==4 ? Surface.Knit :
                channel==0 || channel==5 ? Surface.Print : Surface.Leather;
            Vertex(point,colors[channel]);
        }
        for (int i=0; i<boot.indices.Length; i+=3)
        {
            int a=start+boot.indices[i], b=start+boot.indices[i+1], c=start+boot.indices[i+2];
            if (side>0) Tri(a,b,c);
            else Tri(a,c,b);
        }
        int columns=AthleteAppearance.BootColumns, rows=AthleteAppearance.BootRows;
        if (welt != null)
        {
            // Close the last at the ends and run leather through to the plate.
            // Existing vertices give these caps the same flex as the rest of the shoe.
            for (int c=1; c<columns-1; c++)
            {
                Tri(cageStart,cageStart+c+1,cageStart+c);
                int toe=cageStart+(rows-1)*columns;
                Tri(toe,toe+c,toe+c+1);
            }
            Finish=Surface.Leather;
            Wrap(foot,columns,rows,welt,(col,row)=>colors[1]);
        }
        if (boot.flexUpper==null) return;
        var delta=new Vector3[vertices.Count-cageStart];
        for (int i=0; i<boot.flexUpper.Length; i++)
        {
            int row=i/columns, col=i%columns;
            int source=row*columns+(side>0?col:(columns-col)%columns);
            delta[i]=BootOffset(boot.flexUpper[source]);
        }
        for (int i=0; i<boot.flexFittings.Length; i++)
            delta[boot.flexUpper.Length+i]=BootOffset(boot.flexFittings[i]);
        if (welt != null)
        {
            int first=boot.flexUpper.Length+boot.flexFittings.Length;
            for (int i=0; i<columns*rows; i++)
            {
                Vector3 p=welt(i%columns,i/columns);
                float progress=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.137f,.190f,p.z));
                var flex=new Vector3(0f,Mathf.Max(0f,p.z-.139f)*.21f,(p.y+.0895f)*.090f*progress);
                delta[first+i]=matrix.MultiplyVector(flex);
            }
        }
        shapes.Add((side<0?LeftBootShape:RightBootShape,cageStart,delta));

        Vector3 BootOffset(Vector3 offset)
        {
            offset.x*=side;
            return matrix.MultiplyVector(offset);
        }
    }

    public void AddKeeperGlove(Transform hand,Transform fore,int side,Mesh[] parts,Color[] colors)
    {
        int sleeve=Bone(fore), wrist=Bone(hand);
        for (int part=0; part<parts.Length; part++)
        {
            var source=parts[part];
            var points=source.vertices;
            var normals=source.normals;
            int first=vertices.Count;
            Finish=part==2 ? Surface.Knit : Surface.GloveLatex;
            for (int i=0; i<points.Length; i++)
            {
                var point=points[i];
                point.x*=side;
                normals[i].x*=side;
                float cuff=Mathf.InverseLerp(-.004f,.031f,point.y)*.83f;
                weight=BlendBones(wrist,sleeve,cuff);
                Vertex(point,colors[part]);
            }
            SetSurfaceNormals(first,normals);
            var indices=source.triangles;
            for (int i=0; i<indices.Length; i+=3)
            {
                int a=first+indices[i], b=first+indices[i+1], c=first+indices[i+2];
                if (side>0) Tri(a,b,c);
                else Tri(a,c,b);
            }
        }
    }

    public void AddArm(PlayerBody.Part part, Transform upper, Transform fore, Transform hand,
                       int side, float build, Color skin, bool anatomical=false, bool tailored=false,
                       float armScale=1f)
    {
        int handBone = Bone(hand), foreBone = Bone(fore), upperBone = Bone(upper);
        int start = vertices.Count;
        Finish = Surface.Skin;
        foreach (Vector3 source in part.points)
        {
            float length = -source.y;
            weight = length < .49f
                ? BlendBones(upperBone,foreBone,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.266f,.359f,length)))
                : BlendBones(foreBone,handBone,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.550f,.601f,length)));
            Vertex(ArmPoint(source,side,build,anatomical,tailored,armScale),skin);
        }
        for (int i=0; i<part.triangles.Length; i+=3)
        {
            int a=start+part.triangles[i], b=start+part.triangles[i+1], c=start+part.triangles[i+2];
            if (side > 0) Tri(a,b,c);
            else Tri(a,c,b);
        }
        if (!anatomical) return;
        CloseUpperArm(part,start,upperBone,side,build,skin,tailored,armScale);
        SetLimbSurface(start,vertices.Count-start,side<0?1:2,-.69f,-.15f);
        var nails=PlayerBody.Nails;
        if (nails==null) return;
        // Nail plates were projected onto the shared hand in Blender. Transform
        // them with the exact hand fit and use the same wrist bone at the tips.
        weight=new BoneWeight { boneIndex0=handBone, weight0=1f };
        start=vertices.Count;
        Finish=Surface.Nail;
        var nailColour=Color.Lerp(skin,new Color32(0x9f,0x76,0x68,255),.42f);
        foreach (Vector3 source in nails.points)
            Vertex(ArmPoint(source,side,build,true,tailored,armScale),nailColour);
        for (int i=0;i<nails.triangles.Length;i+=3)
        {
            int a=start+nails.triangles[i],b=start+nails.triangles[i+1],c=start+nails.triangles[i+2];
            if (side>0) Tri(a,b,c);
            else Tri(a,c,b);
        }
    }

    void CloseUpperArm(PlayerBody.Part arm,int start,int bone,int side,float build,Color skin,bool tailored,float armScale)
    {
        // The authored arm ends on a slanted cut under the sleeve. Carry its
        // open boundary into the shoulder so the inner cuff has continuous skin
        // beneath it even where the arm bends or turns away from the light.
        var edges=arm.BoundaryEdges();
        var shoulder=new Dictionary<int,int>();
        weight=new BoneWeight { boneIndex0=bone, weight0=1f };
        int centre=Vertex(ArmPoint(new Vector3(-.011f,-.072f,-.004f),side,build,true,tailored,armScale),skin);
        int Top(int id)
        {
            if (shoulder.TryGetValue(id,out int current)) return current;
            var point=arm.points[id];
            point.x=point.x*.94f-.0075f;
            point.y=-.079f;
            point.z*=.91f;
            int index=Vertex(ArmPoint(point,side,build,true,tailored,armScale),skin);
            shoulder.Add(id,index);
            return index;
        }
        void Face(int a,int b,int c)
        {
            if (side>0) Tri(a,b,c);
            else Tri(a,c,b);
        }
        foreach (var edge in edges)
        {
            // The added strip starts against the existing edge winding.
            int a=start+edge.from,b=start+edge.to;
            int topA=Top(edge.from),topB=Top(edge.to);
            Face(b,a,topA);
            Face(b,topA,topB);
            Face(topB,topA,centre);
        }
    }

    static float Muscle(float value,float centre,float radius)
    {
        float d=(value-centre)/radius;
        return Mathf.Exp(-d*d);
    }

    static Vector3 ArmPoint(Vector3 p,int side,float build,bool anatomical,bool tailored,float armScale)
    {
        float length=-p.y;
        float flesh=1f+build*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.41f,.54f,length)));
        if (anatomical)
        {
            float flexor=Muscle(length,.406f,.078f)*Muscle(p.x,-.014f,.031f);
            float biceps=Muscle(length,.246f,.060f)*Muscle(p.x,-.009f,.033f);
            float triceps=Muscle(length,.209f,.064f)*Muscle(p.x,.020f,.030f);
            float anterior=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.015f,.041f,p.z));
            float posterior=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.004f,-.031f,p.z));
            p.z+=anterior*(.0079f*biceps+.0057f*flexor)-.0061f*posterior*triceps;
            float extensor=Muscle(length,.437f,.084f)*Muscle(p.z,.012f,.024f);
            p.x+=.0035f*Mathf.Clamp01((p.x+.015f)/.054f)*extensor;
            float tendon=Muscle(length,.533f,.043f)*Muscle(p.z,.012f+.032f*(length-.5f),.0065f);
            p.x+=.0011f*tendon;
            // Round the back of the hand and retain volume at the knuckles.
            float knuckle=Muscle(length,.624f,.012f)*Muscle(p.z,-.007f,.035f);
            p.x-=.0018f*knuckle*Mathf.Clamp01(-p.x/.035f);
        }
        if (tailored)
        {
            // Reduce the cylindrical silhouette between the elbow and wrist.
            // These depths taper separately from the width, leaving the hand
            // and the radius below the inside of the cuff distinct.
            float upper=Muscle(length,.212f,.105f);
            float elbow=Muscle(length,.319f,.047f);
            float forearm=Muscle(length,.432f,.080f);
            float wrist=Muscle(length,.533f,.050f);
            float wristTendon=Muscle(length,.518f,.070f)*Muscle(p.z,.013f,.008f);
            p.x*=1f-.067f*upper-.056f*elbow-.112f*forearm-.144f*wrist;
            p.z*=1f-.033f*upper-.075f*elbow-.047f*forearm-.073f*wrist;
            p.x+=.0017f*wristTendon*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.013f,.017f,p.x));
        }
        float limbFit=Mathf.Lerp(armScale,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.43f,.57f,length)));
        p.x*=limbFit;
        p.z*=Mathf.Sqrt(limbFit);
        return new Vector3(side*p.x*flesh,p.y,p.z*flesh);
    }

    public void SetLimbSurface(int start,int count,int part,float bottom,float top)
    {
        hasSurfaceTextureCoordinates=true;
        for (int i=start;i<start+count;i++)
        {
            var point=materialCoordinates[i];
            surfaceTextureCoordinates[i]=new Vector3(.5f+Mathf.Atan2(point.x,point.z)/(2f*Mathf.PI),
                Mathf.InverseLerp(bottom,top,point.y),part);
        }
    }

    public void AddShorts(PlayerBody.Part part, Transform pelvis, Transform left, Transform right,
                          float build, float length, Color cloth, Color panel, bool referenceFit=false,
                          SquadProfiles.BodyFit fit=null)
    {
        int leftBone = Bone(left), rightBone = Bone(right), pelvisBone = Bone(pelvis);
        hasThreeBoneWeights = true;
        int start = vertices.Count;
        Finish = referenceFit ? Surface.AtlasShorts : Surface.Fabric;
        for (int i=0; i<part.points.Length; i++)
        {
            Vector3 p=part.points[i], tint=part.channels[i];
            float gusset=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.271f,-.203f,p.y));
            float rightShare=Mathf.Lerp(p.x<0f ? 0f : 1f,
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.062f,.062f,p.x)),gusset);
            // The joined fabric shares both thighs across the gusset. At the
            // hems each side still follows its own leg to meet the skin mesh.
            weight=ShortsWeights(pelvisBone,leftBone,rightBone,tint.x,rightShare);
            float hem=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.120f,-.305f,p.y));
            float axis=p.x<0f?left.localPosition.x:right.localPosition.x;
            p.x=Mathf.Lerp(axis+(p.x-axis)*(1f+.64f*build),p.x*(1f+.28f*build),tint.x);
            if (referenceFit)
            {
                // The individual shorts fall straight over the two thighs. Keep
                // the drape inside the fitted hem without pulling the gusset apart.
                float legEase=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.114f,-.217f,p.y));
                float outside=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.119f,.195f,Mathf.Abs(p.x)));
                p.x-=Mathf.Sign(p.x)*.023f*legEase*outside;
                float crest=Mathf.Exp(-Mathf.Pow((p.y+.145f)/.061f,2f));
                float centre=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.020f,.081f,Mathf.Abs(p.x)));
                float front=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.028f,.098f,p.z));
                float lowerBridge=(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.153f,-.137f,p.y)))*
                    Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.207f,-.177f,p.y));
                p.z+=.024f*centre*front*lowerBridge-.0025f*crest*centre*front;
                float fromHip=.143f+.22f*p.y;
                float diagonal=Mathf.Abs(p.x)-fromHip;
                float fold=(.0078f*Muscle(diagonal,0f,.014f)-.0040f*Muscle(diagonal,.020f,.013f))*
                    Muscle(p.y,-.127f,.096f);
                float lowerFold=.0031f*Muscle(p.y,-.263f+.13f*Mathf.Abs(p.x),.028f)*
                    Mathf.Sin(68f*p.x+1.55f);
                p.z+=front*(fold+lowerFold);
                float hemLift=.0031f*hem*Mathf.Sin(Mathf.Abs(p.x)*55f);
                p.y+=hemLift;
            }
            p.y+=(.305f-length)*hem;
            p.z*=1f+.47f*build;
            if (fit != null)
            {
                float ease=Mathf.Lerp(.99f,fit.thighScale,hem);
                float sideCoverage=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.017f,.076f,Mathf.Abs(p.x)));
                p.x=Mathf.Lerp(p.x*fit.waistScale,axis+(p.x-axis)*ease,(1f-tint.x)*sideCoverage);
                p.z*=Mathf.Lerp(.80f,.98f,hem);
                p.y+=.0072f*hem*Muscle(Mathf.Abs(p.x-axis),.091f,.038f);
            }
            var color=Color.Lerp(cloth,panel,tint.y*.88f);
            if (referenceFit)
            {
                float hemDepth=p.y+length;
                float thread=1f-.13f*Muscle(hemDepth,.010f,.004f);
                float fly=Muscle(p.x,.012f,.004f)*Muscle(p.y,-.108f,.090f)*Mathf.Clamp01(p.z*16f);
                color*=thread*(1f-.10f*fly);
            }
            Vertex(p,Color.Lerp(color,color*.63f,tint.z));
        }
        foreach (ushort index in part.triangles) triangles.Add(start+index);
    }

    static BoneWeight ShortsWeights(int pelvis,int left,int right,float pelvisWeight,float rightShare)
    {
        var a=(bone:pelvis,influence:pelvisWeight);
        var b=(bone:left,influence:(1f-pelvisWeight)*(1f-rightShare));
        var c=(bone:right,influence:(1f-pelvisWeight)*rightShare);
        if(a.influence<b.influence) (a,b)=(b,a);
        if(b.influence<c.influence) (b,c)=(c,b);
        if(a.influence<b.influence) (a,b)=(b,a);
        return new BoneWeight {
            boneIndex0=a.bone,weight0=a.influence,boneIndex1=b.bone,weight1=b.influence,
            boneIndex2=c.bone,weight2=c.influence
        };
    }

    public void AddPortrait(Transform head, PlayerHeads.Head portrait, Transform neckAnchor=null, PlayerStudio studio=null)
    {
        int chest=Bone(neckAnchor ? neckAnchor : head.parent.parent);
        Select(head);
        int skull = weight.boneIndex0;
        Matrix4x4 normals = matrix.inverse.transpose;
        int portraitStart = vertices.Count;
        var portraitNormals = new Vector3[portrait.vertices.Length];
        normalOverrides.Add((portraitStart,portraitNormals));
        Vector3[] eyelids=portrait.hasBlink && !neckAnchor ? new Vector3[portrait.vertices.Length] : null;
        if (eyelids!=null) shapes.Add((BlinkShape,portraitStart,eyelids));
        var effort=studio ? new Vector3[portrait.vertices.Length] : null;
        if(studio) shapes.Add((ExertionShape,portraitStart,effort));
        hasSurfaceTextureCoordinates=true;
        for (int i = 0; i < portrait.vertices.Length; i++)
        {
            var vertex = portrait.vertices[i];
            float neck = vertex.material == PlayerHeads.Material.Skin
                ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.067f, .023f, vertex.position.y))
                : 0f;
            weight = BlendBones(skull,chest,neck);
            Finish = Surface.PortraitSkin + (int)vertex.material;
            bool groom = vertex.material == PlayerHeads.Material.SculptedHair;
            var point = studio ? studio.Sculpt(vertex.position,groom,vertex.uv.y) : vertex.position;
            if (studio && vertex.material==PlayerHeads.Material.Skin)
                point+=vertex.blink*studio.restingLids;
            int id = Vertex(point, portrait.skin);
            var normal = vertex.normal;
            var blink = vertex.blink;
            if (studio && !groom)
            {
                if (vertex.material == PlayerHeads.Material.Skin)
                {
                    materialCoordinates[id] = new Vector4(vertex.position.x,vertex.position.y,vertex.position.z,(int)Finish);
                    effort[i]=matrix.MultiplyVector(PlayerStudio.Expression(vertex.position));
                    normal = studio.SculptNormal(vertex.position,normal,point-vertex.blink*studio.restingLids);
                }
                if (blink != Vector3.zero) blink = studio.Sculpt(vertex.position+blink,false)-point;
            }
            surfaceTextureCoordinates[id] = new Vector3(vertex.uv.x, vertex.uv.y,
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.060f, .005f, vertex.position.y)));
            portraitNormals[i] = normals.MultiplyVector(normal).normalized;
            if (eyelids!=null) eyelids[i]=matrix.MultiplyVector(blink);
        }
        for(int i=0;i<portrait.triangles.Length;i+=3)
        {
            var v=portrait.vertices[portrait.triangles[i]];
            if (studio && v.material==PlayerHeads.Material.SculptedHair &&
                (studio.haircut==PlayerStudio.Cut.Shaved ||
                (studio.haircut==PlayerStudio.Cut.Crop && v.uv.x>=0))) continue;
            for(int j=0;j<3;j++) triangles.Add(portraitStart+portrait.triangles[i+j]);
        }
    }

    public void AddCrest(Transform chest, bool home, Func<float,float,Vector3> point)
    {
        Select(chest);
        Finish=home?Surface.AtlasCrest:Surface.NovaCrest;
        hasSurfaceTextureCoordinates=true;
        const int cells=8, span=cells+1;
        int first=vertices.Count;
        for (int y=0; y<=cells; y++)
        for (int x=0; x<=cells; x++)
        {
            float u=x/(float)cells, v=y/(float)cells;
            int index=Vertex(point(u,v),Color.white);
            surfaceTextureCoordinates[index]=new Vector3(1f-u,v,0f);
            if (x==0 || y==0) continue;
            int corner=first+(y-1)*span+x-1;
            Tri(corner,corner+1,corner+span);
            Tri(corner+1,corner+span+1,corner+span);
        }
    }

    public void Loft(Transform bone, Color color, int sides, params Slice[] rings)
    {
        LoftWeighted(bone,null,null,color,sides,rings);
    }

    public void LoftWeighted(Transform bone,Transform joint,float[] blend,Color color,int sides,params Slice[] rings)
    {
        Loft(bone,joint,blend,color,sides,null,rings);
    }

    public void LoftShaped(Transform bone,Color color,int sides,Func<Vector3,float,Vector3> shape,params Slice[] rings)
    {
        Loft(bone,null,null,color,sides,shape,rings);
    }

    void Loft(Transform bone,Transform joint,float[] blend,Color color,int sides,Func<Vector3,float,Vector3> shape,Slice[] rings)
    {
        int jointId=0;
        if(joint) { Select(joint); jointId=weight.boneIndex0; }
        Select(bone);
        int boneId=weight.boneIndex0;
        void Skin(int row)
        {
            float f=blend==null?0:blend[row];
            // Unity's legacy BoneWeight representation expects descending weights.
            weight=f>.5f
                ? new BoneWeight {boneIndex0=jointId,weight0=f,boneIndex1=boneId,weight1=1-f}
                : new BoneWeight {boneIndex0=boneId,weight0=1-f,boneIndex1=jointId,weight1=f};
        }
        int first = vertices.Count;
        for (int r = 0; r < rings.Length; r++)
        {
            Skin(r);
            for (int s = 0; s < sides; s++)
            {
                float angle = 2 * Mathf.PI * s / sides;
                Vector3 point = rings[r].At(angle);
                Vertex(shape == null ? point : shape(point,angle), color);
                if (r == 0) continue;
                int a = first + (r-1) * sides + s, b = first + (r-1) * sides + (s+1) % sides;
                Tri(a, b, a + sides);
                Tri(b, b + sides, a + sides);
            }
        }
        Skin(0);
        int low = Vertex(new Vector3(0, rings[0].y, rings[0].z), color);
        Slice last = rings[rings.Length-1];
        Skin(rings.Length-1);
        int high = Vertex(new Vector3(0, last.y, last.z), color);
        int top = first + (rings.Length-1) * sides;
        for (int s = 0; s < sides; s++)
        {
            int next = (s+1) % sides;
            Tri(low, first + next, first + s);
            Tri(high, top + s, top + next);
        }
    }

    public void Oval(Transform bone, Vector3 center, Vector3 radii, Color color, int sides = 10, int belts = 5, float tilt = 0)
    {
        Select(bone);
        int first = vertices.Count;
        Quaternion rotation = Quaternion.AngleAxis(tilt, Vector3.forward);
        for (int r = 1; r < belts; r++)
        {
            float angle = Mathf.PI * r / belts - .5f * Mathf.PI;
            for (int s = 0; s < sides; s++)
            {
                float theta = 2 * Mathf.PI * s / sides;
                var p = new Vector3(Mathf.Cos(angle) * Mathf.Sin(theta), Mathf.Sin(angle), Mathf.Cos(angle) * Mathf.Cos(theta));
                Vertex(center + rotation * Vector3.Scale(p, radii), color);
                if (r == 1) continue;
                int a = first + (r-2) * sides + s, b = first + (r-2) * sides + (s+1) % sides;
                Tri(a, b, a + sides); Tri(b, b+sides, a+sides);
            }
        }
        int low = Vertex(center + rotation * (Vector3.down * radii.y), color);
        int high = Vertex(center + rotation * (Vector3.up * radii.y), color);
        int top = first + (belts-2) * sides;
        for (int s=0; s<sides; s++)
        {
            int n=(s+1)%sides;
            Tri(low, first+n, first+s); Tri(high, top+s, top+n);
        }
    }

    // Use polygon winding to shade and cull the front and back decals correctly.
    public void Patch(Transform bone, Color color, params Vector3[] pts)
    {
        Select(bone);
        int first = vertices.Count;
        foreach (Vector3 point in pts) Vertex(point, color);
        for (int i=1; i<pts.Length-1; i++) Tri(first, first+i, first+i+1);
    }

    // Follow the shirt sidewall on its actual elliptical surface.
    public void Panel(Transform bone, Color color, Slice[] rows, float startDeg, float endDeg, float taper = 0)
    {
        Select(bone);
        int first = vertices.Count;
        const int steps = 4;
        for (int r = 0; r < rows.Length; r++)
        {
            float t = (float)r / (rows.Length-1);
            for (int i=0; i<=steps; i++)
            {
                float angle = Mathf.Lerp(startDeg, endDeg, (float)i/steps) + taper*t;
                var pos = rows[r].At(angle*Mathf.Deg2Rad);
                pos.x *= 1.013f;
                pos.z += Mathf.Cos(angle*Mathf.Deg2Rad) * .0022f;
                Vertex(pos, color);
                if (r == 0 || i == 0) continue;
                int v = first + r*(steps+1)+i, a=v-steps-2;
                Tri(a, a+1, v-1); Tri(a+1, v, v-1);
            }
        }
    }

    // Connected rings keep the lighting continuous across the temples and cheeks.
    public int Wrap(Transform bone, int sides, int rows, Func<int, int, Vector3> point,
                     Func<int, int, Color> tint, Transform secondBone=null, Func<int,float> secondBlend=null,
                     Transform endBone=null, Func<int,float> endBlend=null)
    {
        int secondId=0;
        if(secondBone)
        {
            Select(secondBone);
            secondId=weight.boneIndex0;
        }
        int endId=endBone?Bone(endBone):0;
        Select(bone);
        int first=vertices.Count, primaryId=weight.boneIndex0;
        for (int row = 0; row < rows; row++)
        {
            float atEnd=endBone?endBlend(row):0f;
            if(atEnd>0f)
                weight=BlendBones(primaryId,endId,atEnd);
            else if(secondBone)
            {
                float blend=secondBlend(row);
                weight=BlendBones(primaryId,secondId,blend);
            }
            for (int col = 0; col < sides; col++)
            {
                Vertex(point(col, row), tint(col, row));
                if (row == 0) continue;
                int prev = first + (row - 1) * sides;
                int a = prev + col, b = prev + (col + 1) % sides;
                Tri(a, b, a + sides);
                Tri(b, b + sides, a + sides);
            }
        }
        return first;
    }

    public void AddJerseyFlex(int first,int columns,int rows,Func<int,int,(Vector3 trail,Vector3 sweep)> fold)
    {
        var trail=new Vector3[rows*columns];
        var right=new Vector3[rows*columns];
        var left=new Vector3[rows*columns];
        for (int row=0; row<rows; row++)
        for (int col=0; col<columns; col++)
        {
            int i=row*columns+col;
            var shape=fold(col,row);
            trail[i]=matrix.MultiplyVector(shape.trail);
            right[i]=matrix.MultiplyVector(shape.sweep);
            int mirrored=row*columns+(columns-col)%columns;
            var reflection=new Vector3(-shape.sweep.x,shape.sweep.y,shape.sweep.z);
            left[mirrored]=matrix.MultiplyVector(reflection);
        }
        shapes.Add((JerseyTrailShape,first,trail));
        shapes.Add((JerseyRightShape,first,right));
        shapes.Add((JerseyLeftShape,first,left));
    }

    public void SetSurfaceNormals(int start,Vector3[] normals)
    {
        var space=matrix.inverse.transpose;
        for (int i=0; i<normals.Length; i++) normals[i]=space.MultiplyVector(normals[i]).normalized;
        normalOverrides.Add((start,normals));
    }

    // Original athletic block numerals. Continuous strokes carry through corners and
    // include the flag of the one, diagonal of the two and open bowl of the four.
    static readonly Vector2[][] numerals =
    {
        new[]{new Vector2(.78f,1),new Vector2(.20f,1),new Vector2(0,.87f),new Vector2(0,.13f),new Vector2(.20f,0),new Vector2(.78f,0),new Vector2(1,.13f),new Vector2(1,.87f),new Vector2(.78f,1)},
        new[]{new Vector2(.08f,.81f),new Vector2(.58f,1),new Vector2(.58f,0)},
        new[]{new Vector2(0,.81f),new Vector2(.04f,.91f),new Vector2(.23f,1),new Vector2(.77f,1),new Vector2(1,.87f),new Vector2(1,.69f),new Vector2(.06f,.14f),new Vector2(0,0),new Vector2(1,0)},
        new[]{new Vector2(0,1),new Vector2(.97f,1),new Vector2(.97f,.90f),new Vector2(.41f,.55f),new Vector2(.77f,.55f),new Vector2(1,.42f),new Vector2(1,.14f),new Vector2(.79f,0),new Vector2(.16f,0),new Vector2(0,.10f)},
        new[]{new Vector2(.77f,0),new Vector2(.77f,1),new Vector2(.61f,1),new Vector2(0,.38f),new Vector2(0,.31f),new Vector2(1,.31f)},
        new[]{new Vector2(1,1),new Vector2(.04f,1),new Vector2(0,.55f),new Vector2(.74f,.55f),new Vector2(1,.40f),new Vector2(1,.13f),new Vector2(.78f,0),new Vector2(.19f,0),new Vector2(0,.12f)},
        new[]{new Vector2(.89f,1),new Vector2(.37f,1),new Vector2(0,.75f),new Vector2(0,.13f),new Vector2(.19f,0),new Vector2(.78f,0),new Vector2(1,.13f),new Vector2(1,.41f),new Vector2(.81f,.54f),new Vector2(0,.54f)},
        new[]{new Vector2(0,1),new Vector2(1,1),new Vector2(1,.90f),new Vector2(.26f,0)},
        new[]{new Vector2(.20f,.53f),new Vector2(0,.64f),new Vector2(0,.87f),new Vector2(.19f,1),new Vector2(.8f,1),new Vector2(1,.87f),new Vector2(1,.65f),new Vector2(.78f,.53f),new Vector2(.20f,.53f),new Vector2(0,.40f),new Vector2(0,.12f),new Vector2(.19f,0),new Vector2(.80f,0),new Vector2(1,.12f),new Vector2(1,.40f),new Vector2(.78f,.53f)},
        new[]{new Vector2(.13f,0),new Vector2(.62f,0),new Vector2(1,.25f),new Vector2(1,.87f),new Vector2(.81f,1),new Vector2(.20f,1),new Vector2(0,.87f),new Vector2(0,.61f),new Vector2(.20f,.49f),new Vector2(1,.49f)}
    };

    public void Number(Transform bone, int number, float cy, float height, bool front,
                       Func<float, float, float> zAt, Color color, float xCenter = 0, float strokeScale=1f)
    {
        string word = Mathf.Clamp(number, 0, 99).ToString();
        float width = height * .48f, spacing = width + height * .21f;
        Select(bone);
        for (int digit = 0; digit < word.Length; digit++)
        {
            var path = numerals[word[digit] - '0'];
            float center = xCenter + (digit - (word.Length - 1) * .5f) * spacing;
            Vector2 Position(int i)
            {
                var pt = path[i];
                return new Vector2(center + (pt.x - .5f) * width + (pt.y - .5f) * height * .055f,
                                   cy + (pt.y - .5f) * height);
            }
            bool closed = path[0] == path[path.Length - 1];
            Vector2 HalfStroke(int i)
            {
                Vector2 pt = Position(i);
                int prev = i == 0 && closed ? path.Length - 2 : Mathf.Max(0, i - 1);
                int next = i == path.Length - 1 && closed ? 1 : Mathf.Min(i + 1, path.Length - 1);
                Vector2 enter = (pt - Position(prev)).normalized, leave = (Position(next) - pt).normalized;
                Vector2 tangent = (enter + leave).normalized;
                return Vector2.Perpendicular(tangent) * (height * .063f * strokeScale /
                    Mathf.Max(.55f, Vector2.Dot(tangent, enter.sqrMagnitude > 0 ? enter : leave)));
            }
            void StrokeRow(Vector2 pt,Vector2 edge)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 xy = pt + side * edge;
                    float x = front ? -xy.x : xy.x;
                    Vertex(new Vector3(x, xy.y, zAt(x, xy.y)), color);
                }
            }
            var start=Position(0);
            var startEdge=HalfStroke(0);
            StrokeRow(start,startEdge);
            for (int i = 1; i < path.Length; i++)
            {
                var end=Position(i);
                var endEdge=HalfStroke(i);
                // A long segment on a numeral should follow the ripples in the garment.
                int steps=Mathf.Max(1,Mathf.CeilToInt((end-start).magnitude/.012f));
                for(int s=1;s<=steps;s++)
                {
                    int previous=vertices.Count-2;
                    float t=s/(float)steps;
                    StrokeRow(start+(end-start)*t,startEdge+(endEdge-startEdge)*t);
                    Tri(previous,previous+1,previous+2);
                    Tri(previous+1,previous+3,previous+2);
                }
                start=end;
                startEdge=endEdge;
            }
        }
    }

    public Mesh Install(SkinnedMeshRenderer renderer, Material kit, Transform hips)
    {
        Mesh mesh=new Mesh { name="Footballer • original skinned kit" };
        if (vertices.Count > ushort.MaxValue)
            mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, materialCoordinates);
        if (hasSurfaceTextureCoordinates) mesh.SetUVs(1, surfaceTextureCoordinates);
        mesh.SetTriangles(triangles,0);
        mesh.boneWeights=weights.ToArray();
        Matrix4x4[] bind=new Matrix4x4[bones.Count];
        for(int i=0;i<bind.Length;i++) bind[i]=bones[i].worldToLocalMatrix * root.localToWorldMatrix;
        mesh.bindposes=bind;
        mesh.RecalculateNormals();
        Vector3[] normals = mesh.normals;
        if (normalOverrides.Count>0)
        {
            foreach (var surface in normalOverrides)
                Array.Copy(surface.normals,0,normals,surface.start,surface.normals.Length);
            mesh.normals = normals;
        }
        var tangents=new Vector4[normals.Length];
        for (int i=0; i<normals.Length; i++)
        {
            Vector3 normal=normals[i];
            Vector3 across=Vector3.Cross(Mathf.Abs(normal.y)>.98f?Vector3.forward:Vector3.up,normal).normalized;
            tangents[i]=new Vector4(across.x,across.y,across.z,1f);
        }
        mesh.tangents=tangents;
        if (shapes.Count>0)
        {
            var delta=new Vector3[vertices.Count];
            foreach (var shape in shapes)
            {
                Array.Copy(shape.delta,0,delta,shape.start,shape.delta.Length);
                mesh.AddBlendShapeFrame(shape.name,100,delta,null,null);
                Array.Clear(delta,shape.start,shape.delta.Length);
            }
        }
        mesh.RecalculateBounds();
        renderer.bones=bones.ToArray();
        renderer.rootBone=hips;
        renderer.sharedMesh=mesh;
        renderer.sharedMaterial=kit;
        renderer.quality=hasThreeBoneWeights ? SkinQuality.Bone4 : SkinQuality.Bone2;
        // Local bounds are relative to the root bone's bind origin. Include a keeper lunge.
        renderer.localBounds=new Bounds(Vector3.zero, new Vector3(3.8f,4.5f,3.8f));
        renderer.skinnedMotionVectors=false;
        return mesh;
    }
}
