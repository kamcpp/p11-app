using UnityEngine;

// A vector is a convex combination of corresponding head cages.
// Generated once per player. There are no additional meshes in the match.
[System.Serializable]
public struct FaceBlend
{
    public Vector3Int sources; // Zero preserves A-D in v3.
    public Vector4 skull, eyes, nose, mouth;
    public bool Active=>skull.sqrMagnitude>0;

    public static FaceBlend Uniform(Vector4 weights)
    {
        if(!Valid(weights)) throw new System.ArgumentException("Expected four nonnegative weights summing to one.");
        return new FaceBlend { skull=weights,eyes=weights,nose=weights,mouth=weights };
    }

    static bool Valid(Vector4 w)=>w.x>=0 && w.y>=0 && w.z>=0 && w.w>=0 &&
        Mathf.Abs(w.x+w.y+w.z+w.w-1)<.00001f;
    public bool IsValid=>Valid(skull) && Valid(eyes) && Valid(nose) && Valid(mouth) &&
        (sources==Vector3Int.zero || (sources.x>0 && sources.y>0 && sources.z>0 &&
         sources.x<=PlayerLibrary.Count && sources.y<=PlayerLibrary.Count && sources.z<=PlayerLibrary.Count &&
         skull.w+eyes.w+nose.w+mouth.w==0));

    public string Describe(Vector4 w)
    {
        string result="";
        for(int i=0;i<4;i++) if(w[i]>0)
            result+=(result.Length==0?"":" + ")+(sources.x>0?sources[i].ToString("D2"):((char)('A'+i)).ToString())+" "+Mathf.RoundToInt(100*w[i])+"%";
        return result;
    }
}

public sealed partial class SquadRecipe
{
    static Vector4 Pair(int dominant,int secondary,ref Stream r)
    {
        Vector4 w=default;
        w[dominant]=r.Range(.61f,.93f);
        w[secondary]=1-w[dominant];
        return w;
    }

    void MixLibrary(PlayerStudio player,int number,ref Stream r)
    {
        // A fixed deck for each team. Every shirt owns two exclusive primary
        // heads, even after independent rerolls. No deck is saved per team.
        var shuffle=new Stream(seed,29,0);
        const int size=PlayerLibrary.Count;
        System.Span<int> deck=stackalloc int[size];
        for(int i=0;i<size;i++) deck[i]=i+1;
        for(int i=size-1;i>0;i--)
        {
            int j=shuffle.Pick(i+1);
            int swap=deck[j];
            deck[j]=deck[i];
            deck[i]=swap;
        }
        int slot=number-1, revision=Revision(number);
        int a=slot+Count*(revision%2);
        int b,c;
        if(version==4)
        {
            // Preserve the saved recipe's contributor draws and blend weights.
            b=r.Pick(size-1);
            if(b>=a) b++;
            c=r.Pick(size-2);
            if(c>=Mathf.Min(a,b)) c++;
            if(c>=Mathf.Max(a,b)) c++;
        }
        else
        {
            // Each shirt owns both entries in its pair. Rerolls swap skull
            // and eyes. Borrow one nose from a different pair across the
            // two elevens. A nonzero rotation prevents reciprocal loans.
            const int eleven=Count/2;
            int shift=1+shuffle.Pick(eleven-1);
            int opposite=slot<eleven ? eleven : 0;
            b=(a+Count)%size;
            c=opposite+(slot+shift)%eleven+Count*(1-revision/2%2);
        }
        // Keep the new complexion close to the skin carrying most of its
        // detail. Extreme recolouring exaggerates baked portrait lighting.
        var source=PlayerLibrary.Balance(PlayerLibrary.Get(deck[a]).tone);
        player.identity.tone=Vector3.Lerp(player.identity.tone,source,.83f);
        player.identity.blend=new FaceBlend {
            sources=new Vector3Int(deck[a],deck[b],deck[c]),
            skull=Pair(0,1,ref r),eyes=Pair(1,0,ref r),
            nose=Pair(2,0,ref r),mouth=Pair(r.Next()<.5f?0:2,1,ref r)
        };
    }

    void MixFaces(PlayerStudio player,int number,ref Stream r)
    {
        // Keep strong individual features instead of averaging all four heads.
        // A fresh eleven uses eleven of twelve ordered skull/eye pairs.
        // Shuffle which pair is omitted independently for each set of eleven.
        var order=new Stream(seed,28,(number-1)/11);
        int pair=(Variant(number,4)+order.Pick(12))%12;
        int a=pair%4;
        int b=(a+1+pair/4)%4;
        int c=(a+1)%4;
        if(c==b) c=(c+1)%4;
        int d=6-a-b-c;
        if(r.Next()<.5f) (c,d)=(d,c);
        player.identity.blend=new FaceBlend {
            skull=Pair(a,b,ref r), eyes=Pair(b,c,ref r),
            nose=Pair(c,a,ref r), mouth=Pair(r.Next()<.5f?d:a,b,ref r)
        };
    }
}
