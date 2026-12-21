using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace USBNetworkView;

internal sealed record Device(string Id, string Name, string Parent, int Port, bool Hub, bool Root, string Problem)
{
    public int Speed {get;set;}
    public int Capable {get;set;}
    public List<Device> Children { get; } = new();
    public string Hardware => Regex.Match(Id, @"VID_[\dA-F]{4}&PID_[\dA-F]{4}", RegexOptions.IgnoreCase).Value.Replace("&", "   ");
    public string Label => Root ? "Root hub" : Port > 0 ? $"Port {Port}" : "USB";
}

internal static class Usb
{
    const string Lib = "cfgmgr32.dll";
    [DllImport(Lib, CharSet=CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int size,string filter,int flags);
    [DllImport(Lib, CharSet=CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter,[Out] char[] data,int size,int flags);
    [DllImport(Lib, CharSet=CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node,string id,int flags);
    [DllImport(Lib)] static extern int CM_Get_Parent(out uint parent,uint node,int flags);
    [DllImport(Lib, CharSet=CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint node,StringBuilder id,int size,int flags);
    [DllImport(Lib)] static extern int CM_Get_DevNode_Status(out uint status,out uint problem,uint node,int flags);
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Group; public int Index; }
    [DllImport(Lib)] static extern int CM_Get_DevNode_PropertyW(uint node,ref Key key,out int type,[Out] byte[] data,ref int size,int flags);

    static string[] Present()
    {
        const int flags = 0x101; // enumerator filter and currently present nodes
        for(int i=0;i<3;i++)
        {
            if(CM_Get_Device_ID_List_SizeW(out var count,"USB",flags)!=0) break;
            var buffer = new char[count];
            if(CM_Get_Device_ID_ListW("USB",buffer,count,flags)==0)
                return new string(buffer).Split('\0',StringSplitOptions.RemoveEmptyEntries);
        }
        throw new InvalidOperationException("Windows could not list USB devices.");
    }

    public static List<Device> Read()
    {
        var nodes = new Dictionary<string,Device>(StringComparer.OrdinalIgnoreCase);
        foreach(var id in Present())
        {
            // MI interfaces share their composite parent's physical connector.
            if(id.Split('\\')[1].Contains("&MI_",StringComparison.OrdinalIgnoreCase) ||
               CM_Locate_DevNodeW(out var node,id,0)!=0) continue;
            byte[] Get(int index,bool bus=false)
            {
                var key = new Key { Group=new Guid(bus ? "540b947e-8b40-45bc-a8a2-6a0b894cbda2" : "a45c254e-df1c-4efd-8020-67d146a850e0"),Index=index };
                var bytes=new byte[2048];
                int n=bytes.Length;
                return CM_Get_DevNode_PropertyW(node,ref key,out _,bytes,ref n,0)==0 ? bytes[..n] : [];
            }
            string Value(int index,bool bus=false) => Encoding.Unicode.GetString(Get(index,bus)).Trim('\0',' ');
            var parent=new StringBuilder(512);
            if(CM_Get_Parent(out var p,node,0)==0) CM_Get_Device_IDW(p,parent,parent.Capacity,0);
            var address=Get(30);
            int port=address.Length==4 ? BitConverter.ToInt32(address) : 0;
            bool root=id.StartsWith(@"USB\ROOT_HUB",StringComparison.OrdinalIgnoreCase);
            bool hub=root || Value(6).StartsWith("USBHUB",StringComparison.OrdinalIgnoreCase) || Value(4).Contains("Class_09",StringComparison.OrdinalIgnoreCase);
            string name=new[]{Value(14),Value(4,true),Value(2),"USB device"}.First(s=>s.Length>0);
            if(name=="USB Receiver" && id.Contains("VID_046D",StringComparison.OrdinalIgnoreCase)) name="Logitech USB Receiver";
            string issue=CM_Get_DevNode_Status(out var state,out var code,node,0)==0 && (state&0x400)!=0 ?
                (code==22 ? "Disabled" : $"Error {code}") : "";
            nodes[id]=new(id,name,parent.ToString(),port,hub,root,issue);
        }
        var roots=new List<Device>();
        foreach(var d in nodes.Values.OrderBy(d=>d.Port).ThenBy(d=>d.Id))
            if(nodes.TryGetValue(d.Parent,out var parent)) parent.Children.Add(d);
            else roots.Add(d);
        foreach(var hub in nodes.Values.Where(x=>x.Hub)) Speeds.Read(hub);
        return roots;
    }
}
