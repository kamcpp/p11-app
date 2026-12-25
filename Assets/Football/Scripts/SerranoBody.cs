using UnityEngine;
using static UnityEngine.Mathf;

// Cross-sections are height, half-width, depth radius and forward shift in mm.
// Cloth is constructed directly around the rest joints and weighted at the seams.
internal sealed partial class SerranoMesh
{
    static Vector3 Ring(Vector4[] rows,float mm,float a)
    {
        Vector4 r=Section(mm,rows);
        return new Vector3(Sin(a)*r.y,mm,r.w+Cos(a)*r.z)*.001f;
    }

    // The torso and sleeves use the same boundary loop and chest weights.
    // Duplicate only the texture seam, keeping the positions coincident.
    const int Radius=14, Row=71, Around=Radius*8;
    readonly Vector3[,] armhole=new Vector3[2,Around];

    static int SeamIndex(int u,int v)
    {
        if(u==Radius) return (v+Around)%Around;
        if(v==Radius) return 2*Radius-u;
        if(u==-Radius) return 4*Radius-v;
        return 6*Radius+u;
    }

    internal void Trunk()
    {
        var neckRows=new Vector4[]{
            new(-149,79,72,-12),new(-102,68,64,-10),new(-60,69,66,-13),
            new(-19,62,58,-8),new(22,57,56,-4),new(68,55,56,1),new(94,52,50,5)};
        DetailGrid(72,44,24,14,(i,j)=>{
            float a=Tau*i/72;
            var p=Ring(neckRows,Lerp(-149,94,j/43f),a);
            if(fittedHead) FitLibraryNeck(ref p,a);
            p.z+=Max(0,Cos(a))*(.004f*G(p.y+.022f,.009f)*G(p.x,.01f)
                +.003f*G(Abs(p.x)-.036f-.22f*p.y,.012f));
            Add(head,p,Neck,p,chest,1-F(-.092f,.032f,p.y));
        });
        var jersey=new Vector4[]{
            new(-54,181,125,0),new(-27,180,123,1),new(12,169,117,1),
            new(68,160,113,3),new(102,164,116,2),new(177,159,114,4),
            new(258,171,127,2),new(321,183,128,3),new(380,190,126,-2),
            new(421,188,115,-5),new(451,175,102,-6),new(470,142,93,-4),
            new(487,96,84,0),new(493,75,79,3),new(498,64,69,6)};
        Grid(112,91,(i,j)=>{
            int side=i<56?1:-1, u=side*((side==1?28:84)-i), v=j-Row;
            float r=Max(Abs(u),Abs(v));
            float atSeam=1-F(Radius,Radius+5,r);
            float cornerScale=Lerp(1,r/Max(1,Sqrt(u*u+v*v)),atSeam);
            float a=Tau*(i+side*u*(1-cornerScale))/112,c=Cos(a),sn=Sin(a);
            float t=(Row+cornerScale*v)/90f;
            float y=Lerp(-54,493,t);
            var p=Ring(jersey,y,a);
            float top=F(370,493,y),under=G(y-60,80),fold=Sin(7*a+.05f*y+1.6f*Sin(3*a));
            float flank=Pow(Abs(sn),2);
            float tension=y-138*Abs(sn)+24*Sin(4*a)+19*sn;
            float drape=(.0012f*Sin(a*13+.013f*y)+.0009f*Sin(23*a-.008f*y))*(1-top)
                +under*(.0028f*fold+.0023f*Sin(103*p.y+5*sn+fold))
                +(.0042f*G(tension-28,10)-.0032f*G(tension-43,8)+.0048f*G(tension-73,12))*flank
                +.0031f*G(y-264,73)*flank*Sin(.112f*y-17*c+3*sn)
                +.0011f*G(y+44,4);
            float chestFold=y-342-58*Abs(sn)+14*sn+9*Sin(a*5);
            drape+=flank*(.0031f*G(chestFold,8)-.0024f*G(chestFold-12,6)
                +.0022f*G(chestFold+28,7))*(1-top);
            drape+=G(y-322,90)*.0016f*Sin(20*a+.015f*y+2*Sin(6*a));
            drape+=G(y-203,88)*.0024f*Sin(16*a-.009f*y+Sin(a*6));
            // Give the underarm a gusset instead of spanning the torso's full width.
            drape*=1-F(475,493,y);
            float taper=F(398,290,y)*F(195,284,y);
            p.x*=1-.275f*taper*Pow(Abs(sn),6);
            p.x=p.x*Lerp(Lerp(s.waist,s.chest,F(.07f,.32f,p.y)),1,top)+sn*drape;
            p.z+=c*drape+.006f*Max(c,0)*G(Abs(p.x)-.079f,.048f)*G(p.y-.34f,.054f);
            // Leave room for the front of the shorts under the lower binding.
            p.z+=.008f*Max(c,0)*G(y+49,42)*G(Abs(p.x)-.093f,.068f);
            p.y=(p.y+(.054f-s.hem+.004f*Sin(4*a))*(1-t)-top*Pow(Max(c,0),1.65f)*.060f)*s.torso;
            if(r==Radius) armhole[(side+1)/2,SeamIndex(u,v)]=p;
            var uv=new Vector3(p.x/.182f,t,c);
            Add(chest,p,Top,uv,hips,1-F(.0f,.19f,p.y));
            if(j%4==0 && i%4==0 && p.z>.04f && y>165 && y<410) chestSamples.Add(p);
        },skip:(i,j)=> ((i+56-Radius)%56<2*Radius && j>Row-Radius && j<=Row+Radius));
        if(coach)
        {
            // Stand collar widens at the base to meet the dipped jacket opening.
            Grid(56,12,(i,j)=>{
                float a=Tau*i/56,t=j/11f,c=Cos(a);
                var p=new Vector3(Sin(a)*Lerp(.089f,.078f,t),
                    Lerp(.477f-.074f*Pow(Max(0,c),1.65f),.515f-.031f*Max(0,c),t)*s.torso,
                    c*Lerp(.099f,.079f,t));
                Add(chest,p,Rib,new Vector3(Sin(a),t,c));
            });
            return;
        }
        // Ribbed binding follows the dipped front neckline.
        Grid(112,10,(i,j)=>{
            float a=Tau*i/112,t=j/9f,c=Cos(a);
            var p=Ring(jersey,493+5*t,a);
            p.y=(p.y+.002f*t+.0009f*Sin(PI*t)-.060f*Pow(Max(0,c),1.65f))*s.torso;
            p.z-=.0038f*t*Max(c,0);
            Add(chest,p,Rib,new Vector3(Sin(a),t,c));
        });
    }

    // Horizontal cross sections of the arm plate. The elbow, wrist and
    // knuckles are fixed landmarks in bind space for both hands.
    static readonly Vector4[] armPlate={
        new(-672,580,105,1339),new(-647,577,112,1282),new(-617,572,104,1210),
        new(-590,565,86,1140),new(-572,559,71,1090),new(-534,533,79,996),
        new(-488,506,94,880),new(-444,476,104,765),new(-396,458,119,646),
        new(-350,451,111,536),new(-312,430,112,450),new(-282,430,100,377),
        new(-232,438,125,262),new(-167,438,139,112),new(-92,438,139,96)
    };

    static Vector3 ArmUV(float mm,float outer,float forward)
    {
        var row=Section(mm,armPlate);
        return new Vector3(row.y+row.z*forward,row.w,outer);
    }

    internal void Arm(int side,Transform arm,Transform fore,Transform wrist,Transform[] digits)
    {
        var armRows=new Vector4[]{
            new(-572,25,31,0),new(-548,27,32,0),new(-503,32,38,2),
            new(-429,42,49,5),new(-380,44,52,5),new(-347,41,46,3),
            new(-313,36,39,-2),new(-280,38,43,0),new(-235,44,55,0),
            new(-184,49,58,1),new(-92,51,59,1)};
        float elbowY=fore.localPosition.y,forearmY=wrist.localPosition.y;
        bool longSleeve=coach || (s.GeneratedKeeper && s.identity.blend.sources.x>0);
        int wristRing=pos.Count;
        DetailGrid(48,81,48,24,(i,j)=>{
            float a=Tau*i/48,y=Lerp(-572,-92,j/80f);
            var p=Ring(armRows,y,a);
            // Keep the source plate and skin weights in their authored
            // coordinates, but pin the sculpt to the fitted joint centres.
            p.y=y>=-312 ? -y/312f*elbowY : elbowY-(y+312)/260f*forearmY;
            // Taper only the covered upper arm, relative to the adjustable
            // cuff. This leaves clearance when the shoulder rotates backwards.
            float covered=F(0,43,p.y*1000+s.sleeves*1000-11*side*Sin(a));
            float strength=Lerp(1,s.arms,F(-572,-450,y))*(1-.46f*covered);
            if(longSleeve) strength*=1-.29f*F(-420,-370,y);
            p.x*=strength;
            p.z*=strength;
            // Work in mirrored anatomical directions, tapering the extensor
            // group into the ulna and keeping the point of the elbow distinct.
            float sn=Sin(a),c=Cos(a),outer=side*sn;
            float biceps=G(y+225,58)*G(c-.98f,.39f);
            float triceps=G(y+231,67)*G(c+.71f,.44f);
            float radial=G(y+388,78)*G(c-.22f-.004f*(y+395),.40f)*F(0,.84f,outer);
            float ulnar=G(y+421,84)*G(c+.69f,.25f)*F(-.2f,.74f,outer);
            float crease=G(y+316+7*outer,10)*Max(0,c);
            float elbow=G(y+313,18)*Max(0,-c);
            float relief=.005f*biceps+.0028f*triceps+.0048f*radial+.0022f*ulnar
                -.0037f*crease+.0048f*elbow+.002f*G(y+548,12)*G(outer-.88f,.28f);
            relief*=F(-572,-555,y);
            p.x+=side*.004f*G(y+384,55)*F(-572,-555,y)+sn*relief;
            p.z+=c*relief;
            // Flatten the inner upper arm where the close swing presses
            // against the side of the jersey, tapering out above the elbow.
            p.x+=side*.014f*F(-.36f,-1,outer)*G(y+199,73);
            var uv=ArmUV(y,outer,c);
            if(y< -535)
                Add(fore,p-fore.localPosition,ArmSkin,uv,wrist,F(-535,-572,y));
            else
                Add(arm,p,ArmSkin,uv,fore,1-F(-368,-256,y));
        });
        DetailGrid(Around,38,Around,10,(i,j)=>{
            float a=Tau*i/Around, t=j/37f, sn=Sin(a), c=Cos(a);
            float outward=side*sn;
            Vector3 rim=armhole[(side+1)/2,side>0?i:(Around-i)%Around]-arm.localPosition;
            var cuff=new Vector3(sn*.053f*s.arms,-s.sleeves-.011f*outward,.064f*c*s.arms);
            float travel=rim.y-cuff.y;
            // Keep the cuff cylindrical, then follow the slope of the clavicle.
            var b=cuff+new Vector3(.007f*sn,.47f*travel,.019f*c);
            var d=rim+new Vector3(side*.061f*F(-.52f,.98f,outward),
                -travel*Lerp(.36f,.056f,F(-.27f,.96f,outward)),.006f*c);
            float h=1-t;
            var p=cuff*(h*h*h)+b*(3*h*h*t)+d*(3*h*t*t)+rim*(t*t*t);
            float crease=t+.16f*outward+.025f*Sin(3*a)+.078f*Cos(a);
            float gather=.0018f*Sin(14*a+6*t)*G(t-.48f,.31f)
                +.0042f*G(crease-.34f,.06f)-.0029f*G(crease-.405f,.032f)
                +.0039f*G(crease-.52f,.049f)+.0015f*G(t-.069f,.031f)
                +.0027f*G(crease-.245f,.043f)*G(outward+.24f,.59f);
            p+=new Vector3(sn,0,c)*gather*F(1,.86f,t);
            float weight=F(.21f,1,t);
            // Store the local outward direction and side so both sleeves
            // can follow the respective fabric panels at the armholes.
            Add(arm,p,Sleeve,new Vector3(outward,t,c+side*2),chest,weight);
        });
        if(longSleeve)
        {
            // Carry the actual cuff over the elbow, using the same joint
            // centres and bending field as the arm inside the cloth.
            DetailGrid(Around,47,Around,15,(i,j)=>{
                float a=Tau*i/Around, sn=Sin(a), c=Cos(a), outer=side*sn;
                float t=j/46f;
                float start=-s.sleeves-.011f*outer;
                float h=Lerp(elbowY+(coach ? .99f : .40f)*forearmY,start,t);
                float y=h>=elbowY ? h/elbowY*(-312) : -312-260*(h-elbowY)/forearmY;
                float load=G(y+318,59), drape=t+.072f*outer+.026f*Sin(4*a);
                float fold=(.0036f*Sin(42*drape+2*c)+.0018f*Sin(71*drape))*load
                    +.0011f*Sin(12*a+18*t)+.0022f*G(t-.065f,.026f);
                var p=Ring(armRows,y,a);
                p.y=h;
                p.x=(p.x+.009f*sn)*s.arms+sn*fold;
                p.z=(p.z+.011f*c)*s.arms+c*fold;
                float seam=.0015f*G(.069f,.031f);
                var edge=new Vector3(sn*(.053f*s.arms+seam),h,c*(.064f*s.arms+seam));
                p=Vector3.Lerp(p,edge,F(.66f,1,t));
                Add(arm,p,Sleeve,new Vector3(outer,t-1,c+side*2),fore,1-F(-368,-256,y));
            });
        }
        if(!s.GeneratedKeeper || !KeeperGlove(side,wrist,fore))
            Hand(side,wrist,wristRing,digits);
    }

    static Mesh[] keeperGloves;
    bool KeeperGlove(int side,Transform wrist,Transform fore)
    {
        // Opening another studio scene can unload the native meshes while
        // the managed array remains cached between player previews.
        if(keeperGloves==null || System.Array.Exists(keeperGloves,mesh=>!mesh))
            keeperGloves=AuthoredScenery.Load("KeeperGlove","Latex fingers and palm","Molded backhand pads",
                "Fitted wrist knit","Palm grip and strap trim");
        if(keeperGloves==null) return false;
        for(int piece=0;piece<keeperGloves.Length;piece++)
        {
            var mesh=keeperGloves[piece];
            int start=pos.Count;
            foreach(var point in mesh.vertices)
            {
                var p=new Vector3(point.x*side,point.y,point.z);
                Add(wrist,p,22,new Vector3(piece,0,0),fore,Mathf.InverseLerp(-.004f,.031f,p.y)*.83f);
            }
            var triangles=mesh.triangles;
            for(int j=0;j<triangles.Length;j+=3)
            {
                indices.Add(start+triangles[j]);
                indices.Add(start+triangles[j+(side>0?1:2)]);
                indices.Add(start+triangles[j+(side>0?2:1)]);
            }
        }
        return true;
    }

    void Hand(int side,Transform wrist,int wristRing,Transform[] digits)
    {
        var palm=new Vector4[]{new(-102,.1f,.1f,5),new(-97,10,27,6),new(-86,16,39,3),new(-52,21,44,3),
            new(-23,24,38,0),new(-10,24,32,0),new(0,25,31,0)};
        Grid(48,21,(i,j)=>{
            float a=Tau*i/48;
            var p=Ring(palm,Lerp(-102,0,j/21f),a);
            // Follow the four knuckles across the back of the hand.
            float back=F(.18f,.85f,side*Sin(a))*G(p.y+.084f,.014f);
            for(int f=0;f<4;f++)
                p.x+=side*.0021f*back*G(p.z-.031f+.0205f*f,.007f);
            p.x+=side*.004f*Sin(-p.y*31)*F(0,.026f,-p.y);
            Add(wrist,p,ArmSkin,ArmUV(-572+1000*p.y,side*Sin(a),Cos(a)));
        });
        // Share the wrist loop so the normal and position remain continuous
        // through forearm twist and hand flexion.
        int last=pos.Count-48;
        for(int i=0;i<48;i++)
        {
            int next=(i+1)%48;
            indices.Add(last+i); indices.Add(last+next); indices.Add(wristRing+i);
            indices.Add(wristRing+i); indices.Add(last+next); indices.Add(wristRing+next);
        }
        for(int f=0;f<5;f++)
        {
            bool thumb=f==4;
            Vector3 Centre(float t)=>FingerCentre(side,f,t);
            var proximal=digits[3*f];
            var middle=digits[3*f+1];
            var distal=digits[3*f+2];
            DetailGrid(16,25,8,13,(i,j)=>{
                float a=Tau*i/16,t=j/24f;
                float cap=Clamp01((t-.895f)/.105f);
                float r=(thumb?.0137f:f==3?.0091f:.0103f)*(1-.192f*t+.052f*Cos(15*t))
                    *Sqrt(Max(.0001f,1-cap*cap));
                r*=1+.03f*G(t-.405f,.079f)+.028f*G(t-.695f,.056f);
                Vector3 axis=(Centre(t-.03f)-Centre(t+.03f)).normalized;
                Vector3 u=Vector3.Cross(axis,Vector3.forward).normalized;
                Vector3 v=Vector3.Cross(u,axis);
                var p=Centre(t)+r*(u*Sin(a)+v*Cos(a));
                // Bury each root inside the palm and fade into the webbing
                // before the finger starts to bend away from its neighbours.
                float web=1-F(0,.27f,t);
                p.y+=web*.005f;
                p.z*=1-web*(thumb?.28f:.19f);
                p.x*=1-web*.27f;
                // Two influences per ring. The base stays in the palm and
                // the soft transitions coincide with the two skin creases.
                var uv=new Vector3(t+2*f,Cos(a),side*Sin(a));
                if(t<.25f) Add(wrist,p,Digit,uv,proximal,F(0,.18f,t));
                else if(t<.55f) Add(proximal,p-Centre(0),Digit,uv,middle,F(.29f,.52f,t));
                else Add(middle,p-Centre(.405f),Digit,uv,distal,F(.59f,.80f,t));
            },true);
        }
    }

    const int PanelHalf=36, PanelRows=70, PanelWidth=PanelHalf*2+1;
    readonly int[] shortsStart=new int[2];

    // Two leg openings become one waist above the inseam. Both halves
    // have identical positions and pelvis weights along the centre seam.
    void Shorts(int side,Transform thigh)
    {
        shortsStart[side<0?0:1]=pos.Count;
        const int half=PanelHalf, split=36;
        Grid(PanelWidth,PanelRows,(i,j)=>{
            float arc=(i-half)/(float)half;
            float a=PI*arc;
            float outward=Cos(a),front=-Sin(a);
            if(i==0 || i==2*half) front=0;
            float mm=(j-split)*5-140;
            // Roll the facing back inside the opening before rising to the hip.
            float inset=0;
            if(j<4)
            {
                mm=j==0?-270:j==1?-293:j==2?-299.6f:-300;
                inset=j==0?18:j==1?4:j==2?2:1;
            }
            float rise=F(-300,-140,mm),belt=F(-117,-23,mm);
            float join=F(-205,-140,mm);
            float seam=F(.34f,1,Abs(arc));
            float upper=F(-140,-58,mm);
            float width=Lerp(88,92,rise)*s.thighs;
            float deep=Lerp(94,103,rise)*Lerp(1,s.thighs,.57f);
            float x=101+outward*width;
            float z=front*deep;
            x=Lerp(x,101*(1+outward),join*seam);
            float theta=arc*PI*.5f;
            float waist=Lerp(180,157,belt)*s.waist;
            float topDepth=Lerp(116,96,belt);
            float transition=Lerp(F(-178,-53,mm),upper,seam);
            float waistArc=Max(0,Cos(theta));
            x=Lerp(x,waist*Pow(waistArc,1.49f),transition);
            z=Lerp(z,-topDepth*Sin(theta)-5,transition);
            // Oblique tension lines start at the outer seam and decay into
            // the front panel. Keep the hem straight across the quadriceps.
            float h=mm+300;
            float diagonal=h-88+outward*48+13*side+11*front;
            float crease=(3.9f*G(diagonal,15)-2.6f*G(diagonal-18,9))*front*front;
            float pleat=2.2f*Sin(7*a+.009f*h+side)*G(h-74,76);
            float fall=3*G(arc-.14f+.00054f*h,.06f)-2.1f*G(arc-.22f+.00054f*h,.048f);
            float fold=(crease+pleat+fall)*F(0,39,h)*(1-belt)*(1-seam);
            float edge=.85f*G(h-5,3)+.52f*G(h-13,2)-inset;
            x+=outward*(fold+edge);
            z+=front*(fold+edge);
            float y=mm+((300-1000*s.shorts)+5*outward-2*front)*(1-rise);
            var p=.001f*new Vector3(side*(x-101),y,z);
            float frontPanel=F(-.64f,.8f,front);
            float anchor=Lerp(-39,-32,frontPanel);
            float release=Lerp(-196,-171,frontPanel);
            float pin=Lerp(F(release,anchor,mm),F(-229,-140,mm),seam);
            Add(thigh,p,Short,new Vector3(arc,j<3?-h:h,side),hips,pin);
        },side<0,false);
    }

    // Relax the long folds in two extreme poses once at build time. Project
    // the correction back to bind space so normal skinning can apply it in
    // motion. Keep the stitched waist, inseam and folded hem fixed.
    void FitShortsPose(Mesh mesh,int leg,bool forward)
    {
        int start=shortsStart[leg],count=PanelRows*PanelWidth;
        var pivot=root.InverseTransformPoint(bones[weights[start].boneIndex0].position);
        var turn=Quaternion.Euler(forward?-63:57,0,0);
        var posed=new Vector3[count];
        int pelvis=Bone(hips);
        float ThighWeight(int i)
        {
            var w=weights[start+i];
            return w.boneIndex0==pelvis?w.weight1:w.weight0;
        }
        for(int i=0;i<count;i++)
        {
            Vector3 p=pos[start+i]-pivot;
            posed[i]=Vector3.Lerp(p,turn*p,ThighWeight(i));
        }
        var delta=new Vector3[pos.Count];
        for(int row=6;row<PanelRows-3;row++)
        for(int col=0;col<PanelWidth;col++)
        {
            int i=row*PanelWidth+col;
            var uv=surface[start+i];
            float panel=F(-.48f,.31f,forward?-uv.x:uv.x)*(1-F(.61f,.99f,Abs(uv.x)));
            float strength=F(5,19,row)*F(63,47,row)*panel;
            if(strength<=0) continue;
            // Average symmetric neighbours to soften compression without
            // flattening the entire silhouette between the two anchors.
            int span=Min(25,Min(row-3,PanelRows-1-row));
            Vector3 correction=Vector3.zero;
            for(int d=1;d<=span;d++)
                correction+=.5f*(posed[i-d*PanelWidth]+posed[i+d*PanelWidth])-posed[i];
            Vector3 move=Vector3.ClampMagnitude(correction/span,.033f)*strength*(forward?.83f:1f);
            // Invert the two-bone blend in the sagittal plane.
            float t=ThighWeight(i);
            Vector3 axis=Vector3.Lerp(Vector3.up,turn*Vector3.up,t);
            float det=axis.sqrMagnitude;
            delta[start+i]=new Vector3(move.x,(move.y*axis.y+move.z*axis.z)/det,
                (move.z*axis.y-move.y*axis.z)/det);
        }
        mesh.AddBlendShapeFrame(ShortsPoseName(leg,forward),100,delta,null,null);
    }

    internal static string ShortsPoseName(int leg,bool forward)=>
        (leg==0?"Left":"Right")+(forward?" shorts lift":" shorts extension");

    internal void Leg(int side,Transform thigh,Transform shin,Transform foot)
    {
        float knee=shin.localPosition.y,ankle=foot.localPosition.y;
        if(coach)
        {
            Shorts(side,thigh);
            // Taper from the existing hip panel into an articulated trouser leg.
            Grid(32,45,(i,j)=>{
                float a=Tau*i/32,t=j/44f;
                float y=Lerp(knee+ankle-.021f,-.245f,t);
                float crease=G(y-knee,.09f)+.6f*G(t-.14f,.10f);
                float fold=.0038f*crease*Sin(76*t+2*Sin(3*a)+side)+.0016f*Sin(8*a+4*t);
                float width=.045f+.041f*F(0,.91f,t)+fold;
                var p=new Vector3(width*Sin(a),y,(width+.009f)*Cos(a)-.009f*G(t-.37f,.18f));
                Add(thigh,p,Short,new Vector3(side*a,t,side),shin,1-F(knee-.09f,knee+.09f,y));
            });
            Boot(side,foot);
            return;
        }
        var muscle=new Vector4[]{new(-145,51,61,-5),new(-100,55,61,-6),new(-61,53,60,-2),
            new(-33,54,60,1),new(-9,57,62,3),new(14,59,63,3),new(40,58,63,2),
            new(74,62,69,2),new(115,70,78,1),new(151,75,84,-1),new(208,68,76,-2)};
        DetailGrid(72,81,24,26,(i,j)=>{
            float a=Tau*i/72,y=Lerp(-145,208,j/80f);
            float outwards=side*Sin(a),c=Cos(a),front=Max(0,c);
            var p=Ring(muscle,y,a);
            float hidden=F(-s.shorts-.012f,-s.shorts+.049f,knee+p.y);
            float size=Lerp(1,s.thighs,F(0,108,y))*(1-hidden*.24f);
            // Rounded patella, tendon below it, medial teardrop and the
            // flatter lateral sweep of the quadriceps above the joint.
            float cap=G(y-3,26)*G(outwards+.035f,.46f);
            float tendon=G(y+32,27)*G(outwards-.04f,.25f);
            float inner=G(y-56,36)*G(outwards+.64f,.31f);
            float outer=G(y-96,54)*G(outwards-.76f,.36f);
            float hollow=G(y-28-15*outwards,13)*G(outwards-.39f,.39f);
            float volume=front*(.010f*cap+.0036f*tendon+.008f*inner+.006f*outer-.003f*hollow);
            volume+=.0032f*G(y+2,18)*G(Abs(outwards)-.94f,.19f);
            volume+=Max(-c,0)*(.005f*G(Abs(outwards)-.53f,.22f)*G(y-25,57)-.005f*G(y,16));
            p.x=p.x*size+Sin(a)*volume;
            p.z=p.z*size+c*volume;
            p.y+=knee;
            float span=47+19*front;
            Add(thigh,p,Skin,new Vector3(Sin(a),y,c+2*side),shin,1-F(-span,span,y));
        });
        Shorts(side,thigh);
        var stocking=new Vector4[]{new(0,34,42,-5),new(60,35,44,-6),new(135,39,51,-11),
            new(219,51,63,-13),new(275,60,70,-13),new(310,62,73,-11),
            new(355,61,72,-6),new(401,59,70,0),new(440,60,71,0)};
        DetailGrid(48,58,16,20,(i,j)=>{
            float a=Tau*i/48,t=j/57f;
            float h=Lerp(ankle-.018f,-s.sockDrop,t);
            var p=Ring(stocking,410*t,a);
            float bunch=t+.011f*Sin(2*a+t*8);
            float size=Lerp(1,s.calves,F(.2f,.74f,t))+.003f*Sin(75*t+2*Sin(a))*(1-F(.45f,.85f,t))
                +.024f*F(.97f,1,t)+.025f*G(bunch-.096f,.017f)
                +.018f*G(bunch-.18f,.016f)+.014f*G(bunch-.858f,.011f);
            float cuff=F(.87f,1,t);
            p.x=Lerp(p.x*size,.055f*Sin(a),cuff);
            p.z=Lerp(p.z*size,.062f*Cos(a)-.002f,cuff);
            p.y=h-.006f*Cos(a)*t;
            Add(shin,p,Sock,new Vector3(Sin(a),t,Cos(a)));
        });
        Boot(side,foot);
    }

    void Boot(int side,Transform foot)
    {
        // Longitudinal stations run from the heel cup to the toe box.
        var last=new Vector4[]{new(-83,5,8,-33),new(-77,27,34,-27),new(-57,36,47,-21),
            new(-22,39,54,-15),new(12,40,49,-18),new(46,41,42,-26),new(79,45,33,-35),
            new(105,50,27,-41),new(138,48,22,-46),new(166,40,19,-48),new(186,19,13,-48),new(192,2,3,-49)};
        Vector3 Flex(Vector3 p)=>Vector3.up*.016f*F(.099f,.191f,p.z);
        DetailGrid(44,61,22,21,(i,j)=>{
            float a=Tau*i/44,mm=Lerp(-83,192,j/60f);
            var r=Section(mm,last);
            var p=.001f*new Vector3(-Sin(a)*r.y-side*9*F(50,165,mm),r.w+r.z*Cos(a),mm);
            p.y=Lerp(p.y,-.074f+.011f*F(.124f,.19f,p.z),F(-.010f,-.062f,p.y)*F(-83,-64,mm));
            Add(foot,p,Shoe,new Vector3(Sin(a),mm,Cos(a)),flex:Flex(p));
        });
        if(coach)
        {
            Grid(40,5,(i,j)=>{
                float a=Tau*i/40,t=j/4f;
                var p=new Vector3(.045f*Sin(a),-.0895f+.026f*t,.054f+.135f*Cos(a));
                Add(foot,p,Sole,p);
            });
        }
        else for(int j=0;j<10;j++)
        {
            float z=j<4?-.05f+.042f*(j/2):.071f+.035f*((j-4)/2);
            float x=(j%2==0?1:-1)*(j<4?.017f:.025f)-side*.006f*F(.06f,.15f,z);
            DetailGrid(12,5,6,3,(u,k)=>{
                float a=Tau*u/12,r=k==0?.006f:.0085f;
                var p=new Vector3(x+r*Sin(a),-.089f+.0095f*k,z+r*Cos(a));
                Add(foot,p,Orange,p,flex:Flex(p));
            });
        }
        for(int j=0;j<6;j++)
        {
            float z=22+12*j;
            DetailGrid(10,14,5,6,(u,k)=>{
                float a=Tau*u/10,x=Lerp(-21,21,k/13f);
                var r=Section(z+x*.12f,last);
                float y=r.w+r.z*Sqrt(1-x*x/(r.y*r.y));
                var p=.001f*new Vector3(x,y+1+1.5f*Cos(a),z+x*.12f+1.5f*Sin(a));
                Add(foot,p,Lace,p);
            });
        }
    }
}
