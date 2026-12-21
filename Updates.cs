using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace USBNetworkView;

sealed partial class MapWindow
{
    readonly Button updates=new(){Content="Updates"};
    readonly Button checkUpdate=new(){Content="Check now"};
    readonly TextBlock updateStatus=Text("Ready to check GitHub for updates.",14);
    readonly DispatcherTimer updateTimer=new(){Interval=TimeSpan.FromHours(6)};
    readonly CancellationTokenSource updateLifetime=new();
    static string OptOut=>Path.Combine(AppContext.BaseDirectory,".disable-auto-update");
    bool checking,restartAvailable;

    void SetupUpdates(Grid header)
    {
        bool portable=PortableUpdate.Portable;
        bool elevated=PortableUpdate.Elevated;
        var panel=new StackPanel{Spacing=12,Width=285};
        panel.Children.Add(Text("USBNetworkView "+PortableUpdate.VersionText,17,true));
        updateStatus.TextWrapping=TextWrapping.Wrap;
        panel.Children.Add(updateStatus);
        var auto=new ToggleSwitch{Header="Automatic updates",IsOn=!File.Exists(OptOut)};
        if(portable&&!elevated)
        {
            panel.Children.Add(auto);
            auto.Toggled+=(_,_)=>{
                try{
                    if(auto.IsOn)File.Delete(OptOut);
                    else File.WriteAllText(OptOut,"Automatic updates disabled.");
                    updateStatus.Text=auto.IsOn?"Automatic updates enabled.":"Automatic updates paused.";
                    if(auto.IsOn)_=CheckUpdates();
                }catch(Exception){updateStatus.Text="Could not save this setting. Check folder permissions.";}
            };
            updateTimer.Tick+=(_,_)=>{if(auto.IsOn)_=CheckUpdates();};
            updateTimer.Start();
            page.Loaded+=async (_,_)=>{
                await Task.Delay(3000);
                if(!disposed&&auto.IsOn)await CheckUpdates();
            };
        }
        else updateStatus.Text=elevated?"Reopen without administrator access to install updates.":"Automatic updates are available in the portable edition.";
        checkUpdate.Click+=async (_,_)=>{
            if(restartAvailable)
            {
                try{
                    if(Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,
                        WorkingDirectory=AppContext.BaseDirectory})!=null)Close();
                }catch(Exception){updateStatus.Text="Close and open USBNetworkView to finish the update.";}
            }
            else await CheckUpdates();
        };
        panel.Children.Add(checkUpdate);
        panel.Children.Add(new HyperlinkButton{Content="GitHub releases",NavigateUri=new Uri(PortableUpdate.Releases),Padding=new Thickness(0)});
        updates.Flyout=new Flyout{Content=panel};
        Add(header,updates,3);
        Closed+=(_,_)=>{updateTimer.Stop();updateLifetime.Cancel();};
    }
    async Task CheckUpdates()
    {
        if(checking||restartAvailable||disposed)return;
        checking=true;
        checkUpdate.IsEnabled=false;
        updateStatus.Text="Checking GitHub…";
        try
        {
            var patch=await PortableUpdate.Check(updateLifetime.Token);
            if(disposed)return;
            if(patch==null)
            {
                updateStatus.Text="You’re up to date.";
                return;
            }
            updates.Content="Update available";
            if(!PortableUpdate.Portable||patch.Digest==null)
            {
                updateStatus.Text=$"Version {patch.Version} needs a new portable download. See GitHub releases.";
                return;
            }
            if(PortableUpdate.Elevated)
            {
                updateStatus.Text="Reopen without administrator access to update.";
                return;
            }
            updateStatus.Text=$"Downloading {patch.Version} ({patch.Size/1024.0:0.#} KB)…";
            await PortableUpdate.Install(patch,updateLifetime.Token);
            if(disposed)return;
            restartAvailable=true;
            updateTimer.Stop();
            updates.Content="Restart to update";
            checkUpdate.Content="Restart now";
            updateStatus.Text=$"Version {patch.Version} is ready. Restart now or use it next time you open the app.";
        }
        catch(OperationCanceledException) when(disposed){}
        catch(Exception e)
        {
            if(!disposed)updateStatus.Text=e switch{
                InvalidDataException or BadImageFormatException=>"Couldn’t verify the update. No changes made.",
                IOException or UnauthorizedAccessException=>"Couldn’t install. Check folder permissions and close other copies.",
                _=>"Couldn’t check or download updates. Try again later."
            };
        }
        finally{checking=false;if(!disposed)checkUpdate.IsEnabled=true;}
    }
}
