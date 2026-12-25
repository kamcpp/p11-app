using UnityEngine;

// One stride of Number 8's 60 Hz CMU 127_08 take, in the match rig's bone order.
internal sealed class AtlasSprintCycle
{
    const int First=31, Last=69, Overlap=7;
    const float Rate=60f;
    const int Period=Last-First;
    static AtlasSprintCycle cached;
    readonly AnimationClip source;
    readonly BonePose[][] samples, carrySamples;
    readonly bool[] leftContactChain, rightContactChain;
    readonly Vector3[] leftBoot=new Vector3[Period], rightBoot=new Vector3[Period];
    internal readonly float strideLength;
    internal static int SampleCount=>Period;

    internal struct BonePose
    {
        Vector3 position,scale;
        Quaternion rotation;
        internal BonePose(Transform bone)
        {
            position=bone.localPosition;rotation=bone.localRotation;scale=bone.localScale;
        }
        internal void Set(Transform bone){
            bone.SetLocalPositionAndRotation(position,rotation);
            bone.localScale=scale;
        }
        internal static BonePose Blend(BonePose a,BonePose b,float weight) => new BonePose{
            position=Vector3.Lerp(a.position,b.position,weight),
            rotation=Quaternion.Slerp(a.rotation,b.rotation,weight),
            scale=Vector3.Lerp(a.scale,b.scale,weight)
        };
        internal void Offset(Vector3 delta){position+=delta;}
    }

    internal static AtlasSprintCycle For(AtlasMatchPlayer player,Transform[] bones)
    {
        if(cached==null || cached.source!=player.mocapSprint)
            cached=new AtlasSprintCycle(player,bones);
        return cached;
    }

    AtlasSprintCycle(AtlasMatchPlayer player,Transform[] bones)
    {
        source=player.mocapSprint;
        // A planted touch needs the match pose from the root through the striking boot.
        // The opposite leg, chest and arms can continue the captured stride.
        leftContactChain=System.Array.ConvertAll(bones,bone=>player.joints[14].IsChildOf(bone));
        rightContactChain=System.Array.ConvertAll(bones,bone=>player.joints[17].IsChildOf(bone));
        var rest=new BonePose[bones.Length];
        for(int j=0;j<bones.Length;j++)rest[j]=new BonePose(bones[j]);
        var root=player.transform.Find("Root");
        int rootIndex=System.Array.IndexOf(bones,root);
        samples=new BonePose[Period+1][];
#if !UNITY_EDITOR
        // A standalone player needs an Animator to sample the authored clip.
        // The match drives this rig directly once the stride has been cached.
        Animator sampler=null;
        if(!source.legacy && !player.TryGetComponent<Animator>(out _))
            sampler=player.gameObject.AddComponent<Animator>();
#endif
        try{
            source.SampleAnimation(player.gameObject,First/Rate);
            Vector3 start=root.localPosition;
            source.SampleAnimation(player.gameObject,Last/Rate);
            Vector3 travel=root.localPosition-start;
            strideLength=new Vector2(travel.x,travel.z).magnitude;
            for(int frame=0;frame<=Period;frame++){
                float t=frame/(float)Period;
                Vector3 baseline=start+t*travel;
                baseline.y=0;
                source.SampleAnimation(player.gameObject,(First+frame)/Rate);
                var pose=new BonePose[bones.Length];
                for(int j=0;j<bones.Length;j++)pose[j]=new BonePose(bones[j]);
                pose[rootIndex].Offset(-baseline);
                if(frame>Period-Overlap){
                    // Continue into the preceding matching footfall at the seam.
                    // Both samples keep moving forward while their poses crossfade.
                    source.SampleAnimation(player.gameObject,(First+frame-Period)/Rate);
                    float blend=Mathf.SmoothStep(0,1,(frame-Period+Overlap)/(float)Overlap);
                    for(int j=0;j<bones.Length;j++){
                        var earlier=new BonePose(bones[j]);
                        if(j==rootIndex)earlier.Offset(travel-baseline);
                        pose[j]=BonePose.Blend(pose[j],earlier,blend);
                    }
                }
                samples[frame]=pose;
            }
            // Filter across the loop boundary as well as the interior. Sample
            // the boots from the filtered skeleton used for ball carrying.
            carrySamples=new BonePose[Period+1][];
            Transform head=player.joints[3];
            float headDepth=0, headPitch=0;
            for(int i=0;i<Period;i++){
                var pose=new BonePose[bones.Length];
                for(int j=0;j<bones.Length;j++){
                    var near=BonePose.Blend(samples[(i+Period-1)%Period][j],samples[(i+1)%Period][j],.5f);
                    var far=BonePose.Blend(samples[(i+Period-2)%Period][j],samples[(i+2)%Period][j],.5f);
                    pose[j]=BonePose.Blend(BonePose.Blend(samples[i][j],near,8f/14f),far,2f/16f);
                    pose[j].Set(bones[j]);
                }
                carrySamples[i]=pose;
                headDepth+=player.transform.InverseTransformPoint(head.position).z;
                Vector3 up=player.transform.InverseTransformDirection(head.up);
                headPitch+=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
                leftBoot[i]=player.transform.InverseTransformPoint(player.joints[14].position);
                rightBoot[i]=player.transform.InverseTransformPoint(player.joints[17].position);
            }
            BalanceHead(player,bones,carrySamples,Period,headDepth/Period,headPitch/Period,.85f,.65f);
            carrySamples[Period]=carrySamples[0];

            // Free sprint keeps the captured stride and a little head motion.
            // Balance its upper body only after the carry poses have been cached.
            headDepth=headPitch=0;
            for(int i=0;i<Period;i++){
                for(int j=0;j<bones.Length;j++)samples[i][j].Set(bones[j]);
                headDepth+=player.transform.InverseTransformPoint(head.position).z;
                Vector3 up=player.transform.InverseTransformDirection(head.up);
                headPitch+=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
            }
            BalanceHead(player,bones,samples,Period+1,headDepth/Period,headPitch/Period,.72f,.52f);
        }finally{
#if !UNITY_EDITOR
            if(sampler){
                sampler.enabled=false;
                Object.Destroy(sampler);
            }
#endif
            for(int j=0;j<bones.Length;j++)rest[j].Set(bones[j]);
        }
    }

    static void BalanceHead(AtlasMatchPlayer player,Transform[] bones,BonePose[][] cycle,int frameCount,
        float meanDepth,float meanPitch,float depthDamping,float pitchDamping)
    {
        Transform rig=player.transform, waist=player.joints[1], chest=player.joints[2], head=player.joints[3];
        int waistIndex=System.Array.IndexOf(bones,waist), chestIndex=System.Array.IndexOf(bones,chest);
        int headIndex=System.Array.IndexOf(bones,head);
        for(int i=0;i<frameCount;i++){
            var pose=cycle[i];
            for(int j=0;j<bones.Length;j++)pose[j].Set(bones[j]);
            Quaternion gaze=head.rotation;
            Vector3 up=rig.InverseTransformDirection(head.up);
            float pitch=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;
            float depth=rig.InverseTransformPoint(head.position).z;
            float target=Mathf.Lerp(depth,meanDepth,depthDamping);
            // Share the counter-rotation through the spine while keeping the neck at its rig length.
            BalanceSpine(waist,head,rig,target,.36f);
            BalanceSpine(chest,head,rig,target,1);
            head.rotation=Quaternion.AngleAxis(pitchDamping*Mathf.DeltaAngle(pitch,meanPitch),rig.right)*gaze;
            pose[waistIndex]=new BonePose(waist);
            pose[chestIndex]=new BonePose(chest);
            pose[headIndex]=new BonePose(head);
        }
    }

    static void BalanceSpine(Transform joint,Transform head,Transform rig,float targetDepth,float weight)
    {
        Vector3 pivot=rig.InverseTransformPoint(joint.position);
        Vector3 lever=rig.InverseTransformPoint(head.position)-pivot;
        float radius=Mathf.Sqrt(lever.y*lever.y+lever.z*lever.z);
        if(radius<.001f)return;
        float desired=Mathf.Asin(Mathf.Clamp((targetDepth-pivot.z)/radius,-1,1));
        float angle=(desired-Mathf.Atan2(lever.z,lever.y))*Mathf.Rad2Deg;
        joint.rotation=Quaternion.AngleAxis(Mathf.Clamp(angle,-14,14)*weight,rig.right)*joint.rotation;
    }

    // Let a retarget bake read the actual skeleton without leaving it posed.
    internal void WithSampledPose(Transform[] bones,bool carrying,int frame,System.Action readPose)
    {
        if(frame<0 || frame>=SampleCount)throw new System.ArgumentOutOfRangeException(nameof(frame));
        var pose=(carrying?carrySamples:samples)[frame];
        if(bones.Length!=pose.Length)throw new System.ArgumentException("Use the bones passed to For.",nameof(bones));
        var original=new BonePose[bones.Length];
        for(int j=0;j<bones.Length;j++)original[j]=new BonePose(bones[j]);
        try{
            for(int j=0;j<bones.Length;j++)pose[j].Set(bones[j]);
            readPose();
        }finally{
            for(int j=0;j<bones.Length;j++)original[j].Set(bones[j]);
        }
    }

    internal float MatchFeet(Vector3 left,Vector3 right)
    {
        float best=float.PositiveInfinity;int nearest=0;
        for(int i=0;i<Period;i++){
            float error=(left-leftBoot[i]).sqrMagnitude+(right-rightBoot[i]).sqrMagnitude;
            if(error<best){best=error;nearest=i;}
        }
        return nearest/(float)Period;
    }

    // Frames 37 and 56 of take 127_08 have the boot moving forward and
    // descending into the touch, before its stance phase.
    internal static float TouchPhase(int leg) => ((leg==12?37:56)-First)/(float)Period;

    internal static float PhaseError(float actual,float desired) =>
        Mathf.Repeat(desired-actual+.5f,1)-.5f;

    internal static int SwingLeg(float phase) =>
        Mathf.Abs(PhaseError(phase,TouchPhase(12)))<Mathf.Abs(PhaseError(phase,TouchPhase(15)))?12:15;

    internal Vector3 BootAt(int leg,float phase)
    {
        var boots=leg==12?leftBoot:rightBoot;
        float sample=Mathf.Repeat(phase,1)*Period;
        int i=Mathf.Min(Period-1,Mathf.FloorToInt(sample));
        return Vector3.Lerp(boots[i],boots[(i+1)%Period],sample-i);
    }

    internal void Apply(float phase,float weight,Transform[] bones,BonePose[] underlying,int guided,float reach,bool carrying)
    {
        var cycle=carrying?carrySamples:samples;
        var contactChain=guided==12?leftContactChain:guided==15?rightContactChain:null;
        float sample=Mathf.Repeat(phase,1)*Period;
        int first=Mathf.Min(Period-1,Mathf.FloorToInt(sample));
        for(int j=0;j<bones.Length;j++){
            underlying[j]=new BonePose(bones[j]);
            var captured=BonePose.Blend(cycle[first][j],cycle[first+1][j],sample-first);
            float boneWeight=contactChain!=null && contactChain[j]?weight*(1-reach):weight;
            BonePose.Blend(underlying[j],captured,boneWeight).Set(bones[j]);
        }
    }
}
