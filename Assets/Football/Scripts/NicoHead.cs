using UnityEngine;
using static UnityEngine.Mathf;

// Original 01, Nico Valero. The section labels follow the shared expression
// grid, while the widths and depths follow the bald turnaround. In head
// space each unit is 0.425 mm before scaling to the player's height.
internal sealed partial class SerranoMesh
{
    // Section height, half-width, anterior plane (before relief), occiput.
    static readonly Vector4[] NicoSections={
        new(150,.5f,-15,-16),new(153,26,24,-50),new(160,47,51,-78),
        new(173,75,87,-118),new(192,104,119,-148),
        new(215,129,148,-174),new(239,150,169,-193),
        new(263,164,183,-208),new(286,172,193,-219),
        new(310,174,199,-226),new(334,175,206,-230),
        new(355,174,200,-230),new(376,170,194,-227),
        new(399,167,197,-222),new(425,165,203,-212),
        new(449,160,209,-200),new(473,154,216,-189),
        new(503,148,224,-178),new(532,147,226,-167),
        new(556,144,229,-133),new(576,138,225,-54),
        new(593,126,226,8),new(609,109,229,54),
        new(624,92,229,86),new(638,76,224,109),
        new(649,55,213,132),new(656,36,195,154),new(660,.5f,174,173)
    };

    static float NicoHeight(float level)=>level+12*F(185,376,level)*F(621,496,level)-4*F(590,650,level);

    // Transfer the clay sculpt in landmark space. Evaluate each player's
    // measurements relative to 01 through the same morph pipeline, so that
    // the reference itself has zero displacement. Cache the new sections
    // once per player, including the regional weights of mixed identities.
    sealed class HeadFit
    {
        static readonly Morph reference=Reference();
        static Morph Reference()
        {
            var source=FaceBlend.Uniform(new Vector4(1,0,0,0));
            source.sources=Vector3Int.one;
            return new Morph(source);
        }
        public readonly Vector4[] sections=new Vector4[NicoSections.Length];
        public readonly Vector4 socket, lid, nose, lips, cheek, profile, detail;
        public readonly float earWidth, eyeHeight, nasalHeight, nasalDepth, drift;
        public HeadFit(Morph target,PlayerStudio player)
        {
            // Transition from the orbital plane to the cheek gradually.
            // A short bridge otherwise develops a step at the cheek ring.
            float orbit=target.rings[9].z-reference.rings[9].z;
            float midface=target.rings[12].z-reference.rings[12].z;
            for(int i=0;i<sections.Length;i++)
            {
                var row=NicoSections[i];
                var delta=Section(row.x,target.rings)-Section(row.x,reference.rings);
                row.y+=delta.y;
                row.z+=Lerp(delta.z,Lerp(orbit,midface,F(355,449,row.x)),F(334,376,row.x)*F(473,449,row.x));
                row.w+=delta.w;
                sections[i]=row;
            }
            // Fair the transitions across the temple and vault. Preserve
            // the measured cheek, jaw and chin anchors below the orbit.
            float fair=Clamp01(target.orbitFit.w/6);
            for(int i=4;i<=12;i++)
            {
                var a=sections[i-1];
                var b=sections[i+1];
                var mid=Vector4.Lerp(a,b,InverseLerp(a.x,b.x,sections[i].x));
                sections[i]=Vector4.Lerp(sections[i],mid,.52f*fair);
            }
            // Ease the jaw corner in both silhouette and three-quarter
            // view. Keep the anterior chin and the throat in place.
            float round=Clamp01(target.noseFit.w*.82f);
            for(int i=16;i<=24;i++)
            {
                var a=sections[i-1];
                var b=sections[i+1];
                float t=InverseLerp(a.x,b.x,sections[i].x);
                sections[i].y=Lerp(sections[i].y,Lerp(a.y,b.y,t),round);
            }
            socket=target.socket-reference.socket;
            lid=target.lidShape-reference.lidShape;
            nose=target.nasal-reference.nasal;
            lips=target.lips-reference.lips;
            cheek=target.cheek-reference.cheek;
            profile=target.profile-reference.profile;
            detail=target.detail-reference.detail;
            earWidth=Section(425,sections).y-165;
            eyeHeight=HeightOffset(target,376);
            nasalHeight=HeightOffset(target,467);
            nasalDepth=Section(467,sections).z-Section(467,NicoSections).z;
            var mix=player.identity.blend;
            float Offset(PlayerLibrary.Model source)=>
                Clamp((source.centre.x-source.mark.x)/source.span.x,-5,5);
            for(int i=0;i<3;i++)
                drift+=mix.nose[i]*(Offset(PlayerLibrary.Get(mix.sources[i]))-Offset(PlayerLibrary.Get(1)));
        }

        public static float HeightOffset(Morph target,float level)=>target.Level(level)-reference.Level(level);
    }

    HeadFit fit;

    // Measured from the ear plane. The globe, lid margins and surrounding
    // socket must recede together, including during eyelid closure.
    const float NicoSocketInset=15;
    Vector3 LibraryOrbit(float side,float d,float down,float depth)
    {
        // The lateral canthus wraps back toward the temple. Apply the same
        // offset to the lid loops and globe so a blink stays in contact.
        float outer=F(0,37,d);
        float wrap=.39f*d*F(-12,0,d)+2*outer;
        var eye=fit.socket;
        return new Vector3(side*(72+eye.x+2*s.eyeSpacing+d*(1.04f+eye.z))-2+.4f*fit.drift,
            385+fit.eyeHeight+down*(1.1f+.8f*eye.w)+.8f*outer+d*fit.lid.x,
            153-NicoSocketInset+eye.y+morph.orbitFit.y+depth-wrap);
    }

    Vector3 LibraryPoint(float angle,float level,Vector3 uv)
    {
        Vector4 row=Section(level,fit.sections);
        float c=Cos(angle),sn=Sin(angle),front=F(.10f,.62f,c);
        float x=row.y*sn,h=uv.y,ax=Abs(uv.x),d=ax-67,side=Sign(uv.x);
        float y=NicoHeight(level)+h-level+HeadFit.HeightOffset(morph,level);
        x*=1+.023f*s.faceWidth+.033f*s.jawWidth*G(h-565,59)+.043f*s.identity.chinWidth*F(561,638,h);
        // The widest plane is behind the cheek. Rotate it under the jaw
        // towards the chin to form the submental surface above the throat.
        float centre=Lerp(-19,(row.z+row.w)*.5f,F(490,644,level))+15*G(level-565,55);
        centre-=.78f*fit.profile.x*G(level-551,53);
        centre=Lerp(centre,(row.z+row.w)*.5f,F(227,150,level));
        // Make the mandibular sections rounder towards the chin. Varying
        // the section curvature keeps the front and profile extrema fixed.
        float exponent=.76f+.15f*G(level-527,67)+.44f*G(level-604,51);
        float z=centre+(c<0?(centre-row.w)*c:(row.z-centre)*Pow(c,exponent));
        var orbital=morph.orbitFit;
        var nasal=morph.noseFit;
        var jaw=morph.jawFit;
        float soft=nasal.w;
        // The brow sits on a continuous frontal plane. Carry the soft
        // tissue down the malar arch and round the mandibular angle.
        x+=sn*(jaw.x*G(h-573,54)+soft*(3*G(h-243,40)-3*G(h-319,35)));
        y+=soft*F(80,-10,z)*G(h-554,47)*9;
        y-=soft*F(65,-15,z)*G(h-469,73)*5;

        // Recess the temporal surface beneath the concha.
        x-=Sign(x)*10*G(z+35,47)*G(h-440,69);
        x+=side*G(z-32,68)*(3*G(h-412,34)-3*G(h-354,42));
        if(front>0)
        {
            z+=front*(orbital.z*G(ax-91,52)*G(h-481,62)
                +orbital.x*G(ax-32,75)*G(h-345,36)
                +orbital.y*G(d-14,50)*G(h-393,41)
                +jaw.y*G(ax,63)*G(h-618,38));
            // The malar pad rises towards the outer eye. Its lower edge
            // slopes in towards the mouth, leaving a hollow at the side.
            float cheek=h-443-fit.cheek.y+.41f*(ax-86);
            float hollow=G(ax-110,37)*G(cheek-65,44);
            z+=front*((13+fit.cheek.z+4*s.cheekbones)*G(ax-103-fit.cheek.x,52)*G(cheek,46)
                +3*G(ax-55,33)*G(h-430,49)-(2+.64f*fit.cheek.w)*hollow+4*G(ax-114,32)*G(h-552,44));
            // Carry the cheek arch toward the ear and into the temple.
            x+=side*front*(5*G(ax-120,36)*G(cheek,43)-2*hollow);

            // Independent glabella, brow arch, orbital rim and eyelid fold.
            float arch=347+.34f*fit.lid.z-8*G(d-9,24)+.004f*d*d;
            z+=front*((15+fit.lid.y+3*s.brow)*G(d,52)*G(h-arch,26)+12*G(ax,24)*G(h-342,30)
                -4*G(d,47)*G(h-376,28)+6*G(ax-111,30)*G(h-368,45));
            z-=front*NicoSocketInset*G(d,55)*G(h-378,49);
            z-=front*19*G(d-38,29)*G(h-377,31);
            z+=front*(5*G(ax,42)*G(h-315,18)+4*G(ax,29)*G(h-346,9));
            // Warp both lid loops with the same field so closure still meets.
            float offset=h-376;
            float dy=offset+(1.05f-.33f*side-.38f*G(d+26,9))*G(offset,20);
            // The lower margin bows beneath the iris and turns back up
            // before reaching the outer corner.
            dy+=(1.2f*G(d-2,14)-1.4f*G(d-23,9))*G(offset-10,7);
            float radius=Sqrt(.23f*d*d+dy*dy);
            float eye=front*F(53,31,Abs(d))*F(42,14,Abs(dy));
            if(eye>0)
            {
                float ball=Sqrt(Max(0,1156-.81f*d*d-dy*dy));
                float plane=35-.009f*d*d-.06f*d;
                float arc=dy-.008f*d*d;
                float under=dy+.009f*d*d-.06f*d;
                float fold=G(d,36)*((1.5f+.55f*fit.lid.w)*G(under-16,6)-1.5f*G(under-25,5)
                    -3*G(arc+17,4)+2*G(arc+12,5));
                float depth=Lerp(ball+1.6f,plane,F(9,27,radius))+fold;
                var edge=LibraryOrbit(side,d,dy,Max(ball+1.25f,depth));
                float seat=eye*F(46,18,radius);
                x=Lerp(x,edge.x,seat);
                y=Lerp(y,edge.y,seat);
                z=Lerp(z,edge.z,eye*F(48,14,radius));
            }
            // Round the arch and let its tail descend towards the outer eye.
            y+=front*(2.5f*G(d+22,30)-2*G(d-9,25)+4*G(d-39,17))*G(h-348,20)*F(366,355,h);

            // Broad root narrowing at the bridge, convex lobule, alar
            // grooves, paired nostril recesses and the central septum.
            float flare=fit.detail.w;
            float bridge=G(ax,21+.38f*flare+3*G(h-366,34))*G(h-411,49);
            float tip=G(ax,25+.55f*flare+2*soft)*G(h-453,26+.38f*flare+3*soft);
            float wing=G(ax-35,16+.3f*flare)*G(h-456,18);
            float projection=fit.nose.z+5*s.noseDepth+nasal.y;
            z+=front*((49+fit.nose.y+nasal.x)*bridge+(42+projection)*tip+(21+.52f*flare+nasal.z)*wing
                +7*G(ax,10)*G(h-467,9)-9*G(ax-48,8)*G(h-460,14)
                -4*G(ax,23)*G(h-480,7)-7*G(ax,21)*G(h-357,11)
                +11*G(ax,18)*G(h-501,20)+6*G(ax,21)*G(h-385,23));
            y+=front*(5*G(ax,21)*G(h-453,23)+7*wing);
            x+=side*front*(7*wing-3*G(ax-47,9)*G(h-469,14));

            // Tilt the underside of each ala. The outer wall rolls over
            // the rim into the recess before returning to the upper lip.
            float u=(ax-24)/12;
            float vN=(h-467+.23f*(ax-24))/5;
            float r=Sqrt(u*u+vN*vN);
            float patch=front*F(2.35f+.34f*soft,.83f-.22f*soft,r)*F(3,12,ax);
            float cavity=F(1.05f,.24f,r);
            x=Lerp(x,side*(25+11*u-2.6f*vN-4*cavity),patch);
            y=Lerp(y,481+fit.nasalHeight+3*Min(u*u,1.2f)+3.6f*vN-4*cavity,patch);
            // A short tip leaves less room for the wall behind the rim.
            // Taper its depth into the cheek so the return does not fold
            // back out into a second ridge below a wide nostril.
            float compact=F(0,-14,fit.nose.z);
            float recess=fit.nasalDepth+.35f*projection+.12f*fit.nose.y;
            float span=16+.27f*projection+.13f*fit.nose.y;
            float roll=compact*F(0,1.3f,vN)*F(-.5f,.7f,u);
            z=Lerp(z,241+recess-span*u-(5-3*roll)*vN-3*cavity,patch);
            // Move the entire rim with the donor's nose, including the
            // recess. Fade into the cheek before reaching the outer eye.
            float nasalMask=front*F(85,39,ax)*G(h-455,51);
            x*=1+nasalMask*(fit.nose.x+.068f*s.noseWidth);
            y+=nasalMask*.76f*fit.nose.w;
            z+=front*(nasal.z*G(ax-36,16)*G(h-464,12)-compact*3*G(ax-35,13)*G(h-478,9)
                +soft*(5*G(ax-44,10)*G(h-458,17)-3*G(ax,14)*G(h-449,12)));
            // Lower the wing around the cavity, easing the projection
            // of the tip into the plane above the upper lip.
            y+=front*soft*(5*G(ax-30,15)*G(h-461,15)+3*G(ax,17)*G(h-473,9));
            y+=front*soft*(3*G(ax-39,9)*G(h-458,11)-2*G(ax-36,11)*G(h-476,9));
            x+=front*(fit.drift-4)*G(ax,83)*G(h-492,109);

            // The mouth lining samples this same section on both sides
            // of the lip split. Keep the UV seam and effort pose together.
            float seam=532+4*G(ax-54,18)-1.4f*G(ax-20,13);
            float v=h-seam;
            float lip=F(62,34,ax);
            float cupid=G(ax-14,11);
            float upper=G(v+10+2*cupid,11);
            float lower=G(v-16+5*Pow(ax/52,2),14);
            float mouth=front*F(105,50,ax)*G(v,43);
            z+=front*(jaw.z*G(ax,58)*G(v,42)+jaw.w*lip*lower
                +soft*(4*G(ax,49)*G(v-4,38)+4*G(ax-60,26)*G(v+9,43)));
            y-=mouth*soft*3;
            x*=1-.031f*soft*mouth;
            x*=1+mouth*(.86f*fit.lips.x+.048f*s.mouthWidth);
            y+=mouth*(.75f*v*fit.lips.y+fit.lips.w*G(ax-52,14));
            z+=front*(lip*((fit.lips.z+fit.detail.z)*upper+fit.lips.z*lower)
                +(fit.detail.x+5*s.chinDepth)*G(ax,68)*G(h-613,36));
            // Wrap the corners around the dental arch while retaining
            // the lip projection at the centre of the profile.
            z-=front*11*G(ax-55,35)*G(v,46);
            z-=front*10*sn*sn*G(h-585,45);
            z+=front*(6*G(ax,61)*G(v,38)+lip*((7+cupid)*upper+7*lower-5*G(v,4))
                +3*G(ax-10,6)*G(h-496,20)-3*G(ax-54,9)*G(v-1,8)
                -4*G(ax-44-(h-476)*.39f,10)*G(h-499,35)
                -3*G(ax,42)*G(h-570,14)+6*G(ax,63)*G(h-614,36));
            // Carry the lower vermilion over a rounded pad and taper the
            // displacement gradually through the crease above the chin.
            y+=front*F(83,42,ax)*G(v,53)*(8+.72f*G(ax-20,13)
                +1.4f*G(ax-54,18)+.5f*side*G(ax-43,16)
                +7*F(0,23,v)*F(60,26,v)*G(ax,40));
        }
        y+=F(510,600,level)*F(172,36,z)*17;
        y+=F(562,629,level)*G(z-114,63)*7;
        StyleHair(uv,angle,ref x,ref y,ref z);
        return new Vector3(x,676-y,z)*Unit;
    }

    Vector3 LibraryEar(float side,float u,float v,float r,float back)
    {
        float lobe=F(-.48f,-.89f,v);
        float rim=G(r-.85f,.123f)*(1-lobe);
        float bowl=G(u+.08f,.51f)*G(v,.44f);
        float fork=G(u-.23f-.23f*v,.16f)*G(v-.1f,.67f)+G(v-.39f-.3f*u,.14f)*G(u+.14f,.38f);
        float tragus=G(u+.52f,.21f)*G(v+.14f,.2f);
        float relief=11*rim+9*fork+13*tragus-11*bowl
            +6*G(r-.47f,.12f)*F(-.5f,.2f,u)-4*G(r-.68f,.12f)*(1-lobe);
        // Sweep the helix into the temple. The lower rim rolls inward
        // through a rounded lobe before joining the rear shell.
        float x=175+16*u+10*v+relief*(1-back)+4*lobe-3*G(v-.45f,.34f)*F(.35f,.86f,u)
            -7*G(u+.75f,.25f)-6*G(u+.18f,.42f)*lobe-44*back*back;
        float y=447-66*v+6*u+2*side+3*back*v;
        float z=-36-43*u-20*v+5*lobe-5*back+6*tragus+5*G(u+.81f,.18f);
        x+=fit.earWidth+(fit.detail.y+.55f*fit.profile.y)*r*(.55f+.45f*u)
            +fit.profile.z*v*(1-back)*.56f+8*s.ears*r;
        x*=1+.023f*s.faceWidth;
        y+=fit.eyeHeight+fit.profile.w-.38f*fit.detail.y*v;
        // Round the top of the helix and move its root with the skull.
        float ear=morph.orbitFit.w;
        x+=ear*(.74f-.38f*v-.8f*v*v-.41f*u*v);
        x-=ear*.75f*G(v-.76f,.25f)*F(.25f,.76f,u);
        x+=ear*.58f*G(v-.96f,.18f)*G(u+.14f,.48f);
        z-=ear*(1.55f+u);
        y-=ear*(1.47f+.66f*v);
        return new Vector3(side*x,676-y,z)*Unit;
    }

    void FitLibraryNeck(ref Vector3 p,float angle)
    {
        float f=F(-.068f,.026f,p.y);
        p.x*=1+.105f*f-.024f*G(p.y,.032f);
        float back=F(.2f,-1,Cos(angle));
        p.z+=f*(-.012f+.006f*Cos(angle))
            +back*(.004f*G(p.y-.023f,.042f)-.0007f*G(p.y-.055f,.017f));
        // Tuck the upper neck inside the ramus. The lower ring still
        // meets the shared collar without changing its circumference.
        float narrow=F(162,122,Section(562,fit.sections).y);
        float inset=F(-.052f,.041f,p.y)*Clamp01(morph.orbitFit.w/4);
        p.x*=1-inset*(.065f+.16f*narrow);
        p.z-=inset*(.003f+.005f*narrow)*F(-.3f,.6f,Cos(angle));
    }
}
