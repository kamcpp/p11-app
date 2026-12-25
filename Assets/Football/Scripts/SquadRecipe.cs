using System;
using UnityEngine;

// A squad stores only its generator version, seed and per-slot rerolls.
// Generation order, Unity's global random state and who starts don't matter.
[Serializable]
public sealed partial class SquadRecipe
{
    public const int Count=22, Version=5, ExampleSeed=11081;
    public const int MaxRevision=(1<<19)-1;
    public const string PreviewKey="FootballPrompt.GeneratedAtlas.v1";
    [SerializeField] int version=Version;
    [SerializeField] int seed;
    [SerializeField] int[] revisions=new int[Count];
    public int Seed=>seed;
    public int Generation=>version;
    public void UpgradeAppearance() => version=Version;
    public SquadRecipe(int seed) { this.seed=seed; }

    public enum Position { Keeper, Defence, Midfield, Attack }
    public static Position Role(int number)
    {
        Check(number);
        switch(number)
        {
            case 1: case 12: return Position.Keeper;
            case 2: case 3: case 4: case 5: case 13: case 14: case 15: case 16: return Position.Defence;
            case 6: case 8: case 10: case 17: case 18: case 19: return Position.Midfield;
            default: return Position.Attack;
        }
    }
    static void Check(int number)
    {
        if(number<1 || number>Count) throw new ArgumentOutOfRangeException(nameof(number));
    }
    public int Revision(int number) { Check(number); return revisions[number-1]; }
    public void Reroll(int number)
    {
        Check(number);
        if(revisions[number-1]>=MaxRevision) throw new InvalidOperationException("Revision limit reached.");
        revisions[number-1]++;
    }
    public string ToJson()=>JsonUtility.ToJson(this);
    public static SquadRecipe Parse(string json)
    {
        var result=JsonUtility.FromJson<SquadRecipe>(json);
        if(result==null || (result.version<1 || result.version>Version) || result.revisions==null ||
           result.revisions.Length!=Count || Array.Exists(result.revisions,r=>r<0 || r>MaxRevision))
            throw new ArgumentException("Expected a supported squad version with 22 revision counters.");
        return result;
    }

    // Fixed integer mixing, with a separate stream per player. Keep these
    // constants and draw order stable when adding a new recipe version.
    struct Stream
    {
        ulong state;
        static ulong Mix(ulong x)
        {
            unchecked
            {
                x=(x^(x>>30))*0xbf58476d1ce4e5b9UL;
                x=(x^(x>>27))*0x94d049bb133111ebUL;
                return x^(x>>31);
            }
        }
        public Stream(int seed,int number,int revision)
        {
            // Reserve a disjoint range of 256 draws per slot and revision.
            // 32 seed bits + 5 slot bits + 19 revision bits + 8 draw bits.
            state=unchecked(((ulong)(uint)seed<<32) | ((ulong)(uint)number<<27) |
                            ((ulong)(uint)revision<<8));
        }
        public float Next()
        {
            ulong value=Mix(unchecked((state++)*0x9e3779b97f4a7c15UL));
            return (value>>40)*(1f/16777216f);
        }
        public float Range(float a,float b)=>a+(b-a)*Next();
        public int Pick(int count)=>(int)(Next()*count);
    }
    static readonly Color32[] hair={
        new Color32(25,19,17,255),new Color32(42,30,24,255),new Color32(76,49,32,255),
        new Color32(121,71,45,255),new Color32(165,126,78,255),new Color32(52,36,29,255)};
    static readonly Color32[] boots={
        new Color32(23,26,30,255),new Color32(225,229,222,255),new Color32(214,63,32,255),
        new Color32(42,81,138,255),new Color32(31,35,40,255),new Color32(241,234,216,255)};

    // Pass a transient PlayerStudio, never the saved reference. Reusing the
    // same buffer for a whole roster avoids creating 22 persistent assets.
    public void Fill(PlayerStudio p,int number,bool spectator=false)
    {
        #if UNITY_EDITOR
        if(UnityEditor.EditorUtility.IsPersistent(p)) throw new ArgumentException("Use a temporary player for squad generation.");
        #endif
        var role=Role(number);
        var r=new Stream(seed,number,Revision(number));
        p.serrano=true;
        p.useInMatches=false;
        p.generatedNumber=number;
        p.awayKit=false;
        p.spectator=spectator;
        int min=role==Position.Keeper?184:role==Position.Defence?175:role==Position.Midfield?167:169;
        int max=role==Position.Keeper?199:role==Position.Defence?195:role==Position.Midfield?189:194;
        p.heightCm=min+r.Pick(max-min+1);
        // Keep muscle groups and garment fit coherent, with room for
        // variation within a build. Roles influence height, never ability.
        float build=r.Range(-1,1);
        p.torso=r.Range(.962f,1.04f);
        p.shinOffset=r.Range(.009f,.041f);
        p.shoulders=.184f+.010f*build+r.Range(-.004f,.004f);
        p.chest=1+.046f*build+r.Range(-.02f,.02f);
        p.waist=1+.030f*build+r.Range(-.026f,.026f);
        p.arms=1+.067f*build+r.Range(-.018f,.018f);
        p.thighs=1+.05f*build+r.Range(-.021f,.021f);
        p.calves=1+.04f*build+r.Range(-.022f,.022f);
        p.faceWidth=r.Range(-.92f,.92f);
        p.jawWidth=r.Range(-.85f,.85f);
        p.chinDepth=r.Range(-.86f,.86f);
        p.chinLength=r.Range(-.82f,.82f);
        p.cheekbones=r.Range(-.86f,.86f);
        p.brow=r.Range(-.87f,.87f);
        p.eyeSpacing=r.Range(-.68f,.68f);
        p.eyeSize=r.Range(-.72f,.72f);
        p.restingLids=r.Range(.01f,.19f);
        p.noseWidth=r.Range(-.76f,.83f);
        p.noseDepth=r.Range(-.83f,.83f);
        p.mouthWidth=r.Range(-.75f,.75f);
        p.lipVolume=r.Range(-.72f,.86f);
        p.ears=r.Range(-.82f,.82f);
        p.complexion=r.Range(.70f,1.34f);
        p.warmth=r.Range(-.85f,.85f);
        p.perspiration=r.Range(.13f,.64f);
        p.stubble=r.Next()<.32f?0:r.Range(.12f,1);
        float cut=r.Next();
        p.haircut=cut<.38f ? PlayerStudio.Cut.Coils : cut<.80f ? PlayerStudio.Cut.Crop : PlayerStudio.Cut.Shaved;
        p.curlVolume=r.Range(.06f,.98f);
        p.hair=hair[r.Pick(hair.Length)];
        p.iris=Color.Lerp(new Color(.12f,.064f,.038f),new Color(.31f,.41f,.43f),r.Next());
        p.sleeves=r.Range(.145f,.192f);
        p.hem=r.Range(.039f,.069f);
        p.shorts=r.Range(.276f,.332f);
        p.sockDrop=r.Range(.041f,.073f);
        p.boots=boots[r.Pick(boots.Length)];
        p.accent=boots[r.Pick(boots.Length)];
        p.identity=default;
        if(version>=2) FillIdentity(p,number,ref r);
        if(version==3) MixFaces(p,number,ref r);
        if(version>=4) MixLibrary(p,number,ref r);
    }

    internal static SquadRecipe MatchSelection(string[] args)
    {
        int index=Array.IndexOf(args,"-footballSquadSeed");
        if(index>=0)
        {
            if(index+1>=args.Length || !int.TryParse(args[index+1],out var value))
                throw new ArgumentException("Expected a signed integer after -footballSquadSeed.");
            return new SquadRecipe(value);
        }
        #if UNITY_EDITOR
        string json=UnityEditor.SessionState.GetString(PreviewKey,"");
        if(json.Length>0) return Parse(json);
        #endif
        return null;
    }
}
