using Foundation;
using Security;
using System.Text.Json.Nodes;
namespace RotatingArtLauncher;
internal static class PocketSteamCredentials
{
    const string Service="com.ralaunch.tmltest.steam";
    static SecRecord Query()=>new(SecKind.GenericPassword){Service=Service,Account="refresh-session"};
    internal static JsonObject? Read() {
        using var query=Query();using var record=SecKeyChain.QueryAsRecord(query,out var status);
        if(status==SecStatusCode.ItemNotFound)return null;
        if(status!=SecStatusCode.Success)throw new IOException("Could not read Steam session from Keychain: "+status);
        return record?.ValueData is {} data?JsonNode.Parse(data.ToArray())?.AsObject():null;
    }
    internal static void Write(JsonObject credentials) {
        using var query=Query();using var updated=new SecRecord(SecKind.GenericPassword){ValueData=NSData.FromString(credentials.ToJsonString()),Accessible=SecAccessible.AfterFirstUnlockThisDeviceOnly};
        var status=SecKeyChain.Update(query,updated);
        if(status==SecStatusCode.ItemNotFound){using var entry=Query();entry.ValueData=updated.ValueData;entry.Accessible=updated.Accessible;status=SecKeyChain.Add(entry);}
        if(status!=SecStatusCode.Success)throw new IOException("Could not save Steam session in Keychain: "+status);
    }
    internal static void Delete(){using var query=Query();var status=SecKeyChain.Remove(query);if(status is not (SecStatusCode.Success or SecStatusCode.ItemNotFound))throw new IOException("Could not remove Steam session from Keychain: "+status);}
}
