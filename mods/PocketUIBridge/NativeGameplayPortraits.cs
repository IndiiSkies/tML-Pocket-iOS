using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using Terraria;
using Terraria.IO;
using Terraria.UI;

public sealed partial class PocketUIBridge
{
    sealed class PortraitRect {public int x,y,width,height;public Rectangle Rectangle {get{return new Rectangle(x,y,width,height);}}}
    sealed class PortraitRegion {public string id;public PortraitRect card,picture;public bool selected;}
    sealed class PortraitLayout {public string session,selectionId;public long revision;public int width,height;public float scale;public PortraitRect clip;public PortraitRegion[] portraits;}
    readonly Dictionary<string,Texture2D> portraitArt=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
    RasterizerState portraitClip;
    PortraitLayout portraitLayout;
    DateTime portraitLayoutTime;
    bool nativePortraitsReady,portraitSurfaceActive;
    Texture2D PortraitTexture(string name)
    {
        Texture2D texture;if(portraitArt.TryGetValue(name,out texture))return texture;
        using(var reader=new BinaryReader(File.OpenRead(Path.Combine(root,"ui-art","MenuChrome",name+".rawimg")))){
            if(reader.ReadInt32()!=1)throw new InvalidDataException("Native recipe version");
            int w=reader.ReadInt32(),h=reader.ReadInt32();
            if(w<=0||h<=0||w>512||h>512||reader.BaseStream.Length!=12L+w*h*4L)throw new InvalidDataException("Native recipe dimensions");
            var colors=new Color[w*h];for(int i=0;i<colors.Length;i++)colors[i]=new Color(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
            texture=new Texture2D(Main.instance.GraphicsDevice,w,h);texture.SetData(colors);portraitArt[name]=texture;return texture;
        }
    }
    static bool ValidPortraitRect(PortraitRect r,int w,int h)
    {return r!=null&&r.width>0&&r.height>0&&r.width<=w*2&&r.height<=h*2&&r.x>=-w&&r.x<=w*2&&r.y>=-h&&r.y<=h*2;}
    void ReadPortraitLayout()
    {
        string path=Path.Combine(root,"ui-portraits.json");
        if(!File.Exists(path))return;
        DateTime stamp=File.GetLastWriteTimeUtc(path);if(stamp==portraitLayoutTime)return;
        if(new FileInfo(path).Length>64*1024)return;
        var layout=JsonConvert.DeserializeObject<PortraitLayout>(File.ReadAllText(path));
        if(layout==null||layout.session!=uiSession||layout.selectionId!=selectionGeneration.ToString(System.Globalization.CultureInfo.InvariantCulture)||layout.revision<=0||layout.width<16||layout.height<16||layout.width>8192||layout.height>8192||float.IsNaN(layout.scale)||float.IsInfinity(layout.scale)||layout.scale<=0||layout.scale>16||layout.portraits==null||layout.portraits.Length>32||!ValidPortraitRect(layout.clip,layout.width,layout.height))return;
        foreach(var region in layout.portraits)if(region==null||!ValidPortraitRect(region.card,layout.width,layout.height)||!ValidPortraitRect(region.picture,layout.width,layout.height)||!selectionItems.ContainsKey(region.id??""))return;
        portraitLayout=layout;portraitLayoutTime=stamp;nativePortraitsReady=false;
    }
    static Rectangle PortraitMap(PortraitRect r,Viewport view,int width,int height)
    {
        float sx=view.Width/(float)width,sy=view.Height/(float)height;
        return new Rectangle(view.X+(int)(r.x*sx),view.Y+(int)(r.y*sy),Math.Max(1,(int)(r.width*sx)),Math.Max(1,(int)(r.height*sy)));
    }
    // MobileMenuFrame.DrawTexture with the source's independent X/Y corners.
    void PortraitNine(Texture2D texture,Rectangle r,float scale)
    {
        int cx=Math.Min(20,texture.Width/2),cy=Math.Min(20,texture.Height/2);
        int ex=Math.Min(Math.Max(1,(int)Math.Round(cx*scale)),r.Width/2),ey=Math.Min(Math.Max(1,(int)Math.Round(cy*scale)),r.Height/2);
        int[] sx={0,cx,texture.Width-cx,texture.Width},sy={0,cy,texture.Height-cy,texture.Height};
        int[] dx={r.Left,r.Left+ex,r.Right-ex,r.Right},dy={r.Top,r.Top+ey,r.Bottom-ey,r.Bottom};
        for(int y=0;y<3;y++)for(int x=0;x<3;x++)if(dx[x+1]>dx[x]&&dy[y+1]>dy[y]&&sx[x+1]>sx[x]&&sy[y+1]>sy[y])Main.spriteBatch.Draw(texture,new Rectangle(dx[x],dy[y],dx[x+1]-dx[x],dy[y+1]-dy[y]),new Rectangle(sx[x],sy[y],sx[x+1]-sx[x],sy[y+1]-sy[y]),Color.White);
    }
    void DrawNativePortraits()
    {
        if(!IsNativeSelection||selectionFallback||!nativeUiOwned)return;
        try{ReadPortraitLayout();}catch(IOException){return;}catch(JsonException){return;}
        var layout=portraitLayout;if(layout==null||layout.selectionId!=selectionGeneration.ToString(System.Globalization.CultureInfo.InvariantCulture))return;
        var device=Main.instance.GraphicsDevice;var view=device.Viewport;var previous=device.ScissorRectangle;var oldRasterizer=device.RasterizerState;var oldBlend=device.BlendState;var oldDepth=device.DepthStencilState;var oldSampler=device.SamplerStates[0];
        if(portraitClip==null)portraitClip=new RasterizerState{ScissorTestEnable=true,CullMode=CullMode.None};
        bool begun=false;
        try{
            float scale=layout.scale*Math.Min(view.Width/(float)layout.width,view.Height/(float)layout.height);
            foreach(var region in layout.portraits){
                UIElement item;if(!selectionItems.TryGetValue(region.id,out item))continue;
                Rectangle picture=PortraitMap(region.picture,view,layout.width,layout.height),card=PortraitMap(region.card,view,layout.width,layout.height);
                var clip=Rectangle.Intersect(Rectangle.Intersect(picture,PortraitMap(layout.clip,view,layout.width,layout.height)),view.Bounds);
                if(clip.Width<=0||clip.Height<=0)continue;
                device.ScissorRectangle=clip;
                Main.spriteBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,portraitClip);begun=true;
                PortraitNine(PortraitTexture(region.selected?"SelectionSelected":"SelectionNormal"),card,scale);
                var player=SelectionData(item) as PlayerFileData;
                if(player!=null){
                    PortraitNine(PortraitTexture("PreviewFrame"),picture,scale);
                    Main.spriteBatch.End();begun=false;
                    // 1.3's UICharacter has no scale/animation constructor. Use
                    // its real DrawPlayer operation with the source portrait
                    // scale/foot anchor; the actual character/mod layers stay
                    // in Terraria. No GPU snapshot is exported to the host VM.
                    float previewScale=1.4f*scale;
                    float offset=(previewScale-1f)*player.Player.height*.5f;
                    Vector2 origin=new Vector2(picture.Center.X-player.Player.width*previewScale*.5f,picture.Top+offset+picture.Height*.5f-player.Player.height*previewScale*.5f);
                    Matrix transform=Matrix.CreateScale(previewScale)*Matrix.CreateTranslation(origin.X,origin.Y,0);
                    Main.spriteBatch.Begin(SpriteSortMode.Immediate,BlendState.AlphaBlend,SamplerState.PointClamp,DepthStencilState.None,portraitClip,null,transform);begun=true;
                    var held=player.Player.inventory[player.Player.selectedItem];player.Player.inventory[player.Player.selectedItem]=new Item();
                    try{Main.instance.DrawPlayer(player.Player,Main.screenPosition,0,Vector2.Zero,0);}finally{player.Player.inventory[player.Player.selectedItem]=held;}
                }else{
                    var method=item.GetType().GetMethod("GetIcon",UiHidden);
                    var texture=method==null?null:method.Invoke(item,null) as Texture2D;
                    if(texture!=null){float fit=Math.Min(picture.Width/(float)texture.Width,picture.Height/(float)texture.Height);Main.spriteBatch.Draw(texture,picture.Center.ToVector2(),null,Color.White,0,new Vector2(texture.Width,texture.Height)*.5f,fit,SpriteEffects.None,0);}
                }
                Main.spriteBatch.End();begun=false;
            }
            if(!nativePortraitsReady){
                File.WriteAllText(Path.Combine(root,"ui-portraits-ready.tmp"),uiSession+"|"+layout.revision.ToString(System.Globalization.CultureInfo.InvariantCulture));
                string target=Path.Combine(root,"ui-portraits-ready");if(File.Exists(target))File.Delete(target);File.Move(Path.Combine(root,"ui-portraits-ready.tmp"),target);nativePortraitsReady=true;portraitSurfaceActive=true;
            }
        }catch(Exception ex){selectionFallback=true;uiError=ex.GetBaseException().Message;}
        finally{if(begun)Main.spriteBatch.End();device.ScissorRectangle=previous;device.RasterizerState=oldRasterizer;device.BlendState=oldBlend;device.DepthStencilState=oldDepth;device.SamplerStates[0]=oldSampler;}
    }
    void DisposeNativePortraits(){foreach(var texture in portraitArt.Values)texture.Dispose();portraitArt.Clear();if(portraitClip!=null)portraitClip.Dispose();portraitClip=null;}
}
