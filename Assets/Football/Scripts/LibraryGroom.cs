using UnityEngine;
using static UnityEngine.Mathf;
using Style=SquadIdentity.Style;

internal sealed partial class SerranoMesh
{
    // Geometry grows from the fitted head. A guide owns a small lock of
    // ribbons, so the strands share the flow but separate at the tips.
    void LibraryGroom()
    {
        var id=s.identity;
        var style=id.style;
        var rng=new System.Random(unchecked(314153*id.blend.sources.x+937*id.blend.sources.y+(int)style));
        float Roll()=>(float)rng.NextDouble();
        float Noise()=>Roll()*2-1;
        bool buzz=style==Style.Buzz, coil=style==Style.RoundCoils;
        bool curl=style==Style.Curls || coil, wave=style==Style.Waves;
        bool shortCut=buzz || style==Style.Crop, knot=style==Style.TopKnot;
        bool crest=style==Style.Crest, twist=style==Style.Twists;
        bool far=s.spectator;
        int guides=far?(buzz?95:240):(buzz?4200:curl?2120:1930);
        int steps=far?3:buzz?2:shortCut?4:curl?9:6;
        float volume=.76f+.48f*s.curlVolume;
        for(int k=0;k<guides;k++)
        {
            float a=Tau*Roll(),c=Cos(a),sn=Sin(a);
            float front=F(.46f,.95f,c);
            float edge=Hairline(c)+id.hairline+4*Sin(17*a)+2*Sin(51*a);
            // Most coverage belongs on the crown. Leave short guard hairs on
            // the temples and enough room for the ears below the fade.
            float extent=Min(edge-7,248+F(.8f,-.95f,c)*(knot?130:101));
            float y=Lerp(152,extent,Pow(Roll(),.95f));
            if(crest && y>245 && Abs(sn)>.84f+.16f*Roll()) continue;
            if(crest && y>282 && c<.35f) continue;
            var root=HeadPoint(a,y,false,0,out _);
            Vector3 across=(HeadPoint(a+.014f,y,false,0,out _)-root).normalized;
            Vector3 down=(HeadPoint(a,y+1.4f,false,0,out _)-root).normalized;
            Vector3 normal=Vector3.Cross(down,across).normalized;
            down=Vector3.Cross(across,normal);
            float crown=F(303,207,y),fringe=front*F(177,239,y);
            float clump=Sin(root.x*262+root.z*143+1.8f*Sin(root.y*305));
            float part=id.part;
            float side=F(-.038f,-.028f,part*root.x);
            Vector3 axis=new Vector3(.20f*part,-.18f,1);
            if(knot) axis=new Vector3(-sn*.58f,.64f,-1);
            else if(style==Style.SidePart) axis=new Vector3(part*(2*side-1),.35f,-.62f);
            else if(style==Style.Quiff) axis=new Vector3(part*.85f,.73f,-.57f);
            else if(crest) axis=new Vector3(-.43f*sn+.35f*clump,.64f,.58f);
            else if(wave) axis=new Vector3(.83f*part,.05f,.52f);
            else if(curl || twist) axis=new Vector3(.39f*clump,-.3f,.62f);
            float crop=F(313,218,y);
            axis=Vector3.Lerp(knot?Vector3.back:Vector3.down,axis,crop);
            var flow=(Vector3.ProjectOnPlane(axis,normal)+across*(.22f*clump+.14f*Noise())+down*.09f*Noise()).normalized;
            var cross=Vector3.Cross(normal,flow).normalized;
            float length=buzz?.0019f:shortCut?.0105f:knot?.021f:twist?.009f:coil?.013f:curl?.023f:.029f;
            length*=volume*(1+.23f*Noise())*Lerp(.16f,1,crown);
            if(style==Style.Quiff || style==Style.SidePart) length*=.86f;
            if(curl || wave) length*=1.11f;
            if(crest) length*=.19f+.62f*G(root.x,.048f);
            if(curl || wave) length*=.82f;
            if(shortCut) length*=Lerp(.44f,1,F(edge,edge-29,y));
            float bend=(coil?.0043f:curl?.0071f:wave?.0057f:.0039f)*crown;
            if(buzz || shortCut || knot) bend*=.23f;
            float phase=coil?Roll()*Tau:root.x*172+root.z*71+Noise()*.39f;
            float twistRate=coil?10.3f:curl?6.7f:wave?4.6f:2.4f;
            float arch=buzz?.0009f:shortCut?.003f:knot?.0016f:coil?.0039f:curl?.007f:.0068f;
            if(style==Style.Quiff) arch+=fringe*.005f;
            float tint=.15f+.64f*Roll();
            int fibers=far?1:buzz?2:4+(k%3);
            for(int j=0;j<fibers;j++)
            {
                float offset=Noise(),lean=Noise(),u=phase+Noise()*.32f;
                float len=length*(1+.17f*Noise());
                bool fly=j==3 && k%9==1;
                float rise=arch*Lerp(.18f,1,crown)*(fly?1.65f:1+.16f*Noise());
                float width=(far?.00078f:j==0?.00042f:.000145f)*(1+.29f*Noise());
                if(buzz) width*=.34f;
                if(fly) width*=.50f;
                if(style==Style.SidePart || knot) width*=.65f;
                if(style==Style.SidePart) rise*=.76f;
                float tone=Clamp01(tint+.19f*Noise()+(fly?.18f:0));
                var anchor=root+cross*(offset*.0016f)+flow*(lean*.00085f);
                for(int l=0;l<=steps;l++)
                {
                    float t=(float)l/steps, theta=u+t*twistRate;
                    float arc=Sin(PI*t);
                    float envelope=F(0,.35f,t);
                    float height=rise*(arc+.34f*t)-.00063f-.40f*t*t*len*len/.09f;
                    float lateral=offset*len*.11f*t+envelope*Sin(theta)*bend;
                    if(curl || wave) height+=envelope*bend*(.58f+.62f*Cos(theta));
                    if(shortCut || crest) height+=len*t*(buzz?.34f:.24f);
                    if(crest) height*=.43f+.59f*G(root.x,.033f);
                    if(knot || style==Style.SidePart) lateral*=.55f;
                    if(knot) height-=t*.0011f;
                    if(curl && !coil) height-=.003f*arc;
                    if(style==Style.Quiff || style==Style.SidePart)
                        height+=rise*.52f*arc-1.4f*rise*t*t;
                    var center=anchor+flow*(len*t)+cross*lateral+normal*height;
                    var span=(cross+normal*(.46f*lean+.24f*Sin(theta)))*(width*(1-.98f*t*t));
                    Ribbon(center,span,tone,t,l);
                }
            }
        }
        if(knot) BoundHair(rng);
        if(twist) RopeTwists(rng);
        if(curl || wave || crest || style==Style.Quiff || style==Style.SidePart)
            Forelocks(rng);
    }

    void Ribbon(Vector3 center,Vector3 span,float tone,float t,int step)
    {
        int i=pos.Count;
        if(s.identity.blend.sources.x!=s.identity.blend.sources.y)
            tone=Clamp01(tone-.34f*(1-F(.03f,.67f,t))+.055f*F(.63f,1,t));
        var uv=new Vector3(tone,t,.25f);
        Add(head,center-span,Hair,uv);
        Add(head,center+span,Hair,uv);
        if(step==0) return;
        indices.Add(i-2); indices.Add(i-1); indices.Add(i);
        indices.Add(i); indices.Add(i-1); indices.Add(i+1);
    }

    // Coherent locks at the fringe. A guide sweeps away from the part,
    // rolls over the crown and returns to the scalp. The curl family winds
    // around a descending axis. Keep the same guides at both detail levels.
    void Forelocks(System.Random seed)
    {
        var guides=new System.Random(seed.Next());
        float Noise()=>(float)guides.NextDouble()*2-1;
        var style=s.identity.style;
        bool coil=style==Style.RoundCoils, curl=style==Style.Curls || coil;
        bool crest=style==Style.Crest, part=style==Style.SidePart;
        bool wave=style==Style.Waves;
        int count=coil?122:curl?74:crest?62:42;
        int steps=s.spectator?6:curl?19:13;
        float volume=.62f+.48f*s.curlVolume;
        for(int i=0;i<count;i++)
        {
            float u=(i+.5f)/count, row=(i%3)*.5f;
            float a=(2*u-1)*(crest?.58f:1.04f)+.04f*Noise();
            float level=(curl?209:220)+s.identity.hairline*.67f-24*row+7*Noise();
            var root=HeadPoint(a,level,false,0,out _);
            float dir=s.identity.part;
            if(part && root.x*dir<-.032f) dir=-dir;
            float side=F(.022f,.071f,Abs(root.x));
            float length=volume*(1+.28f*Noise())*(1-.38f*side);
            float sweep=dir*(wave?.031f:part?.036f:.039f)*length;
            float lift=length*(part?.015f:wave?.018f:.020f)*(1-.37f*row);
            float front=length*(wave?.013f:.008f);
            float bend=Noise(), tilt=Noise(), phase=Noise()*PI;
            float winding=(coil?14:curl?8.2f:5.2f)+1.2f*Noise();
            float radius=(coil?.0036f:curl?.0101f:.0046f)*length;
            float tint=.48f+.28f*Noise();
            if(crest)
            {
                sweep=-root.x*.32f+.011f*Noise();
                lift*=.8f+.23f*tilt;
            }
            // Independent random sequence prevents LOD from changing the part.
            var fibers=new System.Random(guides.Next());
            float Scatter()=>(float)fibers.NextDouble()*2-1;
            var radial=new Vector3(Sin(a),0,Cos(a));
            var tangent=new Vector3(Cos(a),0,-Sin(a));
            int strands=s.spectator?2:coil?9:curl?19:32;
            for(int j=0;j<strands;j++)
            {
                float dx=Scatter(), dz=Scatter(), f=phase+.32f*Scatter();
                float shade=Clamp01(tint+.22f*Scatter());
                float width=(s.spectator?.0012f:j<8?.00061f:.000155f)*(1+.25f*Scatter());
                float range=1+.09f*Scatter();
                for(int l=0;l<=steps;l++)
                {
                    float t=(float)l/steps, v=t*range;
                    float phi=f+v*winding, arc=Sin(PI*v);
                    float spread=(coil?.0023f:curl?.0029f:.0047f)*(.64f+.6f*arc);
                    float x=dx*spread, y=dz*spread, z=0;
                    if(curl)
                    {
                        x+=radius*(Cos(phi)-Cos(f))+.008f*tilt*v;
                        y+=radius*(Sin(phi)-Sin(f))+.004f*arc;
                        y-=(coil?.006f:.017f)*length*v*v*(1+.65f*bend);
                        z=radius*(.53f*Sin(phi+.8f)+1.47f*v)+.002f*arc;
                    }
                    else
                    {
                        x+=sweep*v+.004f*bend*arc;
                        y+=lift*(arc+.2f*v)+.004f*tilt*Sin(6*v);
                        z=front*arc-.027f*v*v+.004f*bend*v;
                        if(wave)
                        {
                            y+=.009f*Sin(phi)*v-.012f*v;
                            z+=.018f*v*v+.006f*Cos(phi)*arc;
                        }
                    }
                    var center=root+tangent*x+Vector3.up*y+radial*(z-.0018f);
                    var span=(tangent*(curl?Cos(phi):.47f)+radial*(.69f+dz*.31f)
                        +Vector3.up*(curl?Sin(phi):.71f*dx))*(width*(1-.96f*t*t));
                    Ribbon(center,span,shade,t,l);
                }
            }
        }
    }

    void BoundHair(System.Random rng)
    {
        var center=HeadPoint(PI,201,false,0,out _)+new Vector3(.003f,.023f,-.008f);
        int steps=s.spectator?6:15;
        for(int i=0;i<(s.spectator?24:740);i++)
        {
            float a=Tau*(float)rng.NextDouble();
            float twist=1.1f+.48f*Sin(a*5);
            float shade=(float)rng.NextDouble();
            float stray=i%12==0?.0035f:.0006f;
            for(int j=0;j<=steps;j++)
            {
                float t=j/(float)steps, phi=a+twist*t;
                float r=(.026f+stray+.0017f*Sin(7*phi+18*t))*Sin(PI*t);
                var p=center+new Vector3(r*Sin(phi),-.023f*Cos(PI*t),r*Cos(phi));
                var w=new Vector3(Cos(phi),0,-Sin(phi))*(s.spectator?.00069f:.000142f);
                Ribbon(p,w,shade,t,j);
            }
        }
    }

    void RopeTwists(System.Random rng)
    {
        // Two interleaved bands per lock, with the last third falling under
        // gravity. Keep the roots embedded through the full range of skulls.
        int count=46,steps=s.spectator?9:24;
        for(int k=0;k<count;k++)
        {
            float a=k*2.399963f+.15f*Sin(k*11.7f);
            // Open a shallow part and keep the front locks away from the eyes.
            a+=.16f*Sign(Sin(a))*F(.80f,1,Cos(a));
            float level=159+65*(k+.5f)/count;
            var root=HeadPoint(a,level,false,0,out _);
            var radial=new Vector3(Sin(a),0,Cos(a));
            var tangent=new Vector3(Cos(a),0,-Sin(a));
            float length=.014f+.003f*Sin(k*7.26f)+.005f*s.curlVolume+.005f*F(157,226,level);
            float fall=.061f+(.014f+.014f*(float)rng.NextDouble())*s.curlVolume-.006f*F(.63f,1,Cos(a));
            float sway=.012f*Sin(k*13.4f),phase=Tau*(float)rng.NextDouble();
            float radius=.00318f+.00064f*Sin(k*.78f);
            float rate=20+4*Sin(k*.94f);
            float shank=.035f+.004f*Sin(k*6.02f);
            Vector3 Path(float t,out Vector3 cross)
            {
                var axis=radial*length+Vector3.up*(shank-2*fall*t)+tangent*sway;
                cross=Vector3.Cross(tangent,axis.normalized);
                return root+radial*(length*t-.002f+.0013f*Sin(7*t+phase))
                    +Vector3.up*(shank*t-fall*t*t-.004f)
                    +tangent*(sway*t+.0023f*Sin(8*t+phase));
            }
            float Thickness(float t)
            {
                float cap=InverseLerp(.978f,1,t);
                return radius*(1-.22f*F(.68f,.96f,t))*Sqrt(Max(.0001f,1-cap*cap));
            }
            for(int b=0;b<(s.spectator?1:2);b++)
            {
                int band=b;
                Grid(s.spectator?5:7,steps,(i,j)=>{
                    // Reserve extra rings for a rounded tip rather than
                    // collapsing the final long segment to a needle.
                    float t=j<=steps-3 ? .97f*j/(steps-3) : j==steps-2?.991f:1;
                    float phi=Tau*i/(s.spectator?5:7);
                    float spin=phase+band*PI+rate*t;
                    var center=Path(t,out var cross);
                    float r=Thickness(t);
                    if(!s.spectator) center+=r*.34f*(tangent*Cos(spin)+cross*Sin(spin));
                    Add(head,center+r*(s.spectator?1.13f:.83f)*(tangent*Cos(phi)+cross*Sin(phi)),
                        Hair,new Vector3(.21f+.15f*t+.16f*Sin(phi-spin),t,.25f));
                });
            }
            // Short fibers wind around each bundle and break free near the
            // blunt end. Keep their random draws out of the guide stream.
            if(s.spectator) continue;
            var ends=new System.Random(k*173+311);
            float Roll()=>(float)ends.NextDouble();
            for(int j=0;j<20;j++)
            {
                float offset=Tau*Roll(), tension=.90f+.22f*Roll(),shade=.20f+.39f*Roll();
                float end=.985f+.048f*Roll(), width=.00012f+.00013f*Roll();
                for(int l=0;l<=32;l++)
                {
                    float t=l/32f;
                    var center=Path(t*end,out var cross);
                    float angle=phase+offset+t*rate*tension;
                    float r=radius*(.95f+.31f*Roll()+.17f*Sin(25*t+offset))*(1-.21f*t*t);
                    var point=center+r*(tangent*Cos(angle)+cross*Sin(angle));
                    var span=(cross*Cos(angle)-tangent*Sin(angle))*(width*(1-.9f*t*t));
                    Ribbon(point,span,shade,t,l);
                }
            }
        }
    }
}
