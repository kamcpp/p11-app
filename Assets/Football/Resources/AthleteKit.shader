Shader "FootballPrompt/Athlete Kit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _PortraitAtlas ("Player portraits", 2D) = "white" {}
        _SquadFaceDetails ("Registered squad portraits", 2D) = "black" {}
        _SquadFaceIndex ("Squad portrait tile", Float) = 0
        _SquadUvAtlas ("Squad textures in portrait UVs", Float) = 0
        [HideInInspector] _StudioSkin ("Skin controls", Vector) = (0,0,0,0)
        [HideInInspector] _StudioHair ("Hair controls", Vector) = (0,0,0,0)
        [HideInInspector] _StudioGaze ("Eye direction", Vector) = (0,0,0,0)
        [HideInInspector] _StudioIris ("Eye controls", Vector) = (0,0,0,0)
        _DoruvaSkin ("Doruva UV skin", 2D) = "white" {}
        _DoruvaNeck ("Doruva neck colour", 2D) = "white" {}
        _DoruvaIris ("Doruva cornea colour", 2D) = "white" {}
        _DoruvaLimbDetail ("Doruva limb pigment and relief", 2D) = "gray" {}
        _DoruvaLikeness ("Doruva likeness", Float) = 0
        _SquadLimbDetails ("Registered limb pigment and relief", 2D) = "gray" {}
        _RefinedKit ("Refitted squad cloth", Float) = 0
        _SquadNumerals ("Squad heat transfers", 2D) = "black" {}
        _KitNumber ("Kit number", Float) = 0
        _DarkKitNumber ("Dark kit number", Float) = 0
        _AtlasCrest ("Atlas embroidered crest", 2D) = "white" {}
        _NovaCrest ("Nova embroidered crest", 2D) = "white" {}
        _KnitSurface ("Knit colour, slopes and roughness", 2D) = "gray" {}
        _LeatherSurface ("Leather colour, slopes and roughness", 2D) = "gray" {}
        _SkinSurface ("Skin pore response", 2D) = "gray" {}
        _CurlSurface ("Hair coil grain", 2D) = "gray" {}
        _ClubPrints ("Atlas contours and Nova trails",2D) = "black" {}
        _KnitBlend ("Baked knit strength", Range(0,1)) = 0
        _LeatherBlend ("Baked leather strength", Range(0,1)) = 0
        _SkinBlend ("Baked skin strength", Range(0,1)) = 0
        _CurlBlend ("Baked hair strength", Range(0,1)) = 0
        _PrintBlend ("Club print strength", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        struct Input
        {
            float4 color : COLOR;
            float4 bindSurface;
            float3 portrait;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };
        fixed4 _Color;
        half _MatchBlueHour, _MatchRealisticDaylight;
        // (v6 Phase 5, the web build: WebGL 2 and WebGPU allow 16 textures a pass, and this pass's 13
        // with the shadow map and the reflection probes went past them; on the web the three fine
        // surface details, leather grain, skin pores and hair coils, read as their neutral grey,
        // relief seen only at close range; macOS keeps them. vexus-player's f32a357 shares one sampler
        // between the two crests, kept on both)
        #if defined(SHADER_API_GLES3) || defined(SHADER_API_WEBGPU)
            #define DETAIL_SAMPLE(surface,uv) half4(.5,.5,.5,.5)
            sampler2D _PortraitAtlas, _KnitSurface, _ClubPrints;
        #else
            #define DETAIL_SAMPLE(surface,uv) tex2D(surface,uv)
            sampler2D _PortraitAtlas, _KnitSurface, _LeatherSurface, _SkinSurface, _CurlSurface, _ClubPrints;
        #endif
        // Both badges use the same clamp/filter settings. Reserve a sampler for shadowed floodlights.
        UNITY_DECLARE_TEX2D(_AtlasCrest);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_NovaCrest);
        sampler2D _SquadFaceDetails;
        sampler2D _DoruvaSkin, _DoruvaIris, _DoruvaNeck;
        UNITY_DECLARE_TEX2D(_DoruvaLimbDetail);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_SquadLimbDetails);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_SquadNumerals);
        float4 _DoruvaLimbDetail_TexelSize;
        float _SquadFaceIndex;
        float _SquadUvAtlas;
        float _DoruvaLikeness;
        float4 _StudioSkin, _StudioHair, _StudioIris, _StudioGaze;
        float _RefinedKit;
        float _KitNumber, _DarkKitNumber;
        half _KnitBlend, _LeatherBlend, _SkinBlend, _CurlBlend, _PrintBlend;

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.color=v.color;
            o.bindSurface=v.texcoord;
            o.portrait=v.texcoord1.xyz;
        }

        // Fade fabric detail when its period is smaller than the pixel footprint.
        float textileWave(float coord)
        {
            return cos(coord*6.2831853)*(1.-smoothstep(.18,.50,fwidth(coord)));
        }

        float stubbleSeed(float3 cell)
        {
            cell=frac(cell*.1031);
            cell+=dot(cell,cell.yzx+33.33);
            return frac((cell.x+cell.y)*cell.z);
        }

        float stubbleNoise(float3 coordinates)
        {
            float3 cell=floor(coordinates), u=frac(coordinates);
            u=u*u*(3.-2.*u);
            float a=lerp(stubbleSeed(cell),stubbleSeed(cell+float3(1,0,0)),u.x);
            float b=lerp(stubbleSeed(cell+float3(0,1,0)),stubbleSeed(cell+float3(1,1,0)),u.x);
            float c=lerp(stubbleSeed(cell+float3(0,0,1)),stubbleSeed(cell+float3(1,0,1)),u.x);
            float d=lerp(stubbleSeed(cell+float3(0,1,1)),stubbleSeed(cell+float3(1,1,1)),u.x);
            float footprint=max(length(ddx(coordinates)),length(ddy(coordinates)));
            return lerp(.5,lerp(lerp(a,b,u.y),lerp(c,d,u.y),u.z),
                1.-smoothstep(.45,1.45,footprint));
        }

        float skinSpot(float2 uv, float2 center, float2 radius)
        {
            float2 d=(uv-center)/radius;
            return exp(-dot(d,d));
        }

        float band(float center, float width)
        {
            float edge=max(.0015,fwidth(center));
            return 1.-smoothstep(width-edge,width+edge,abs(center));
        }

        float ventilation(float2 p)
        {
            float edgeVisibility=1.-smoothstep(.19,.49,max(fwidth(p.x),fwidth(p.y)));
            p.x+=.5*fmod(floor(p.y),2.);
            float2 thread=(frac(p)-.5)*float2(1.28,1.);
            return (1.-smoothstep(.18,.28,length(thread)))*edgeVisibility;
        }

        half4 tubeSample(sampler2D surface,float3 p,float around,float vertical,float2 offset)
        {
            float2 uv=float2(atan2(p.x,p.z)*.159154943,p.y*vertical);
            float2 dx=ddx(uv), dy=ddy(uv);
            dx.x-=round(dx.x);
            dy.x-=round(dy.x);
            float2 repeats=float2(around,1.);
            return tex2Dgrad(surface,uv*repeats+offset,dx*repeats,dy*repeats);
        }

        half numberedCloth(float3 p)
        {
            if (_KitNumber < .5 || abs(p.z) < .043) return 0.;
            // Bind coordinates are carried by the jersey vertices into the
            // skinned cloth. Print strokes remain attached on flex and twist.
            float front = step(0.,p.z);
            float2 panel=.5+float2(p.x*lerp(1.,-1.,front)/lerp(.193,.103,front),
                (p.y-lerp(.282,.302,front))/lerp(.226,.104,front));
            float2 edge=min(panel,1.-panel);
            float2 tile=float2(fmod(_KitNumber,10.),9.-floor(_KitNumber/10.));
            half3 label=UNITY_SAMPLE_TEX2D_SAMPLER(_SquadNumerals,_DoruvaLimbDetail,
                (tile+clamp(panel,.004,.996))*.1).rgb;
            half ink=smoothstep(.32,.56,dot(label,half3(.2126,.7152,.0722)));
            return ink*saturate(min(edge.x,edge.y)*32.)*smoothstep(.043,.078,abs(p.z));
        }

        float2 portraitTexel(float2 withinTile)
        {
            float id=_SquadFaceIndex-1.;
            float2 origin=float2(fmod(id,5.)*768.,256.+(4.-floor(id/5.))*768.);
            return (origin+withinTile)/float2(3840.,4096.);
        }

        float2 portraitAccessory(float2 withinTile)
        {
            float2 origin=float2((_SquadFaceIndex-1.)*176.,0.);
            return (origin+withinTile)/float2(3840.,4096.);
        }

        // Register the original sheet to the open, unmodified face. Only
        // skin receives projected detail. The sclera and iris move separately.
        half3 studioFace(float3 p, half3 baseTone, half grain)
        {
            float x=abs(p.x), y=p.y;
            float eye=1.-smoothstep(.007,.017,abs(y-.115));
            float mouth=1.-smoothstep(.014,.032,abs(y-.050));
            float span=2750.+140.*mouth+125.*smoothstep(.035,.064,x);
            float2 px=float2(640.-p.x*span,342.-(y-.115)*2780.+mouth*2.);
            px.y+=eye*(.034-x)*150.;
            half3 pigment=tex2D(_SquadFaceDetails,float2(px.x/1536.,1.-px.y/1024.)).rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                pigment=LinearToGammaSpace(pigment);
            #endif
            float gate=smoothstep(.047,.088,p.z)*smoothstep(-.006,.018,y)*(1.-smoothstep(.164,.181,y));
            float hole=length(float2((x-.034)/.017,(y-.115)/.0052));
            gate*=smoothstep(.83,1.24,hole);
            half3 tone=lerp(baseTone,pigment,.92*gate);
            // Lid margin and tear duct occlusion wrap around the eye opening.
            float socket=skinSpot(float2(x,y),float2(.034,.115),float2(.021,.008));
            tone*=1.-.33*socket*smoothstep(.04,.08,p.z);
            float crease=skinSpot(float2(x,y),float2(.035,.120),float2(.016,.0018));
            tone*=1.-.44*crease*smoothstep(.06,.08,p.z);
            tone*=1.-.34*skinSpot(float2(x,y),float2(.0,.050),float2(.026,.002));
            tone*=1.-.20*(1.-smoothstep(-.032,.009,y));
            float chin=1.-smoothstep(.012,.036,y);
            float jaw=1.-smoothstep(.035,.080,y-.48*(x-.045));
            float whiskers=smoothstep(.032,.050,x)*jaw;
            float beard=saturate(chin+whiskers)*smoothstep(-.016,.005,y)*smoothstep(.017,.060,p.z);
            float dots=stubbleNoise(p*810.);
            float edge=.178-.018*smoothstep(.03,.065,x)+.0018*(dots-.5);
            float shadow=smoothstep(edge-.008,edge+.004,y)*smoothstep(.030,.074,p.z);
            if(_StudioHair.w<1.5) tone=lerp(tone,_StudioHair.rgb*(.82+.46*grain),shadow*.87);
            tone*=lerp(half3(1.,1.,1.),half3(1.05,1.,.938),smoothstep(.015,.083,p.z));
            return lerp(tone,_StudioHair.rgb,beard*_StudioSkin.w*(.14+.93*dots));
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half3 c=IN.color.rgb;
            float3 p=IN.bindSurface.xyz;
            half mat=IN.bindSurface.w;
            half gloss=.16;
            half scatter=0.;
            half faceFill=0.;
            half2 slopes=0;
            bool doruva=_DoruvaLikeness>.5;
            bool studio=_StudioSkin.x>.01;
            bool squadPortrait=_SquadFaceIndex>.5 && !doruva;
            bool textureBaked=squadPortrait && _SquadUvAtlas>.5;
            if (mat > 19.5)
            {
                float grain=textileWave((p.y+.4*p.z)*1015.);
                c*=1.+.032*grain;
                slopes=half2(.011*grain,-.004*grain);
                gloss=.41+.037*grain;
            }
            else if (mat > 16.5)
            {
                bool shorts=mat>17.5 && mat<18.5;
                bool rib=mat>18.5;
                half4 fibre=tubeSample(_KnitSurface,p,rib?5.6:shorts?10.4:4.8,
                    rib?11.4:shorts?14.7:8.1,0.);
                float rate=shorts?1.65:1.;
                float2 yarn=float2((p.x+.42*p.z)*248.,p.y*271.)*rate;
                float warp=textileWave(yarn.x+.24*sin(p.y*97.));
                float weft=textileWave(.64*yarn.y-.28*yarn.x);
                float twill=textileWave((yarn.x-yarn.y)/3.);
                float weave=shorts? .58*twill+.42*warp*weft : .82*warp*weft+.18*warp;
                float coarse=textileWave(p.y*62.+p.z*38.)*textileWave(p.x*60.-p.z*36.);
                c*=1.+.034*coarse+(fibre.r-.5)*(shorts?.28:rib?.64:.62)*_KnitBlend+
                    (shorts?.021:.038)*weave;
                slopes=(fibre.gb-.5)*(shorts?.37:rib?.88:.87)*_KnitBlend+
                    (shorts?.021:.039)*float2(weft,warp);
                gloss=(rib?.16:shorts?.21:.25)+(1.-fibre.a)*.15*_KnitBlend+.022*weave;
            }
            else if (mat > 15.5)
            {
                half4 foam=DETAIL_SAMPLE(_LeatherSurface,float2(p.y+.39*p.z,p.z-.54*p.x)*13.);
                c*=1.+(foam.r-.5)*.22*_LeatherBlend;
                slopes=(foam.gb-.5)*.51*_LeatherBlend;
                gloss=.23+.21*(1.-foam.a)*_LeatherBlend;
            }
            else if (mat > 13.5)
            {
                half4 badge=mat<14.5 ? UNITY_SAMPLE_TEX2D(_AtlasCrest,IN.portrait.xy) :
                    UNITY_SAMPLE_TEX2D_SAMPLER(_NovaCrest,_AtlasCrest,IN.portrait.xy);
                clip(badge.a-.43);
                c=badge.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    c=LinearToGammaSpace(c);
                #endif
                half4 embroidery=tex2D(_KnitSurface,IN.portrait.xy*.86);
                slopes=(embroidery.gb-.5)*.24*_KnitBlend;
                gloss=.25;
            }
            else if (mat > 12.5)
            {
                float groom=IN.portrait.x;
                bool scalp=groom<0.;
                bool shapedGroom=squadPortrait && (groom<=-4. || groom>=2.);
                bool fineStubble=shapedGroom && groom>-4.24 && groom<-4.;
                float shaderGroom=shapedGroom ? (scalp ? -.43 : saturate(groom-2.)) : groom;
                float3 q=p*float3(190.,220.,180.);
                float grain=textileWave(q.x+.60*sin(q.y)+.55*sin(q.z))*
                    textileWave(q.y+.55*sin(q.z))*textileWave(q.z+.62*sin(q.x));
                float density=smoothstep(0.,lerp(.33,.18,shaderGroom),IN.portrait.y);
                if (scalp && !doruva && !fineStubble)
                    clip(IN.portrait.y-.15+.045*grain);
                half4 coils=DETAIL_SAMPLE(_CurlSurface,float2(p.x+.55*p.z,p.y-.31*p.z)*23.);
                half contrast=lerp(.24*grain,(coils.r-.5)*.67+grain*.073,_CurlBlend);
                half3 shade=half3(.124,.099,.087)*(.94+.097*shaderGroom+contrast);
                if (scalp)
                {
                    float fiberAxis=p.x+.21*p.z+.68*p.y+.0028*sin(p.z*83.);
                    half strands=textileWave(fiberAxis*315.+.18*sin(p.z*228.));
                    half clumps=textileWave(fiberAxis*102.+.23*sin(p.y*93.));
                    shade=lerp(half3(.091,.072,.061),half3(.29,.218,.161),
                        saturate(-shaderGroom-.12))*(1.+contrast+.19*strands+.16*clumps);
                    density=smoothstep(.12,.71,IN.portrait.y);
                    contrast+=.13*strands;
                }
                if (doruva)
                {
                    // Show the modelled scalp between the last curls.
                    if (scalp) clip(IN.portrait.y-(studio?.24:.36)+.11*grain+.19*(coils.r-.5));
                    float finer=DETAIL_SAMPLE(_CurlSurface,float2(p.x-.24*p.z,p.y+.19*p.z)*38.).r;
                    half curlTone=1.+.52*(finer-.5)+.22*grain;
                    shade=half3(.091,.075,.064)*curlTone*(scalp?.80:1.02+.33*IN.portrait.x);
                    if(studio)
                    {
                        float curl=stubbleNoise(p*185.);
                        float fibre=stubbleNoise(p*890.);
                        shade*=_StudioHair.rgb/half3(.091,.075,.064)*(.23+curl*.95+fibre*.65);
                        if(scalp) shade+=.037*(curl+.45*fibre);
                    }
                    density=1.;
                }
                if (shapedGroom)
                {
                    half3 tint=half3(.129,.099,.081);
                    if (textureBaked)
                    {
                        tint=tex2D(_SquadFaceDetails,portraitAccessory(float2(160.,200.))).rgb;
                        #ifndef UNITY_COLORSPACE_GAMMA
                            tint=LinearToGammaSpace(tint);
                        #endif
                    }
                    if (fineStubble)
                        shade=tint;
                    else
                    {
                        float thread=textileWave((p.x+.25*p.y-.43*p.z)*273.+.68*sin(p.z*77.));
                        shade=tint*(.92+.21*shaderGroom+contrast+.11*thread);
                    }
                }
                if (fineStubble)
                {
                    // Very short cuts read as irregular follicle pigment.
                    // Long curl relief repeats conspicuously at this scale.
                    float stipple=stubbleNoise(p*970.);
                    density=smoothstep(.09,.53,IN.portrait.y);
                    clip(IN.portrait.y-.097+(stipple-.5)*.032);
                    c=lerp(c,lerp(c,shade*.86,.34)*(1.+.14*(stipple-.5)),density);
                    gloss=.20;
                }
                else
                {
                    c=lerp(c,shade,density);
                    slopes=(coils.gb-.5)*.89*_CurlBlend*density;
                    gloss=.14+lerp(.055*grain,(1.-coils.a)*.29,_CurlBlend);
                    if (doruva) gloss*=scalp?.54:.76;
                    if(studio)
                    {
                        slopes+=half2(.68,.95)*(stubbleNoise(p*260.)-.5);
                        gloss=.08;
                    }
                    if (shapedGroom) gloss*=scalp?.57:.79;
                }
            }
            else if (mat > 8.5)
            {
                half4 portrait=tex2D(_PortraitAtlas,IN.portrait.xy);
                bool iris=mat>10.5 && mat<11.5;
                float2 localUv=float2(frac(IN.portrait.x*4.),frac(IN.portrait.y*4.));
                half bakedCoverage=0.;
                // Brow cards have their own UV island. The skin carries
                // the calibrated photographed brows on the new portraits.
                if (textureBaked && mat>11.5)
                    clip(-1.);
                if (textureBaked && mat<9.5)
                {
                    half4 baked=tex2D(_SquadFaceDetails,portraitTexel(16.5+735.*localUv));
                    bakedCoverage=baked.a;
                    portrait=baked;
                }
                if (textureBaked && iris)
                    portrait=tex2D(_SquadFaceDetails,portraitAccessory(float2(16.5,120.5)+119.*localUv));
                if (doruva && mat<9.5)
                    portrait=tex2D(_DoruvaSkin,IN.portrait.xy*4.-float2(0.,3.));
                if ((mat>9.5 && mat<10.5) || mat>11.5) clip(portrait.a-.37);
                if (doruva && mat>10.5 && mat<11.5)
                    portrait=tex2D(_DoruvaIris,saturate(IN.portrait.xy));
                #ifndef UNITY_COLORSPACE_GAMMA
                    portrait.rgb=LinearToGammaSpace(portrait.rgb);
                #endif
                half4 faceDetail=half4(0,0,0,0);
                if (squadPortrait && !textureBaked && (mat<9.5 || mat>11.5))
                {
                    float tile=_SquadFaceIndex-1.;
                    float2 local=float2(p.x,p.y-.105)/.35+.5;
                    float2 cell=float2(fmod(tile,6.),3.-floor(tile/6.));
                    faceDetail=tex2D(_SquadFaceDetails,(cell+clamp(local,.002,.998))/float2(6.,4.));
                    faceDetail.a*=smoothstep(-.005,.079,p.z);
                    #ifndef UNITY_COLORSPACE_GAMMA
                        faceDetail.rgb=LinearToGammaSpace(faceDetail.rgb);
                    #endif
                    if (mat>11.5)
                        clip(.61-faceDetail.a);
                }
                if (mat<9.5)
                {
                    half3 baseSkin=portrait.rgb;
                    if (squadPortrait && !textureBaked)
                        baseSkin=lerp(c,portrait.rgb,.20);
                    float neckCoverage=doruva?smoothstep(-.106,-.083,p.y):IN.portrait.z;
                    c=lerp(c,baseSkin,neckCoverage);
                    c=lerp(c,faceDetail.rgb,faceDetail.a*.86);
                    half4 pores=DETAIL_SAMPLE(_SkinSurface,float2(p.x+.41*p.z,p.y)*25.);
                    c*=1.+(pores.r-.5)*.12*_SkinBlend;
                    slopes=(pores.gb-.5)*.38*_SkinBlend;
                    float2 facial=float2(abs(p.x),p.y);
                    float front=smoothstep(.018,.068,p.z);
                    half forehead=skinSpot(facial,float2(.025,.174),float2(.051,.046));
                    half nose=skinSpot(facial,float2(.005,.089),float2(.016,.029));
                    half cheek=skinSpot(facial,float2(.063,.084),float2(.028,.029));
                    half ear=skinSpot(facial,float2(.096,.118),float2(.021,.047))*(1.-front);
                    half3 n=normalize(WorldNormalVector(IN,half3(0,0,1)));
                    half3 view=normalize(_WorldSpaceCameraPos-IN.worldPos);
                    half3 light=normalize(_WorldSpaceLightPos0.xyz-IN.worldPos*_WorldSpaceLightPos0.w);
                    half rim=1.-saturate(dot(n,view));
                    scatter=(.018+.025*cheek+.066*ear)*rim*rim*smoothstep(-.12,.75,dot(view,-light));
                    faceFill=.084+.021*cheek+.028*ear;
                    gloss=.19+(1.-pores.a)*.12*_SkinBlend+front*(.044*forehead+.12*nose-.032*cheek);
                    if (textureBaked)
                    {
                        c*=1.+(pores.r-.5)*.14*_SkinBlend*bakedCoverage;
                        slopes+=(pores.gb-.5)*.20*_SkinBlend*bakedCoverage;
                        faceFill*=.79;
                        gloss*=lerp(.77,1.06,nose);
                        if (p.y<.025)
                        {
                            float2 neckUV=float2(atan2(p.x,p.z)*.159154943+.5,saturate((p.y+.126)/.147));
                            half4 neck=tex2D(_SquadFaceDetails,
                                portraitAccessory(float2(8.5,8.5)+neckUV*float2(159.,103.)));
                            #ifndef UNITY_COLORSPACE_GAMMA
                                neck.rgb=LinearToGammaSpace(neck.rgb);
                            #endif
                            float blend=1.-smoothstep(-.054,.025,p.y);
                            half relief=neck.a-.5;
                            neck.rgb*=1.+(pores.r-.5)*.24*_SkinBlend+.13*relief;
                            c=lerp(c,neck.rgb,blend);
                            slopes+=(pores.gb-.5)*.28*_SkinBlend*blend;
                            gloss=lerp(gloss,.24,blend*.58);
                        }
                    }
                    if (doruva)
                    {
                        if (p.y<.004)
                        {
                            float neckU=atan2(p.x,p.z)*.15915494+.5;
                            float neckV=saturate((p.y+.104)/.101);
                            half3 neck=tex2D(_DoruvaNeck,float2(neckU,neckV)).rgb;
                            #ifndef UNITY_COLORSPACE_GAMMA
                                neck=LinearToGammaSpace(neck);
                            #endif
                            float neckWeight=(1.-smoothstep(-.048,.004,p.y))*smoothstep(-.107,-.084,p.y);
                            c=lerp(c,neck,neckWeight);
                        }
                        c*=1.+(pores.r-.5)*.28*_SkinBlend;
                        slopes+=(pores.gb-.5)*.25*_SkinBlend;
                        if (studio)
                        {
                            c=studioFace(p,c,pores.r);
                            gloss+=_StudioSkin.z*(.065+.10*nose+.05*forehead);
                            slopes+=(pores.gb-.5)*.24;
                            faceFill*=.34;
                        }
                        faceFill*=.70;
                        gloss*=lerp(.79,1.07,nose);
                    }
                }
                else
                {
                    c=portrait.rgb;
                    if (iris && !textureBaked)
                    {
                        half warm=smoothstep(.02,.14,c.r-c.g);
                        c*=lerp(half3(.975,.978,1.),half3(.81,1.08,1.045),warm);
                    }
                    gloss=iris ? .62 : .18;
                    if (textureBaked && iris)
                    {
                        float centre=localUv.x+localUv.y<1. ? .301 : .701;
                        float limbus=length(localUv-centre)/.457;
                        o.Occlusion=lerp(.21,.71,smoothstep(.21,.35,limbus));
                        gloss=lerp(.16,.35,smoothstep(.18,.42,limbus));
                    }
                    if (doruva && iris)
                    {
                        float limbus=length(IN.portrait.xy-.5);
                        // Suppress the studio environment reflection over
                        // the pupil and iris while keeping the sclera wet.
                        o.Occlusion=lerp(.04,.46,smoothstep(.22,.34,limbus));
                        gloss=lerp(.04,.16,smoothstep(.22,.39,limbus));
                        c*=lerp(.56,1.,smoothstep(.09,.24,limbus));
                        if (studio)
                        {
                            float2 q=(IN.portrait.xy-_StudioGaze.xy-float2(.5-.048*sign(p.x),.491))*.898;
                            float r=length(q);
                            float pupil=smoothstep(.085,.103,r);
                            half3 colour=_StudioIris.rgb*(.74+.12*textileWave(r*12.));
                            colour*=.85+.24*sin(atan2(q.y,q.x)*73.+r*29.);
                            colour*=1.-.78*smoothstep(.192,.24,r);
                            half3 sclera=lerp(half3(.56,.48,.43),half3(.38,.29,.26),smoothstep(.26,.55,abs(IN.portrait.x-.5)));
                            c=lerp(lerp(half3(.035,.025,.02),colour,pupil),sclera,smoothstep(.232,.25,r));
                            c*=half3(1.02,.96,.93)*(.94-.48*smoothstep(-.065,.13,q.y));
                            c*=1.-.33*smoothstep(.07,.17,abs(q.y));
                            c*=1.-.4*smoothstep(.31,.52,abs(q.x));
                            float2 glint=q-float2(.084,.062);
                            c+=.83*exp(-dot(glint,glint)*948.);
                            gloss=.10;
                        }
                    }
                }
            }
            else if (mat < 2.5)
            {
                half4 fabric=tubeSample(_KnitSurface,p,mat>.5 ? 3. : 4.,mat>.5 ? 3.7 : 7.0,0.);
                if (mat>.5)
                {
                    float front=smoothstep(-.02,.06,p.z);
                    float saddle=p.y+.24*abs(p.x)-.408+.022*min(0.,p.z);
                    float yoke=smoothstep(-.0065,.0065,saddle);
                    half2 print=tubeSample(_ClubPrints,p,2.,1.67,float2(.34,.23)).rg * _PrintBlend;
                    if (mat<1.5)
                    {
                        float stripe=p.x+.066+.025*cos(p.y*6.);
                        float stripeColor=band(stripe,.036)*front;
                        c=lerp(c,half3(.14,.67,.57),stripeColor*.87);
                        c=lerp(c,half3(.73,.86,.67),band(stripe+.036,.0027)*front);
                        float sideRail=band(abs(p.x)-(.126+.16*p.y),.008)*(.46+.54*front);
                        c=lerp(c,half3(.26,.59,.51),sideRail*.60);
                        c=lerp(c,half3(.078,.29,.30),yoke*.71);
                        half contour=print.x*(1.-.72*yoke)*(1.-.40*stripeColor);
                        c=lerp(c,half3(.28,.63,.54),contour*.61);
                    }
                    else
                    {
                        float diagonal=p.y+lerp(-.99,.99,_RefinedKit)*p.x-.260;
                        float sash=band(diagonal,.061)*front;
                        c=lerp(c,half3(.25,.105,.15),sash*.94);
                        float piping=band(diagonal-.069,.004)+band(diagonal+.069,.004);
                        c=lerp(c,half3(.91,.66,.39),piping*front*.84*(1.-_RefinedKit));
                        c=lerp(c,half3(.30,.106,.17),yoke*lerp(.78,.22,_RefinedKit));
                        c*=1.-print.y*lerp(.23,.08,_RefinedKit)*(1.-.67*sash)*(1.-.52*yoke)*(1.-.82*piping*front);
                    }
                    float hemPanel=smoothstep(.115,.173,abs(p.x))*(1.-smoothstep(.347,.39,p.y));
                    float shoulderPanel=yoke*smoothstep(.102,.174,abs(p.x));
                    float eyelet=ventilation(float2(p.x*164.+p.z*138.,p.y*168.));
                    c*=1.-max(hemPanel,shoulderPanel)*(.05+.23*eyelet);
                    float stitch=.58+.42*textileWave((p.x+.54*p.z)*245.);
                    c*=1.-lerp(.18,.042,_RefinedKit)*band(saddle,.0019);
                    c+=lerp(.029,.009,_RefinedKit)*stitch*band(saddle+.0031,.0016);
                }
                float lifted=(fabric.r-.5)*.43;
                c*=1.+lifted*_KnitBlend;
                slopes=(fabric.gb-.5)*.76*_KnitBlend;
                gloss=lerp(gloss,saturate(1.-fabric.a)*.77,_KnitBlend);
                gloss*=lerp(1.,.74,_RefinedKit);
                half number=numberedCloth(p);
                half3 transfer=lerp(half3(.88,.849,.78),half3(.035,.054,.057),_DarkKitNumber);
                c=lerp(c,transfer,number);
                gloss=lerp(gloss,.24,number);
                if (mat > .5)
                {
                    half3 teamLight = mat < 1.5 ? half3(.91,1.04,1.12) : half3(1.13,.90,.83);
                    c *= lerp(half3(1,1,1),teamLight,_MatchBlueHour);
                    gloss *= lerp(1.,.72,_MatchBlueHour);
                }
            }
            else if (mat<3.5 || mat>7.5)
            {
                half4 pores=DETAIL_SAMPLE(_SkinSurface,float2(p.x+.43*p.z,p.y)*20.);
                c*=1.+(pores.r-.5)*.105*_SkinBlend;
                slopes=(pores.gb-.5)*.32*_SkinBlend;
                gloss=.178+(1.-pores.a)*.15*_SkinBlend;
                if (doruva && IN.portrait.z>.5 && mat<3.5)
                {
                    float2 island=float2(IN.portrait.x,(IN.portrait.y+4.-IN.portrait.z)*.25);
                    half4 skin=UNITY_SAMPLE_TEX2D(_DoruvaLimbDetail,island);
                    half thigh=step(2.5,IN.portrait.z);
                    c*=1.+(skin.rgb-.5)*lerp(1.12,1.48,thigh)+(pores.r-.5)*.19*_SkinBlend;
                    slopes+=(pores.gb-.5)*.23*_SkinBlend;
                    half2 relief=half2(UNITY_SAMPLE_TEX2D(_DoruvaLimbDetail,island+float2(_DoruvaLimbDetail_TexelSize.x,0)).a,
                        UNITY_SAMPLE_TEX2D(_DoruvaLimbDetail,island+float2(0,_DoruvaLimbDetail_TexelSize.y)).a)-skin.a;
                    slopes+=relief*lerp(.28,.56,thigh);
                    gloss+=lerp(.14,.23,thigh)*(skin.a-.5);
                }
                else if (_RefinedKit>.5 && IN.portrait.z>.5 && mat<3.5)
                {
                    float tile=_SquadFaceIndex-1.;
                    float2 cell=float2(fmod(tile,6.),3.-floor(tile/6.));
                    float2 limb=clamp(IN.portrait.xy,.019,.981);
                    float2 island=(cell+float2(limb.x,(limb.y+4.-IN.portrait.z)*.25))/float2(6.,4.);
                    half4 skin=UNITY_SAMPLE_TEX2D_SAMPLER(_SquadLimbDetails,_DoruvaLimbDetail,island);
                    c*=1.+(skin.rgb-.5)*.85;
                    half2 relief=half2(
                        UNITY_SAMPLE_TEX2D_SAMPLER(_SquadLimbDetails,_DoruvaLimbDetail,island+float2(1./1536.,0.)).a,
                        UNITY_SAMPLE_TEX2D_SAMPLER(_SquadLimbDetails,_DoruvaLimbDetail,island+float2(0.,1./2048.)).a)-skin.a;
                    slopes+=relief*.30;
                    gloss+=(skin.a-.5)*.15;
                }
                half thin=.20;
                if (mat>7.5)
                {
                    faceFill=.038;
                    float2 face=float2(abs(p.x),p.y);
                    float brow=skinSpot(face,float2(.021,.166),float2(.043,.022));
                    float nose=skinSpot(face,float2(.006,.104),float2(.019,.017));
                    float cheek=skinSpot(face,float2(.048,.098),float2(.028,.022));
                    float front=smoothstep(.030,.080,p.z);
                    gloss+=front*(.098*brow+.12*nose-.037*cheek);
                    thin+=.80*skinSpot(face,float2(.099,.104),float2(.017,.029))*(1.-front)+.36*cheek*front;
                }
                half3 n=normalize(WorldNormalVector(IN,half3(0,0,1)));
                half3 view=normalize(_WorldSpaceCameraPos-IN.worldPos);
                half3 source=normalize(_WorldSpaceLightPos0.xyz-IN.worldPos*_WorldSpaceLightPos0.w);
                half rim=1.-saturate(dot(n,view));
                // Thin skin transmits a little light along illuminated edges.
                half againstLight=smoothstep(.04,.73,dot(view,-source));
                scatter=.035*thin*rim*rim*againstLight;
            }
            else if (mat<4.5)
            {
                float flow=sin(p.z*52.+p.y*21.)*.68+sin(p.x*64.-p.y*55.)*.36;
                float strands=textileWave(p.x*243.+p.z*92.+flow);
                float grain=textileWave(p.y*246.+p.z*185.-flow)*textileWave(p.x*169.-p.z*104.);
                c*=.98+.065*strands*grain+.024*strands;
                gloss=.16+.03*grain;
            }
            else if (mat<5.5)
            {
                half4 leather=DETAIL_SAMPLE(_LeatherSurface,float2(p.x+.5*p.y,p.z)*16.);
                c*=1.+(leather.r-.5)*.24*_LeatherBlend;
                slopes=(leather.gb-.5)*.60*_LeatherBlend;
                gloss=lerp(.24,1.-leather.a,_LeatherBlend)+.064*smoothstep(-.066,-.030,p.y);
            }
            else if (mat<6.5)
            {
                half4 rib=tubeSample(_KnitSurface,p,5.,9.,0.);
                c*=.995+(rib.r-.5)*.26*_KnitBlend;
                slopes=(rib.gb-.5)*.49*_KnitBlend;
                gloss=lerp(.11,(1.-rib.a)*.60,_KnitBlend);
            }
            else gloss=.19;

            if (studio && (abs(mat-9.)<.5 || abs(mat-3.)<.5 || mat>19.5))
                c*=_StudioSkin.x*(1.+_StudioSkin.y*half3(.085,0.,-.13));
            #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
            #endif
            o.Albedo=c*_Color.rgb;
            o.Normal=normalize(half3(slopes,1.));
            o.Emission=o.Albedo*(faceFill+scatter*half3(1.,.47,.31));
            if (_MatchRealisticDaylight > .5)
            {
                half up=WorldNormalVector(IN,o.Normal).y;
                o.Emission+=o.Albedo*lerp(half3(.075,.082,.052),half3(.16,.19,.24),.5+.5*up);
            }
            o.Smoothness=gloss;
            o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
