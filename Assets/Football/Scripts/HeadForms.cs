using UnityEngine;
using static UnityEngine.Mathf;

// Absolute sections of four original neutral heads. Coordinates are in the
// rig's .425 mm units. Each row gives vertical landmark, half breadth,
// anterior depth and posterior depth. Only the landmark order is shared.
internal sealed partial class SerranoMesh
{
    static readonly Vector4[][] forms={
        // A. Long vault, recessed orbits, narrow mandible, projecting chin.
        new Vector4[]{
            new(150,.5f,55,54),new(155,35,102,5),new(170,69,137,-60),
            new(195,98,173,-119),new(223,121,191,-150),new(250,135,205,-168),
            new(278,143,218,-179),new(311,145,229,-186),new(339,144,234,-184),
            new(372,146,212,-177),new(397,146,216,-161),new(428,149,222,-148),
            new(454,143,225,-131),new(484,137,229,-106),new(512,132,233,-68),
            new(539,130,236,-40),new(563,124,229,-4),new(585,115,225,25),
            new(605,102,233,54),new(626,83,236,74),new(644,62,233,107),
            new(656,40,225,132),new(662,23,215,159),new(666,.4f,190,189)},
        // B. Broad, short face, wide ramus, low blunt chin, flatter midface.
        new Vector4[]{
            new(150,.5f,61,60),new(154,49,111,11),new(165,86,153,-46),
            new(185,124,187,-91),new(212,147,203,-128),new(243,159,216,-145),
            new(276,168,227,-153),new(312,172,231,-157),new(340,173,229,-156),
            new(375,172,215,-149),new(397,172,217,-144),new(420,171,226,-131),
            new(448,167,229,-115),new(474,163,232,-100),new(500,159,237,-78),
            new(525,155,239,-57),new(545,151,233,-30),new(564,141,227,-1),
            new(586,126,230,30),new(606,106,232,57),new(623,81,224,91),
            new(633,63,212,117),new(639,38,199,147),new(644,.4f,178,177)},
        // C. Forward cheek plane and maxilla, rounded forehead, compact chin.
        new Vector4[]{
            new(150,.5f,73,72),new(157,43,123,18),new(171,81,165,-44),
            new(193,114,197,-94),new(218,136,216,-128),new(249,149,227,-152),
            new(286,155,233,-169),new(324,156,233,-174),new(351,156,229,-170),
            new(384,158,222,-162),new(405,162,232,-151),new(429,166,241,-137),
            new(457,163,244,-119),new(483,156,248,-94),new(511,150,253,-66),
            new(539,143,255,-38),new(560,136,247,0),new(580,126,235,33),
            new(598,110,232,62),new(617,90,229,88),new(632,62,222,117),
            new(643,40,211,142),new(649,23,200,163),new(653,.4f,184,183)},
        // D. Wide temple, sloping forehead, high angular cheek and tapered chin.
        new Vector4[]{
            new(150,.5f,45,44),new(154,43,89,-1),new(168,81,132,-61),
            new(189,117,166,-101),new(216,141,184,-139),new(250,156,196,-162),
            new(284,162,207,-177),new(321,163,219,-184),new(349,159,221,-180),
            new(381,155,205,-171),new(404,160,212,-161),new(425,160,221,-149),
            new(453,154,222,-132),new(479,146,224,-114),new(507,134,228,-84),
            new(535,126,229,-48),new(561,117,222,-19),new(584,110,219,9),
            new(605,96,224,38),new(624,78,229,68),new(641,56,224,101),
            new(653,34,214,129),new(660,19,201,155),new(664,.4f,179,178)}
    };

    sealed class Morph
    {
        public readonly Vector4[] rings=new Vector4[cranium.Length];
        public readonly float[] height=new float[cranium.Length];
        public readonly Vector4 socket, lidShape, nasal, lips, cheek, detail, profile;
        public readonly Vector4 orbitFit,noseFit,jawFit;
        static Vector4 Combine(Vector4 w,Vector4 a,Vector4 b,Vector4 c,Vector4 d)
            =>w.x*a+w.y*b+w.z*c+w.w*d;

        readonly bool library;
        public Morph(FaceBlend mix)
        {
            if(mix.sources.x>0)
            {
                library=true;
                var a=PlayerLibrary.Get(mix.sources.x);
                var b=PlayerLibrary.Get(mix.sources.y);
                var c=PlayerLibrary.Get(mix.sources.z);
                // The cheek and ear belong to the skull, while the orbital
                // rim follows the same source weights as the moving eye.
                orbitFit=Combine(mix.eyes,a.orbitFit,b.orbitFit,c.orbitFit,default);
                var skullFit=Combine(mix.skull,a.orbitFit,b.orbitFit,c.orbitFit,default);
                orbitFit.z=skullFit.z;
                orbitFit.w=skullFit.w;
                noseFit=Combine(mix.nose,a.noseFit,b.noseFit,c.noseFit,default);
                jawFit=Combine(mix.mouth,a.jawFit,b.jawFit,c.jawFit,default);
                for(int i=0;i<rings.Length;i++)
                {
                    float level=cranium[i].x;
                    var w=Vector4.Lerp(mix.skull,mix.mouth,.78f*F(448,619,level));
                    var row=Combine(w,a.rings[i],b.rings[i],c.rings[i],default);
                    height[i]=row.x;
                    rings[i]=new Vector4(level,row.y,row.z,row.w);
                }
                // Fair small sampling errors in the jaw outline while preserving
                // the measured cheek and chin anchors.
                var measured=(Vector4[])rings.Clone();
                for(int i=12;i<=20;i++)
                    rings[i].y=.44f*measured[i].y+.28f*(measured[i-1].y+measured[i+1].y);
                // Jaw corner follows the lower face. Ear spread, inclination
                // and placement follow the skull, including after a reroll.
                profile=Combine(mix.skull,a.profile,b.profile,c.profile,default);
                profile.x=Combine(mix.mouth,a.profile,b.profile,c.profile,default).x;
                socket=Combine(mix.eyes,a.socket,b.socket,c.socket,default);
                // Bring globe and moving rims forward together where the
                // cheek projects far beyond the lower lid.
                socket.y+=Clamp((rings[11].z-socket.y-44)*.74f,0,13);
                lidShape=Combine(mix.eyes,a.lid,b.lid,c.lid,default);
                nasal=Combine(mix.nose,a.nose,b.nose,c.nose,default);
                lips=Combine(mix.mouth,a.mouth,b.mouth,c.mouth,default);
                cheek=Combine(mix.skull,a.cheek,b.cheek,c.cheek,default);
                detail=new Vector4(
                    Combine(mix.mouth,a.detail,b.detail,c.detail,default).x,
                    Combine(mix.skull,a.detail,b.detail,c.detail,default).y,
                    Combine(mix.mouth,a.detail,b.detail,c.detail,default).z,
                    Combine(mix.nose,a.detail,b.detail,c.detail,default).w);
                return;
            }
            // Assemble the cage once. The weights change smoothly from
            // the zygoma through the dental arch to the mandible.
            for(int i=0;i<rings.Length;i++)
            {
                float level=cranium[i].x;
                var w=Vector4.Lerp(mix.skull,mix.mouth,.72f*F(447,607,level));
                var row=Combine(w,forms[0][i],forms[1][i],forms[2][i],forms[3][i]);
                height[i]=row.x;
                rings[i]=new Vector4(level,row.y,row.z,row.w);
            }
            // Eye center spacing, globe depth, fissure width and openness.
            socket=Combine(mix.eyes,new(63,169,.96f,.92f),new(73,175,1.04f,.88f),
                new(70,180,1.04f,1.11f),new(65,168,.98f,1.06f));
            // Outer corner slope, brow relief, peak height and lower lid roll.
            lidShape=Combine(mix.eyes,new(.048f,15,339,3),new(-.129f,10,346,4),
                new(.04f,6,335,2),new(-.083f,14,343,4));
            // Alar width scale, bridge projection, tip projection and drop.
            nasal=Combine(mix.nose,new(.86f,32,45,7),new(1.13f,16,36,-4),
                new(1.27f,17,26,-3),new(.93f,25,39,-4));
            // Mouth width scale, vermilion scale, projection and corner slope.
            lips=Combine(mix.mouth,new(.91f,.8f,8,2),new(1.12f,.96f,10,-2),
                new(1.10f,1.16f,12,1),new(.93f,1.10f,11,-4));
            // Cheek apex, height, relief, and hollow below the zygoma.
            cheek=Combine(mix.skull,new(89,432,13,6),new(100,421,12,1),
                new(91,435,17,-4),new(98,422,14,5));
        }

        public float Level(float h)
        {
            int i=0;
            while(i<height.Length-2 && cranium[i+1].x<h) i++;
            float span=cranium[i+1].x-cranium[i].x;
            float t=InverseLerp(cranium[i].x,cranium[i+1].x,h);
            float y=Lerp(height[i],height[i+1],t);
            if(!library) return y;
            // Continuous tangents avoid a hard ridge below the lip when
            // a long midface meets a shorter chin.
            int a=Max(0,i-1),b=Min(height.Length-1,i+2);
            float slope0=(height[i+1]-height[a])/(cranium[i+1].x-cranium[a].x);
            float slope1=(height[b]-height[i])/(cranium[b].x-cranium[i].x);
            float diff=height[i+1]-height[i];
            return y+t*(1-t)*((1-t)*(span*slope0-diff)-t*(span*slope1-diff));
        }
    }

    Morph morph;

    Vector3 OrbitPoint(float side,float d,float down,float depth)
    {
        if(fittedHead) return LibraryOrbit(side,d,down,depth);
        var eye=morph.socket;
        return new Vector3(side*(eye.x+2*s.eyeSpacing+d*eye.z),
            morph.Level(376)+down*eye.w+d*morph.lidShape.x,eye.y+depth);
    }

    Vector3 BlendedPoint(float angle,float level,Vector3 uv)
    {
        // uv labels corresponding features and expression seams, independent
        // of the new head's dimensions. Build all three coordinates afresh.
        var row=Section(level,morph.rings);
        float c=Cos(angle),sn=Sin(angle),face=F(.20f,.69f,c);
        float ax=Abs(uv.x),side=Sign(uv.x),h=uv.y,d=ax-67;
        float x=row.y*sn, y=morph.Level(level)+h-level;
        float centre=Lerp(34,(row.z+row.w)*.5f,F(395,626,level));
        centre=Lerp(centre,(row.z+row.w)*.5f,F(214,150,level));
        float z=centre+(c<0?(centre-row.w)*c:(row.z-centre)*Pow(c,.78f));
        var n=morph.nasal;
        var m=morph.lips;
        var cheek=morph.cheek;
        var lid=morph.lidShape;
        float tip=G(ax,26)*G(h-448,31),ala=G(ax-29,13)*G(h-459,15);
        float bridge=G(ax,20)*G(h-405,53);
        float bow=G(ax-14,12),upper=G(h-522+3*bow,10),lower=G(h-544,10);
        float lip=G(ax,54),mouth=F(93,56,ax)*G(h-532,36);
        float chin=F(561,638,h);
        float noseArea=F(64,31,ax)*G(h-452,44);
        float malar=G(ax-cheek.x,43)*G(h-cheek.y,45);
        float brow=G(d,48)*G(h-lid.z,17);
        x*=1+.023f*s.faceWidth+.033f*s.jawWidth*G(h-565,59)+.043f*s.identity.chinWidth*chin;
        x+=uv.x*face*((n.x-1+.068f*s.noseWidth)*noseArea+(m.x-1+.048f*s.mouthWidth)*mouth);
        y+=face*(n.w*noseArea+mouth*((h-532)*(m.y-1)+m.w*G(ax-52,14))
            +side*(G(ax-56,22)*G(h-532,20)+G(ax-85,47)*G(h-431,43)));
        z+=face*((cheek.z+4*s.cheekbones)*malar-cheek.w*G(ax-107,35)*G(h-498,44)
            +(lid.y+3*s.brow)*brow+6*G(ax,17)*G(h-344,34)
            +(n.z+5*s.noseDepth)*tip+n.y*bridge)+5*s.chinDepth*chin;
        z+=face*(21*ala-9*G(ax-24,8)*G(h-467,5)
                +lip*(m.z*(upper+.94f*lower)-5*G(h-532,4)-5*G(h-563,10))
                +4*G(ax-10,6)*G(h-496,17)-5*G(ax-59,11)*G(h-534,14)
                -4*G(ax-45-(h-475)*.42f,9)*G(h-496,33));
        // Do not pull a square patch of skin down onto the globe. Fit the
        // marginal lid exactly, then carry the tarsal plate outward into
        // the orbital bone. Fade with the *radial* distance to the fissure.
        float orbit=face*F(55,33,Abs(d))*F(35,13,Abs(h-376));
        if(orbit>0)
        {
            float globe=Sqrt(Max(32,1156-.81f*d*d-(h-376)*(h-376)));
            float roll=lid.w*G(h-394,6)-2*G(h-360,4);
            var rim=OrbitPoint(side,d,h-376,globe+2.2f+1.4f*G(Abs(level-376)-4,4)+roll);
            x=Lerp(x,rim.x,orbit);
            y=Lerp(y,rim.y,orbit);
            z=Lerp(z,rim.z,orbit);
            if(face>.75f && Abs(d)<38 && Abs(h-376)<34)
                z=Max(z,morph.socket.y+globe+1.91f);
        }
        StyleHair(uv,angle,ref x,ref y,ref z);
        y-=F(562,657,level)*Lerp(31,2,F(67,196,z));
        y+=21*G(z-103,57)*F(556,630,level);
        z-=F(546,644,level)*5;
        return new Vector3(x,676-y,z)*Unit;
    }
}
