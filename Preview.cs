using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
class Preview {
    static double Ease(double u){
        u=Math.Min(1,Math.Max(0,u));return u*u*(3-2*u);
    }
    // Drive the same response as the live widget without moving the cursor.
    static Point PointerDemo(Ribbon clock,int size,double seconds){
        double a=-2*Math.PI*Ease((seconds-1.8)/11.8);
        double reach=Ease((seconds-.4)/1.3)-Ease((seconds-13.7)/1.3);
        double r=181-61*reach;
        double x=(162+r*Math.Cos(a))*size/324;
        double y=(168+.95*r*Math.Sin(a))*size/324;
        if(r<143)clock.PointAt(x,y);else clock.Release();
        clock.Follow(1.0/30);
        return new Point((int)Math.Round(x),(int)Math.Round(y));
    }
    internal static uint[] Backdrop(int size, int style){
        var colors=new uint[size*size];
        for(int i=0;i<colors.Length;i++){
            double x=(double)(i%size)/size,y=(double)(i/size)/size;
            double a=.5+.5*Math.Cos(3*x+2*y);
            double b=Math.Exp(-Math.Pow((y-.75+.37*Math.Sin(x*3.1))/.115,2));
            double c=Math.Exp(-Math.Pow((y-.83+.39*Math.Sin(x*3.1))/.025,2));
            int r=(int)(15+64*a+65*b+57*c),g=(int)(29+67*a+120*b+42*c),bl=(int)(64+75*a+92*b+20*c);
            colors[i]=style==1 ? 0xffe5e5e5 : style==2 ? 0xff1d2733 : 0xff000000u|(uint)((r<<16)|(g<<8)|bl);
        }
        return colors;
    }
    internal static void Composite(Bitmap b,uint[] plate){
        var area=new Rectangle(0,0,b.Width,b.Height);
        var data=b.LockBits(area,ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
        var buf=new int[plate.Length];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0,buf,0,buf.Length);
        for(int i=0;i<buf.Length;i++){
            uint front=(uint)buf[i],a=255-(front>>24),back=plate[i];
            uint rgb=0;
            for(int k=0;k<24;k+=8) rgb|=(((front>>k)&255)+((back>>k)&255)*a/255)<<k;
            buf[i]=(int)(rgb|0xff000000);
        }
        System.Runtime.InteropServices.Marshal.Copy(buf,0,data.Scan0,buf.Length);
        b.UnlockBits(data);
    }
    static void Main(string[] args){
        int s=int.Parse(args[0]);
        var w=System.Diagnostics.Stopwatch.StartNew();
        var clock=new Ribbon(s);
        Console.Error.WriteLine("Map {0} ms", w.ElapsedMilliseconds);
        using(var b=new Bitmap(s,s,PixelFormat.Format32bppPArgb)){
            if(args.Length>1 && args[1]=="icon"){
                clock.Draw(b,5,0,0,false,true);
                using(var stream=new MemoryStream()){
                    b.Save(stream,ImageFormat.Png);
                    using(var file=new BinaryWriter(File.Create("FoldClock.ico"))){
                        file.Write((short)0); file.Write((short)1); file.Write((short)1);
                        file.Write(0); file.Write((short)1); file.Write((short)32);
                        file.Write((int)stream.Length); file.Write(22); file.Write(stream.ToArray());
                    }
                }
            } else if(args.Length>1 && args[1]=="tools"){
                clock.Samples=4;
                var fade=new ToolFade();
                fade.Reveal(0);
                foreach(int style in new[]{0,1,2}){
                    var plate=Backdrop(s,style);
                    foreach(double seconds in new[]{0,.17,1,10.36,11}){
                        clock.ToolOpacity=fade.Opacity(seconds);
                        clock.Draw(b,3,40,0,false,false,plate);
                        Composite(b,plate);
                        b.Save("preview/buttons-"+style+"-"+(int)Math.Round(seconds*100)+".png");
                    }
                }
            } else if(args.Length>1 && args[1]=="hour"){
                var plate=Backdrop(s,0);
                clock.Samples=4;
                foreach(int t in new[]{100,180,195,210,220,225,239,240,415,550,640,700,719,761,1420,1439,0}){
                    clock.Draw(b,t/60,t%60,0,false,false,plate);
                    Composite(b,plate);
                    b.Save("preview/hour-"+(t/60).ToString("00")+(t%60).ToString("00")+".png");
                    if(t==220){
                        clock.Draw(b,3,40,0,false,false,plate,showMinutes:false);
                        Composite(b,plate);
                        b.Save("preview/hour-0340-no-minutes.png");
                    }
                }
            } else if(args.Length>1 && args[1]=="sun"){
                clock.Samples=4;
                var plate=Backdrop(s,0);
                for(int k=0;k<2;k++){
                    int t=(int)Math.Round(Sunlight.Default.Crossing(DateTime.Today,k==1,TimeZoneInfo.Local));
                    if(t<0 || t>=1440)continue;
                    clock.Draw(b,t/60,t%60,0,false,false,plate);
                    Composite(b,plate);
                    b.Save(k==0?"preview/sunrise.png":"preview/sunset.png");
                }
            } else if(args.Length>1 && args[1]=="colors"){
                clock.Samples=4;
                var plate=Backdrop(s,0);
                clock.Mark(64,132,1,false);
                clock.Mark(243,286,1,false,0x0DB9B2);
                clock.Mark(623,703,1,false,0x8E65F2);
                clock.Mark(835,882,1,false,0xFA8436);
                clock.Mark(1196,1267,1,false,0x4288F7);
                clock.Draw(b,7,5,0,false,false,plate);
                Composite(b,plate);b.Save("preview/colors.png");
            } else if(args.Length>1 && args[1]=="edges"){
                clock.Samples=3;
                for(int j=0;j<5;j++){
                    var plate=Backdrop(s,j==3?1:0);
                    clock.ClearCalendar();
                    clock.TiltX=j==2?43:12;clock.TiltY=j==2?0:-6;
                    clock.Reveal=j==2?1:0;
                    clock.WaveSeconds=j*3.75;
                    if(j==0){
                        clock.Mark(0,16,1,false);clock.Mark(30,60,1,false);
                        clock.Mark(138,206,1,false);clock.Mark(613,679,1,false);
                        clock.Mark(788,840,1,false);clock.Mark(1274,1336,1,true);
                    }else if(j==4){
                        for(int t=10;t<1370;t+=37)clock.Mark(t,t,1,false);
                    }else{
                        clock.Mark(14,37,1,false);clock.Mark(97,154,1,false);
                        clock.Mark(341,402,1,false);clock.Mark(596,695,1,false);
                        clock.Mark(842,902,1,true);clock.Mark(1141,1186,1,false);
                    }
                    clock.Draw(b,10,28,0,false,false,plate);
                    Composite(b,plate);b.Save("preview/edges"+j+".png");
                }
            } else if(args.Length>1 && args[1]=="agenda"){
                var plate=Backdrop(s,0);
                clock.Samples=3;
                for(int j=0;j<10;j++){
                    clock.ClearCalendar();
                    clock.Mark(90,165,1,false);clock.Mark(348,402,1,false);clock.Mark(689,689,1,false);
                    clock.Mark(1040,1100,1,true);clock.Mark(1362,1378,.6f,false);
                    clock.Reveal=j==0?0:1;
                    clock.TiltX=j==0?12:27+3*j;clock.TiltY=j==0?-6:0;
                    clock.Draw(b,10,28,0,false,false,plate);
                    Composite(b,plate);b.Save("preview/agenda"+j+".png");
                    int[] bins=new int[1440];
                    foreach(float minute in clock.Hit)if(minute>=0)bins[(int)Math.Round(minute)%1440]++;
                    Console.Write("Angle "+clock.TiltX+" missing: ");
                    int start=-1;
                    for(int i=0;i<=1440;i++){
                        if(i<1440 && bins[i]==0){if(start<0)start=i;}
                        else if(start>=0){if(i-start>2)Console.Write("{0}-{1} ",start,i-1);start=-1;}
                    }
                    Console.WriteLine();
                }
            } else if(args.Length>1 && args[1]=="tilt"){
                clock.TiltX=38;clock.TiltY=-18;clock.Samples=3;
                var plate=Backdrop(s,0);
                clock.Draw(b,10,28,0,false,false,plate);
                Composite(b,plate);b.Save("preview/tilt.png");
            } else if(args.Length>1 && args[1]=="phases"){
                var plate=Backdrop(s,0);
                clock.Samples=3;
                for(int j=0;j<=4;j++){
                    if(j==4){clock.TiltX=0;clock.TiltY=0;}
                    clock.WaveSeconds=j*Ribbon.WavePeriod/4.0;
                    clock.Draw(b,10,28,0,false,false,plate);
                    Composite(b,plate);b.Save("preview/phase"+j+".png");
                }
            } else if(args.Length>1 && args[1]=="motion"){
                var plate=Backdrop(s,0);
                for(int i=0;i<=8;i++){
                    clock.Draw(b,11,58,i/8.0,true,false,plate);
                    Composite(b,plate);
                    b.Save("preview/step"+i+".png");
                }
            } else if(args.Length>1 && args[1]=="test"){
                clock.Samples=4;
                for(int j=0;j<3;j++){
                    if(j==1){clock.transmission=.58f;clock.scatter=.37f;clock.reflectivity=1.26f;}
                    if(j==2){clock.transmission=.40f;clock.scatter=.51f;clock.reflectivity=.9f;}
                    for(int n=0;n<3;n++){
                        var plate=Backdrop(s,n);
                        clock.Draw(b,new[]{12,11,10}[n],new[]{58,59,28}[n],0,false,false,plate);
                        Composite(b,plate);
                        b.Save("preview/variant"+j+"-"+n+".png");
                    }
                }
            } else if(args.Length>1 && args[1]=="studio"){
                clock.Samples=4;
                for(int n=0;n<3;n++){
                    var plate=Backdrop(s,n);
                    clock.Draw(b,n==0 ? 10 : 4,28,0,false,false,plate);
                    Composite(b,plate);
                    b.Save("preview/glass"+n+".png");
                }
            } else if(args.Length==1) {
                foreach(int h in new int[]{0,4,6,10,11,12,18,21,23}){
                    w.Restart();
                    clock.Draw(b,h,h==0 ? 0 : 59,0);
                    Console.Error.WriteLine("Frame {0} ms", w.ElapsedMilliseconds);
                    b.Save("preview/"+h+".png");
                }
            } else {
                using(var output=Console.OpenStandardOutput()){
                    var plate=Backdrop(s,0);
                    byte[] frame=new byte[s*s*4];
                    bool orbit=args[1]=="orbit", hover=args[1]=="hover", wave=args[1]=="wave" || hover;
                    bool events=args[1]=="events";
                    int frames=wave ? 30*Ribbon.WavePeriod : orbit ? 300 : 24*45;
                    if(events)frames=420;
                    clock.Samples=orbit || wave ? 3 : 2;
                    var tools=new ToolFade();
                    for(int i=0;i<frames;i++){
                        clock.WaveSeconds=i/30.0;
                        Point pointer=hover ? PointerDemo(clock,s,clock.WaveSeconds) : Point.Empty;
                        if(hover && i>0 && clock.Pick(pointer)>=0)tools.Reveal(clock.WaveSeconds);
                        clock.ToolOpacity=tools.Opacity(clock.WaveSeconds);
                        double t=Math.Max(0,Math.Min(1,(i%45-9)/31.8));
                        t=t*t*t*(t*(t*6-15)+10);
                        if(events){
                            double seconds=i/30.0;
                            double open=Ease((seconds-1.3)/.64)-Ease((seconds-3.7)/.64);
                            clock.Reveal=open;
                            clock.TiltX=(float)(12+31*open);clock.TiltY=(float)(-6*(1-open));
                            int elapsed=Math.Max(0,i-150)/6;
                            double glide=i<150?0:(Ease(Math.Min(1,(i%6)/4.0))-1)/60;
                            clock.ClearCalendar();
                            if(elapsed<40)clock.Mark(Math.Max(0,16-elapsed),40-elapsed,1,false);
                            clock.Mark(337-elapsed,403-elapsed,1,false,0x8E65F2);
                            clock.Mark(1393-elapsed,1420-elapsed,1,false,0x0DB9B2);
                            clock.Draw(b,10+(28+elapsed)/60,(28+elapsed)%60,glide,false,false,plate);
                        }else if(wave){
                            clock.Draw(b,10,28,0,false,false,plate);
                        }else if(orbit){
                            double a=2*Math.PI*i/frames;
                            clock.TiltX=(float)(12+23*(1-Math.Cos(a)));
                            clock.TiltY=(float)(-6+25*Math.Sin(a));
                            clock.Draw(b,10,28,0,true,false,plate);
                        }else clock.Draw(b,(i/45+10)%24,8,t,true,false,plate);
                        Composite(b,plate);
                        if(hover){
                            using(var g=Graphics.FromImage(b)){
                                var cursor=System.Windows.Forms.Cursors.Arrow;
                                cursor.Draw(g,new Rectangle(pointer,cursor.Size));
                            }
                        }
                        var data=b.LockBits(new Rectangle(0,0,s,s),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                        System.Runtime.InteropServices.Marshal.Copy(data.Scan0,frame,0,frame.Length);
                        b.UnlockBits(data);
                        output.Write(frame,0,frame.Length);
                    }
                }
            }
        }
    }
}
