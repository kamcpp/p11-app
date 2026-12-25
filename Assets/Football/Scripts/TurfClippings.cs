using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A few loose cuttings lifted when a shot brushes the turf.</summary>
internal sealed class TurfClippings : MonoBehaviour
{
    const int Count = 8;
    const float Life = .27f;
    readonly Vector3[] vertices = new Vector3[Count * 4];
    readonly Vector3[] normals = new Vector3[Count * 4];
    readonly Blade[] blades = new Blade[Count];
    Mesh mesh;
    Material material;
    MeshRenderer picture;

    struct Blade
    {
        public float offset, width, length, carry, rise, spread, tumble;
    }

    public void Initialize(Transform ground)
    {
        mesh = new Mesh { name = "Airborne grass cuttings" };
        mesh.MarkDynamic();
        var indices = new int[Count * 6];
        var random = new System.Random(6931);
        float Value(float lo, float hi) => Mathf.Lerp(lo,hi,(float)random.NextDouble());
        for (int i = 0; i < Count; i++)
        {
            blades[i] = new Blade {
                offset = Value(0f,.033f), width = Value(.003f,.007f), length = Value(.019f,.041f),
                carry = Value(.65f,1.95f), rise = Value(.64f,1.35f), spread = Value(-.79f,.79f),
                tumble = Value(-16f,19f)
            };
            int v = i * 4, t = i * 6;
            indices[t] = v; indices[t + 1] = v + 1; indices[t + 2] = v + 2;
            indices[t + 3] = v; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
        }
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.SetTriangles(indices,0,false);
        material = MatchPitch.Finish("Loose ryegrass",new Color32(104,132,74,255),.11f,0);
        picture = MatchPitch.ApplyMesh(ground,"Grass cuttings from shots",mesh,material,false);
        picture.enabled = false;
    }

    public void Show(MatchFeed.Frame frame, Vector3 eye)
    {
        // Use the reported impact age so seeks, slow motion and live playback
        // present the same burst, with no independent particle clock.
        MatchFeed.PlayerPose shot = default;
        float age = Life;
        foreach (var player in frame.players)
        {
            if (player.contactKind != MatchFeed.ContactKind.Shot || player.contactPoint.y > .176f ||
                player.contactAge >= age || (player.contactPoint - eye).sqrMagnitude > 24f * 24f) continue;
            shot = player;
            age = player.contactAge;
        }
        bool visible = age < Life;
        picture.enabled = visible;
        if (!visible) return;

        Vector3 eyeLocal = transform.InverseTransformPoint(eye);
        Vector3 aim = Vector3.ProjectOnPlane(transform.InverseTransformDirection(shot.facing),Vector3.up).normalized;
        Vector3 across = Vector3.Cross(Vector3.up,aim);
        Vector3 origin = transform.InverseTransformPoint(shot.contactPoint) - .11f * aim;
        origin.y = .011f;
        for (int i = 0; i < Count; i++)
        {
            var blade = blades[i];
            float time = age - blade.offset;
            float height = (blade.rise - 4.905f * time) * time;
            float live = time > 0f ? Mathf.SmoothStep(0f,1f,height * 95f) : 0f;
            var center = origin + (aim * blade.carry + across * blade.spread) * Mathf.Max(0f,time);
            center.y += Mathf.Max(0f,height);
            float twist = i * 2.39f + time * blade.tumble;
            var edge = (across * Mathf.Cos(twist) + aim * Mathf.Sin(twist));
            var tip = (Vector3.up * Mathf.Cos(twist * .6f) + Vector3.Cross(Vector3.up,edge) * Mathf.Sin(twist * .6f));
            var normal = Vector3.Cross(edge,tip);
            if (Vector3.Dot(normal,eyeLocal - center) < 0f) { edge = -edge; normal = -normal; }
            var band = edge * blade.width * live;
            tip *= blade.length * live;
            int v = i * 4;
            vertices[v] = center - band * .45f;
            vertices[v + 1] = center + band;
            vertices[v + 2] = center + tip;
            vertices[v + 3] = center + tip * .53f - band * .56f;
            normals[v] = normals[v + 1] = normals[v + 2] = normals[v + 3] = normal;
        }
        const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds;
        mesh.SetVertices(vertices,0,vertices.Length,flags);
        mesh.SetNormals(normals,0,normals.Length,flags);
        mesh.bounds = new Bounds(origin,Vector3.one * 1.5f);
    }

    void OnDestroy()
    {
        if (mesh) Destroy(mesh);
        if (material) Destroy(material);
    }
}
