using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Assistant referees and technical-area personnel, entirely outside the match simulation.</summary>
public sealed class TouchlineCast : MonoBehaviour
{
    internal const float TechnicalPadHeight = .041f;

    sealed class Assistant
    {
        public FootballerVisual actor;
        public float x, velocity, stride;
    }

    readonly Assistant[] assistants = new Assistant[2];
    readonly Transform[] cameraHeads = new Transform[2];
    readonly Transform[] operators = new Transform[2];
    readonly Transform[] coachHeads = new Transform[2];
    readonly FootballerVisual[] daylightCoaches = new FootballerVisual[2];
    readonly List<Transform> benchHeads = new List<Transform>();
    // v6 Phase 4 (UP11, kam: "Every Actor, from the start (Recommended)"; the checklist: "Removed:
    // the assistant referees that follow the lines by themselves, the touchline people and the
    // bench that no World drives"): the people a match of this platform does not drive, hidden
    // while it plays, and the World's officials and coaches the viewer adds, by actor id
    readonly List<GameObject> undriven = new List<GameObject>();
    readonly Dictionary<string, FootballerVisual> figures = new Dictionary<string, FootballerVisual>();
    bool worldMode;
    readonly Transform[] seatedCrew = new Transform[2];
    readonly Transform[] daylightCrew = new Transform[2];
    readonly List<FootballerVisual> reserves = new List<FootballerVisual>();
    readonly SquadRecipe[] squads = new SquadRecipe[2];
    readonly int[,] reserveNumbers = new int[2,7];
    bool daylightBench;
    Vector3 lastBall;
    float lastSeconds;
    readonly List<Mesh> meshes = new List<Mesh>();
    Material material;
    Material[] cameraFinishes;
    float halfLength, halfWidth;
    FootballerVisual referee;
    Vector3 refereePosition, refereeVelocity;
    float refereeTime = -1f;

    public Vector3 RefereePosition => refereePosition;

    public void Build(float length, float width)
    {
        foreach (var part in BuildParts(length, width)) { }
    }

    internal IEnumerable<object> BuildParts(float length, float width)
    {
        halfLength = length * .5f;
        halfWidth = width * .5f;
        material = new Material(Resources.Load<Shader>("TouchlineMaterials")) { name = "Technical area · cloth, hardware and rubber" };
        bool authoredFaces=PlayerHeads.SelectSideline(0)!=null;
        var furniture=TechnicalAreaModel.Shared;
        if (furniture!=null)
        {
            var metal=MatchPitch.Finish("Broadcast camera · anodised case",C(117,132,135),.32f,.19f);
            MatchPitch.FinishAlloy(metal,false);
            var grip=MatchPitch.Finish("Broadcast camera · lens grip and hood",C(35,40,47),.17f,0);
            var lens=MatchPitch.Finish("Broadcast camera · coated optics",C(42,83,101),.92f,.46f);
            var optics=Resources.Load<Shader>("BroadcastOptics");
            if (optics && optics.isSupported) lens.shader=optics;
            var tally=MatchPitch.Finish("Broadcast camera · tally lamp",C(196,45,31),.39f,0);
            tally.EnableKeyword("_EMISSION");
            tally.SetColor("_EmissionColor",new Color(.42f,.019f,.010f));
            cameraFinishes=new[]{metal,grip,lens,tally};
        }
        yield return null;
        referee = Child(transform, "Referee", Vector3.zero).gameObject.AddComponent<FootballerVisual>();
        referee.InitializeOfficial(FootballerVisual.OfficialRole.Center);
        yield return null;
        for (int i = 0; i < 2; i++)
        {
            bool home = i == 0;
            int side = home ? -1 : 1;
            var referee = new Assistant();
            assistants[i] = referee;
            var root = Child(transform, home ? "Near assistant referee" : "Far assistant referee", Vector3.zero);
            referee.actor = root.gameObject.AddComponent<FootballerVisual>();
            referee.actor.InitializeOfficial(home ? FootballerVisual.OfficialRole.Near : FootballerVisual.OfficialRole.Far);
            yield return null;
            var bench = Child(transform, home ? "Home technical area crew" : "Away technical area crew",
                new Vector3(side * length * .11f, 0, halfWidth));
            bench.localRotation = Quaternion.Euler(0, 180, 0);
            if (length >= 60f)
            {
                var pad = new SidelineMesh();
                MakeTechnicalPad(pad);
                Install(bench, "Technical area · rubber landing and drainage strip", pad, false);
            }
            var seated = Child(bench, "Crew at shelter floor level",
                Vector3.up * (length >= 60f ? TechnicalPadHeight : 0f));
            seatedCrew[i] = seated;
            var crew = new SidelineMesh();
            var heads = authoredFaces ? null : new SidelineMesh();
            var portraits = authoredFaces ? new AthleteMesh(seated) : null;
            var bones = new List<Transform>();
            var weights = new List<BoneWeight>();
            for (int seat = 0; seat < 9; seat++)
            {
                if (EmptySeat(i,seat)) continue;
                var portrait=authoredFaces ? PlayerHeads.SelectSideline(seat+(home?0:3)) : null;
                var pivot = MakeSubstitute(crew, heads, new Vector3((seat-4)*.74f, 0, -2.55f), seat, home,portrait?.skin);
                var bone = Child(seated, "Substitute watching play", pivot);
                benchHeads.Add(bone);
                if (portrait!=null)
                {
                    bone.localPosition+=Vector3.up*.023f;
                    bone.localScale=new Vector3(.98f+.013f*(seat%3),.977f,1f);
                    portraits.AddPortrait(bone,portrait,seated);
                    continue;
                }
                var weight = new BoneWeight { boneIndex0 = bones.Count, weight0 = 1 };
                bones.Add(bone);
                while (weights.Count < heads.Count) weights.Add(weight);
            }
            if (portraits!=null) InstallPortraits(seated,portraits,"Substitutes' faces",false);
            else InstallBenchHeads(seated,heads,bones,weights);
            Install(seated, "Bench players", crew, true);
            yield return null;
            var equipment = new SidelineMesh();
            MakeEquipment(equipment);
            Install(bench, "Drinks and medical kit", equipment, true).localPosition = seated.localPosition;
            // (v6 Phase 4, UP11: the bench players no World drives hidden while it plays; vexus-player's f32a357 drinks
            // and medical kit, no people, stay)
            undriven.Add(seated.gameObject);
            var coach = Child(bench, "Head coach", new Vector3(side*2.3f, 0, -.72f));
            undriven.Add(coach.gameObject);
            coach.localRotation = Quaternion.Euler(0, side*18f, 0);
            var body = new SidelineMesh();
            var coat = home ? C(50,72,77) : C(81,95,100);
            var coachPortrait=authoredFaces ? PlayerHeads.SelectSideline(home?4:3) : null;
            MakeStanding(body, coat, coachPortrait?.skin ?? (home ? Taupe : Brown), true,home);
            Install(coach, "Coach's tracksuit", body, true);
            if (authoredFaces)
            {
                var head=Child(coach,"Coach watching play",new Vector3(0,1.574f,.012f));
                var portrait=new AthleteMesh(coach);
                portrait.AddPortrait(head,coachPortrait,coach);
                InstallPortraits(coach,portrait,"Coach portrait",true);
                coachHeads[i]=head;
            }
            else
            {
                var head = new SidelineMesh();
                MakeHead(head, Vector3.zero, home ? Taupe : Brown, home ? C(92,88,77) : Hair, false,home ? 2 : 3);
                coachHeads[i] = Install(coach, "Coach watching play", head, true);
                coachHeads[i].localPosition = new Vector3(0,1.55f,.015f);
            }

            yield return null;
            // A long lens on each goal-line apron, behind the boards and out of the
            // pitch camera's sightlines. The lens head pans gently towards play.
            var station = Child(transform, "Goal-line camera unit",
                new Vector3(side*(halfLength+3.85f),0,side*15.7f));
            station.localRotation = Quaternion.Euler(0, home ? 59f : -108f, 0);
            var tripod = new SidelineMesh();
            MakeTripod(tripod);
            var operatorBody = Child(station, "Camera operator", new Vector3(.27f,0,-.57f));
            operators[i]=operatorBody;
            undriven.Add(operatorBody.gameObject);
            var operatorMesh = new SidelineMesh();
            MakeStanding(operatorMesh, Slate, home ? Brown : Taupe, false,home);
            MakeHead(operatorMesh,new Vector3(0,1.55f,.015f),home ? Brown : Taupe,Charcoal,true);
            Install(operatorBody,"Operator and headphones",operatorMesh,true);
            Install(station,"Camera tripod",tripod,true);
            if (furniture!=null)
            {
                cameraHeads[i]=Child(station,"Broadcast camera",Vector3.up*1.48f);
                MatchPitch.ApplyMesh(cameraHeads[i],"Anodised camera housing",furniture.cameraBody,cameraFinishes[0]);
                MatchPitch.ApplyMesh(cameraHeads[i],"Focus rings and hood",furniture.cameraGrip,cameraFinishes[1]);
                MatchPitch.ApplyMesh(cameraHeads[i],"Long lens",furniture.cameraLens,cameraFinishes[2],false);
                MatchPitch.ApplyMesh(cameraHeads[i],"Tally light",furniture.cameraTally,cameraFinishes[3],false);
            }
            else
            {
                var lens = new SidelineMesh();
                MakeCamera(lens);
                cameraHeads[i] = Install(station,"Broadcast camera",lens,true);
                cameraHeads[i].localPosition = Vector3.up * 1.48f;
            }
        }
    }

    static bool EmptySeat(int team,int seat) => team==0 ? seat==2 || seat==7 : seat==6 || seat==0;

    // Use the same appearance recipes as the starting eleven. Older recordings
    // without generated squads keep their authored technical areas.
    internal void SetSquads(SquadRecipe home,SquadRecipe away,MatchFeed.PlayerPose[] lineup,bool daylight)
    {
        foreach (var group in daylightCrew)
        {
            if(!group) continue;
            group.gameObject.SetActive(false);
            Destroy(group.gameObject);
        }
        System.Array.Clear(daylightCrew,0,daylightCrew.Length);
        reserves.Clear();
        if(benchBuild!=null) { StopCoroutine(benchBuild); benchBuild=null; }
        benchGeneration++;
        squads[0]=home;
        squads[1]=away;
        for(int team=0;team<2;team++)
        {
            int slot=0;
            for(int n=SquadRecipe.Count;n>0 && slot<7;n--)
            {
                if(SquadRecipe.Role(n)==SquadRecipe.Position.Keeper) continue;
                bool playing=false;
                foreach(var player in lineup)
                    if(player.team==team && player.number==n) { playing=true; break; }
                if(!playing) reserveNumbers[team,slot++]=n;
            }
            if(slot<7) squads[team]=null;
        }
        SetDaylight(daylight);
    }

    IEnumerator<object> coachBuild;

    IEnumerable<object> BuildCoaches()
    {
        SerranoMesh.PrepareMaterial();
        yield return null;
        for (int team = 0; team < 2; team++)
        {
            var original = coachHeads[team].parent;
            var root = Child(original.parent, "Touchline manager", original.localPosition);
            root.localRotation = original.localRotation;
            root.gameObject.SetActive(false);
            var actor = root.gameObject.AddComponent<FootballerVisual>();
            foreach (var part in actor.InitializeCoach(team)) yield return part;
            root.gameObject.AddComponent<BootContactShadows>().InitializeSeated(new[] { actor });
            daylightCoaches[team] = actor;
            yield return null;
        }
    }

    internal bool PrepareCoachPart()
    {
        if (coachBuild == null && daylightCoaches[0] && daylightCoaches[1]) return false;
        coachBuild ??= BuildCoaches().GetEnumerator();
        if (coachBuild.MoveNext()) return true;
        coachBuild.Dispose();
        coachBuild = null;
        return false;
    }

    internal void SetDaylight(bool enabled)
    {
        // Manual playback and mid-match look changes require a complete cast immediately.
        if (enabled) while (PrepareCoachPart()) { }
        for(int team=0;team<2;team++)
        {
            var original=coachHeads[team].parent;
            original.gameObject.SetActive(!enabled);
            if (daylightCoaches[team])
            {
                if (enabled) daylightCoaches[team].SetCoachCrest(team == 0);
                daylightCoaches[team].gameObject.SetActive(enabled);
            }
        }
        daylightBench=enabled && squads[0]!=null && squads[1]!=null;
        foreach(var crew in seatedCrew) crew.gameObject.SetActive(!daylightBench);
        if(daylightBench && reserves.Count==0 && benchBuild==null)
            benchBuild=StartCoroutine(BuildBench(++benchGeneration));
        foreach(var group in daylightCrew) if(group) group.gameObject.SetActive(daylightBench);
        WatchPlay(lastBall,lastSeconds);
    }

    // the substitutes built one a frame, not all fourteen in one (a frame of 1.7 s held the app, measured; kam:
    // "NOTHING IN THE APP MUST BLOCK THE UI THREAD")
    Coroutine benchBuild;
    int benchGeneration;

    System.Collections.IEnumerator BuildBench(int generation)
    {
        var recipe=ScriptableObject.CreateInstance<PlayerStudio>();
        for(int team=0;team<2;team++)
        {
            var crew=seatedCrew[team];
            var group=daylightCrew[team]=Child(crew.parent,"Daylight substitutes",crew.localPosition);
            group.gameObject.SetActive(daylightBench);
            var bench=new FootballerVisual[7];
            int slot=0;
            for(int seat=0;seat<9;seat++)
            {
                if(EmptySeat(team,seat)) continue;
                yield return null;
                // (the squads changed meanwhile: this bench is not theirs any more)
                if(generation!=benchGeneration || squads[team]==null || !group) { Destroy(recipe); benchBuild=null; yield break; }
                int number=reserveNumbers[team,slot++];
                squads[team].Fill(recipe,number,true);
                recipe.awayKit=team==1;
                var root=Child(group,"Reserve "+number,V((seat-4)*.74f,0,-2.55f));
                var actor=root.gameObject.AddComponent<FootballerVisual>();
                actor.InitializeGenerated(50+reserves.Count,recipe,seated:true);
                actor.SitOnBench(reserves.Count,team==0 ? seat==3 || seat==4 || seat==6 : seat==3);
                bench[slot-1]=actor;
                reserves.Add(actor);
            }
            group.gameObject.AddComponent<BootContactShadows>().InitializeSeated(System.Array.FindAll(bench,b=>b!=null));
        }
        Destroy(recipe);
        benchBuild=null;
    }

    public void Present(MatchFeed.Frame frame, float dt, bool cut)
    {
        bool world = frame.figures != null && frame.figures.Length > 0;
        if (world != worldMode)
        {
            worldMode = world;
            foreach (var go in undriven) if (go) go.SetActive(!world);
            foreach (var f in figures.Values) if (f) f.gameObject.SetActive(world);
        }
        if (world)
        {
            PresentWorld(frame, dt, cut);
            return;
        }
        PresentReferee(frame, dt, cut);
        Vector3 ball = frame.ball;
        for (int i=0; i<2; i++)
        {
            var assistant = assistants[i];
            int end = i == 0 ? -1 : 1;
            int team = -1;
            foreach (var player in frame.players)
                if (player.keeper && player.position.x * end > 0) { team = player.team; break; }
            float first = 0, second = 0;
            foreach (var player in frame.players)
            {
                if (player.team != team) continue;
                float x = player.position.x * end;
                if (x > first) { second = first; first = x; }
                else if (x > second) second = x;
            }
            float target = end * Mathf.Clamp(Mathf.Max(second, ball.x * end), 0, halfLength);
            var restart = frame.restart;
            bool cornerPost = restart.kind == MatchFeed.RestartKind.Corner &&
                restart.point.z * end > 0;
            float cornerX = restart.point.x;
            if (!cornerPost)
                foreach (var player in frame.players)
                    if (player.contactKind == MatchFeed.ContactKind.CornerKick &&
                        player.contactAge >= 0f && player.contactAge < .32f &&
                        player.contactPoint.z * end > 0)
                    { cornerPost = true; cornerX = player.contactPoint.x; break; }
            if (cornerPost) target = Mathf.Sign(cornerX) * halfLength;
            if (cut) { assistant.x = target; assistant.velocity = 0f; assistant.stride=0f; }
            else if (dt > 0)
            {
                assistant.x = Mathf.SmoothDamp(assistant.x, target, ref assistant.velocity, .32f, 7.1f, dt);
                assistant.stride = Mathf.Repeat(assistant.stride + Mathf.Abs(assistant.velocity) * dt, 10f);
            }
            var spot = new Vector3(assistant.x,0,end*(halfWidth+(cornerPost ? 2.35f : .39f)));
            var face = new Vector3(Mathf.Clamp(assistant.velocity * .20f,-.92f,.92f),0,-end).normalized;
            assistant.actor.SetBallContext(ball, MatchFeed.ContactKind.None, ball,-1,cut);
            assistant.actor.Pose(spot,face,Vector3.right*assistant.velocity,0,false,0,dt);
            var sway = Mathf.Sin(assistant.stride * 3.4f) * Mathf.Min(7f, Mathf.Abs(assistant.velocity));
            assistant.actor.PoseAssistantFlag(Quaternion.LookRotation(face) * Quaternion.Euler(0,0,10f+sway));

            var rig = cameraHeads[i];
            var local = rig.parent.InverseTransformPoint(ball);
            float pan = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg,-62,62);
            rig.localRotation = Quaternion.Euler(1.2f,pan,0);
            var panGrip=Quaternion.Euler(0,pan,0);
            operators[i].localPosition=panGrip*V(.245f,0,-.56f);
            operators[i].localRotation=panGrip;
            var head = coachHeads[i];
            local = head.parent.InverseTransformPoint(ball);
            float look = Mathf.Clamp(Mathf.Atan2(local.x, local.z)*Mathf.Rad2Deg,-48,48);
            head.localRotation = Quaternion.Euler(2,look,0);
        }
        WatchPlay(ball,frame.matchSeconds);
    }

    void WatchPlay(Vector3 ball,float seconds)
    {
        lastBall=ball;
        lastSeconds=seconds;
        for(int team=0;team<2;team++)
            if(daylightCoaches[team] && daylightCoaches[team].isActiveAndEnabled)
                daylightCoaches[team].CoachFromTouchline(team,ball,seconds);
        if(daylightBench)
        {
            for(int i=0;i<reserves.Count;i++) reserves[i].WatchFromBench(i,ball,seconds);
            return;
        }
        // The substitutes glance toward competing lines of play with different head angles.
        // Bones rotate around their own necks and share one draw per bench.
        for (int index = 0; index < benchHeads.Count; index++)
        {
            var head = benchHeads[index];
            var local = head.parent.InverseTransformPoint(ball) - head.localPosition;
            float phase = seconds * (.49f+.023f*index)+index*2.17f;
            float yaw = Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-39,39);
            head.localRotation = Quaternion.Euler(4*Mathf.Sin(phase)+index%4-1, yaw*.57f + 9*Mathf.Sin(phase*.63f), (index%3-1)*3f);
        }
    }

    /// <summary>A match of this platform's officials and coaches, each where the World puts it:
    /// the referee and the two assistant referees are this cast's own bodies (the nearer
    /// touchline's assistant the first), the fourth official and the coaches added; nobody moves
    /// by itself.</summary>
    void PresentWorld(MatchFeed.Frame frame, float dt, bool cut)
    {
        Vector3 ball = frame.ball;
        int assistant = 0;
        var seen = new HashSet<string>();
        foreach (var f in frame.figures)
        {
            var face = f.facing.sqrMagnitude > 1e-4f ? f.facing.normalized : Vector3.forward;
            FootballerVisual body;
            if (f.kind == "referee")
            {
                body = referee;
                refereePosition = f.position;
                refereeVelocity = f.velocity;
            }
            else if (f.kind == "assistant_referee" && assistant < 2)
            {
                // (the nearer touchline's, z below the halfway, first; then the other)
                int slot = f.position.z < 0f ? 0 : 1;
                if (assistants[slot].actor == null || seen.Contains("assistant" + slot)) slot = 1 - slot;
                seen.Add("assistant" + slot);
                assistant++;
                var a = assistants[slot];
                a.actor.SetBallContext(ball, MatchFeed.ContactKind.None, ball, -1, cut);
                a.actor.Pose(f.position, face, f.velocity, 0, false, 0, dt);
                // (its flag up while its hand sign is shown, as the World carries it; down otherwise)
                // (the flag part of the official's body since vexus-player's f32a357: its pivot turned, the arm posed)
                if (f.sign != null)
                    a.actor.PoseAssistantFlagRaised(Quaternion.LookRotation(face) * Quaternion.Euler(-160f, 0, 0));
                else a.actor.PoseAssistantFlag(Quaternion.LookRotation(face) * Quaternion.Euler(0, 0, 10f));
                continue;
            }
            else
            {
                if (!figures.TryGetValue(f.id, out body) || body == null)
                {
                    bool official = f.kind != "coach";
                    var go = Child(transform, (official ? "Official " : "Coach ") + (f.name ?? f.id), Vector3.zero);
                    body = go.gameObject.AddComponent<FootballerVisual>();
                    body.Initialize(46 + figures.Count, f.team != 1, false, 0, official);
                    figures[f.id] = body;
                }
            }
            body.SetBallContext(ball, MatchFeed.ContactKind.None, ball, -1, cut);
            body.Pose(f.position, face, f.velocity, 0, false, 0, dt);
            // (an official's hand sign as the World carries it: the arm out, held while it is shown)
            if (f.sign != null && f.kind != "coach")
            {
                var key = f.id + "|" + f.sign;
                if (!signSince.TryGetValue(key, out float since)) signSince[key] = since = frame.matchSeconds;
                float age = Mathf.Min(frame.matchSeconds - since, .9f);
                body.SignalRestart(face, age, false);
            }
            else signSince.Remove(f.id + "|" + f.sign);
        }
    }

    // when each official began showing its sign (match seconds), for its arm's rise
    readonly Dictionary<string, float> signSince = new Dictionary<string, float>();

    void PresentReferee(MatchFeed.Frame frame, float dt, bool cut)
    {
        var restart = frame.restart;
        bool whistle = restart.Active && MatchStoppage.RequiresWhistle(restart.cause);
        bool goal = restart.Active && restart.cause == MatchFeed.RestartCause.Goal;
        bool signaling = (whistle || goal) && restart.age < 1.48f;
        var subject = signaling ? restart.point : frame.ball;
        subject.y = 0f;
        // Keep the referee on a diagonal several meters away from the likely
        // next contact, with a clear line of sight to the ball and its marker.
        var target = new Vector3(subject.x * .84f, 0f, subject.z * .86f - 5.4f);
        bool seek = refereeTime < 0f || frame.matchSeconds < refereeTime || frame.matchSeconds - refereeTime > .40f;
        refereeTime = frame.matchSeconds;
        if (!seek)
        {
            Vector3 clearance = Vector3.zero;
            foreach (var player in frame.players)
            {
                var away = refereePosition - player.position;
                float distance = away.magnitude;
                if (distance > .01f && distance < 2.2f) clearance += away * (2.2f / distance - 1f);
            }
            target += Vector3.ClampMagnitude(clearance, 2.5f);
        }
        target.x = Mathf.Clamp(target.x, -halfLength + 4f, halfLength - 4f);
        target.z = Mathf.Clamp(target.z, -halfWidth + 3f, halfWidth - 3f);
        if (seek)
        {
            refereePosition = target;
            refereeVelocity = Vector3.zero;
        }
        else if (dt > 0f)
            refereePosition = Vector3.SmoothDamp(refereePosition, target, ref refereeVelocity, .49f, 6.6f, dt);

        var direction = subject - refereePosition;
        if (signaling)
        {
            if (goal) direction = -refereePosition;
            else
            {
                foreach (var keeper in frame.players)
                {
                    if (keeper.keeper && keeper.team == restart.team)
                    {
                        var attack = keeper.position.x < 0f ? Vector3.right : Vector3.left;
                        direction = restart.kind == MatchFeed.RestartKind.Penalty ?
                            attack * (halfLength - 11f) - refereePosition : attack;
                        break;
                    }
                }
            }
        }
        if (direction.sqrMagnitude < .01f) direction = referee.transform.forward;
        Vector3 facing = direction.normalized;
        if (!signaling && refereeVelocity.sqrMagnitude > 4f)
            facing = Vector3.Slerp(facing, refereeVelocity.normalized, .63f);
        referee.SetBallContext(frame.ball, MatchFeed.ContactKind.None, subject, -1f, cut);
        referee.Pose(refereePosition, facing, refereeVelocity, 0f, false, 0f, dt);
        if (signaling) referee.SignalRestart(direction.normalized, restart.age, whistle);
        referee.HangWhistle();
    }

    void InstallBenchHeads(Transform bench,SidelineMesh heads,List<Transform> bones,List<BoneWeight> weights)
    {
        var t = Child(bench,"Substitutes' faces",Vector3.zero);
        var mesh = heads.Finish("Substitutes' faces",false);
        var poses = new Matrix4x4[bones.Count];
        for (int i=0;i<bones.Count;i++) poses[i]=bones[i].worldToLocalMatrix*t.localToWorldMatrix;
        mesh.bindposes=poses; mesh.boneWeights=weights.ToArray();
        var skin=t.gameObject.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh=mesh; skin.sharedMaterial=material; skin.bones=bones.ToArray(); skin.rootBone=bench;
        var bounds=mesh.bounds; bounds.Expand(.30f); skin.localBounds=bounds;
        skin.quality=SkinQuality.Bone1;
        mesh.UploadMeshData(true); meshes.Add(mesh);
    }

    void InstallPortraits(Transform parent,AthleteMesh portraits,string label,bool shadows)
    {
        var skin=Child(parent,label,Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        var mesh=portraits.Install(skin,FootballerVisual.SharedKit(),parent);
        var bounds=mesh.bounds;
        bounds.Expand(.30f);
        skin.localBounds=bounds;
        skin.shadowCastingMode=shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mesh.UploadMeshData(true);
        meshes.Add(mesh);
    }

    static Transform Child(Transform parent, string label, Vector3 local)
    {
        var t = new GameObject(label).transform;
        t.SetParent(parent,false);
        t.localPosition = local;
        return t;
    }
    Transform Install(Transform parent,string name,SidelineMesh shape,bool shadows)
    {
        var t = Child(parent,name,Vector3.zero);
        var mesh = shape.Finish(name);
        meshes.Add(mesh);
        t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = t.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return t;
    }
    void OnDestroy()
    {
        coachBuild?.Dispose();
        foreach (var mesh in meshes) if (mesh) Destroy(mesh);
        if (material) Destroy(material);
        if (cameraFinishes!=null) foreach (var finish in cameraFinishes) if (finish) Destroy(finish);
    }

    static Color32 C(byte r,byte g,byte b) => new Color32(r,g,b,255);
    static readonly Color32 Navy=C(39,52,66), Slate=C(66,75,83), Charcoal=C(38,37,38);
    static readonly Color32 Hair=C(53,40,33), Taupe=C(189,136,100), Brown=C(130,83,57);
    static readonly Color32 Chalk=C(225,229,215), Steel=C(136,149,153), Boot=C(47,48,53);
    static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);


    static void MakeTechnicalPad(SidelineMesh m)
    {
        const float halfSpan = 4.16f;
        const float front = -1.59f, back = -3.23f;
        const float crown = TechnicalPadHeight;
        const float bevel = .055f;
        var curb = C(96,107,103);
        m.FinishType = SidelineFinish.Ground;

        // Low bevels meet the grass at the edges. Large tiles avoid a high-frequency grid.
        Vector3 Rim(int i, bool inner)
        {
            float edge = inner ? bevel : 0f;
            float x = (i == 0 || i == 3 ? -1 : 1) * (halfSpan - edge);
            float z = i < 2 ? front - edge : back + edge;
            return V(x, inner ? crown : .003f, z);
        }
        for (int i = 0; i < 4; i++)
        {
            int next = (i + 1) % 4;
            m.Panel(Rim(i, false), Rim(next, false), Rim(next, true), Rim(i, true), curb);
        }
        var seam = C(54,61,58);
        m.Panel(Rim(0,true)-V(0,.002f,0), Rim(1,true)-V(0,.002f,0),
            Rim(2,true)-V(0,.002f,0), Rim(3,true)-V(0,.002f,0), seam);
        const int tiles = 4;
        float tileSpan = 2 * (halfSpan - bevel) / tiles;
        for (int i = 0; i < tiles; i++)
        {
            float start = -halfSpan + bevel + i * tileSpan + .005f;
            float end = start + tileSpan - .01f;
            var pad = Mix(C(83,99,93), C(96,110,100), i % 2 == 0 ? .27f : .54f);
            m.Panel(V(start,crown,front-bevel), V(end,crown,front-bevel),
                V(end,crown,back+bevel), V(start,crown,back+bevel), pad);
        }
        float grateZ = back + .13f;
        m.Box(V(0,crown,grateZ),V(8.16f,.004f,.134f),C(47,58,58));
        for (int i = -20; i <= 20; i++)
            m.Box(V(i*.196f,crown+.003f,grateZ),V(.035f,.004f,.112f),C(73,85,83));
    }

    static Color32 Mix(Color32 a,Color32 b,float blend) => Color32.Lerp(a,b,blend);

    static void MakeHead(SidelineMesh m,Vector3 p,Color32 skin,Color32 hair,bool phones,int style=0)
    {
        m.FinishType = SidelineFinish.Skin;
        Vector3 P(float x,float y,float z) => p+V(x,y,z);
        var warm = Mix(skin,C(112,57,47),.27f);
        var lips = Mix(skin,C(103,48,47),.55f);
        m.Loft(P(0,-.018f,-.006f),P(0,.095f,.001f),.054f,.060f,.055f,.050f,skin);
        m.Loft(P(0,.048f,.024f),P(0,.100f,.014f),.039f,.079f,.050f,.077f,skin);
        m.Loft(P(0,.099f,.014f),P(0,.175f,.012f),.079f,.090f,.077f,.091f,skin);
        m.Oval(P(0,.180f,.004f),V(.091f,.085f,.095f),skin);
        m.FinishType = SidelineFinish.Cloth;
        m.Oval(P(0,.22f,-.004f),V(.092f,.055f+style%3*.007f,.094f),hair);
        m.Oval(P(0,.168f,-.056f),V(.081f,.073f,.046f),hair);
        if (style%4==1) m.Oval(P(.020f,.239f,.024f),V(.078f,.052f,.075f),hair);
        if (style%4==2) m.Oval(P(-.023f,.224f,.028f),V(.072f,.047f,.074f),hair);
        m.FinishType = SidelineFinish.Skin;
        m.Loft(P(0,.124f,.105f),P(0,.177f,.096f),.021f,.013f,.023f,.011f,skin);
        m.Oval(P(0,.123f,.111f),V(.021f,.013f,.017f),skin);
        m.Limb(P(-.026f,.100f,.090f),P(.026f,.100f,.090f),.0038f,.0042f,lips);
        for (int side=-1; side<=1; side+=2)
        {
            m.Oval(P(side*.088f,.139f,.003f),V(.015f,.026f,.018f),skin);
            m.Oval(P(side*.099f,.140f,.006f),V(.006f,.014f,.010f),warm);
            m.Oval(P(side*.041f,.157f,.094f),V(.021f,.008f,.005f),Mix(Chalk,skin,.44f));
            m.Oval(P(side*.039f,.157f,.099f),V(.007f,.007f,.003f),Charcoal);
            m.Limb(P(side*.020f,.173f,.097f),P(side*.063f,.168f,.082f),.006f,.005f,hair);
            m.Oval(P(side*.058f,.133f,.077f),V(.025f,.020f,.011f),skin);
            if (style%4==3) m.Oval(P(side*.063f,.099f,.032f),V(.023f,.034f,.040f),Mix(skin,hair,.49f));
        }
        if (phones)
        {
            m.FinishType = SidelineFinish.Polymer;
            for (int s=-1;s<=1;s+=2)
            {
                m.Oval(P(s*.097f,.145f,0),V(.026f,.042f,.035f),Charcoal);
                m.Oval(P(s*.115f,.15f,.002f),V(.011f,.031f,.027f),Slate);
                m.Limb(P(s*.103f,.183f,0),P(s*.081f,.249f,-.006f),.010f,.010f,Charcoal);
                m.Limb(P(s*.081f,.249f,-.006f),P(s*.025f,.269f,-.008f),.010f,.011f,Charcoal);
            }
            m.Limb(P(-.101f,.130f,.025f),P(-.046f,.104f,.121f),.004f,.004f,Charcoal);
            m.Oval(P(-.042f,.104f,.120f),V(.013f,.007f,.007f),Boot);
        }
        m.FinishType = SidelineFinish.Cloth;
    }

    static Vector3 MakeSubstitute(SidelineMesh m,SidelineMesh heads,Vector3 p,int n,bool home,Color32? portraitSkin)
    {
        int pose=(n+(home?1:2))%5;
        bool bib=n%4!=0;
        var jersey=home ? C(21,120,111) : C(191,63,48);
        var bibColor=home
            ? Mix(C(167,186,72),C(206,219,107),.22f*(n%3))
            : Mix(C(133,166,215),C(155,179,206),.34f*(n%3));
        var shorts=home ? C(210,220,211) : Navy;
        var sockTrim=home ? C(207,221,199):C(240,190,145);
        var skin=portraitSkin ?? (n%4==1 ? Brown : n%4==0 ? Taupe : n%4==2 ? C(213,159,116) : C(166,108,81));
        var hair=n%3==0 ? Hair : n%3==2 ? C(67,46,37):Charcoal;
        float lean=pose==0?.17f:pose==1?-.037f:pose==2?.105f:pose==3?.045f:.080f;
        float sideways=(pose==4?.055f:pose==2?-.038f:0);
        float tall=1.030f+(n%3)*.020f-(pose==0?.040f:0);
        var waist=p+V(0,.545f,.015f);
        var rib=p+V(sideways*.77f,tall-.105f,.019f+.80f*lean);
        var shoulder=p+V(sideways,tall,.023f+lean);
        m.Oval(p+V(0,.52f,.015f),V(.175f,.109f,.142f),shorts);
        var neck=shoulder+V(0,.037f,.010f);
        m.TrainingShirt(waist,rib,shoulder,neck,jersey,bib,bibColor);
        m.Loft(neck-V(0,.016f,0),neck+V(0,.006f,0),.078f,.068f,.069f,.061f,Mix(jersey,Chalk,.42f));
        if (heads!=null) MakeHead(heads,neck+V(0,.002f,.005f),skin,hair,false,n);
        for(int s=-1;s<=1;s+=2)
        {
            var hip=p+V(s*.104f,.51f,.034f);
            var knee=p+V(s*(.124f+(n%3)*.028f),.480f-s*(pose==3?.018f:0),.37f+.033f*(s==1&&pose==2?1:0));
            var foot=p+V(s*(pose==1?.226f:.158f),.065f,.345f+(s==1?.09f:-.06f)+(pose==1?.115f:0));
            m.Limb(hip,Vector3.Lerp(hip,knee,.70f),.104f,.094f,shorts);
            m.Limb(Vector3.Lerp(hip,knee,.67f),knee,.081f,.072f,skin);
            m.Limb(knee,Vector3.Lerp(knee,foot,.20f),.073f,.068f,skin);
            m.Limb(Vector3.Lerp(knee,foot,.16f),foot,.073f,.043f,jersey);
            m.Limb(Vector3.Lerp(knee,foot,.18f),Vector3.Lerp(knee,foot,.212f),.073f,.072f,sockTrim);
            var boots=n%4==1 ? C(186,177,101) : n%4==3 ? C(145,173,170):Boot;
            m.Oval(foot+V(0,-.012f,.054f),V(.059f,.044f,.140f),boots);
            m.Oval(foot+V(0,-.042f,.054f),V(.061f,.020f,.139f),Boot);
            var sh=shoulder+V(s*.157f,-.026f,-.002f);
            Vector3 elbow,hand;
            switch(pose)
            {
                case 0: elbow=knee+V(s*.03f,.12f,-.03f); hand=p+V(s*.045f,.605f,.481f); break;
                case 1: elbow=sh+V(s*.082f,-.237f,.044f); hand=sh+V(-s*.200f,-.150f,.159f); break;
                case 2: elbow=sh+V(s*.085f,-.220f,.072f); hand=knee+V(s*.008f,.059f,.025f); break;
                case 3: elbow=sh+V(s*.082f,-.233f,.086f); hand=s==1?neck+V(.115f,.055f,.078f):knee+V(0,.07f,0); break;
                default: elbow=sh+V(s*.075f,-.249f,.071f); hand=p+V(s*.07f,.66f,.273f); break;
            }
            var cuff=Vector3.Lerp(sh,elbow,.61f);
            m.Oval(sh,V(.071f,.071f,.071f),jersey);
            m.Limb(sh,cuff,.071f,.061f,jersey);
            m.Limb(Vector3.Lerp(sh,cuff,.92f),cuff,.062f,.061f,Mix(jersey,Chalk,.30f));
            m.Limb(cuff,elbow,.058f,.045f,skin);
            m.Limb(elbow,hand,.047f,.032f,skin);
            m.Oval(hand,V(.040f,.034f,.052f),skin);
            if(pose==3 && s==1) m.Limb(hand+V(.005f,-.048f,.026f),hand+V(-.034f,.052f,.050f),.025f,.017f,C(146,182,182));
        }
        return neck+V(0,.002f,.005f);
    }

    static void MakeStanding(SidelineMesh m,Color32 coat,Color32 skin,bool coach,bool home)
    {
        var panelColor = coach ? Mix(coat,Steel,.19f) : C(101,137,151);
        var trim = coach ? (home ? C(74,146,136) : C(178,100,74)) : C(189,198,189);
        var lower = Mix(coat,Charcoal,.30f);
        var hem=V(.008f,.873f,-.012f);
        var belly=V(.013f,1.06f,-.006f);
        var chest=V(-.004f,1.36f,.014f);
        var shoulders=V(-.010f,1.454f,.013f);
        var collar=V(-.005f,1.528f,.008f);
        m.Loft(hem,belly,.174f,.173f,.124f,.124f,coat);
        m.Loft(belly,chest,.173f,.205f,.124f,.139f,coat);
        m.Loft(chest,shoulders,.205f,.19f,.139f,.105f,panelColor);
        m.Loft(shoulders,collar,.189f,.080f,.105f,.070f,panelColor);
        m.Loft(hem-V(0,.020f,0),hem,.174f,.175f,.124f,.125f,lower);
        m.Loft(collar-V(0,.018f,0),collar+V(0,.036f,0),.087f,.078f,.076f,.072f,lower);
        // Zipper tape follows the chest contour, and a pull reflects more than the fabric.
        var zipA=V(.009f,.873f,.115f); var zipB=V(.013f,1.06f,.119f);
        var zipC=V(-.004f,1.36f,.155f); var zipD=V(-.005f,1.524f,.080f);
        m.Limb(zipA,zipB,.0045f,.0045f,Steel); m.Limb(zipB,zipC,.0045f,.0045f,Steel);
        m.Limb(zipC,zipD,.0045f,.0045f,Steel);
        m.Limb(V(-.005f,1.50f,.094f),V(.002f,1.48f,.103f),.005f,.005f,Chalk);
        for(int side=-1;side<=1;side+=2)
        {
            var hip=V(side*.092f,.93f,0);
            float shift=side*(home?.060f:.088f);
            Vector3 knee=V(side*.11f,.5f,shift), ankle=V(side*.146f,.084f,shift-.026f);
            m.Limb(hip,knee,.105f,.079f,lower);
            m.Limb(knee,ankle,.079f,.046f,lower);
            m.Limb(knee+V(side*.072f,.012f,0),ankle+V(side*.046f,.016f,0),.003f,.003f,Slate);
            m.Oval(ankle+V(0,-.018f,.053f),V(.068f,.049f,.141f),Boot);
            m.Oval(ankle+V(0,-.064f,.052f),V(.069f,.016f,.143f),Mix(Boot,Steel,.23f));
            var pocketLow=V(side*.089f,.984f,.10f);
            var pocketHigh=V(side*.151f,1.075f,.077f);
            m.Limb(pocketLow,pocketHigh,.006f,.006f,lower);
            m.Limb(pocketHigh,pocketHigh+V(.004f,-.019f,.003f),.003f,.003f,Steel);
            var shoulder=V(side*.178f,1.414f,.012f);
            Vector3 elbow,hand;
            if (!coach)
            {
                elbow=V(side*.238f,1.22f,.102f);
                hand=side==1 ? V(.012f,1.43f,.214f) : V(-.22f,1.58f,.245f);
            }
            else if (home)
            {
                elbow=V(side*.218f,1.14f,.12f);
                hand=V(-side*.099f,1.24f+side*.029f,.17f);
            }
            else
            {
                elbow=side==1 ? V(.287f,1.22f,.052f) : V(-.228f,1.135f,.029f);
                hand=side==1 ? V(.181f,1.038f,.113f) : V(-.143f,.965f,.119f);
            }
            m.Oval(shoulder,V(.081f,.074f,.081f),panelColor);
            var shoulderEnd=Vector3.Lerp(shoulder,elbow,.40f);
            m.Limb(shoulder,shoulderEnd,.079f,.068f,panelColor);
            m.Limb(shoulderEnd,elbow,.068f,.061f,coat);
            var cuff=Vector3.Lerp(elbow,hand,.88f);
            m.Limb(elbow,cuff,.061f,.045f,coat); m.Limb(cuff,hand,.045f,.041f,lower);
            m.Oval(hand,V(.039f,.037f,.056f),skin);
            var shoulderMark=shoulder+V(side*.043f,.017f,.067f);
            m.Limb(shoulderMark,shoulderEnd+V(side*.047f,0,.048f),.004f,.003f,trim);
        }
        if(coach)
        {
            var crest=V(.077f,1.364f,.142f);
            m.Panel(crest+V(-.015f,.019f,0),crest+V(.016f,.014f,0),crest+V(.012f,-.009f,0),crest+V(-.006f,-.018f,0),trim,true);
        }
        else
        {
            // A blue utility vest reads against the dark clothes and tripod at a distance.
            m.Loft(V(.013f,1.045f,-.006f),V(-.004f,1.36f,.014f),.179f,.211f,.129f,.144f,panelColor);
            m.Loft(V(-.004f,1.36f,.014f),V(-.010f,1.454f,.013f),.211f,.196f,.144f,.111f,panelColor);
            // Side-entry pouch and laminated field credential.
            m.Box(V(.138f,1.12f,.098f),V(.062f,.081f,.039f),lower);
            m.Limb(V(-.045f,1.49f,.101f),V(.061f,1.29f,.153f),.004f,.004f,trim);
            m.Limb(V(.046f,1.49f,.098f),V(.061f,1.29f,.153f),.004f,.004f,trim);
            m.Box(V(.064f,1.26f,.150f),V(.036f,.062f,.006f),Chalk);
        }
    }

    static void MakeEquipment(SidelineMesh m)
    {
        m.FinishType = SidelineFinish.Polymer;
        m.Box(V(3.77f,.17f,-2.15f),V(.45f,.32f,.31f),C(44,98,115));
        m.Box(V(3.77f,.34f,-2.15f),V(.48f,.064f,.33f),Chalk);
        for(int side=-1;side<=1;side+=2)
        {
            m.Box(V(3.77f+side*.139f,.285f,-1.989f),V(.034f,.079f,.013f),Steel);
            m.Limb(V(3.77f+side*.185f,.338f,-2.15f),V(3.77f+side*.185f,.41f,-2.15f),.012f,.012f,Navy);
        }
        m.Limb(V(3.585f,.41f,-2.15f),V(3.955f,.41f,-2.15f),.012f,.012f,Navy);
        m.Box(V(-3.13f,.137f,-1.67f),V(.41f,.22f,.26f),C(48,68,76));
        m.Oval(V(-3.13f,.239f,-1.67f),V(.202f,.065f,.127f),C(54,75,80));
        m.Box(V(-3.13f,.114f,-1.526f),V(.239f,.088f,.042f),Navy);
        for(int s=-1;s<=1;s+=2)
        {
            m.Limb(V(-3.13f+s*.087f,.24f,-1.57f),V(-3.13f+s*.074f,.33f,-1.65f),.009f,.009f,Charcoal);
            m.Box(V(-3.13f+s*.143f,.142f,-1.534f),V(.013f,.197f,.012f),Steel);
        }
        m.Limb(V(-3.204f,.33f,-1.65f),V(-3.056f,.33f,-1.65f),.011f,.011f,Charcoal);
        m.Box(V(3.62f,.05f,-1.82f),V(.43f,.086f,.104f),C(65,106,112));
        for(int n=0;n<5;n++)
        {
            var at=V(3.47f+n*.075f,.02f,-1.82f);
            m.Limb(at,at+V(0,.20f,0),.031f,.027f,C(225,222,194));
            m.Limb(at+V(0,.20f,0),at+V(0,.231f,0),.019f,.015f,C(220,100,65));
        }
    }

    static void MakeTripod(SidelineMesh m)
    {
        for(int leg=0;leg<3;leg++)
        {
            float a=leg*2.0944f+.38f;
            var foot=V(.49f*Mathf.Sin(a),.026f,.49f*Mathf.Cos(a));
            var top=V(.052f*Mathf.Sin(a),1.35f,.052f*Mathf.Cos(a));
            m.Limb(foot,Vector3.Lerp(foot,top,.48f),.020f,.022f,Steel);
            m.Limb(Vector3.Lerp(foot,top,.44f),top,.031f,.036f,Charcoal);
            var wedge=Vector3.Lerp(foot,top,.44f);
            m.Limb(wedge,wedge+V(0,.041f,0),.039f,.035f,Slate);
            m.Limb(V(0,.22f,0),Vector3.Lerp(foot,top,.23f),.009f,.009f,Steel);
            m.Oval(foot,V(.039f,.022f,.039f),Boot);
        }
        m.Limb(V(0,1.32f,0),V(0,1.53f,0),.088f,.072f,Charcoal);
    }
    static void MakeCamera(SidelineMesh m)
    {
        var housing=C(96,108,111);
        var shell=C(192,202,197);
        m.FinishType = SidelineFinish.Polymer;
        m.Box(V(0,.13f,-.015f),V(.295f,.225f,.39f),housing);
        m.Box(V(0,.135f,.224f),V(.242f,.220f,.28f),shell);
        // Stepped lens, rubber focus grip and flared square hood in front of the optical glass.
        m.Limb(V(0,.136f,.32f),V(0,.136f,.433f),.097f,.098f,Charcoal);
        for(int i=0;i<4;i++)
            m.Limb(V(0,.136f,.350f+.014f*i),V(0,.136f,.354f+.014f*i),.103f,.103f,Slate);
        m.FinishType = SidelineFinish.Optic;
        m.Limb(V(0,.136f,.412f),V(0,.136f,.437f),.092f,.090f,C(30,54,64));
        m.Oval(V(0,.136f,.437f),V(.087f,.087f,.014f),C(32,59,68));
        m.FinishType = SidelineFinish.Polymer;
        float z0=.380f,z1=.499f;
        Vector3 Edge(int x,int y,bool front)=>V(x*(front?.142f:.108f),.136f+y*(front?.121f:.106f),front?z1:z0);
        for(int s=-1;s<=1;s+=2)
        {
            m.Panel(Edge(s,-1,false),Edge(s,-1,true),Edge(s,1,true),Edge(s,1,false),Charcoal,true);
            m.Panel(Edge(-1,s,false),Edge(-1,s,true),Edge(1,s,true),Edge(1,s,false),Charcoal,true);
        }
        m.Box(V(.012f,.259f,-.144f),V(.12f,.044f,.068f),Slate);
        m.Limb(V(.01f,.272f,-.142f),V(.12f,.292f,-.19f),.017f,.017f,Charcoal);
        m.Box(V(.165f,.291f,-.2f),V(.13f,.079f,.068f),Slate);
        m.Limb(V(.170f,.288f,-.215f),V(.227f,.259f,-.374f),.033f,.029f,Charcoal);
        m.Oval(V(.230f,.257f,-.374f),V(.037f,.034f,.028f),Boot);
        m.Box(V(.077f,.259f,.139f),V(.043f,.021f,.038f),C(223,72,59));
        m.FinishType = SidelineFinish.Metal;
        m.Box(V(-.132f,.15f,-.039f),V(.064f,.081f,.12f),Charcoal);
        for(int j=0;j<4;j++)
            m.Box(V(-.152f,.115f+j*.019f,-.136f),V(.008f,.006f,.052f),Steel);
        m.Limb(V(.094f,.065f,-.16f),V(.24f,-.015f,-.35f),.012f,.014f,Steel);
        m.FinishType = SidelineFinish.Polymer;
        m.Limb(V(.24f,-.015f,-.35f),V(.266f,-.036f,-.418f),.018f,.018f,Charcoal);
        m.Limb(V(-.123f,.10f,-.05f),V(-.154f,.001f,-.17f),.005f,.005f,Boot);
        m.Limb(V(-.154f,.001f,-.17f),V(-.105f,.029f,-.284f),.005f,.005f,Boot);
    }
}

internal enum SidelineFinish { Cloth, Skin, Polymer, Metal, Optic, Ground }

/// <summary>Original, low-detail sideline geometry combined into one mesh per prop or bench.</summary>
internal sealed class SidelineMesh
{
    readonly List<Vector3> vertices=new List<Vector3>(), normals=new List<Vector3>();
    readonly List<Color32> colors=new List<Color32>();
    readonly List<int> triangles=new List<int>();
    readonly List<Vector4> surfaces = new List<Vector4>();
    public SidelineFinish FinishType { get; set; }
    int Add(Vector3 p,Vector3 n,Color32 c)
    {
        int i=vertices.Count;vertices.Add(p);normals.Add(n);colors.Add(c);
        surfaces.Add(new Vector4(p.x, p.y, p.z, (float)FinishType));
        return i;
    }
    void Quad(int a,int b,int c,int d)
    {
        triangles.Add(a);triangles.Add(b);triangles.Add(c);
        triangles.Add(a);triangles.Add(c);triangles.Add(d);
    }
    public void Panel(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 tint,bool doubleSide=false)
    {
        var n=Vector3.Cross(b-a,c-a).normalized;
        Quad(Add(a,n,tint),Add(b,n,tint),Add(c,n,tint),Add(d,n,tint));
        if(doubleSide) Quad(Add(d,-n,tint),Add(c,-n,tint),Add(b,-n,tint),Add(a,-n,tint));
    }
    public void Box(Vector3 center,Vector3 size,Color32 c)
    {
        var h=size*.5f;
        Vector3 V(int x,int y,int z)=>center+new Vector3(x*h.x,y*h.y,z*h.z);
        Panel(V(-1,-1,1),V(1,-1,1),V(1,1,1),V(-1,1,1),c);
        Panel(V(1,-1,-1),V(-1,-1,-1),V(-1,1,-1),V(1,1,-1),c);
        Panel(V(1,-1,1),V(1,-1,-1),V(1,1,-1),V(1,1,1),c);
        Panel(V(-1,-1,-1),V(-1,-1,1),V(-1,1,1),V(-1,1,-1),c);
        Panel(V(-1,1,1),V(1,1,1),V(1,1,-1),V(-1,1,-1),c);
        Panel(V(-1,-1,-1),V(1,-1,-1),V(1,-1,1),V(-1,-1,1),c);
    }
    public void Limb(Vector3 a,Vector3 b,float ra,float rb,Color32 c)=>Loft(a,b,ra,rb,ra,rb,c);
    public void TrainingShirt(Vector3 waist, Vector3 rib, Vector3 shoulder, Vector3 neck,
        Color32 jersey, bool bib, Color32 bibColor)
    {
        // The bib and its armholes share the torso surface. Separate panels tend to
        // intersect the jersey where the seated player leans forward at the shoulders.
        const int sides = 24;
        var positions = new[] {
            waist, Vector3.Lerp(waist, rib, .10f), Vector3.Lerp(waist, rib, .68f),
            rib, Vector3.Lerp(rib, shoulder, .55f), shoulder, neck
        };
        float garmentAllowance = bib ? .006f : 0f;
        var width = new[] { .159f, .164f, .180f + garmentAllowance, .194f + garmentAllowance,
            .191f + garmentAllowance, .182f, .069f };
        var depth = new[] { .102f, .106f, .112f + garmentAllowance, .126f + garmentAllowance,
            .116f + garmentAllowance, .098f, .063f };
        Vector3 Point(int ring, float angle)
        {
            return positions[ring] + new Vector3(width[ring] * Mathf.Sin(angle), 0, depth[ring] * Mathf.Cos(angle));
        }
        Vector3 Normal(int ring, float angle)
        {
            var around = new Vector3(width[ring] * Mathf.Cos(angle), 0, -depth[ring] * Mathf.Sin(angle));
            var rise = Point(Mathf.Min(ring + 1, positions.Length - 1), angle) - Point(Mathf.Max(ring - 1, 0), angle);
            return Vector3.Cross(around, rise).normalized;
        }
        for (int row = 0; row + 1 < positions.Length; row++)
        {
            for (int column = 0; column < sides; column++)
            {
                int sector = column % (sides / 2);
                int centerDistance = Mathf.Min(sector, sides / 2 - 1 - sector);
                bool covered = row == 1 || row == 2 || (row == 3 && centerDistance <= 4)
                    || (row == 4 && centerDistance > 0 && centerDistance <= 3)
                    || (row == 5 && centerDistance >= 2 && centerDistance <= 3);
                var tint = bib && covered ? bibColor : jersey;
                float a = column * 2 * Mathf.PI / sides;
                float b = (column + 1) * 2 * Mathf.PI / sides;
                Quad(Add(Point(row, a), Normal(row, a), tint), Add(Point(row, b), Normal(row, b), tint),
                    Add(Point(row+1, b), Normal(row+1, b), tint), Add(Point(row+1, a), Normal(row+1, a), tint));
            }
        }
    }
    public void Loft(Vector3 a,Vector3 b,float xa,float xb,float za,float zb,Color32 c)
    {
        var up=(b-a).normalized;
        var x=Vector3.ProjectOnPlane(Vector3.right,up);
        if(x.sqrMagnitude<.03f) x=Vector3.ProjectOnPlane(Vector3.forward,up);
        x.Normalize(); var z=Vector3.Cross(x,up);
        int start=vertices.Count;
        const int sides=12;
        for(int i=0;i<sides;i++)
        {
            float ang=2*Mathf.PI*i/sides;
            float cs=Mathf.Cos(ang),sn=Mathf.Sin(ang);
            var n=(x*cs/xa+z*sn/za).normalized;
            Add(a+x*(cs*xa)+z*(sn*za),n,c); Add(b+x*(cs*xb)+z*(sn*zb),n,c);
        }
        for(int i=0;i<sides;i++)
        {
            int u=start+i*2,v=start+(i+1)%sides*2;
            Quad(u,u+1,v+1,v);
        }
        int low=Add(a,-up,c),high=Add(b,up,c);
        for(int i=0;i<sides;i++)
        {
            int u=start+i*2,v=start+(i+1)%sides*2;
            triangles.Add(low);triangles.Add(u);triangles.Add(v);
            triangles.Add(high);triangles.Add(v+1);triangles.Add(u+1);
        }
    }
    public void Oval(Vector3 p,Vector3 radii,Color32 c)
    {
        bool small=Mathf.Max(radii.x,Mathf.Max(radii.y,radii.z))<.052f;
        int rings=small?5:8, sides=small?8:12;
        int start=vertices.Count;
        for(int j=0;j<=rings;j++)
        {
            float h=-Mathf.PI*.5f+j*Mathf.PI/rings;
            for(int i=0;i<sides;i++)
            {
                float a=i*2*Mathf.PI/sides;
                var v=new Vector3(Mathf.Cos(h)*Mathf.Cos(a),Mathf.Sin(h),Mathf.Cos(h)*Mathf.Sin(a));
                var n=new Vector3(v.x/radii.x,v.y/radii.y,v.z/radii.z).normalized;
                Add(p+Vector3.Scale(v,radii),n,c);
            }
        }
        for(int j=0;j<rings;j++) for(int i=0;i<sides;i++)
        {
            int a=start+j*sides+i,b=start+j*sides+(i+1)%sides;
            Quad(a,a+sides,b+sides,b);
        }
    }
    public int Count => vertices.Count;
    public Mesh Finish(string name, bool upload=true)
    {
        var mesh=new Mesh {name=name};
        mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);
        mesh.SetUVs(0, surfaces);
        mesh.SetTriangles(triangles,0); mesh.RecalculateBounds();
        if (upload) mesh.UploadMeshData(true);
        return mesh;
    }
}
