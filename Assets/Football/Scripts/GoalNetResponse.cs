using UnityEngine;

/// <summary>Localized displacement of the receiving net, measured from its actual cloth contact.</summary>
[RequireComponent(typeof(MeshRenderer))]
public sealed class GoalNetResponse : MonoBehaviour
{
    static readonly int Hit = Shader.PropertyToID("_NetHit");
    static readonly int Pulse = Shader.PropertyToID("_NetPulse");
    static readonly int Extent = Shader.PropertyToID("_NetExtent");

    MaterialPropertyBlock state;
    MeshRenderer net;
    public int Side { get; private set; }
    public float Back { get; private set; }
    public float HalfWidth { get; private set; }
    public float Height { get; private set; }

    public void Initialize(int side, float back, float halfWidth, float height)
    {
        Side = side;
        Back = back;
        HalfWidth = halfWidth;
        Height = height;
        state = new MaterialPropertyBlock();
        net = GetComponent<MeshRenderer>();
        var bounds = net.localBounds;
        bounds.Expand(1.4f);
        net.localBounds = bounds;
        state.SetVector(Extent, new Vector4(side, halfWidth, height, back));
        Rest();
    }

    public void Displace(Vector3 worldContact, Vector3 worldNormal, float age, float amplitude)
    {
        var point = transform.InverseTransformPoint(worldContact);
        var normal = transform.InverseTransformDirection(worldNormal);
        state.SetVector(Hit, new Vector4(point.x, point.y, point.z, amplitude));
        state.SetVector(Pulse, new Vector4(normal.x, normal.y, normal.z, age));
        net.SetPropertyBlock(state);
    }

    public void Rest()
    {
        state.SetVector(Pulse, new Vector4(0, 0, 0, -1));
        if (net) net.SetPropertyBlock(state);
    }
}
