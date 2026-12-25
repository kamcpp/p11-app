using System.Collections.Generic;
using UnityEngine;

public sealed class BowlSightline : MonoBehaviour
{
    readonly List<Object> allocated = new List<Object>();
    readonly List<Renderer> cutaway = new List<Renderer>();
    readonly List<Renderer> daylightDetails = new List<Renderer>();
    readonly List<(Material material, Texture original, Texture daylight)> artwork = new();
    bool showingDaylight;
    internal void DaylightArtwork(Material material, Texture texture)
    {
        Own(texture);
        artwork.Add((material,material.mainTexture,texture));
    }
    internal void DaylightDetail(Renderer detail)
    {
        if (detail) daylightDetails.Add(detail);
    }
    readonly List<(Renderer cards, Renderer near, Renderer far, Vector3 front)> seating = new();
    static readonly int Daylight = Shader.PropertyToID("_MatchRealisticDaylight");
    internal void Seating(Renderer cards, Renderer near, Renderer far, Vector3 front)
    {
        cards.forceRenderingOff = true;
        seating.Add((cards,near,far,front));
    }
    float touchline;

    internal void SetWidth(float width) { touchline = -width * .5f; }
    internal void Own(Object resource) { allocated.Add(resource); }
    internal void NearStand(Renderer item) { if (item != null) cutaway.Add(item); }

    void OnEnable() { Camera.onPreCull += BeforeCamera; Camera.onPostRender += AfterCamera; }
    void OnDisable()
    {
        Camera.onPreCull -= BeforeCamera;
        Camera.onPostRender -= AfterCamera;
        SetHidden(false);
    }

    void BeforeCamera(Camera camera)
    {
        var position = transform.InverseTransformPoint(camera.transform.position);
        var direction = transform.InverseTransformDirection(camera.transform.forward);
        SetHidden(position.z < touchline - 1f && direction.z > .22f);
        // Select a whole bay at once. Keep the 3D fans for close or oblique shots.
        bool daylight = Shader.GetGlobalFloat(Daylight) > .5f;
        if (daylight != showingDaylight)
        {
            foreach (var art in artwork) art.material.mainTexture = daylight ? art.daylight : art.original;
            showingDaylight = daylight;
        }
        foreach (var detail in daylightDetails) detail.forceRenderingOff = !daylight;
        foreach (var bay in seating)
        {
            var eye = camera.transform.position - bay.cards.bounds.center;
            bool useCards = daylight && eye.sqrMagnitude > 23f*23f &&
                Vector3.Dot(eye.normalized,transform.TransformDirection(bay.front)) > .59f;
            bay.cards.forceRenderingOff = !useCards;
            bay.near.forceRenderingOff = bay.far.forceRenderingOff = useCards;
        }
    }

    void AfterCamera(Camera camera) { SetHidden(false); }
    void SetHidden(bool hidden)
    {
        foreach (var item in cutaway) if (item) item.forceRenderingOff = hidden;
    }

    void OnDestroy()
    {
        foreach (var item in allocated)
            if (item)
            {
                if (Application.isPlaying) Destroy(item);
                else DestroyImmediate(item);
            }
    }
}
