// Coordinates are in the solid's local frame. The camera looks down -Z.
// Two sweeps meet at the top tangent to form one closed 720 degree curve.
cbuffer Scene : register(b0) {
    float4 camera;
    float4 timeInfo;
    float4 hours[24];
    float4 mins; // minute digits, separator width and superscript rise
    float4 metric[13];
    float4 sunlight; // local sunrise and sunset in minutes, today and tomorrow
    float4 finish;
    float2 wave;  // cos and sin of the wave phase, or zero for a still ribbon
    float2 lean;  // sine of the hover angle along the pointer direction
    float4 hover; // pointer direction in the ribbon plane, peak lift, tilt cosine
    float4 suffix; // hour angle, right-hand inset, minute em and horizontal fit
    float4 controls; // reveal, events, minute transition, minute tracking
    float4 day[1440]; // signed fill/edge RGB, then two boundary indices with opacity
};
Texture2D<float> atlas : register(t0);
Texture2D<float4> desktop : register(t1);
SamplerState linearClamp : register(s0);
RWTexture2D<float4> result : register(u0);
RWTexture2D<float> hitMinute : register(u1);
static const float PI=3.14159265, TURN=6.28318531;
static const float W=28.0,H=11.6;
static const float2 center=float2(162,168);
float sq(float x){return x*x;}
float bell(float x){return exp2(-1.442695*x*x);}
float2 rotate(float2 p,float a){
    float c=cos(a),s=sin(a);
    return float2(c*p.x-s*p.y,s*p.x+c*p.y);
}
// Rotate in screen space after the saved pose. Points on the pointer
// side gain positive Z, even when the base pose is already tilted.
float3 leanView(float3 p,float2 axis){
    float d=dot(p.xy,axis);
    return float3(p.xy-axis*(p.z+d/(1+hover.w)),hover.w*p.z+d);
}
float3 toWorld(float3 p){
    p=leanView(p,-lean);
    p.yz=rotate(p.yz,-radians(camera.y));
    p.xz=rotate(p.xz,-radians(camera.z));
    return p;
}
float3 toView(float3 p){
    p.xz=rotate(p.xz,radians(camera.z));
    p.yz=rotate(p.yz,radians(camera.y));
    return leanView(p,lean);
}

// The inner circle sits lower, so the two arcs can overlap in projection.
static const float innerOffset=14, innerRadius=61, outerRadius=105;
struct Section {float a,radial,height,outer,speed;float2 phaseGradient;};
float4 curve(float a,float side,out float slope,out float rise){
    // Ease from the inner to the outer circle with three continuous
    // derivatives at each end. Bias the shoulder toward the smaller
    // radius so the outside edge takes a longer, gentler turn.
    const float span=1.32, bias=.117, spread=.017;
    float x=clamp((side*a-0.48)/span,-1,1);
    float u=x*x,h=1-u;
    float outer=.5+x*(35+u*(-35+u*(21-5*u)))/32-(bias+spread*x)*sq(sq(h));
    float g=35./32+8*bias*x+spread*(9*u-1);
    slope=side*h*h*h*g/span;
    float bend=sq(h)*(h*(8*bias+18*spread*x)-6*x*g)/sq(span);
    float sa,ca;
    sincos(a,sa,ca);
    // One crest over both laps. Give the longer outer arc more of the
    // cycle, matching speed and curvature through both joins.
    float sh,ch;
    sincos(.5*a,sh,ch);
    float rate=.5+.15*side*sh, rateChange=.075*side*ch;
    float s,c;
    sincos(.5*a-.30*side*ch,s,c);
    float travel=side*(s*wave.x-c*wave.y);
    float liftPhase=side*(c*wave.x+s*wave.y);
    // Carry a small amount of motion through the crown and open it up
    // on the sides, leaving room for the two surfaces to pass.
    float t=.5*(1+ca),v=1-t,k=1-v*v*v;
    float envelope=k*k, de=6*k*v*v, dde=18*sq(sq(v))-12*k*v;
    float width=5.15-3.11*t*t;
    float amplitude=.25+envelope*width;
    float dt=-.5*sa;
    float da=de*width-6.22*t*envelope;
    float dda=dde*width-12.44*t*de-6.22*envelope;
    float offset=amplitude*travel;
    float velocity=da*dt*travel+rate*amplitude*liftPhase;
    float accel=(dda*dt*dt-.5*ca*da-rate*rate*amplitude)*travel+
                (2*rate*da*dt+rateChange*amplitude)*liftPhase;
    rise=(.85+1.03*envelope)*liftPhase;

    // Intersect a radial line with the displaced inner circle. Differentiate
    // that intersection twice so projection follows the new curvature.
    float b=sqrt(sq(innerRadius)-sq(innerOffset*sa));
    float db=-sq(innerOffset)*sa*ca/b;
    float ddb=(-sq(innerOffset)*(ca*ca-sa*sa)-sq(db))/b;
    float inner=b+innerOffset*ca;
    float di=db-innerOffset*sa;
    float ddi=ddb-innerOffset*ca;
    float r=inner+(outerRadius-inner)*outer+offset;
    float dr=(1-outer)*di+(outerRadius-inner)*slope+velocity;
    float ddr=(1-outer)*ddi+(outerRadius-inner)*bend-2*slope*di+accel;

    // Keep the mean drop, then exchange it between mirrored shoulders
    // of the fold in time with the wave. The fourth power eases in and
    // out with the first three derivatives zero at the ends.
    float l=max(0,ca);
    float drop=10.5;
    r+=drop*l*l*l;
    dr-=3*drop*l*l*sa;
    ddr+=3*drop*l*(2*sa*sa-l*l);
    float sl,cl;
    sincos(a-side*.45,sl,cl);
    cl=max(cl,0);
    float extra=3.25+side*(finish.w-3.1*wave.y);
    r+=extra*sq(sq(cl));
    dr-=4*extra*cl*cl*cl*sl;
    ddr+=4*extra*cl*cl*(3*sl*sl-cl*cl);
    return float4(r,dr,outer,ddr);
}
Section section(float3 p,float side,float theta,float radius){
    float a=theta,outerRate,rise;
    // Project onto the bent centerline using its curvature, including
    // along the inside rim where a tangent-only step can overshoot.
    [loop] for(int j=0;j<3;j++){
        float4 c=curve(a,side,outerRate,rise);
        float s=sin(a-theta),co=cos(a-theta);
        float u=radius*co-c.x,v=radius*s;
        float speed2=dot(c.xy,c.xy);
        float denom=max(.4*speed2,speed2+u*(c.x-c.w)+2*v*c.y);
        a+=clamp((u*c.y-v*c.x)/denom,-.28,.28);
    }
    float4 c=curve(a,side,outerRate,rise);
    float len=length(c.xy);
    Section m;
    // Share half of the center shift with the hour slots. Account for the
    // resulting change of angle so the engraved glyphs retain their size.
    float shift=innerOffset*(1-c.z)*0.5;
    float shiftRate=-innerOffset*outerRate*0.5;
    float2 polar=float2(c.x-shift*cos(a),shift*sin(a));
    float2 rate=float2(c.y-shiftRate*cos(a)+polar.y,shiftRate*sin(a)+shift*cos(a));
    float scale=1+(polar.x*rate.y-polar.y*rate.x)/dot(polar,polar);
    m.a=a+atan2(polar.y,polar.x)+PI+(side>0 ? TURN : 0);
    float2 separation=float2(radius*cos(a-theta)-c.x,radius*sin(a-theta));
    m.radial=length(separation)*(dot(separation,c.xy)<0?-1:1);
    m.outer=c.z;
    m.speed=len/scale;
    // Offset curves have different arc lengths. Their phase gradient is
    // tangent to the sweep, scaled by the local radius of curvature.
    float curvature=(c.x*c.x+2*c.y*c.y-c.x*c.w)/(len*len*len);
    float2 tangent=rotate(float2(-c.x,c.y),a)/len;
    m.phaseGradient=tangent/(m.speed*max(.10,1+curvature*m.radial));
    // The inner arc climbs continuously through its crown. Both side and
    // cos(a/2) change sign across the join, preserving the tangent there.
    // Blend back to the existing outer profile along the lower fold.
    float z=saturate((abs(a)-1.49)/1.61);
    float outerLift=1-z*z*z*(10+z*(6*z-15));
    float lift=14.2*lerp(cos(.5*a),outerLift,c.z);
    // Open the lower fold in depth while looking for a hidden hour.
    lift+=controls.x*21*(1-smoothstep(.91,2.18,abs(a)));
    // Use the angle of the nearest centerline point, shared by the entire
    // oval section. Only the outer lap (side*a > 0) can rise, even when
    // the two laps overlap in the view. Fade to zero before changing laps.
    float outerArc=smoothstep(0,1.55,side*a);
    float facing=dot(float2(-sin(a),cos(a)),hover.xy);
    float arcLift=hover.z*outerArc*(.5+.5*facing);
    m.height=p.z-side*lift-rise-arcLift;
    return m;
}
float glyph(float2 pos,int id,float em){
    float2 st=pos/max(.001,em)*.75+.5;
    float2 uv=float2((clamp(st.x,.003,.997)+id)/14,st.y);
    return (atlas.SampleLevel(linearClamp,uv,0)+max(0,abs(st.x-.5)-.49))*em;
}
float angleFrom(float phase,float start){
    float delta=phase-start;
    if(delta>TURN) delta-=2*TURN;
    if(delta< -TURN) delta+=2*TURN;
    return delta;
}
float minuteCut(float angle,float y){
    // Raise the smaller engraving out toward the rim in ribbon space.
    // The colon and digits follow the curvature and tilt with the hour.
    y+=mins.w;
    float em=suffix.z;
    float x=(angle*outerRadius-suffix.y)/suffix.w;
    float colon=mins.z*em,cell=metric[0].x*em,gap=controls.w*em;
    float d=glyph(float2(x-.5*colon,y),13,em);
    x-=colon+gap+.5*cell;
    d=min(d,glyph(float2(x,y),(int)mins.x,em));
    return min(d,glyph(float2(x-cell-gap,y),(int)mins.y,em));
}
// The engraved scale, pointer hits, sunlight and events share one linear
// time coordinate. The current inscription never changes this coordinate.
float clockSlot(float phase){
    return frac(phase/(2*TURN))*24;
}
// Four divisions per hour on both turns. Convert the angular displacement
// to distance along the surface so each cut keeps its width around the fold.
float graduation(Section m){
    const float pitch=TURN/48;
    float index=m.a/pitch+timeInfo.x*4;
    float nearest=floor(index+.5);
    uint quarter=(uint)(nearest+96)&3u;
    float x=abs(index-nearest)*pitch/max(.0001,length(m.phaseGradient));
    // The shoulder sits closer to the rim on the long hour diamonds.
    // Intersect the planes of the four facets before cutting the glass.
    float size=quarter==0?7.65:quarter==2?5.55:3.68;
    float shoulder=quarter==0?2.23:quarter==2?1.98:1.57;
    float width=quarter==0?1.72:quarter==2?1.22:.89;
    float inset=24.85-m.radial;
    float tail=size-shoulder;
    float endFace=(x*shoulder-width*inset)*rsqrt(sq(shoulder)+sq(width));
    float sideFace=(x*tail-width*(size-inset))*rsqrt(sq(tail)+sq(width));
    return max(endFace,sideFace);
}
float engraving(Section m){
    if(timeInfo.w>0 || abs(m.radial)>21)return 8;
    float raw=clockSlot(m.a);
    float j=raw+timeInfo.x;
    int slot=(int)floor(j+.5);
    int n=slot<0?slot+24:slot>=24?slot-24:slot;
    // Every hour has exactly the same origin whether minutes are present
    // or absent. The suffix crosses the midpoint between slots independently.
    float4 number=hours[n];
    float x=angleFrom(m.a,number.x)*m.speed/lerp(.794,number.w,m.outer);
    float y=-m.radial*(1+.017*sq(m.radial/W));
    float d=glyph(float2(x,y),(int)number.y,number.z+6.75*m.outer);
    float delta=angleFrom(m.a,suffix.x);
    [branch] if(suffix.z>0 && delta>0 && delta<TURN/12)d=min(d,minuteCut(delta,y));
    return d;
}
// One continuous elliptical cross section from the front to the underside.
float solidDistance(Section m){
    return length(float2(m.radial*H/W,m.height))-H;
}
struct Field {float d,cut,wall,phase,across,side,lip;float2 phaseGradient;};
// A V-shaped cut on the outer lip shares the numeral bevel and the
// moving surface. Its point faces down towards the current time.
float crownX(float phase,float across){
    return (phase>TURN?phase-2*TURN:phase)*(outerRadius+across);
}
float crownCut(float x,float across){
    return max(.82*(abs(x)-.70*(across-17.5)),across-27.65);
}
Field evalSolid(float3 p){
    float theta=atan2(-p.x,p.y);
    float radius=length(p.xy);
    Section a=section(p,-1,theta,radius);
    Section b=section(p,1,theta,radius);
    float da=solidDistance(a);
    float db=solidDistance(b);
    float side=db<da ? 1 : -1;
    Section m;
    if(side>0)m=b;else m=a;
    Field f;
    f.d=min(da,db);f.cut=0;f.wall=0;f.lip=0;
    f.phase=m.a;f.across=m.radial;f.side=side;
    f.phaseGradient=m.phaseGradient;
    // Subtract a tapered cutter, with small radii at the lip and floor.
    // This changes the solid's boundary for primary AND internal rays.
    float nib=crownCut(crownX(m.a,m.radial),m.radial);
    [branch] if(m.height>1 && m.radial> -21 && (m.radial<25.6 || nib<1) && abs(f.d)<5){
        float sd=engraving(m);
        float mark=nib;
        // A narrow polished margin separates passing cuts from the pointer.
        if(timeInfo.w==0 && m.radial>16.5)mark=min(mark,max(graduation(m),.82-nib));
        sd=min(sd,mark);
        float inward=max(0,-sd);
        float depth=min(1.82,inward*1.42);
        depth-=.14*sq(saturate(1-abs(1.82-inward*1.42)/.56));
        if(nib<0)depth=.71*inward;
        float face=m.height-H*sqrt(saturate(1-sq(m.radial/W)));
        f.d=max(f.d,(face+depth)*.57);
        f.cut=smoothstep(0,.17,inward);
        f.wall=smoothstep(.02,.22,inward)*(1-smoothstep(1.04,1.53,inward));
        f.lip=bell((sd+.14)/.30);
    }
    return f;
}
float3 normalAt(float3 p){
    float3 normal=0;
    [loop]for(int j=0;j<6;j++){
        float3 v=(j<2?float3(1,0,0):j<4?float3(0,1,0):float3(0,0,1))*((j&1)==0 ? 1 : -1);
        normal+=v*evalSolid(p+v*.065).d;
    }
    return normalize(normal);
}
bool hit(float3 ro,float3 rd,float signD,float range,out float3 pos,out Field f){
    float t=.0;
    pos=ro;f=(Field)0;
    [loop]for(int j=0;j<58;j++){
        pos=ro+t*rd;
        f=evalSolid(pos);
        float gap=f.d*signD;
        if(gap<.015)return true;
        t+=gap*.88;
        if(t>range)break;
    }
    return false;
}
// Broad studio lights and one strip of white light reflected in the crown.
float3 studio(float3 pos,float3 dir,float rough){
    float3 r=toView(dir);
    float2 uv=rotate(r.xy+toView(pos).xy*.0022,.58);
    float sky=.135+.28*bell((uv.y+.35)/.55);
    float box=bell((uv.y+.475)/(.115+.22*rough))*bell((uv.x+.23)/.87);
    float strip=bell((uv.y+.614)/(.024+.038*rough))*bell((uv.x+.26)/.76);
    float side=bell((uv.x-.73)/(.093+.15*rough))*bell((uv.y-.15)/.78);
    return sky*float3(.93,.968,1)+float3(.98,.992,1)*(box*1.55+strip*3.3+side*1.75);
}
float3 swatch(float3 q,float blur){
    float2 uv=clamp((toView(q).xy+center)/324,.002,.998);
    return desktop.SampleLevel(linearClamp,uv,blur).bgr;
}
float dialAngle(float minute){
    return minute*(TURN/720);
}
float3 pigment(float packed){
    uint rgb=(uint)max(0,abs(packed)-1);
    return float3((rgb>>16)&255,(rgb>>8)&255,rgb&255)/255;
}
float4 calendarPaint(float minute,Field m,float3 viewN,out float3 fillRGB,out float3 edgeRGB){
    float current=clamp(minute+controls.z,0,1439);
    int i=(int)current;
    float4 band=day[i];
    fillRGB=edgeRGB=0;
    if(band.x==0 && band.z==0 && band.w==0)return 0;
    float fill=frac(band.z*.5)*2;
    band.zw=floor(band.zw*.5);
    float angle=dialAngle(minute);
    float before=band.z==1 ? angle : band.z>0 ? abs(angle-dialAngle(band.z-1-controls.z)) : 99;
    float after=band.w>0 ? abs(angle-dialAngle(band.w-1-controls.z)) : 99;
    int anchor=max(0,(int)(before<after?band.z:band.w)-1);
    float strength=frac(day[anchor].w*.5)*2;
    fillRGB=pigment(band.x);
    edgeRGB=pigment(day[anchor].y);
    // Project the surface gradient along the viewing ray. Keep the
    // continuous oval beneath the engraved digits for this measurement.
    float3 grad=toView(float3(m.phaseGradient,0));
    float2 outwards=normalize(float2(m.phaseGradient.y,-m.phaseGradient.x));
    float3 smoothN=toView(float3(outwards*m.across*sq(H/W),H*sqrt(saturate(1-sq(m.across/W)))));
    float3 normal=lerp(viewN,normalize(smoothN),saturate(m.cut+m.lip));
    float2 screenGrad=grad.xy-grad.z*normal.xy/max(.14,normal.z);
    float scale=camera.x/324;
    float dist=min(before,after)*scale/max(.0001,length(screenGrad));
    float halfStroke=max(.87,1.08*scale);
    // Once the leading edge reaches now, the elapsed side is clipped.
    // Seat the entire stroke on the remaining glass at the time seam.
    if(anchor==0 && band.z==1)dist=max(0,dist-halfStroke);
    float aa=.54;
    float stroke=1-smoothstep(halfStroke-aa,halfStroke+aa,dist);
    return float4(fill,stroke*strength,band.x<0?fill:0,day[anchor].y<0?stroke*strength:0);
}
float4 sampleGlass(float2 xy,out float picked){
    picked=-1;
    float3 rd=toWorld(float3(0,0,-1));
    float3 ro=toWorld(float3(xy,208));
    float3 p;Field m;
    float4 pixel=0;
    [branch] if(!hit(ro,rd,1,428,p,m)){
        float t=-ro.z/rd.z;
        float3 base=ro+rd*t;
        float3 top=base+float3(-2.8,-4.4,0);
        float theta=atan2(-top.x,top.y);
        float r=length(top.xy);
        float e=min(abs(section(top,1,theta,r).radial),abs(section(top,-1,theta,r).radial))-W;
        float shadow=.32*bell(max(0,e)/6.8)+.12*bell(max(0,e)/14.0);
        pixel=float4(float3(.048,.068,.104)*shadow,shadow);
    }else{
    float3 N=normalAt(p);

    float view=saturate(-dot(rd,N));
    float fresnel=.04+.96*pow(1-view,5);
    float across=abs(m.across)/W;
    float edge=smoothstep(.46,.902,across);
    float frost=(1-m.cut)*(1-.91*edge);
    float3 reflectLight=studio(p,reflect(rd,N),frost);
    float3 inside=refract(rd,N,1/1.51);
    float3 back;Field backField;
    bool exitHit=hit(p+inside*.095,inside,-1,62,back,backField);
    if(!exitHit)back=p+inside*8;
    float3 backN=-N;
    [branch] if(exitHit)backN=normalAt(back);
    float3 outRay=refract(inside,-backN,1.51);
    float tir=dot(outRay,outRay)<.01 ? 1 : 0;
    if(tir>0){
        float3 bounce=reflect(inside,backN);
        float3 p2;Field m2;
        if(hit(back+bounce*.11,bounce,-1,60,p2,m2)){
            back=p2;
            outRay=refract(bounce,-normalAt(p2),1.51);
        }
    }
    bool escaped=dot(outRay,outRay)>.1 && outRay.z<-.055;
    float3 bgPos=back+outRay*clamp((-27-back.z)/min(-.055,outRay.z),0,80);
    // The polished girdle resolves fine details. The center still scatters
    // light, leaving a clear difference between the frosted face and the cuts.
    float blur=log2(max(1,camera.x*.016))*frost;
    float3 bgLight=swatch(bgPos,blur);
    if(!escaped)bgLight=studio(back,outRay,.08)*.52;
    if(escaped && edge>0){
        float3 spread=(bgPos-back)*.014*edge;
        bgLight.r=swatch(bgPos-spread,blur).r;
        bgLight.b=swatch(bgPos+spread,blur).b;
    }
    float overlap=0;
    [branch] if(m.side>0 && p.y>33 && escaped && back.z>-3){
        float3 lowerPoint;Field lower;
        if(hit(back+outRay*.22,outRay,1,39,lowerPoint,lower) && lower.side<0){
            overlap=(1-lower.cut*.55)*(1-smoothstep(12,27.85,abs(lower.across)))*smoothstep(34,69,p.y);
            overlap*=smoothstep(-3,1,back.z);
            float3 through=refract(outRay,normalAt(lowerPoint),1/1.51);
            float3 transmitted=swatch(lowerPoint+through*14,log2(max(1,camera.x*.019)));
            bgLight=lerp(bgLight,.38*transmitted+.41,overlap*lerp(.82,.25,frost));
        }
    }
    float energy=dot(bgLight,float3(.24,.64,.12));
    float high=smoothstep(.48,.94,energy);
    float trans=lerp(.95,finish.x,frost)*(1-fresnel)*(1-.21*overlap);
    float3 key=normalize(float3(-.5,-.76,.66));
    float diffuse=.72+.31*dot(N,key)+.078*bell((p.x+.53*p.y+58)/63);
    float3 body=finish.y*(diffuse+.14)*float3(.965,.986,1)*frost;
    body+=.023*overlap;
    float slot=clockSlot(m.phase);
    picked=slot*60;
    // The same 24-hour coordinate drives the numbers and the sunlight.
    // The half-way points of the blends are local sunrise and sunset.
    float localMinute=frac((timeInfo.y+timeInfo.x)/24)*1440+picked;
    float2 bounds=localMinute>=1440 ? sunlight.zw : sunlight.xy;
    if(localMinute>=1440)localMinute-=1440;
    float warm=smoothstep(-14,14,min(localMinute-bounds.x,bounds.y-localMinute));
    float3 tint=lerp(float3(.846,.826,1),float3(1,.93,.738),warm);
    float pathLength=distance(p,back);
    float3 extinction=lerp(float3(.0035,.0019,.0015),.031*(1-tint),smoothstep(.53,.98,m.across/W));
    float3 transmission=exp(-extinction*min(32,pathLength));
    // Include light that reflects off the rear glass/air interface. The second
    // reflection travels in a different direction from the front-surface one.
    float3 reverseRay=reflect(inside,backN);
    float3 backLight=studio(back,reverseRay,.29+frost*.42);
    float backF=.043+.55*pow(1-saturate(abs(dot(backN,inside))),4);
    // Soften the reflections on the uncut surface independently of the
    // frost and transmitted light. The engraved faces stay polished.
    float sheen=lerp(finish.z,1,saturate(m.cut+m.lip));
    float soft=saturate(1-sheen);
    float3 color=body+.91*sheen*reflectLight*(fresnel+.018*frost+.066*m.wall);
    color+=transmission*backLight*backF*(.61-.38*frost)*(1-m.cut)*(1-.55*soft);
    if(timeInfo.z>0 || !escaped)color+=bgLight*trans*transmission;
    if(timeInfo.z>0 && escaped)color*=1-high*(.052+.22*m.wall+.059*m.cut);
    // Roll from the satin crown into the clear edge without concentric trim.
    float3 viewN=toView(N);
    float grazing=1-view;
    float sideLight=dot(viewN,float3(-.58,-.81,0));
    float rim=smoothstep(.84,1,across);
    float3 edgeColor=lerp(float3(.97,.988,1),tint,smoothstep(.63,.94,m.across/W));
    float arc=saturate(.55+.55*sideLight);
    color*=1-edge*(.09+.22*high);
    color+=edgeColor*(.132+.13*arc)*edge;
    color+=edgeColor*(.18+.34*arc)*bell((across-.981)/.022)*(1-.48*soft);
    color+=edgeColor*(.12+.10*arc)*bell((across-.851)/.098)*sheen;
    color+=edgeColor*(.11*rim+.14*grazing)*(1-m.cut);
    // One elongated studio reflection rolls over the continuous oval.
    // The width is measured in normal space so it follows the camera.
    float3 skyN=toView(N);
    float roll=dot(skyN,float3(-.73,-.55,.405));
    float lobes=.172*sheen*bell((roll-.526)/(.11+.024*soft))
               +.106*sq(sheen)*bell((roll-.609)/(.036+.026*soft));
    float flag=.152*(1-.6*soft)*bell((roll-.218)/.165);
    color+=float3(.965,.984,1)*(lobes-flag)*(1-m.cut)*(1-.42*high)*(.88-.37*edge);
    color*=lerp(1,tint,.54*smoothstep(.63,.98,m.across/W));
    // Sidewalls face away from the soft light on the upper side of each cut.
    float wallKey=dot(N,normalize(float3(-.6,-.8,0)));
    color*=1-m.wall*(.19+.43*saturate(-wallKey));
    color+=(1-.66*high)*(.55*m.wall*sq(saturate(wallKey*1.31))+.19*m.wall*bell((wallKey-.18)/.24));
    color+=m.lip*(.27+.38*saturate(wallKey+.12))*(1-.68*high);
    // A narrow reflection on one wall distinguishes the two faces even
    // when a quarter-hour engraving is only a couple of pixels across.
    if(m.across>16.5 && m.wall>0 && crownCut(crownX(m.phase,m.across),m.across)>.82){
        float facet=dot(N.xy,normalize(m.phaseGradient));
        float glint=smoothstep(-.4,.5,facet);
        float3 bevel=lerp(color*.26+.035,edgeColor*(.93+.14*arc)+.11*color,glint);
        color=lerp(color,bevel,m.wall*.88);
    }
    if(m.side<0 && p.y>30){
        Section upper=section(p,1,atan2(-p.x,p.y),length(p.xy));
        float shade=bell(max(0,abs(upper.radial)-W-2.5)/14)*smoothstep(39,82,p.y);
        color*=1-.56*shade;
    }
    [branch] if(controls.y>0){
        float3 fillRGB,edgeRGB;
        float4 paint=calendarPaint(picked,m,viewN,fillRGB,edgeRGB);
        // Draw fill and stroke independently so both edges get identical
        // coverage, including where a stroke runs through a glass numeral.
        float rail=paint.x*smoothstep(.91,.975,across);
        float3 wash=lerp(fillRGB,1,.29)*(.68+.39*color);
        float3 reflection=.135*color;
        color=lerp(color,wash,(.33*paint.x+.09*paint.z)*(1-.86*m.cut));
        color=lerp(color,fillRGB+reflection,.79*rail);
        color=lerp(color,edgeRGB+reflection,(.91*paint.y+.07*paint.w)*(1-.39*m.cut));
    }
    float nibX=crownX(m.phase,m.across);
    [branch] if(abs(nibX)<27 && m.across>16){
        float cut=crownCut(nibX,m.across);
        float glint=sin(PI*saturate(-controls.z));
        float facet=smoothstep(-.28,.28,nibX);
        float3 crystal=lerp(float3(.78,.86,.94),float3(.15,.22,.33),facet);
        color=lerp(color,crystal+.18*color,.79*(1-smoothstep(-.23,.12,cut)));
        color+=(.36+.20*glint)*bell((cut-.14)/.34);
        color+=.43*bell(nibX/.34)*(1-smoothstep(-.3,0,cut));
        color+=.38*glint*bell((nibX+8)/10)*bell((m.across-27.25)/.43);
    }
    color=lerp(color,1-.075*exp(-max(0,color-.925)/.075),step(.925,color));
    float alpha=(timeInfo.z>0 || !escaped) ? 1 : min(1,max(1-trans,max(color.r,max(color.g,color.b))));
    pixel=float4(clamp(color,0,alpha),alpha);
    }
    return pixel;
}
[numthreads(8,8,1)]
void main(uint3 tid:SV_DispatchThreadID){
    if(any(tid.xy>=uint(camera.x)))return;
    int samples=(int)camera.w;
    float4 sum=0;
    float picked=-1;
    [loop]for(int y=0;y<samples;y++)[loop]for(int x=0;x<samples;x++){
        float2 xy=(tid.xy+(float2(x,y)+.5)/samples)*(324/camera.x)-center;
        float minute;
        sum+=sampleGlass(xy,minute);
        if(minute>=0 && (picked<0 || (x==(samples>>1) && y==(samples>>1))))picked=minute;
    }
    result[tid.xy]=sum.bgra/(samples*samples);
    hitMinute[tid.xy]=picked;
}
