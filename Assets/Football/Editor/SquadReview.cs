using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static FootballerAppearanceReview;
using Object=UnityEngine.Object;

// Offline Unity review. Build only one high-detail character at a time.
public static class SquadReview
{
    static void Check(bool ok,string message)
    {
        if(!ok) throw new InvalidDataException(message);
    }

    static void Verify(SquadRecipe squad,PlayerStudio p)
    {
        var copy=SquadRecipe.Parse(squad.ToJson());
        string Snapshot(SquadRecipe source,int n)
        {
            source.Fill(p,n);
            return JsonUtility.ToJson(p)+JsonUtility.ToJson(p.identity);
        }
        var original=Enumerable.Range(1,22).Select(i=>Snapshot(squad,i)).ToArray();
        Check(original.Distinct().Count()==22,"Duplicate player.");
        for(int n=22;n>0;n--) Check(Snapshot(copy,n)==original[n-1],"Order-dependent recipe.");
        string WithVersion(int version)=>squad.ToJson().Replace("\"version\":"+SquadRecipe.Version,"\"version\":"+version);
        foreach(int version in new[]{1,2,3,4})
        {
            var old=SquadRecipe.Parse(WithVersion(version));
            Check(old.Generation==version,"Expected a legacy recipe.");
            for(int n=1;n<=22;n++)
            {
                old.Fill(p,n);
                Check(p.identity.blend.Active==(version>=3) && (p.identity.blend.sources.x>0)==(version==4)
                    && p.identity.active==(version>=2),"Legacy recipe changed.");
                if(version==4 && old.Seed==11081 && n==1)
                    Check(p.identity.blend.sources==new Vector3Int(32,25,23),"Changed Atlas v4 sources.");
                var kit=(p.heightCm,p.torso,p.shinOffset,p.boots,p.shorts,p.sleeves,p.sockDrop);
                var appearance=(p.identity.style,p.identity.beard,p.hair,p.iris);
                squad.Fill(p,n);
                Check(kit.Equals((p.heightCm,p.torso,p.shinOffset,p.boots,p.shorts,p.sleeves,p.sockDrop)),
                      "Replaced player measurements or kit on "+n);
                if(version>=2) Check(appearance.Equals((p.identity.style,p.identity.beard,p.hair,p.iris)),
                    "Changed existing hair on "+n);
            }
            old.UpgradeAppearance();
            for(int n=1;n<=22;n++) Check(Snapshot(old,n)==original[n-1],"Upgrade changed the seed or slot.");
        }
        copy.Reroll(7);
        for(int n=1;n<=22;n++) Check((Snapshot(copy,n)==original[n-1])==(n!=7),"Reroll escaped its slot.");
        Check(SquadRecipe.Parse(copy.ToJson()).ToJson()==copy.ToJson(),"Revision did not round-trip.");
        var ranges=typeof(PlayerStudio).GetFields().Select(f=>(f,range:Attribute.GetCustomAttribute(f,typeof(RangeAttribute)) as RangeAttribute))
            .Where(item=>item.range!=null).ToArray();
        var coverage=new System.Collections.Generic.HashSet<int>();
        for(int k=0;k<64;k++)
        {
            var sample=new SquadRecipe(unchecked(k*104729-203));
            var primaries=new System.Collections.Generic.HashSet<int>();
            var styles=new System.Collections.Generic.HashSet<SquadIdentity.Style>();
            var shapes=new System.Collections.Generic.HashSet<int>();
            var colours=new System.Collections.Generic.HashSet<Vector3>();
            for(int n=1;n<=22;n++)
            {
                if(n==12) { styles.Clear(); shapes.Clear(); colours.Clear(); }
                sample.Fill(p,n);
                var mix=p.identity.blend;
                var ids=mix.sources;
                Check(ids.x!=ids.y && ids.x!=ids.z && ids.y!=ids.z && primaries.Add(ids.x),
                    "Repeated contributor or primary head.");
                coverage.Add(ids.x);
                Check(mix.skull.x>.5f && mix.eyes.y>.5f && mix.nose.z>.5f,"Lost regional dominance.");
                Check(mix.IsValid && mix.skull!=mix.eyes && mix.eyes!=mix.nose,"Invalid feature weights.");
                Check(p.identity.active && styles.Add(p.identity.style) && shapes.Add(p.identity.shape)
                    && colours.Add(p.identity.tone),"Repeated outline, colour or groom in a fresh eleven.");
                foreach(var field in ranges)
                {
                    float v=Convert.ToSingle(field.f.GetValue(p));
                    Check(v>=field.range.min && v<=field.range.max,field.f.Name);
                }
            }
            for(int n=1;n<=22;n++)
            {
                sample.Reroll(n);
                sample.Fill(p,n);
                Check(primaries.Add(p.identity.blend.sources.x),"Rerolled primary collides.");
            }
            // Mix the revision counters independently to exercise swaps and
            // changes of the third contributor without touching other slots.
            var all=new System.Collections.Generic.HashSet<int>();
            var eleven=new System.Collections.Generic.HashSet<int>();
            for(int n=1;n<=22;n++)
            {
                if(n==12) eleven.Clear();
                for(int r=0;r<(k+n)%5;r++) sample.Reroll(n);
                sample.Fill(p,n);
                var ids=p.identity.blend.sources;
                for(int i=0;i<3;i++)
                {
                    Check(eleven.Add(ids[i]),"Duplicate contributor in rerolled eleven.");
                    all.Add(ids[i]);
                }
            }
            Check(all.Count==PlayerLibrary.Count,"Rerolls lost library coverage.");
        }
        Check(coverage.Count==PlayerLibrary.Count,"Unreachable library member.");
        try { SquadRecipe.Parse(WithVersion(SquadRecipe.Version+1)); }
        catch(ArgumentException) { return; }
        throw new InvalidDataException("Unknown version accepted.");
    }

    static void ReviewBases(SquadRecipe squad,PlayerStudio p,Camera camera,Material clay,string checks)
    {
        // Fix body, pigment, iris, grooming and every secondary control.
        // The only difference between the four portraits is the head cage.
        Vector4[] weights={new(1,0,0,0),new(0,1,0,0),new(0,0,1,0),new(0,0,0,1),
            new(.75f,.25f,0,0),new(.5f,.5f,0,0),new(.25f,.75f,0,0)};
        var faces=new Vector3[weights.Length][];
        for(int i=0;i<weights.Length;i++)
        {
            squad.Fill(p,3);
            p.haircut=PlayerStudio.Cut.Shaved;
            p.stubble=0;
            p.identity.style=SquadIdentity.Style.Shaved;
            p.identity.beard=SquadIdentity.Beard.Clean;
            p.identity.tone=Vector3.one;
            p.identity.blend=FaceBlend.Uniform(i==3?weights[0]:weights[i]);
            p.identity.blend.sources=i==3?new Vector3Int(4,2,3):new Vector3Int(1,2,3);
            var actor=new GameObject("Neutral "+i);
            p.Assemble(actor);
            RelaxStance(actor.transform);
            var skin=actor.GetComponent<SkinnedMeshRenderer>();
            VerifyMesh(new[]{skin},actor.name);
            var uv=new System.Collections.Generic.List<Vector4>();
            skin.sharedMesh.GetUVs(0,uv);
            faces[i]=skin.sharedMesh.vertices.Where((v,k)=>uv[k].w==9 && uv[k].z>100).ToArray();
            Check(faces[i].Length>1000 && faces[i].Length==faces[0].Length,"Inconsistent head topology.");
            var shared=skin.sharedMaterial;
            foreach(int angle in new[]{0,35,90,180})
            {
                PlayerStudioReview.Frame(camera,p.heightCm*.01f,angle,false);
                skin.sharedMaterial=clay;
                Save(camera,412,460,checks,$"Base{i+1:D2}-{angle}");
                skin.sharedMaterial=shared;
                Save(camera,412,460,checks,$"Bare{i+1:D2}-{angle}");
            }
            PlayerStudioReview.Release(actor);
        }

        // A colour-only change cannot pass. All six base pairs must differ
        // in geometry, and the intermediate heads must progress from A to B.
        float Distance(int a,int b)=>Mathf.Sqrt(faces[a].Zip(faces[b],(x,y)=>(x-y).sqrMagnitude).Average());
        for(int a=0;a<4;a++)
        for(int b=a+1;b<4;b++)
        {
            float distance=Distance(a,b);
            Check(distance>.0015f,"Coincident base geometry.");
            Debug.Log($"Head {(char)('A'+a)} to {(char)('A'+b)} RMS {distance*1000:F2} mm");
        }
        Check(Distance(0,4)<Distance(0,5) && Distance(0,5)<Distance(0,6) && Distance(0,6)<Distance(0,1)
            && Distance(1,6)<Distance(1,5) && Distance(1,5)<Distance(1,4),"Discontinuous A to B blend.");
    }

    public static void Generate()
    {
        string output=PlayerStudioReview.Output;
        string checks=Directory.CreateDirectory(Path.Combine(output,"Checks")).FullName;
        int arg=Array.IndexOf(Environment.GetCommandLineArgs(),"-footballSquadSeed");
        var squad=new SquadRecipe(arg>=0?int.Parse(Environment.GetCommandLineArgs()[arg+1]):SquadRecipe.ExampleSeed);
        var p=ScriptableObject.CreateInstance<PlayerStudio>();
        Verify(squad,p);
        File.WriteAllText(Path.Combine(output,"Squad.json"),squad.ToJson());
        string batch=Path.Combine(output,"Squads.jsonl");
        using(var writer=new StreamWriter(batch))
            SquadGeneratorWindow.WriteBatch(writer,squad.Seed,100);
        int row=0;
        foreach(string line in File.ReadLines(batch))
            Check(SquadRecipe.Parse(line).Seed==unchecked(squad.Seed+row++),"Batch seed mismatch.");
        Check(row==100,"Incomplete batch.");
        var camera=PlayerStudioReview.LibraryCamera();
        var clay=new Material(Shader.Find("Standard")){color=new Color(.65f,.59f,.52f)};
        ReviewBases(squad,p,camera,clay,checks);
        if(Environment.GetCommandLineArgs().Contains("-onlyBases"))
        {
            Object.DestroyImmediate(clay);
            Object.DestroyImmediate(p);
            return;
        }
        var roots=new GameObject[22];
        using var report=new StreamWriter(Path.Combine(output,"Roster.csv"));
        report.WriteLine("number,role,heightCm,cut,hair,boots,studioVertices,matchVertices,matchTriangles,matchBuildMs,outline,beard,skinRGB");
        using var blends=new StreamWriter(Path.Combine(output,"Blends.csv"));
        blends.WriteLine("number,skull,eyes,nose,mouthAndJaw");
        Material shared=null;
        for(int n=1;n<=22;n++)
        {
            int studio=0;
            foreach(bool spectator in new[]{false,true})
            {
                squad.Fill(p,n,spectator);
                var actor=new GameObject("Atlas "+n);
                var timer=System.Diagnostics.Stopwatch.StartNew();
                p.Assemble(actor);
                timer.Stop();
                var skin=actor.GetComponent<SkinnedMeshRenderer>();
                VerifyMesh(new[]{skin},actor.name);
                RelaxStance(actor.transform);
                var mesh=skin.sharedMesh;
                var block=new MaterialPropertyBlock();
                skin.GetPropertyBlock(block);
                Check(mesh.name=="Atlas generated "+n,"Incorrect mesh on "+n);
                bool goalie=n==1 || n==12;
                if(!shared) shared=skin.sharedMaterial;
                Check(skin.sharedMaterial==shared,"Material duplicated on "+n);
                if(ShaderUtil.ShaderHasError(shared.shader))
                    throw new InvalidDataException(string.Join(" / ",ShaderUtil.GetShaderMessages(shared.shader).Select(m=>m.message)));
                var ids=p.identity.blend.sources;
                Check(block.GetVector("_SourceIds")==new Vector4(ids.x,ids.y,ids.z,0) &&
                    block.GetTexture("_Portrait0") && block.GetTexture("_Portrait1") && block.GetTexture("_Portrait2")
                    && block.GetVector("_OrbitMix")==p.identity.blend.eyes
                    && block.GetVector("_SkullMix")==p.identity.blend.skull
                    && block.GetVector("_LipMix")==p.identity.blend.mouth
                    && block.GetVector("_NoseMix")==p.identity.blend.nose,"Head surfaces and geometry disagree on "+n);
                var pigment=p.HairPigment;
                Check(block.GetVector("_StudioHair")==new Vector4(pigment.r,pigment.g,pigment.b,(float)p.haircut),
                    "Inconsistent hair pigment on "+n);
                Check(shared.GetTexture("_SquadNumerals"),"No numeral atlas.");
                Check(block.GetVector("_SquadKit").x==n,"Wrong shirt number "+block.GetVector("_SquadKit").x+" on "+n);
                Check((block.GetVector("_SquadKit").y>.5f)==goalie,"Wrong keeper flag on "+n);
                if(goalie)
                {
                    var uv=new System.Collections.Generic.List<Vector4>();
                    mesh.GetUVs(0,uv);
                    Check(uv.Any(v=>v.w==22),"No keeper gloves.");
                }
                if(spectator)
                {
                    Check(mesh.vertexCount<studio,"No detail reduction.");
                    report.WriteLine(FormattableString.Invariant($"{n},{SquadRecipe.Role(n)},{p.heightCm},{p.HairStyle},{ColorUtility.ToHtmlStringRGB(p.HairPigment)},{ColorUtility.ToHtmlStringRGB(p.boots)},{studio},{mesh.vertexCount},{mesh.triangles.Length/3},{timer.Elapsed.TotalMilliseconds:F2},{p.identity.shape},{p.identity.beard},{ColorUtility.ToHtmlStringRGB(new Color(.705f*p.identity.tone.x,.493f*p.identity.tone.y,.385f*p.identity.tone.z))}"));
                    roots[n-1]=actor;
                    actor.SetActive(false);
                    continue;
                }
                var blend=p.identity.blend;
                blends.WriteLine($"{n},{blend.Describe(blend.skull)},{blend.Describe(blend.eyes)},{blend.Describe(blend.nose)},{blend.Describe(blend.mouth)}");
                studio=mesh.vertexCount;
                foreach(int angle in new[]{0,35,90,180})
                {
                    PlayerStudioReview.Frame(camera,p.heightCm*.01f,angle,true);
                    Save(camera,360,720,checks,$"Body{n:D2}-{angle}");
                    PlayerStudioReview.Frame(camera,p.heightCm*.01f,angle,false);
                    Save(camera,824,920,checks,$"Head{n:D2}-{angle}");
                    if(angle==0 || angle==90)
                    {
                        skin.sharedMaterial=clay;
                        Save(camera,412,460,checks,$"Clay{n:D2}-{angle}");
                        skin.sharedMaterial=shared;
                    }
                }
                PlayerStudioReview.Release(actor);
            }
        }
        // Remove all colour, groom and body cues. Only regional weights change.
        for(int n=1;n<=22;n++)
        {
            squad.Fill(p,n);
            var blend=p.identity.blend;
            squad.Fill(p,3);
            p.identity.blend=blend;
            p.identity.style=SquadIdentity.Style.Shaved;
            p.identity.beard=SquadIdentity.Beard.Clean;
            p.haircut=PlayerStudio.Cut.Shaved;
            p.stubble=0;
            p.identity.tone=Vector3.one;
            var actor=new GameObject("Isolated blend "+n);
            p.Assemble(actor);
            RelaxStance(actor.transform);
            PlayerStudioReview.Frame(camera,p.heightCm*.01f,0,false);
            Save(camera,412,460,checks,$"Blend{n:D2}");
            PlayerStudioReview.Release(actor);
        }
        camera.orthographic=true;
        camera.orthographicSize=2.28f;
        camera.transform.SetPositionAndRotation(new Vector3(0,2.1f,6),Quaternion.Euler(0,180,0));
        for(int i=0;i<22;i++)
        {
            roots[i].transform.position=new Vector3((5-i%11)*.94f,i<11?2.16f:0,0);
            roots[i].SetActive(true);
        }
        Save(camera,3300,1408,output,"Lineup");
        foreach(var actor in roots) PlayerStudioReview.Release(actor);
        Object.DestroyImmediate(clay);
        Object.DestroyImmediate(p);
        Debug.Log("Verified 22 squad members in both detail levels and 1408 parameter sets.");
    }
}
