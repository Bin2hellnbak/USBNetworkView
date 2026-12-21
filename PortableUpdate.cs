using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace USBNetworkView;

// Core 1 uses the portable v1.0.0 host, WinUI runtime and dependency set.
// Releases requiring a different runtime must use a different package suffix.
internal static class PortableUpdate
{
    const string Repo="Bin2hellnbak/USBNetworkView";
    internal const string Releases="https://github.com/"+Repo+"/releases/latest";
    const string Library="USBNetworkView.dll";
    const int MaxArchive=8*1024*1024;
    static readonly HttpClient Client=new(){Timeout=TimeSpan.FromSeconds(40),MaxResponseContentBufferSize=MaxArchive};
    static PortableUpdate()
    {
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("USBNetworkView/"+Current);
    }
    public static readonly Version Current=typeof(PortableUpdate).Assembly.GetName().Version!;
    public static string VersionText=>Current.ToString(3);
    public static bool Portable=>File.Exists(Path.Combine(AppContext.BaseDirectory,"coreclr.dll")) &&
        File.Exists(Path.Combine(AppContext.BaseDirectory,"Microsoft.UI.Xaml.dll"));
    public static bool Elevated
    {
        get
        {
            using var identity=WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
    internal sealed record Patch(Version Version,string Url,string? Digest,long Size);
    internal static Patch? Select(JsonElement release,Version current)
    {
        if(release.GetProperty("draft").GetBoolean()||release.GetProperty("prerelease").GetBoolean())return null;
        var tag=release.GetProperty("tag_name").GetString();
        if(tag==null||!tag.StartsWith('v')||!Version.TryParse(tag[1..],out var v)||
           v.Revision!=-1||v.Build<0||tag!="v"+v||v<=current)return null;
        var name=$"USBNetworkView-{v}-win-x64-core1-update.zip";
        var url=$"https://github.com/{Repo}/releases/download/{tag}/{name}";
        foreach(var a in release.GetProperty("assets").EnumerateArray())
        {
            if(a.GetProperty("name").GetString()!=name)continue;
            var size=a.GetProperty("size").GetInt64();
            var digest=a.GetProperty("digest").GetString();
            if(a.GetProperty("browser_download_url").GetString()!=url||a.GetProperty("state").GetString()!="uploaded"||
               size is <=0 or >MaxArchive||digest?.Length!=71||!digest.StartsWith("sha256:",StringComparison.Ordinal))
                throw new InvalidDataException("Invalid update metadata.");
            return new(v,url,digest,size);
        }
        // No automatic fallback to a large portable download.
        return new(v,Releases,null,0);
    }
    internal static async Task<Patch?> Check(CancellationToken token)
    {
        using var response=await Client.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest",token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        return Select(json.RootElement,Current);
    }
    internal static async Task Install(Patch patch,CancellationToken token)
    {
        if(!Portable||Elevated||patch.Digest==null)throw new InvalidOperationException();
        using var response=await Client.GetAsync(patch.Url,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes=await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        Apply(AppContext.BaseDirectory,patch,bytes);
    }
    internal static void Apply(string folder,Patch patch,byte[] bytes)
    {
        if(bytes.Length!=patch.Size||!string.Equals("sha256:"+Convert.ToHexString(SHA256.HashData(bytes)),patch.Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Update checksum mismatch.");
        using var zip=new ZipArchive(new MemoryStream(bytes,false),ZipArchiveMode.Read);
        if(zip.Entries.Count!=1||zip.Entries[0].FullName!=Library||zip.Entries[0].Length is <=0 or >16777216)
            throw new InvalidDataException("Unexpected update contents.");
        string target=Path.Combine(folder,Library);
        string temp=Path.Combine(folder,".usbnetworkview-"+Guid.NewGuid().ToString("N")+".tmp");
        string backup=target+".previous";
        // Serialize competing windows. Never write into the running image.
        using var gate=new FileStream(Path.Combine(folder,".usbnetworkview.lock"),FileMode.OpenOrCreate,
            FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
        if(AssemblyName.GetAssemblyName(target).Version!>=patch.Version)return;
        try
        {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var source=zip.Entries.Single().Open())
            {
                byte[] buffer=new byte[65536];
                int read;
                while((read=source.Read(buffer))>0)
                {
                    if(file.Length+read>zip.Entries[0].Length)throw new InvalidDataException();
                    file.Write(buffer,0,read);
                }
                file.Flush(true);
            }
            var identity=AssemblyName.GetAssemblyName(temp);
            if(identity.Name!="USBNetworkView"||identity.Version?.ToString()!=patch.Version+".0")
                throw new InvalidDataException("Wrong application or version.");
            if(File.Exists(backup)&&(File.GetAttributes(backup)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("Invalid backup location.");
            File.Replace(temp,target,backup);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
