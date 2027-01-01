using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;

// Parametric home ground. All architecture, people and stadium graphics are
// generated here in meters, around the TypeScript controller's pitch.
public static class StadiumBowl
{
    /// <summary>The height of the seating under a point of the ground (x along the pitch, z across, from its center),
    /// meters: 0 on the pitch's side of the stands' front wall; a lower-tier row's tread, its walkway, an upper-tier
    /// row's, the stand's top behind its last row (P11: the watcher's camera never below the seats, kam: "do not let
    /// the camera go below the supporter seats").</summary>
    public static float SeatHeight(float length, float width, bool blueHour, float x, float z) =>
        SeatHeight(new Layout(length, width, blueHour), Depth(new Layout(length, width, blueHour), x, z, out _));

    /// <summary>How far a point of the ground lies beyond the stands' front wall, meters (below 0 on the pitch's side),
    /// and the way out from the pitch there: the wall straight along each side, a quarter circle at each corner.</summary>
    static float Depth(Layout l, float x, float z, out Vector2 outward)
    {
        float qx = Mathf.Abs(x) - l.cx, qz = Mathf.Abs(z) - l.cz;
        if (qx > 0f && qz > 0f)
        {
            outward = new Vector2(Mathf.Sign(x) * qx, Mathf.Sign(z) * qz).normalized;
            return Mathf.Sqrt(qx * qx + qz * qz) - l.radius;
        }
        outward = qx > qz ? new Vector2(Mathf.Sign(x), 0f) : new Vector2(0f, Mathf.Sign(z));
        return Mathf.Max(qx, qz) - l.radius;
    }

    /// <summary>The lowest height of the bowl's roof (its crown at a gallery's ends), meters: the ceiling of the
    /// watcher's camera.</summary>
    public static float Ceiling(float length, float width, bool blueHour) => new Layout(length, width, blueHour).rearY + 5.45f;

    /// <summary>A camera's place kept inside the bowl (kam: "the limits are the ground and the ceiling of the bowl,
    /// never behind or under the support seats"): no farther out than the stand's last row, no lower than `clearance`
    /// above the seats under it nor than half a meter above the grass, no higher than the roof.</summary>
    public static Vector3 KeepInside(float length, float width, bool blueHour, Vector3 eye, float clearance)
    {
        var l = new Layout(length, width, blueHour);
        float depth = Depth(l, eye.x, eye.z, out var outward);
        if (depth > l.rear)
        {
            eye.x -= outward.x * (depth - l.rear);
            eye.z -= outward.y * (depth - l.rear);
            depth = l.rear;
        }
        float floor = Mathf.Max(.5f, depth > 0f ? SeatHeight(l, depth) + clearance : 0f);
        eye.y = Mathf.Clamp(eye.y, floor, Mathf.Max(floor, l.rearY + 5.45f));
        return eye;
    }

    static float SeatHeight(Layout l, float depth)
    {
        if (depth <= 0f) return 0f;
        if (depth < l.RowDepth(l.lowerRows))
        {
            int row = 0;
            while (row + 1 < l.lowerRows && l.RowDepth(row + 1) <= depth) row++;
            return l.RowHeight(row);
        }
        if (depth < l.upperDepth) return l.RowHeight(l.lowerRows);
        if (depth < l.rear) return l.upperY + Mathf.Floor((depth - l.upperDepth) / .92f) * .55f;
        return l.rearY;
    }

    public static StadiumScoreboard Build(Transform parent, float length, float width, bool blueHour = false)
    {
        StadiumScoreboard built = null;
        for (var parts = Parts(parent, length, width, blueHour); parts.MoveNext();) built = parts.Current;
        return built;
    }

    /// <summary>The ground built a part at a time, its materials and then each of its eight sections: null after each part, and
    /// at the end its scoreboard. In one go it held the app 2 s before "Loading P11…" was drawn (measured).</summary>
    public static System.Collections.Generic.IEnumerator<StadiumScoreboard> Parts(Transform parent, float length, float width, bool blueHour, bool background = false)
    {
        var root = new GameObject(blueHour ? "Blue Hour ground" : "North stand ground");
        root.transform.SetParent(parent, false);
        var owner = root.AddComponent<BowlSightline>();
        owner.SetWidth(width);
        var atlas = BowlGraphics.Palette();
        var graphics = BowlGraphics.Ribbons(blueHour);
        owner.Own(atlas); owner.Own(graphics);
        yield return null;
        var finish = Resources.Load<Shader>("BowlArchitecturalFinish");
        Material concrete;
        if (finish && finish.isSupported)
        {
            var finishDetail = BowlGraphics.FinishDetail();
            owner.Own(finishDetail);
            concrete = new Material(finish) { name = "Concrete and coated steel", mainTexture = atlas };
            concrete.SetTexture("_FinishTex",finishDetail);
            concrete.SetFloat("_TunnelEntrance",width*.5f+7f-3.67f);
            var aggregate = Resources.Load<Texture2D>("MatchMaterials/PrecastConcrete");
            if (aggregate)
            {
                concrete.SetTexture("_ConcreteTex",aggregate);
                concrete.SetFloat("_PrecastBlend",1f);
            }
            var alloy = Resources.Load<Texture2D>("MatchMaterials/AnodisedAlloy");
            if (alloy)
            {
                concrete.SetTexture("_AlloyTex",alloy);
                concrete.SetFloat("_AlloyBlend",1f);
            }
        }
        else
        {
            concrete = Surface("BowlLit", "Standard", "Stadium surfaces", atlas);
            concrete.SetFloat("_Glossiness", .16f);
        }
        var supporterShader = Resources.Load<Shader>("BowlCrowdMotion");
        var supporters = concrete;
        if (supporterShader != null && supporterShader.isSupported)
        {
            supporters = new Material(supporterShader) { name = "Animated supporters", mainTexture = atlas };
            var faces=Resources.Load<Texture2D>("MatchMaterials/CrowdFaces");
            if (faces)
            {
                supporters.SetTexture("_CrowdFaces",faces);
                supporters.SetFloat("_PortraitBlend",.78f);
            }
            owner.Own(supporters);
        }
        Material seated = null;
        if (!blueHour)
        {
            var shader = Resources.Load<Shader>("BowlSeatedFans");
            var fans = Resources.Load<Texture2D>("MatchMaterials/SeatedFans");
            if (shader && shader.isSupported && fans)
            {
                seated = new Material(shader) { name = "Seated supporters", mainTexture = fans };
                owner.Own(seated);
            }
        }
        var glow = Surface("BowlUnlit", "Unlit/Texture", "Stadium practicals", atlas);
        var utilityShader=Resources.Load<Shader>("BowlPractical");
        var utility=glow;
        if (utilityShader && utilityShader.isSupported)
        {
            utility=new Material(utilityShader){name="Aisle and entry light fixtures",mainTexture=atlas};
            owner.Own(utility);
        }
        var led = Display("Match ribbon",graphics,1f,.013f);
        owner.Own(concrete); owner.Own(glow); owner.Own(led);
        yield return null;

        var fabric = BowlGraphics.SupporterCloth();
        owner.Own(fabric);
        var flagShader = Resources.Load<Shader>("BowlSupporterCloth");
        var flags = flagShader != null && flagShader.isSupported ?
            new Material(flagShader) { name = "Printed supporter fabric", mainTexture = fabric } :
            Surface("BowlUnlit", "Unlit/Texture", "Printed supporter fabric", fabric);
        owner.Own(flags);
        yield return null;
        if (!blueHour)
        {
            owner.DaylightArtwork(flags,BowlGraphics.SupporterCloth(true));
            owner.DaylightArtwork(led,BowlGraphics.Ribbons(false,true));
        }
        var scoreboard = root.AddComponent<StadiumScoreboard>();
        var scoreTexture = scoreboard.Initialize(owner, supporters == concrete ? null : supporters, flags, seated);
        var screen = Display("Scoreboard LEDs",scoreTexture,1.16f,.018f);
        owner.Own(screen);
        var lampShader = Resources.Load<Shader>("BowlLuminaire");
        Material lamps = glow;
        if (lampShader != null && lampShader.isSupported)
        {
            lamps = new Material(lampShader) { name = "Floodlight emitters", mainTexture = atlas };
            owner.Own(lamps);
        }
        var haloShader = Resources.Load<Shader>("BowlFloodlightHalo");
        Material halo = null;
        if (haloShader && haloShader.isSupported)
        {
            halo = new Material(haloShader) { name = "Night floodlight diffusion" };
            owner.Own(halo);
        }
        var glassShader = Resources.Load<Shader>("BowlClubGlass");
        Material glass = null;
        if (glassShader && glassShader.isSupported)
        {
            glass = new Material(glassShader) { name = "Club enclosure glazing" };
            owner.Own(glass);
        }
        var dims = new Layout(length, width, blueHour);
        var blueHourCanopy = blueHour ? AuthoredScenery.Load("BlueHourCanopy",
            "Standing-seam roof and fascia", "Cantilever and lamp housings", "Canopy floodlight lenses") : null;
        if (blueHourCanopy != null)
            foreach (var mesh in blueHourCanopy) owner.Own(mesh);
        var model = blueHourCanopy == null ? GroundFixtureModel.Shared : null;
        var fixtures = model == null ? null : new[] {
            new BowlMesh.Fixture(model.bank), new BowlMesh.Fixture(model.hanger), new BowlMesh.Fixture(model.lens, true)
        };

        // Keep only two sections in flight. All mesh reads, uploads and object
        // creation stay on the main thread. Commit in the original compass order.
#if !UNITY_STANDALONE
        background = false;
#endif
        bool prepack = background && !blueHour && BowlMesh.CanPackSupporters;
        Stand Create(int index) => new Stand(dims, index, seated, fixtures, prepack);
        Task<Stand> Generate(int index)
        {
            var stand = Create(index);
            return Task.Run(() =>
            {
                foreach (var _ in stand.Generate(null)) { }
                return stand;
            });
        }
        var pending = background && !blueHour ? new[] { Generate(0), Generate(1) } : null;
        for (int section = 0; section < 8; section++)
        {
            yield return null;
            var go = new GameObject(new[] {"North gallery","North-east curve","East end","South-east curve","South gallery","South-west curve","West end","North-west curve"}[section]);
            go.transform.SetParent(root.transform, false);
            Stand builder;
            var budget = System.Diagnostics.Stopwatch.StartNew();
            if (pending != null)
            {
                int slot = section % pending.Length;
                while (!pending[slot].IsCompleted) yield return null;
                builder = pending[slot].GetAwaiter().GetResult();
                int next = section + pending.Length;
                pending[slot] = next < 8 ? Generate(next) : null;
                budget.Restart();
            }
            else
            {
                builder = Create(section);
                foreach (var _ in builder.Generate(blueHourCanopy))
                {
                    if (budget.ElapsedMilliseconds < 8) continue;
                    yield return null;
                    budget.Restart();
                }
            }
            foreach (var entry in builder.modules)
            {
                var module = entry;
                module.root = root.transform;
                BoardModules.Add(module);
            }
            builder.stone.Finish(go.transform, "Terraces and cantilever", concrete, owner).receiveShadows = true;
            foreach (var _ in builder.BuildCrowd(go.transform, supporters, owner))
            {
                if (budget.ElapsedMilliseconds < 8) continue;
                yield return null;
                budget.Restart();
            }
            builder.lights.Finish(go.transform, "Aisle and entry lighting", utility, owner);
            owner.DaylightDetail(builder.entry.Finish(go.transform, "Tunnel framing", concrete, owner));
            owner.DaylightDetail(builder.entryLights.Finish(go.transform, "Tunnel lighting", utility, owner));
            builder.boards.Finish(go.transform, "LED boards", led, owner);
            if (glass) builder.glass.Finish(go.transform, "Club glazing", glass, owner);
            builder.SetSupporterEnd(builder.cloth.Finish(go.transform, "Flags and rail banners", flags, owner));
            builder.screens.Finish(go.transform, "End scoreboard", screen, owner);
            var shadow = builder.roofShade.Finish(go.transform, "Roof shadow", concrete, owner);
            if (shadow) shadow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            var canopy = builder.roof.Finish(go.transform, "Roof and suspension trusses", concrete, owner);
            var floodlights = builder.roofLights.Finish(go.transform, "Roof floodlights", lamps, owner);
            var diffusion = halo ? builder.lampHalo.Finish(go.transform, "Floodlight diffusion", halo, owner) : null;
            if (section >= 3 && section <= 5)
            {
                owner.NearStand(canopy); owner.NearStand(floodlights); owner.NearStand(diffusion);
            }
        }
        yield return scoreboard;
    }

    static Material Surface(string template, string shader, string name, Texture2D texture)
    {
        var source = Resources.Load<Material>(template);
        var material = source ? new Material(source) : new Material(Shader.Find(shader));
        material.name = name;
        material.mainTexture = texture;
        return material;
    }

    /// <summary>One pitch-side LED board module as built: its four corners in its stadium's space
    /// (`root`), its section, the band of the boards' artwork it shows and the slice of it (u, 0 to
    /// 1). Kept for the ads' screen-time measurement (`AdExposure`).</summary>
    public struct BoardModule
    {
        public Transform root;
        public int section, band;
        public float left, right;
        /// <summary>In the stand's ad band, not at the pitch side.</summary>
        public bool stand;
        /// <summary>In the band over the VIP glazing.</summary>
        public bool vip;
        public Vector3 a, b, c, d;
    }
    public static readonly List<BoardModule> BoardModules = new List<BoardModule>();
    /// <summary>The LED face's height of every ad band (m), the pitch-side boards' (kam, 2026-12-10:
    /// "so we have 3 bands of ad with the same height: pitch > supporters > vip").</summary>
    public const float LedHeight = .768f;
    /// <summary>The lower tier's row the stand's ad band goes in front of (kam, 2026-12-09: "add a
    /// similar wider ad row between the two group of rows when watchers sit. 3 4 rows and then a
    /// wider ad band and then watchers again"; "Option 1 but we are experimenting. the lower the
    /// more visible"): 4, the launch's `-vexusStandBandRow n`, 0 none.</summary>
    public static int StandBandRow = ReadStandBandRow();
    static int ReadStandBandRow()
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-vexusStandBandRow" && int.TryParse(args[i + 1], out var n)) return Mathf.Max(0, n);
        return 4;
    }

    static Material Display(string name,Texture2D texture,float brightness,float pitch)
    {
        var shader=Resources.Load<Shader>("StadiumLED");
        if (!shader || !shader.isSupported) return Surface("BowlUnlit","Unlit/Texture",name,texture);
        var material=new Material(shader){name=name,mainTexture=texture};
        material.SetFloat("_LightOutput",brightness);
        material.SetFloat("_DiodePitch",pitch);
        return material;
    }

    sealed class Layout
    {
        public readonly float cx, cz, radius, upperDepth, upperY, rear, rearY;
        public readonly int lowerRows, upperRows;
        public readonly bool blueHour;
        /// <summary>The lower tier's row the stand's ad band stands in front of (0: none).</summary>
        public readonly int bandRow;
        public const float BandWalk = .6f, BandRise = 1.2f;

        /// <summary>A lower-tier row's front edge, from the front wall, and its tread's height: the
        /// rows behind the stand's ad band set back by its walkway and raised by its height.</summary>
        public float RowDepth(int row) => row * .86f + (bandRow > 0 && row >= bandRow ? BandWalk : 0f);
        public float RowHeight(int row) => 1.35f + row * .43f + (bandRow > 0 && row >= bandRow ? BandRise : 0f);

        public Layout(float length, float width, bool blueHour)
        {
            this.blueHour = blueHour;
            bool full = length > 65f;
            radius = blueHour ? 5.5f : full ? 12f : 7f;
            cx = length * .5f + (full ? 8.8f : 6.4f) - radius;
            cz = width * .5f + 7f - radius;
            lowerRows = blueHour ? 13 : full ? 15 : 9;
            upperRows = blueHour ? 5 : full ? 12 : 6;
            // (the stand's ad band: after StandBandRow rows, at least two rows behind it)
            bandRow = StandBandRow > 0 && StandBandRow <= lowerRows - 2 ? StandBandRow : 0;
            upperDepth = RowDepth(lowerRows) + 1.7f;
            upperY = RowHeight(lowerRows) + 2.75f;
            rear = upperDepth + upperRows * .92f;
            rearY = upperY + upperRows * .55f;
        }

        public float Length(int s, float depth)
        {
            if ((s & 1) != 0) return Mathf.PI * .5f * (radius + depth);
            return 2f * ((s & 2) == 0 ? cx : cz);
        }

        public void Axes(int s, float u, out Vector3 center, out Vector3 tangent, out Vector3 normal)
        {
            switch (s)
            {
                case 0: center = new Vector3(Mathf.LerpUnclamped(-cx,cx,u),0,cz); break;
                case 1: center = new Vector3(cx,0,cz); break;
                case 2: center = new Vector3(cx,0,Mathf.LerpUnclamped(cz,-cz,u)); break;
                case 3: center = new Vector3(cx,0,-cz); break;
                case 4: center = new Vector3(Mathf.LerpUnclamped(cx,-cx,u),0,-cz); break;
                case 5: center = new Vector3(-cx,0,-cz); break;
                case 6: center = new Vector3(-cx,0,Mathf.LerpUnclamped(-cz,cz,u)); break;
                default: center = new Vector3(-cx,0,cz); break;
            }
            float angle = (s / 2 + ((s & 1) != 0 ? u : 0f)) * Mathf.PI * .5f;
            normal = new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
            tangent = new Vector3(normal.z,0,-normal.x);
        }
    }

    sealed class Stand
    {
        const int TerraceTread = 108, TerraceTreadMuted = 109, TerraceRiser = 110, TerraceJoint = 113;
        const int WallConcrete = 112, Coping = 114, DrainSlot = 117, DrainLip = 118, RailClip = 119;
        const int Apron = 20, Cabinet = 116;
        public readonly BowlMesh stone = new BowlMesh(), lights = new BowlMesh(), boards = new BowlMesh();
        public readonly BowlMesh entry = new BowlMesh(), entryLights = new BowlMesh();
        BowlMesh crowd = new BowlMesh(true), distant = new BowlMesh(true);
        public readonly List<BoardModule> modules = new();
        readonly BowlMesh.Fixture[] fixtures;
        readonly bool hasPortraits, packCrowd;
        readonly Material seatedMaterial;
        BowlMesh seated = new BowlMesh(true), seatedFar = new BowlMesh(true), portraits = new BowlMesh(true);
        readonly List<(BowlMesh near, BowlMesh far, BowlMesh seated, BowlMesh seatedFar, BowlMesh portraits)> chunks = new();
        public readonly BowlMesh roof = new BowlMesh(), roofLights = new BowlMesh();
        public readonly BowlMesh lampHalo = new BowlMesh();
        public readonly BowlMesh cloth = new BowlMesh(true), screens = new BowlMesh(), roofShade = new BowlMesh(), glass = new BowlMesh();
        readonly Layout layout;
        readonly int section;
        readonly int bays;
        readonly System.Random rng;
        static readonly Vector3 up = Vector3.up;

        public Stand(Layout layout, int section, Material seatedMaterial, BowlMesh.Fixture[] fixtures, bool packCrowd)
        {
            this.packCrowd = packCrowd;
            this.fixtures = fixtures;
            hasPortraits = seatedMaterial != null;
            this.seatedMaterial = seatedMaterial;
            this.layout = layout;
            this.section = section;
            bays = Mathf.Max(1, Mathf.RoundToInt(layout.Length(section, 9f) / 11f));
            rng = new System.Random(8430 + 717 * section);
        }

        float Rand() => (float)rng.NextDouble();

        Vector3 At(float u, float depth, float y)
        {
            layout.Axes(section, u, out Vector3 c, out _, out Vector3 n);
            return c + (layout.radius + depth) * n + y * up;
        }

        void Band(BowlMesh mesh, float a, float b, float depth1, float y1, float depth2, float y2, int color, bool ceiling = false)
        {
            layout.Axes(section, (a + b) * .5f, out _, out _, out Vector3 n);
            Vector3 side = -(y2 - y1) * n + (depth2 - depth1) * up;
            mesh.Quad(At(a,depth1,y1),At(b,depth1,y1),At(b,depth2,y2),At(a,depth2,y2),ceiling ? -side : side,color);
        }

        public IEnumerable<int> Generate(Mesh[] blueHourCanopy)
        {
            for (int bay = 0; bay < bays; bay++)
            {
                float a = (float)bay / bays, b = (float)(bay + 1) / bays;
                // Give the track and the front wall smooth corners.
                for (int i = 0; i < 3; i++)
                {
                    float p = Mathf.Lerp(a,b,i / 3f), q = Mathf.Lerp(a,b,(i + 1) / 3f);
                    ServiceApron(p,q);
                    if (section == 0 && bay == 0 && i == 0)
                    {
                        float hx = layout.cx + layout.radius + layout.rear + 60f;
                        float hz = layout.cz + layout.radius + layout.rear + 60f;
                        stone.Quad(new Vector3(-hx,-.19f,-hz), new Vector3(hx,-.19f,-hz),
                            new Vector3(hx,-.19f,hz), new Vector3(-hx,-.19f,hz), up, 19);
                    }
                    float mid = (a + b) * .5f;
                    float gap = 2.45f / layout.Length(section,0);
                    if (MainTunnel(bay) && p < mid + gap && q > mid - gap)
                    {
                        if (p < mid - gap) FrontWall(p, mid - gap, i, bay);
                        if (q > mid + gap) FrontWall(mid + gap, q, i, bay);
                    }
                    else FrontWall(p, q, i, bay);
                }
                // the boards: one cabinet an ad, two a bay (kam, 2026-12-10: "why does every ad
                // spot have two sections to click, it is broken between left and right !!?": three
                // cabinets a bay showed two ads, the middle one half of each)
                for (int j = 0; j < PerimeterAds.SlotsPerBand; j++)
                {
                    float p = Mathf.Lerp(a,b,(float)j / PerimeterAds.SlotsPerBand), q = Mathf.Lerp(a,b,(float)(j + 1) / PerimeterAds.SlotsPerBand);
                    float mid = (a + b) * .5f;
                    float gap = 2.45f / layout.Length(section,0);
                    if (MainTunnel(bay) && p < mid + gap && q > mid - gap)
                    {
                        if (p < mid - gap) Ribbon(p, mid - gap, 0f, 1f, j, PerimeterAds.SlotsPerBand, bay);
                        if (q > mid + gap) Ribbon(mid + gap, q, 0f, 1f, j, PerimeterAds.SlotsPerBand, bay);
                    }
                    else Ribbon(p, q, 0f, 1f, j, PerimeterAds.SlotsPerBand, bay);
                }
                bool straightStand = (section & 1) == 0;
                bool longStand = section == 0 || section == 4;
                if (!layout.blueHour || straightStand) Tier(a,b,bay,false);
                if (!layout.blueHour || longStand)
                {
                    Tier(a,b,bay,true);
                    Gallery(a,b);
                    if (blueHourCanopy != null) BlueHourCanopy(a,b,blueHourCanopy);
                    else Canopy(a,b,bay);
                }
                if (MainTunnel(bay)) PlayersTunnel((a+b)*.5f);
                if ((section == 2 || section == 6) && bay == bays/2) GoalEndScreen((a+b)*.5f);
                if (!layout.blueHour || straightStand) SupporterColors(a,b,bay);
                if (!layout.blueHour && section == 0) NorthArch(a,b,bay);
                if (bay%2 == 1 || bay == bays-1) FinishCrowdChunk();
                yield return bay;
            }
        }

        void FinishCrowdChunk()
        {
            if (packCrowd)
            {
                crowd.PackSupporters();
                distant.PackSupporters();
                seated.PackSupporters();
                seatedFar.PackSupporters();
                portraits.PackSupporters();
            }
            chunks.Add((crowd,distant,seated,seatedFar,portraits));
            seated = new BowlMesh(true);
            seatedFar = new BowlMesh(true);
            portraits = new BowlMesh(true);
            crowd = new BowlMesh(true);
            distant = new BowlMesh(true);
        }

        MaterialPropertyBlock supporterEnd;
        public void SetSupporterEnd(Renderer renderer)
        {
            if (!renderer) return;
            float away = section == 1 || section == 2 ? .97f :
                section == 6 || section == 7 ? .015f : .13f;
            if (supporterEnd == null) supporterEnd = new MaterialPropertyBlock();
            supporterEnd.SetFloat("_AwaySupport",away);
            renderer.receiveShadows = true;
            renderer.SetPropertyBlock(supporterEnd);
        }

        public IEnumerable<int> BuildCrowd(Transform parent, Material material, BowlSightline owner)
        {
            for (int i = 0; i < chunks.Count; i++)
            {
                // Each pair of bays is culled on its own. The distant figures
                // retain the exact seat, garment, skin tone and gesture of the
                // detailed rigs, so a cut between operators keeps the same crowd.
                var block = new GameObject("Supporter bays " + (2*i+1));
                block.transform.SetParent(parent,false);
                var chunk = chunks[i];
                var detail = chunk.near.Finish(block.transform,"Supporters",material,owner);
                var distantPeople = chunk.far.Finish(block.transform,"Distant supporters",material,owner);
                if (detail == null || distantPeople == null) continue;
                SetSupporterEnd(detail);
                SetSupporterEnd(distantPeople);
                var group = block.AddComponent<LODGroup>();
                var cards = chunk.portraits.Finish(block.transform,"Seated portraits",seatedMaterial,owner);
                if (cards)
                {
                    var near = chunk.seated.Finish(block.transform,"Seated supporters",material,owner);
                    var far = chunk.seatedFar.Finish(block.transform,"Distant seated supporters",material,owner);
                    SetSupporterEnd(near);
                    SetSupporterEnd(far);
                    SetSupporterEnd(cards);
                    layout.Axes(section,Mathf.Min(2*i+1f,bays-.5f)/bays,out _,out _,out var normal);
                    owner.Seating(cards,near,far,-normal);
                    group.SetLODs(new[] { new LOD(.035f,new[]{ detail,near }), new LOD(0f,new[]{ distantPeople,far }) });
                }
                else group.SetLODs(new[] { new LOD(.035f,new[]{ detail }), new LOD(0f,new[]{ distantPeople }) });
                group.localReferencePoint = block.transform.InverseTransformPoint(detail.bounds.center);
                group.size = 1.40f;
                yield return i;
            }
        }

        void DistantSupporter(Vector3 floor,Vector3 hips,Vector3 chest,Vector3 collar,
            Vector3 side,Vector3 back,float w,float size,int coat,int skin,int hair,
            int denim,bool standing,bool overhead,bool away,bool clapping,float phase)
        {
            distant.SetMovement(floor.y,phase,.61f);
            // At long range a shallow volume retains a natural shoulder line
            // and angled planes to catch the same light as the near mesh.
            var shoulder = chest - back*.018f;
            var frontHip = hips-back*.105f;
            var frontChest = shoulder-back*.117f;
            for(int sign=-1;sign<=1;sign+=2)
            {
                var edge = side*sign;
                distant.RoundQuad(hips+edge*(w*.71f),frontHip,frontChest,shoulder+edge*w,-back*.48f+edge,-back,coat);
                distant.RoundQuad(shoulder+edge*w,frontChest,collar-back*.066f,
                    collar+edge*(w*.56f),-back*.5f+edge+up*.38f,-back+up*.38f,coat);
                var knee = hips + edge*w*.51f - back*(standing ? .055f : .23f) - up*(standing ? .355f*size : .04f);
                var ankle = floor + edge*w*.54f - back*(standing ? .025f : .24f) + up*.076f;
                if (standing)
                {
                    var thigh=hips+edge*w*.48f;
                    distant.Quad(thigh-edge*.061f,thigh+edge*.061f,knee+edge*.053f,knee-edge*.053f,-back,denim);
                }
                distant.Quad(knee-edge*.053f,knee+edge*.053f,ankle+edge*.043f,ankle-edge*.043f,-back,denim);
                var elbow = shoulder+edge*(w+.072f)-up*(.19f*size)-back*.06f;
                var wrist = elbow-edge*.055f-back*.08f-up*.087f;
                if(overhead)
                {
                    elbow=shoulder+edge*(w+.125f)+up*(.15f*size)-back*.06f;
                    wrist=elbow+edge*.09f+up*(.17f*size);
                }
                if (clapping)
                {
                    elbow=shoulder+edge*(w+.05f)-up*.15f-back*.09f;
                    wrist=shoulder+edge*.085f-up*.035f-back*.22f;
                    distant.SetClap(elbow,wrist,-edge*.065f);
                }
                distant.Quad(shoulder+edge*(w-.047f),shoulder+edge*(w+.034f),elbow+edge*.039f,elbow-edge*.039f,-back,coat);
                distant.Quad(elbow-edge*.039f,elbow+edge*.039f,wrist+edge*.028f,wrist-edge*.028f,-back,overhead || clapping ? skin : coat);
                if (clapping) distant.ClearClap();
            }
            Vector3 chin=collar+up*.025f-back*.021f;
            Vector3 brow=chin+up*(.15f*size);
            Vector3 crown=brow+up*(.072f*size);
            float cheek = .086f + .011f*Mathf.Sin(phase*2.4f);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var edge=side*sign;
                distant.RoundQuad(chin+edge*(cheek*.72f),chin-back*.075f,brow-back*.089f,
                    brow+edge*cheek,-back*.30f+edge,-back,skin);
                distant.RoundQuad(brow+edge*cheek,brow-back*.089f,crown-back*.048f,
                    crown+edge*(cheek*.58f),-back*.36f+edge+up*.5f,-back+up*.5f,hair);
            }
            if (overhead)
            {
                var c=shoulder+up*(.326f*size)-back*.06f;
                var edge=side*(w+.27f);
                distant.Quad(c-edge,c+edge,c+edge-up*.056f,c-edge-up*.056f,-back,away ? 95:93);
            }
        }

        void FrontWall(float p, float q, int segment, int bay)
        {
            Band(stone,p,q,0f,0f,0f,.28f,TerraceJoint);
            Band(stone,p,q,0f,.28f,0f,1.20f,WallConcrete);
            Band(stone,p,q,-.042f,1.19f,-.042f,1.30f,Coping);
            Band(stone,p,q,-.042f,1.30f,.05f,1.30f,WallConcrete);
            Band(stone,p,q,-3.55f,.02f,-3.12f,.93f,15);
        }

        void ServiceApron(float p, float q)
        {
            const float height = .018f;
            Band(stone,p,q,-3.75f,height,-2.74f,height,Apron);
            Band(stone,p,q,-2.74f,height,-2.69f,height,DrainLip);
            Band(stone,p,q,-2.69f,height,-2.57f,height-.014f,DrainSlot);
            Band(stone,p,q,-2.57f,height-.014f,-2.52f,height,DrainLip);
            Band(stone,p,q,-2.52f,height,.15f,height,Apron);
        }

        bool MainTunnel(int bay) => section == 0 && bay == bays / 2;

        bool SeenFromBehind => section >= 3 && section <= 5;

        void Ribbon(float a, float b, float u1, float u2, int i, int segments, int bay)
        {
            float left = Mathf.Lerp(u1,u2,(float)i / segments);
            float right = Mathf.Lerp(u1,u2,(float)(i+1) / segments);
            int id = (bay + section * 3) % 4;
            if (MainTunnel(bay))
            {
                // These short end panels flank the doorway. Carry the stripe
                // artwork around the opening without cutting an advert in half.
                id = 0;
                left *= .21f;
                right *= .21f;
            }
            var lo = (id + .015f) / PerimeterAds.Bands; var hi = (id + .985f) / PerimeterAds.Bands;
            layout.Axes(section, (a+b)*.5f, out _, out _, out Vector3 n);
            // The front display sits in a physical powder-coated cabinet.
            // Keep its bevel separated from the image and from the next module.
            float margin = Mathf.Min((b-a)*.10f,.004f / layout.Length(section,-3f));
            Band(stone,a,b,-3.623f,.067f,-3.163f,.917f,Cabinet);
            // (each module kept for the ads' screen-time measurement, kam, 2026-12-09: "how many ad
            // spots we do have in stadium viewer that are in the camera view")
            modules.Add(new BoardModule {
                section = section, band = id, left = left, right = right,
                a = At(a+margin,-3.614f,.126f), b = At(b-margin,-3.614f,.126f),
                c = At(b-margin,-3.185f,.894f), d = At(a+margin,-3.185f,.894f) });
            boards.Face(At(a+margin,-3.614f,.126f),At(b-margin,-3.614f,.126f),
                At(b-margin,-3.185f,.894f),At(a+margin,-3.185f,.894f),-n,
                new Vector2(left,lo), new Vector2(right,lo), new Vector2(right,hi), new Vector2(left,hi));
            Band(stone,a,b,-3.163f,.917f,-3.04f,.937f,5);
        }

        /// <summary>The stand's ad band (kam, 2026-12-09: "a similar wider ad row between the two
        /// group of rows"; "1.2 m (Recommended)"; "Its own ads (Recommended)"): a walkway at the
        /// band's row, then an LED face 1.2 m tall in a cabinet, the ribbon's bands 4 to 7 (its own
        /// rotation's spots), one module an ad, two a bay; open where a gangway's portal comes through.</summary>
        void StandBand(float a, float b, int bay, bool portal, float gapLeft, float gapRight)
        {
            int row = layout.bandRow;
            float d0 = row * .86f, y0 = 1.35f + row * .43f;
            float face = d0 + Layout.BandWalk;
            Band(stone,a,b,d0,y0,face,y0,WallConcrete);
            Band(stone,a,b,face-.02f,y0,face-.02f,y0+Layout.BandRise+.05f,Cabinet);
            Band(stone,a,b,face-.06f,y0+Layout.BandRise+.05f,face+.02f,y0+Layout.BandRise+.05f,Coping);
            layout.Axes(section,(a+b)*.5f,out _,out _,out Vector3 n);
            int id = PerimeterAds.SupportersBand + (bay + section) % PerimeterAds.BandsEach;
            var lo = (id + .015f) / PerimeterAds.Bands; var hi = (id + .985f) / PerimeterAds.Bands;
            // (one cabinet an ad, as the pitch-side boards)
            const int segments = PerimeterAds.SlotsPerBand;
            for (int i = 0; i < segments; i++)
            {
                float p = Mathf.Lerp(a,b,(float)i/segments), q = Mathf.Lerp(a,b,(float)(i+1)/segments);
                float left = (float)i/segments, right = (float)(i+1)/segments;
                void Module(float p1, float q1)
                {
                    if (q1 - p1 <= 1e-5f) return;
                    float l = Mathf.Lerp(left,right,Mathf.InverseLerp(p,q,p1)), r = Mathf.Lerp(left,right,Mathf.InverseLerp(p,q,q1));
                    float margin = Mathf.Min((q1-p1)*.10f,.004f / layout.Length(section,face));
                    // (the LED face the pitch boards' height at the top of the wall, plain cabinet
                    // below it: kam, 2026-12-10, "keep the heights just like the pitch ad band",
                    // "Pitch board's height, top half")
                    Vector3 A = At(p1+margin,face-.03f,y0+Layout.BandRise-LedHeight), Bq = At(q1-margin,face-.03f,y0+Layout.BandRise-LedHeight);
                    Vector3 C = At(q1-margin,face-.03f,y0+Layout.BandRise), D = At(p1+margin,face-.03f,y0+Layout.BandRise);
                    modules.Add(new BoardModule { section = section, band = id, left = l, right = r, stand = true, a = A, b = Bq, c = C, d = D });
                    boards.Face(A,Bq,C,D,-n,new Vector2(l,lo),new Vector2(r,lo),new Vector2(r,hi),new Vector2(l,hi));
                }
                if (portal && gapRight > p && gapLeft < q)
                {
                    Module(p, Mathf.Max(p, gapLeft));
                    Module(Mathf.Min(q, gapRight), q);
                }
                else Module(p, q);
            }
        }

        void Tier(float a, float b, int bay, bool upper)
        {
            int rows = upper ? layout.upperRows : layout.lowerRows;
            float start = upper ? layout.upperDepth : 0f;
            float floor = upper ? layout.upperY : 1.35f;
            float tread = upper ? .92f : .86f;
            float rise = upper ? .55f : .43f;
            bool hasGate = (bay + section) % (upper ? 3 : 2) == 0;
            int gateStart = upper ? 2 : 4;
            int gateEnd = Mathf.Min(rows - 1,gateStart + (upper ? 3 : 4));
            bool entrance = !upper && MainTunnel(bay);
            if (entrance) { gateStart = 0; gateEnd = Mathf.Min(rows-1,3); hasGate = true; }
            float mid = (a + b) * .5f;
            for (int row = 0; row < rows; row++)
            {
                float d = upper ? start + row * tread : layout.RowDepth(row);
                float y = upper ? floor + row * rise : layout.RowHeight(row);
                if (!upper && row == layout.bandRow) StandBand(a, b, bay, hasGate && row >= gateStart && row < gateEnd,
                    mid - (entrance ? 2.40f : 1.16f) / layout.Length(section, d), mid + (entrance ? 2.40f : 1.16f) / layout.Length(section, d));
                float total = layout.Length(section, d);
                float aisle = .53f / total;
                float gateDepth = upper ? start + gateStart * tread : layout.RowDepth(gateStart);
                float gateFloor = upper ? floor + gateStart * rise : layout.RowHeight(gateStart);
                float gap = (entrance ? 2.40f : 1.16f) / layout.Length(section, gateDepth);
                bool portal = hasGate && row >= gateStart && row < gateEnd;
                float left = mid - gap, right = mid + gap;
                if (portal)
                {
                    Step(a,left,d,y,tread,rise,row,bay);
                    Step(right,b,d,y,tread,rise,row,bay);
                    if (row == gateStart && !entrance) Band(stone,left,right,d,y,d+(gateEnd-gateStart)*tread,y,14);
                    if (row == gateEnd - 1 && !entrance)
                    {
                        var baseY = gateFloor;
                        Band(stone,left,right,d+tread,baseY,d+tread,y+rise,14);
                        Band(lights,mid-.23f/total,mid+.23f/total,d+tread-.02f,y+.1f,d+tread-.02f,y+.19f,27);
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        float pos = side == 0 ? left : right;
                        layout.Axes(section,pos,out _,out Vector3 t,out _);
                        stone.Quad(At(pos,d,gateFloor),At(pos,d,y+.47f),At(pos,d+tread,y+.47f),At(pos,d+tread,gateFloor),side==0?t:-t,3);
                        stone.Beam(At(pos,d,y+.49f),At(pos,d+tread,y+rise+.49f),.036f,6);
                    }
                }
                else
                {
                    Step(a,mid,d,y,tread,rise,row,bay);
                    Step(mid,b,d,y,tread,rise,row,bay);
                    float stepY = y + rise * .47f;
                    float stairFront = d + tread*.48f;
                    Band(stone,mid-aisle,mid+aisle,stairFront,y,stairFront,stepY,TerraceRiser);
                    Band(stone,mid-aisle,mid+aisle,stairFront,stepY,d+tread,stepY,WallConcrete);
                    AisleNosing(mid,aisle,stairFront,stepY);
                    if (row%3 == 1)
                    {
                        float outer=mid-aisle*.83f, inner=mid-aisle*.37f;
                        Band(lights,outer,inner,stairFront-.018f,stepY-.034f,stairFront-.018f,stepY-.015f,31);
                    }
                    if (row < rows-1) AisleNosing(mid,aisle,d+tread,y+rise);
                    if (row % 4 < 3)
                    {
                        var p = At(mid-aisle,d,y+.83f);
                        var q = At(mid-aisle,d+tread,y+rise+.83f);
                        stone.Beam(p,q,.026f,6);
                        if (row % 4 == 0 || row % 4 == 2)
                            stone.Beam(p,p-up*.82f,.026f,5);
                    }
                }
                // Keep the radial aisles, entrances, and both terrace ends clear.
                float seatPitch = .55f;
                int seats = Mathf.FloorToInt((b-a)*total / seatPitch);
                float pocket = .5f + .5f*Mathf.Sin(bay*1.8f + row*.32f + section*1.8f);
                float vacancy = upper ? .10f + .10f*pocket : .055f + .07f*pocket;
                for (int col = 0; col < seats; col++)
                {
                    float u = Mathf.Lerp(a,b,(col+.5f) / seats);
                    if (Mathf.Abs(u-mid) < (portal ? gap+aisle*.3f : aisle)) continue;
                    layout.Axes(section,u,out _,out Vector3 t,out Vector3 n);
                    var foot = At(u,d+tread*.58f,y);
                    if (Rand() < vacancy)
                        Seat(foot,t,n,84 + (bay/2 + section + rng.Next(4))%8);
                    else
                        Supporter(foot,t,n,upper || row >= 6, row, bay);
                }
            }
        }

        void AisleNosing(float center, float halfWidth, float depth, float height)
        {
            float a=center-halfWidth, b=center+halfWidth;
            Band(stone,a,b,depth-.014f,height-.043f,depth-.014f,height+.003f,16);
            Band(stone,a,b,depth-.014f,height+.003f,depth+.04f,height+.003f,16);
        }

        void Step(float a, float b, float d, float y, float tread, float rise, int row, int bay)
        {
            float rear = d+tread;
            Band(stone,a,b,d,y,rear,y,(row + bay*3 + section)%5 == 0 ? TerraceTread : TerraceTreadMuted);
            Band(stone,a,b,rear,y,rear,y+.067f,TerraceJoint);
            Band(stone,a,b,rear,y+.067f,rear,y+rise,TerraceRiser);
        }

        void Seat(Vector3 p, Vector3 t, Vector3 n, int color)
        {
            crowd.SetMovement(p.y,0,0);
            distant.SetMovement(p.y,0,0);
            SeatFront(crowd,p,t,n,color,true);
            SeatFront(distant,p,t,n,color,false);
            if (!SeenFromBehind) return;
            SeatBack(crowd,p,t,n,color);
            SeatBack(distant,p,t,n,color);
        }

        static void SeatFront(BowlMesh mesh, Vector3 foot, Vector3 side, Vector3 back, int color, bool detailed)
        {
            var hinge = foot + up*.445f + back*.149f;
            var shoulder = foot + up*.725f + back*.214f;
            var crown = shoulder + up*.055f - back*.016f;
            var a = hinge-side*.177f;
            var b = hinge+side*.177f;
            var c = shoulder+side*.200f;
            var d = shoulder-side*.200f;
            var e = crown+side*.158f;
            var f = crown-side*.158f;
            mesh.Quad(a,b,c,d,-back,color);
            mesh.Quad(d,c,e,f,-back,color);
            if (!detailed) return;
            var lip = hinge - back*.313f - up*.027f;
            mesh.Quad(lip-side*.182f,lip+side*.182f,b,a,up,color);
            mesh.Quad(lip-side*.182f,lip+side*.182f,lip+side*.166f-up*.043f,lip-side*.166f-up*.043f,-back,86);
            for (int sign=-1; sign<=1; sign+=2)
            {
                var edge = side*sign;
                var at = hinge + edge*.174f - back*.04f;
                mesh.Quad(at,at-back*.18f,at-back*.16f-up*.26f,at-up*.26f,edge,86);
                mesh.Quad(hinge+edge*.177f,shoulder+edge*.200f,shoulder+edge*.200f+back*.032f,
                    hinge+edge*.177f+back*.032f,edge,color);
            }
        }

        static void SeatBack(BowlMesh mesh, Vector3 foot, Vector3 side, Vector3 back, int color)
        {
            var baseRail = foot + up*.445f + back*.181f;
            var shoulder = foot + up*.725f + back*.246f;
            var crown = shoulder + up*.055f - back*.016f;
            mesh.Quad(baseRail-side*.177f,baseRail+side*.177f,
                shoulder+side*.200f,shoulder-side*.200f,back,color);
            mesh.Quad(shoulder-side*.200f,shoulder+side*.200f,
                crown+side*.158f,crown-side*.158f,back+up,color);
            mesh.Quad(crown-side*.158f,crown+side*.158f,
                crown+side*.158f-back*.032f,crown-side*.158f-back*.032f,up,color);
        }

        // Cameras above the south stand look over the supporters' shoulders
        // onto the pitch. The usual inward-facing distant mesh has no back.
        static void SupporterBack(BowlMesh mesh, Vector3 floor, Vector3 hips, Vector3 chest, Vector3 neck,
            Vector3 side, Vector3 back, float width, float scale, int coat, int skin, int hair, int denim,
            bool standing, bool scarf, bool clapping)
        {
            var seam = chest + back*.123f;
            var waist = hips + back*.108f;
            var collar = neck + back*.070f;
            var chin = neck + up*.024f - back*.016f;
            var brow = chin + up*(.151f*scale);
            var crown = brow + up*(.067f*scale);
            for (int sign=-1; sign<=1; sign+=2)
            {
                var across = side*sign;
                mesh.RoundQuad(hips+across*(width*.71f),waist,seam,chest+across*width,back*.44f+across,back,coat);
                mesh.RoundQuad(chest+across*width,seam,collar,
                    neck+across*(width*.55f),back*.51f+across+up*.4f,back+up*.4f,coat);
                // The nape and crown remain visible above the collar, even
                // at the steep angle of the all-pitch stadium camera.
                var nape=chin+up*.026f+back*.062f;
                var hairline=chin+up*.069f+back*.080f;
                mesh.RoundQuad(chin+across*.066f,nape,hairline,
                    chin+across*.078f+up*.068f,back*.33f+across,back,skin);
                mesh.RoundQuad(chin+across*.078f+up*.068f,hairline,brow+back*.084f,
                    brow+across*.093f,back*.35f+across,back,hair);
                mesh.RoundQuad(brow+across*.093f,brow+back*.084f,crown+back*.042f,
                    crown+across*.055f,back*.42f+across+up*.49f,back+up*.49f,hair);
                mesh.Quad(crown+across*.055f,crown+back*.042f,crown+up*.013f,crown-back*.043f,up,hair);
                var shoulder=chest+across*(width*.93f);
                var elbow=shoulder+across*.071f-up*(.183f*scale)-back*.055f;
                var wrist=elbow-across*.051f-back*.080f-up*.096f;
                if (scarf)
                {
                    elbow=shoulder+across*.125f+up*(.15f*scale)-back*.060f;
                    wrist=elbow+across*.090f+up*(.17f*scale);
                }
                else if (clapping)
                {
                    elbow=shoulder+across*.059f-up*.15f-back*.090f;
                    wrist=chest+across*.085f-up*.035f-back*.220f;
                    mesh.SetClap(elbow,wrist,-across*.065f);
                }
                mesh.Quad(shoulder-across*.047f+back*.032f,shoulder+across*.047f+back*.032f,
                    elbow+across*.038f+back*.030f,elbow-across*.038f+back*.030f,back,coat);
                mesh.Quad(elbow-across*.038f+back*.030f,elbow+across*.038f+back*.030f,
                    wrist+across*.027f+back*.022f,wrist-across*.027f+back*.022f,back,scarf || clapping ? skin : coat);
                if (clapping) mesh.ClearClap();
                if (standing)
                {
                    var knee=hips+across*(width*.51f)-back*.055f-up*(.355f*scale);
                    var ankle=floor+across*(width*.54f)-back*.025f+up*.076f;
                    mesh.Quad(hips+across*(width*.48f-.061f),hips+across*(width*.48f+.061f),
                        knee+across*.053f,knee-across*.053f,back,denim);
                    mesh.Quad(knee-across*.053f,knee+across*.053f,
                        ankle+across*.043f,ankle-across*.043f,back,denim);
                }
            }
        }

        // A faceted elliptical loft gives shirts, chins and hair their own
        // fronts, flanks and silhouettes in the long-lens touchline shots.
        static readonly float[] rx = {-1f,-.55f,.55f,1f,.55f,-.55f};
        static readonly float[] rz = {0f,-.89f,-.89f,0f,.85f,.85f};

        void Loft(Vector3 a, Vector3 b, Vector3 t, Vector3 n, float w0, float w1, float d0, float d1,
            int color, int faces = 6, int portrait = -1, float low = 0f, float high = 1f)
        {
            float height=Mathf.Max(.015f,Vector3.Dot(b-a,up));
            float slope=Mathf.Clamp((w0-w1+d0-d1)*.25f/height,-.32f,.58f);
            float meanWidth=(w0+w1)*.5f, meanDepth=(d0+d1)*.5f;
            for (int i = 0; i < faces; i++)
            {
                int j = (i+1)%6;
                Vector3 ax = t*rx[i], az = n*rz[i], bx = t*rx[j], bz = n*rz[j];
                Vector3 left=(ax*meanDepth+az*meanWidth).normalized+up*slope;
                Vector3 right=(bx*meanDepth+bz*meanWidth).normalized+up*slope;
                Vector3 lowerLeft=a+ax*w0+az*d0, lowerRight=a+bx*w0+bz*d0;
                Vector3 upperRight=b+bx*w1+bz*d1, upperLeft=b+ax*w1+az*d1;
                if (portrait>=0 && i<3)
                    crowd.RoundFace(lowerLeft,lowerRight,upperRight,upperLeft,left,right,portrait,color,
                        new Vector2((1f-rx[i])*.5f,low),new Vector2((1f-rx[j])*.5f,high));
                else
                    crowd.RoundQuad(lowerLeft,lowerRight,upperRight,upperLeft,left,right,color);
            }
        }

        void Limb(Vector3 a, Vector3 b, Vector3 t, float r, float end, int color)
        {
            var axis=(b-a).normalized;
            var front=Vector3.Cross(axis,t).normalized;
            var side=Vector3.Cross(front,axis).normalized;
            for(int i=0;i<6;i++)
            {
                int j=(i+1)%6;
                Vector3 left=side*rx[i]+front*rz[i],right=side*rx[j]+front*rz[j];
                crowd.RoundQuad(a+left*r,a+right*r,b+right*end,b+left*end,left,right,color);
            }
        }

        // Pixel bounds of the sixteen isolated fans in SeatedFans.png, top row first.
        static readonly int[] topEdges = { 12,251,456,695,880,1117,1332,1556,1772 };
        static readonly int[] bottomEdges = { 3,254,453,672,885,1126,1334,1570,1772 };

        int previousPortrait = -1, secondLastPortrait = -1;
        void SeatedPortrait(Vector3 foot, Vector3 side, Vector3 back, float size, float phase)
        {
            int person = Mathf.FloorToInt(phase*37.35f) % 16;
            while (person == previousPortrait || person == secondLastPortrait)
                person = (person+7)%16;
            secondLastPortrait = previousPortrait;
            previousPortrait = person;
            int col = person % 8;
            var edges = person < 8 ? topEdges : bottomEdges;
            float left = (edges[col]+4f)/1774, right = (edges[col+1]-4f)/1774;
            if (Mathf.Sin(phase*5.1f) < 0) (left,right) = (right,left);
            float low = person < 8 ? .48f : .005f, high = person < 8 ? .994f : .471f;
            var ankle = foot - back*.31f + up*.014f;
            var crown = foot - back*.106f + up*(.49f+.78f*size) + side*(.034f*Mathf.Sin(phase));
            var edge = side*(.276f+.026f*Mathf.Cos(phase*2.7f));
            portraits.SetMovement(foot.y,phase,.78f);
            portraits.Face(ankle-edge,ankle+edge,crown+edge,crown-edge,-back,
                new Vector2(left,low),new Vector2(right,low),new Vector2(right,high),new Vector2(left,high));
        }

        void Supporter(Vector3 p, Vector3 t, Vector3 n, bool upper, int row, int bay)
        {
            float v = Rand(), size = .84f + .29f*Rand();
            bool homeEnd = section == 6 || section == 7;
            bool awayEnd = section == 1 || section == 2;
            bool singing = homeEnd || awayEnd;
            float standingCluster = .07f * Mathf.Sin(bay*1.5f + row*.21f + section*3.6f);
            bool standing = v > (singing ? .62f + standingCluster : .89f + standingCluster*.55f);
            bool clapping = v > .43f && v < (singing ? .64f : .53f);
            bool usePortrait = hasPortraits && !standing && !clapping;
            var regular = crowd;
            var regularFar = distant;
            if (usePortrait)
            {
                crowd = seated;
                distant = seatedFar;
            }
            BuildFan(p,t,n,upper,row,bay,v,size,standing,clapping,singing,awayEnd,usePortrait);
            crowd = regular;
            distant = regularFar;
        }

        void BuildFan(Vector3 p, Vector3 t, Vector3 n, bool upper, int row, int bay, float v,
            float size, bool standing, bool clapping, bool singing, bool awayEnd, bool usePortrait)
        {
            float stance=Mathf.Sin(v*49f+row*.61f);
            float waist = standing ? .855f*size : .481f+.014f*stance;
            float movementPhase = v*183.719f, movementWeight = .45f + v*.55f;
            crowd.SetMovement(p.y,movementPhase,movementWeight);
            p += t * ((Rand() - .5f) * .07f);
            float w = (.153f+.067f*Rand())*size;
            int coat = 32 + rng.Next(32), face = 64 + rng.Next(8), hair = 72 + rng.Next(6);
            // Blocks of supporters travel and sing together. Leave pockets of
            // neutral clothing and independent silhouettes within each block.
            float density = singing ? .43f + .18f * Mathf.Sin(bay*1.9f + row*.23f) : .14f + .11f*Mathf.Sin(bay*1.7f+section*.77f);
            if (Rand() < density)
            {
                float pick = Rand();
                coat = awayEnd ? (pick < .63f ? 95 : pick < .84f ? 96 : 98)
                                : (pick < .52f ? 92 : pick < .81f ? 93 : 94);
            }
            bool overheadScarf = singing && v > .918f || !singing && v > .971f;
            int denim = 78 + rng.Next(6);
            var hip = p+up*waist;
            var sternum = hip+up*((.357f+.026f*stance)*size)
                -n*((standing?.028f:.053f)+.093f*Rand()+.047f*stance)+t*(.036f*stance);
            var neck = sternum+up*(.111f*size);
            var side = t;
            float turn = (Rand()-.5f)*.48f;
            side = (t+n*turn).normalized;
            var facing = (n-t*turn).normalized;
            if (usePortrait) SeatedPortrait(p,side,facing,size,movementPhase);
            DistantSupporter(p,hip,sternum,neck,side,facing,w,size,coat,face,hair,denim,standing,
                overheadScarf,awayEnd,clapping,movementPhase);
            if (SeenFromBehind)
            {
                if (!standing)
                {
                    int seat = awayEnd ? 98 : 84 + (bay+row)%4;
                    distant.SetMovement(p.y,0,0);
                    crowd.SetMovement(p.y,0,0);
                    SeatBack(distant,p,t,n,seat);
                    SeatBack(crowd,p,t,n,seat);
                    distant.SetMovement(p.y,movementPhase,.61f);
                    crowd.SetMovement(p.y,movementPhase,movementWeight);
                }
                SupporterBack(distant,p,hip,sternum,neck,side,facing,w,size,coat,face,hair,denim,standing,overheadScarf,clapping);
                if (upper)
                    SupporterBack(crowd,p,hip,sternum,neck,side,facing,w,size,coat,face,hair,denim,standing,overheadScarf,clapping);
            }
            if (!standing && !upper)
            {
                // The fixed seat remains planted as its occupant moves.
                crowd.SetMovement(p.y,0,0);
                SeatFront(crowd,p,t,n,awayEnd ? 90 : 84 + (bay/2 + section + row)%4,false);
                crowd.SetMovement(p.y,movementPhase,movementWeight);
            }
            if (upper)
            {
                // Fold the distant sections toward the pitch. The camera only
                // resolves heads, sleeves and the silhouette between neighbors.
                Loft(hip,sternum,side,facing,w*.72f,w,.098f,.111f,coat,3);
                Loft(sternum,neck,side,facing,w,w*.59f,.111f,.065f,coat,3);
                for (int k=-1;k<=1;k+=2)
                {
                    Vector3 shoulder = sternum + side*(w*.95f*k);
                    Vector3 elbow = shoulder + side*(k*.077f)-up*.19f-facing*.064f;
                    Vector3 wrist = elbow - side*(k*.046f)-facing*.09f-up*(v>.72f ? -.08f : .095f);
                    if (overheadScarf)
                    {
                        elbow = shoulder + side * (k*.125f) + up * (.15f*size) - facing*.06f;
                        wrist = elbow + side * (k*.09f) + up * (.17f*size);
                    }
                    if (clapping)
                    {
                        elbow = shoulder+side*(k*.059f)-up*.15f-facing*.09f;
                        wrist = sternum+side*(k*.085f)-up*.035f-facing*.22f;
                        crowd.SetClap(elbow,wrist,-side*k*.065f);
                    }
                    crowd.Quad(shoulder-side*.049f,shoulder+side*.049f,elbow+side*.039f,elbow-side*.039f,-facing,coat);
                    crowd.Quad(elbow-side*.039f,elbow+side*.039f,wrist+side*.027f,wrist-side*.027f,-facing,v>.62f || clapping ? face : coat);
                    if (clapping) crowd.ClearClap();
                    var edge = side*k;
                    var knee = hip + edge*w*.51f - facing*(standing ? .055f : .23f) - up*(standing ? .355f*size : .04f);
                    var ankle = p + edge*w*.54f - facing*(standing ? .025f : .24f) + up*.076f;
                    if (standing)
                    {
                        var thigh=hip+edge*w*.48f;
                        crowd.Quad(thigh-edge*.061f,thigh+edge*.061f,knee+edge*.053f,knee-edge*.053f,-facing,denim);
                    }
                    crowd.Quad(knee-edge*.053f,knee+edge*.053f,ankle+edge*.043f,ankle-edge*.043f,-facing,denim);
                }
                if (overheadScarf) HeldScarf(sternum, side, facing, size, w, awayEnd);
                Vector3 distantChin = neck+up*.023f-facing*.022f;
                Vector3 distantBrow = distantChin+up*.145f*size;
                Loft(distantChin,distantBrow,side,facing,.064f,.094f,.07f,.087f,face,3);
                Loft(distantBrow,distantBrow+up*.066f*size,side,facing,.094f,.057f,.089f,.052f,hair,3);
                return;
            }
            var ribs=Vector3.Lerp(hip,sternum,.62f)-facing*.014f;
            var shoulderLine=sternum+up*(.045f*size);
            var collar=neck-up*(.028f*size);
            Loft(hip,ribs,side,facing,w*.74f,w*.87f,.104f,.128f,coat);
            Loft(ribs,sternum,side,facing,w*.87f,w,.128f,.113f,coat);
            Loft(sternum,shoulderLine,side,facing,w,w*.87f,.113f,.096f,coat);
            Loft(shoulderLine,collar,side,facing,w*.87f,w*.35f,.096f,.058f,coat);

            // Knees and forearms are independent pieces, with space between
            // elbow and waist. Some people sit forward, rest hands, or clap.
            bool longSleeve = Rand() < .71f;
            for (int k = -1; k <= 1; k += 2)
            {
                float stagger=stance*k;
                var knee=hip+side*(w*(.53f+.09f*k*stance)*k)
                    -facing*(standing ? .018f+.068f*stagger : .265f+.047f*stagger)
                    -up*(standing ? .403f*size : .024f);
                var shin=knee+facing*(standing ? .033f*stagger : .022f+.05f*stagger);
                shin.y=p.y+.076f;
                Limb(hip+side*(w*.41f*k),knee,side,.080f*size,.065f*size,denim);
                Limb(knee,shin,side,.061f*size,.039f*size,denim);
                var toe=shin-facing*.132f-up*.038f;
                Limb(shin+facing*.027f,toe,side,.046f,.037f,79);
                var shoulder = sternum+side*(w*.92f*k)+up*.011f;
                float gesture = Rand();
                var elbow = shoulder+side*(k*(.044f+gesture*.058f))-up*(.186f*size)-facing*(.026f+.062f*gesture);
                var wrist = elbow - facing*(.083f+Rand()*.07f) - up*(gesture>.72f ? -.101f : .111f) - side*(k*.043f);
                if(standing && !overheadScarf && !clapping)
                {
                    elbow=shoulder+side*(k*(.053f+.050f*gesture))-up*(.251f*size)-facing*.053f;
                    wrist=elbow-side*(k*.037f)-facing*(.092f+.071f*gesture)-up*(.198f*size);
                    if(gesture>.76f) wrist=elbow-side*(k*.073f)-facing*.158f+up*.136f;
                }
                if(!standing && !clapping && gesture<.60f)
                {
                    // A forearm resting on the thigh with the elbow beside the ribs.
                    elbow=shoulder+side*(k*.065f)-up*(.226f*size)-facing*.074f;
                    wrist=knee+up*(.079f*size)+facing*.048f;
                }
                if (overheadScarf)
                {
                    elbow = shoulder + side * (k*.125f) + up * (.15f*size) - facing*.06f;
                    wrist = elbow + side * (k*.09f) + up * (.17f*size);
                }
                else if (v > .978f && k == -1)
                {
                    elbow = shoulder + side*(k*.13f)+up*.12f;
                    wrist = elbow + side*(k*.06f)+up*.19f;
                }
                if (clapping)
                {
                    elbow = shoulder+side*(k*.059f)-up*.15f-facing*.09f;
                    wrist = sternum+side*(k*.085f)-up*.035f-facing*.22f;
                    crowd.SetClap(elbow,wrist,-side*k*.065f);
                }
                Limb(shoulder,elbow,side,.051f*size,.042f*size,coat);
                Limb(elbow,wrist,side,.041f*size,.026f*size,longSleeve ? coat : face);
                Limb(wrist,wrist-facing*.028f-up*.048f,side,.026f,.021f,face);
                if (clapping) crowd.ClearClap();
            }

            if (overheadScarf) HeldScarf(sternum, side, facing, size, w, awayEnd);
            float yaw = (Rand()-.5f)*.79f;
            var headSide=(side+facing*yaw).normalized;
            var back=(facing-side*yaw).normalized;
            var chin = neck + up*.018f - facing*.028f;
            var brow = chin + up*(.157f*size);
            var jaw = chin+up*(.038f*size) - back*(.008f*size);
            var cheek=Vector3.Lerp(jaw,brow,.60f)-back*.006f;
            float hw = size*(.085f+.012f*Rand());
            int portrait=(int)(v*571f)%8;
            Loft(collar,chin,headSide,back,.047f,.055f,.049f,.057f,face);
            Loft(chin,jaw,headSide,back,hw*.47f,hw*.79f,.047f,.073f,face,portrait:portrait,low:0f,high:.24f);
            Loft(jaw,cheek,headSide,back,hw*.79f,hw,.073f,.097f,face,portrait:portrait,low:.24f,high:.70f);
            Loft(cheek,brow,headSide,back,hw,hw*.98f,.097f,.096f,face,portrait:portrait,low:.70f,high:1f);
            bool cap = v < .11f;
            int hairColor = cap ? (v<.055f ? 60 : 40) : hair;
            var crown = brow+up*(.054f*size);
            Loft(brow,crown,headSide,back,hw*(cap?1.08f:1.02f),hw*.69f,.097f,.063f,hairColor);
            Loft(crown,crown+up*.014f,headSide,back,hw*.69f,hw*.18f,.063f,.016f,hairColor);
            if(!cap && v>.23f && v<.46f)
            {
                // Longer hair follows the far side of the jaw and the nape,
                // leaving the front lit. A lower tie produces a separate silhouette.
                var nape=chin+back*.065f+up*.016f;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var temple=brow+headSide*(sign*hw*.88f);
                    var tip=nape+headSide*(sign*hw*.60f)-up*((v<.35f?.062f:.005f)*size);
                    crowd.Quad(temple-back*.040f,temple+back*.030f,tip+back*.019f,tip-back*.023f,headSide*sign,hair);
                }
                if(v<.30f) Limb(nape+back*.023f,nape+back*.056f-up*.095f,headSide,.037f,.020f,hair);
            }
            if (!upper)
            {
                // A brow, angled nose plane and varied hairline remain legible
                // for the front rows near the traveling pitch-side camera.
                var bridge=brow-up*.019f-back*.087f;
                var tip=bridge-up*.039f-back*.024f;
                var baseNose=tip-up*.009f+back*.011f;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Vector3 edge=headSide*sign;
                    crowd.Quad(bridge+edge*.009f,bridge,tip,baseNose+edge*.016f,-back+edge,face);
                }
                if (cap)
                {
                    var brim = brow-back*.064f;
                    crowd.Quad(brim-headSide*hw,brim+headSide*hw,brim+headSide*hw*.73f-back*.077f,brim-headSide*hw*.73f-back*.077f,up,hairColor);
                }
            }
            if (v < .15f)
            {
                var scarf = neck-up*.014f-facing*.065f;
                crowd.Quad(scarf-side*.07f,scarf+side*.065f,scarf+side*.06f+up*.029f,scarf-side*.064f+up*.038f,-facing,v < .085f ? 25 : 26);
            }
        }

        void HeldScarf(Vector3 shoulder, Vector3 side, Vector3 back, float size, float width, bool away)
        {
            // The horizontal scarf makes the high arms read even when each
            // supporter occupies only a few pixels from the gantry.
            Vector3 center = shoulder + up * (.325f * size) - back * .06f;
            Vector3 l = center - side * (width + .225f), r = center + side * (width + .225f);
            Vector3 hem = center - up * .043f;
            int fabric = away ? 95 : 93;
            crowd.Quad(l,center-up*.014f,hem-up*.022f,l-up*.05f,-back,fabric);
            crowd.Quad(center-up*.014f,r,r-up*.05f,hem-up*.022f,-back,fabric);
            crowd.Quad(l-side*.07f-up*.055f,l,l-up*.047f,l-side*.045f-up*.092f,-back,94);
            crowd.Quad(r,r+side*.074f-up*.042f,r+side*.051f-up*.089f,r-up*.049f,-back,94);
        }

        void PlayersTunnel(float u)
        {
            layout.Axes(section,u,out _,out Vector3 side,out Vector3 normal);
            Vector3 origin = At(u,-3.67f,.025f);
            Vector3 P(float x, float height, float z) => origin + side*x + up*height + normal*z;
            float[] xEdge = { -2.25f,-2.25f,-1.91f,1.91f,2.25f,2.25f };
            float[] top = { .04f,2.00f,2.44f,2.44f,2.00f,.04f };
            const int folds = 11;
            const float depth = 6.8f;
            for (int i = 0; i < folds; i++)
            {
                float near = depth*i/folds, far = depth*(i+1)/folds, mid = (near+far)*.5f;
                for (int k = 0; k < xEdge.Length - 1; k++)
                {
                    var a = P(xEdge[k],top[k],near);
                    var b = P(xEdge[k+1],top[k+1],near);
                    var c = P(xEdge[k+1]*.962f,top[k+1]*.965f,mid);
                    var d = P(xEdge[k]*.962f,top[k]*.965f,mid);
                    var outwards = k < 2 ? -side + up*(k==1?.6f:0) : k == 2 ? up : side + up*(k==3?.6f:0);
                    stone.Quad(a,b,c,d,outwards,i % 3 == 0 ? 102 : 98);
                    stone.Quad(d,c,P(xEdge[k+1],top[k+1],far),P(xEdge[k],top[k],far),outwards,100);
                    stone.Beam(a,b,i == 0 ? .061f : .03f,i == 0 ? 97 : 101);
                    if (k != 2)
                    {
                        var edge = k < 2 ? -side : side;
                        stone.Quad(a-edge*.025f,b-edge*.025f,c-edge*.025f,d-edge*.025f,-outwards,100);
                    }
                }
            }
            for (int i=0; i<folds; i++)
            {
                float z0 = depth*i/folds, z1 = depth*(i+1)/folds;
                int paving = i < 2 ? 120 : i < 5 ? 121 : 122;
                stone.Quad(P(-2.23f,.02f,z0),P(2.23f,.02f,z0),P(2.23f,.02f,z1),P(-2.23f,.02f,z1),up,paving);
            }
            // Concrete ring beam where the lower seating bridges the mouth.
            stone.Quad(P(-2.41f,2.42f,6.20f),P(2.41f,2.42f,6.20f),
                P(2.41f,2.64f,6.20f),P(-2.41f,2.64f,6.20f),-normal,1);
            stone.Quad(P(-2.18f,0,depth),P(2.18f,0,depth),P(2.18f,2.36f,depth),P(-2.18f,2.36f,depth),-normal,14);
            if (!layout.blueHour)
            {
                // Ribbed entrance liner and two visible light housings set back from the lip.
                for (int j=0;j<3;j++)
                {
                    float z = .14f+j*2.52f;
                    for (int k=0;k<5;k++)
                        entry.Beam(P(xEdge[k]*.93f,top[k]*.92f,z),P(xEdge[k+1]*.93f,top[k+1]*.92f,z),.036f,5);
                    if (j==2) continue;
                    float lampZ = .18f + .76f*j, h = 2.03f + .015f*j;
                    float w = .54f - .18f*j;
                    entry.Beam(P(-w,h,lampZ),P(w,h,lampZ),.074f,14);
                    entryLights.Quad(P(-w+.06f,h-.034f,lampZ-.08f),P(w-.06f,h-.034f,lampZ-.08f),
                        P(w-.06f,h+.01f,lampZ-.08f),P(-w+.06f,h+.01f,lampZ-.08f),-normal,29);
                }
                for (int sign=-1;sign<=1;sign+=2)
                {
                    entry.Beam(P(sign*1.03f,0,depth-.08f),P(sign*1.03f,2.06f,depth-.08f),.04f,15);
                    entry.Beam(P(sign*.095f,.82f,depth-.09f),P(sign*.095f,1.14f,depth-.09f),.017f,6);
                    entry.Beam(P(sign*2.07f,.09f,.08f),P(sign*2.07f,.09f,depth),.042f,15);
                }
            }
            for (int sign=-1; sign<=1; sign+=2)
            {
                // Inner panels and floor kick plates stay in soft shadow.
                var inward = -side*sign;
                for (int j=0; j<3; j++)
                {
                    float z0 = j*depth/3f, z1 = (j+1)*depth/3f;
                    stone.Quad(P(sign*2.12f,.08f,z0),P(sign*2.12f,.08f,z1),
                        P(sign*2.12f,1.97f,z1),P(sign*2.12f,1.97f,z0),inward,j == 0 ? 15 : 14);
                    stone.Beam(P(sign*2.06f,.92f,z0),P(sign*2.06f,.92f,z1),.029f,j==0 ? 5 : 10);
                }
                // Warm ceiling strips lead the eye into the entrance recess.
                lights.Quad(P(sign*1.65f-.032f,2.31f,.52f),P(sign*1.65f+.032f,2.31f,.52f),
                    P(sign*1.65f+.032f,2.31f,depth-.4f),P(sign*1.65f-.032f,2.31f,depth-.4f),-up,28);
                var a = P(sign*2.27f,.85f,0);
                var b = P(sign*2.85f,.85f,-.93f);
                stone.Beam(a,b,.038f,6);
                stone.Beam(b,b-up*.82f,.037f,5);
            }
            Steward(P(-3.05f,0f,1.23f), side, normal, 0);
            Steward(P(3.52f,0f,.64f), side, normal, 1);
        }

        void Steward(Vector3 foot, Vector3 side, Vector3 back, int style)
        {
            crowd.SetMovement(foot.y,section*12 + style*3.2f,.22f);
            Vector3 hip = foot + up*.90f, shoulder = foot + up*1.40f;
            int face = 64 + ((section+style*3)%8);
            for (int sign=-1;sign<=1;sign+=2)
            {
                var thigh = hip + side*(sign*.10f);
                var knee = foot + up*.44f + side*(sign*.14f)-back*.028f;
                Limb(thigh,knee,side,.079f,.060f,78);
                Limb(knee,foot + side*(sign*.15f)+up*.10f,side,.059f,.039f,78);
            }
            Loft(hip-up*.04f,shoulder,side,back,.176f,.205f,.104f,.127f,106);
            Loft(hip+up*.163f,hip+up*.196f,side,back,.194f,.196f,.122f,.123f,97);
            Loft(hip+up*.235f,hip+up*.265f,side,back,.198f,.200f,.125f,.125f,97);
            Loft(shoulder,shoulder+up*.097f,side,back,.205f,.071f,.126f,.077f,106);
            Loft(shoulder+up*.100f,shoulder+up*.29f,side,back,.066f,.092f,.075f,.094f,face);
            Loft(shoulder+up*.27f,shoulder+up*.333f,side,back,.097f,.062f,.104f,.068f,98);
            for (int sign=-1;sign<=1;sign+=2)
            {
                Vector3 joint = shoulder+side*(.181f*sign), elbow = joint+side*(sign*.064f)-up*.24f;
                var wrist = elbow - side*(sign*.12f)-back*.13f-up*.076f;
                Limb(joint,elbow,side,.066f,.051f,106);
                Limb(elbow,wrist,side,.051f,.033f,98);
                Limb(wrist,wrist-side*(sign*.072f),up,.033f,.026f,face);
            }
        }

        void SupporterColors(float a, float b, int bay)
        {
            bool homeEnd = section == 6 || section == 7;
            bool awayEnd = section == 1 || section == 2;
            int badge = awayEnd ? 2 : (bay + section) % 3 == 0 ? 3 : 0;
            if (!MainTunnel(bay) && (homeEnd || awayEnd || (bay+section)%3 != 1))
            {
                float at = Mathf.Lerp(a,b,.28f + .11f*Mathf.Sin(bay+section));
                float run = homeEnd ? 4.9f : 3.25f + .7f*(bay%2);
                RailingBanner(at, -.26f, 1.98f, run, .87f, badge, bay*2.84f);
            }
            if ((bay + section)%2 == 0 && (!layout.blueHour || (!homeEnd && !awayEnd)))
            {
                float at = Mathf.Lerp(a,b,.39f);
                RailingBanner(at, layout.upperDepth-1.30f, layout.RowHeight(layout.lowerRows)+.98f,
                    homeEnd ? 6.5f : 4.85f, 1.04f, awayEnd ? 2 : (bay%2 == 0 ? 1 : 3), bay+3.7f);
            }
            if ((homeEnd || awayEnd || section == 0) && ((bay+section)%2 == 0 || homeEnd))
            {
                int row = 3 + (bay+section)%5;
                float at = Mathf.Lerp(a,b,bay%2==0 ? .21f : .76f);
                HandFlag(at,layout.RowDepth(row)+.25f,layout.RowHeight(row),
                    awayEnd ? 2 : ((bay+section)%3 == 0 ? 0 : 1),1f+.18f*Mathf.Sin(bay+section));
            }
            if (!layout.blueHour && (homeEnd || awayEnd) && bay%2 == 1)
                HandFlag(Mathf.Lerp(a,b,.70f),layout.upperDepth+2f,layout.upperY+1.10f,
                    awayEnd ? 2 : 3,1.22f);
            if ((section == 2 || section == 6) && bay % 2 == 0)
            {
                float at = Mathf.Lerp(a,b,.78f);
                layout.Axes(section,at,out _,out Vector3 t,out Vector3 n);
                Steward(At(at,-1.23f,.025f),t,n,bay%3);
            }
        }

        static Vector2 ClothUV(int tile, float x, float y) => new Vector2(
            ((tile & 1) + Mathf.Lerp(.012f,.988f,x))*.5f,
            ((tile >> 1) + Mathf.Lerp(.012f,.988f,y))*.25f);

        void RailingBanner(float u, float depth, float height, float width, float drop, int tile, float seed)
        {
            tile += 4;
            float du = width / (2f*layout.Length(section,depth));
            layout.Axes(section,u,out _,out _,out Vector3 normal);
            var top = At(u,depth,height);
            cloth.SetFabric(top,-up,drop,seed,.12f);
            Vector3 Point(float x, float y)
            {
                float s = Mathf.Sin(x*Mathf.PI), hem = 1f-y;
                float folds = Mathf.Cos(x*17f+seed)*.068f + Mathf.Sin(x*31f+seed)*.022f;
                return At(Mathf.Lerp(u-du,u+du,x),depth-.043f-hem*(.061f+folds),height-hem*(drop+.075f*s)-.082f*s);
            }
            for (int side=-1;side<=1;side+=2)
            {
                float along = side<0 ? .014f : .986f;
                var grommet = Point(along,.965f);
                var rail = At(Mathf.Lerp(u-du,u+du,along),depth+(depth<0?.15f:.07f),height+.013f);
                stone.Beam(grommet,Vector3.Lerp(grommet,rail,.34f)+up*.039f,.011f,97);
                stone.Beam(Vector3.Lerp(grommet,rail,.34f)+up*.039f,rail,.011f,97);
            }
            const int horizontal = 14, vertical = 3;
            for (int i=0;i<horizontal;i++)
            for (int row=0;row<vertical;row++)
            {
                float l=(float)i/horizontal, r=(i+1f)/horizontal;
                float b=(float)row/vertical, a=(row+1f)/vertical;
                cloth.Face(Point(l,b),Point(r,b),Point(r,a),Point(l,a),-normal,
                    ClothUV(tile,l,b),ClothUV(tile,r,b),ClothUV(tile,r,a),ClothUV(tile,l,a));
            }
        }

        void HandFlag(float u, float depth, float floor, int tile, float size)
        {
            layout.Axes(section,u,out _,out Vector3 t,out Vector3 n);
            float seed = (u+section)*19.8f;
            float lean = Mathf.Sin(seed)*.52f;
            var origin = At(u,depth,floor+.68f);
            var top = origin + (up*2.75f+t*lean-n*.43f)*size;
            stone.Beam(origin,top+up*.06f,.020f,97);
            var width = (t*.90f+n*.34f).normalized;
            float run = 2.55f*size, drop=1.55f*size;
            cloth.SetFabric(top,width,run,seed,1f);
            Vector3 P(float x,float y)
            {
                float bow = .068f*Mathf.Sin(x*7.9f+seed)*x;
                return top + width*run*x + up*((y-1f)*drop - .18f*x*x)
                    - n*(.28f*Mathf.Sin(x*Mathf.PI)+bow) - t*((1f-y)*lean*.45f);
            }
            const int columns=12, rows=4;
            for (int i=0;i<columns;i++)
            for (int j=0;j<rows;j++)
            {
                float l=(float)i/columns, r=(i+1f)/columns, b=(float)j/rows, a=(j+1f)/rows;
                cloth.Face(P(l,b),P(r,b),P(r,a),P(l,a),-n,
                    ClothUV(tile,l,b),ClothUV(tile,r,b),ClothUV(tile,r,a),ClothUV(tile,l,a));
            }
        }

        void GoalEndScreen(float u)
        {
            float z = 3.4f, top = Crown(u)-4.54f;
            float span = 12.6f, height = span * .375f;
            layout.Axes(section,u,out _,out Vector3 side,out Vector3 normal);
            Vector3 center = At(u,z,top-height*.5f);
            Vector3 P(float x,float y,float depth=0) => center+side*x+up*y+normal*depth;
            float w=span*.5f, h=height*.5f;
            stone.Quad(P(-w-.19f,-h-.19f,.05f),P(w+.19f,-h-.19f,.05f),
                P(w+.19f,h+.19f,.05f),P(-w-.19f,h+.19f,.05f),-normal,100);
            screens.Face(P(-w,-h),P(w,-h),P(w,h),P(-w,h),-normal,
                Vector2.zero,Vector2.right,Vector2.one,Vector2.up);
            for(int sign=-1;sign<=1;sign+=2)
            {
                float x=sign*(w-.52f);
                stone.Beam(P(x,h,.32f),P(x,h+2.10f,.32f),.071f,5);
                stone.Beam(P(x,-h,.26f),P(x,h+.76f,1.48f),.081f,5);
                stone.Beam(P(x,h+.76f,1.48f),P(x,h+2.10f,.32f),.066f,5);
            }
        }

        /// <summary>The VIP glazing's ad band: a cabinet across the bay, an LED face an ad, two a bay
        /// (kam: "Two ads a bay (Recommended)"), its band of the ribbon its own rotation's.</summary>
        void VipBand(float a, float b, float d, float foot, float top)
        {
            int bay = Mathf.FloorToInt(a * bays + .5f);
            Band(stone,a,b,d+.09f,foot-.05f,d+.09f,top,Cabinet);
            layout.Axes(section,(a+b)*.5f,out _,out _,out Vector3 n);
            int id = PerimeterAds.VipBand + (bay + section * 2) % PerimeterAds.BandsEach;
            var lo = (id + .015f) / PerimeterAds.Bands; var hi = (id + .985f) / PerimeterAds.Bands;
            const int segments = PerimeterAds.SlotsPerBand;
            for (int i = 0; i < segments; i++)
            {
                float p = Mathf.Lerp(a,b,(float)i/segments), q = Mathf.Lerp(a,b,(float)(i+1)/segments);
                float l = (float)i/segments, r = (float)(i+1)/segments;
                float margin = Mathf.Min((q-p)*.10f,.004f / layout.Length(section,d));
                Vector3 A = At(p+margin,d+.07f,foot), Bq = At(q-margin,d+.07f,foot);
                Vector3 C = At(q-margin,d+.07f,top), D = At(p+margin,d+.07f,top);
                modules.Add(new BoardModule { section = section, band = id, left = l, right = r, stand = true, vip = true, a = A, b = Bq, c = C, d = D });
                boards.Face(A,Bq,C,D,-n,new Vector2(l,lo),new Vector2(r,lo),new Vector2(r,hi),new Vector2(l,hi));
            }
        }

        void Gallery(float a, float b)
        {
            float d = layout.upperDepth, y = layout.upperY;
            float lowerTop = layout.RowHeight(layout.lowerRows);
            // the band of ads over the VIP glazing (kam, 2026-12-10: "the top of it there is a band
            // (30%) of the window at top, is another band of avertisements with the same width"; "so we
            // have 3 bands of ad with the same height: pitch > supporters > vip"): an LED face the
            // pitch boards' height at the glazing's top, two ads a bay, the windows below it
            float glassTop = y - .36f, ledFoot = glassTop - LedHeight;
            VipBand(a, b, d, ledFoot, glassTop);
            float tunnel = (bays / 2 + .5f) / bays;
            float gap = 2.46f / layout.Length(section,0);
            // A recessed glazed club level leaves a continuous dark seam between tiers.
            for (int k = 0; k < 6; k++)
            {
                float p = Mathf.Lerp(a,b,k/6f), q = Mathf.Lerp(a,b,(k+1)/6f);
                // Executive boxes sit behind a glazed front. Recessed floors,
                // return walls and interior practicals provide real parallax.
                float back = d+2.5f;
                Band(stone,p,q,d-1.7f,lowerTop,back,lowerTop,1);
                Band(stone,p,q,back,lowerTop,back,y-.32f,k % 4 == 0 ? 13 : k%3==0 ? 22 : 11);
                Band(stone,p,q,d+.08f,y-.33f,back,y-.33f,9,true);
                Band(stone,p,q,d+.10f,lowerTop,d+.10f,lowerTop+.24f,4);
                Band(stone,p,q,d+.10f,lowerTop+.24f,d+.10f,lowerTop+.30f,6);
                var post = At(p,d+.10f,lowerTop);
                stone.Beam(post,post+(y-lowerTop-.34f)*up,.041f,5);
                if (k == 0 || k == 3)
                {
                    layout.Axes(section,p,out _,out Vector3 jamb,out _);
                    stone.Quad(At(p,d+.08f,lowerTop),At(p,back,lowerTop),At(p,back,y-.33f),At(p,d+.08f,y-.33f),jamb,9);
                }
                float inner = .06f / layout.Length(section,d);
                layout.Axes(section,(p+q)*.5f,out _,out _,out Vector3 panelNormal);
                // The integral UV identifies the room to the glazing shader.
                // Adjacent windows share a tint while unlit suites stay dark.
                var panel = new Vector2(Mathf.Floor(a*bays+.5f)*6f+k+section*11f,0);
                glass.Face(At(p+inner,d+.11f,lowerTop+.29f),At(q-inner,d+.11f,lowerTop+.29f),
                    At(q-inner,d+.11f,ledFoot-.04f),At(p+inner,d+.11f,ledFoot-.04f),-panelNormal,
                    panel,panel+Vector2.right,panel+Vector2.one,panel+Vector2.up);
                if (k % 2 == 0)
                {
                    float margin = .15f / layout.Length(section,d);
                    Band(lights,p+margin,q-margin,back-.04f,y-.57f,back-.04f,y-.49f,k%4==0 ? 28 : 25);
                    var mid = (p+q)*.5f;
                    layout.Axes(section,mid,out _,out Vector3 across,out Vector3 behind);
                    var foot = At(mid,d+1.31f,lowerTop);
                    LoungeGuest(foot,across,behind,k+Mathf.RoundToInt(100f*a));
                }
                Band(stone,p,q,d-.42f,y-.35f,d-.42f,y+.12f,4);
                Band(stone,p,q,d-.42f,y+.12f,d+.1f,y+.12f,5);
                Band(lights,p,q,d-.435f,y-.29f,d-.435f,y-.235f,26);
                Band(stone,p,q,layout.rear,layout.rearY,layout.rear+1.5f,layout.rearY,0);
                Band(stone,p,q,layout.rear+1.55f,layout.rearY,layout.rear+1.55f,layout.rearY+2.15f,9);
                Band(stone,p,q,layout.rear+1.43f,layout.rearY+.6f,layout.rear+1.43f,layout.rearY+.67f,5);
                // Front rail around the lower tier and its glazed club balcony.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 0 && section == 0 && p < tunnel+gap && q > tunnel-gap) continue;
                    float depth = pass == 0 ? -.11f : d-1.23f;
                    float railY = pass == 0 ? 1.98f : lowerTop + .94f;
                    var ra = At(p,depth,railY);
                    stone.Beam(ra,At(q,depth,railY),.032f,6);
                    stone.Beam(ra-up*.34f,At(q,depth,railY-.34f),.018f,5);
                    stone.Beam(ra-up*.79f,ra,.031f,5);
                    stone.Beam(ra-up*.72f,ra-up*.61f,.052f,RailClip);
                }
            }
        }

        void LoungeGuest(Vector3 foot, Vector3 side, Vector3 back, int index)
        {
            crowd.SetMovement(foot.y,index*2.071f,.30f);
            bool seated = index%3!=0;
            float h=seated?.54f:.94f;
            Vector3 hip=foot+up*h;
            Vector3 shoulder=hip+up*.43f-back*.045f;
            int coat=32+(index*7+section)%26;
            if (seated)
            {
                for(int leg=-1;leg<=1;leg+=2)
                {
                    var knee=hip+side*(leg*.09f)-back*.23f;
                    Limb(hip+side*(leg*.09f),knee,side,.066f,.059f,78);
                    Limb(knee,knee-up*.37f,side,.059f,.04f,78);
                }
            }
            else
            {
                for(int leg=-1;leg<=1;leg+=2)
                    Limb(hip+side*(leg*.10f),foot+side*(leg*.14f),side,.079f,.045f,78);
            }
            Loft(hip,shoulder,side,back,.14f,.20f,.10f,.12f,coat);
            Loft(shoulder,shoulder+up*.09f,side,back,.20f,.068f,.12f,.065f,coat);
            Loft(shoulder+up*.09f,shoulder+up*.25f,side,back,.06f,.086f,.071f,.083f,64+index%6);
            Loft(shoulder+up*.25f,shoulder+up*.31f,side,back,.087f,.060f,.086f,.057f,72+index%5);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var joint=shoulder+side*(sign*.17f);
                var elbow=joint+side*(sign*.064f)-up*.22f;
                Limb(joint,elbow,side,.053f,.043f,coat);
                Limb(elbow,elbow-back*.16f-side*(sign*.036f),side,.043f,.032f,coat);
            }
        }

        float Crown(float u)
        {
            // Higher at the center lines of the galleries, lower around each end.
            return layout.rearY + 5.45f + (((section & 1) == 0) ? 1.25f*Mathf.Sin(u*Mathf.PI) : 0f);
        }

        void NorthArch(float a, float b, int bay)
        {
            // Two rolled box chords form a tied arch over the long gallery.
            // The roof hangs from this spine between the end abutments.
            float depth = layout.upperDepth + .85f;
            float baseY = layout.rearY+5.1f;
            float reach = Mathf.Min(8.8f,layout.cx*.19f);
            Vector3 Bow(float u,float offset)
            {
                float arch = 4f*u*(1f-u);
                return At(u,depth+offset,baseY+arch*reach);
            }
            int count = 4;
            for (int k=0;k<count;k++)
            {
                float u = Mathf.Lerp(a,b,k/(float)count), v=Mathf.Lerp(a,b,(k+1f)/count);
                roof.Tube(Bow(u,-.62f),Bow(v,-.62f),.19f,97);
                roof.Tube(Bow(u,.62f),Bow(v,.62f),.16f,6);
                roof.Tube(Bow(u,-.62f),Bow(v,.62f),.044f,6);
                roof.Tube(Bow(u,.62f),Bow(u,-.62f),.048f,5);
                if (k % 2 == 0)
                {
                    float shell = Crown(u)-.88f;
                    roof.Tube(Bow(u,-.62f),At(u,depth-.62f,shell),.037f,6);
                    roof.Tube(Bow(u,.62f),At(u,depth+1.45f,shell),.046f,6);
                }
            }
            if (bay == 0 || bay == bays-1)
            {
                float edge = bay == 0 ? a : b;
                roof.Tube(Bow(edge,-.62f),At(edge,layout.rear+2f,layout.rearY-1.1f),.21f,5);
                roof.Tube(Bow(edge,.62f),At(edge,layout.rear+2f,layout.rearY-1.1f),.20f,6);
            }
        }

        void BlueHourCanopy(float a, float b, Mesh[] parts)
        {
            float mid = (a+b)*.5f;
            const float front = 2.3f;
            float depth = layout.rear + 3.1f - front;
            layout.Axes(section,mid,out _,out _,out var outward);
            var placement = Matrix4x4.TRS(At(mid,front,layout.rearY+2.1f),
                Quaternion.LookRotation(outward),
                new Vector3(layout.Length(section,front)*(b-a),1f,depth/19f));
            roof.AppendFixture(parts[0],placement,10);
            roof.AppendFixture(parts[1],placement,5);
            roofLights.AppendFixture(parts[2],placement,30);
        }

        void Canopy(float a, float b, int bay)
        {
            float front = 3.0f, back = layout.rear + 3.9f;
            // Folded steel roof planes follow the same curve as the tiers.
            for (int j = 0; j < 4; j++)
            {
                float u = Mathf.Lerp(a,b,j*.25f), v = Mathf.Lerp(a,b,(j+1)*.25f);
                float foldA = j % 2 == 0 ? .08f : .38f;
                float foldB = j % 2 == 0 ? .38f : .08f;
                float ya = Crown(u), yb = Crown(v);
                Vector3 fa = At(u,front,ya-2.10f+foldA), fb = At(v,front,yb-2.10f+foldB);
                Vector3 ba = At(u,back,ya+foldA*1.6f), bb = At(v,back,yb+foldB*1.6f);
                roof.Quad(fa,fb,bb,ba,up,j % 2 == 0 ? 7 : 8);
                // Closed shadow hull is independent of the audience camera's
                // cutaway. Only these two faces per roof strip cast shadows.
                roofShade.Quad(fa,fb,bb,ba,up,7);
                roofShade.Quad(fa,fb,bb,ba,-up,7);
                roof.Quad(fa-up*.13f,fb-up*.13f,bb-up*.13f,ba-up*.13f,-up,j % 2 == 0 ? 9 : 8);
                layout.Axes(section,(u+v)*.5f,out _,out _,out Vector3 n);
                roof.Quad(fa,fb,fb-up*.55f,fa-up*.55f,-n,6);
                roof.Quad(ba,bb,bb-up*.41f,ba-up*.41f,n,5);
                roof.Beam(fa+up*.04f,ba+up*.04f,.039f,6);
                // The soffit stringers read as fine horizontal lines between the trusses.
                for (int p = 1; p <= 3; p++)
                    roof.Beam(Vector3.Lerp(fa,ba,p*.25f)-up*.25f,Vector3.Lerp(fb,bb,p*.25f)-up*.25f,.052f,5);
            }
            float crown = Crown(a);
            var tip = At(a,front,crown-2.68f);
            // A dark perimeter truss gives the exposed roof a readable leading
            // edge, with diagonal bracing and brighter clipped-on luminaires.
            for (int k = 0; k < 4; k++)
            {
                float u = Mathf.Lerp(a,b,k*.25f), v = Mathf.Lerp(a,b,(k+1)*.25f);
                float low = Crown(u)-3.05f, high = Crown(v)-2.39f;
                roof.Beam(At(u,front,low),At(v,front,Crown(v)-3.05f),.079f,4);
                roof.Beam(At(u,front,low),At(v,front,high),.050f,5);
            }
            var outside = At(a,back,crown-.12f);
            var heel = At(a,back-2.6f,crown-2.49f);
            roof.Beam(tip,outside,.115f,6);
            roof.Beam(tip,heel,.115f,5);
            const int braces = 9;
            for (int i = 1; i < braces; i++)
            {
                var low = Vector3.Lerp(tip,heel,i/(float)braces);
                var high = Vector3.Lerp(tip,outside,i/(float)braces);
                roof.Beam(low,high,.047f,5);
                roof.Beam(low,Vector3.Lerp(tip,outside,(i+1)/(float)braces),.049f,6);
            }
            var column = At(a,back-.8f,layout.rearY-3.6f);
            roof.Beam(column,heel,.22f,5);
            roof.Beam(column,outside,.16f,6);
            // A second, slender tie line creates a recognizable sawtooth roof silhouette.
            var mast = At(a,back-.25f,crown+2.3f);
            roof.Beam(outside,mast,.115f,5);
            roof.Beam(mast,At(a,front+8f,crown-1.48f),.028f,6);

            // Inward-facing fixture banks hang below the leading edge.
            float mid = (a+b)*.5f;
            if ((bay + section) % 2 == 0 || bays <= 2)
            {
                float y = Crown(mid)-3.25f;
                float span = 1.42f / layout.Length(section,front);
                float p = mid-span, q = mid+span;
                layout.Axes(section,mid,out _,out Vector3 along,out Vector3 outward);
                var facing = (-outward*.85f-up*.53f).normalized;
                var rise = (up*.85f-outward*.53f).normalized;
                var center = At(mid,front+.01f,y+.025f) + facing*.22f;
                var hl = along*2.40f;
                var hv = rise*1.12f;
                lampHalo.Face(center-hl-hv,center+hl-hv,center+hl+hv,center-hl+hv,facing,
                    Vector2.zero,Vector2.right,Vector2.one,Vector2.up);
                int lampTint=(section+bay)%3 == 0 ? 29 : 30;
                if (fixtures!=null)
                {
                    var mount=Matrix4x4.TRS(center-facing*.18f,Quaternion.LookRotation(facing,rise),Vector3.one);
                    roof.AppendFixture(fixtures[0],mount,5);
                    roof.AppendFixture(fixtures[1],mount,6);
                    roofLights.AppendFixture(fixtures[2],mount,lampTint);
                }
                else
                {
                    Band(roof,p,q,front+.3f,y-.30f,front-.10f,y+.34f,2);
                    roof.Beam(At(p,front+.09f,y+.24f),At(p,front+.1f,y+1.1f),.047f,5);
                    roof.Beam(At(q,front+.09f,y+.24f),At(q,front+.1f,y+1.1f),.047f,5);
                    for (int i = 0; i < 8; i++)
                    for (int row = 0; row < 2; row++)
                    {
                        float l = Mathf.Lerp(p,q,(i+.13f)/8f), r = Mathf.Lerp(p,q,(i+.87f)/8f);
                        float zy = y-.22f+row*.28f, depth = front+.19f-row*.17f;
                        Band(roofLights,l,r,depth,zy,depth-.12f,zy+.21f,lampTint);
                    }
                }
            }
        }
    }
}
