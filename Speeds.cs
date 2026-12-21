using Microsoft.Win32.SafeHandles;
using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace USBNetworkView;

internal static class Speeds
{
    static Guid hubClass=new("F18A0E88-C30C-11D0-8815-00A0C906BED8");
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid cls,string device,[Out] char[] paths,int length,int flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,nint security,uint mode,uint flags,nint template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle,uint code,byte[] input,int size,[Out] byte[] output,int max,out int returned,nint overlapped);

    // usbioctl.h uses packed fields. All of these requests are read-only.
    static byte[] Query(SafeFileHandle h,uint function,int port,int size,int minimum)
    {
        byte[] input=new byte[size],output=new byte[size];
        BitConverter.TryWriteBytes(input,port);
        if(function is 279 or 289)BitConverter.TryWriteBytes(input.AsSpan(4),size);
        if(function==279)input[8]=4; // understand USB 3.x
        return DeviceIoControl(h,0x220000|(function<<2),input,size,output,size,out int bytes,0)
            && bytes>=minimum ? output : [];
    }

    static int PlusRate(SafeFileHandle h,int port)
    {
        var lanes=Query(h,289,port,24,24);
        if(lanes.Length==0)return 10000;
        double Rate(int offset)
        {
            uint attr=BitConverter.ToUInt32(lanes,offset);
            long count=1L+BitConverter.ToUInt32(lanes,offset+4);
            return (attr>>16)*Math.Pow(1000,(attr>>4)&3)*count/1e6;
        }
        return Rate(8)==20000 && Rate(16)==20000 ? 20000 : 10000;
    }
    public static string Format(int mbps)=>mbps switch{
        1=>"1.5 Mbps",12=>"12 Mbps",480=>"480 Mbps",5000=>"5 Gbps",
        10000=>"10 Gbps",20000=>"20 Gbps",_=>"Unknown"};
    public static void Read(Device hub)
    {
        var paths=new char[4096];
        if(CM_Get_Device_Interface_ListW(ref hubClass,hub.Id,paths,paths.Length,0)!=0||paths[0]==0)return;
        using var h=CreateFileW(new string(paths,0,Array.IndexOf(paths,'\0')),0,3,0,3,0,0);
        if(h.IsInvalid)return;
        var info=Query(h,258,0,76,7);
        int ports=info.Length>0?info[6]:0;
        int fastest=0;
        for(int port=1;port<=Math.Max(ports,hub.Children.Select(x=>x.Port).Where(x=>x<=255).DefaultIfEmpty().Max());port++)
        {
            var child=hub.Children.FirstOrDefault(x=>x.Port==port);
            if(child==null&&!hub.Root)continue;
            var v2=Query(h,279,port,16,16);
            int flags=v2.Length==0?0:v2[12];
            int protocols=v2.Length==0?0:v2[8];
            if((protocols&4)!=0)fastest=Math.Max(fastest,5000);
            else if((protocols&2)!=0)fastest=Math.Max(fastest,480);
            if(child==null)continue;
            var ex=Query(h,274,port,4096,35);
            if(ex.Length==0||BitConverter.ToInt32(ex,31)!=1)continue;
            child.Speed=(flags&4)!=0?PlusRate(h,port):(flags&1)!=0?5000:
                ex[23] switch{0=>1,1=>12,2=>480,3=>5000,_=>0};
            child.Capable=(flags&8)!=0?10000:(flags&2)!=0?5000:0;
            fastest=Math.Max(fastest,child.Speed);
        }
        if(hub.Root)hub.Speed=fastest;
    }
}
