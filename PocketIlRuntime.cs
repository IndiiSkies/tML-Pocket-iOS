using System.Text.Json.Nodes;
namespace RotatingArtLauncher;
internal static class PocketIlRuntime
{
    internal static void Prepare(string assembly,string bundle)
    {
        string root=Path.GetDirectoryName(assembly)!,detour=Path.Combine(root,"MonoMod.RuntimeDetour.dll"),helper=Path.Combine(bundle,"ManagedILHooks.dll"),marker=Path.Combine(root,".pocket-il-hooks.json");
        if(!File.Exists(helper))throw new IOException("The managed IL hook runtime is missing from this launcher.");
        if(new FileInfo(marker).LinkTarget!=null||new FileInfo(marker+".pending").LinkTarget!=null)throw new IOException("IL hook manifests cannot be symbolic links.");
        bool modern=!TModLoaderCompatibility.IsLegacy(assembly);
        int schema = modern ? 22 : 12;
        string fna=Path.Combine(root,"FNA.dll");
        string[] engines=modern?[Path.GetFileName(assembly),"MonoMod.RuntimeDetour.dll","FNA.dll"]:[Path.GetFileName(assembly),"MonoMod.RuntimeDetour.dll"];
        bool reuse=false;
        if(File.Exists(marker)) {
            var known=JsonNode.Parse(File.ReadAllText(marker))!;
            if(known["schema"]?.GetValue<int>()==schema&&(!modern||known["fna"]?.ToString()==GameIlOverlay.Hash(fna))&&known["game"]?.ToString()==GameIlOverlay.Hash(assembly)&&known["detour"]?.ToString()==GameIlOverlay.Hash(detour)) {
                foreach(var name in engines)_ = GameIlOverlay.Select(Path.Combine(root,name));
                if(known["helper"]?.ToString()==GameIlOverlay.Hash(helper)){_=GameIlOverlay.Select(Path.Combine(root,"ManagedILHooks.dll"));return;}
                reuse=true;
            }
        }
        string staging=Path.Combine(root,".pocket-il-stage-"+Guid.NewGuid().ToString("N"));
        try {
            if(reuse){Directory.CreateDirectory(staging);foreach(var name in engines)File.Copy(GameIlOverlay.Select(Path.Combine(root,name)),Path.Combine(staging,name));}
            else {
                PortableBridge.PrepareIlHooks(assembly,detour,staging);
                if(modern)PortableBridge.PrepareModernVanillaStreaming(fna,Path.Combine(staging,"FNA.dll"));
            }
            File.Copy(helper,Path.Combine(staging,"ManagedILHooks.dll"));var files=new JsonObject();
            foreach(var name in engines.Append("ManagedILHooks.dll")) {
                var content=Path.Combine(staging,name);string hash=GameIlOverlay.Hash(content),target=".pocket-il-"+hash+"-"+name;var path=Path.Combine(root,target);
                if(new FileInfo(path).LinkTarget!=null)throw new IOException("IL hook overlays cannot be symbolic links.");if(!File.Exists(path))File.Move(content,path);
                if(GameIlOverlay.Hash(path)!=hash)throw new IOException("IL hook overlay copy failed.");
                files[name]=new JsonObject{["overlay"]=target,["hash"]=hash,["source"]=name=="ManagedILHooks.dll"?null:GameIlOverlay.Hash(Path.Combine(root,name))};
            }
            var data=new JsonObject{["schema"]=schema,["fna"]=modern?GameIlOverlay.Hash(fna):null,["helper"]=GameIlOverlay.Hash(helper),["game"]=GameIlOverlay.Hash(assembly),["detour"]=GameIlOverlay.Hash(detour),["files"]=files};
            if(new FileInfo(marker).LinkTarget!=null)throw new IOException("IL hook manifest cannot be a symbolic link.");File.WriteAllText(marker+".pending",data.ToJsonString());File.Move(marker+".pending",marker,true);
        }finally{if(Directory.Exists(staging))Directory.Delete(staging,true);}
    }
}
