using System;
using System.Collections.Generic;
using System.Linq;

using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.UI;

using WinRT.Interop;

namespace USBNetworkView;

sealed partial class App : Application
{
    Window? window;
    public App(){InitializeComponent();}
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window=new MapWindow();
        window.Activate();
    }
}

sealed partial class MapWindow : Window
{
    readonly Grid page=new(){Padding=new Thickness(24,16,24,20),RowSpacing=16};
    readonly StackPanel tree=new();
    readonly TextBlock summary=Text("Scanning USB devices…",14);
    readonly TextBlock live=Text("Live",13);
    readonly Border dot=new(){Width=8,Height=8,CornerRadius=new(4)};
    readonly HashSet<string> closed=new(),details=new();
    readonly Changes watcher;
    List<Device> roots=[];
    string? snapshot;
    bool scanning,pending,disposed;
    bool Dark=>page.ActualTheme==ElementTheme.Dark;
    SolidColorBrush Paint(uint light,uint dark)
    {
        uint rgb=Dark?dark:light;
        return new(Color.FromArgb(255,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
    }
    static TextBlock Text(string value,double size,bool bold=false)
    {
        var t=new TextBlock{Text=value,FontSize=size,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        if(bold)t.FontWeight=Microsoft.UI.Text.FontWeights.SemiBold;
        return t;
    }
    static FontIcon Icon(string glyph,int size=16)=>new(){Glyph=glyph,FontSize=size};
    static void Add(Grid grid,FrameworkElement element,int column=0,int row=0)
    {
        Grid.SetColumn(element,column);Grid.SetRow(element,row);grid.Children.Add(element);
    }
    static Grid Line(params double[] widths)
    {
        var grid=new Grid{ColumnSpacing=10};
        foreach(double w in widths) grid.ColumnDefinitions.Add(new(){Width=w<0?GridLength.Auto:w==0?new GridLength(1,GridUnitType.Star):new GridLength(w)});
        return grid;
    }
    public MapWindow()
    {
        Title="USBNetworkView";
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory,"usb.ico"));
        SystemBackdrop=new MicaBackdrop();
        Content=page;
        var hwnd=WindowNative.GetWindowHandle(this);
        var scale=GetDpiForWindow(hwnd)/96.0;
        var area=Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(AppWindow.Id,Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
        int width=Math.Min((int)(1280*scale),area.Width),height=Math.Min((int)(860*scale),area.Height);
        AppWindow.MoveAndResize(new(area.X+(area.Width-width)/2,area.Y+(area.Height-height)/2,width,height));
        page.RowDefinitions.Add(new(){Height=GridLength.Auto});
        page.RowDefinitions.Add(new(){Height=GridLength.Auto});
        page.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        var header=Line(0,-1,-1,-1);
        SetupUpdates(header);
        var title=new StackPanel{Spacing=3};
        title.Children.Add(Text("USB connections",27,true));
        summary.Opacity=.72;
        title.Children.Add(summary);
        Add(header,title);
        var status=new StackPanel{Orientation=Orientation.Horizontal,Spacing=7,Margin=new Thickness(0,0,6,0)};
        status.Children.Add(dot);status.Children.Add(live);
        Add(header,status,1);
        var refresh=new Button{Content=Icon("\uE72C"),Width=36,Height=34,Padding=new Thickness(0)};
        ToolTipService.SetToolTip(refresh,"Refresh devices");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(refresh,"Refresh devices");
        refresh.Click+=(_,_)=>Scan();
        Add(header,refresh,2);
        Add(page,header);
        SetupViews();
        scroll.Content=tree;

        Add(page,scroll,0,2);
        watcher=new(hwnd,Scan);
        Closed+=(_,_)=>{disposed=true;watcher.Dispose();StopTraffic();};
        page.ActualThemeChanged+=(_,_)=>Draw();
        Scan();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);
    static IEnumerable<Device> Walk(IEnumerable<Device> devices)
    {
        foreach(var d in devices){
            yield return d;
            foreach(var child in Walk(d.Children))yield return child;
        }
    }
    async void Scan()
    {
        if(disposed)return;
        if(scanning){pending=true;return;}
        scanning=true;
        try
        {
            var result=await Task.Run(Usb.Read);
            if(disposed)return;
            var all=Walk(result).ToArray();
            var key=string.Join("\n",all.Select(x=>x.ToString()));
            var lastScan="Last checked "+DateTime.Now.ToString("HH:mm:ss");
            ToolTipService.SetToolTip(live,lastScan);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(live,lastScan);
            live.Text="Live";dot.Background=Paint(0x00875D,0x59DBA6);
            int hubs=all.Count(x=>x.Hub),devices=all.Length-hubs;
            summary.Text=$"{devices} device{(devices==1?"":"s")}  ·  {hubs} hub{(hubs==1?"":"s")} including root hubs";
            var previous=roots;
            roots=result;
            int limits=all.Count(Limited);
            if(limits>0)summary.Text+=$"  ·  {limits} potential bottleneck{(limits==1?"":"s")}";
            if(snapshot!=key)
            {
                var added=all.Select(x=>x.Id).Except(Walk(previous).Select(x=>x.Id)).ToHashSet();
                foreach(var d in all.Where(x=>added.Contains(x.Id)))
                    for(var p=all.FirstOrDefault(x=>x.Id==d.Parent);p!=null;p=all.FirstOrDefault(x=>x.Id==p.Parent))closed.Remove(p.Id);
                details.RemoveWhere(id=>all.All(x=>x.Id!=id));
                roots=result;
                Draw();
                snapshot=key;
            }
        }
        catch(Exception ex)
        {
            live.Text="Retry";dot.Background=Paint(0xBE6100,0xFFB05B);
            summary.Text="Couldn’t refresh. "+ex.Message;
        }
        finally{scanning=false;if(pending){pending=false;Scan();}}
    }
    readonly Button treeMode=new(),listMode=new();
    bool graphical=true,fit=true;
    static string Rate(int speed)=>speed is 5000 or 10000 ? $"{speed/1000}+ Gbps" : speed>0?"≥ "+Speeds.Format(speed):"Unknown";
    string SpeedLabel(Device? d)
    {
        if(d==null)return Rate(roots.Where(r=>r.Root).Select(r=>r.Speed).DefaultIfEmpty().Max());
        if(d.Root)return Rate(d.Speed);
        if(d.Speed==0)return "Speed unknown";
        return Speeds.Format(d.Speed)+(d.Hub?" shared":"");
    }
    bool Limited(Device? d)
    {
        if(d==null||d.Root||d.Speed==0||d.Problem!="")return false;
        if(d.Capable>d.Speed)return true;
        return d.Hub&&Walk(roots).Any(p=>p.Id.Equals(d.Parent,StringComparison.OrdinalIgnoreCase)&&p.Speed>d.Speed);
    }
    string Explain(Device d)
    {
        if(d.Speed==0)return "Windows did not report a link speed.";
        if(d.Root)return "Fastest confirmed port capability: "+Rate(d.Speed)+". Individual ports may differ.";
        string note=d.Hub?"Devices on this branch share the "+Speeds.Format(d.Speed)+" link to the parent hub.":"Negotiated link: "+Speeds.Format(d.Speed)+".";
        if(d.Capable>d.Speed)note+="\nThis device supports at least "+Speeds.Format(d.Capable)+". Try a faster port or cable.";
        else if(Limited(d))note+="\nThe parent hub supports a faster link. This may be normal for this hub.";
        return note;
    }
    SolidColorBrush Amber=>Paint(0x914200,0xFFBF6B);
    TextBlock SpeedText(Device? d)
    {
        var t=Text(SpeedLabel(d),13,true);
        t.Foreground=Limited(d)?Amber:Paint(0x006B67,0x77DDD2);
        return t;
    }
    void SpeedGuide(Grid tools)
    {
        var guide=new Button{Content="Speed guide",HorizontalAlignment=HorizontalAlignment.Right};
        var notes=new StackPanel{Width=306,Spacing=10};
        var popup=new Flyout{Content=notes};
        guide.Flyout=popup;
        popup.Opening+=(_,_)=>{
            notes.Children.Clear();
            void Note(string value,bool heading=false)
            {
                var line=Text(value,heading?16:14,heading);
                line.TextWrapping=TextWrapping.Wrap;
                notes.Children.Add(line);
            }
            Note("Live traffic",true);
            Note("Start traffic measures completed USB data each second, with a short delay. Hub totals include all devices below them. A ≥ sign indicates a partial total.");
            Note("Red means at least 75% of the nominal link rate in combined traffic. Protocol overhead, reserved bandwidth and simultaneous transfers in both directions affect actual capacity. High usage alone cannot prove a bottleneck.");
            Note("Potential bottlenecks",true);
            var limits=Walk(roots).Where(Limited).ToArray();
            if(limits.Length==0)Note("No speed drops detected on the links Windows reported.");
            foreach(var d in limits)Note(d.Label+" · "+d.Name+"\n"+Explain(d));
            Note("Reading the speeds",true);
            Note("Amber marks a slower hub branch or a device connected below its reported capability. It doesn’t measure congestion.");
            Note("PC and root hub speeds show the fastest confirmed port capability. A + means the actual limit may be higher.");
            Note("Other speeds show the current link rate. Devices under a hub share its upstream link. File transfers will be slower.");
        };
        Add(tools,guide,3);
    }

    void SetupViews()
    {
        var tools=Line(-1,-1,-1,0,-1);
        SetupTraffic(tools);
        tools.ColumnSpacing=5;
        void Mode(Button button,string label,string glyph,bool value,int col)
        {
            var content=new StackPanel{Orientation=Orientation.Horizontal,Spacing=7};
            content.Children.Add(Icon(glyph,14));
            content.Children.Add(Text(label,14,true));
            button.Content=content;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,label);
            button.Click+=(_,_)=>{graphical=value;Draw();};
            Add(tools,button,col);
        }
        Mode(treeMode,"Tree","\uE8CE",true,0);
        Mode(listMode,"List","\uEA37",false,1);
        SetupNavigation();
        SpeedGuide(tools);
        Add(tools,zoom,4);
        Add(page,tools,0,1);


        Add(page,map,0,2);
    }
    void DrawMap()
    {
        const int pitch=170,cardWidth=156;
        int cardHeight=traffic==null?148:180,level=cardHeight+43;
        var board=new Canvas();
        diagram.Child=board;
        int next=0;
        var wire=Paint(0x74A29F,0x68AAA8);
        void Place(FrameworkElement e,double x,double y)
        {
            Canvas.SetLeft(e,x);Canvas.SetTop(e,y);board.Children.Add(e);
        }
        void Connect(double x,double y,double w,double h,bool slow=false)
        {
            Place(new Border{Width=w,Height=h,Background=slow?Amber:wire,CornerRadius=new(1)},x-1,y-1);
        }
        double Branch(Device? d,int depth)
        {
            var children=d?.Children??roots;
            bool group=children.Count>0;
            bool open=d==null||!closed.Contains(d.Id);
            int y=depth*level+4;
            double x;
            if(open&&group)
            {
                var centers=children.Select(child=>Branch(child,depth+1)).ToArray();
                x=(centers[0]+centers[^1])/2;
                int fork=y+cardHeight+20;
                Connect(x,y+cardHeight,2,22);
                Connect(centers[0],fork,centers[^1]-centers[0]+2,2);
                for(int i=0;i<centers.Length;i++)Connect(centers[i],fork,2,y+level-fork+1,Limited(children[i]));
                if(centers.Length>1)Place(new Border{Width=8,Height=8,CornerRadius=new(4),Background=wire},x-4,fork-4);
            }
            else x=(next++)*pitch+pitch/2;
            bool hub=d==null||d.Hub;
            var tile=new StackPanel{Spacing=3,VerticalAlignment=VerticalAlignment.Center};
            var top=Line(-1,0,-1);
            top.ColumnSpacing=6;
            var icon=Icon(d==null?"\uE7F4":Glyph(d),18);
            icon.Foreground=hub?Paint(0x006F6A,0x76E4D7):Paint(0x275EA8,0xA4CDFF);
            Add(top,icon);
            var label=Text(d?.Label??"This PC",12,true);
            label.Opacity=.8;
            Add(top,label,1);
            if(group&&d!=null)Add(top,Icon(open?"\uE70D":"\uE76C",11),2);
            tile.Children.Add(top);
            var name=Text(d?.Name??Environment.MachineName,14,true);
            name.TextWrapping=TextWrapping.Wrap;
            name.MaxLines=3;
            tile.Children.Add(name);
            if(d?.Problem.Length>0)
            {
                var warning=Text(d.Problem,12,true);
                warning.Foreground=Paint(0xA54700,0xFFB875);
                tile.Children.Add(warning);
            }
            else if(hub)
            {
                int n=children.Count;
                string kind=d==null?"root hub":"connection";
                var count=Text($"{n} {kind}{(n==1?"":"s")}",12);
                count.Opacity=.75;tile.Children.Add(count);
            }
            tile.Children.Add(SpeedText(d));
            if(traffic!=null)tile.Children.Add(Meter(d));
            var node=new Button{Width=cardWidth,Height=cardHeight,Content=tile,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Padding=new Thickness(11,4,11,4),CornerRadius=new(12),Background=hub?Paint(0xDCF4EF,0x163A38):Paint(0xFFFFFF,0x303237),
                BorderBrush=hub?Paint(0x86C6BB,0x367571):Paint(0xD3DAE1,0x4D5159)};
            if(d!=null)
            {
                if(Limited(d)){
                    node.Background=Paint(0xFFF2D9,0x46301B);
                    node.BorderBrush=Paint(0xD68A21,0xECAC4F);
                    node.BorderThickness=new Thickness(2);
                }
                ToolTipService.SetToolTip(node,d.Name+"\n"+Explain(d)+(group?(open?"\nCollapse branch":"\nExpand branch"):"\nDevice details"));
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(node,d.Label+" "+d.Name+" "+SpeedLabel(d)+" "+d.Problem+(group?(open?" expanded":" collapsed"):""));
                if(group)node.Click+=(_,_)=>{if(!closed.Add(d.Id))closed.Remove(d.Id);Draw();};
                else
                {
                    var info=Text(d.Name+"\n"+Explain(d)+"\n"+d.Hardware+"\n"+d.Id,14);
                    info.IsTextSelectionEnabled=true;info.MaxWidth=340;info.TextWrapping=TextWrapping.Wrap;
                    node.Flyout=new Flyout{Content=info};
                }
            }
            else {node.IsHitTestVisible=false;node.IsTabStop=false;}
            Place(node,x-cardWidth/2,y);
            board.Height=Math.Max(double.IsNaN(board.Height)?0:board.Height,y+cardHeight+6);
            return x;
        }
        Branch(null,0);
        board.Width=next*pitch;
        ResizeMap();
    }

    readonly ScrollViewer scroll=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    void Draw()
    {
        meters.Clear();
        tree.Children.Clear();
        var accent=(Style)Application.Current.Resources["AccentButtonStyle"];
        treeMode.Style=graphical?accent:null;
        listMode.Style=graphical?null:accent;
        map.Visibility=graphical?Visibility.Visible:Visibility.Collapsed;
        scroll.Visibility=graphical?Visibility.Collapsed:Visibility.Visible;
        zoom.Visibility=graphical?Visibility.Visible:Visibility.Collapsed;
        if(graphical){DrawMap();return;}
        diagram.Child=null;
        if(roots.Count==0)tree.Children.Add(Text("No USB connections found.",16));
        foreach(var d in roots)Row(d,[]);
    }
    static string Glyph(Device d)
    {
        var s=d.Name.ToLowerInvariant();
        if(d.Root)return "\uE7F4";
        if(d.Hub)return "\uE8CE";
        if(s.Contains("bluetooth"))return "\uE702";
        if(s.Contains("yeti")||s.Contains("microphone"))return "\uE720";
        if(s.Contains("keyboard"))return "\uE765";
        if(s.Contains("mouse"))return "\uE962";
        if(s.Contains("camera"))return "\uE722";
        if(s.Contains("receiver"))return "\uE701";
        if(s.Contains("storage")||s.Contains("disk"))return "\uEDA2";
        return "\uE88E";
    }
    void Row(Device d,List<bool> branches)
    {
        var grid=new Grid();
        tree.Children.Add(grid);
        var ink=Paint(0x006E70,0x69DED4);
        var wire=Paint(0xA3B6BD,0x5F747A);
        for(int i=0;i<branches.Count;i++)
        {
            bool elbow=i==branches.Count-1;
            if(!elbow&&!branches[i])continue;
            var line=new Grid{Margin=new Thickness(27+i*32,0,0,0),HorizontalAlignment=HorizontalAlignment.Left,Width=20};
            line.RowDefinitions.Add(new());line.RowDefinitions.Add(new());
            var stem=new Border{BorderBrush=wire,BorderThickness=new Thickness(1.5,0,0,elbow?1.5:0),CornerRadius=new CornerRadius(0,0,0,elbow&&!branches[i]?8:0)};
            if(branches[i]&&!elbow)Grid.SetRowSpan(stem,2);
            Add(line,stem);
            if(elbow&&branches[i])Add(line,new Border{BorderBrush=wire,BorderThickness=new Thickness(1.5,0,0,0)},0,1);
            Add(grid,line);
        }
        var row=Line(34,0,-1,-1,16);
        if(traffic==null)Add(row,SpeedText(d),2);
        else{
            var rates=new StackPanel{Width=156,Spacing=2};
            rates.Children.Add(SpeedText(d));
            rates.Children.Add(Meter(d));
            Add(row,rates,2);
        }
        var tile=new Border{Background=d.Hub?Paint(0xC1EBE5,0x184E50):Paint(0xE7EFFB,0x263C56),CornerRadius=new(9),Width=34,Height=34};
        var icon=Icon(Glyph(d),18);
        icon.Foreground=d.Hub?ink:Paint(0x245DA2,0xA4CDFF);
        tile.Child=icon;Add(row,tile);
        var labels=new StackPanel{Spacing=1,VerticalAlignment=VerticalAlignment.Center};
        var name=Text(d.Name,14,true);
        labels.Children.Add(name);
        if(d.Hub||d.Problem!="")
        {
            int count=d.Children.Count;
            var info=Text(d.Problem!=""?d.Problem:$"{count} direct connection{(count==1?"":"s")}",12);
            info.Foreground=d.Problem!=""?Paint(0xA54700,0xFFB875):ink;
            labels.Children.Add(info);
        }
        Add(row,labels,1);
        var port=Text(d.Label,13,true);
        port.Opacity=.75;Add(row,port,3);
        bool group=d.Children.Count>0;
        bool expanded=group?!closed.Contains(d.Id):details.Contains(d.Id);
        var arrow=Icon(expanded?"\uE70D":"\uE76C",11);
        arrow.Opacity=.6;Add(row,arrow,4);
        var card=new StackPanel{Spacing=8};
        card.Children.Add(row);
        if(!group&&expanded)
        {
            name.TextWrapping=TextWrapping.Wrap;
            var info=Text((d.Hardware.Length>0?d.Hardware+"\n":"")+d.Id,12);
            info.TextWrapping=TextWrapping.Wrap;
            info.Opacity=.75;
            card.Children.Add(info);
        }
        var button=new Button{Content=card,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            Margin=new Thickness(branches.Count*32,4,14,4),Padding=new Thickness(11,9,12,9),CornerRadius=new(10)};
        if(d.Hub){button.Background=Paint(0xE0F5F1,0x183535);button.BorderBrush=Paint(0xAFDAD6,0x315654);}
        if(Limited(d)){
            button.Background=Paint(0xFFF2D9,0x46301B);
            button.BorderBrush=Paint(0xD68A21,0xECAC4F);
        }
        ToolTipService.SetToolTip(button,d.Name+"\n"+Explain(d)+"\n"+(group?(expanded?"Collapse":"Expand"):"Device details")+"   "+d.Hardware);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,d.Label+" "+d.Name+" "+SpeedLabel(d)+" "+d.Problem+(expanded?" expanded":" collapsed"));
        button.Click+=(_,_)=>{
            var set=group?closed:details;
            if(!set.Add(d.Id))set.Remove(d.Id);
            Draw();
        };
        Add(grid,button);
        if(group&&expanded)
            for(int i=0;i<d.Children.Count;i++)Row(d.Children[i],[..branches,i<d.Children.Count-1]);
    }
}
