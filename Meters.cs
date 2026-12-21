using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace USBNetworkView;

sealed partial class MapWindow
{
    readonly Button monitor=new(){Content="Start traffic"};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly Dictionary<string,(TextBlock Text,ProgressBar Bar)> meters=new(StringComparer.OrdinalIgnoreCase);
    Traffic? traffic;
    DateTime started;
    bool testing;
    void SetupTraffic(Grid tools)
    {
        monitor.Click+=(_,_)=>{
            if(traffic==null)StartTraffic();
            else {StopTraffic();Draw();}
        };
        ToolTipService.SetToolTip(monitor,"Count USB transfer bytes in memory. Windows may require administrator access.");
        Add(tools,monitor,2);
        timer.Tick+=(_,_)=>UpdateTraffic();
        var args=Environment.GetCommandLineArgs();
        testing=args.Contains("--verify");
        if(args.Contains("--monitor"))page.Loaded+=(_,_)=>{if(traffic==null)StartTraffic();};
    }
    void StopTraffic()
    {
        timer.Stop();
        traffic?.Dispose();
        traffic=null;
        monitor.Content="Start traffic";
        Title="USBNetworkView";
        testing=false;
    }
    async void StartTraffic()
    {
        var reader=new Traffic();
        int error=reader.Start();
        if(error!=0)
        {
            reader.Dispose();
            var prompt=new ContentDialog{XamlRoot=page.XamlRoot,Title="USB traffic monitoring",
                CloseButtonText="Close",Content="Windows could not start USB tracing. Error "+error+"."};
            if(error==5)
            {
                prompt.PrimaryButtonText="Restart as administrator";
                prompt.Content="Windows needs administrator access for live USB counters. USBNetworkView counts transfer sizes in memory until you stop monitoring or close the app. It does not save USB contents.";
            }
            if(await prompt.ShowAsync()==ContentDialogResult.Primary)
            {
                try{
                    var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!,"--monitor")
                        {Verb="runas",UseShellExecute=true});
                    if(child!=null)Close();
                }catch(System.ComponentModel.Win32Exception){monitor.Content="Retry traffic";}
            }
            return;
        }
        traffic=reader;
        started=DateTime.UtcNow;
        monitor.Content="Stop traffic";
        Draw();
        timer.Start();
    }
    StackPanel Meter(Device? d)
    {
        var panel=new StackPanel{Spacing=3,VerticalAlignment=VerticalAlignment.Center};
        var text=Text("Measuring…",12,true);
        var bar=new ProgressBar{Minimum=0,Maximum=100,Height=4,Visibility=d==null||d.Root||d.Speed==0?Visibility.Collapsed:Visibility.Visible};
        panel.Children.Add(text);panel.Children.Add(bar);
        meters[d?.Id??""]=(text,bar);
        ToolTipService.SetToolTip(panel,"Completed USB data per second, both directions combined. Bars compare payload to nominal link speed. Hubs include their descendants.");
        return panel;
    }
    static string RateText(long bytes)
    {
        double bits=8.0*bytes;
        if(bits>=1e9)return $"{bits/1e9:0.##} Gbps";
        if(bits>=1e6)return $"{bits/1e6:0.#} Mbps";
        if(bits>=1000)return $"{bits/1000:0.#} kbps";
        return $"{bits:0} bps";
    }
    void UpdateTraffic()
    {
        if(traffic==null||(DateTime.UtcNow-started).TotalSeconds<3)return;
        var counts=traffic.Sample();
        int mapped=0,active=0;
        long total=0;
        bool complete=counts!=null&&roots.Count>0;
        void Display(Device? d,long bytes,bool valid)
        {
            if(!meters.TryGetValue(d?.Id??"",out var meter))return;
            bool gauge=d!=null&&!d.Root&&d.Speed>0;
            double ratio=gauge?bytes*800.0/(d!.Speed==1?1500000:d.Speed*1e6):0;
            string percent=ratio>0&&ratio<1?"<1%":$"{ratio:0}%";
            meter.Text.Text=!valid&&bytes==0?"Unavailable":(valid?"":"≥ ")+RateText(bytes)+(gauge&&valid?" · "+percent:"");
            meter.Bar.Value=valid?Math.Min(100,ratio):0;
            var brush=Paint(0x007D75,0x65DBCE);
            if(valid&&ratio>=75)brush=Paint(0xB73114,0xFF9179);
            meter.Bar.Foreground=brush;
            meter.Text.Foreground=brush;
        }
        (long,bool) Visit(Device d,string root,string path)
        {
            long sum=0;
            bool ok=counts!=null;
            if(!d.Root)
            {
                path+="/"+d.Port;
                long own=-1;
                if(counts!=null&&!counts.TryGetValue(root+path,out own)&&
                   !(roots.Count==1&&counts.TryGetValue("*"+path,out own)))own=-1;
                if(own>=0){sum=own;mapped++;if(own>0)active++;}
                else ok=false;
            }
            else if(d.Children.Count==0)ok=false;
            foreach(var child in d.Children)
            {
                var (bytes,known)=Visit(child,root,path);
                sum+=bytes;
                ok&=known;
            }
            Display(d,sum,ok);
            return (sum,ok);
        }
        foreach(var root in roots)
        {
            var (bytes,known)=Visit(root,root.Id,"");
            total+=bytes;
            complete&=known;
        }
        Display(null,total,complete);
        if(testing)Title=$"USBNetworkView · {mapped} mapped · {active} active · {RateText(total)} · {counts?.Count} counters";
    }
}
