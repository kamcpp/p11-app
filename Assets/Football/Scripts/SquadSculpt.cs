using UnityEngine;
using static UnityEngine.Mathf;
using Style=SquadIdentity.Style;

internal sealed partial class SerranoMesh
{
    // Use the original texture landmarks as the undeformed coordinates.
    // Move the eye surfaces and eyelids through the same local shear.
    float EyeTilt(float d)=>s.identity.tilt*d*.146f;

    void Sculpt(Vector3 uv,float front,ref float x,ref float y,ref float z)
    {
        var id=s.identity;
        float ax=Abs(uv.x),h=uv.y,d=ax-67,side=Sign(uv.x);
        float face=F(12,150,uv.z);
        float chin=F(540,623,h);
        float cheek=G(h-477,68)*G(ax-105,50);
        float orbit=front*F(8,33,ax)*F(133,98,ax)*F(46,27,Abs(h-376));
        float mouth=G(h-534,36)*G(ax,80)*front;
        float nose=G(h-455,44)*G(ax,41)*front;
        float brow=G(h-340,21)*G(d,55)*front;
        x*=1+.023f*s.faceWidth-.037f*s.jawWidth*G(h-557,64)
            +.025f*s.jawWidth*G(h-514,101)
            +.081f*id.chinWidth*chin+.035f*id.forehead*G(h-259,72)
            +.032f*id.fullness*G(h-494,65)*F(52,119,ax);
        x+=side*(s.noseWidth*ax*.096f*nose+s.mouthWidth*ax*.10f*mouth);
        y+=id.length*19*F(394,639,h)*Lerp(.36f,1,face)
            +id.noseLength*10*nose+EyeTilt(d)*orbit
            -brow*(id.arch*8*G(d-14,32)+s.brow*3)
            +mouth*(s.lipVolume*.19f*(h-533)-3*id.fullness);
        z+=id.fullness*cheek*9*face+id.forehead*8*G(h-276,58)*front
            +id.bridge*10*G(ax,18)*G(h-418,36)*front
            +s.noseDepth*6*nose+id.chinWidth*6*chin*face
            +s.chinDepth*8*chin*face+s.brow*5*brow;
    }

    // Large masses remain visible on the match mesh. The fine strand pass
    // follows the displaced surface, including asymmetric parts and fades.
    void StyleHair(Vector3 uv,float a,ref float x,ref float y,ref float z)
    {
        var id=s.identity;
        float c=Cos(a),sn=Sin(a),h=uv.y;
        float top=F(331,162,h), patch=F(276,199,h),front=F(18,166,uv.z);
        float mask=F(Hairline(c)+id.hairline+3,Hairline(c)+id.hairline-58,h);
        if(mask<=0 || id.style==Style.Shaved) return;
        float u=id.part*uv.x, size=.73f+.42f*s.curlVolume;
        float tufts=Sin(.118f*uv.x+.07f*h+Sin(.097f*uv.z))*Cos(.137f*uv.z-.086f*h+.77f*Sin(.159f*u));
        tufts=.55f*tufts+.33f*Sin(.167f*uv.z+.142f*h)*Sin(.152f*u+.096f*uv.z);
        float ridge=Sin(.079f*u+.044f*uv.z+.89f*Sin(.038f*uv.z+.071f*h));
        if(id.blend.sources.x>0)
        {
            float drift=Sin(.046f*uv.z+.057f*uv.x)*2.7f+Sin(.093f*h);
            tufts=.68f*tufts+.38f*Sin(.22f*u+drift)*Cos(.163f*uv.z+1.6f*drift);
            ridge=.44f*ridge+.56f*Sin(.14f*u+.09f*uv.z+drift);
        }
        float lift=0,sweep=0,forward=0;
        switch(id.style)
        {
            case Style.Buzz: lift=2; break;
            case Style.Crop: lift=patch*(15+6*tufts)+2; forward=10*patch*front; break;
            case Style.Curls: lift=patch*(46+10*tufts+2*ridge); break;
            case Style.RoundCoils:
                lift=F(358,248,h)*(65+8*tufts+1.6f*ridge);
                break;
            case Style.Quiff:
                lift=patch*(28+front*38+3*ridge);
                forward=front*patch*15;
                sweep=19*patch;
                break;
            case Style.SidePart:
                lift=patch*(18+front*20+2*ridge)*(1-.38f*G(u+76,15));
                sweep=patch*24*F(-86,-35,u);
                break;
            case Style.Crest:
                lift=(47+5*tufts)*G(uv.x,60)*F(383,219,h);
                break;
            case Style.TopKnot:
                lift=(10+1.4f*ridge)*F(408,260,h);
                forward=-22*top;
                break;
            case Style.Twists: lift=patch*(30+6*tufts); break;
            case Style.Waves:
                lift=F(369,223,h)*(34+6*ridge+4*tufts);
                sweep=16*patch;
                forward=23*front*patch;
                break;
        }
        if(id.blend.sources.x>0)
        {
            // The underlying masses support the visible locks. Pull in the
            // inflated temples and break the symmetrical high crown.
            if(id.style==Style.RoundCoils) lift*=.42f;
            if(id.style==Style.Curls || id.style==Style.Quiff) lift*=.54f;
            if(id.style==Style.Crest) lift*=.41f;
            if(id.style==Style.Waves || id.style==Style.SidePart) lift*=.64f;
            if(id.style==Style.Twists) lift*=.43f;
            if(id.style==Style.Crop) lift*=.74f;
            lift*=.93f+.13f*Sin(u*.031f)*F(151,192,h);
            sweep*=.59f;
            forward*=.57f;
        }
        lift*=mask*size;
        // Taper directional offsets to zero at the pole to keep the cap closed.
        float radial=F(150,205,h)*.81f;
        x+=sn*lift*radial+id.part*sweep*mask;
        y-=top*lift;
        z+=c*lift*radial*.78f+forward*mask;
    }

    void HairDetails()
    {
        if(s.identity.style==Style.TopKnot)
        {
            var centre=HeadPoint(PI,201,false,0,out _)+new Vector3(0,.009f,-.012f);
            bool library=s.identity.blend.sources.x>0;
            if(library) centre+=new Vector3(.003f,.014f,.004f);
            int sides=s.spectator?18:library?106:48,rows=s.spectator?11:library?50:25;
            Grid(sides,rows,(i,j)=>{
                float a=Tau*i/sides,t=PI*(j/(rows-1f)-.5f);
                float r=Cos(t)*(.029f+.002f*Sin(9*a+3*t)+.001f*Sin(17*a-t));
                if(library)
                {
                    float rope=Sin(15*a+7*t+.7f*Sin(6*t))+.37f*Sin(37*a+21*t);
                    r*=.87f+.074f*rope;
                    Add(head,centre+new Vector3(r*Sin(a),.023f*Sin(t),r*Cos(a)),Hair,
                        new Vector3(.46f+.32f*rope,t/PI+.5f,.25f));
                    return;
                }
                Add(head,centre+new Vector3(r*Sin(a),.026f*Sin(t),r*Cos(a)),Hair,
                    new Vector3(.38f+.25f*Cos(13*a+5*t),.5f,0));
            });
        }
        if(s.identity.style!=Style.Twists || s.identity.blend.sources.x>0) return;
        int count=36,around=s.spectator?5:9,steps=s.spectator?6:11;
        for(int k=0;k<count;k++)
        {
            float a=k*2.399963f+.09f*Sin(k*11.7f);
            float level=157+71*(k+.5f)/count;
            var root=HeadPoint(a,level,false,0,out _);
            var radial=new Vector3(Sin(a),0,Cos(a));
            var tangent=new Vector3(Cos(a),0,-Sin(a));
            float length=.017f+.009f*Sin(k*7.26f)+.008f*F(157,226,level);
            Grid(around,steps,(i,j)=>{
                float t=j/(steps-1f),phi=Tau*i/around;
                var axis=radial*length+Vector3.up*(.052f-.089f*t);
                var cross=Vector3.Cross(tangent,axis.normalized);
                var centre=root+radial*(length*t-.003f)+Vector3.up*(.052f*t-.0445f*t*t-.006f)
                    +tangent*(.007f*t*Sin(k+.8f*t));
                float r=(.0053f+.00054f*Sin(3*phi+28*t+k))*(1-.98f*F(.78f,1,t));
                Add(head,centre+r*(tangent*Cos(phi)+cross*Sin(phi)),Hair,
                    new Vector3(.39f+.19f*Sin(2*phi+32*t),t,0));
            });
        }
    }
}
