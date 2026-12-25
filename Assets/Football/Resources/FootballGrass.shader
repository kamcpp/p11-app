Shader "FootballPrompt/Match Grass"
{
    Properties
    {
        _TurfTex ("Cut grass fibres", 2D) = "white" {}
        _RyegrassTex ("Ryegrass colour", 2D) = "white" {}
        _RyegrassBlend ("Ryegrass colour blend", Range(0,1)) = 0
        _PitchSize ("Pitch length and width", Vector) = (105,68,0,0)
        _PaintColor ("Chalk", Color) = (.89,.92,.94,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 210
        Cull Off
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        sampler2D _TurfTex, _RyegrassTex;
        float _RyegrassBlend;
        float4 _PitchSize;
        fixed4 _PaintColor;
        float4 _TurfDetailOrigin;
        float4 _MatchdayBall;
        float _MatchBlueHour, _MatchRealisticDaylight;
        struct Input { float3 worldPos; float fibreHeight; };
        // One mower lane per six and a half metres of the full-size field. A gently
        // wandering edge gives the successive passes slightly different widths.
        float mowerLane(float2 p)
        {
            return (p.x+_PitchSize.x*.5+.095*sin(p.y*.26)+.12*sin(p.y*.059+.31*p.x))
                * (16/_PitchSize.x);
        }
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            float2 p = mul(unity_ObjectToWorld,v.vertex).xz;
            float eyeRange=distance(p,_TurfDetailOrigin.xy);
            float detail = v.texcoord.x>.5 ? 1-smoothstep(3.9,6.12,eyeRange) : 1-smoothstep(7.2,11.7,eyeRange);
            float2 excess = abs(p)-_PitchSize.xy*.5-float2(5.45,4.45);
            detail *= 1-saturate(max(excess.x,excess.y)*25);
            o.fibreHeight = saturate(v.vertex.y*39)*detail;
            // The ground vertices sit at y=0; only the tapered leaf tips are lowered.
            if (v.vertex.y > 0)
            {
                float lay = sin(mowerLane(p)*UNITY_PI) >= 0 ? 1 : -1;
                v.vertex.x += lay*.37*v.vertex.y*detail;
                v.vertex.y = lerp(-.002,v.vertex.y,detail);
            }
        }

        float hash21(float2 p)
        {
            float3 a = frac(p.xyx * .1031);
            a += dot(a, a.yzx + 33.33);
            return frac((a.x + a.y) * a.z);
        }
        float noise2(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f*f*(3-2*f);
            return lerp(lerp(hash21(i), hash21(i+float2(1,0)), f.x),
                        lerp(hash21(i+float2(0,1)), hash21(i+1), f.x), f.y);
        }
        float patch(float2 offset, float2 radius)
        {
            float2 ellipse = offset/radius;
            return exp2(-1.443*dot(ellipse,ellipse));
        }
        float segment(float2 p, float2 a, float2 b)
        {
            float2 ba = b-a;
            return length(p-a-ba*saturate(dot(p-a,ba)/dot(ba,ba)));
        }
        // Mirror one quadrant's paint about both axes. Distances are in metres.
        float paintDistance(float2 p, float2 h)
        {
            float2 q = abs(p);
            float2 end = float2(h.x-q.x, q.y);
            bool small = h.x < 30;
            float radius = small ? 3.0 : 9.15;
            float spot = small ? 6.0 : 11.0;
            float area = small ? 6.0 : 16.5;
            float wide = small ? 7.5 : 20.16;
            float d = segment(q, float2(h.x,0), h);
            d = min(d, segment(q, float2(0,h.y),h));
            d = min(d, segment(q, 0, float2(0,h.y)));
            d = min(d, abs(length(q)-radius));
            d = min(d, length(q)-.13);
            d = min(d, length(end-float2(spot,0))-.13);
            d = min(d, segment(end, float2(area,0),float2(area,wide)));
            d = min(d, segment(end, float2(area,wide),float2(0,wide)));
            if (!small)
            {
                d = min(d, segment(end, float2(5.5,0), float2(5.5,9.16)));
                d = min(d, segment(end, float2(0,9.16),float2(5.5,9.16)));
                float arc = abs(length(end-float2(spot,0))-radius);
                d = min(d, max(arc,area-end.x));
            }
            float2 fromCorner = h-q;
            d = min(d,max(abs(length(fromCorner)-1.0),-min(fromCorner.x,fromCorner.y)));
            // Optional off-field distance ticks for defenders at corner kicks.
            if (!small)
            {
                d = min(d,segment(q, h-float2(10.15,-.10), h-float2(10.15,-.34)));
                d = min(d,segment(q, h-float2(-.10,10.15), h-float2(-.34,10.15)));
            }
            // Dashed paint in front of each substitutes' shelter on the far touchline.
            if (!small && p.y > h.y+.5)
            {
                float endDistance = abs(q.x-h.x*.22);
                float depth = p.y-h.y;
                float front = max(abs(depth-1.0),endDistance-4.52);
                float sides = max(abs(endDistance-4.52),abs(depth-1.94)-.94);
                float dashX = (abs(frac((endDistance+.12)/.72)-.5)-.29)*.72;
                float dashZ = (abs(frac((depth+.14)/.72)-.5)-.29)*.72;
                d = min(d,min(max(front,dashX),max(sides,dashZ))+.014);
            }
            return d;
        }
        void surf (Input IN, inout SurfaceOutputStandardSpecular o)
        {
            float2 p = IN.worldPos.xz;
            float2 halfSize = _PitchSize.xy*.5;
            float footprint = max(length(ddx(p)),length(ddy(p)));
            float macroGrowth = noise2(p*float2(.093,.076));
            float growth = noise2(p*float2(.48,.34));
            float swardDetail = 1-smoothstep(.095,.33,footprint);
            float2 tile = p*.56;
            float2 secondCut = float2(.112*p.x+.337*p.y,.337*p.x-.112*p.y);
            float3 fibre = tex2D(_TurfTex,tile).rgb;
            float3 sampledTurf = lerp(fibre,tex2D(_TurfTex,secondCut).rgb,.46);
            float2 fibreTilt = fibre.g-float2(tex2D(_TurfTex,tile+float2(.003,0)).g,
                                             tex2D(_TurfTex,tile+float2(0,.003)).g);

            // Grass density and mixture vary on a different scale to the clipped leaves.
            // Derivative filtering keeps the small tufts from sparkling as the camera pans.
            float tuft = lerp(.5,noise2(p*float2(3.9,5.3)),swardDetail);
            float closeDetail = 1-smoothstep(.018,.084,footprint);
            float2 leafUv = p * float2(2.15,1.84);
            float3 leaf = tex2D(_RyegrassTex,leafUv).rgb;
            float3 turnedLeaf = tex2D(_RyegrassTex,float2(1.31*p.y-.65*p.x,.65*p.y+1.31*p.x)+.37).rgb;
            float3 cutGrass = lerp(leaf,turnedLeaf,.42);
            sampledTurf = lerp(sampledTurf,cutGrass,_RyegrassBlend*(.79+.21*swardDetail));
            float2 bladeSlope = leaf.g-float2(tex2D(_RyegrassTex,leafUv+float2(.003,0)).g,
                                              tex2D(_RyegrassTex,leafUv+float2(0,.003)).g);
            float thatch = smoothstep(.57,.91,noise2(p*float2(8.7,13.2)))*closeDetail;
            float fieldHue = smoothstep(.16,.83,.60*macroGrowth+.40*growth);
            float3 healthy = sampledTurf*float3(1.04,.886,1.00);
            float3 pale = sampledTurf*float3(1.38,.903,.92);
            float3 grass = lerp(healthy,pale,.12+.44*fieldHue);
            grass *= .850+.147*growth+.089*macroGrowth+.085*(tuft-.5);
            grass = lerp(grass,grass*float3(1.04,.81,.72),.48*thatch);

            // The grass laid towards the camera catches more light. Roller wheel
            // tracks are very shallow, and follow each stripe instead of tiling.
            float band = mowerLane(p);
            float seam = sin(band*UNITY_PI);
            float stripeAA = max(.067,.7*fwidth(seam));
            float cutSign = 2*smoothstep(-stripeAA,stripeAA,seam)-1;
            float crossCut = sin((p.y+halfSize.y)*.44+.04*sin(p.x*.21));
            float trackOffset = abs(frac(band+.5)-.5);
            float faintRut = 1-smoothstep(.007,.058,abs(trackOffset-.31));
            float3 toEye = normalize(UnityWorldSpaceViewDir(IN.worldPos));
            float sheen = lerp(.070 + .024*toEye.x,.049 + .014*toEye.x,_MatchBlueHour);
            float laneShade = cutSign*(sheen+.021*(growth-.5))+.018*crossCut-.017*faintRut;
            grass *= 1 + .092*IN.fibreHeight;

            // The keeper's stance, goalmouth and spots scrub the sward in overlapping patches.
            float goalDepth = halfSize.x-abs(p.x);
            float penaltySpot = halfSize.x < 30 ? 6.0 : 11.0;
            float sideline = abs(p.y)-halfSize.y;
            float traffic = .70*patch(float2(goalDepth-1.10,p.y),float2(2.25,3.6));
            traffic += .31*patch(float2(goalDepth-2.10,abs(p.y)-2.05),float2(1.24,1.05));
            traffic += .58*patch(float2(goalDepth-penaltySpot-.16,p.y),float2(.91,.59));
            traffic += .39*patch(p,float2(1.15,.87));
            traffic += .23*patch(float2(p.x,sideline-.69),float2(19,.42));
            float postZ=halfSize.x<30 ? 1.55 : 3.71;
            traffic += .30*patch(float2(goalDepth+.05,abs(p.y)-postZ),float2(.49,.27));
            float thin = smoothstep(.28,.72,.46*tuft+.36*growth+.18*macroGrowth);
            float wornTuft = smoothstep(.25,.77,.68*growth+.32*tuft);
            float wear = saturate(traffic*(.28+.62*thin+.16*wornTuft));
            float3 dryTurf = lerp(grass*float3(1.45,.91,.69),float3(.145,.106,.057),.52*thin);
            grass = lerp(grass,dryTurf,wear);

            // The groundskeeper clips the perimeter in a continuous circuit,
            // turning through the corners instead of extending the main lanes.
            float fringe = max(-goalDepth,sideline);
            float apron = smoothstep(.04,.26,fringe);
            float towardSide = smoothstep(-.40,.40,sideline+goalDepth);
            float2 acrossEdge = float2((1-towardSide)*sign(p.x),towardSide*sign(p.y));
            float apronLay = cos((fringe-.18)*2.85 + .10*sin(dot(p,float2(.24,.18))));
            float apronShade = .85 + apronLay*(.033+.024*dot(toEye.xz,acrossEdge));
            grass *= lerp(1+laneShade,apronShade,apron);
            grass *= lerp(float3(1,1,1),float3(.60,.72,.75),_MatchBlueHour);
            // The close-up ryegrass averages out at gantry height. Sample its density
            // at two larger, rotated scales so small clumps survive mip filtering.
            float paintGrain = 1;
            if (_MatchRealisticDaylight > .5)
            {
                float2 rake = float2(.094*p.x+.063*p.y, .063*p.x-.094*p.y);
                float clumps = tex2D(_RyegrassTex, rake).g;
                float scatter = tex2D(_RyegrassTex, p*.173+.28).g;
                // Remove the repeating broad patches from the magnified texture.
                float localMean = tex2Dbias(_RyegrassTex,float4(rake,0,3.2)).g;
                float density = .58*(clumps-localMean)+.42*(scatter-.20);
                float grain = clamp(density*_RyegrassBlend*3.48,-.28,.32);
                float distanceBlend = smoothstep(.005,.042,footprint);
                float mottling = grain*lerp(.24,1.,distanceBlend) + .065*(tuft-.5) - .055*(growth-.5);
                // Thin grazed patches follow the field, including during camera pans.
                float scuff = smoothstep(.79,.98,tuft+.18*(growth-.5)-.32*grain);
                grass *= float3(1.245,.746,.39) * (1 + mottling + .055*cutSign*(1-apron));
                grass = lerp(grass,grass*float3(1.52,1.30,1.33),scuff*.58);
                // Sparse short stud marks with a pale edge of displaced grass.
                float scar = noise2(p*float2(6.7,10.8)+tuft*.47) + .21*growth + .08*macroGrowth - .24*grain;
                float divot = smoothstep(1.14,1.22,scar) * (1-smoothstep(.035,.105,footprint));
                grass *= 1 + divot*(.35-.74*smoothstep(1.18,1.26,scar));
                paintGrain = saturate(.59 + grain*.88 - .34*scuff - .17*wear);
            }
            // Pixel coverage keeps the markings stable as the camera tracks play.
            float d = paintDistance(p,halfSize);
            float aa = max(max(.004,.30*min(length(ddx(p)),length(ddy(p)))),.5*fwidth(d));
            float paintEdge = .056 + .007*(tuft-.5);
            // Keep the far markings continuous at the lower broadcast angle.
            paintEdge = max(paintEdge,_MatchBlueHour*.60*fwidth(d));
            float coverage = saturate((paintEdge+aa-d)/(2*aa)) - saturate((-paintEdge+aa-d)/(2*aa));
            // Filled spot centres have a negative distance, unlike the line centre curves.
            if (d < 0) coverage = saturate((paintEdge+aa-d)/(2*aa));
            // The chalk picks up the tuft texture at boot level and averages to a solid line at distance.
            float fibreGrain = saturate(dot(sampledTurf,float3(.3,.6,.1))*3.6);
            float chalk = (.80+.20*fibreGrain)*(.94+.06*tuft);
            o.Albedo = lerp(grass,_PaintColor.rgb*chalk,coverage*.97*paintGrain);
            // Ambient occlusion under a grounded ball fades and softens as the ball lifts.
            float lift = max(0,_MatchdayBall.y-.11);
            float2 offset = p-_MatchdayBall.xz;
            float radius = .104+min(lift,.7)*.26;
            float ballAO = exp(-dot(offset,offset)/(radius*radius))*exp(-lift*6)*_MatchdayBall.w;
            o.Albedo *= 1-ballAO*lerp(.38,.56,_MatchRealisticDaylight);
            float2 cutNormal = lerp(float2(cutSign*.048,crossCut*.015),
                .035*apronLay*acrossEdge,apron)*(1-.65*wear);
            float2 leafNormal = lerp(fibreTilt*(1.04+swardDetail*.68),bladeSlope*(.74+.85*closeDetail),
                _RyegrassBlend*(.60+.22*swardDetail));
            o.Normal = normalize(float3(leafNormal+cutNormal,1));
            o.Smoothness = .082 + .019*cutSign+.03*swardDetail*(1-wear);
            o.Specular = .016;
            o.Occlusion = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
