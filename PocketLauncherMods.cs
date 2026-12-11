using RotatingArtLauncher.Workshop;
namespace RotatingArtLauncher;

internal sealed partial class PocketLauncherViewController
{
    readonly PocketModSelection modSelection=new();
    string modSelectionError="";
    private PocketMod[] ReadMods() {
        modSelectionError="";
        if(selected==null||!TModLoaderCompatibility.IsPrepared(selected.AssemblyPath))return [];
        var state=modSelection.List(Path.Combine(TModLoaderCompatibility.SaveDirectory(selected.AssemblyPath),"Mods"));
        modSelectionError=state.Error??"";
        return state.Mods.Select(m=>new PocketMod(m.File,m.Title,m.Bytes,m.Name,m.Version,m.Enabled,m.Locked,m.Error,m.Dependencies)).ToArray();
    }
    private void SetInstalledModEnabled(string file,string value) {
        if(value is not ("on" or "off"))throw new IOException("Invalid mod selection.");
        var changed=modSelection.SetEnabled(Path.Combine(TModLoaderCompatibility.SaveDirectory(selected!.AssemblyPath),"Mods"),file,value=="on");
        message=changed.Length==0?"Mod selection unchanged.":"Saved for the next mod load: "+string.Join(", ",changed)+".";
        Publish();
    }
}
