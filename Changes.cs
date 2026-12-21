using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace USBNetworkView;

// Windows broadcasts DBT_DEVNODES_CHANGED to top-level windows.
// Collapse bursts while a composite device's individual drivers start.
internal sealed class Changes : IDisposable
{
    delegate nint Proc(nint hwnd,uint msg,nuint w,nint l,nuint id,nuint data);
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint hwnd,Proc proc,nuint id,nuint data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(nint hwnd,Proc proc,nuint id);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint hwnd,uint msg,nuint w,nint l);
    readonly Proc callback;
    readonly nint handle;
    readonly DispatcherQueueTimer timer;
    public Changes(nint hwnd,Action refresh)
    {
        handle=hwnd;
        timer=DispatcherQueue.GetForCurrentThread().CreateTimer();
        timer.IsRepeating=false;
        timer.Interval=TimeSpan.FromMilliseconds(260);
        timer.Tick+=(_,_)=>refresh();
        callback=Message;
        if(!SetWindowSubclass(handle,callback,1,0))
        {
            timer.Interval=TimeSpan.FromSeconds(2);
            timer.IsRepeating=true;
            timer.Start();
        }
    }
    nint Message(nint hwnd,uint msg,nuint w,nint l,nuint id,nuint data)
    {
        if(msg==0x219 && w==7) timer.Start();
        return DefSubclassProc(hwnd,msg,w,l);
    }
    public void Dispose()
    {
        timer.Stop();
        RemoveWindowSubclass(handle,callback,1);
    }
}
