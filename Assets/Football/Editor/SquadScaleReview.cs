using System;
using System.IO;
using UnityEngine;

// CPU-only appearance test. The loop uses the same Fill as the network
// clients, reusing a single transient recipe target. No meshes are saved.
public static class SquadScaleReview
{
    static int Read(string flag,int fallback)
    {
        var args=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(args,flag);
        return i<0?fallback:int.Parse(args[i+1]);
    }

    public static void Generate()
    {
        int start=Read("-firstTeam",1), count=Read("-teamCount",10000);
        if(start<1 || count<1 || (long)start+count-1>int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(count));
        var target=ScriptableObject.CreateInstance<PlayerStudio>();
        try
        {
            var output=PlayerStudioReview.Output;
            var sources=new long[PlayerLibrary.Count];
            var styles=new long[Enum.GetValues(typeof(SquadIdentity.Style)).Length];
            var clocks=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<count;i++)
            {
                var team=new SquadRecipe(start+i);
                ulong mask=0, eleven=0, squad=0;
                int cuts=0;
                for(int n=1;n<=SquadRecipe.Count;n++)
                {
                    team.Fill(target,n,true);
                    var mix=target.identity.blend;
                    var ids=mix.sources;
                    ulong bit=1UL<<(ids.x-1);
                    int style=(int)target.identity.style;
                    if(n==12) { cuts=0; eleven=0; }
                    ulong contributors=bit | (1UL<<(ids.y-1)) | (1UL<<(ids.z-1));
                    if(!mix.IsValid || ids.x<=0 || ids.x==ids.y || ids.x==ids.z || ids.y==ids.z ||
                        (mask&bit)!=0 || (eleven&contributors)!=0 || (cuts&(1<<style))!=0 ||
                        target.heightCm<167 || target.heightCm>199 ||
                        mix.skull.x<=.5f || mix.eyes.y<=.5f || mix.nose.z<=.5f)
                        throw new InvalidDataException($"Invalid team {team.Seed}, shirt {n}");
                    sources[ids.x-1]++;
                    styles[style]++;
                    mask|=bit;
                    eleven|=contributors;
                    squad|=contributors;
                    cuts|=1<<style;
                }
                if(squad!=(1UL<<PlayerLibrary.Count)-1)
                    throw new InvalidDataException($"Incomplete source coverage on team {team.Seed}");
                if((i+1)%100000==0) Debug.Log($"Checked {i+1} team recipes.");
            }
            clocks.Stop();
            using var log=new StreamWriter(Path.Combine(output,"Scale.txt"));
            log.WriteLine($"Unity SquadRecipe.Fill ran for {count} teams from {start} through {start+count-1}.");
            log.WriteLine($"{(long)count*SquadRecipe.Count} parameter sets checked in {clocks.ElapsedMilliseconds} ms.");
            log.WriteLine("Every squad had 22 distinct primary IDs. Every player had three distinct sources, valid weights and an in-range height. Each eleven used every cut once.");
            log.WriteLine("Each eleven used 33 distinct contributors. Each squad used all 44, each at most twice.");
            log.WriteLine("Parameter generation only. Excludes HTTP, mesh building, GPU rendering and visual likeness.");
            for(int i=0;i<sources.Length;i++)
                log.WriteLine($"{i+1:D2}  {PlayerLibrary.Name(i+1)}  {sources[i]}");
            for(int i=0;i<styles.Length;i++)
                log.WriteLine($"{(SquadIdentity.Style)i}  {styles[i]}");
            Debug.Log($"Verified {count} squad recipes.");
        }
        finally { UnityEngine.Object.DestroyImmediate(target); }
    }
}
