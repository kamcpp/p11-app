using UnityEngine;

internal sealed class GroundFixtureModel
{
    public readonly Mesh bank, hanger, lens, sockets, clamps, flagMount;
    static GroundFixtureModel shared;
    static bool loaded;

    GroundFixtureModel(Mesh[] parts)
    {
        bank=parts[0];
        hanger=parts[1];
        lens=parts[2];
        sockets=parts[3];
        clamps=parts[4];
        flagMount=parts[5];
    }

    public static GroundFixtureModel Shared
    {
        get
        {
            if (loaded) return shared;
            loaded=true;
            var parts=AuthoredScenery.Load("GroundFixtures","Floodlight castings","Floodlight mounts",
                "LED optical windows","Goal sockets","Goal cable clamps","Corner mast clamps");
            if (parts!=null) shared=new GroundFixtureModel(parts);
            return shared;
        }
    }
}
