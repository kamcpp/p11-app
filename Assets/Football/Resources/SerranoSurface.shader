Shader "FootballPrompt/Serrano"
{
    Properties
    {
        _ShortsLoad ("Cloth motion",Vector)=(0,0,0,0)
        _LowerKit ("Shorts and knees",2D)="white"{}
        _Arm ("Arm and hand",2D)="white"{}
        _Dermis ("Registered facial detail",2D)="white"{}
        _Sheet ("Front and side",2D)="white"{}
        _Skull ("Cranium",2D)="white"{}
        _Kit ("Uniform",2D)="white"{}
        _Jersey ("Pinstripe knit",2D)="white"{}
        _SquadNumerals ("Squad numerals",2D)="black"{}
        _ClubCrest ("Chest embroidery",2D)="black"{}
        _TrainingBib ("Training bib",Float)=0
        _Coach ("Staff tracksuit",Float)=0
        _Identity ("Generation, hair, beard, hairline",Vector)=(0,0,0,0)
        _SkinBalance ("Pigment and freckles",Vector)=(1,1,1,0)
        _SocketFit ("Iris aspect",Vector)=(0,0,1,1)
        _SourceIds ("Library IDs",Vector)=(0,0,0,0)
        _Portrait0 ("Portrait 0",2D)="white"{}
        _Relief0 ("Local scale 0",Vector)=(1,1,1,1)
        _Mark0 ("Face landmarks 0",Vector)=(0,0,0,0)
        _Span0 ("Feature widths 0",Vector)=(0,0,0,0)
        _Center0 ("Centerline 0",Vector)=(0,0,0,0)
        _Tone0 ("Midtone 0",Vector)=(1,1,1,1)
        _Portrait1 ("Portrait 1",2D)="white"{}
        _Relief1 ("Local scale 1",Vector)=(1,1,1,1)
        _Mark1 ("Face landmarks 1",Vector)=(0,0,0,0)
        _Span1 ("Feature widths 1",Vector)=(0,0,0,0)
        _Center1 ("Centerline 1",Vector)=(0,0,0,0)
        _Tone1 ("Midtone 1",Vector)=(1,1,1,1)
        _Portrait2 ("Portrait 2",2D)="white"{}
        _Relief2 ("Local scale 2",Vector)=(1,1,1,1)
        _Mark2 ("Face landmarks 2",Vector)=(0,0,0,0)
        _Span2 ("Feature widths 2",Vector)=(0,0,0,0)
        _Center2 ("Centerline 2",Vector)=(0,0,0,0)
        _Tone2 ("Midtone 2",Vector)=(1,1,1,1)
        _HeadForms ("Registered heads A-D",2D)="white"{}
        _SkullMix ("Cranium and cheek blend",Vector)=(0,0,0,0)
        _NoseMix ("Nasal blend",Vector)=(0,0,0,0)
        _OrbitMix ("Eye and brow blend",Vector)=(0,0,0,0)
        _LipMix ("Mouth and jaw blend",Vector)=(0,0,0,0)
        _BrowShape ("Arch, prominence, part, tilt",Vector)=(0,0,0,0)
        _SquadKit ("Number and keeper",Vector)=(0,0,0,0)
        _StudioSkin ("Skin",Vector)=(1,0,0,0)
        _StudioIris ("Eyes",Vector)=(.4,.32,.18,0)
        _StudioGaze ("Look",Vector)=(0,0,0,0)
        _StudioHair ("Hair",Vector)=(.14,.095,.07,1)
        _Boot ("Upper",Vector)=(1,1,1,1)
        _Accent ("Studs",Vector)=(1,.4,.05,1)
    }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        Cull Off
        CGPROGRAM
        #pragma surface surf Serrano fullforwardshadows addshadow vertex:vert exclude_path:deferred
        #pragma target 3.5
        struct Input { float4 part; float3 worldPos; float3 worldNormal; };
        sampler2D _SquadNumerals;
        sampler2D _ClubCrest;
        half _TrainingBib, _Coach, _MatchRealisticDaylight;
        sampler2D _HeadForms;
        sampler2D _Portrait0,_Portrait1,_Portrait2;
        float4 _SocketFit,_SourceIds,_Mark0,_Mark1,_Mark2,_Span0,_Span1,_Span2;
        float4 _Relief0,_Relief1,_Relief2;
        float4 _Center0,_Center1,_Center2,_Tone0,_Tone1,_Tone2;
        float4 _OrbitMix,_LipMix,_SkullMix,_NoseMix;
        float4 _SquadKit,_Identity,_SkinBalance,_BrowShape;
        sampler2D _Sheet,_Skull,_Kit,_Jersey,_Dermis,_Arm,_LowerKit;
        float4 _ShortsLoad,_StudioSkin,_StudioHair,_StudioIris,_StudioGaze,_Boot,_Accent;
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.part=v.texcoord;
        }
        float3 gammaSample(sampler2D source,float2 uv)
        {
            half3 c=tex2D(source,float2(uv.x,1-uv.y)).rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            c=LinearToGammaSpace(c);
            #endif
            return c;
        }
        float3 sheet(float x,float y){return gammaSample(_Sheet,float2(x/1536.,y/1024.));}
        float3 skull(float x,float y){return gammaSample(_Skull,float2(x,y)/1254.);}
        float3 kit(float x,float y){return gammaSample(_Kit,float2(x/1774.,y/887.));}
        float3 dermis(float2 px) {return gammaSample(_Dermis,px/float2(1085.,1450.));}
        // Register the higher-resolution source to the original bind-space
        // landmarks. Keep the nose, eyelids and mouth on their own geometry.
        float2 detailPixel(float2 p)
        {
            float y=p.y;
            float v=616.+2.52*(y-376.)-.286*max(0.,y-465.);
            v+=7.*exp(-pow(abs(y-341.)*.036,2.))-.16*max(0.,205.-y);
            v+=2.*smoothstep(471.,535.,y);
            float u=548.+21.*smoothstep(219.,384.,y)+6.*smoothstep(422.,540.,y);
            float width=2.455-.078*smoothstep(535.,657.,y);
            float edge=smoothstep(88.,151.,abs(p.x));
            u-=p.x*width+edge*19.*smoothstep(238.,361.,y);
            return float2(u,v);
        }
        float seed(float3 p)
        {
            p=frac(p*.1031); p+=dot(p,p.zyx+31.71);
            return frac((p.x+p.y)*p.z);
        }
        float noise(float3 p)
        {
            float3 a=floor(p),f=frac(p);
            f=f*f*(3-2*f);
            float2 u=float2(0,1);
            float c=lerp(lerp(seed(a),seed(a+u.yxx),f.x),lerp(seed(a+u.xyx),seed(a+u.yyx),f.x),f.y);
            float d=lerp(lerp(seed(a+u.xxy),seed(a+u.yxy),f.x),lerp(seed(a+u.xyy),seed(a+1),f.x),f.y);
            return lerp(lerp(c,d,f.z),.5,smoothstep(.55,1.8,length(fwidth(p))));
        }
        float wave(float t){return sin(6.283185*t)*(1-smoothstep(.23,.66,fwidth(t)));}
        float gauss(float x,float r){return exp(-x*x/(r*r));}
        // Keep small-scale relief in world space so skinned vertices do not
        // require a second tangent basis for each projection.
        struct SerranoOutput
        {
            half3 Albedo, Normal, Emission;
            half Specular, Gloss, Alpha;
            half3 relief;
            half3 strand;
            half transmission;
        };
        half4 LightingSerrano(SerranoOutput s,half3 L,half3 V,half atten)
        {
            half3 n=normalize(s.Normal+s.relief);
            half nl=dot(n,L), nv=saturate(dot(n,V));
            half nh=saturate(dot(n,normalize(L+V)));
            half3 diffuse=saturate(nl);
            half3 spec=0;
            if(s.Specular>1.5)
            {
                // Reflection follows the fibre even as the head rotates.
                half tangent=dot(s.strand,normalize(L+V));
                half grazing=saturate(1.-tangent*tangent);
                diffuse=.29+.38*abs(nl);
                spec=s.Gloss*(.020*pow(grazing,14.)+.026*pow(grazing,74.));
            }
            else if(s.Specular>.9)
            {
                // A broad reflected sky and a tighter corneal highlight.
                diffuse=.26+.53*saturate(nl);
                spec=s.Gloss*(.025*pow(nh,34.)+.52*pow(nh,670.));
            }
            else if(s.Specular>.6)
            {
                // Wrap the red channel further into shadow than blue. The
                // broad dry lobe and oil film share the same light visibility.
                half3 wrap=half3(.76,.57,.45);
                half baseLight=dot(normalize(s.Normal),L);
                half3 scattered=saturate((baseLight+wrap)/(1.+wrap));
                diffuse=.855*lerp(saturate(nl),scattered,half3(.85,.70,.58));
                half fresnel=.97+1.6*pow(1.-nv,4.);
                spec=s.Gloss*fresnel*(.53*pow(nh,32.)+.73*pow(nh,133.))*saturate(2.5*nl);
                // Transmission is strongest in the thin helix and nostril rim.
                diffuse+=half3(.58,.154,.064)*s.transmission*saturate(-baseLight)*saturate(-dot(L,V));
            }
            else if(s.Specular>.3)
            {
                diffuse=.91*saturate((nl+.14)/1.14);
                spec=s.Gloss*(.035*pow(1.-nv,3.)+.0032*pow(nh,9.))*saturate(2.*nl);
            }
            return half4((s.Albedo*diffuse+spec)*_LightColor0.rgb*atten,s.Alpha);
        }
        float3 skinTone(float3 c)
        {
            if(_Identity.x>.5) c*=_SkinBalance.rgb;
            return c*_StudioSkin.x*(1+_StudioSkin.y*float3(.074,0,-.099));
        }
        // Map the bind-space eye centres, alar folds, mouth corners
        // and chin onto each neutral plate independently before mixing.
        float3 headPlate(float2 uv,float4 centre,float4 scale,float3 midtone)
        {
            float x=abs(uv.x),y=uv.y;
            float dx=scale.x+(scale.y-scale.x)*smoothstep(396.,461.,y)
                +(scale.z-scale.y)*smoothstep(471.,524.,y);
            dx=lerp(dx,scale.w,smoothstep(42.,132.,x));
            float py=centre.y+(y-376.)*.91;
            py+=max(y-376.,0.)*((centre.z-centre.y)/91.-.91);
            py+=max(y-467.,0.)*((centre.w-centre.z)/65.-(centre.z-centre.y)/91.);
            py+=max(y-532.,0.)*(.92-(centre.w-centre.z)/65.);
            float2 px=float2(centre.x-uv.x*dx,py);
            float3 plate=gammaSample(_HeadForms,px/float2(1187.,1325.));
            float3 ratio=clamp(plate/midtone,.19,1.48);
            // Compress broad highlights already present in the portrait. Unity
            // supplies the moving highlights from surface normals and lights.
            return min(ratio,1.)+.48*max(ratio-1.,0.);
        }

        // PlayerLibrary.Original repeats the same source in all three slots.
        // Mixed squads using Nico as one donor retain the shared calibration.
        bool nicoOriginal() { return all(_SourceIds.xyz==float3(1.,1.,1.)); }

        // Register each original in its own tile. All offsets are normalized
        // to 1000 units per tile so reference resolutions can vary.
        float3 originalDetail(sampler2D tex,float2 p,float4 mark,float4 mid,float4 span,float4 tone,float4 relief)
        {
            float y=p.y,x=abs(p.x);
            float e=smoothstep(399.,457.,y),n=smoothstep(471.,523.,y);
            float centre=lerp(lerp(mark.x,mid.x,e),mid.y,n);
            float width=lerp(lerp(span.x,span.y,e),span.z,n);
            width=lerp(width,span.w,smoothstep(39.,120.,x));
            float a=(mark.z-mark.y)/91.,b=(mark.w-mark.z)/65.,c=(mid.z-mark.w)/128.;
            float py=mark.y+1.79*(y-376.)+max(0.,y-376.)*(a-1.79)
                +max(0.,y-467.)*(b-a)+max(0.,y-532.)*(c-b);
            float2 tile=float2(fmod(mid.w,2.),floor(.5*mid.w));
            // Normalize the inner/outer corners separately from the interocular span.
            // Skin samples stop on the lid side of the lashes, even during blinks.
            float d=x-67.,v=y-376.;
            float eye=(1.-smoothstep(27.,48.,abs(d)))*(1.-smoothstep(19.,46.,abs(v)));
            float u=lerp(p.x*width,sign(p.x)*(67.*span.x+d*relief.x),eye);
            float ey=mark.y+v*clamp(relief.y,1.68,2.1);
            ey+=sign(v)*5.*(1.-smoothstep(12.,27.,abs(v)));
            py=lerp(py,ey,eye);
            // Move the photographed brow with the fitted ridge, clear of the eyelid.
            py+=tone.w*gauss(v+35.,18.)*(1.-smoothstep(41.,74.,abs(d)));
            if(nicoOriginal())
            {
                // Fit the thick inner brow to the upper orbital rim, and keep
                // the dark lower fold close to the fitted lid margin.
                py-=6.*gauss(v+25.,16.)*gauss(d+8.,51.);
                py+=3.*gauss(v-17.,12.)*gauss(d,38.);
            }
            float lip=(1.-smoothstep(36.,65.,x))*(1.-smoothstep(14.,65.,abs(y-532.)));
            float splitY=532.+4.*gauss(x-54.,18.)-1.4*gauss(x-20.,13.);
            // Normalize the inner lip contour while retaining the two corners.
            float dy=y-splitY;
            float lowerDepth=clamp(12.+.224*relief.w,17.,29.);
            float vLip=mark.w+dy*clamp(relief.z/19.,1.4,2.52);
            if(dy>=0.)
            {
                float actual=clamp(relief.w,32.,79.);
                float depth=min(dy,lowerDepth);
                vLip=mark.w+actual*depth/lowerDepth
                    +(mid.z-mark.w-actual)*max(0.,dy-lowerDepth)/(128.-lowerDepth);
            }
            // Keep the contour monotonic when the lower lip is deep.
            py=lerp(py,vLip,(1.-smoothstep(42.,66.,x))*smoothstep(492.,519.,y)*.78);
            float2 local=clamp(float2(centre-u,py)*.001,.025,.975);
            float2 atlas=.5*(tile+local);
            float3 photo=gammaSample(tex,atlas);
            // Recover pores and brow hairs lost to the low-frequency blend.
            float3 soft=tex2Dbias(tex,float4(atlas.x,1.-atlas.y,0.,1.8)).rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            soft=LinearToGammaSpace(soft);
            #endif
            float amount=(_SourceIds.x==_SourceIds.y?.43:.32);
            photo+=amount*clamp(photo-soft,-.083,.083);
            float3 ratio=clamp(photo/max(tone.rgb,.12),.14,1.56+lip*.62);
            // Source lights can be cooler than the skin. Retain the luminance
            // detail but reduce their colour cast, especially on the forehead.
            float diffuse=dot(ratio,float3(.48,.37,.15));
            float skin=(1.-smoothstep(278.,324.,y))+smoothstep(65.,108.,x);
            ratio=lerp(ratio,diffuse.xxx,.045+.47*saturate(skin));
            return min(ratio,1.)+.76*max(0.,ratio-1.);
        }

        float3 headDetail(float2 uv)
        {
            float x=abs(uv.x),y=uv.y;
            float4 w=lerp(_SkullMix,_OrbitMix,
                smoothstep(271.,330.,y)*(1.-smoothstep(392.,435.,y)));
            w=lerp(w,_NoseMix,(1.-smoothstep(38.,80.,x))*
                smoothstep(361.,414.,y)*(1.-smoothstep(475.,507.,y)));
            w=lerp(w,_LipMix,smoothstep(475.,517.,y));
            if(_SourceIds.x>.5)
            {
                // One face supplies continuous skin, pores and undertones.
                // Transfer contrast at the donor's features without importing
                // its studio lighting into a different complexion.
                float3 baseSkin=originalDetail(_Portrait0,uv,_Mark0,_Center0,_Span0,_Tone0,_Relief0);
                if(_SourceIds.x==_SourceIds.y) return baseSkin;
                float3 second=originalDetail(_Portrait1,uv,_Mark1,_Center1,_Span1,_Tone1,_Relief1);
                float3 third=originalDetail(_Portrait2,uv,_Mark2,_Center2,_Span2,_Tone2,_Relief2);
                float3 donor=(second*w.y+third*w.z)/max(w.y+w.z,.001);
                float3 luma=float3(.38,.47,.15);
                float primary=dot(baseSkin,luma), grey=dot(donor,luma);
                float brow=gauss(x-68.,52.)*gauss(y-343.,22.);
                float eye=gauss(x-67.,42.)*gauss(y-380.,26.);
                float nostril=gauss(x-22.,24.)*gauss(y-464.,17.);
                float lip=gauss(x,55.)*gauss(y-532.,23.);
                float strength=saturate(.07+.80*brow+.44*eye+.91*nostril+.61*lip);
                float transfer=strength*(1.-w.x);
                float value=lerp(primary,clamp(grey,.18,1.12),transfer);
                float3 chroma=baseSkin-primary;
                chroma=lerp(chroma,clamp(donor-grey,-.12,.12),.31*transfer);
                return max(.10,value+chroma);
            }
            return w.x*headPlate(uv,float4(302,216,324,385),float4(.97,1.07,1.01,.92),float3(.75,.55,.44))
                 + w.y*headPlate(uv,float4(893,221,311,377),float4(1.02,1.01,1.12,1.),float3(.79,.58,.46))
                 + w.z*headPlate(uv,float4(306,897,978,1057),float4(1.09,1.36,1.22,.97),float3(.57,.395,.32))
                 + w.w*headPlate(uv,float4(894,892,992,1054),float4(1.03,.96,.96,.95),float3(.88,.68,.57));
        }
        float3 face(float3 p,out float gloss,out float height)
        {
            float x=abs(p.x),y=p.y,z=p.z;
            float3 baseTone=float3(.705,.493,.385);
            float grain=noise(p*.92),stubble=noise(p*1.52);
            // Matched projections use bind coordinates. No view-dependent texture switching.
            float3 front=sheet(489-p.x*.992,clamp(y,147.,648.));
            float2 px=detailPixel(p.xy);
            float3 scan=dermis(px);
            float maskDetail=smoothstep(105.,180.,z)*(1.-smoothstep(131.,154.,x));
            maskDetail*=smoothstep(152.,208.,y)*(1.-smoothstep(610.,653.,y));
            float3 side=sheet(clamp(1250+z,1134.,1524.),clamp(367.+(y-376.)*.905,170.,581.));
            float3 clean=skull(328.-p.x*.87,clamp(213.+(y-376.)*.85,25.,433.));
            float3 cleanSide=skull(clamp(874.+z*.91,771.,1136.),clamp(207.+(y-376.)*.86,26.,412.));
            float d=x-67.;
            float eye=1.-smoothstep(.72,1.31,length(float2(d/32.,(y-376.)/10.7)));
            float bearded=smoothstep(471.,509.,y)+smoothstep(80.,128.,x)*smoothstep(400.,480.,y);
            bearded=saturate(bearded)*(1.-gauss(y-533.,16.)*gauss(x,53.));
            float shave=(1.-_StudioSkin.w)*bearded;
            if(_Identity.x>.5 && _Identity.z>1.5) shave=bearded;
            float protectEye=gauss(d,38.)*gauss(y-376.,13.);
            float protectLip=gauss(y-533.,15.)*gauss(x,60.);
            float protectNose=gauss(x,49.)*gauss(y-466.,23.);
            float blend=maskDetail*(.76-.42*protectEye-.51*protectLip-.55*protectNose);
            front=lerp(front,scan,blend);
            front=lerp(front,clean,shave);
            side=lerp(side,cleanSide,shave);
            // Fill the extreme sides of the skull from a quiet patch of skin
            // before introducing the fade. Keep the ear on its own surface.
            float3 temple=lerp(baseTone,side,smoothstep(17.,85.,z));
            float3 templeHair=sheet(1276.+z*.78,clamp(367.+(y-376.)*.91,193.,359.));
            if(_StudioHair.w>.5 && _StudioHair.w<1.5)
                temple=lerp(temple,templeHair,(1.-smoothstep(347.,393.,y))*(1.-smoothstep(105.,148.,z)));
            float useFront=smoothstep(85.,166.,z);
            useFront=max(useFront,(1.-smoothstep(87.,123.,x))*smoothstep(100.,180.,z));
            float3 c=lerp(temple,front,useFront);
            c*=1.-.052*gauss(x-110.,39.)*gauss(y-418.,59.)*smoothstep(112.,160.,z);

            c=lerp(c,baseTone*.74,eye*smoothstep(110.,155.,z));
            float crown=1.-smoothstep(211.,243.,y);
            float fade=1.-smoothstep(207.,382.,y);
            float hairline=lerp(438.,235.,smoothstep(-85.,163.,z));
            hairline-=23.*smoothstep(80.,165.,z)*smoothstep(98.,157.,x);
            float hair=1.-smoothstep(hairline-38.,hairline+46.,y+grain*7.);
            float strands=wave(.85*p.x+.47*p.z+.19*y+grain*.32);
            float3 roots=sheet(490.+p.x*.59,196.+19.*sin(.024*y+.012*z)+p.z*.028);
            float3 tint=_StudioHair.rgb*(.33+.52*grain+.41*stubble+.14*strands)+roots*.37;
            if(_StudioHair.w>1.5)
            {
                c=lerp(c,lerp(cleanSide,clean,useFront),saturate(hair*2.7+.3*fade));
                c=lerp(c,baseTone*(.88+.20*grain+.03*stubble),max(1.-smoothstep(196.,275.,y),hair*(1-useFront)));
            }
            else
            {
                float mask=max(hair*(1.-smoothstep(82.,151.,z)),crown*(1.-smoothstep(130.,185.,z)));
                mask=max(mask,1.-smoothstep(160.,183.,y));
                if(_StudioHair.w>.5)
                    mask*=1.-.94*smoothstep(195.,271.,y)*(1.-smoothstep(319.,377.,y))*smoothstep(-80.,6.,z);
                if(_StudioHair.w<.5)
                {
                    mask=max(mask,max(hair,(1.-smoothstep(224.,305.,y))*(1.-smoothstep(75.,173.,z))));
                    float grouping=noise(.24*p);
                    tint*=.54+.8*grouping+.25*wave(.057*x+.045*y+.64*grouping);
                }
                c=lerp(c,lerp(baseTone*.74,tint,saturate(.14+1.01*fade)),mask);
                float pigment=1.-smoothstep(.11,.37,c.r);
                c=lerp(c,c*_StudioHair.rgb/float3(.14,.099,.075),saturate(pigment*(hair+bearded))*(1-mask));
            }
            // Blend a rear crop of his own fade into the occipital area.
            float3 rear=skull(909.+.466*p.x,645.+.866*(y-150.));
            if(_StudioHair.w<1.5)
            {
                rear*=lerp(float3(1.,1.,1.),_StudioHair.rgb/float3(.14,.099,.075),1.-smoothstep(.15,.55,rear.r));
                c=lerp(c,rear,(.77+.21*smoothstep(321.,425.,y))*smoothstep(-6.,102.,-z)*smoothstep(152.,238.,y));
            }
            float chin=smoothstep(612.,659.,y);
            c=lerp(c,lerp(baseTone*.74,tint+.081*grain,_StudioSkin.w),chin*.79);
            float orbit=smoothstep(155.,183.,z);
            float rim=pow(saturate(1.-d*d/1024.),.83);
            float corner=5.1*gauss(d-31.,14.)+3.3*gauss(d+30.,8.)+.38*sign(p.x);
            float upper=376.+corner+rim*(-8.35+.124*d+.51*sign(p.x));
            float lower=376.+corner+rim*(9.8+.038*d);
            float band=orbit*smoothstep(0.,.31,rim);
            float lashLine=gauss(y-upper,2.7)*band;
            float water=gauss(y-lower,1.87)*band;
            float crease=gauss(y-upper+7.,1.48)*band;
            float socket=gauss(d,38.)*gauss(y-376.,13.)*orbit;
            c=lerp(c,float3(.60,.358,.29),.43*socket);
            c*=1.-.13*socket-.23*crease;
            c=lerp(c,float3(.128,.073,.06),.92*lashLine);
            c=lerp(c,float3(.715,.479,.445),.74*water);
            float pores=noise(p*1.39)-.5;
            float pores2=noise(p*.48)-.5;
            c*=1.+.080*pores+.073*(grain-.5)+.058*pores2;
            float3 detail=sheet(489.-p.x*.992,clamp(y,147.,648.));
            float3 localMean=.25*(sheet(490.6-p.x*.992,y)+sheet(487.4-p.x*.992,y)+
                                   sheet(489.-p.x*.992,y+1.6)+sheet(489.-p.x*.992,y-1.6));
            float3 microMean=.25*(dermis(px+float2(1.48,0.))+dermis(px-float2(1.48,0.))+
                dermis(px+float2(0.,1.48))+dermis(px-float2(0.,1.48)));
            float3 residual=lerp(detail-localMean,scan-microMean,maskDetail);
            float zone=useFront*(1.-saturate(shave+eye+socket+hair));
            c+=.37*residual*zone;
            float poreField=dot(residual,float3(.26,.64,.10))*zone;
            height=.00037*clamp(poreField,-.14,.14)+.000043*pores+
                .000033*(grain-.5)+.000041*pores2;
            c*=1.-.074*gauss(y-597.,54.)*smoothstep(80.,160.,z)*_StudioSkin.w;
            // Lower the baked contrast of the sheet under the brow and on
            // the nose, leaving freckles and beard growth in place.
            float flesh=smoothstep(.22,.55,c.r);
            c=lerp(c,c*.86+float3(.083,.059,.045),flesh);
            float nose=gauss(x,37.)*gauss(y-445.,55.)*orbit;
            float lips=gauss(x,51.)*gauss(y-540.,14.)*orbit;
            float cheek=gauss(x-88.,48.)*gauss(y-429.,53.)*orbit;
            float red=cheek*(.48+noise(p*.064))+.52*nose;
            c*=1.+float3(.017,-.019,-.021)*red;
            c*=1.+.037*gauss(y-349.,32.)*gauss(x-72.,43.)*orbit;
            float oil=.23+.86*nose+.49*gauss(y-293.,46.)+.67*lips+.30*cheek;
            float roughness=saturate(.34+.68*grain+pores2*.73+6.*poreField);
            gloss=(.043+.132*_StudioSkin.z)*oil*(.42+.91*roughness)*(1.-.91*hair)*flesh+.083*water;
            c*=1.-.050*orbit*gauss(y-300.,80.);
            c*=1.-.042*orbit*gauss(y-531.,11.)*gauss(x,62.);
            float beardEdge=smoothstep(497.,603.,y)*smoothstep(86.,150.,x);
            c*=1.+.118*beardEdge*_StudioSkin.w;
            if(_Identity.x>.5)
            {
                // Preserve fine skin detail but separate the source portrait's
                // brows, facial hair and crop from the player's pigment.
                float browY=346.-(4.+_BrowShape.x*3.)*gauss(d-15.,28.)+.054*d
                    +.93*(grain-.5)+.46*sign(p.x);
                bool blended=dot(_OrbitMix,float4(1.,1.,1.,1.))>.5;
                float browWidth=6.2+1.9*_BrowShape.y;
                if(blended)
                {
                    // Use the common skin map only for fine texture. Build the
                    // colour and occlusion from the four registered plates.
                    float variation=noise(p*.072+_OrbitMix.xyz*15.)-.5;
                    float sockets=orbit*gauss(d,43.)*gauss(y-371.,24.);
                    float nostril=gauss(x-24.,8.)*gauss(y-467.,4.7)*orbit;
                    float root=gauss(x,39.)*gauss(y-470.,8.)*orbit;
                    float trough=gauss(y-400.-.085*d,7.)*gauss(d,29.)*orbit;
                    float lipLine=532.+4.*gauss(x-54.,18.)-1.4*gauss(x-20.,13.);
                    float cupid=gauss(x-14.,12.);
                    float lipMask=(1.-smoothstep(43.,62.,x))*orbit;
                    float vermilion=(gauss(y-lipLine+7.+3.*cupid,7.)+
                        gauss(y-lipLine-8.,9.))*lipMask;
                    float seam=gauss(y-lipLine,2.4)*lipMask;
                    c=baseTone*(.97+.087*pores+.073*(grain-.5)+.058*pores2+.033*variation);
                    c+=clamp(residual,-.12,.12)*zone*.26;
                    c*=1.+float3(.02,-.038,-.023)*red;
                    c*=1.-.24*sockets-.11*trough-.13*root-.13*crease-.07*gauss(y-563.,10.)*lipMask;
                    c*=1.-.77*lashLine-.51*nostril;
                    c=lerp(c,baseTone*float3(.93,.68,.78),saturate(vermilion)*dot(_LipMix,float4(.64,.73,.96,.85)));
                    c*=1.-.49*seam-.20*gauss(x-54.,6.)*gauss(y-536.,6.)*orbit;
                    c=lerp(c,float3(.715,.479,.445),.58*water);
                    float shadow=saturate(bearded)*smoothstep(6.,100.,z)*smoothstep(492.,595.,y+.31*x);
                    // Recolour in relative space to keep complexion independent of
                    // the source. Never project a photographed iris onto a lid.
                    float ocular=(1.-smoothstep(29.,46.,abs(d)))*(1.-smoothstep(12.,23.,abs(y-376.)));
                    float fit=smoothstep(81.,164.,z)*(1.-smoothstep(103.,141.,x))
                        *smoothstep(217.,293.,y)*(1.-smoothstep(584.,646.,y));
                    float3 plate=headDetail(p.xy);
                    float browBand=gauss(y-342.,22.)*gauss(d,47.);
                    plate=lerp(plate,dot(plate,float3(.51,.32,.17)).xxx,.74*browBand);
                    float influence=fit*(1.-ocular)*(.77-.27*vermilion-.19*root);
                    if(_SourceIds.x>.5)
                    {
                        float lidRadius=length(float2(d/34.,(y-376.)/10.));
                        float safeLid=1.-smoothstep(.97,1.84,lidRadius);
                        float temple=smoothstep(39.,147.,z)*(1.-smoothstep(109.,152.,x));
                        fit=temple*smoothstep(195.,269.,y)*(1.-smoothstep(607.,656.,y));
                        influence=fit*(1.-safeLid)*(.99-.027*vermilion-.065*root);
                    }
                    float3 mapped=baseTone*plate*(.97+.069*pores+.062*(grain-.5)+.058*pores2);
                    c=lerp(c,mapped,influence);
                    // Keep the lid crease, mouth corners and whisker shadow
                    // continuous where two neighbouring regions meet.
                    float canthus=gauss(abs(d)-31.,5.)*gauss(y-380.,3.)*orbit;
                    float lipCorner=gauss(x-53.,8.)*gauss(y-536.,5.)*orbit;
                    if(_SourceIds.x<.5) c*=1.-.066*trough-.065*sockets-.064*gauss(y-563.,10.)*lipMask
                        -.16*canthus-.19*lipCorner-.12*seam;
                    if(_SourceIds.x>.5)
                    {
                        float orbitalFold=gauss(y-359.-d*.05,2.45)*gauss(d,29.)*orbit;
                        float lash=gauss(y-376.+rim*(9.45-.071*d)-corner*.58,2.)*band;
                        c*=1.-.041*orbitalFold-.17*lash-.016*trough;
                        float beardMask=shadow*(1.-saturate(vermilion))*(1.-smoothstep(125.,147.,x));
                        float follicle=smoothstep(.64,.89,noise(p*.93+.7*pores));
                        c*=1.-beardMask*(_StudioSkin.w*.42*follicle+.11*(1.-grain));
                        // Keep source-specific lip pigment and brows. A repeated
                        // painted crease makes different eyelids read alike.
                        c*=1.-.05*socket-.012*nose-.13*canthus-.063*seam;
                        float roll=gauss(y-546.,14.)*gauss(x,50.)*orbit;
                        c*=1.+float3(.068,-.006,.028)*vermilion;
                        // Retain the registered pigment and lip contour across skin tones.
                        c*=1.+float3(.018,-.033,-.014)*roll;
                        c*=1.-.043*gauss(y-533.,2.5)*gauss(x,47.)*orbit;
                        c*=1.+float3(-.018,-.064,-.096)*(1.-fit)*vermilion;
                        c*=1.+float3(-.023,-.019,-.009)*fit;
                        if(nicoOriginal())
                        {
                            float socketShade=gauss(d+11.,38.)*gauss(y-365.,18.)*orbit;
                            float lowerLip=gauss(y-546.,13.)*gauss(x,41.)*orbit;
                            float midFace=gauss(y-484.,102.)*gauss(x,119.)*orbit;
                            c*=1.+float3(.074,.117,.086)*midFace-.25*socketShade;
                            // Ease the contrast of the registered cheek and lower
                            // lid where the sculpt already casts a soft shadow.
                            float pad=gauss(x-96.,45.)*gauss(y-452.,65.)*orbit;
                            float lid=gauss(d,38.)*gauss(y-397.,13.)*orbit;
                            c=lerp(c,baseTone*(.96+.06*pores),.20*pad+.11*lid);
                            oil*=1.-.30*pad;
                            c*=1.+float3(.015,.056,.075)*lowerLip;
                            c*=1.+.105*gauss(x-46.,29.)*gauss(y-477.,30.)*orbit;
                        }
                        // Library heads share the same UVs around the cavity,
                        // even when different sources supply the bridge and eyes.
                        {
                            float2 naris=float2((x-24.)/12.,(y-467.+.23*(x-24.))/5.);
                            float hollow=(1.-smoothstep(.42,1.26,length(naris)))*orbit;
                            float alarCrease=gauss(x-46.,5.)*gauss(y-460.,13.)*orbit;
                            c*=1.-.77*hollow-.13*alarCrease;
                            oil*=1.-.94*hollow;
                            float lidFold=gauss(y-362.-.008*d*d,6.)*gauss(d-5.,32.)*orbit;
                            c*=1.-.23*lidFold;
                        }
                        if(_SourceIds.x!=_SourceIds.y)
                        {
                            c*=1.-.055*seam-.022*sockets;
                            c*=1.+float3(.008,-.052,-.026)*saturate(vermilion);
                            c+=baseTone*(.013*pores+.013*pores2)*fit;
                        }
                    }
                    if(abs(_Identity.z-1.)<.5) c*=1.-shadow*_StudioSkin.w*(.28+.32*stubble);
                    c+=clamp(residual,-.07,.07)*zone*.28;
                    c*=1.+float3(.014,-.017,-.021)*red;
                    if(_SourceIds.x>.5)
                    {
                        float poresMask=(1.-ocular)*fit;
                        float lateral=smoothstep(95.,155.,x)*smoothstep(-52.,43.,z)
                            *smoothstep(281.,364.,y)*(1.-smoothstep(575.,640.,y));
                        float2 templePx=float2(518.+(z-76.)*1.41,728.+(y-424.)*1.43);
                        float3 templeDelta=dermis(templePx)-dermis(templePx+float2(2.7,1.6));
                        c+=clamp(templeDelta,-.091,.091)*.52*lateral;
                        c*=1.+lateral*(.062*(noise(.31*p)-.5)+.095*(noise(.078*p)-.5));
                        c+=clamp(scan-microMean,-.11,.11)*.36*poresMask;
                        height+=.000094*dot(plate-1.,float3(.28,.61,.11))*poresMask;
                    }
                    browY+=dot(_OrbitMix,float4(-3.,4.,-5.,1.))
                        +d*dot(_OrbitMix,float4(.056,-.10,.018,-.068));
                    browWidth+=dot(_OrbitMix,float4(1.35,.8,-1.2,-.44));
                    gloss=(.043+.132*_StudioSkin.z)*oil*(.42+.91*roughness)+.083*water;
                }
                else
                {
                    float clearBrow=gauss(y-343.,15.)*gauss(d,54.)*orbit;
                    c=lerp(c,baseTone*(.77+.22*grain),.82*clearBrow);
                }
                float arch=gauss(y-browY,browWidth)*gauss(d,36.)*orbit;
                if(blended)
                {
                    float stroke=wave(.31*x+.13*y+.21*noise(p*.23));
                    arch*=(_SourceIds.x>.5?.064:dot(_OrbitMix,float4(.36,.86,.71,.62)))*(.97+.18*stroke);
                    if(_MatchRealisticDaylight>.5 && _SourceIds.x>.5)
                    {
                        // Taper the outer brow, leaving an irregular inner edge.
                        float browOffset=y-browY+.14*max(d-9.,0.)-1.6*(grain-.5);
                        float root=gauss(browOffset,max(2.,6.8-.044*d))*gauss(d-2.,39.)*orbit;
                        arch+=root*(.63+.13*stroke+.20*(stubble-.5));
                        float under=gauss(y-400.-.11*d,5.)*gauss(d,32.)*orbit;
                        float smile=gauss(x-34.-.44*(y-468.),5.)*gauss(y-504.,40.)*orbit;
                        float rimLip=gauss(y-555.,5.)*gauss(x,30.)*orbit;
                        c*=1.-.10*under-(.083+.093*_Coach)*smile-.105*rimLip;
                        c*=1.+float3(.056,-.004,-.025)*cheek+.063*gauss(x,13.)*nose;
                        c*=1.-.15*band*gauss(y-upper,3.8);
                        // Short creases outside the canthi on the coaches.
                        float lines=gauss(y-382.-.25*(d-38.),1.8)+gauss(y-379.+.17*(d-38.),1.6);
                        c*=1.-.14*_Coach*lines*gauss(d-48.,13.)*orbit;
                    }
                }
                float speck=noise(p*.34+_BrowShape.w*17.);
                c*=1.-_SkinBalance.w*.36*smoothstep(.71,.86,speck)*(cheek+.51*nose);
                c=skinTone(c);
                float3 fibre=_StudioHair.rgb*(.65+.54*stubble+.21*grain);
                float3 browColour=min(fibre*.84,skinTone(baseTone)*.60);
                c=lerp(c,browColour,saturate(arch*(.96+.49*stubble)));
                // Fade the whiskers into the measured skin. Keep a bare rim
                // around the lips and carry the sideburn behind the jaw.
                float beardNoise=stubble-.5+.69*(speck-.5);
                float moustache=gauss(y-504.-.21*x+beardNoise*5.,10.)*smoothstep(0.,9.,x)
                    *(1.-smoothstep(35.,65.,x))*orbit;
                float goatee=smoothstep(548.,601.,y+beardNoise*14.)*
                    (1.-smoothstep(24.,85.,x+beardNoise*14.))*orbit;
                float jawY=595.-.42*x-32.*smoothstep(94.,141.,x);
                float box=smoothstep(jawY-35.,jawY+40.,y+21.*beardNoise)*smoothstep(8.,95.,z)
                    *(1.-gauss(y-534.,26.)*gauss(x,72.));
                float beard=_Identity.z<1.5?0.:_Identity.z<2.5?moustache:
                    _Identity.z<3.5?max(moustache,goatee):max(moustache,box);
                float3 beardPigment=min(fibre*.84,c*.68);
                c=lerp(c,beardPigment,saturate(beard*(.59+.42*beardNoise)));
                // Track the temple recession of the geometric cap in bind space.
                float cosine=z<34.?(z-34.)/202.:pow(saturate((z-34.)/185.),1.28);
                float boundary=465.-114.*smoothstep(-1.,.52,cosine)-124.*smoothstep(.45,.85,cosine)
                    +7.*smoothstep(.85,1.,cosine)+_Identity.w;
                boundary+=3.*wave(p.x*.018+.003*z)+8.*(speck-.5)
                    -17.*gauss(x-110.,24.)*smoothstep(68.,124.,z)
                    +12.*gauss(x-140.,15.)*gauss(z-118.,42.);
                // Keep the side part on the crown and taper the temple into skin.
                boundary+=6.*_BrowShape.z*sign(p.x)*gauss(x-104.,33.)*orbit;
                if(_SourceIds.x>.5)
                {
                    float front=smoothstep(81.,183.,z);
                    float recede=10.*gauss(x-116.,22.);
                    float fringe=239.-recede+_Identity.w+3.*(noise(p*.035)-.5)+9.*(speck-.5);
                    boundary=lerp(boundary,fringe,front);
                }
                float edge=1.-smoothstep(boundary-36.,boundary+11.,y+grain*11.);
                float templeFade=smoothstep(232.,356.,y)*(1.-smoothstep(94.,190.,z));
                float scalp=1.-smoothstep(boundary-12.,boundary+25.,y);
                float3 bare=skinTone(baseTone*(.85+.22*grain+.07*stubble));
                if(!blended) c=lerp(c,bare,scalp*.94);
                float density=1.-.88*templeFade;
                if(_Identity.y<.5)
                {
                    // A close shave keeps sparse visible follicles. Use the
                    // player's pigment and taper softly across the temples.
                    density=(_SourceIds.x>.5 && !nicoOriginal())?
                        (.17+.39*smoothstep(.45,.78,stubble))*(1.-.39*templeFade):0.;
                }
                else if(_Identity.y<1.5) density*=.61;
                else if(abs(_Identity.y-7.)<.5) density*=.39+.61*gauss(x,73.);
                else if(abs(_Identity.y-4.)<.5 || _Identity.y>9.5) density=1.-.30*templeFade;
                if(abs(_Identity.y-6.)<.5)
                    density*=1.-.56*gauss(p.x*_BrowShape.z+76.+.14*(z-121.),5.)*smoothstep(-52.,39.,z);
                float clumps=noise(p*.116);
                float comb=wave(.17*p.x+.066*z+.21*clumps);
                if(_SourceIds.x>.5)
                {
                    clumps=lerp(clumps,noise(p*.28+float3(clumps,grain,stubble)),.62);
                    float slope=.36*_BrowShape.z;
                    float path=p.x+slope*(y+.17*z)+6.*clumps;
                    comb=.42*wave(path*1.9+.20*y)+.35*wave(3.2*path+.18*z);
                    float fade=smoothstep(209.,355.,y)*(1.-smoothstep(71.,181.,z));
                    density*=1.-.78*fade;
                    if(_Identity.y<1.5)
                        density*=.54+.46*stubble;
                    else if(abs(_Identity.y-7.)<.5) density*=.28+.72*gauss(x,61.);
                    else density=lerp(density,1.,smoothstep(122.,188.,z));
                    edge=1.-smoothstep(boundary-36.,boundary+10.,y+10.*grain+7.*comb);
                    if(_Identity.y<1.5)
                        edge*=.93+.37*(noise(p*.76)-.5);
                    height*=1.-.86*edge*density;
                }
                if(_SourceIds.x>.5 && _Identity.y>.5)
                {
                    float tufts=noise(p*.196+2.*clumps);
                    float shortEdge=1.-smoothstep(boundary-13.,boundary+9.,y-7.*(tufts-.5));
                    float roots=.26+.74*smoothstep(.43,.64,noise(p*1.14));
                    if(_Identity.y<1.5)
                    {
                        density=lerp(.54,.91,roots)*(.85-.27*templeFade);
                        edge=1.-smoothstep(boundary-32.,boundary+13.,y+7.*(grain-.5));
                    }
                    else
                    {
                        // Crown coverage falls continuously to the temple.
                        // A second maximum at ear level can leave a dark ring.
                        float fade=1.-smoothstep(222.,349.,y+15.*(grain-.5)+9.*(tufts-.5));
                        float sides=1.-smoothstep(91.,178.,z);
                        if(abs(_Identity.y-7.)<.5)
                        {
                            float stripe=1.-smoothstep(28.,111.,x+21.*(clumps-.5));
                            float clipper=1.-smoothstep(161.,336.,y+10.*(grain-.5));
                            density=max(stripe,clipper*(.66+.34*roots));
                        }
                        else density=max(density,fade*sides*(.46+.54*roots));
                        edge=max(edge,shortEdge*(.37+.58*smoothstep(.35,.76,stubble)));
                    }
                }
                float3 groom=fibre*(.59+.64*clumps+.11*comb);
                if(_MatchRealisticDaylight>.5)
                {
                    groom*=.89+.14*wave(.21*p.x+.087*z+.37*clumps);
                    groom+=_Coach*float3(.16,.155,.145)*templeFade*grain;
                    density=saturate(density*1.14);
                }
                c=lerp(c,groom,saturate(edge*density));
                gloss=lerp(gloss*lerp(.57,.95,saturate(_SkinBalance.r)),(_SourceIds.x>.5?.009+.013*stubble:.021+.032*stubble),edge*density);
                return c;
            }
            return skinTone(c);
        }
        float3 eyeball(float3 p,out float gloss)
        {
            float2 q=p.xy-_StudioGaze.xy*54.;
            q.x+=p.z*.96;
            q.y-=1.90;
            // Preserve a round iris when a player's lid opening is taller
            // or wider. Keep gaze and the canthi in the rig's own frame.
            if(_SourceIds.x>.5)
            {
                q.y+=.92;
                q*=lerp(float2(1.,1.),_SocketFit.zw,.83)*.968;
                if(nicoOriginal()) q.y+=.75;
            }
            float r=length(q),ray=atan2(q.y,q.x);
            float fibre=noise(float3(normalize(q+.0001)*17.,r*.21));
            float ring=.56+.47*smoothstep(4.,8.,r)+.70*(fibre-.5);
            ring*=.92-.24*smoothstep(0.,8.,q.y)+.08*wave(ray*16.+r*.019);
            // Reflect the lower iris fibres across the horizontal meridian,
            // excluding the source glint so that the cornea stays independent.
            float2 irisUV=float2(569.-165.*p.z-q.x*2.15,610.+min(abs(q.y),10.)*2.01);
            float3 fibres=dermis(irisUV);
            float3 iris=_StudioIris.rgb*float3(.951,.895,1.11)*ring;
            iris=lerp(iris,_StudioIris.rgb*clamp(fibres/float3(.423,.389,.220),.38,1.24),.46);
            iris*=float3(1.005,1.046,.925);
            iris*=1.-.50*smoothstep(9.9,13.6,r);
            iris=lerp(float3(.063,.039,.037),iris,smoothstep(3.6,5.25,r));
            float d=p.x*p.z;
            float arc=saturate(1.-d*d/1024.);
            float rim=pow(arc,.83);
            float corner=5.1*gauss(d-31.,14.)+3.3*gauss(d+30.,8.)+.38*p.z;
            float above=rim*(8.35-.124*d-.51*p.z)-corner-p.y;
            float below=p.y+rim*(9.8+.038*d)+corner;
            if(_SourceIds.x>.5)
            {
                // Both lid margins follow the fitted arcs in SerranoFace.
                corner=4.4*gauss(d-29.,16.)+2.35*gauss(d+30.,10.)+.3*p.z;
                above=pow(arc,.99)*(9.1-.022*d-.32*p.z)-corner-p.y;
                below=p.y+pow(arc,.78)*(9.5+.005*d)+corner;
            }
            float3 white=lerp(float3(.667,.619,.605),float3(.448,.289,.264),smoothstep(15.,32.,abs(d)));
            // Register the vascular pattern strictly outside the iris. The
            // iris tracks the ball independently from the pink inner corner.
            float2 scleraAt=float2(569.-p.z*(165.+max(16.,abs(d))*sign(d)*2.34),617.-p.y*1.83);
            float3 vessels=dermis(scleraAt);
            white=lerp(white,clamp(vessels,float3(.51,.36,.33),float3(.79,.71,.67)),.64*smoothstep(14.,21.,abs(d)));
            float3 c=lerp(iris,white,smoothstep(12.1,14.6,r));
            c=lerp(c,float3(.689,.394,.337),1.-smoothstep(-24.,-19.,d));
            float occlusion=(.22+.78*smoothstep(-1.,10.,above))*(.68+.32*smoothstep(-1.,3.,below));
            if(_SourceIds.x>.5)
            {
                occlusion*=.71+.20*smoothstep(1.,12.,above);
                c*=1.-.42*smoothstep(12.,26.,r);
                c*=1.-.16*smoothstep(6.,12.,below);
                c+=float3(.032,.023,.019)*gauss(r-8.,3.)*smoothstep(0.,6.,-q.y);
            }
            if(_SourceIds.x>.5)
            {
                // Let the lid shadow cover the outer sclera while preserving
                // the warm lower iris and the moving catchlight.
                float sclera=smoothstep(11.,16.,r);
                c*=1.-float3(.20,.29,.31)*sclera;
                c+=(nicoOriginal()?float3(.095,.049,.015):.12*_StudioIris.rgb)*gauss(r-8.,3.8)*smoothstep(-2.,6.,-q.y);
                c*=1.+.47*(fibre-.5)*gauss(r-9.,4.);
                occlusion*=.82+.18*smoothstep(0.,6.,above);
                occlusion=lerp(occlusion,max(.45,occlusion),sclera);
            }
            c*=occlusion;
            if(_MatchRealisticDaylight>.5)
            {
                float irisLight=gauss(r-8.,3.2)*smoothstep(-1.,7.,-q.y);
                c+=occlusion*(float3(.23,.15,.082)*irisLight+.105*smoothstep(11.,16.,r));
            }
            // Small wet meniscus at the lid margin and duct.
            c+=.085*gauss(below-1.,.66)*smoothstep(2.,6.,above);
            c=lerp(c,vessels*.85,.85*(1.-smoothstep(-26.,-19.,d)));
            if(_SourceIds.x>.5)
            {
                // Continue the warm lid margin into the lateral canthus,
                // where both lid shadows otherwise converge on the sclera.
                c=lerp(c,float3(.34,.206,.16),.84*smoothstep(19.,30.,d));
            }
            c+=.23*gauss(d+24.,.82)*gauss(p.y+2.7,.67);
            // The broad catch light from the upper hemisphere is reflected by
            // the corneal dome. Keep the tear film visible just under the lid.
            float2 sky=p.xy-float2(.38+.55*p.z,3.86+.25*p.z)-_StudioGaze.xy*19.;
            float catchlight=gauss(sky.y,1.06)*(gauss(sky.x,1.11)+.69*gauss(sky.x-2.85,.94)+.51*gauss(sky.x+2.7,.88));
            if(_SourceIds.x>.5)
            {
                sky+=float2(4.1,1.88);
                catchlight=.62*gauss(sky.x,1.16)*gauss(sky.y,1.06)
                    +.29*gauss(sky.x+1.6,.67)*gauss(sky.y-.56,.78)
                    +.107*gauss(sky.x-3.,5.)*gauss(sky.y-.8,1.66);
            }
            c+=float3(.64,.7,.81)*catchlight*smoothstep(_SourceIds.x>.5?.35:1.,_SourceIds.x>.5?3.:4.,above);
            gloss=occlusion;
            return c;
        }
        float clothLine(float distance,float width)
        {
            float aa=max(.12,.6*fwidth(distance));
            return 1.-smoothstep(width-aa,width+aa,abs(distance));
        }
        // Three is built in print space. Vertical stroke ends and diagonal
        // corners follow the club number on the reference jersey.
        float numeral(float2 pt)
        {
            float y=abs(pt.y);
            float outside=max(max(abs(pt.x)-20.,y-41.),abs(pt.x)+y-52.);
            float waist=pt.x+.91*(6.-y)-20.;
            float slot=max(6.-y,y-29.);
            slot=max(slot,max(pt.x-8.,pt.x+y-34.));
            slot=max(slot,-8.-pt.x);
            float left=max(pt.x+5.,y-19.);
            float gap=min(slot,left);
            float d=max(max(outside,waist),-gap);
            float aa=max(.38,fwidth(d)*.62);
            return 1.-smoothstep(-aa,aa,d);
        }
        float squadPrint(float2 mm)
        {
            float2 tile=float2(fmod(_SquadKit.x,10.),9.-floor(_SquadKit.x/10.));
            float2 panel=.5+mm/float2(103.,104.);
            float2 edge=min(panel,1.-panel);
            float3 label=tex2D(_SquadNumerals,(tile+clamp(panel,.004,.996))*.1).rgb;
            float ink=smoothstep(.32,.56,dot(label,float3(.2126,.7152,.0722)));
            return ink*saturate(min(edge.x,edge.y)*32.);
        }
        float3 teamFabric(float3 c)
        {
            if(_SquadKit.y>.5 && _SourceIds.x>.5)
                return (_SquadKit.z>.5?float3(.24,.79,.43):float3(.918,.675,.16))
                    *clamp(.59+c.g*2.08,.72,1.10);
            if(_SquadKit.y>.5)
                return (_SquadKit.z>.5?float3(.24,.83,.47):float3(.94,.69,.19))*clamp(c.g*5.6,.45,1.14);
            if(_SquadKit.z>.5) return float3(.74,.098,.155)*clamp(c.g*5.25,.42,1.26);
            return c;
        }
        float weave(float2 mm)
        {
            float warp=wave(mm.x*1.59+.14*wave(mm.y*1.8));
            float weft=wave(mm.y*1.91+.28*warp);
            float yarn=noise(float3(mm*.42,3.));
            return 1.+.074*warp+.069*weft+.14*(noise(float3(mm*1.5,3.))-.5)+.115*(yarn-.5);
        }
        float stitched(float distance,float along)
        {
            float seam=clothLine(distance,.56);
            float thread=clothLine(distance-1.,.34)*(.76+.24*wave(.47*along));
            return 1.-.27*seam+.22*thread;
        }
        float3 jersey(float2 pixel)
        {
            return gammaSample(_Jersey,pixel/1254.);
        }
        // The shirt print is independent from the unnumbered fabric texture.
        // Follow the narrowing of the chest panel where it meets the sleeves.
        float3 shirt(float3 p)
        {
            float x=p.x,t=p.y;
            float2 mm=float2(x*182.,t*547.);
            float width=331.-19.*gauss(t-.33,.26)+16.*smoothstep(.73,.94,t);
            float across=x*width;
            float2 at=float2(627.-across,1223.-1052.*t-14.*x*x);
            float3 fabric=jersey(at);
            float safe=1.-smoothstep(269.,299.,abs(across));
            safe*=smoothstep(.084,.15,fabric.b-fabric.r);
            float3 knit=float3(.084,.202,.240);
            float3 c=lerp(knit,clamp(fabric,float3(.03,.065,.09),float3(.23,.36,.42)),safe);
            c*=float3(.854,.873,.90);
            c*=1.-.13*gauss(abs(x)-.85,.14)*gauss(t-.65,.117);
            float edge=(1.-t)*547.*(1.+1.97*smoothstep(.22,.57,abs(x))*smoothstep(.88,1.,t));
            c*=stitched(edge-4.,mm.x)*stitched(mm.y-9.,mm.x);
            c*=1.-.08*gauss(edge-6.,1.4);
            c*=1.-.19*gauss(edge-2.,4.)+.06*gauss(edge-10.,3.);
            float2 print=float2(-mm.x,mm.y-366.);
            if(p.z<0.) print=float2(mm.x,mm.y-372.)*(_MatchRealisticDaylight>.5 ? .43 : .54);
            float ink=_SquadKit.x>.5?squadPrint(print):numeral(print);
            c=teamFabric(c);
            if(_Coach>.5)
            {
                float3 trim=_SquadKit.z>.5 ? float3(.81,.22,.21) : float3(.16,.68,.62);
                c=float3(.094,.14,.185)*(.92+.09*wave(4.*x+t*2.));
                c+=.053*smoothstep(.71,.718,t+.085*x*x);
                c+=trim*.76*gauss(t+.085*x*x-.715,.005);
                c*=1.-.32*gauss(t-.06,.045);
                if(p.z>0)
                {
                    float pocket=gauss(abs(x)-.54-.68*t,.023)*gauss(t-.247,.12);
                    c*=1.-.79*pocket-.47*gauss(x,.052);
                    c+=float3(.34,.36,.38)*gauss(x,.017)*(.88+.12*wave(t*77.));
                    c+=.58*gauss(x,.028)*gauss(t-.932,.023);
                }
                ink=0;
            }
            float3 transfer=_SquadKit.y>.5?float3(.08,.095,.105):float3(.829,.803,.73);
            if(_MatchRealisticDaylight>.5)
            {
                // Broad folds follow the side seams. Filter them out as the
                // projected spacing drops below the broadcast pixel size.
                float tuck=wave(t*6.4+1.34*x*x+.21*wave(1.7*x));
                c*=1.+.105*tuck*(1.-smoothstep(.26,.65,t));
                float2 uv=.5+float2(-mm.x-94.,mm.y-393.)/72.;
                float4 crest=tex2D(_ClubCrest,saturate(uv));
                #ifndef UNITY_COLORSPACE_GAMMA
                crest.rgb=LinearToGammaSpace(crest.rgb);
                #endif
                if(p.z>0 && _SquadKit.x>.5)
                    c=lerp(c,crest.rgb,crest.a*step(max(abs(uv.x-.5),abs(uv.y-.5)),.5));
                if(_SquadKit.y<.5) transfer=float3(.95,.938,.894);
                if(_TrainingBib>.5)
                {
                    float neckline=t-.79-.87*x*x;
                    float armhole=abs(x)-.97+.25*smoothstep(.48,.81,t);
                    float edge=max(max(armhole,neckline),.105-t);
                    float3 mesh=_SquadKit.z>.5 ? float3(.19,.46,.86) : float3(.695,.935,.155);
                    mesh*=.94+.08*tuck-.24*gauss(edge+.013,.012);
                    float cover=1.-smoothstep(-.012,.003,edge);
                    c=lerp(c,mesh,cover);
                    ink=0;
                }
            }
            return lerp(c,transfer,ink)*weave(mm);
        }
        float3 armSkin(float3 p,out float gloss,out float height)
        {
            float2 uv=p.xy/float2(1024.,1536.);
            float3 source=gammaSample(_Arm,uv);
            float3 mean=gammaSample(_Arm,uv+float2(.004,.0026))+
                        gammaSample(_Arm,uv-float2(.004,.0026))+
                        gammaSample(_Arm,uv+float2(.004,-.0026))+
                        gammaSample(_Arm,uv-float2(.004,-.0026));
            float3 detail=source-.25*mean;
            // Reduce the side projection at grazing angles. Blend a second
            // strip across the front and back to avoid mirrored hair whorls.
            float outer=smoothstep(-.88,.43,p.z);
            float edge=1.-smoothstep(.08,.72,abs(p.z));
            float centre=439.+21.*smoothstep(471.,640.,p.y)+99.*smoothstep(693.,1126.,p.y);
            float2 strip=float2(centre+68.*p.z,clamp(p.y+31.,121.,1280.));
            float3 crossTone=gammaSample(_Arm,strip/float2(1024.,1536.));
            source=lerp(source,crossTone,.83*edge);
            detail*=1.-edge*.91;
            float elbow=gauss(p.y-448.,73.);
            float wrist=gauss(p.y-1092.,57.);
            float pore=noise(p*float3(.88,.88,92.))-.5;
            float mottling=noise(p*float3(.064,.056,7.))-.5;
            float fine=dot(detail,float3(.26,.64,.10));
            float3 c=lerp(float3(.609,.404,.311),source*float3(.869,.932,1.016),.48+.38*outer);
            c+=detail*(.14+.15*outer);
            c=lerp(c,float3(.619,.404,.312),.45*smoothstep(1210.,1332.,p.y));
            c*=1.+.080*pore+.085*mottling;
            c*=1.-.119*elbow-.068*wrist-.145*(1.-smoothstep(102.,192.,p.y));
            c*=1.-.074*gauss(p.y-865.,301.)*outer;
            c*=1.+float3(.044,-.029,-.042)*elbow;
            height=.00028*clamp(fine,-.13,.13)+.000039*pore+.000032*mottling;
            gloss=(.018+.046*_StudioSkin.z)*(.79+.54*mottling+.45*pore);
            return skinTone(c);
        }
        float3 lowerKit(float2 p)
        {
            return gammaSample(_LowerKit,p/float2(1774.,887.));
        }
        // Keep all four projections aligned with the knee pivot in bind space.
        // Taper the width at the sock and preserve visible pores on the flanks.
        float3 kneeSkin(float3 p,out float gloss,out float height)
        {
            float side=sign(p.z),z=p.z-2.*side,y=p.y;
            // Keep sampling within the garment boundaries even with the
            // shortest shorts or the lowest selectable sock cuff.
            float h=clamp(y-.41*max(0.,y-65.)+.49*max(0.,-y-33.),-60.,132.);
            float width=lerp(64.,87.,smoothstep(-52.,105.,h));
            float fx=side>0.?255.+.136*h:644.-.14*h;
            float bx=side>0.?1516.-.154*h:1132.+.118*h;
            float2 faceUV=float2(fx-p.x*width,688.-h);
            float2 backUV=float2(bx+p.x*width,679.-.91*h);
            float front=smoothstep(-.52,.62,z);
            float3 source=lerp(lowerKit(backUV),lowerKit(faceUV),front);
            float3 mean=lerp(lowerKit(backUV+float2(2.,2.))+lowerKit(backUV-2.),
                             lowerKit(faceUV+float2(2.,2.))+lowerKit(faceUV-2.),front)*.5;
            // Blend into an unforeshortened side strip across both tangencies.
            float2 tangent=float2((p.x>0.?1139.:1506.)+z*85.,670.-.78*h);
            float edge=1.-smoothstep(.0,.63,abs(z));
            source=lerp(source,lowerKit(tangent),edge*.86);
            float3 residual=(source-mean)*(1.-edge)*(1.-edge);
            float3 local=float3(66.*p.x,y,67.*z);
            float pore=noise(local*1.41)-.5;
            float pigment=noise(local*.123)-.5;
            float cap=gauss(y-1.,32.)*gauss(p.x,.61)*front;
            float3 tone=lerp(float3(.616,.411,.323),source*float3(.891,.938,1.003),.79);
            // Carry the same fine hair scale as the forearm onto the quads.
            // Remove the broad lighting and pigmentation from that sample.
            float2 hairUV=float2(488.-.75*clamp(y,-60.,151.)+12.*z,626.+118.*p.x*side+19.*z);
            hairUV+=float2(6.*pigment,3.*sin(y*.092+2.*p.x));
            hairUV/=float2(1024.,1536.);
            float3 fibre=gammaSample(_Arm,hairUV)
                -.5*(gammaSample(_Arm,hairUV+float2(.003,.002))+gammaSample(_Arm,hairUV-float2(.003,.002)));
            tone+=.265*residual+fibre*(.12+.32*smoothstep(12.,88.,h));
            tone*=1.-.057*gauss(y-4.,12.)*(1.-smoothstep(-.86,-.35,z));
            float freckle=smoothstep(.86,.99,noise(local*.58+side*7.));
            tone*=1.+.112*pore+.086*pigment-.155*freckle;
            tone*=1.+float3(-.022,.025,.014)*cap;
            tone*=1.-.146*smoothstep(81.,146.,y)-.104*(1.-smoothstep(-65.,-37.,y));
            float detail=dot(residual,float3(.26,.64,.10));
            height=.00030*clamp(detail,-.11,.11)+.000043*pore+.000032*pigment;
            gloss=(.018+.047*_StudioSkin.z)*(.75+.38*cap+.52*pore+.49*pigment);
            return skinTone(tone);
        }
        float3 shortsPanel(float3 p,float3 worldPos,float3 normal,out float height)
        {
            float v=abs(p.y),side=sign(p.z);
            float outer=1.-2.*abs(p.x);
            float u=sin(outer*1.570796);
            float rise=saturate(v/254.);
            float width=119.+9.*rise;
            float centre=side>0.?282.+34.*rise:619.-34.*rise;
            float rear=side>0.?1501.-32.*rise:1146.+31.*rise;
            float y=501.-371.*rise-11.*outer;
            float3 face=lowerKit(float2(centre-side*u*width,y));
            float3 back=lowerKit(float2(rear+side*u*width,y));
            float3 fabric=lerp(face,back,smoothstep(-.055,.055,p.x));
            float2 mm=float2(289.*p.x,v);
            // Fade the photographed folds as the moving geometry takes over.
            // Compression darkens valleys while the raised fabric catches light.
            float load=side<0.?_ShortsLoad.x:_ShortsLoad.y;
            float3 c=lerp(float3(.148,.149,.174),fabric,.73-.32*load);
            float3 dx=ddx(worldPos),dy=ddy(worldPos);
            float kx=dot(ddx(normal),dx)/max(dot(dx,dx),1.e-8);
            float ky=dot(ddy(normal),dy)/max(dot(dy,dy),1.e-8);
            float bend=kx+ky;
            float relief=.165*smoothstep(23.,108.,bend)-.28*smoothstep(2.,98.,-bend);
            c*=1.+load*relief*smoothstep(4.,24.,v);
            float edge=abs(mm.x);
            float seam=1.-smoothstep(4.,5.5,edge);
            c*=1.-.22*seam-.27*smoothstep(223.,280.,v);
            c*=weave(mm)*stitched(v-11.,mm.x)*stitched(v-14.,mm.x);
            c*=stitched(edge-5.,v)*stitched(edge-8.,v);
            c*=1.-.21*gauss(v-2.,1.4)-.15*gauss(v-16.,2.);
            c*=1.-.29*smoothstep(.86,1.,abs(p.x));
            if(p.y<0.) c*=.53;
            height=.00011*noise(float3(mm*1.08,side))+.0012*c.g+.00045*seam;
            return c;
        }
        float3 mouth(float3 p)
        {
            float x=abs(p.x),t=p.y;
            float enamel=(1.-smoothstep(24.,41.,x))*smoothstep(.14,.28,t)*(1.-smoothstep(.36,.43,t));
            float separation=gauss(x,.62)+gauss(x-16.,.86)+gauss(x-29.,1.3);
            float3 cavity=lerp(float3(.21,.081,.069),float3(.071,.021,.029),p.z);
            return lerp(cavity,float3(.46,.382,.318)*(.93-.44*separation),enamel)*(1.-.56*smoothstep(29.,53.,x));
        }
        void surf(Input i,inout SerranoOutput o)
        {
            float3 p=i.part.xyz;
            float id=round(i.part.w);
            float3 c=float3(.025,.19,.228);
            float gloss=0, micro=0;
            float fill=.063;
            o.transmission=0;
            if(_Coach>.5 && (id==16 || id==5 || id==6 || id==8 || id==14 || id==17))
            {
                c=float3(.078,.106,.144);
                if(id==16)
                {
                    float3 trim=_SquadKit.z>.5 ? float3(.81,.22,.21) : float3(.16,.68,.62);
                    c+=.063*smoothstep(.43,.58,p.y);
                    c+=trim*.72*smoothstep(.95,.99,p.x)*smoothstep(-.97,-.85,p.y);
                    c*=.98+.073*wave(9.*p.y+2.*p.x)-.27*(1.-smoothstep(-.925,-.91,p.y));
                }
                if(id==5) c+=.41*gauss(p.x,.038)*step(0.,p.z)+.093*step(.91,p.y);
                if(id==8) c+=.32*gauss(p.z+.23-.007*p.y,.066);
                if(id==14 || id==17) c=float3(.75,.74,.71);
            }
            else if(id==9)
            {
                c=face(p,gloss,micro);
                o.transmission=gauss(abs(p.x)-29.,13.)*gauss(p.y-460.,20.)*smoothstep(155.,217.,p.z);
                fill=.139;
            }
            else if(id==11)
            {
                c=eyeball(p,gloss);fill=.09;
                if(_SourceIds.x>.5) fill=.124;
            }
            else if(id==12)
            {
                float3 earSide=sheet(1253.-p.x*32.-p.y*6.,423.-p.y*50.);
                float3 pinna=dermis(float2(549.-sign(p.z)*(400.+45.*p.x),761.-132.*p.y));
                c=skinTone(lerp(pinna,earSide,smoothstep(-.91,.12,p.x)));
                c=lerp(c,skinTone(float3(.709,.448,.343)),.55*smoothstep(.78,.99,length(p.xy)));
                c=lerp(c,skinTone(float3(.65,.39,.295)),smoothstep(1.,1.41,abs(p.z)));
                c*=.93+.14*noise(p*float3(48.,87.,21.));
                c*=.92+.06*p.y;
                c*=1.-.27*gauss(length(p.xy),.46);
                o.transmission=smoothstep(.28,.92,length(p.xy));
                gloss=.03;
                fill=.09;
            }
            else if(id==4)
            {
                // Keep multisample edge interpolation within the strand even
                // for a ribbon narrower than a pixel.
                float2 hairUV=saturate(p.xy);
                c=_StudioHair.rgb*(.52+.78*hairUV.x+.29*hairUV.y);
                c=lerp(c,dot(c,float3(.31,.58,.11)).xxx,.24);
                gloss=(.20+.80*hairUV.x*hairUV.x)*(.31+.69*hairUV.y);
                if(_SourceIds.x>.5) gloss*=.22;
                if(p.z>.1 && p.z<.4 && _SourceIds.x>.5)
                {
                    c*=(.60+.5*hairUV.x)*(.72+.30*smoothstep(.03,.46,hairUV.y));
                    gloss=.056+.36*hairUV.x*hairUV.x*smoothstep(.06,.68,hairUV.y);
                }
                if(p.z<-.5) c=lerp(c,float3(.45,.267,.194),p.z< -1.5?.89:.48);
                if(p.z>.5) c+=float3(.129,.092,.073);
                if(_Identity.x>.5 && p.z>.5) c*=.64;
                if(_SourceIds.x>.5 && p.z>.5) c=lerp(c,skinTone(float3(.39,.256,.205)),.84);
                fill=p.z<-.5?.47:.30;
            }
            else if(id==2)
            {
                float a=atan2(p.x,p.z);
                // Fold the under-jaw samples back onto neck skin before the
                // edge of the source beard, avoiding a stretched last row.
                float v=min(828.,679.+abs(p.y-.002)*2110.);
                float width=lerp(118.,82.,smoothstep(747.,830.,v));
                float3 n=sheet(489.-sin(a)*width,v);
                float3 throat=dermis(float2(552.-sin(a)*255.,min(1437.,1299.-p.y*4600.)));
                n=lerp(n,throat,.56*smoothstep(-.044,-.018,p.y)*(1.-smoothstep(.004,.022,p.y)));
                n=lerp(n,float3(.648,.439,.336),smoothstep(.012,.036,p.y));
                n*=1.-.12*smoothstep(-.004,.016,p.y);
                float3 nSide=sheet(1255.+p.z*1040.,clamp(566.-p.y*811.,524.,626.));
                n=lerp(n,nSide,smoothstep(.57,.98,abs(sin(a)))*.57);
                n*=.95+.10*noise(p*1240.);
                c=skinTone(lerp(float3(.65,.43,.324),n,smoothstep(-.58,.59,cos(a))));
                c*=.92-.12*smoothstep(-.3,.57,cos(a))+.17*smoothstep(-.006,.037,-p.y)*smoothstep(-.3,.57,cos(a))+.07*noise(p*750.);
                c*=1.-.155*smoothstep(-.015,.028,p.y);
                c*=1.-.20*gauss(p.y-.009,.012)*gauss(p.x,.047)*smoothstep(.2,.8,cos(a));
                float tendon=abs(p.x)-.037-.33*p.y;
                c*=1.+(.069*gauss(tendon,.006)-.067*gauss(tendon+.009,.009))*smoothstep(.3,.85,cos(a));
                gloss=.018;
            }
            else if(id==1)
            {
                c=kneeSkin(p,gloss,micro);
                fill=.081;
            }
            else if(id==3) c=shirt(p);
            else if(id==5)
            {
                float angle=atan2(p.x,p.z);
                float rib=wave(55.*angle);
                c=float3(.809,.789,.720)*(.92+.145*rib+.052*wave(110.*angle));
                c*=.75+.25*smoothstep(0.,.22,p.y);
                c*=1.+.11*(noise(float3(p.x*182.,p.y*36.,0.))-.5);
                c*=1.-.28*smoothstep(.70,1.,p.y);
            }
            else if(id==6) c=shortsPanel(p,i.worldPos,normalize(i.worldNormal),micro);
            else if(id==7)
            {
                float angle=atan2(p.x,p.z);
                float2 knit=float2(angle*49.,p.y*403.);
                float raised=wave(angle*57.)+.47*wave(angle*114.);
                float cuff=smoothstep(.869,.88,p.y);
                c=float3(.067,.20,.244)*(.94+.095*p.y);
                c=teamFabric(c);
                if(p.y>.904 && p.y<.957) c=float3(.827,.804,.718);
                c*=weave(knit)*(.98+(.058+.061*cuff)*raised);
                c*=1.-.14*gauss(p.y-.887,.009)-.19*gauss(p.y-.988,.009);
                c*=1.+.052*wave(7.*angle+p.y*5.)+.047*noise(float3(knit*.09,1.));
                c*=stitched(knit.y-352.,knit.x)*stitched(knit.y-399.,knit.x);
            }
            else if(id==16)
            {
                float side=sign(p.z);
                float2 mm=float2(atan2(p.x,p.z-2.*side)*61.,p.y*164.);
                float t=p.y;
                float2 at=float2(227.+22.*t-68.*p.x*(1.-.48*t),503.-270.*t-7.*p.x);
                if(side<0.) at.x=1254.-at.x;
                c=jersey(at)*float3(.87,.902,.922);
                float safe=smoothstep(.066,.123,c.b-c.r)*(1.-smoothstep(.86,1.,t));
                c=lerp(float3(.084,.192,.226),c,.87*safe);
                c*=stitched(164.-mm.y-3.,mm.x)*stitched(mm.y-16.,mm.x);
                c*=1.-.23*gauss(mm.y-12.,2.)-.18*gauss(mm.y-160.,5.);
                c=teamFabric(c);
                if(mm.y<10.5) c=float3(.80,.776,.71)*(.91+.102*wave(mm.x*.88));
                if(_SquadKit.y>.5 && _SourceIds.x>.5)
                {
                    float seam=abs(p.y+.925)*259.;
                    float tucks=.97+.027*wave(7.*p.y+1.4*p.x);
                    c=teamFabric(float3(.080,.169,.207))*weave(mm)*tucks;
                    c*=stitched(seam-2.,mm.x)*stitched(seam-5.,mm.x);
                    if(p.y<-.93) c*=.81+.074*wave(mm.x*.79);
                }
                c*=weave(mm);
            }
            else if(id==8)
            {
                c=_Boot.rgb*(.87+.04*p.z+.025*wave(p.y*.072));
                if(p.y< -26.-p.z*31. || p.z<-.68) c=_Accent.rgb;
                if(abs(p.z+.23-.007*p.y)<.085 && p.y<49.) c=_Accent.rgb;
                gloss=.16;
            }
            else if(id==15) c=_Accent.rgb;
            else c=.96;

            if(id==22)
            {
                c=p.x<.5?float3(.87,.86,.78):p.x<1.5?float3(.2,.48,.42):float3(.13,.14,.15);
                gloss=.17;
            }
            else if(id==19)
            {
                float inner=smoothstep(.66,.97,-p.x);
                float pigment=noise(float3(p.x*62.,p.y*.84,p.z));
                float3 base=p.z<.5 ? float3(.156,.087,.07):float3(.655,.413,.373);
                c=lerp(base,float3(.51,.286,.245),inner)*(.79+.33*pigment+.077*p.y);
                if(p.z>.5) c+=float3(.20,.20,.21)*gauss(p.y-.38,.14)*smoothstep(.2,.8,pigment);
                if(_SourceIds.x>.5)
                {
                    float corner=smoothstep(.48,.97,abs(p.x));
                    c=lerp(c*(p.z>.5?.72:1.15),float3(.49,.301,.248),.88*corner);
                }
                if(_Identity.x>.5) c*=lerp(float3(1.,1.,1.),_SkinBalance.rgb,.55);
                fill=.21;
                if(_SourceIds.x>.5) fill+=.29*smoothstep(.45,.95,p.x);
            }
            else if(id==18)
            {
                c=mouth(p);
                fill=.30;
            }
            else if(id==20)
            {
                float finger=floor((p.x+.5)*.5);
                p.x-=2.*finger;
                float nail=1.-smoothstep(.76,1.,length(float2((p.x-.851)*10.,p.y*1.58)));
                nail*=smoothstep(.28,.65,p.z);
                float fold=gauss(p.x-.405,.028)+gauss(p.x-.695,.018);
                c=lerp(skinTone(float3(.614,.396,.306)),float3(.772,.55,.468),.76*nail);
                float2 knuckle=float2(638.-49.*finger+16.*p.y,1290.+135.*p.x);
                if(finger>3.5) knuckle=float2(658.+34.*p.x+12.*p.y,1205.+151.*p.x);
                float3 joint=gammaSample(_Arm,knuckle/float2(1024.,1536.));
                c=lerp(c,skinTone(joint*float3(.877,.951,1.02)),.51*(1.-nail)*smoothstep(-.34,.66,p.z));
                c*=.966+.03*p.x+.068*noise(p*float3(113.,21.,13.))-.071*fold;
                gloss=.022+.071*nail;
            }
            else if(id==21)
            {
                c=armSkin(p,gloss,micro);
                fill=.081;
            }
            // Both sides of the head/neck junction sample the same bind-space
            // strip and have the same roughness, fill and pore scale there.
            if(id==2 || id==9)
            {
                float3 rest=id==2?p:float3(p.x,676.-p.y,p.z)*.000425;
                float mixNape=(1.-smoothstep(-.018,.001,rest.z))
                    *smoothstep(.001,.054,rest.y)*(1.-smoothstep(.095,.132,rest.y));
                // Include depth on the sides to preserve pore density at grazing angles.
                if(_SourceIds.x>.5)
                    mixNape=max(mixNape,(1.-smoothstep(-.012,.013,rest.z))
                        *smoothstep(.006,.048,rest.y)*(1.-smoothstep(.093,.137,rest.y)));
                float arc=atan2(rest.x,-rest.z)*51.;
                float3 nape=skull(918.+arc,min(1110.,1117.-rest.y*2038.));
                if(_StudioHair.w>1.5 || _Identity.x>.5) nape=lerp(nape,float3(.66,.451,.357),smoothstep(.03,.086,rest.y));
                nape*=.948+.104*noise(rest*1580.);
                if(_SourceIds.x>.5)
                {
                    nape=lerp(nape,float3(.657,.445,.343),.69);
                    nape*=.948+.104*noise(rest*1220.);
                }
                c=lerp(c,skinTone(nape)*.98,mixNape);
                micro=lerp(micro,.00003*noise(rest*1130.),mixNape);
                fill=lerp(fill,.118,mixNape);
                gloss=lerp(gloss,.015,mixNape);
            }
            #ifndef UNITY_COLORSPACE_GAMMA
            c=GammaToLinearSpace(saturate(c));
            #endif
            bool skin=id==9 || id==12 || id==1 || id==2 || id==20 || id==21;
            bool cloth=id==3 || id==16 || id==5 || id==6 || id==7;
            float3 n=normalize(i.worldNormal);
            float3 rx=cross(ddy(i.worldPos),n),ry=cross(n,ddx(i.worldPos));
            float det=dot(ddx(i.worldPos),rx);
            float3 along=ddx(i.worldPos)*ddy(p.y)-ddy(i.worldPos)*ddx(p.y);
            // Along is the direction across the ribbon. Rotate it into its length.
            float3 strand=cross(n,along);
            o.strand=strand*rsqrt(max(1.e-24,dot(strand,strand)));
            if(cloth && id!=6) micro=.000092*noise(p*float3(332.,710.,309.))+.00036*min(.13,c.b);
            float3 slope=(ddx(micro)*rx+ddy(micro)*ry)*sign(det)/max(abs(det),1e-10);
            o.relief=-clamp(slope,-.16,.16);
            o.Specular=(id==4 && p.z>=0)?2.:id==11?1.:skin?.75:cloth?.45:0.;
            o.Gloss=cloth?.8:gloss;
            o.Albedo=c;
            o.Emission=c*fill;
            if(_MatchRealisticDaylight>.5)
            {
                // The sky lights upward-facing planes, the pitch returns
                // warmer light under the jaw and on the inside of the limbs.
                float sky=saturate(.51+.49*n.y);
                float3 bounce=lerp(float3(.105,.114,.071),float3(.235,.284,.366),sky);
                float facing=saturate(dot(n,normalize(UnityWorldSpaceViewDir(i.worldPos))));
                float grazing=(1.-facing)*(1.-facing);
                float sheen=cloth ? .071 : skin ? .032 : id==4 ? .018 : .009;
                o.Emission+=c*bounce+float3(.78,.89,1.)*sheen*sky*grazing;
                // Broad reflected light on the shoulders of dark shirts.
                if(id==3 || id==16 || id==7)
                {
                    float dark=1.-smoothstep(.055,.25,max(c.r,c.b));
                    o.Albedo*=1.+dark*.30;
                    o.Emission+=dark*float3(.006,.013,.021)*sky*sky;
                }
                if(skin) o.Gloss*=1.24;
                if(cloth) o.Gloss=1.18;
            }
            if(id==11 && _SourceIds.x>.5)
            {
                // Reflected strip of sky remains visible under the brow.
                // Keep it on the moving globe, out of the lid texture.
                float2 sky=p.xy-float2(-4.3+.5*p.z,2.3)-_StudioGaze.xy*16.;
                float gleam=gauss(sky.x,1.18)*gauss(sky.y,1.04)
                    +.31*gauss(sky.x-2.4,.69)*gauss(sky.y+.19,.92);
                if(_SourceIds.x>.5)
                    gleam=.65*gleam+.49*gauss(sky.x-2.,3.5)*gauss(sky.y-1.,.76);
                o.Emission+=float3(.24,.28,.33)*gleam*(1.+_MatchRealisticDaylight*.73);
            }
            o.Alpha=1;
        }
        ENDCG
    }
}
