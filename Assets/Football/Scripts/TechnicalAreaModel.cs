using UnityEngine;
using UnityEngine.Rendering;

internal sealed class TechnicalAreaModel
{
    public readonly Mesh shell, upholstery, piping, panes, seals;
    public readonly Mesh cameraBody, cameraGrip, cameraLens, cameraTally;
    static TechnicalAreaModel shared;
    static bool loaded;

    TechnicalAreaModel(Mesh[] parts)
    {
        shell=parts[0];
        upholstery=parts[1];
        piping=parts[2];
        panes=parts[3];
        seals=parts[4];
        cameraBody=parts[5];
        cameraGrip=parts[6];
        cameraLens=parts[7];
        cameraTally=parts[8];
    }

    public static TechnicalAreaModel Shared
    {
        get
        {
            if (loaded) return shared;
            loaded=true;
            var parts=AuthoredScenery.Load("TechnicalArea","Molded bucket seat","Curved upholstered pad",
                "Raised cushion piping","Shelter side glazing","Acrylic edge channels","Cast camera shell",
                "Lens hood and focus ring","Coated optical assembly","Camera tally light");
            if (parts!=null) shared=new TechnicalAreaModel(parts);
            return shared;
        }
    }

    public static Mesh RepeatSeats(Mesh mesh)
    {
        const int seats=9;
        var instances=new CombineInstance[seats];
        for (int i=0; i<seats; i++)
            instances[i]=new CombineInstance {mesh=mesh,transform=Matrix4x4.Translate(Vector3.right*(i-4)*.74f)};
        var combined=new Mesh {name=mesh.name+" row"};
        if (mesh.vertexCount*seats>65535) combined.indexFormat=IndexFormat.UInt32;
        combined.CombineMeshes(instances);
        return combined;
    }
}
