using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace USBNetworkView;

// UCX manifest for 64-bit Windows. Only transfer headers and topology are enabled.
// Correlate controller + port chain, never device names or vendor/product IDs.
internal sealed class Traffic : IDisposable
{
    static Guid ucx=new("36DA592D-E43A-4E28-AF6F-4BC57C5A11E8");
    const string Lib="advapi32.dll";
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern uint StartTraceW(out ulong handle,string name,byte[] properties);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern uint ControlTraceW(ulong handle,string? name,[In,Out] byte[] properties,uint action);
    [DllImport(Lib)] static extern uint EnableTraceEx2(ulong handle,ref Guid provider,uint action,byte level,ulong keywords,ulong all,uint timeout,nint parameters);
    [DllImport(Lib,SetLastError=true)] static extern ulong OpenTraceW(nint log);
    [DllImport(Lib)] static extern uint ProcessTrace(ref ulong handle,uint count,nint from,nint to);
    [DllImport(Lib)] static extern uint CloseTrace(ulong handle);
    delegate void Handler(nint record);
    readonly Handler callback;
    readonly object gate=new();
    readonly Dictionary<long,string> controllers=new();
    readonly Dictionary<long,(long Controller,string Path)> devices=new();
    readonly Dictionary<long,Dictionary<long,long>> seconds=new();
    ulong session,consumer=ulong.MaxValue;
    nint log,name;
    Thread? thread;
    volatile bool ended;
    int lastLost;
    static byte[] Properties()
    {
        // EVENT_TRACE_PROPERTIES on win-x64, followed by space for the logger name.
        var data=new byte[1024];
        void Set(int offset,int value)=>BitConverter.TryWriteBytes(data.AsSpan(offset),value);
        Set(0,data.Length);Set(40,2);Set(44,0x20000); // system time, traced GUID
        Set(48,64);Set(52,4);Set(56,64);
        Set(64,0x100);Set(68,1);Set(116,120);
        return data;
    }
    public Traffic()=>callback=Receive;
    public int Start()
    {
        var logger="USBNetworkView-"+Environment.ProcessId;
        var error=StartTraceW(out var handle,logger,Properties());
        if(error!=0)return (int)error;
        session=handle;
        // EVENT_TRACE_LOGFILEW uses real-time EVENT_RECORD callbacks.
        name=Marshal.StringToHGlobalUni(logger);
        log=Marshal.AllocHGlobal(448);
        Marshal.Copy(new byte[448],0,log,448);
        Marshal.WriteIntPtr(log,8,name);
        Marshal.WriteInt32(log,28,0x10000100);
        Marshal.WriteIntPtr(log,424,Marshal.GetFunctionPointerForDelegate(callback));
        consumer=OpenTraceW(log);
        if(consumer==ulong.MaxValue)return Math.Max(1,Marshal.GetLastWin32Error());
        thread=new Thread(()=>{var h=consumer;ProcessTrace(ref h,1,0,0);ended=true;}){IsBackground=true};
        thread.Start();
        // Default, Rundown and HeadersBusTrace. No PartialData or FullData.
        return (int)EnableTraceEx2(session,ref ucx,1,5,0x8041,0,3000,0);
    }
    void Receive(nint record)
    {
        // EVENT_HEADER.ProviderId, EventDescriptor and UserData.
        if(Marshal.PtrToStructure<Guid>(record+24)!=ucx)return;
        int id=Marshal.ReadInt16(record,40);
        int version=Marshal.ReadByte(record,42);
        int length=(ushort)Marshal.ReadInt16(record,86);
        nint data=Marshal.ReadIntPtr(record,96);
        if(data==0||length<16||version>1)return;
        long second=Marshal.ReadInt64(record,16)/TimeSpan.TicksPerSecond;
        lock(gate)Decode(id,data,length,second);
    }
    internal void Decode(int id,nint data,int length,long second)
    {
        long controller=Marshal.ReadInt64(data);
        if(id is 4 or 10 or 12 && length>16)
        {
            string path=Marshal.PtrToStringUni(data+16,(length-16)/2)??"";
            var parts=path.Split('#');
            if(parts.Length>=3)controllers[controller]="USB\\"+parts[1]+"\\"+parts[2];
            return;
        }
        if(id is 5 or 14 && length>=36)
        {
            int depth=Marshal.ReadInt32(data,28);
            if(depth<1||depth>6||length<32+4*depth)return;
            string path=string.Join("/",Enumerable.Range(0,depth).Select(i=>Marshal.ReadInt32(data,32+4*i)));
            devices[Marshal.ReadInt64(data,16)]=(controller,path);
            return;
        }
        if(id==15&&length>=24){devices.Remove(Marshal.ReadInt64(data,16));return;}
        // Completion events only. Isochronous URBs have an extra USHORT packet count.
        if(id is not (21 or 24 or 27 or 31 or 73 or 75))return;
        int extra=id is 31 or 75?2:0;
        int offset=76+extra+(id is 73 or 75?16:0);
        if(length<offset+4||Marshal.ReadInt32(data,44+extra)!=0)return;
        long device=Marshal.ReadInt64(data,8);
        int bytes=Marshal.ReadInt32(data,offset);
        if(bytes<=0||!devices.ContainsKey(device))return;
        if(!seconds.TryGetValue(second,out var counts))
        {
            if(seconds.Count>=12)seconds.Remove(seconds.Keys.Min());
            seconds[second]=counts=new();
        }
        counts[device]=counts.GetValueOrDefault(device)+bytes;
    }
    public Dictionary<string,long>? Sample()
    {
        var props=Properties();
        if(ended||ControlTraceW(session,null,props,0)!=0)return null;
        int lost=BitConverter.ToInt32(props,88)+BitConverter.ToInt32(props,100);
        if(lost!=lastLost){lastLost=lost;lock(gate)seconds.Clear();return null;}
        // Leave one full second for ETW's real-time buffer flush.
        lock(gate)return Counts(DateTime.UtcNow.ToFileTimeUtc()/TimeSpan.TicksPerSecond-2);
    }
    internal Dictionary<string,long> Counts(long second)
    {
        var result=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        seconds.TryGetValue(second,out var counts);
        foreach(var (key,device) in devices)
        {
            if(!controllers.TryGetValue(device.Controller,out var root))
            {
                if(controllers.Count!=0)continue;
                root="*";
            }
            string path=root+"/"+device.Path;
            if(!result.TryAdd(path,counts?.GetValueOrDefault(key)??0))result[path]=-1;
        }
        return result;
    }
    public void Dispose()
    {
        if(session!=0)ControlTraceW(session,null,Properties(),1);
        session=0;
        if(consumer!=ulong.MaxValue)CloseTrace(consumer);
        consumer=ulong.MaxValue;
        thread?.Join();
        Marshal.FreeHGlobal(log);Marshal.FreeHGlobal(name);
        log=name=0;
    }
}
