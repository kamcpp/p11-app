using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// All dimensions are real meters. This scene has no physics colliders or authority over play.
public static class MatchPitch
{
    public static void Build(Transform parent, float length, float width)
    {
        var root = new GameObject("Groundskeeping").transform;
        root.SetParent(parent, false);
        var grassShader = Resources.Load<Shader>("FootballGrass");
        var grass = new Material(grassShader) { name = "Stadium ryegrass & paint" };
        grass.SetVector("_PitchSize", new Vector4(length, width, 0, 0));
        var fibres = Resources.Load<Texture2D>("TurfFibres");
        fibres.anisoLevel = 8;
        fibres.filterMode = FilterMode.Trilinear;
        fibres.wrapMode = TextureWrapMode.Repeat;
        grass.SetTexture("_TurfTex", fibres);
        var ryegrass = Resources.Load<Texture2D>("MatchMaterials/RyegrassCut");
        if (ryegrass)
        {
            grass.SetTexture("_RyegrassTex", ryegrass);
            grass.SetFloat("_RyegrassBlend", .72f);
        }
        var field = new Mesh { name = "Playing field and grass apron" };
        float x = length * .5f + 5.5f;
        float z = width * .5f + 4.5f;
        field.vertices = new[] { new Vector3(-x,0,-z), new Vector3(-x,0,z), new Vector3(x,0,z), new Vector3(x,0,-z) };
        field.uv = new[] { new Vector2(-x,-z), new Vector2(-x,z), new Vector2(x,z), new Vector2(x,-z) };
        var grain = new Vector4(1,0,0,-1);
        field.tangents = new[] { grain, grain, grain, grain };
        field.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        field.RecalculateNormals();
        ApplyMesh(root, "Cut grass", field, grass, false);
        root.gameObject.AddComponent<TurfDetail>().Initialize(grass);
        parent.gameObject.AddComponent<BootContactShadows>().Initialize(parent,length,width);

        var enamel = Finish("Goal frames · powder white", new Color32(241,243,239,255), .36f, .02f);
        var twine = Finish("Braided ivory cord", new Color32(225,228,223,255), .10f, 0);
        var netShader = Resources.Load<Shader>("GoalNetResponse");
        var knit=Resources.Load<Texture2D>("MatchMaterials/JerseyKnit");
        if (netShader != null && netShader.isSupported)
        {
            twine.shader = netShader;
            if (knit)
            {
                twine.SetTexture("_Braid",knit);
                twine.SetFloat("_BraidStrength",1);
            }
        }
        var hardware = Finish("Tension cable & hinges", new Color32(111,126,127,255), .52f, .42f);
        FinishAlloy(enamel,true);
        FinishAlloy(hardware,false);
        bool small = length < 60;
        for (int side = -1; side <= 1; side += 2)
            BuildGoal(root, side, length*.5f, small ? 3 : 7.32f, small ? 2 : 2.44f, enamel, twine, hardware);

        if (!small) BuildDugouts(root, length, width, hardware);

        var poleMesh = new TubeMesh();
        var flagCloth = new[]
        {
            Finish("Flag · saffron", new Color32(251,191,55,255), .12f, 0),
            Finish("Flag · vermilion", new Color32(229,73,51,255), .12f, 0)
        };
        var fabricShader=Resources.Load<Shader>("FlagRipstop");
        if (fabricShader && fabricShader.isSupported && knit)
            foreach (var cloth in flagCloth)
            {
                cloth.shader=fabricShader;
                cloth.SetTexture("_Weave",knit);
            }
        var fixtures=GroundFixtureModel.Shared;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new Vector3((i < 2 ? -1 : 1)*length*.5f, 0, (i%2 == 0 ? -1 : 1)*width*.5f);
            poleMesh.Rod(p, p+Vector3.up*1.58f, .018f, 10);
            if (fixtures!=null)
                ApplyMesh(root,"Corner flag mast collars",fixtures.flagMount,enamel,false).transform.localPosition=p;
            var flag = new GameObject("Wind pennant " + (i+1)).AddComponent<PitchFlagWind>();
            flag.transform.SetParent(root, false);
            flag.transform.localPosition = p + Vector3.up*1.55f;
            flag.Initialize(flagCloth, i*1.82f);
        }
        ApplyMesh(root, "Corner poles", poleMesh.Finish("Flagstaffs"), enamel);
    }

    static void BuildGoal(Transform root, int side, float halfLength, float width, float clearance, Material paint, Material netMaterial, Material metal)
    {
        var goal = new GameObject(side < 0 ? "West goal" : "East goal").transform;
        goal.SetParent(root, false);
        goal.localPosition = new Vector3(side*halfLength,0,0);
        bool fullSize = width >= 4;
        float postRadius = fullSize ? .06f : .059f;
        // The outdoor dimensions describe the clear opening. Align the tube
        // centers with the collision surfaces used by the match simulation.
        float half = width * .5f + (fullSize ? postRadius : .054f);
        float height = clearance + (fullSize ? postRadius : 0f);
        float back = fullSize ? 2.18f : 1.35f;
        float top = back*.78f;
        var frame = new TubeMesh();
        var twine = new TubeMesh();
        var tension = new TubeMesh();
        var fixtures=GroundFixtureModel.Shared;
        Vector3 outward = Vector3.right * side;

        void NetClip(Vector3 at, Vector3 edge)
        {
            // The tie is recessed on the back of the frame, outside the goal mouth.
            var mount = at + outward * .051f;
            var eye = mount + outward * .034f;
            tension.Rod(mount - edge * .012f, eye, .0046f, 6);
            tension.Rod(eye, mount + edge * .012f, .0046f, 6);
        }

        // Back panel is bowed out at mid-height, sides and roof sag between supports.
        Vector3 NetPoint(float along, float across, float high)
        {
            float sinWidth = Mathf.Max(0, 1-across*across);
            float sinHeight = Mathf.Sin(high*Mathf.PI);
            float sinDepth = Mathf.Sin(along*Mathf.PI);
            float x = along*(Mathf.Lerp(back,top,high) + .10f*sinWidth*sinHeight);
            float y = Mathf.Lerp(.032f,height,high) - high*(.075f*sinWidth*along + .035f*sinDepth);
            float z = across*(half-.035f*sinHeight*along+.018f*sinDepth);
            return new Vector3(side*x,y,z);
        }
        // Vertical knots and paired diagonals form six-sided cells. End strands are clipped to each seam.
        void Honeycomb(float span, float rise, System.Func<float,float,Vector3> surface)
        {
            int cols = Mathf.Max(1,Mathf.RoundToInt(span/.15f));
            int bands = Mathf.Max(1,Mathf.RoundToInt(rise/.132f));
            Vector3 Knot(float x, float y)
            {
                float u = x/cols, v = y/bands;
                // Keep the knots along the post and tension ropes constrained.
                float loose = Mathf.Sin(Mathf.PI*u)*Mathf.Sin(Mathf.PI*v);
                u += Mathf.Sin(x*7.31f+y*3.17f)*.006f*loose/span;
                v += Mathf.Cos(x*3.73f-y*5.19f)*.009f*loose/rise;
                return surface(u,v);
            }
            void Cord(float ax, float ay, float bx, float by)
            {
                if (Mathf.Max(ax,bx)<=0 || Mathf.Min(ax,bx)>=cols) return;
                float clippedA = Mathf.Clamp(ax,0,cols);
                float clippedB = Mathf.Clamp(bx,0,cols);
                float yA = Mathf.Lerp(ay,by,Mathf.InverseLerp(ax,bx,clippedA));
                float yB = Mathf.Approximately(ax,bx) ? by : Mathf.Lerp(ay,by,Mathf.InverseLerp(ax,bx,clippedB));
                twine.Rod(Knot(clippedA,yA),Knot(clippedB,yB),.0033f,4);
            }
            for (int row = 0; row < bands; row++)
            {
                float stagger = (row%2)*.5f;
                for (int col = -1; col <= cols; col++)
                {
                    float u = col+stagger;
                    Cord(u,row,u,row+.58f);
                    Cord(u,row+.58f,u-.5f,row+1);
                    Cord(u,row+.58f,u+.5f,row+1);
                }
            }
        }
        Honeycomb(width,height,(u,v)=>NetPoint(1,2*u-1,v));
        Honeycomb(width,top,(u,v)=>NetPoint(v,2*u-1,1));
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 basePoint = NetPoint(0,s,0);
            frame.Rod(basePoint-Vector3.up*.032f, NetPoint(0,s,1)+Vector3.up*.045f, postRadius,16);
            frame.Rod(basePoint,NetPoint(1,s,0),.037f,10);
            if (fixtures!=null)
            {
                var rotation=Quaternion.LookRotation(outward);
                var seat=new Vector3(0,0,s*half);
                ApplyMesh(goal,"Recessed post socket",fixtures.sockets,paint,false).transform.SetLocalPositionAndRotation(seat,rotation);
                ApplyMesh(goal,"Net tension bracket",fixtures.clamps,metal,false).transform.SetLocalPositionAndRotation(seat,rotation);
            }
            else frame.Rod(basePoint - Vector3.up * .034f, basePoint - Vector3.up * .006f, .063f,16);
            for (float y = .16f; y < height - .12f; y += .22f)
                NetClip(new Vector3(0,y,s*half),Vector3.up);
            tension.Rod(NetPoint(1,s,0),NetPoint(1,s,1),.023f,8);
            tension.Rod(NetPoint(0,s,1),NetPoint(1,s,1),.020f,8);
            // Rear stakes sit outside the net, tensioning its upper corners.
            var stake = new Vector3(side*(back+.48f),0,s*(half+.25f));
            tension.Rod(stake,stake+Vector3.up*(height+.32f),.032f,10);
            tension.Rod(stake+Vector3.up*(height+.26f),NetPoint(1,s,1),.009f,6);
            Honeycomb(back,height,(u,v)=>NetPoint(u,s,v));
        }
        frame.Rod(NetPoint(0,-1,1),NetPoint(0,1,1),postRadius,16);
        for (float z = -half + .16f; z < half - .12f; z += .22f)
            NetClip(new Vector3(0,height,z),Vector3.forward);
        frame.Rod(NetPoint(1,-1,0),NetPoint(1,1,0),.039f,10);
        tension.Rod(NetPoint(1,-1,1),NetPoint(1,1,1),.013f,8);
        ApplyMesh(goal, "Enamel posts and crossbar", frame.Finish("Tubular frame"), paint);
        ApplyMesh(goal, "Cable stays", tension.Finish("Stays"), metal);
        var net = ApplyMesh(goal, "Hand-tied net", twine.Finish("Woven goal net"), netMaterial);
        net.gameObject.AddComponent<GoalNetResponse>().Initialize(side,back,half,height);
    }

    // Shelters sit on the far apron, between the technical-area paint and the LED ribbon.
    static void BuildDugouts(Transform parent, float length, float width, Material metal)
    {
        var graphite = Finish("Shelter · graphite cladding", new Color32(55,66,72,255), .36f, .14f);
        var edge = Finish("Shelter · brushed edge rail", new Color32(160,173,174,255), .45f, .30f);
        foreach (var panel in new[] { graphite, edge })
        {
            FinishAlloy(panel,false);
            if (panel.HasProperty("_Shelter")) panel.SetFloat("_Shelter",panel == edge ? 2f : 1f);
        }
        var seats = new[] {
            Finish("Home shell", new Color32(33,78,75,255), .24f, .03f),
            Finish("Away shell", new Color32(104,52,47,255), .24f, .03f)
        };
        var upholstery = new[] {
            Finish("Home upholstery", new Color32(57,106,101,255), .16f, 0),
            Finish("Away upholstery", new Color32(154,84,64,255), .16f, 0)
        };
        var model=TechnicalAreaModel.Shared;
        Mesh seatShell=null, padsMesh=null, pipingMesh=null;
        Material panelGlass=null;
        if (model!=null)
        {
            seatShell=TechnicalAreaModel.RepeatSeats(model.shell);
            padsMesh=TechnicalAreaModel.RepeatSeats(model.upholstery);
            pipingMesh=TechnicalAreaModel.RepeatSeats(model.piping);
            var seatShader=Resources.Load<Shader>("ShelterSeat");
            var knit=Resources.Load<Texture2D>("MatchMaterials/JerseyKnit");
            if (seatShader && seatShader.isSupported && knit)
                foreach (var pad in upholstery)
                {
                    pad.shader=seatShader;
                    pad.SetTexture("_KnitTexture",knit);
                }
            var glassShader=Resources.Load<Shader>("ShelterGlass");
            if (glassShader && glassShader.isSupported)
                panelGlass=new Material(glassShader){name="Shelter · formed polycarbonate"};
        }
        Vector2[] canopy = {
            new Vector2(1.72f,2.13f), new Vector2(1.75f,2.22f),
            new Vector2(2.28f,2.27f), new Vector2(2.72f,2.21f),
            new Vector2(3.00f,2.07f), new Vector2(3.16f,1.82f),
            new Vector2(3.23f,1.43f), new Vector2(3.23f,.15f)
        };
        Vector3 At(float along, Vector2 section) => new Vector3(along,section.y,section.x);
        for (int team = 0; team < 2; team++)
        {
            var shelter = new GameObject(team == 0 ? "Home technical area" : "Away technical area").transform;
            shelter.SetParent(parent,false);
            shelter.localPosition = new Vector3((team*2-1)*length*.11f,0,width*.5f);
            var shell = new TubeMesh();
            var rails = new TubeMesh();
            var trim = new TubeMesh();
            var pads = new TubeMesh();
            var cushions = new TubeMesh();
            const float end = 3.52f;
            for (int k = 0; k+1 < canopy.Length; k++)
            {
                var a = At(-end,canopy[k]); var b = At(end,canopy[k]);
                var c = At(end,canopy[k+1]); var d = At(-end,canopy[k+1]);
                shell.DoublePanel(a,b,c,d);
                trim.Rod(a,d,.032f,8);
                trim.Rod(b,c,.032f,8);
                if (k == 2 || k == 5)
                    rails.Rod(At(-end, canopy[k]) + new Vector3(0, -.022f, -.012f),
                        At(end, canopy[k]) + new Vector3(0, -.022f, -.012f), .019f, 8);
            }
            trim.Rod(At(-end,canopy[0]),At(end,canopy[0]),.035f,10);
            rails.Rod(new Vector3(-end,.37f,2.53f),new Vector3(end,.37f,2.53f),.05f,8);
            for (int seat = 0; seat < 9; seat++)
            {
                float centre = (seat-4)*.74f;
                var basePoint = new Vector3(centre,TouchlineCast.TechnicalPadHeight,2.55f);
                rails.Rod(basePoint,basePoint + Vector3.up*.41f,.045f,8);
                if (model!=null) continue;
                // Bucket cushion, tilted lumbar panel, tapered headrest and raised side bolsters.
                Vector3 P(float dx, float h, float z) => new Vector3(centre+dx,h,z);
                pads.DoublePanel(P(-.265f,.46f,2.22f),P(.265f,.46f,2.22f),P(.24f,.43f,2.63f),P(-.24f,.43f,2.63f));
                pads.DoublePanel(P(-.24f,.43f,2.63f),P(.24f,.43f,2.63f),P(.26f,1.02f,2.77f),P(-.26f,1.02f,2.77f));
                pads.DoublePanel(P(-.26f,1.02f,2.77f),P(.26f,1.02f,2.77f),P(.15f,1.25f,2.79f),P(-.15f,1.25f,2.79f));
                for (int side=-1; side<=1; side+=2)
                    pads.DoublePanel(P(side*.26f,1.02f,2.77f),P(side*.24f,.43f,2.63f),
                        P(side*.29f,.49f,2.36f),P(side*.29f,.95f,2.66f));
                // A slightly rounded inset cushion leaves the shell visible at its edges.
                // The front offset avoids coplanar cloth and polymer at distant camera angles.
                cushions.DoublePanel(P(-.214f,.478f,2.252f),P(.214f,.478f,2.252f),
                    P(.199f,.460f,2.595f),P(-.199f,.460f,2.595f));
                cushions.DoublePanel(P(-.197f,.460f,2.592f),P(.197f,.460f,2.592f),
                    P(.205f,.986f,2.723f),P(-.205f,.986f,2.723f));
                cushions.DoublePanel(P(-.205f,.986f,2.723f),P(.205f,.986f,2.723f),
                    P(.121f,1.218f,2.748f),P(-.121f,1.218f,2.748f));
            }
            ApplyMesh(shelter,"Curved shelter",shell.Finish("Canopy skin"),graphite);
            ApplyMesh(shelter,"Structural frame",rails.Finish("Shelter rails"),metal);
            ApplyMesh(shelter,"Brushed edge trim",trim.Finish("Shelter edge trim"),edge);
            ApplyMesh(shelter,"Substitutes' seat shells",seatShell ?? pads.Finish("Bucket seats"),seats[team]);
            ApplyMesh(shelter,"Substitutes' cushion inserts",padsMesh ?? cushions.Finish("Bucket seat upholstery"),upholstery[team],false);
            if (model!=null)
            {
                ApplyMesh(shelter,"Stitched seat piping",pipingMesh,edge,false);
                ApplyMesh(shelter,"Polycarbonate edge gaskets",model.seals,graphite,false);
                if (panelGlass) ApplyMesh(shelter,"Semi-clear shelter side wings",model.panes,panelGlass,false);
            }
        }
    }

    public static Transform CreateBall(Transform parent) => PitchBall.Build(parent);

    internal static void FinishAlloy(Material material,bool powderCoat)
    {
        var alloy=Resources.Load<Texture2D>("MatchMaterials/AnodisedAlloy");
        var shader=Resources.Load<Shader>("PitchMetal");
        if (!alloy || !shader || !shader.isSupported) return;
        material.shader=shader;
        material.SetTexture("_Alloy",alloy);
        material.SetFloat("_PowderCoat",powderCoat?1f:0f);
    }

    internal static Material Finish(string name, Color32 colour, float gloss, float metal)
    {
        var mat = new Material(Shader.Find("Standard")) { name = name, color = colour };
        mat.SetFloat("_Glossiness",gloss);
        mat.SetFloat("_Metallic",metal);
        return mat;
    }

    internal static MeshRenderer ApplyMesh(Transform parent, string name, Mesh mesh, Material material, bool shadows = true)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent,false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return renderer;
    }

    // Parallel rings share normals across each rod. The net is one draw per goal.
    sealed class TubeMesh
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> triangles = new List<int>();
        public void DoublePanel(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            void Face(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
            {
                int start = vertices.Count;
                Vector3 normal = Vector3.Cross(v1-v0,v2-v0).normalized;
                vertices.Add(v0); vertices.Add(v1); vertices.Add(v2); vertices.Add(v3);
                for (int i=0; i<4; i++)
                {
                    normals.Add(normal);
                    uv.Add(Vector2.zero);
                }
                triangles.Add(start); triangles.Add(start+1); triangles.Add(start+2);
                triangles.Add(start); triangles.Add(start+2); triangles.Add(start+3);
            }
            Face(a,b,c,d);
            Face(d,c,b,a);
        }
        public void Rod(Vector3 a, Vector3 b, float radius, int sides)
        {
            Vector3 link=b-a;
            float length=link.magnitude;
            Vector3 axis=length>1e-6f ? link/length : Vector3.up;
            Vector3 refAxis = Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right;
            Vector3 right = Vector3.Cross(axis,refAxis).normalized;
            Vector3 forward = Vector3.Cross(axis,right);
            int start = vertices.Count;
            float strand=Mathf.Repeat(19.4f*a.x+23.1f*a.y+47.2f*a.z,1);
            for (int i = 0; i < sides; i++)
            {
                float theta = i*2*Mathf.PI/sides;
                Vector3 radial = right*Mathf.Cos(theta)+forward*Mathf.Sin(theta);
                vertices.Add(a+radius*radial); vertices.Add(b+radius*radial);
                normals.Add(radial); normals.Add(radial);
                uv.Add(new Vector2(strand,0));
                uv.Add(new Vector2(strand,length));
                int s = start+2*i, next = start+2*((i+1)%sides);
                triangles.Add(s); triangles.Add(next); triangles.Add(s+1);
                triangles.Add(next); triangles.Add(next+1); triangles.Add(s+1);
            }
        }
        public Mesh Finish(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0);
            return mesh;
        }
    }
}
