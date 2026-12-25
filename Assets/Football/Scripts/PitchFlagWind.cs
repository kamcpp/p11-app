using UnityEngine;

// The cloth uses the same world wind direction at all four corners.
public sealed class PitchFlagWind : MonoBehaviour
{
    const int Columns = 11;
    const int Rows = 4;
    readonly Vector3[] vertices = new Vector3[2*(Columns+1)*(Rows+1)];
    Mesh cloth;
    float phase;

    public void Initialize(Material[] colours, float offset)
    {
        phase = offset;
        cloth = new Mesh { name = "Two-sided ripstop pennant", subMeshCount = 2 };
        cloth.MarkDynamic();
        Deform(0);
        var saffron = new System.Collections.Generic.List<int>();
        var red = new System.Collections.Generic.List<int>();
        var weave=new Vector2[vertices.Length];
        int layerSize = (Columns+1)*(Rows+1);
        for (int side = 0; side < 2; side++)
        {
            for (int row=0; row<=Rows; row++)
            for (int col=0; col<=Columns; col++)
                weave[side*layerSize+row*(Columns+1)+col]=new Vector2(col/(float)Columns,row/(float)Rows);
            for (int row = 0; row < Rows; row++)
                for (int col = 0; col < Columns; col++)
                {
                    int a = side*layerSize + row*(Columns+1)+col, b = a+1, c = a+Columns+1, d = c+1;
                    var tris = col == Columns-2 || row == Rows-1 ? red : saffron;
                    if (side == 0) tris.AddRange(new[] {a,b,c,b,d,c});
                    else tris.AddRange(new[] {a,c,b,b,c,d});
                }
        }
        cloth.SetUVs(0,weave);
        cloth.SetTriangles(saffron,0); cloth.SetTriangles(red,1);
        cloth.RecalculateNormals();
        cloth.bounds = new Bounds(new Vector3(.20f,-.17f,.10f),Vector3.one);
        gameObject.AddComponent<MeshFilter>().sharedMesh = cloth;
        gameObject.AddComponent<MeshRenderer>().sharedMaterials = colours;
    }

    void Update()
    {
        Deform(Time.time*3.1f);
        cloth.RecalculateNormals();
    }
    void Deform(float time)
    {
        int n = 0;
        for (int side = 0; side < 2; side++)
            for (int row = 0; row <= Rows; row++)
                for (int col = 0; col <= Columns; col++)
                {
                    float u = (float)col/Columns, v = (float)row/Rows;
                    float bend = Mathf.Sin(u*8f - time + phase + .4f*v);
                    float gust=.77f+.23f*Mathf.Sin(time*.39f+phase*.81f);
                    float ripple=Mathf.Sin(u*15.9f-time*1.42f+1.25f*v+phase);
                    vertices[n++] = new Vector3((.47f+.018f*bend*gust)*u,-.29f*v-.11f*u*u+.026f*bend*u+.012f*ripple*u*u,
                        u*.15f+bend*u*.095f*gust+.027f*u*u*ripple);
                }
        cloth.vertices = vertices;
    }
}
