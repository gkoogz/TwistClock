using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Markup;
using Forms=System.Windows.Forms;
using RectI=System.Drawing.Rectangle;

class GlassPanel : Window {
    internal static readonly CultureInfo English=CultureInfo.GetCultureInfo("en-US");
    protected static SolidColorBrush Ink(string rgb){
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(rgb));b.Freeze();return b;
    }
    protected static LinearGradientBrush Wash(string a,string b,double angle=85){
        return new LinearGradientBrush(Ink(a).Color,Ink(b).Color,angle);
    }
    static readonly ControlTemplate rounded=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ButtonBase'>
          <Border x:Name='Plate' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' CornerRadius='11'
           Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}' BorderThickness='1'
           BorderBrush='{TemplateBinding BorderBrush}'>
          <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
          </Border>
          <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='BorderBrush' Value='#998195AE'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter Property='BorderBrush' Value='#37678B'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='.70'/></Trigger>
          </ControlTemplate.Triggers></ControlTemplate>");
    protected readonly StackPanel body=new StackPanel();
    readonly Grid shell=new Grid();
    readonly System.Windows.Shapes.Path outline=new System.Windows.Shapes.Path{
        Stroke=Brushes.White,StrokeThickness=1.35,StrokeLineJoin=PenLineJoin.Round,IsHitTestVisible=false};
    double tipX,panelHeight;
    bool upward;
    protected float tipAmount=1;
    readonly Border plate;
    protected readonly IntPtr hwnd;
    protected readonly double scale;
    protected RectI area;
    [DllImport("user32")] protected static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
    protected GlassPanel(bool interactive){
        ShowInTaskbar=false;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;Topmost=true;
        WindowStartupLocation=WindowStartupLocation.Manual;ShowActivated=interactive;
        FontFamily=new FontFamily("Segoe UI");FontSize=13;Foreground=Ink("#29384B");
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        SizeToContent=SizeToContent.Height;
        hwnd=new WindowInteropHelper(this).EnsureHandle();
        scale=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11;
    }
    protected GlassPanel(RectI anchor,bool interactive,bool corner=false):this(interactive){
        area=Forms.Screen.FromRectangle(anchor).WorkingArea;
        if(interactive)System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(this);
        Width=interactive?Math.Max(292,anchor.Width*(corner?.90:.82)/scale)+24:360;
        Width=Math.Min(Width,area.Width/scale);
        double pad=Width<355?13:18;
        plate=new Border{CornerRadius=new CornerRadius(23),Margin=new Thickness(12,17,12,17),
            Background=Wash("#ECF8FBFF","#E4D3DEED",72),BorderBrush=Brushes.White,
            BorderThickness=new Thickness(1.35),Padding=new Thickness(pad,13,pad,15),
            Effect=new DropShadowEffect{Color=Ink("#172740").Color,BlurRadius=20,ShadowDepth=4,Opacity=.29}};
        var surface=new Grid();
        var sheen=new LinearGradientBrush{StartPoint=new Point(.17,0),EndPoint=new Point(.74,1)};
        sheen.GradientStops.Add(new GradientStop(Ink("#69FFFFFF").Color,0));
        sheen.GradientStops.Add(new GradientStop(Ink("#20FFFFFF").Color,.28));
        sheen.GradientStops.Add(new GradientStop(Ink("#00FFFFFF").Color,.53));
        sheen.GradientStops.Add(new GradientStop(Ink("#35EDF6FF").Color,1));
        surface.Children.Add(new Border{CornerRadius=new CornerRadius(21),Margin=new Thickness(-pad+2,-10,-pad+2,-12),
            Background=sheen,BorderBrush=Wash("#C4FFFFFF","#6195A6BC"),BorderThickness=new Thickness(1),IsHitTestVisible=false});
        surface.Children.Add(body);plate.Child=surface;
        if(interactive){
            // A single outline has no horizontal stroke across the base of
            // the pointer. Keep it outside the content's size calculation.
            outline.Fill=plate.Background;outline.Effect=plate.Effect;
            plate.Effect=null;plate.Background=plate.BorderBrush=Brushes.Transparent;
            var backdrop=new Canvas{IsHitTestVisible=false};
            backdrop.Children.Add(outline);shell.Children.Add(backdrop);
        }
        shell.Children.Add(plate);Content=shell;
    }
    protected static TextBlock Text(string s,double sz=13,bool strong=false,string ink="#29384B"){
        return new TextBlock{Text=s,FontSize=sz,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=Ink(ink),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    protected static System.Windows.Shapes.Path Symbol(string data,double size,string ink="#4F6077"){
        return new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stretch=Stretch.Uniform,
            Width=size,Height=size,Stroke=Ink(ink),StrokeThickness=1.65,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,VerticalAlignment=VerticalAlignment.Center};
    }
    protected static Button ActionButton(object label,Action act,string hint=null,bool primary=false){
        var button=new Button{Content=label,Template=rounded,ToolTip=hint,
            Background=primary?Wash("#526781","#354861"):Wash("#C5FFFFFF","#77F2F7FF"),
            Foreground=primary?Brushes.White:Ink("#384B63"),BorderBrush=Ink("#9FFFFFFF"),
            FontWeight=FontWeights.SemiBold,FontSize=13,Cursor=Cursors.Hand,Padding=new Thickness(10,5,10,5),
            MinHeight=32,HorizontalContentAlignment=HorizontalAlignment.Center};
        button.Click+=(s,e)=>act();return button;
    }
    protected static Button CloseButton(Action close){
        var b=ActionButton(Symbol("M2,2 L14,14 M14,2 L2,14",13),close,"Close  ·  Esc");
        b.Width=32;b.Padding=new Thickness(5);b.Margin=new Thickness(6,0,0,0);return b;
    }
    protected static DockPanel Row(UIElement fill,params UIElement[] right){
        var row=new DockPanel{LastChildFill=true};
        for(int i=right.Length-1;i>=0;i--){
            DockPanel.SetDock(right[i],Dock.Right);row.Children.Add(right[i]);
        }
        row.Children.Add(fill);return row;
    }
    protected static Border Frost(UIElement child,double top=0){
        return new Border{Child=child,Margin=new Thickness(0,top,0,0),Padding=new Thickness(10,6,10,6),
            CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),
            BorderBrush=Wash("#7CA9B9CE","#FFFFFFFF"),Background=Wash("#8DE4ECF8","#C6FFFFFF")};
    }
    protected void Position(RectI anchor,int tool,int rim,RectI icon){
        shell.Measure(new Size(Width,double.PositiveInfinity));
        double h=shell.DesiredSize.Height;
        int wp=(int)Math.Round(Width*scale),hp=(int)Math.Ceiling(h*scale);
        int x=Math.Max(area.Left,Math.Min(area.Right-wp,anchor.Left+(anchor.Width-wp)/2));
        int above=anchor.Top+(tool!=0?icon.Top:0)-hp+(int)Math.Round(4*scale);
        int below=anchor.Top+(tool!=0?icon.Bottom:rim)-(int)Math.Round(4*scale);
        upward=below+hp<=area.Bottom || above<area.Top;
        int y=Math.Max(area.Top,Math.Min(area.Bottom-hp,upward?below:above));
        tipX=(anchor.Left+(tool==0?anchor.Width*.5:icon.Left+icon.Width*.5)-x)/scale;
        panelHeight=hp/scale;
        ShapePanel();
        Left=x/scale;Top=y/scale;
        SetWindowPos(hwnd,new IntPtr(-1),x,y,0,0,0x11);
    }
    protected void ShapePanel(){
        if(panelHeight==0)return;
        const double edge=17.65;
        double clearance=Math.Min(tipX,Width-tipX)-12.65;
        double radius=Math.Max(5,Math.Min(22.35,clearance-11.5));
        Geometry contour=new RectangleGeometry(new Rect(12.65,edge,Width-25.3,panelHeight-2*edge),radius,radius);
        if(tipAmount>.001){
            double y=upward?edge:panelHeight-edge;
            double dy=upward?-1:1;
            double extent=11.5*Math.Sqrt(tipAmount);
            var pointer=new StreamGeometry();
            using(var g=pointer.Open()){
                g.BeginFigure(new Point(tipX-extent,y-dy),true,true);
                g.LineTo(new Point(tipX,y+dy*(edge-4)*tipAmount),true,true);
                g.LineTo(new Point(tipX+extent,y-dy),true,true);
            }
            contour=new CombinedGeometry(GeometryCombineMode.Union,contour,pointer);
        }
        contour.Freeze();outline.Data=contour;
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e){
        if(e.Key==Key.Escape){e.Handled=true;Close();return;}
        base.OnPreviewKeyDown(e);
    }
}

sealed class EventTip : GlassPanel {
    [DllImport("user32",EntryPoint="GetWindowLongW")] static extern int GetStyle(IntPtr h,int index);
    [DllImport("user32",EntryPoint="SetWindowLongW")] static extern int SetStyle(IntPtr h,int index,int value);
    public IntPtr VisibleHandle => IsVisible ? hwnd : IntPtr.Zero;
    System.Drawing.Point lastPoint;
    public EventTip():base(false){
        // A layered, transparent tool window never activates or takes a
        // click from the ribbon, including when it overlaps the crossover.
        const int noActivate=0x08000000,toolWindow=0x80,transparent=0x20;
        SetStyle(hwnd,-20,GetStyle(hwnd,-20)|noActivate|toolWindow|transparent);
        Focusable=false;IsHitTestVisible=false;
        SizeToContent=SizeToContent.Manual;
        Content=new Border{Child=body,CornerRadius=new CornerRadius(11),
            Margin=new Thickness(9,8,9,11),Padding=new Thickness(11,7,12,8),
            Background=Wash("#F8FBFDFF","#F0DEE7F3"),BorderBrush=Brushes.White,BorderThickness=new Thickness(1),
            Effect=new DropShadowEffect{Color=Ink("#142742").Color,ShadowDepth=2,Opacity=.32,BlurRadius=12}};
    }
    internal static string When(DateTime now,DateTime start,int duration){
        string day=start.Date==now.Date?"":start.Date>now.Date?"Tomorrow · ":"Yesterday · ";
        var end=start.AddMinutes(duration);
        bool sameHalf=duration>0 && start.Date==end.Date && start.Hour/12==end.Hour/12;
        return day+start.ToString(sameHalf?"h:mm":"h:mm tt",English)+
            (duration>0?" – "+end.ToString("h:mm tt",English):"");
    }
    void Fill(List<(ClockEvent Item,DateTime At)> matches,DateTime now){
        body.Children.Clear();
        foreach(var hit in matches.Take(3)){
            var row=new DockPanel{Margin=new Thickness(0,body.Children.Count==0?0:7,0,0)};
            row.Children.Add(new System.Windows.Shapes.Ellipse{Width=8,Height=8,
                Margin=new Thickness(0,5,8,0),VerticalAlignment=VerticalAlignment.Top,
                Stroke=Ink("#25273850"),StrokeThickness=.8,Fill=Ink("#"+(hit.Item.Highlight&0xffffff).ToString("X6"))});
            var lines=new StackPanel();
            var title=Text(hit.Item.Title,13,true,"#1E2F46");
            title.TextWrapping=TextWrapping.Wrap;
            title.MaxHeight=36;
            lines.Children.Add(title);
            lines.Children.Add(Text(When(now,hit.At,hit.Item.Duration),12,false,"#405672"));
            row.Children.Add(lines);
            body.Children.Add(row);
        }
        if(matches.Count>3)body.Children.Add(Text("+"+(matches.Count-3)+" more",12,true,"#405672"));
        var plate=(Border)Content;
        plate.Measure(new Size(Math.Min(286,area.Width/scale),double.PositiveInfinity));
        Width=Math.Ceiling(plate.DesiredSize.Width);
        Height=Math.Ceiling(plate.DesiredSize.Height);
    }
    public void Present(List<(ClockEvent Item,DateTime At)> matches,DateTime now,System.Drawing.Point p){
        if(IsVisible && p==lastPoint)return;
        lastPoint=p;
        area=Forms.Screen.FromPoint(p).WorkingArea;
        if(!IsVisible)Fill(matches,now);
        int w=(int)Math.Ceiling(Width*scale),h=(int)Math.Ceiling(Height*scale);
        int gap=(int)Math.Round(8*scale);
        int x=p.X+gap,y=p.Y+2*gap;
        if(x+w>area.Right)x=p.X-w-gap;
        if(y+h>area.Bottom)y=p.Y-h-gap;
        x=Math.Max(area.Left,Math.Min(x,area.Right-w));
        y=Math.Max(area.Top,Math.Min(y,area.Bottom-h));
        Left=x/scale;Top=y/scale;
        if(!IsVisible)Show();
    }
}

sealed partial class EventPanel : GlassPanel {
    readonly Schedule book;
    readonly RectI anchor;
    readonly int tool;
    readonly RectI icon;
    public int Tool => tool;
    readonly DispatcherTimer idle=new DispatcherTimer{Interval=TimeSpan.FromMinutes(5)};
    System.Drawing.Point? lastPointer;
    bool pickingColor;
    ContextMenu repeatChoices;
    int rim;
    readonly Action<ClockEvent> preview;
    static readonly int[] colors={Ribbon.DefaultRed,0xFA8436,0xE7B51F,0x4DB967,0x0DB9B2,0x4288F7,0x8E65F2,0xE354A5};
    static readonly string[] colorNames={"Red","Orange","Gold","Green","Teal","Blue","Purple","Pink"};
    readonly Button[] swatches=new Button[colors.Length+1];
    sealed class PickerOwner : Forms.IWin32Window {
        public IntPtr Handle {get;private set;}
        public PickerOwner(IntPtr window){Handle=window;}
    }
    static Brush HighlightInk(int rgb){return Ink("#"+(rgb&0xffffff).ToString("X6"));}
    void ChooseColor(int rgb){
        current.Highlight=rgb&0xffffff;
        ShowColors();
        UpdateDraft();
    }
    void CustomColor(){
        pickingColor=true;idle.Stop();
        try{
            using(var dialog=new Forms.ColorDialog{FullOpen=true,AnyColor=true,
                Color=System.Drawing.Color.FromArgb(unchecked((int)0xff000000)|current.Highlight)}){
                if(dialog.ShowDialog(new PickerOwner(hwnd))==Forms.DialogResult.OK)
                    ChooseColor(dialog.Color.ToArgb());
            }
        }finally{
            pickingColor=false;
            if(IsVisible)Activity();
        }
    }
    void ShowColors(){
        int selected=Array.IndexOf(colors,current.Highlight);
        for(int i=0;i<swatches.Length;i++){
            bool custom=i==colors.Length;
            bool chosen=custom?selected<0:i==selected;
            int rgb=custom?current.Highlight:colors[i];
            var face=new Grid{Width=23,Height=23};
            if(chosen)face.Children.Add(new System.Windows.Shapes.Ellipse{
                Stroke=Ink("#596B80"),StrokeThickness=1.2,Fill=Ink("#F7FFFFFF")});
            if(!custom || chosen){
                face.Children.Add(new System.Windows.Shapes.Ellipse{
                    Margin=new Thickness(chosen?3:2),Fill=HighlightInk(rgb),
                    Stroke=Ink("#30566B85"),StrokeThickness=.6});
            }
            if(chosen || custom){
                int brightness=((rgb>>16)*299+((rgb>>8)&255)*587+(rgb&255)*114)/1000;
                face.Children.Add(Symbol(custom?"M1 12 L2 9 L10 1 L13 4 L5 12 Z M8 3 L11 6":"M1 6 L4 9 L11 2",
                    custom&&!chosen?15:11,!chosen || brightness>165?"#35455D":"#FFFFFF"));
            }
            swatches[i].Content=face;
        }
    }
    UIElement ColorRow(){
        var row=new UniformGrid{Rows=1,Columns=swatches.Length,Margin=new Thickness(0,6,0,0)};
        for(int j=0;j<swatches.Length;j++){
            int i=j;bool custom=i==colors.Length;
            var b=ActionButton(null,()=>{if(custom)CustomColor();else ChooseColor(colors[i]);},
                custom?"Custom color":colorNames[i]);
            b.MinHeight=27;b.Padding=new Thickness(0);
            b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;b.Focusable=false;
            row.Children.Add(b);swatches[i]=b;
        }
        ShowColors();return row;
    }
    internal TextBox name,notes,date,start,end,minutes;
    internal Button save,del;
    TextBlock message,leadLabel,heading;
    Button repeat;
    UniformGrid daysRow;
    readonly ToggleButton[] dayButtons=new ToggleButton[7];
    static readonly DayOfWeek[] week={DayOfWeek.Monday,DayOfWeek.Tuesday,DayOfWeek.Wednesday,
        DayOfWeek.Thursday,DayOfWeek.Friday,DayOfWeek.Saturday,DayOfWeek.Sunday};
    static readonly string[] dayLabels={"M","T","W","Th","F","S","S"};
    Border reminder;
    Popup calendar;
    ClockEvent current;
    bool existing,busy,confirming,needFocus;
    static readonly string[] rules={"Once","Daily","Weekdays","Weekly","Monthly","Yearly"};
    public EventPanel(Schedule book,RectI anchor,int tool,int rim,RectI icon,Action<ClockEvent> preview)
        :base(anchor,true,tool!=0){
        this.book=book;this.anchor=anchor;this.tool=tool;this.rim=rim;this.preview=preview;
        this.icon=icon;
        Title="Fold Clock";
        Activated+=(s,e)=>QueueTitleFocus();
        ContentRendered+=(s,e)=>QueueTitleFocus();
        WatchInput(this);
        idle.Tick+=(s,e)=>Close();
        Deactivated+=(s,e)=>{
            if(pickingColor)return;
            // Let the target of a click run first. In particular, switching
            // corner buttons must never dismiss the newly opened panel.
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(IsVisible && !IsActive && !pickingColor)Close();
            }));
        };
        Closed+=(s,e)=>{
            idle.Stop();
            if(calendar!=null)calendar.IsOpen=false;
            if(repeatChoices!=null)repeatChoices.IsOpen=false;
        };
    }
    void Activity(){
        idle.Stop();
        if(!pickingColor)idle.Start();
    }
    void WatchInput(UIElement surface){
        surface.PreviewKeyDown+=(s,e)=>Activity();
        surface.PreviewTextInput+=(s,e)=>Activity();
        surface.PreviewMouseDown+=(s,e)=>Activity();
        surface.PreviewMouseWheel+=(s,e)=>Activity();
        surface.PreviewMouseMove+=(s,e)=>{
            var p=Forms.Cursor.Position;
            if(lastPointer==p)return;
            lastPointer=p;Activity();
        };
    }
    void Place(){
        Activity();
        Position(anchor,tool,rim,icon);
        if(!IsVisible)Show();
        Activate();
    }
    internal void TrackRim(int bottom){
        if(tool!=0 || rim==bottom || !IsVisible)return;
        rim=bottom;Position(anchor,tool,rim,icon);
    }
    internal void SyncTip(float opacity){
        if(tool==0 || tipAmount==opacity)return;
        tipAmount=opacity;ShapePanel();
    }
    void FocusTitle(){
        if(!needFocus || !IsVisible || name==null)return;
        if(IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox &&
            !name.IsKeyboardFocused){needFocus=false;return;}
        name.Focus();
        Keyboard.Focus(name);
        if(name.IsKeyboardFocused){name.SelectAll();needFocus=false;}
    }
    void QueueTitleFocus(){
        if(needFocus)Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
            if(IsActive)FocusTitle();
        }));
    }
    public void Edit(ClockEvent item){
        busy=true;
        body.Children.Clear();confirming=false;
        current=item.Copy();existing=book.Items.Any(i=>i.Id==item.Id);
        heading=Text("",17,true);
        var timer=new StackPanel{Orientation=Orientation.Horizontal};
        timer.Children.Add(Symbol("M9 4 A7 7 0 1 1 8.99 4 M7 1 H11 M9 1 V4 M9 11 L12 8",17));
        leadLabel=Text("",12,true);leadLabel.Margin=new Thickness(5,0,0,0);
        timer.Children.Add(leadLabel);
        var clock=ActionButton(timer,ToggleLead,"Advance reminder");
        clock.Padding=new Thickness(9,5,9,5);
        body.Children.Add(Row(heading,clock,CloseButton(Close)));
        minutes=Input("",13);minutes.Width=45;minutes.TextAlignment=TextAlignment.Center;
        var atStart=ActionButton("At start",()=>SetLead(ClockEvent.AtStart),"Only notify at the start");
        var off=ActionButton("Off",()=>SetLead(ClockEvent.Silent),"No advance or start alerts");
        var apply=ActionButton("Apply",ApplyLead);
        foreach(var b in new[]{atStart,off,apply}){
            b.Padding=new Thickness(7,4,7,4);b.Margin=new Thickness(3,0,0,0);
        }
        minutes.Background=Ink("#AFFFFFFF");
        var leadRow=Row(Text(Width>=355?"Minutes before":"Min",12,true),minutes,atStart,off,apply);
        reminder=Frost(leadRow,8);reminder.Visibility=Visibility.Collapsed;body.Children.Add(reminder);
        ShowLead();
        name=Input(item.Title,18);notes=Input(item.Notes,13);
        name.MaxLength=140;notes.MaxLength=2048;
        name.TabIndex=0;notes.TabIndex=1;
        var fields=new StackPanel();
        fields.Children.Add(Placeholder(name,"Event name"));
        fields.Children.Add(new Border{Background=Ink("#38A8B6C5"),Height=1,Margin=new Thickness(0,4,0,4)});
        fields.Children.Add(Placeholder(notes,"Comments (optional)"));
        body.Children.Add(Frost(fields,12));
        body.Children.Add(ColorRow());
        date=Input(item.Start.ToString("MMM d, yyyy",English),13);
        date.TabIndex=2;
        var picker=ActionButton(Symbol("M1,4 H17 V18 H1 Z M1,8 H17 M5,1 V6 M13,1 V6",16),CalendarOpen,"Choose date");
        picker.Width=29;picker.MinHeight=26;picker.Padding=new Thickness(3);
        repeat=ActionButton("",RepeatMenu,"Repeat");
        repeat.Margin=new Thickness(6,0,0,0);
        var dateRow=Row(Frost(Row(date,picker)),repeat);
        dateRow.Margin=new Thickness(0,6,0,0);body.Children.Add(dateRow);
        daysRow=new UniformGrid{Rows=1,Columns=7,Margin=new Thickness(-2,7,-2,0)};
        for(int i=0;i<week.Length;i++){
            DayOfWeek day=week[i];
            string label=English.DateTimeFormat.GetDayName(day);
            var button=new ToggleButton{Content=dayLabels[i],Template=repeat.Template,ToolTip=label,
                Margin=new Thickness(2,0,2,0),Height=32,Padding=new Thickness(0),
                FontSize=13,FontWeight=FontWeights.SemiBold,HorizontalContentAlignment=HorizontalAlignment.Center,
                BorderBrush=Ink("#BFFFFFFF"),Cursor=Cursors.Hand};
            System.Windows.Automation.AutomationProperties.SetName(button,label);
            button.Click+=(s,e)=>ToggleDay(day);
            dayButtons[i]=button;
            daysRow.Children.Add(button);
        }
        body.Children.Add(daysRow);
        ShowRepeat();
        date.TextChanged+=(s,e)=>ShowRepeat();
        start=Input(FormatTime(item.Start),14);
        end=Input(item.Duration==0?"":FormatTime(item.Start.AddMinutes(item.Duration)),14);
        start.TabIndex=3;end.TabIndex=4;
        var timeGrid=new Grid{Margin=new Thickness(0,8,0,0)};
        for(int i=0;i<2;i++){
            timeGrid.ColumnDefinitions.Add(new ColumnDefinition());
            var c=new StackPanel();c.Children.Add(Text(i==0?"Starts":"Ends",11,true,"#5D7188"));
            c.Children.Add(i==0?(UIElement)start:Placeholder(end,"No end"));
            var cell=Frost(c);Grid.SetColumn(cell,i);cell.Margin=new Thickness(i==0?0:4,0,i==0?4:0,0);
            timeGrid.Children.Add(cell);
        }
        body.Children.Add(timeGrid);
        message=Text("",12,false,"#455E79");message.TextWrapping=TextWrapping.Wrap;
        message.Margin=new Thickness(2,6,0,0);body.Children.Add(message);
        save=ActionButton(existing?"Save changes":"Save event",SaveEvent,"Enter",true);
        save.TabIndex=5;save.MinHeight=35;
        del=ActionButton("Delete",DeleteEvent);del.Foreground=Ink("#A33748");
        var manage=ActionButton(tool==1?"All series":"Upcoming",()=>ListEvents(tool==1));
        var foot=Row(new StackPanel{Orientation=Orientation.Horizontal,Children={existing?del:manage}},save);
        foot.Margin=new Thickness(0,10,0,0);body.Children.Add(foot);
        foreach(var f in new[]{start,end,date})f.TextChanged+=(s,e)=>UpdateDraft();
        needFocus=true;
        FocusManager.SetFocusedElement(this,name);
        busy=false;UpdateDraft();Place();UpdateLayout();FocusTitle();
        QueueTitleFocus();
    }
    static string FormatTime(DateTime t){return t.ToString("h:mm tt",English);}
    static TextBox Input(string value,double size){
        var t=new TextBox{Text=value??"",BorderThickness=new Thickness(0),Background=Brushes.Transparent,
            Foreground=Ink("#24364B"),SelectionBrush=Ink("#7DA2D9"),CaretBrush=Ink("#28476E"),
            Padding=new Thickness(0,2,0,2),FontSize=size,VerticalAlignment=VerticalAlignment.Center};
        t.GotKeyboardFocus+=(s,e)=>t.SelectAll();
        return t;
    }
    static Grid Placeholder(TextBox input,string hint){
        var host=new Grid();
        var ghost=Text(hint,input.FontSize,false,"#708199");ghost.Margin=new Thickness(2,0,0,0);
        ghost.IsHitTestVisible=false;host.Children.Add(ghost);host.Children.Add(input);
        Action update=()=>ghost.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        input.TextChanged+=(s,e)=>update();update();
        return host;
    }
    void CalendarOpen(){
        var c=new System.Windows.Controls.Calendar();
        WatchInput(c);
        DateTime d;
        if(DateTime.TryParse(date.Text,English,DateTimeStyles.None,out d))c.SelectedDate=c.DisplayDate=d;
        calendar=new Popup{PlacementTarget=date,Placement=PlacementMode.Bottom,StaysOpen=false,Child=c};
        c.SelectedDatesChanged+=(s,e)=>{
            if(c.SelectedDate.HasValue){
                calendar.IsOpen=false;date.Text=c.SelectedDate.Value.ToString("MMM d, yyyy",English);
                Mouse.Capture(null);
            }
        };
        calendar.IsOpen=true;
    }
    WeekDays SelectedDays(){
        DateTime startDate;
        if(!DateTime.TryParse(date.Text,English,DateTimeStyles.None,out startDate))startDate=current.Start;
        return current.DaysFor(startDate);
    }
    void ShowRepeat(){
        var rule=current.Repeat;
        heading.Text=(existing?"Edit ":"New ")+(rule==RepeatRule.Once?"event":"series");
        repeat.Content=rules[(int)rule]+"  ▾";
        bool show=rule==RepeatRule.Weekly || rule==RepeatRule.Daily || rule==RepeatRule.Weekdays;
        daysRow.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show)return;
        var selected=SelectedDays();
        for(int i=0;i<week.Length;i++){
            bool on=(selected&ClockEvent.DayBit(week[i]))!=0;
            var b=dayButtons[i];
            b.IsChecked=on;
            b.Background=on?Wash("#647B97","#354861"):Wash("#DAFFFFFF","#83EDF4FE");
            b.Foreground=on?Brushes.White:Ink("#445B75");
        }
    }
    void ToggleDay(DayOfWeek day){
        WeekDays selected=SelectedDays()^ClockEvent.DayBit(day);
        current.Repeat=selected==WeekDays.All?RepeatRule.Daily:
            selected==WeekDays.Workweek?RepeatRule.Weekdays:RepeatRule.Weekly;
        current.WeeklyDays=current.Repeat==RepeatRule.Weekly?(WeekDays?)selected:null;
        ShowRepeat();UpdateDraft();
    }
    void SetRepeat(RepeatRule rule){
        if(current.Repeat==rule)return;
        current.Repeat=rule;
        current.WeeklyDays=null;
        ShowRepeat();UpdateDraft();Place();
    }
    void RepeatMenu(){
        var menu=repeatChoices=new ContextMenu{PlacementTarget=repeat,Placement=PlacementMode.Bottom};
        WatchInput(menu);
        for(int j=0;j<rules.Length;j++){
            var rule=(RepeatRule)j;
            var option=new MenuItem{Header=rule==RepeatRule.Weekly?"Weekly  ·  Choose days":rules[j],IsChecked=rule==current.Repeat};
            option.Click+=(s,e)=>SetRepeat(rule);
            menu.Items.Add(option);
        }
        menu.IsOpen=true;
    }
    void ShowLead(){
        leadLabel.Text=current.Lead>0?current.Lead+" min":current.Lead==ClockEvent.Silent?"Off":"At start";
        minutes.Text=current.Lead==ClockEvent.Silent?"":Math.Max(0,current.Lead).ToString();
    }
    void ToggleLead(){
        if(reminder.Visibility==Visibility.Visible){ApplyLead();return;}
        reminder.Visibility=Visibility.Visible;
        Place();minutes.Focus();minutes.SelectAll();
    }
    void SetLead(int n){
        current.Lead=n;ShowLead();reminder.Visibility=Visibility.Collapsed;
        UpdateDraft();Place();name.Focus();
    }
    bool ApplyMinutes(){
        if(current.Lead==ClockEvent.Silent && string.IsNullOrWhiteSpace(minutes.Text))return true;
        int n;
        if(!int.TryParse(minutes.Text,out n)||n<0||n>10080){
            Fail("Use 0 to 10080 minutes. Zero turns advance alerts off.");return false;
        }
        current.Lead=n==0?ClockEvent.AtStart:n;return true;
    }
    void ApplyLead(){if(ApplyMinutes())SetLead(current.Lead);}
    void Fail(string content){
        message.Foreground=Ink("#A33748");message.Text=content;
        if(IsVisible)Position(anchor,tool,rim,icon);
    }
    // A single "H" is treated as a standard format and throws even in
    // TryParseExact. "%H" explicitly requests the custom hour specifier.
    static readonly string[] timeFormats={"h:mm tt","h:mmtt","h tt","htt","H:mm","HH:mm","%H","HH"};
    static bool ParseTime(string input,out TimeSpan result){
        result=TimeSpan.Zero;
        if(string.IsNullOrWhiteSpace(input))return false;
        string text=input.Trim();
        // Separate compact entries before parsing so 930 reads as 9:30.
        if((text.Length==3 || text.Length==4) && text.All(c=>c>='0' && c<='9'))
            text=text.Insert(text.Length-2,":");
        DateTime value;
        if(!DateTime.TryParseExact(text,timeFormats,English,DateTimeStyles.AllowWhiteSpaces,out value))return false;
        result=value.TimeOfDay;
        return true;
    }
    bool ReadDraft(out ClockEvent item){
        item=current.Copy();
        if(item.Repeat==RepeatRule.Weekly && item.WeeklyDays==WeekDays.None)return false;
        DateTime d;TimeSpan a,b;
        if(!DateTime.TryParse(date.Text,English,DateTimeStyles.None,out d)||d.Year>9997||d.Year<1900
            ||!ParseTime(start.Text,out a))return false;
        item.Start=d.Date+a;item.Duration=0;
        if(!string.IsNullOrWhiteSpace(end.Text)){
            if(!ParseTime(end.Text,out b))return false;
            item.Duration=((int)(b-a).TotalMinutes+1440)%1440;
        }
        item.Title=name.Text.Trim();item.Notes=notes.Text.Trim();
        return true;
    }
    void InvalidDraft(){
        preview(null);
        Fail(current.Repeat==RepeatRule.Weekly && current.WeeklyDays==WeekDays.None
            ?"Select at least one day.":"Choose a date and time, such as 9:30 AM.");
    }
    void UpdateDraft(){
        if(busy || current==null)return;
        ClockEvent item;
        if(!ReadDraft(out item)){InvalidDraft();return;}
        DateTime now=Schedule.Minute(DateTime.Now);
        var next=item.Next(now);
        string day=next.Date==now.Date?"Today":next.Date==now.Date.AddDays(1)?"Tomorrow":next.ToString("ddd, MMM d",English);
        message.Foreground=Ink("#465C76");
        message.Text=day+"  ·  "+FormatTime(next)+(item.Duration==0?"":" – "+FormatTime(next.AddMinutes(item.Duration))+
            (next.AddMinutes(item.Duration).Date>next.Date?" (+1 day)":""));
        item.Start=next;preview(item);
    }
    internal void SaveEvent(){
        if(current==null)return;
        ClockEvent item;
        if(reminder.Visibility==Visibility.Visible && !ApplyMinutes())return;
        if(!ReadDraft(out item)){InvalidDraft();return;}
        if(item.Title.Length==0){Fail("Give this event a name.");name.Focus();return;}
        var now=Schedule.Minute(DateTime.Now);
        if(item.Repeat==RepeatRule.Once && item.Start<now && (!existing || item.Start.AddMinutes(item.Duration)<=now)){
            Fail("Choose a time that hasn't passed.");return;
        }
        if(TimeZoneInfo.Local.IsInvalidTime(item.Start)){Fail("This time falls in a daylight saving gap.");return;}
        try{book.Commit(item,false);Close();}catch(Exception e){Fail(e.GetBaseException().Message);}
    }
    internal void DeleteEvent(){
        if(!confirming){confirming=true;del.Content="Confirm";Fail(current.Repeat==RepeatRule.Once?"Delete this event?":"Delete this entire series?");return;}
        try{book.Commit(current,true);Close();}catch(Exception e){Fail(e.GetBaseException().Message);}
    }
    public void ListEvents(bool recurring,List<ClockEvent> choices=null){
        needFocus=false;current=null;name=null;body.Children.Clear();preview(null);
        var now=Schedule.Minute(DateTime.Now);
        var items=choices??book.Upcoming(now,recurring).ToList();
        string heading=choices!=null?"Choose event":recurring?"Recurring":"Upcoming";
        var add=ActionButton("+ New",()=>Edit(new ClockEvent{Start=now.AddHours(1),Repeat=recurring?RepeatRule.Weekly:RepeatRule.Once}));
        body.Children.Add(Row(Text(heading,17,true),add,CloseButton(Close)));
        var rows=new StackPanel();
        if(items.Count==0){
            var t=Text(recurring?"No recurring events yet":"No upcoming events",14,false,"#536782");
            t.Margin=new Thickness(4,22,0,18);rows.Children.Add(t);
        }
        foreach(var item in items){
            var detail=new StackPanel();
            detail.Children.Add(Text(item.Title,15,true));
            string when=item.Next(now).ToString("MMM d, h:mm tt",English);
            if(item.Repeat==RepeatRule.Weekly){
                var days=item.DaysFor(item.Start);
                var names=week.Where(d=>(days&ClockEvent.DayBit(d))!=0).Select(English.DateTimeFormat.GetAbbreviatedDayName);
                detail.Children.Add(Text(string.Join(", ",names),12,true,"#455E79"));
            }else if(item.Repeat!=RepeatRule.Once)when=rules[(int)item.Repeat]+"  ·  "+when;
            detail.Children.Add(Text(when,12,false,"#556A81"));
            var dot=new System.Windows.Shapes.Ellipse{Width=12,Height=12,Fill=HighlightInk(item.Highlight),
                Margin=new Thickness(2,0,10,0),VerticalAlignment=VerticalAlignment.Center};
            var line=new DockPanel();line.Children.Add(dot);line.Children.Add(detail);
            var b=ActionButton(line,()=>Edit(item),item.Notes);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Margin=new Thickness(0,7,0,0);rows.Children.Add(b);
        }
        body.Children.Add(new ScrollViewer{Content=rows,MaxHeight=280,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,5,0,0)});
        Place();
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e){
        if(e.Key==Key.Enter && current!=null && !(Keyboard.FocusedElement is Button)){
            e.Handled=true;
            if(minutes.IsKeyboardFocused)ApplyLead();else SaveEvent();
        }else base.OnPreviewKeyDown(e);
    }
}

sealed class ReminderPanel : GlassPanel {
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly StackPanel rows=new StackPanel();
    DateTime until;
    static SoundPlayer chime;
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    public ReminderPanel(RectI anchor):base(anchor,false){
        Title="Fold Clock reminder";
        body.Children.Add(Row(Text("Fold Clock",14,true,"#566A84"),CloseButton(Close)));
        body.Children.Add(new ScrollViewer{Content=rows,MaxHeight=340,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        timer.Interval=TimeSpan.FromSeconds(1);
        timer.Tick+=(s,e)=>{if(DateTime.Now>=until)Close();else KeepAbove();};
        Closed+=(s,e)=>timer.Stop();
    }
    void KeepAbove(){
        SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,0x13);
    }
    public void Push(List<Notice> notices,bool sound=true){
        foreach(var n in notices){
            var entry=new StackPanel();
            int minutes=(int)(n.At-Schedule.Minute(DateTime.Now)).TotalMinutes;
            var info=n.Advance?"In "+Math.Max(1,minutes)+" min":
                minutes<0?"Started "+(-minutes)+" min ago":"Starting now";
            entry.Children.Add(Text(info+"  ·  "+n.At.ToString("ddd, h:mm tt",English),13,true,"#A84958"));
            var label=Text(n.Item.Title,19,true);label.TextWrapping=TextWrapping.Wrap;
            entry.Children.Add(label);
            if(!String.IsNullOrWhiteSpace(n.Item.Notes)){
                var notes=Text(n.Item.Notes,14);notes.TextWrapping=TextWrapping.Wrap;
                entry.Children.Add(notes);
            }
            rows.Children.Insert(0,Frost(entry,8));
        }
        until=DateTime.Now.AddSeconds(45);
        var screen=Forms.Screen.FromHandle(GetForegroundWindow()).WorkingArea;
        Left=(screen.Left+screen.Width*.5)/scale-Width/2;Top=screen.Top/scale+8;
        if(!IsVisible)Show();
        SetWindowPos(hwnd,new IntPtr(-1),screen.Left+(screen.Width-(int)(Width*scale))/2,
            screen.Top+8,0,0,0x11);
        timer.Start();
        if(sound)Ding();
    }
    internal static MemoryStream Tone(){
        const int hz=44100,n=hz*7/5;
        var stream=new MemoryStream();
        var w=new BinaryWriter(stream);
        w.Write(0x46464952);w.Write(36+2*n);w.Write(0x45564157);w.Write(0x20746d66);
        w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(hz);w.Write(2*hz);
        w.Write((short)2);w.Write((short)16);w.Write(0x61746164);w.Write(2*n);
        for(int i=0;i<n;i++){
            double t=i/(double)hz,a=t*2*Math.PI*880;
            double env=Math.Min(1,t/.008)*Math.Exp(-3.8*t)*Math.Min(1,(n-i)/800.0);
            w.Write((short)(env*14500*(Math.Sin(a)+.43*Math.Sin(1.5*a)+.12*Math.Sin(2.01*a))));
        }
        w.Flush();stream.Position=0;return stream;
    }
    static void Ding(){
        try{
            if(chime==null){chime=new SoundPlayer(Tone());chime.Load();}
            chime.Play();
        }catch(Exception){SystemSounds.Asterisk.Play();}
    }
}
