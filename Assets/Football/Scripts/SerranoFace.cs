using UnityEngine;
using static UnityEngine.Mathf;

// Sections in the coordinate system of SerranoSheet. The third and fourth
// coordinates describe fore/aft depth measured relative to the ear root.
internal sealed partial class SerranoMesh
{
    const float Unit=.000425f;
    internal const float Crown=526*Unit;
    static readonly Vector4[] cranium={
        new(150,.5f,66,65),new(155,41,108,10),new(168,76,151,-54),
        new(191,111,181,-100),new(217,133,197,-133),new(250,148,212,-155),
        new(282,155,228,-168),new(316,159,236,-171),new(343,157,235,-169),
        new(376,156,215,-163),new(400,156,220,-153),new(427,155,227,-142),
        new(455,149,228,-127),new(482,145,233,-106),new(509,141,240,-74),
        new(537,139,240,-47),new(560,135,235,-14),new(580,128,230,18),
        new(601,113,233,43),new(620,93,235,64),new(639,68,230,92),
        new(650,46,221,122),new(655,29,212,149),new(660,.4f,185,184)
    };

    static Vector4 Section(float y,Vector4[] rings)
    {
        int i=0;
        while(i<rings.Length-2 && rings[i+1].x<y) i++;
        var a=rings[Max(0,i-1)]; var b=rings[i]; var c=rings[i+1]; var d=rings[Min(rings.Length-1,i+2)];
        float span=c.x-b.x,t=Clamp01((y-b.x)/span);
        return LerpUnclamped4(b,c,t*t*(3-2*t))+
            (c-a)*(t*(1-t)*(1-t)*span/(c.x-a.x))-(d-b)*(t*t*(1-t)*span/(d.x-b.x));
    }

    static Vector4 LerpUnclamped4(Vector4 a,Vector4 b,float f)=>a+f*(b-a);

    static float Hairline(float cos)
    {
        return 465-114*F(-1,.52f,cos)-124*F(.45f,.85f,cos)+7*F(.85f,1,cos);
    }

    Vector3 HeadPoint(float angle,float level,bool below,float blink,out Vector3 uv)
    {
        var ring=Section(level,cranium);
        float c=Cos(angle),sn=Sin(angle);
        float x=ring.y*sn, ax=Abs(x),side=Sign(x);
        float y=level,front=F(.20f,.69f,c);
        // Two separate loops meet at the canthi. Collapse their arcs over the
        // globe for closure instead of scaling a painted pair of eyes.
        float d=ax-67;
        float open=Pow(Max(0,1-d*d/(32*32)),.83f)*front;
        float seam=F(0,30,Abs(level-376));
        float corner=5.1f*G(d-31,14)+3.3f*G(d+30,8)+.38f*side;
        float aperture=below ? 9.8f+.038f*d : -8.35f+.124f*d+.51f*side;
        if(fittedHead)
        {
            // The asymmetrical arcs share both corners through closure.
            float outer=G(d-29,16),inner=G(d+30,10);
            corner=4.4f*outer+2.35f*inner+.3f*side;
            aperture=below ? 9.5f+.005f*d : -9.1f+.022f*d+.32f*side;
            open=Pow(Max(0,1-d*d/(32*32)),below?.78f:.99f)*front;
        }
        y+=(open*Lerp(aperture,6.1f,blink)+corner*front)*(1-seam);
        // Lift the Cupid's bow and turn the lip line down at the commissures.
        y+=front*(4*G(ax-54,18)-1.4f*G(ax-20,13))*G(level-532,13);
        float middle=Lerp(34,ring.z*.48f+ring.w*.52f,F(395,626,level));
        middle=Lerp(middle,65,F(214,150,level));
        float z=middle+(c<0 ? (middle-ring.w)*c : (ring.z-middle)*Pow(c,.78f));
        if(morph!=null)
        {
            uv=new Vector3(x,y,z);
            if(fittedHead) return LibraryPoint(angle,level,uv);
            return BlendedPoint(angle,level,uv);
        }
        float cheek=G(ax-93,44)*G(y-426,48);
        float nose=G(ax,26)*G(y-447,35), bridge=G(ax,21)*G(y-402,55);
        float wing=G(ax-29,13)*G(y-459,15);
        float lip=G(ax,52), bow=G(ax-13,11);
        float upperLip=G(y-522+3*bow,10),lowerLip=G(y-544,10);
        float ridge=G(ax-62,53)*G(y-343,15);
        z+=front*(16*cheek+10*ridge+6*G(ax,17)*G(y-342,36)
           +39*nose+24*bridge+22*wing-8*G(ax-24,8)*G(y-467,4)
           +lip*(10*upperLip+9*lowerLip-4*G(y-532,3.8f)-4*G(y-563,10))
           +4*G(ax-10,6)*G(y-496,17)-4*G(ax-63,10)*G(y-535,13)
           -4*G(ax-45-(y-475)*.42f,8)*G(y-495,32));
        // The rim rides just beyond the globe. Recess the upper crease and
        // build a softer roll below the lower lid, including at the outer corner.
        float globe=173+Sqrt(Max(32,34*34-.81f*d*d-(y-376)*(y-376)));
        float orbit=front*(1-F(22,42,Abs(d)))*(1-F(9,29,Abs(y-376)));
        z=Lerp(z,globe+1.26f+2.1f*G(Abs(level-376)-4,3.8f),orbit);
        z+=front*G(d,33)*(2.6f*G(y-394,6)-2.4f*G(y-360-.06f*d,3.6f));
        z-=front*G(ax-67,53)*G(y-342,22)*5;
        z+=front*(G(ax-102,45)*G(y-430,44)*3+G(ax,20)*G(y-450,16)*2);
        // Preserve the skin shell over the cornea at the crease. Account for
        // linear interpolation between the open and closed blend shape poses.
        if(front>.75f && Abs(d)<38 && Abs(y-376)<34)
            z=Max(z,globe+1.65f+.9f*G(y-360,7));
        float hair=F(Hairline(c)+14,Hairline(c)-35,y);
        uv=new Vector3(x,y,z);
        // Gentle left/right differences in the cheek and lip resting pose.
        y+=front*side*(.95f*G(ax-48,23)*G(y-532,21)+1.15f*G(ax-84,45)*G(y-435,41));
        float jaw=G(y-557,64)*F(655,583,y);
        float scale=1+s.faceWidth*.068f+s.jawWidth*.09f*jaw;
        x*=scale;
        float sockets=front*F(11,30,ax)*(1-F(99,123,ax))*G(y-376,50);
        x+=side*(sockets*(s.eyeSpacing*8+s.eyeSize*.10f*d)
             +front*(s.noseWidth*ax*.25f*(nose+wing)+s.mouthWidth*ax*.21f*G(ax,71)*G(y-529,31))
             +s.cheekbones*cheek*7);
        float chin=F(553,654,y);
        y+=s.chinLength*chin*14+sockets*s.eyeSize*(y-376)*.12f+
            front*lip*s.lipVolume*.25f*(y-532)*G(y-532,24);
        z+=front*(s.brow*ridge*11+s.cheekbones*cheek*10+s.noseDepth*(16*nose+8*bridge)
            +s.lipVolume*lip*(upperLip+lowerLip)*6)+s.chinDepth*chin*13;
        if(s.identity.active)
        {
            Sculpt(uv,front,ref x,ref y,ref z);
            StyleHair(uv,angle,ref x,ref y,ref z);
        }
        else if(s.haircut!=PlayerStudio.Cut.Shaved)
        {
            float lift=hair*(s.haircut==PlayerStudio.Cut.Coils ? 15+47*s.curlVolume : 1+6*s.curlVolume);
            if(s.haircut==PlayerStudio.Cut.Coils)
            {
                float clusters=Sin(.34f*x+.07f*y)*Sin(.29f*z-.23f*y);
                lift*=F(321,214,y)*(.955f+.16f*clusters+.068f*Sin(43*angle+.49f*y));
            }
            else
            {
                // Irregular growth across the crown, tapering to skin at the fade.
                float tuft=Sin(.20f*x+.18f*y)*Cos(.21f*z-.25f*y);
                float density=F(243,182,y);
                lift*=.66f+density*(.28f*tuft+.18f*Sin(.35f*x+.18f*z));
            }
            float top=F(349,157,y);
            x+=sn*lift*(1-top*.58f)*F(393,266,y); y-=top*lift; z+=c*lift*(1-top);
        }
        // Draw the underside of the jaw toward the hyoid rather than
        // terminating the chin in a point.
        y-=F(562,657,y)*Lerp(31,2,F(67,196,z));
        y+=21*G(z-103,57)*F(556,630,y);
        z-=F(546,644,y)*5;
        return new Vector3(x,676-y,z)*Unit;
    }

    // Lower lip, jaw and beard share this field. The seam follows the
    // mouth width control. The nostril wings widen a little with exertion.
    static Vector3 Effort(Vector3 uv,bool lower)
    {
        float x=Abs(uv.x),y=uv.y,front=F(83,166,uv.z);
        float jaw=F(524,592,y)*F(0,164,uv.z);
        float brow=G(y-341,18)*G(x-49,34)*front;
        float aperture=Pow(Clamp01(1-x*x/(54*54)),1.4f)*front;
        float lip=aperture*G(y-532,lower?32:17);
        float flare=G(x-28,16)*G(y-463,17)*front;
        float cheek=G(x-91,38)*G(y-423,37)*front;
        return Unit*new Vector3(Sign(uv.x)*(flare*2.7f-brow*1.8f-lip*1.4f),
            -jaw*10-brow*3.1f+(lower?-14:2)*lip+1.6f*cheek+flare,
            -jaw*3+(lower?-1.35f:.8f)*lip+1.7f*cheek);
    }

    // Concentrate the circumferential grid around the lips and eyes.
    static float Longitude(float raw) => raw-.43f*Sin(raw);

    // The recessed strip meets both lip boundaries throughout the breathing pose.
    void Mouth(int sides)
    {
        int half=s.spectator?(fittedHead?12:6):23;
        Grid(2*half+1,12,(i,j)=>{
            float angle=Longitude((i-half)*Tau/sides);
            var edge=HeadPoint(angle,532,true,0,out var uv);
            float t=j/11f;
            float depth=Sin(PI*t);
            var position=edge-Vector3.forward*(depth*.0036f);
            var delta=Vector3.Lerp(Effort(uv,false),Effort(uv,true),t);
            Add(head,position,MouthLining,new Vector3(uv.x,t,depth),strain:delta);
        },true,false);
    }

    int upperLidRow,faceColumns;

    internal void Face()
    {
        if(s.identity.blend.Active) morph=new Morph(s.identity.blend);
        if(fittedHead) fit=new HeadFit(morph,s);
        int sides=s.spectator?48:192,cut=s.spectator?20:80;
        int lipRow=s.spectator?34:134,steps=s.spectator?46:178;
        if(fittedHead && s.spectator)
        {
            // Sample the nose and the two lid loops at half studio density.
            sides=96;
            cut=32;
            lipRow=60;
            steps=72;
        }
        upperLidRow=pos.Count+cut*sides;
        faceColumns=sides;
        float Level(int row)
        {
            if(row<=cut) return Lerp(150,376,row/(float)cut);
            if(fittedHead && row<=lipRow)
            {
                // Redistribute the existing rows around the nostril rim.
                // The eyelid, mouth and expression seams stay at their UVs.
                float k=53f*(row-cut-1)/(lipRow-cut-1);
                if(k<=13) return Lerp(376,412,k/13f);
                if(k<=25) return Lerp(412,457,(k-13)/12f);
                if(k<=38) return Lerp(457,477,(k-25)/13f);
                return Lerp(477,532,(k-38)/15f);
            }
            if(row<=lipRow) return Lerp(376,532,(row-cut-1f)/(lipRow-cut-1));
            return Lerp(532,660,(row-lipRow-1f)/(steps-lipRow-1));
        }
        Grid(sides,steps+1,(i,j)=>{
            float angle=Longitude(Tau*i/sides),y=Level(j);
            var p=HeadPoint(angle,y,j>cut,s.restingLids,out var uv);
            Vector3 closure=Abs(y-376)<31 ? HeadPoint(angle,y,j>cut,1,out _)-p : Vector3.zero;
            var strain=Effort(uv,j>lipRow);
            Add(head,p,FaceSkin,uv,blink:closure,strain:strain+Squint*closure);
            if(j%4==0 && i%4==0 && p.y>.098f && p.z>-.04f) headSamples.Add(p);
        },true,true,(i,j)=>j==cut+1 || j==lipRow+1);
        Mouth(sides);
        for(int side=-1;side<=1;side+=2)
        {
            // Independent eyeballs, 29 mm diameter at reference height.
            DetailGrid(56,35,14,9,(i,j)=>{
                float phi=PI*(j/34f-.5f),a=Tau*i/56;
                float dx=34*Cos(phi)*Sin(a),dy=34*Sin(phi),dz=34*Cos(phi)*Cos(a);
                float wx=67*(1+.068f*s.faceWidth)+s.eyeSpacing*8;
                var point=Unit*new Vector3(side*wx+dx*1.11f*(1+.068f*s.faceWidth+.10f*s.eyeSize),300+dy*(1+.12f*s.eyeSize),173+dz);
                if(morph!=null)
                {
                    var eye=OrbitPoint(side,dx*side*1.11f,-dy,dz);
                    point=Unit*new Vector3(eye.x,676-eye.y,eye.z);
                }
                else if(s.identity.active)
                {
                    point.x*=1+.023f*s.faceWidth;
                    point.y-=Unit*EyeTilt(dx*1.11f*side);
                }
                Add(head,point,Eye,new Vector3(dx*1.11f,dy,side),blink:Vector3.back*.00075f,
                    strain:Vector3.back*(Squint*.00075f));
            });
            LidEdge(side,false);
            LidEdge(side,true);
            if(s.identity.blend.sources.x>0)
            {
                LidReturn(side,false);
                LidReturn(side,true);
            }
            if(!s.spectator) Lashes(side);
            // Roll the outer helix back into the skull. The lobule is
            // broader and flatter than the cartilage above it.
            DetailGrid(72,34,18,12,(i,j)=>{
                float a=Tau*i/72, t=j/33f;
                float back=F(.75f,1,t);
                float r=.001f+.999f*Sin(t*1.99f)-.36f*back*back;
                float u=Sin(a)*r,v=Cos(a)*r;
                float lobe=F(-.45f,-.89f,v);
                float helix=G(r-.86f,.14f)*(1-lobe);
                float ridge=7*helix+4*G(r-.49f,.13f)-6*G(r,.36f);
                float x=(163+15*u+ridge+4*v+s.ears*8*r+6*lobe-36*back)*(1+.068f*s.faceWidth);
                float z=24-30*u-10*v+ridge-4*back-4*helix;
                float y=445-56*v+6*u+2*side-5*F(.3f,1,u)*F(.1f,.88f,v);
                y+=7*back*v+4*F(.20f,.85f,-u)*v;
                if(fittedHead)
                {
                    Add(head,LibraryEar(side,u,v,r,back),Ear,new Vector3(u,v,side*(1+back)));
                    return;
                }
                if(morph!=null)
                {
                    x=x/(1+.068f*s.faceWidth)+Section(427,morph.rings).y-155;
                    x+=morph.detail.y*r*(.55f+.45f*u);
                    x*=1+.023f*s.faceWidth;
                    y+=morph.Level(427)-427;
                }
                else if(s.identity.active) x*=1+.023f*s.faceWidth;
                Add(head,Unit*new Vector3(side*x,676-y,z),Ear,new Vector3(u,v,side*(1+back)));
            },side<0);
        }
        if(s.haircut!=PlayerStudio.Cut.Shaved) Groom();
        if(s.identity.active) HairDetails();
        if(!s.spectator && s.stubble>.09f) Beard();
    }

    // Close the space between the skin and the eyeball at grazing angles.
    // Follow the exact face columns at both LODs to keep blinks watertight.
    void LidReturn(int side,bool lower)
    {
        int first=0,last=0;
        float At(int i)=>Longitude(i*Tau/faceColumns);
        while(156*Sin(At(first+1))<35) first++;
        while(156*Sin(At(last))<99) last++;
        Grid(last-first+1,2,(i,j)=>{
            float a=side*At(first+i);
            var open=HeadPoint(a,376,lower,s.restingLids,out var uv);
            var delta=HeadPoint(a,376,lower,1,out _)-open;
            float u=Clamp((Abs(uv.x)-67)/32,-1,1);
            var inset=new Vector3(-side*u*12,0,-10-9*u*u)*(Unit*j);
            if(fittedHead) inset*=F(1,.77f,Abs(u));
            Add(head,open+inset,LidMargin,new Vector3(u,j,lower?1:0),
                blink:delta,strain:delta*Squint);
        },lower!=(side==1),false);
    }

    void LidEdge(int side,bool lower)
    {
        Grid(61,5,(i,j)=>{
            float u=i/30f-1, t=j/4f;
            float a=side*Asin((67+31.7f*u)/156);
            var open=HeadPoint(a,376,lower,s.restingLids,out _);
            var shut=HeadPoint(a,376,lower,1,out _);
            float width=F(1,.75f,Abs(u))*(lower?1.69f:2.16f);
            var lip=Unit*new Vector3(0,(lower?-1:1)*width*(t-.32f),.36f+Sin(PI*t)*.81f);
            var delta=shut-open;
            Add(head,open+lip,LidMargin,new Vector3(u,t,lower?1:0),blink:delta,strain:delta*Squint);
        },lower==(side==1),false);
    }

    void Lashes(int side)
    {
        var random=new System.Random(481+side);
        float Roll()=>(float)random.NextDouble();
        for(int i=0;i<100;i++)
        {
            bool lower=i>=66;
            float t=(lower?(i-66+Roll())/34f:(i+Roll())/66f);
            float angle=side*Asin(Lerp(44,95,t)/156f);
            Vector3 start=HeadPoint(angle,376,lower,s.restingLids,out _);
            Vector3 closed=HeadPoint(angle,376,lower,1,out _);
            float length=Lerp(.0017f,.0033f,Roll())*(lower?.72f:1)*F(0,.3f,t);
            Vector3 growth=new Vector3(side*(t-.25f+.25f*Roll()),lower?-.88f:.55f+.4f*Roll(),.82f)*length;
            Vector3 spread=Vector3.right*(.000056f+Roll()*.000058f);
            int k=pos.Count;
            var colour=new Vector3(Roll()*.6f,0,lower?-2:-1);
            Vector3 delta=closed-start,tip=delta-Vector3.up*growth.y*.9f;
            Add(head,start-spread,Hair,colour,blink:delta,strain:Squint*delta);
            Add(head,start+spread,Hair,colour,blink:delta,strain:Squint*delta);
            Add(head,start+growth,Hair,colour,blink:tip,strain:Squint*tip);
            indices.Add(k); indices.Add(k+1); indices.Add(k+2);
        }
    }

    // Short, tapered hairs add a soft silhouette at the jaw and underside
    // of the chin. Sample the customized surface for both root and growth.
    void Beard()
    {
        var random=new System.Random(2144);
        float Roll()=>(float)random.NextDouble();
        for(int i=0;i<11200*s.stubble;i++)
        {
            float angle=(Roll()-.5f)*3.72f;
            float y=Lerp(468,657,1-Pow(Roll(),1.79f));
            float start=572-75*F(.31f,1.56f,Abs(angle))+6*Sin(13*angle);
            if(y<start+Roll()*33) continue;
            if(s.identity.active && (s.identity.beard==SquadIdentity.Beard.Moustache ||
                (s.identity.beard==SquadIdentity.Beard.Goatee && Abs(angle)>.52f))) continue;
            var p=HeadPoint(angle,y,true,0,out var uv);
            var movement=Effort(uv,y>=532);
            Vector3 tangent=(HeadPoint(angle+.015f,y,true,0,out _)-p).normalized;
            Vector3 down=(HeadPoint(angle,y+2,true,0,out _)-p).normalized;
            Vector3 normal=Vector3.Cross(down,tangent).normalized;
            Vector3 direction=(down*.68f+normal*(.42f+.66f*Roll())+tangent*(Roll()-.52f)).normalized;
            float len=(.0011f+.0033f*Roll())*s.stubble*Lerp(.33f,1.33f,F(565,650,y));
            float twist=Roll()*PI;
            Vector3 width=(tangent*Cos(twist)+down*Sin(twist))*(.000063f+Roll()*.000078f);
            var col=new Vector3(.18f+.70f*Roll(),0,1);
            int k=pos.Count;
            Add(head,p-width-normal*.00023f,Hair,col,strain:movement);
            Add(head,p+width-normal*.00023f,Hair,col,strain:movement);
            Add(head,p+direction*len,Hair,col+Vector3.up,strain:movement);
            indices.Add(k); indices.Add(k+1); indices.Add(k+2);
        }
    }

    // Each guide creates a group of bent ribbons. Neighbouring groups share
    // comb direction, with individual twists and different tapered tips.
    void Groom()
    {
        if(s.identity.blend.sources.x>0)
        {
            LibraryGroom();
            return;
        }
        var rng=new System.Random(18451);
        float Roll()=>(float)rng.NextDouble();
        bool crop=s.haircut==PlayerStudio.Cut.Crop;
        int guides=s.spectator?260:crop?4350:4900;
        for(int i=0;i<guides;i++)
        {
            float a=Tau*Roll(), c=Cos(a);
            float edge=Min(Hairline(c)-13,221+F(.84f,-.92f,c)*107);
            // Break up the leading edge with groups of short, forward hairs.
            edge+=F(.67f,.98f,c)*(3+3*Sin(29*a)+2*Sin(61*a));
            if(s.identity.active) edge+=s.identity.hairline*F(.3f,1,c);
            float y=Lerp(151,edge,Pow(Roll(),.91f));
            var p=HeadPoint(a,y,false,0,out _);
            Vector3 across=(HeadPoint(a+.014f,y,false,0,out _)-p).normalized;
            Vector3 down=(HeadPoint(a,y+1.4f,false,0,out _)-p).normalized;
            Vector3 normal=Vector3.Cross(down,across).normalized;
            down=Vector3.Cross(across,normal);
            float fade=F(edge,edge-63,y);
            float clump=Sin(p.x*439+p.z*263)+.58f*Sin(p.y*703-p.z*199);
            Vector3 comb=Vector3.ProjectOnPlane(new Vector3(.35f,0,.84f),normal);
            Vector3 flow=(comb+down*(F(.75f,1,c)*F(185,224,y)*1.45f)+across*(.48f*clump+Roll()-.49f)+down*(Roll()-.54f)).normalized;
            float maxLength=(.0036f+.00396f*Roll())*(.73f+.62f*s.curlVolume);
            maxLength*=Lerp(.44f,1,fade)*(crop?1:1.55f);
            if(s.identity.active)
            {
                var style=s.identity.style;
                if(style==SquadIdentity.Style.Buzz) maxLength*=.19f;
                if(style==SquadIdentity.Style.SidePart) maxLength*=.45f;
                if(style==SquadIdentity.Style.Waves) maxLength*=.72f;
                if(style==SquadIdentity.Style.Crest) maxLength*=.2f+.8f*G(p.x,.032f);
                if(style==SquadIdentity.Style.TopKnot || style==SquadIdentity.Style.SidePart ||
                   style==SquadIdentity.Style.Quiff || style==SquadIdentity.Style.Waves)
                {
                    var path=style==SquadIdentity.Style.TopKnot ? Vector3.back :
                        new Vector3(s.identity.part,.1f,style==SquadIdentity.Style.Waves?.94f:-.43f);
                    flow=(Vector3.ProjectOnPlane(path,normal)+.22f*flow).normalized;
                    maxLength*=style==SquadIdentity.Style.TopKnot?.4f:1.55f;
                }
            }
            float lift=.33f+Roll()*.48f;
            float colour=Roll();
            int count=2+(Roll()<.72f?1:0);
            for(int j=0;j<count;j++)
            {
                float twist=Tau*Roll();
                var widthAxis=across*Cos(twist)+down*Sin(twist);
                float len=maxLength*(.68f+.48f*Roll());
                var root=p+widthAxis*(Roll()-.5f)*.0019f-normal*.00029f;
                var dir=(flow+widthAxis*(Roll()-.5f)*.86f).normalized;
                var mid=root+len*(dir*.33f+normal*(lift*.64f+.12f));
                var tip=root+len*(dir*.79f+normal*(lift+.17f*(Roll()-.5f))
                                  +across*(crop?.14f:.42f)*clump);
                var w=widthAxis*Lerp(.000115f,.000264f,Roll());
                var uv=new Vector3(colour*.59f+.41f*Roll(),0,0);
                int k=pos.Count;
                Add(head,root-w,Hair,uv);
                Add(head,root+w,Hair,uv);
                uv.y=.51f;
                Add(head,mid-w*.61f,Hair,uv);
                Add(head,mid+w*.61f,Hair,uv);
                uv.y=1;
                Add(head,tip,Hair,uv);
                indices.Add(k); indices.Add(k+1); indices.Add(k+2);
                indices.Add(k+2); indices.Add(k+1); indices.Add(k+3);
                indices.Add(k+2); indices.Add(k+3); indices.Add(k+4);
            }
        }
    }
}
