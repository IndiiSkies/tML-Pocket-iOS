using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace RotatingArtLauncher;

// Package compatibility is explicit: a TMOD header version is not sufficient to
// promise binary API compatibility across game/loader releases.
internal sealed class PocketBridgeUnavailableException(string message) : IOException(message);

internal static class PocketBridgePackages
{
    internal static string LoaderVersion(string assembly)
    {
        if (TModLoaderCompatibility.IsLegacy(assembly)) {
            var profile = Path.Combine(Path.GetDirectoryName(assembly)!, TModLoaderCompatibility.ProfileFile);
            var text = File.Exists(profile) ? File.ReadAllText(profile).Trim() : "";
            const string prefix = "tModLoader-"; const string suffix = "-ios-v1";
            if (text.StartsWith(prefix,StringComparison.Ordinal) && text.EndsWith(suffix,StringComparison.Ordinal) &&
                Version.TryParse(text[prefix.Length..^suffix.Length],out var legacy)) return legacy.ToString();
            throw new IOException("Cannot detect the prepared legacy tModLoader version. Prepare this game again.");
        }
        using var input=File.OpenRead(assembly);using var pe=new PEReader(input);
        var metadata=pe.GetMetadataReader();
        foreach(var handle in metadata.GetAssemblyDefinition().GetCustomAttributes()) {
            var attribute=metadata.GetCustomAttribute(handle);
            if(attribute.Constructor.Kind!=HandleKind.MemberReference)continue;
            var member=metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if(member.Parent.Kind!=HandleKind.TypeReference)continue;
            var type=metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
            if(metadata.GetString(type.Namespace)!="System.Reflection"||metadata.GetString(type.Name)!="AssemblyInformationalVersionAttribute")continue;
            var blob=metadata.GetBlobReader(attribute.Value);if(blob.ReadUInt16()!=1)continue;
            var info=blob.ReadSerializedString()??"";int plus=info.IndexOf('+');
            if(plus>=0&&Version.TryParse(info[(plus+1)..].Split('|')[0],out var loader))return loader.ToString();
        }
        throw new IOException("The selected assembly does not identify its tModLoader build version.");
    }
    internal static string Select(string bundle,string loader)
    {
        if(!Version.TryParse(loader,out var active))throw new IOException("Unknown tModLoader version: "+loader);
        string root=Path.GetFullPath(Path.Combine(bundle,"Assets","Bridge"));
        using var manifest=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"packages.json")));
        var matches=manifest.RootElement.GetProperty("packages").EnumerateArray().Where(p=>
            p.GetProperty("loaderVersions").EnumerateArray().Any(v=>Version.TryParse(v.GetString(),out var candidate)&&candidate==active)).ToArray();
        if(matches.Length!=1)throw new PocketBridgeUnavailableException($"PocketUIBridge is not bundled for tModLoader {loader}. A bridge compiled and tested against this loader is required. Select another game version or a control style that does not require PocketUIBridge. Your installed mods have not been changed.");
        var entry=matches[0];string relative=entry.GetProperty("file").GetString()??"";
        string file=Path.GetFullPath(Path.Combine(root,relative));
        if(relative.Length==0||!file.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.Ordinal)||!File.Exists(file))throw new IOException("The compatible PocketUIBridge package is missing or has an invalid path.");
        using(var input=File.OpenRead(file))if(!Convert.ToHexString(SHA256.HashData(input)).Equals(entry.GetProperty("sha256").GetString(),StringComparison.OrdinalIgnoreCase))throw new IOException("PocketUIBridge package integrity check failed.");
        using var reader=new BinaryReader(File.OpenRead(file),Encoding.UTF8);
        if(!reader.ReadBytes(4).AsSpan().SequenceEqual("TMOD"u8)||reader.ReadString()!=entry.GetProperty("builtWith").GetString())throw new IOException("PocketUIBridge package loader header does not match its manifest.");
        return file;
    }
}
