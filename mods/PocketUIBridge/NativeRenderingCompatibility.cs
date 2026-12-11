using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Terraria;
using ReLogic.Graphics;

namespace Terraria.GameContent {
    internal sealed class LegacyTextureRef {readonly Func<Texture2D> read;internal LegacyTextureRef(Func<Texture2D> read){this.read=read;}public Texture2D Value=>read();}
    internal sealed class LegacyItemTextures {public LegacyTextureRef this[int index]=>new LegacyTextureRef(()=>Main.itemTexture[index]);}
    internal sealed class LegacyCursorTextures {public LegacyTextureRef this[int index]=>new LegacyTextureRef(()=>Main.cursorTextures[index]);}
    internal static class TextureAssets {internal static LegacyItemTextures Item=new LegacyItemTextures();internal static LegacyCursorTextures Cursors=new LegacyCursorTextures();internal static LegacyTextureRef MagicPixel=new LegacyTextureRef(()=>Main.magicPixel);}
    internal sealed class LegacyFontRef {public DynamicSpriteFont Value=>Main.fontMouseText;}
    internal static class FontAssets {internal static LegacyFontRef MouseText=new LegacyFontRef();}
}
namespace MobileJoystick {
    internal static class LegacyAssets {
        internal static bool IsMainThread=>true; // Used only by the game-owned renderer/unload adapter.
        internal static Task RunOnMainThread(Action action){action();return Task.FromResult(0);}
        internal static void LoadItem(int type){} // XR's original texture proxies load on use.
        internal static Item GetGrapple(Player p)=>p.miscEquips[4].type>0?p.miscEquips[4]:p.inventory.FirstOrDefault(i=>i.type>0&&i.shoot>0&&i.shoot<Main.projHook.Length&&Main.projHook[i.shoot]);
    }
    internal static class LegacyCollections {
        internal static T MinBy<T,K>(this IEnumerable<T> values,Func<T,K> key)=>values.OrderBy(key).First();
        internal static bool TryAdd<K,V>(this IDictionary<K,V> values,K key,V value){if(values.ContainsKey(key))return false;values.Add(key,value);return true;}
    }
    internal static class LegacyJson {
        internal static JObject LoadStrict(JsonReader reader){if(reader.TokenType==JsonToken.None&&!reader.Read())throw new JsonReaderException("Empty JSON");return Read(reader) as JObject??throw new JsonReaderException("Expected object");}
        static JToken Read(JsonReader r){
            if(r.TokenType==JsonToken.StartObject){var obj=new JObject();var names=new HashSet<string>(StringComparer.Ordinal);while(r.Read()){if(r.TokenType==JsonToken.EndObject)return obj;if(r.TokenType==JsonToken.Comment)continue;if(r.TokenType!=JsonToken.PropertyName)throw new JsonReaderException("Expected property");string name=(string)r.Value;if(!names.Add(name))throw new JsonReaderException("Duplicate property: "+name);if(!r.Read())throw new JsonReaderException("Missing value");obj.Add(name,Read(r));}throw new JsonReaderException("Unterminated object");}
            if(r.TokenType==JsonToken.StartArray){var array=new JArray();while(r.Read()){if(r.TokenType==JsonToken.EndArray)return array;if(r.TokenType!=JsonToken.Comment)array.Add(Read(r));}throw new JsonReaderException("Unterminated array");}
            if(r.TokenType==JsonToken.Null)return JValue.CreateNull();
            if(r.TokenType==JsonToken.Integer||r.TokenType==JsonToken.Float||r.TokenType==JsonToken.String||r.TokenType==JsonToken.Boolean||r.TokenType==JsonToken.Date||r.TokenType==JsonToken.Bytes)return new JValue(r.Value);
            throw new JsonReaderException("Unsupported token");
        }
    }
    internal static class UiTextureAssets {
        internal static bool Available=>PocketUIBridge.SourceArtworkReady;
        internal static bool HasAsset(string name)=>PocketUIBridge.SourceHasTextureAsset(name);
        internal static Terraria.GameContent.LegacyTextureRef Request(string name)=>new Terraria.GameContent.LegacyTextureRef(()=>PocketUIBridge.SourceTextureAsset(name));
        internal static string ReadText(string name)=>PocketUIBridge.SourceControlManifest;
    }
    // State here belongs to editor previews. Gameplay input remains in the native
    // iOS connector; no fake player, item, or Android input service is created.
    internal static class MobileInteractionArtwork {
        internal static bool HasTarget=>false; // 1.4 interaction-target provider is absent in this runtime.
        internal static bool DrawTarget(SpriteBatch b,Vector2 c,float s,Color t)=>false;
    }
    // iOS already supplies its trackpad through SDL, the original source's
    // usingSdlMouse branch. These are only the direct-control contacts.
    internal static class MobileTrackpad {
        internal static bool Enabled=>false;internal static bool Clicked=>false;
        internal static Microsoft.Xna.Framework.Input.Touch.TouchCollection ControlContacts=>MobileTouchInput.GetState();
        internal static IReadOnlyList<MobileTouchContact> PinchContacts=>Array.Empty<MobileTouchContact>();
        internal static Vector2 ScreenPosition=>new Vector2(Main.mouseX,Main.mouseY);
        internal static void SuppressDirectPointerUntilRelease(){}
    }
    public sealed partial class MobileJoystickSystem {
        internal static void DrawItemIcon(SpriteBatch batch,Item item,Vector2 center,float maxSize,Color color){
            if(item==null||item.type<=0)return;var texture=Main.itemTexture[item.type];var frame=Main.itemAnimations[item.type]?.GetFrame(texture)??texture.Bounds;
            batch.Draw(texture,center,frame,color,0,new Vector2(frame.Width,frame.Height)/2,maxSize/System.Math.Max(frame.Width,frame.Height),SpriteEffects.None,0);
        }
    }
    internal static class CustomControlTextures {
        const string Prefix="data:image/png;base64,";
        static readonly Dictionary<string,long> used=new Dictionary<string,long>(StringComparer.Ordinal);
        static readonly Dictionary<string,Texture2D> cache=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
        internal static bool Draw(SpriteBatch batch,string uri,Vector2 center,Vector2 bounds,Color tint,float rotation=0,bool stretch=false){
            if(string.IsNullOrEmpty(uri))return false;Texture2D texture;
            if(!cache.TryGetValue(uri,out texture)){
                if(uri.Length>Prefix.Length+(128*1024+2)/3*4||!uri.StartsWith(Prefix,StringComparison.Ordinal))return false;
                if(cache.Count>=256)return false;
                try {
                    var bytes=Convert.FromBase64String(uri.Substring(Prefix.Length));
                    if(bytes.Length<33||bytes.Length>128*1024||!ValidPngHeader(bytes))return false;
                    uint w=(uint)(bytes[16]<<24|bytes[17]<<16|bytes[18]<<8|bytes[19]),h=(uint)(bytes[20]<<24|bytes[21]<<16|bytes[22]<<8|bytes[23]);
                    if(w<1||w>256||h<1||h>256)return false;
                    int width,height;byte[] pixels;
                    using(var stream=new MemoryStream(bytes,false))Texture2D.TextureDataFromStreamEXT(stream,out width,out height,out pixels);
                    if(width!=w||height!=h||pixels.Length!=width*height*4)return false;
                    // Match the original asset reader's premultiplied AlphaBlend
                    // input using decoded CPU pixels, never a GPU readback.
                    for(int i=0;i<pixels.Length;i+=4){int alpha=pixels[i+3];pixels[i]=(byte)(pixels[i]*alpha/255);pixels[i+1]=(byte)(pixels[i+1]*alpha/255);pixels[i+2]=(byte)(pixels[i+2]*alpha/255);}
                    texture=new Texture2D(Main.instance.GraphicsDevice,width,height);texture.SetData(pixels);cache[uri]=texture;
                }catch(Exception ex){MobileControlsSession.Logger.Warn("Could not decode the custom control PNG",ex);return false;}
            }
            used[uri]=System.Diagnostics.Stopwatch.GetTimestamp();
            var scale=bounds/new Vector2(texture.Width,texture.Height);if(!stretch)scale=new Vector2(System.Math.Min(scale.X,scale.Y));
            batch.Draw(texture,center,null,tint,MathHelper.ToRadians(rotation),new Vector2(texture.Width,texture.Height)*.5f,scale,SpriteEffects.None,0);return true;
        }
        internal static bool ValidPngHeader(byte[] b)=>b.Length>=33&&b[0]==137&&b[1]==80&&b[2]==78&&b[3]==71&&b[4]==13&&b[5]==10&&b[6]==26&&b[7]==10&&b[8]==0&&b[9]==0&&b[10]==0&&b[11]==13&&b[12]==73&&b[13]==72&&b[14]==68&&b[15]==82;
        internal static void Cleanup(){long before=System.Diagnostics.Stopwatch.GetTimestamp()-2*System.Diagnostics.Stopwatch.Frequency;foreach(var key in used.Where(pair=>pair.Value<before).Select(pair=>pair.Key).ToArray()){cache[key].Dispose();cache.Remove(key);used.Remove(key);}}
        internal static void Unload(){foreach(var texture in cache.Values)texture.Dispose();cache.Clear();used.Clear();}
    }
}
public sealed partial class PocketUIBridge {
    internal static bool SourceArtworkReady=>SourceInstance!=null&&File.Exists(Path.Combine(SourceInstance.root,"ui-control-textures.json"))&&File.Exists(Path.Combine(SourceInstance.root,"ui-art","version"));
    internal static string SourceControlManifest=>File.ReadAllText(Path.Combine(SourceInstance.root,"ui-control-textures.json"));
    static string SourceAssetName(string name){if(name==null)return null;if(name.StartsWith("MobileJoystick/",StringComparison.Ordinal))name=name.Substring(15);if(name.StartsWith("Assets/",StringComparison.Ordinal))name=name.Substring(7);if(name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);return name.IndexOf("..",StringComparison.Ordinal)>=0||Path.IsPathRooted(name)?null:name;}
    internal static bool SourceHasTextureAsset(string name){name=SourceAssetName(name);return name!=null&&SourceInstance!=null&&File.Exists(Path.Combine(SourceInstance.root,"ui-art",name+".rawimg"));}
    internal static Texture2D SourceTextureAsset(string name){name=SourceAssetName(name);return name==null||SourceInstance==null?null:SourceInstance.SourceLoadTexture(name);}
}
