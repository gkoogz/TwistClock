using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using static System.Math;

// Local sunrise and sunset, using the Meeus solar coordinates, equation
// of time and horizon convention described by NOAA/GML. Longitude is
// positive east. Refine both instants in UTC before applying Windows DST.
// https://gml.noaa.gov/grad/solcalc/calcdetails.html
sealed class Sunlight {
    public readonly double Latitude,Longitude;
    public static readonly Sunlight Default=new Sunlight(42.3601,-71.0589);
    public const string DefaultCity="Boston, MA";
    const double Deg=PI/180;
    static readonly DateTime Epoch=new DateTime(2000,1,1,12,0,0,DateTimeKind.Utc);
    public Sunlight(double latitude,double longitude){
        Latitude=latitude;Longitude=longitude;
    }
    public override string ToString(){
        return string.Format(CultureInfo.InvariantCulture,"{0:0.####}, {1:0.####}",Latitude,Longitude);
    }
    public static bool TryParse(string value,out Sunlight location){
        location=Default;
        var parts=value.Split(',');
        double lat,lon;
        if(parts.Length!=2 ||
            !double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out lat) ||
            !double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out lon) ||
            !(Abs(lat)<=90 && Abs(lon)<=180))return false;
        if(Abs(lat-Default.Latitude)>.00005 || Abs(lon-Default.Longitude)>.00005)
            location=new Sunlight(lat,lon);
        return true;
    }
    public double Crossing(DateTime date,bool setting,TimeZoneInfo zone){
        DateTime midnight=DateTime.SpecifyKind(date.Date,DateTimeKind.Utc);
        double utc=720-4*Longitude+(setting?360:-360);
        double lat=Latitude*Deg;
        for(int pass=0;pass<3;pass++){
            double t=((midnight-Epoch).TotalDays+utc/1440)/36525;
            double lon=(280.46646+t*(36000.76983+.0003032*t))%360;
            double m=(357.52911+t*(35999.05029-.0001537*t))*Deg;
            double e=.016708634-t*(.000042037+.0000001267*t);
            double center=Sin(m)*(1.914602-t*(.004817+.000014*t))+
                Sin(2*m)*(.019993-.000101*t)+.000289*Sin(3*m);
            double omega=(125.04-1934.136*t)*Deg;
            double lambda=(lon+center-.00569-.00478*Sin(omega))*Deg;
            double tilt=(23+(26+(21.448-t*(46.815+t*(.00059-.001813*t)))/60)/60+.00256*Cos(omega))*Deg;
            double dec=Asin(Sin(tilt)*Sin(lambda));
            double y=Tan(tilt/2);y*=y;
            double angle=lon*Deg;
            double equation=4/Deg*(y*Sin(2*angle)-2*e*Sin(m)+4*e*y*Sin(m)*Cos(2*angle)
                -.5*y*y*Sin(4*angle)-1.25*e*e*Sin(2*m));
            double horizon=(Cos(90.833*Deg)-Sin(lat)*Sin(dec))/(Cos(lat)*Cos(dec));
            if(horizon>=1)return setting?-60:1500;
            if(horizon<=-1)return setting?1500:-60;
            double hourAngle=Acos(horizon)/Deg;
            utc=720-4*(Longitude+(setting?-hourAngle:hourAngle))-equation;
        }
        var local=TimeZoneInfo.ConvertTimeFromUtc(midnight.AddMinutes(utc),zone);
        return (local-midnight).TotalMinutes;
    }
}

// Absolute times keep the delay independent of animation speed and the
// Windows wall clock. Re-entering during fade-out reverses at the same alpha.
sealed class ToolFade {
    const double Rise=.34, Hold=10, Fall=.72;
    double start,until=double.NegativeInfinity;
    double Phase(double now){
        return now<until ? Min(1,Max(0,(now-start)/Rise)) : Max(0,1-(now-until)/Fall);
    }
    public void Reveal(double now){
        if(now>=until)start=now-Phase(now)*Rise;
        until=now+Hold;
    }
    public float Opacity(double now){
        double t=Phase(now);
        return (float)(t*t*(3-2*t));
    }
    public int NextFrame(double now){
        if(now>=until+Fall)return int.MaxValue;
        if(now<start+Rise || now>=until)return 16;
        return Max(1,(int)Ceiling((until-now)*1000));
    }
}

sealed class Ribbon {
    [DllImport("FoldGlass.dll")] static extern int InitGlass(byte[] source,int len,float[] glyphs,int w,int h,StringBuilder error);
    [DllImport("FoldGlass.dll")] static extern int RenderClock(int size,uint[] scene,float[] parameters,IntPtr frame,int stride,[Out] float[] hit);
    const int Tile=192;
    static readonly float[] widths=new float[14];
    static bool ready;
    readonly int size;
    const int CalendarBase=184;
    readonly float[] cb=new float[CalendarBase+1440*4];
    DateTime solarDate;
    Sunlight site;
    public void SetDate(DateTime date,Sunlight place){
        if(date.Date==solarDate && site==place)return;
        solarDate=date.Date;site=place;
        var zone=TimeZoneInfo.Local;
        for(int i=0;i<4;i++){
            cb[160+i]=(float)site.Crossing(solarDate.AddDays(i/2),i%2==1,zone);
        }
    }
    public readonly float[] Hit;
    public double Reveal;
    public float ToolOpacity {get;set;}
    public int HotTool {get;set;}
    public int Bottom {get;private set;}
    public int ToolSize => Max(30,Min(52,(int)Round(size*.102)));
    public Rectangle ToolBounds(int tool){
        int d=ToolSize,top=(int)Round(size*.052);
        // Leave room for the triangular pointer and the panel corner.
        int left=(int)Round(Max(50,size*.16)-d*.5);
        return new Rectangle(tool==1 ? left : size-left-d,top,d,d);
    }
    public int ToolAt(Point pt){
        if(ToolOpacity<=0)return 0;
        return ToolBounds(1).Contains(pt)?1:ToolBounds(2).Contains(pt)?2:0;
    }
    public double Pick(Point pt){
        if(pt.X<0 || pt.Y<0 || pt.X>=size || pt.Y>=size)return -1;
        float hit=Hit[pt.Y*size+pt.X];
        return hit<0 ? -1 : (hit+cb[182]+1440)%1440;
    }
    public void ClearCalendar(){
        if(cb[181]!=0)Array.Clear(cb,CalendarBase,1440*4);
        cb[181]=0;
        edgesDirty=false;
    }
    // Apply the horizon to the material along a span so its leading edge
    // fades in gradually and even a long interval stays clear of the tick.
    public static float Fade(int ahead){
        return ahead>1380?0:(float)(.12+.88*Smooth((1380-ahead)/15.0));
    }
    public const int DefaultRed=0xEF535F;
    public void Mark(int start,int end,float opacity,bool selecting,int rgb=DefaultRed){
        if(opacity<=0 || end<0 || start>=1440)return;
        cb[181]=1;
        edgesDirty=true;
        // Store exact minute boundaries, independent of the stroke width.
        // RGB+1 fits exactly in a float, including white. Zero means no paint,
        // and a negative value distinguishes the active selection.
        int color=((rgb&0xffffff)+1)*(selecting?-1:1);
        for(int m=Max(0,start);m<=Min(1439,end);m++){
            int j=CalendarBase+m*4;
            float strength=selecting?opacity:opacity*Fade(m);
            if(strength<=0)continue;
            if(m<end && (selecting || strength>=cb[j+2]%2)){
                cb[j]=color;cb[j+2]=strength;
            }
            if((m==start || m==end) && (selecting || strength>=cb[j+3]%2)){
                cb[j+1]=color;cb[j+3]=strength;
            }
        }
    }
    bool edgesDirty;
    void IndexEdges(){
        // Each lane holds 2 * boundary index + opacity, so the shader can
        // recover the exact index and the fractional fade independently.
        int previous=0,next=0;
        for(int m=0;m<1440;m++){
            int j=CalendarBase+m*4,k=CalendarBase+(1439-m)*4;
            if(cb[j+1]!=0)previous=m+1;
            cb[j+2]=previous*2+cb[j+2]%2;
            cb[k+3]=next*2+cb[k+3]%2;
            if(cb[k+1]!=0)next=1440-m;
        }
        edgesDirty=false;
    }
    public float TiltX=12, TiltY=-6;
    public int Samples=2;
    public const int WavePeriod=16;
    public double WaveSeconds;
    public bool Undulate=true;
    // An exact critically damped step avoids bounce and stays consistent
    // when live refraction or an hour transition changes the frame rate.
    struct Follower {
        public double value,target,velocity;
        public bool Moving => value!=target || velocity!=0;
        public void Step(double seconds){
            const double rate=21;
            double error=value-target,k=velocity+rate*error,e=Exp(-rate*seconds);
            value=target+(error+k*seconds)*e;
            velocity=(velocity-rate*k*seconds)*e;
            if(Abs(value-target)<.0001 && Abs(velocity)<.002){value=target;velocity=0;}
        }
    }
    Follower pointerX,pointerY,contact;
    public bool Following => pointerX.Moving || pointerY.Moving || contact.Moving;
    public void PointAt(double x,double y){
        pointerX.target=x*324/size-162;
        pointerY.target=y*324/size-168;
        if(contact.value==0){
            pointerX.value=pointerX.target;pointerY.value=pointerY.target;
            pointerX.velocity=pointerY.velocity=0;
        }
        contact.target=1;
    }
    public void Release(){contact.target=0;}
    public void ResetPointer(){pointerX=pointerY=contact=default(Follower);}
    public void Follow(double seconds){
        pointerX.Step(seconds);pointerY.Step(seconds);contact.Step(seconds);
        if(contact.value==0 && contact.target==0)ResetPointer();
    }
    public double LiftAt(double x,double y){return cb[170]*x+cb[171]*y;}
    public float ArcLift => cb[174];
    void ProjectPointer(){
        double x=pointerX.value,y=pointerY.value,weight=contact.value;
        double length=Max(.0001,Sqrt(x*x+y*y));
        double pitch=TiltX*PI/180,yaw=TiltY*PI/180;
        // Undo the resting pose on the glass plane. Keeping this independent
        // of hover prevents the lift from feeding back into the hit location.
        double px=x/Cos(yaw),py=(y+Sin(pitch)*Sin(yaw)*px)/Cos(pitch);
        double radius=Sqrt(px*px+py*py);
        double angle=weight*Min(1,length/120)*6.5*PI/180;
        cb[170]=(float)(Sin(angle)*x/length);
        cb[171]=(float)(Sin(angle)*y/length);
        // The pointer selects a direction, never a point to stretch toward.
        // Inner hovers only rotate the rigid pose. The extra outer lift
        // eases in near the rim and stays small enough to clear the fold.
        double norm=Max(.0001,radius);
        cb[172]=(float)(px/norm);cb[173]=(float)(py/norm);
        cb[174]=(float)(1.55*weight*Smooth((radius-92)/22)*(1-Smooth((radius-141)/27)));
        cb[175]=(float)Cos(angle);
    }
    public float transmission=.49f,scatter=.438f,reflectivity=.82f;
    public Ribbon(int side){
        size=side;
        SetDate(DateTime.Today,Sunlight.Default);
        Hit=new float[size*size];
        if(ready)return;
        var field=new float[Tile*Tile*14];
        using(var family=new FontFamily("Segoe UI")){
            for(int glyph=0;glyph<14;glyph++)
                BuildField(field,glyph,family);
        }
        using(var stream=typeof(Ribbon).Assembly.GetManifestResourceStream("Glass")){
            byte[] source=new byte[stream.Length];stream.Read(source,0,source.Length);
            var log=new StringBuilder(4096);
            int result=InitGlass(source,source.Length,field,Tile*14,Tile,log);
            if(result!=0)throw new Exception("Glass initialization "+result.ToString("X8")+" "+log);
            if(log.Length!=0)Console.Error.WriteLine(log);
        }
        ready=true;
    }
    // Build a signed Euclidean distance atlas from the typeface contours.
    // Distances, not raster opacity, define the 3D cutting tools in the shader.
    static void BuildField(float[] field,int glyph,FontFamily family){
        const float em=144,spread=.009f;
        using(var shape=new GraphicsPath())
        using(var matrix=new Matrix()){
            shape.AddString(glyph==13 ? ":" : glyph.ToString(),family,(int)FontStyle.Bold,em,PointF.Empty,StringFormat.GenericTypographic);
            // Match the existing dial's cap height and width. A slight offset
            // of the cut gives the smaller digits a more substantial stroke.
            matrix.Scale(.98f,1.016f);
            shape.Transform(matrix);
            matrix.Reset();
            var box=shape.GetBounds();
            widths[glyph]=box.Width/em+2*spread;
            matrix.Translate(Tile*.5f-box.Left-box.Width*.5f,Tile*.5f-box.Top-box.Height*.5f);
            shape.Flatten(matrix,.065f);
            var pts=shape.PathPoints;
            var types=shape.PathTypes;
            float[] dist=new float[Tile*Tile];
            int[] winding=new int[dist.Length];
            for(int j=0;j<dist.Length;j++)dist[j]=576;
            int first=0;
            for(int j=0;j<pts.Length;j++){
                if((types[j]&7)==0)first=j;
                var a=pts[j];var b=pts[(types[j]&128)!=0||j+1==pts.Length ? first : j+1];
                float dx=b.X-a.X,dy=b.Y-a.Y,den=dx*dx+dy*dy;
                if(den<1e-8) continue;
                int left=Max(0,(int)Min(a.X,b.X)-24),right=Min(Tile,(int)Max(a.X,b.X)+26);
                for(int y=Max(0,(int)Min(a.Y,b.Y)-24);y<Min(Tile,(int)Max(a.Y,b.Y)+26);y++){
                    float v=y+.5f-a.Y;
                    if((a.Y>y+.5f)!=(b.Y>y+.5f)){
                        int cut=(int)Ceiling(a.X+v*dx/dy-.5);
                        if(cut<Tile)winding[y*Tile+Max(0,cut)]++;
                    }
                    for(int x=left;x<right;x++){
                        float u=x+.5f-a.X;
                        float t=Max(0,Min(1,(u*dx+v*dy)/den));
                        float q=u-t*dx,r=v-t*dy;
                        int index=y*Tile+x;
                        dist[index]=Min(dist[index],q*q+r*r);
                    }
                }
            }
            for(int y=0;y<Tile;y++){
                int crossings=0;
                for(int x=0;x<Tile;x++){
                    int j=y*Tile+x;crossings+=winding[j];
                    field[(y*14+glyph)*Tile+x]=(float)Sqrt(dist[j])/em*((crossings&1)==0 ? 1 : -1)-spread;
                }
            }
        }
    }
    static double Smooth(double t){t=Min(1,Max(0,t));return t*t*(3-2*t);}
    double HalfWidth(int j){
        return .5*widths[(int)cb[j+1]]*(cb[j+2]+6.75)*cb[j+3];
    }
    public void Draw(Bitmap frame,int hour,int minute,double advance,bool demo=false,bool icon=false,uint[] source=null,bool showMinutes=true,bool drawTools=true){
        if(edgesDirty)IndexEdges();
        cb[0]=size;cb[1]=TiltX;cb[2]=TiltY;cb[3]=Samples;
        double fraction=minute/60.0+advance;
        cb[4]=(float)fraction;cb[5]=hour;cb[6]=source==null ? 0 : 1;cb[7]=icon ? 1 : 0;
        cb[180]=(float)Reveal;
        cb[182]=demo ? 0 : (float)(60*advance);
        double phase=2*PI*(WaveSeconds%WavePeriod)/WavePeriod;
        cb[168]=Undulate && !icon ? (float)Cos(phase) : 0;
        cb[169]=Undulate && !icon ? (float)Sin(phase) : 0;
        ProjectPointer();
        // Set the hours first, with no dependency on the text to append.
        // A minute change or rollover never re-centers an hour numeral.
        for(int i=0;i<24;i++){
            double slot=(24+i-fraction)%24;
            double near=Min(slot,24-slot);
            int glyph=(hour+i+11)%12+1;
            int j=8+i*4;
            cb[j]=(float)(slot*PI/6);
            cb[j+1]=glyph;
            cb[j+2]=(float)(27.3+(glyph>=10?2.1:4.5)*(1-Smooth((near-1)/2.1)));
            cb[j+3]=glyph>=10?.794f:.959f;
        }
        // The superscript starts at the edge of the engraved hour. Match
        // its cap line to the hour and reserve clearance for the next glyph.
        int elapsed=minute+(demo?(int)Round(60*advance):0);
        int active=8+4*(elapsed/60),mins=elapsed%60;
        const double hourPitch=105*PI/6,colonGap=2,nextGap=5.5;
        const float em=20.65f,tracking=.072f;
        double start=HalfWidth(active)+colonGap;
        double available=hourPitch-start-HalfWidth(active+4)-nextGap;
        double units=widths[13]+2*widths[0]+2*tracking;
        cb[176]=cb[active];
        cb[177]=(float)start;
        cb[178]=showMinutes ? em : 0;
        cb[179]=(float)Min(.815,available/(em*units));
        cb[107]=8f;
        cb[183]=tracking;
        cb[164]=transmission;cb[165]=scatter;cb[166]=reflectivity;
        // A gentle resting tilt projects the rear arc below the front.
        // Center the exchange at that pose, keeping steep views in perspective.
        // Project the fold at the two low points, about 26 units off center.
        double viewY=TiltY*PI/180;
        cb[167]=(float)Max(-4.5,Min(4.5,Tan(TiltX*PI/180)*(14.2*Cos(viewY)-26*Sin(viewY))));
        cb[104]=mins/10;cb[105]=mins%10;cb[106]=widths[13];
        for(int i=0;i<13;i++)cb[108+i*4]=widths[i];
        var data=frame.LockBits(new Rectangle(0,0,size,size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
        try{
            int hr=RenderClock(size,source,cb,data.Scan0,data.Stride,Hit);
            if(hr!=0) Marshal.ThrowExceptionForHR(hr);
        }finally{frame.UnlockBits(data);}
        int last=Hit.Length-1;
        while(last>0 && Hit[last]<0)last--;
        Bottom=last/size;
        if(drawTools && !icon && ToolOpacity>0)DrawTools(frame,source);
    }
    public void DrawTools(Bitmap frame,uint[] source){
        var data=frame.LockBits(new Rectangle(0,0,size,size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        Color tone;
        try{tone=GlassTone(data);}finally{frame.UnlockBits(data);}
        var left=ToolTone(tone,source,ToolBounds(1));
        var right=ToolTone(tone,source,ToolBounds(2));
        using(var g=Graphics.FromImage(frame)){
            if(ToolOpacity==1){
                DrawTool(g,ToolBounds(1),1,HotTool==1,left);
                DrawTool(g,ToolBounds(2),2,HotTool==2,right);
                return;
            }
            // Composite each finished button as a unit, so the rim and the
            // symbol cannot shine through before the body of the glass.
            int d=ToolSize;
            using(var tile=new Bitmap(d,d,PixelFormat.Format32bppPArgb))
            using(var fade=new ImageAttributes()){
                fade.SetColorMatrix(new ColorMatrix{Matrix33=ToolOpacity});
                for(int k=1;k<=2;k++){
                    using(var brush=Graphics.FromImage(tile)){
                        brush.Clear(Color.Transparent);
                        DrawTool(brush,new Rectangle(0,0,d,d),k,HotTool==k,k==1?left:right);
                    }
                    g.DrawImage(tile,ToolBounds(k),0,0,d,d,GraphicsUnit.Pixel,fade);
                }
            }
        }
    }
    // Match the satin body on the rendered frame. Ignore empty pixels,
    // the dark lettering, bright glints and saturated calendar highlights.
    unsafe Color GlassTone(BitmapData frame){
        int r=0,g=0,b=0,n=0,step=Max(1,size/52);
        for(int y=step/2;y<size;y+=step){
            byte* row=(byte*)frame.Scan0+y*frame.Stride;
            for(int x=step/2;x<size;x+=step){
                if(Hit[y*size+x]<0)continue;
                byte* p=row+x*4;
                int neutral=(255-p[3])/2;
                int red=p[2]+neutral,green=p[1]+neutral,blue=p[0]+neutral;
                if(green<82 || green>240 || Max(red,Max(green,blue))-Min(red,Min(green,blue))>48)continue;
                r+=red;g+=green;b+=blue;n++;
            }
        }
        return n==0 ? Color.FromArgb(160,170,185) : Color.FromArgb(r/n,g/n,b/n);
    }
    static Color Shade(Color c,int delta){
        return Color.FromArgb(230,Min(255,Max(0,c.R+delta)),Min(255,Max(0,c.G+delta)),Min(255,Max(0,c.B+delta)));
    }
    Color ToolTone(Color glass,uint[] source,Rectangle box){
        if(source==null)return glass;
        // Reuse the refraction buffer. The two corners can sit over very
        // different parts of the desktop, even on the same window.
        double light=0;
        for(int y=box.Top;y<box.Bottom;y++)for(int x=box.Left;x<box.Right;x++){
            uint rgb=source[y*size+x];
            light+=.213*((rgb>>16)&255)+.715*((rgb>>8)&255)+.072*(rgb&255);
        }
        double bright=Smooth((light/(box.Width*box.Height)-145)/62);
        double lift=Min(24,Max(0,175-glass.G));
        double shade=Min(44,Max(0,glass.G-148));
        return Shade(glass,(int)Round(lift*(1-bright)-shade*bright));
    }
    static void DrawTool(Graphics g,Rectangle box,int kind,bool hot,Color tone){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X,box.Y);
        g.ScaleTransform(box.Width/44f,box.Height/44f);
        if(hot)tone=Shade(tone,18);
        using(var path=new GraphicsPath()){
            // Straight sides with four circular, seven-unit corner radii.
            path.AddArc(1.75f,1.75f,14,14,180,90);
            path.AddArc(28.25f,1.75f,14,14,270,90);
            path.AddArc(28.25f,28.25f,14,14,0,90);
            path.AddArc(1.75f,28.25f,14,14,90,90);
            path.CloseFigure();
            // A dark outside edge and a fine light bevel keep the silhouette
            // distinct even when the desktop matches the glass.
            using(var edge=new LinearGradientBrush(new Point(0,0),new Point(0,44),
                Color.FromArgb(138,37,46,61),Color.FromArgb(185,23,31,44)))
            using(var keyline=new Pen(edge,3.4f))g.DrawPath(keyline,path);
            using(var fill=new LinearGradientBrush(new Point(0,0),new Point(10,51),tone,tone)){
                fill.InterpolationColors=new ColorBlend{
                    Positions=new[]{0f,.22f,.42f,.76f,1f},
                    Colors=new[]{Shade(tone,14),Shade(tone,30),Shade(tone,12),Shade(tone,-8),Shade(tone,6)}
                };
                g.FillPath(fill,path);
            }
            using(var edge=new LinearGradientBrush(new Point(0,0),new Point(20,56),
                Color.FromArgb(230,255,255,255),Color.FromArgb(138,232,239,250)))
            using(var rim=new Pen(edge,1.15f))g.DrawPath(rim,path);
        }
        for(int pass=0;pass<2;pass++){
            var ink=pass==0?Color.FromArgb(162,249,252,255):Color.FromArgb(248,32,42,57);
            using(var pen=new Pen(ink,kind==1?2.35f:2.85f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                g.TranslateTransform(0,pass==0?.85f:-.85f);
                if(kind==1){
                    g.DrawEllipse(pen,13,14,18,18);
                    g.DrawLine(pen,20,10.5f,24,10.5f);
                    g.DrawLine(pen,22,11,22,14);
                    g.DrawLine(pen,28.6f,16.4f,30.5f,14.5f);
                    g.DrawLine(pen,22,23,25.5f,19);
                }else{g.DrawLine(pen,13,22,31,22);g.DrawLine(pen,22,13,22,31);}
            }
        }
        g.Restore(state);
    }
}
