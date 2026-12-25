using System;
using UnityEngine;

/// <summary>A small highlight bloom and broadcast display transform for the built-in pipeline.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(Camera))]
public sealed class PresentationLens : MonoBehaviour
{
    Material film;
    Camera lensCamera;
    bool depthOfField;
    bool daylightContacts;
    bool requestedDepth;
    internal Action<RenderTexture> DrawHud;
    static readonly int ContactAO = Shader.PropertyToID("_ContactAO");
    static readonly int ContactStrength = Shader.PropertyToID("_ContactStrength");
    static readonly int NearFocus = Shader.PropertyToID("_NearFocus");
    static readonly int FocusDistance = Shader.PropertyToID("_FocusDistance");
    static readonly int Glow = Shader.PropertyToID("_Glow");
    static readonly int BlurAxis = Shader.PropertyToID("_BlurAxis");

    void OnEnable()
    {
        lensCamera = GetComponent<Camera>();
        var shader = Resources.Load<Shader>("PresentationFilm");
        if (shader != null && shader.isSupported)
            film = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        UpdateDepth();
    }

    public void SetDaylightContacts(bool enabled)
    {
        daylightContacts = enabled && SupportsDepth;
        UpdateDepth();
    }

    bool SupportsDepth => film != null && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth);

    void UpdateDepth()
    {
        if (!depthOfField && !daylightContacts) ReleaseDepth();
        else if ((lensCamera.depthTextureMode & DepthTextureMode.Depth) == 0)
        {
            requestedDepth = true;
            lensCamera.depthTextureMode |= DepthTextureMode.Depth;
        }
    }

    public void Focus(float eyeDistance, bool useDepth, bool goalLine)
    {
        depthOfField = useDepth && SupportsDepth;
        UpdateDepth();
        if (depthOfField)
        {
            film.SetFloat(FocusDistance, Mathf.Max(1f, eyeDistance));
            film.SetFloat(NearFocus, goalLine ? 1f : 0f);
        }
    }

    void ReleaseDepth()
    {
        if (requestedDepth && lensCamera != null)
            lensCamera.depthTextureMode &= ~DepthTextureMode.Depth;
        requestedDepth = false;
    }

    void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        if (film == null)
        {
            Graphics.Blit(source, destination);
            DrawHud?.Invoke(destination);
            return;
        }

        // Filtering only the high-energy quarter-resolution image keeps fabric, white
        // lines and netting crisp, while illuminated signs and the lamp banks glow.
        int w = Mathf.Max(1, source.width / 4);
        int h = Mathf.Max(1, source.height / 4);
        var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
            ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
        var a = RenderTexture.GetTemporary(w, h, 0, format, RenderTextureReadWrite.Linear);
        var b = RenderTexture.GetTemporary(w, h, 0, format, RenderTextureReadWrite.Linear);
        a.filterMode = b.filterMode = FilterMode.Bilinear;
        RenderTexture focused = null, contact = null;
        try
        {
            if (depthOfField || daylightContacts)
            {
                var mask = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ?
                    RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
                contact = RenderTexture.GetTemporary(Mathf.Max(1, source.width / 2),
                    Mathf.Max(1, source.height / 2), 0, mask, RenderTextureReadWrite.Linear);
                contact.filterMode = FilterMode.Bilinear;
                Graphics.Blit(source, contact, film, 4);
            }
            if (depthOfField)
            {
                var descriptor = source.descriptor;
                descriptor.depthBufferBits = 0;
                descriptor.msaaSamples = 1;
                focused = RenderTexture.GetTemporary(descriptor);
                Graphics.Blit(source, focused, film, 3);
            }
            var picture = focused != null ? focused : source;
            Graphics.Blit(picture, a, film, 0);
            // The five filter taps share texture samples between neighbours.
            // One texel per step keeps the blur even around isolated highlights.
            film.SetVector(BlurAxis, new Vector4(1f / w, 0, 0, 0));
            Graphics.Blit(a, b, film, 1);
            film.SetVector(BlurAxis, new Vector4(0, 1f / h, 0, 0));
            Graphics.Blit(b, a, film, 1);
            film.SetTexture(ContactAO, contact != null ? (Texture)contact : Texture2D.blackTexture);
            film.SetFloat(ContactStrength, contact != null ? .52f : 0f);
            film.SetTexture(Glow, a);
            Graphics.Blit(picture, destination, film, 2);
        }
        finally
        {
            if (contact != null) RenderTexture.ReleaseTemporary(contact);
            if (focused != null) RenderTexture.ReleaseTemporary(focused);
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(b);
        }
        DrawHud?.Invoke(destination);
    }

    void OnDisable()
    {
        ReleaseDepth();
        depthOfField = false;
        if (film != null) Destroy(film);
    }
}
