using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace USBNetworkView;

sealed partial class MapWindow
{
    readonly Canvas map=new(){Background=new SolidColorBrush(Microsoft.UI.Colors.Transparent)};
    readonly RectangleGeometry bounds=new();
    readonly CompositeTransform camera=new();
    readonly Viewbox diagram=new(){Stretch=Stretch.None};
    readonly StackPanel zoom=new(){Orientation=Orientation.Horizontal,Spacing=4};
    readonly Button percent=new(){Width=68,Padding=new Thickness(4)};
    readonly Dictionary<uint,Point> fingers=new();
    double scaleFactor=1,x,y;
    Point Center=>new(map.ActualWidth/2,map.ActualHeight/2);

    void SetupNavigation()
    {
        map.Clip=bounds;
        map.Children.Add(diagram);
        diagram.RenderTransform=camera;
        diagram.RenderTransformOrigin=new Point(0,0);
        void Control(Button button,string hint,Action click)
        {
            ToolTipService.SetToolTip(button,hint);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,hint);
            button.Click+=(_,_)=>click();
            zoom.Children.Add(button);
        }
        Control(new Button{Content=Icon("\uE921",13),Width=34,Padding=new Thickness(0)},"Zoom out",()=>ZoomAt(Center,1/1.25));
        Control(percent,"Actual size (100%)",()=>ZoomAt(Center,1/scaleFactor));
        Control(new Button{Content=Icon("\uE710",13),Width=34,Padding=new Thickness(0)},"Zoom in",()=>ZoomAt(Center,1.25));
        Control(new Button{Content="Fit"},"Fit entire tree",()=>{fit=true;ResizeMap();});
        var hint=Text("Drag to pan  ·  Scroll to zoom",12);
        hint.Opacity=.7;
        hint.Margin=new Thickness(10,0,12,0);
        zoom.Children.Insert(0,hint);
        page.SizeChanged+=(_,_)=>hint.Visibility=page.ActualWidth>920?Visibility.Visible:Visibility.Collapsed;
        map.SizeChanged+=(_,e)=>{
            bounds.Rect=new Rect(0,0,e.NewSize.Width,e.NewSize.Height);
            if(!fit&&e.PreviousSize.Width>0&&e.PreviousSize.Height>0)
            {
                x+=(e.NewSize.Width-e.PreviousSize.Width)/2;
                y+=(e.NewSize.Height-e.PreviousSize.Height)/2;
            }
            ResizeMap();
        };
        map.AddHandler(UIElement.PointerWheelChangedEvent,new PointerEventHandler((_,e)=>{
            var p=e.GetCurrentPoint(map);
            if(p.Properties.IsHorizontalMouseWheel)return;
            ZoomAt(p.Position,Math.Pow(1.16,p.Properties.MouseWheelDelta/120.0));
            e.Handled=true;
        }),true);
        map.ManipulationMode=ManipulationModes.None;
        map.PointerPressed+=(_,e)=>{
            var p=e.GetCurrentPoint(map);
            if(fingers.Count>=2||!(p.Properties.IsLeftButtonPressed||p.Properties.IsMiddleButtonPressed))return;
            if(map.CapturePointer(e.Pointer))
            {
                fingers[p.PointerId]=p.Position;
                e.Handled=true;
            }
        };
        map.PointerMoved+=(_,e)=>{
            var p=e.GetCurrentPoint(map);
            if(!fingers.TryGetValue(p.PointerId,out var old))return;
            var current=p.Position;
            fingers[p.PointerId]=current;
            if(fingers.Count==2)
            {
                var other=fingers.First(t=>t.Key!=p.PointerId).Value;
                double Distance(Point a)=>Math.Sqrt(Math.Pow(a.X-other.X,2)+Math.Pow(a.Y-other.Y,2));
                if(Distance(old)>1)ZoomAt(other,Distance(current)/Distance(old));
            }
            else
            {
                fit=false;
                x+=current.X-old.X;y+=current.Y-old.Y;
                ApplyView();
            }
            e.Handled=true;
        };
        map.PointerReleased+=(_,e)=>{
            if(fingers.Remove(e.Pointer.PointerId))map.ReleasePointerCapture(e.Pointer);
        };
        map.PointerCaptureLost+=(_,e)=>fingers.Remove(e.Pointer.PointerId);
        map.PointerCanceled+=(_,e)=>fingers.Remove(e.Pointer.PointerId);
    }

    void ZoomAt(Point anchor,double multiplier)
    {
        fit=false;
        double next=Math.Clamp(scaleFactor*multiplier,Math.Min(.1,scaleFactor),5);
        x=anchor.X-(anchor.X-x)*next/scaleFactor;
        y=anchor.Y-(anchor.Y-y)*next/scaleFactor;
        scaleFactor=next;
        ApplyView();
    }
    void ResizeMap()
    {
        if(diagram.Child is not Canvas board||map.ActualWidth<1||map.ActualHeight<1)return;
        if(fit)
        {
            scaleFactor=Math.Clamp(Math.Min((map.ActualWidth-16)/board.Width,(map.ActualHeight-16)/board.Height),.001,1);
            x=(map.ActualWidth-board.Width*scaleFactor)/2;
            y=(map.ActualHeight-board.Height*scaleFactor)/2;
        }
        ApplyView();
    }
    void ApplyView()
    {
        if(diagram.Child is not Canvas board)return;
        // Keep enough of the tree on screen to find it again after a long drag.
        double dx=Math.Min(64,Math.Min(map.ActualWidth,board.Width*scaleFactor)/2);
        double dy=Math.Min(64,Math.Min(map.ActualHeight,board.Height*scaleFactor)/2);
        x=Math.Clamp(x,dx-board.Width*scaleFactor,map.ActualWidth-dx);
        y=Math.Clamp(y,dy-board.Height*scaleFactor,map.ActualHeight-dy);
        camera.ScaleX=camera.ScaleY=scaleFactor;
        camera.TranslateX=x;camera.TranslateY=y;
        percent.Content=$"{scaleFactor:0%}";
    }
}
