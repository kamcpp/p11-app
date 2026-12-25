using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The sunlit ground and its four stand-mounted floodlight banks.</summary>
public sealed class StadiumLighting : MonoBehaviour
{
    static readonly int NightId = Shader.PropertyToID("_MatchNight");
    static readonly int BlueHourId = Shader.PropertyToID("_MatchBlueHour");
    static readonly int DaylightId = Shader.PropertyToID("_MatchRealisticDaylight");
    static readonly Vector3 SunDirection = new Vector3(.79f,-.76f,-.49f).normalized;
    static readonly Vector3 StandFillDirection = new Vector3(-.14f,-.38f,.91f).normalized;
    Light sunlight, bounce;
    readonly Light[] floodlights = new Light[4];
    ReflectionProbe probe;
    Material sky, previousSky;
    Vector3 previousCascadeSplit;
    bool originalNight;
    MatchLook look;
    public bool Night => look == MatchLook.BlueHour || (look == MatchLook.Original && originalNight);

    public void Initialize()
    {
        previousCascadeSplit = QualitySettings.shadowCascade4Split;
        QualitySettings.antiAliasing = 4;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = 135f;
        QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
        QualitySettings.shadowProjection = ShadowProjection.StableFit;
        QualitySettings.shadowCascades = 4;
        QualitySettings.pixelLightCount = Mathf.Max(5,QualitySettings.pixelLightCount);
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

        foreach (var existing in Object.FindObjectsByType<Light>())
            if (existing.type == LightType.Directional && existing.enabled) existing.enabled = false;
        sunlight = Make("West end · sunlight", LightType.Directional, Vector3.zero, SunDirection);
        sunlight.shadows = LightShadows.Soft;
        sunlight.shadowStrength = .76f;
        sunlight.shadowBias = .035f;
        sunlight.shadowNormalBias = .105f;
        sunlight.shadowNearPlane = .20f;
        // Shallow fill from the open side of the stand lights vertical forms
        // without washing out the pitch or flattening the roof shadow.
        bounce = Make("Near gantry · reflected skylight", LightType.Directional,Vector3.zero,StandFillDirection);
        bounce.shadows = LightShadows.None;

        for (int i=0; i<floodlights.Length; i++)
        {
            int x = i%2 == 0 ? -1 : 1, z = i<2 ? -1 : 1;
            Vector3 at = new Vector3(x*32f,22.7f,z*39f);
            Vector3 aim = new Vector3(x*10f,0,-z*9f);
            var lamp = Make("Gantry lighting bank " + (i+1),LightType.Spot,at,aim-at);
            lamp.spotAngle = 118f;
            lamp.innerSpotAngle = 80f;
            lamp.range = 127f;
            lamp.intensity = z < 0 ? 1.17f : 1.29f;
            lamp.color = z < 0 ? new Color(.972f,.978f,1f) : new Color(.89f,.94f,1f);
            // Two diagonal sources produce crossed player shadows without drawing
            // four copies of the entire stadium into separate shadow maps.
            if (x == z)
            {
                lamp.shadows = LightShadows.Soft;
                lamp.shadowResolution = LightShadowResolution.High;
                lamp.shadowStrength = .86f;
                lamp.shadowBias = .03f;
                lamp.shadowNormalBias = .095f;
                lamp.shadowNearPlane = 1.2f;
            }
            floodlights[i] = lamp;
        }

        var shader = Resources.Load<Shader>("PresentationDusk");
        if (shader && shader.isSupported)
        {
            previousSky = RenderSettings.skybox;
            sky = new Material(shader) { name = "Match sky" };
            sky.SetVector("_SunDirection",-SunDirection);
            var cloudMap = Resources.Load<Texture2D>("MatchMaterials/CloudDensity");
            if (cloudMap)
            {
                sky.SetTexture("_CloudMap",cloudMap);
                sky.SetFloat("_CloudMapBlend",.84f);
            }
            RenderSettings.skybox = sky;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        SetNight(System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-footballNight"));
    }

    Light Make(string label, LightType kind, Vector3 position, Vector3 direction)
    {
        var t = new GameObject(label).transform;
        t.SetParent(transform,false);
        t.localPosition = position;
        t.localRotation = Quaternion.LookRotation(direction.normalized);
        var light = t.gameObject.AddComponent<Light>();
        light.type = kind;
        light.renderMode = LightRenderMode.ForcePixel;
        return light;
    }

    public void SetNight(bool active)
    {
        originalNight = active;
        ApplyLook();
    }

    public void SetLook(MatchLook value)
    {
        look = value;
        ApplyLook();
    }

    void ApplyLook()
    {
        bool active = Night;
        bool blueHour = look == MatchLook.BlueHour;
        bool daylight = look == MatchLook.RealisticDaylight;
        Shader.SetGlobalFloat(DaylightId,daylight ? 1f : 0f);
        Shader.SetGlobalFloat(NightId,active ? 1f : 0f);
        Shader.SetGlobalFloat(BlueHourId,blueHour ? 1f : 0f);
        for (int i=0; i<floodlights.Length; i++)
        {
            var lamp = floodlights[i];
            int end = i%2 == 0 ? -1 : 1;
            int side = i<2 ? -1 : 1;
            lamp.enabled = active;
            lamp.transform.localPosition = new Vector3(end*32f,blueHour ? 15.65f : 22.7f,side*(blueHour ? 43.2f : 39f));
            lamp.transform.localRotation = Quaternion.LookRotation(
                new Vector3(end*10f,0f,-side*9f)-lamp.transform.localPosition);
            lamp.intensity = side<0 ? (blueHour ? 1.15f : 1.17f) : 1.29f;
            lamp.color = blueHour ? new Color(.89f,.94f,1f) :
                side<0 ? new Color(.972f,.978f,1f) : new Color(.89f,.94f,1f);
        }
        bounce.enabled = true;
        bounce.transform.rotation = Quaternion.LookRotation(active
            ? new Vector3(-.31f,-.30f,-.90f) : StandFillDirection);
        bounce.intensity = active ? .53f : .72f;
        bounce.color = active ? new Color(.89f,.946f,1f) : new Color(.89f,.944f,1f);
        sunlight.enabled = true;
        // At night the broad, overlapping banks fill the pitch evenly. The four
        // local sources add direction, shadow and gentle spatial fall-off.
        sunlight.transform.rotation = Quaternion.LookRotation(active ? new Vector3(.28f,-1f,.27f) : SunDirection);
        sunlight.shadows = active ? LightShadows.None : LightShadows.Soft;
        sunlight.shadowStrength = .76f;
        RenderSettings.sun = sunlight;
        sunlight.color = active ? new Color(.99f,.978f,.946f) : new Color(1f,.947f,.862f);
        sunlight.intensity = active ? .83f : 1.33f;
        RenderSettings.ambientSkyColor = active ? new Color(.25f,.30f,.40f) : new Color(.395f,.485f,.57f);
        RenderSettings.ambientEquatorColor = active ? new Color(.185f,.22f,.30f) : new Color(.325f,.373f,.425f);
        RenderSettings.ambientGroundColor = active ? new Color(.14f,.16f,.17f) : new Color(.234f,.245f,.215f);
        RenderSettings.ambientIntensity = active ? .94f : .86f;
        RenderSettings.reflectionIntensity = active ? .52f : .36f;
        RenderSettings.fogColor = active ? new Color(.095f,.134f,.19f) : new Color(.45f,.51f,.565f);
        RenderSettings.fogDensity = active ? .0040f : .00265f;
        // Bias the cascades towards midfield as seen from the gantry.
        QualitySettings.shadowCascade4Split = daylight ? new Vector3(.21f,.395f,.56f) : new Vector3(.11f,.29f,.57f);
        if (daylight)
        {
            sunlight.shadows = LightShadows.Hard;
            sunlight.shadowStrength = .825f;
            sunlight.intensity = 1.40f;
            sunlight.color = new Color(1f,.958f,.895f);
            bounce.intensity = .44f;
            RenderSettings.ambientSkyColor = new Color(.285f,.345f,.435f);
            RenderSettings.ambientEquatorColor = new Color(.225f,.253f,.30f);
            RenderSettings.ambientGroundColor = new Color(.165f,.18f,.135f);
            RenderSettings.reflectionIntensity = .24f;
            RenderSettings.fogDensity = .00135f;
        }
        if (blueHour)
        {
            sunlight.transform.rotation = Quaternion.LookRotation(new Vector3(.29f,-.87f,.38f));
            sunlight.shadows = LightShadows.Soft;
            sunlight.shadowStrength = .84f;
            sunlight.intensity = .92f;
            sunlight.color = new Color(.96f,.978f,1f);
            bounce.intensity = .37f;
            RenderSettings.ambientSkyColor = new Color(.205f,.259f,.367f);
            RenderSettings.ambientEquatorColor = new Color(.118f,.159f,.24f);
            RenderSettings.ambientGroundColor = new Color(.11f,.135f,.14f);
            RenderSettings.reflectionIntensity = .39f;
            RenderSettings.fogColor = new Color(.105f,.153f,.276f);
            RenderSettings.fogDensity = .0022f;
        }
        if (probe) probe.RenderProbe();
    }

    public void CaptureGroundReflection(float length,float width)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !QualitySettings.realtimeReflectionProbes) return;
        probe = new GameObject("Ground reflections").AddComponent<ReflectionProbe>();
        probe.transform.SetParent(transform,false);
        probe.transform.localPosition = new Vector3(0,5f,-1.2f);
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        probe.resolution = 64;
        probe.hdr = true;
        probe.size = new Vector3(length+28f,32f,width+28f);
        probe.nearClipPlane = 1.5f;
        probe.farClipPlane = 185f;
        probe.boxProjection = true;
        probe.intensity = .65f;
        probe.clearFlags = ReflectionProbeClearFlags.Skybox;
        probe.RenderProbe();
    }

    void OnDestroy()
    {
        QualitySettings.shadowCascade4Split = previousCascadeSplit;
        Shader.SetGlobalFloat(NightId,0);
        Shader.SetGlobalFloat(BlueHourId,0);
        Shader.SetGlobalFloat(DaylightId,0);
        if (sky && RenderSettings.skybox == sky) RenderSettings.skybox = previousSky;
        if (sky) Destroy(sky);
    }
}
