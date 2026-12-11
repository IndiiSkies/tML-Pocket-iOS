using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MobileJoystick;
using Newtonsoft.Json;
using Terraria;

public sealed partial class PocketUIBridge {
    sealed class InterfacePreviewPacket {
        public string session,page="InventoryItems";
        public int width,height;
        public bool inventory,external,pause,background=true;
        public MobileInterfaceLayoutProfile profile;
    }
    sealed class InterfaceElementPacket {public string id,material;public PortraitRect bounds;}
    InterfacePreviewPacket interfacePreview;
    DateTime interfacePreviewStamp;
    bool sourceInventoryPreview;
    readonly List<InterfaceElementPacket> interfaceElements=new List<InterfaceElementPacket>();
    void RecordSourceElement(InventoryElement element,string material) {
        if(!sourceInventoryPreview||element.Id==null)return;var r=element.Bounds;
        interfaceElements.Add(new InterfaceElementPacket{id=element.Id,material=material,bounds=new PortraitRect{x=r.X,y=r.Y,width=r.Width,height=r.Height}});
    }
    bool DrawElementOverride(InventoryElement element,Color tint) {
        string uri;
        var profile=MobileMenuSystem.InterfaceLayoutDraft??MobileJoystickConfig.Instance.InterfaceLayout;
        return element.Id!=null&&profile?.InventoryElementTextures?.TryGetValue(element.Id,out uri)==true&&CustomControlTextures.Draw(Main.spriteBatch,uri,element.Bounds.Center.ToVector2(),new Vector2(element.Bounds.Width,element.Bounds.Height),tint,stretch:true);
    }
    void DrawSourceInterfacePreview() {
        if(uiPage!="interface-editor"||!nativeUiOwned||System.Diagnostics.Stopwatch.GetTimestamp()>=nativeUiExpires)return;
        var path=Path.Combine(root,"ui-interface-preview.json");
        try {
            if(!File.Exists(path)||new FileInfo(path).Length>1024*1024||DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(2))return;
            var stamp=File.GetLastWriteTimeUtc(path);
            var p=stamp==interfacePreviewStamp?interfacePreview:JsonConvert.DeserializeObject<InterfacePreviewPacket>(File.ReadAllText(path));
            if(p==null||p.session!=uiSession||p.width<16||p.height<16||p.width>8192||p.height>8192||p.profile==null)return;
            p.profile.Validate();interfacePreview=p;interfacePreviewStamp=stamp;
        }catch(IOException){return;}catch(JsonException){return;}catch(ArgumentException){return;}
        var packet=interfacePreview;
        Main.LocalPlayer.mouseInterface=true;Main.LocalPlayer.controlUseItem=Main.LocalPlayer.controlUseTile=false;var device=Main.instance.GraphicsDevice;var view=device.Viewport;
        var previousBatch=Main.spriteBatch;var blend=device.BlendState;var raster=device.RasterizerState;var depth=device.DepthStencilState;var sampler=device.SamplerStates[0];
        var oldLayout=layout;int mx=Main.mouseX,my=Main.mouseY;var oldProfile=MobileJoystickConfig.Instance.InterfaceLayout;var oldDraft=MobileMenuSystem.InterfaceLayoutDraft;float inventoryScale=Main.inventoryScale;
        bool ml=Main.mouseLeft,mr=Main.mouseRight,mlr=Main.mouseLeftRelease,mrr=Main.mouseRightRelease;var hover=Main.HoverItem;string hoverName=Main.hoverItemName;int oldSelected=selectedSlot;
        if(editorPreviewBatch==null)editorPreviewBatch=new SpriteBatch(device);
        bool begun=false;
        try {
            sourceInventoryPreview=true;interfaceElements.Clear();gestureSlots.Clear();drawingInventoryAreas.Clear();visibilityTicks.Clear();Main.mouseX=Main.mouseY=-10000;Main.mouseLeft=Main.mouseRight=Main.mouseLeftRelease=Main.mouseRightRelease=false;selectedSlot=Main.LocalPlayer.selectedItem;Main.spriteBatch=editorPreviewBatch;
            MobileMenuSystem.InterfaceLayoutDraft=packet.profile;MobileJoystickConfig.Instance.InterfaceLayout=packet.profile;
            layout=new MobileInventoryLayout(packet.width,packet.height,-1,packet.profile);
            editorPreviewBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullNone,null,Matrix.CreateScale(view.Width/(float)packet.width,view.Height/(float)packet.height,1));begun=true;
            if(!packet.inventory&&!packet.external&&!packet.pause)DrawSourceHotbarLayout(packet.width,packet.height,true);
            if(packet.inventory&&!packet.external) {
                if(packet.page=="Pvp")DrawSourcePvp();else if(packet.page=="Housing")DrawSourceHousing();else DrawSourceBag();if(packet.page=="Crafting")DrawSourceCrafting();else DrawSourceEquipment();
                for(int i=0;i<3;i++)NavigationButton(layout.LeftTab(i),i==0?"Bag":i==1?"House":"Pvp",T(i==0?"Inventory":i==1?"Housing":"Pvp"),i==(packet.page=="Pvp"?2:packet.page=="Housing"?1:0));
                for(int i=0;i<2;i++)NavigationButton(layout.RightTab(i),i==0?"Craft":"Equipment",T(i==0?"Crafting":"Equipment"),packet.page=="Crafting"?i==0:i==1);
            }
            editorPreviewBatch.End();begun=false;
            var defaults=new Dictionary<string,PortraitRect>();var safe=new Dictionary<string,PortraitRect>();
            var plain=new MobileInventoryLayout(packet.width,packet.height,-1,new MobileInterfaceLayoutProfile());
            foreach(var region in new[]{MobileInterfaceRegion.InventoryItems,MobileInterfaceRegion.CoinAmmo,MobileInterfaceRegion.Equipment,MobileInterfaceRegion.InventoryActions,MobileInterfaceRegion.Crafting,MobileInterfaceRegion.Housing,MobileInterfaceRegion.Pvp}){var r=plain.RegionBounds(region);defaults[region.ToString()]=SourceRect(r);safe[region.ToString()]=SourceRect(plain.SafeViewport);}
            var h=MobileJoystickLayout.CreateHotbarLayout(MobileJoystickConfig.Instance,packet.width,packet.height,false);
            defaults["Hotbar"]=SourceRect(Rectangle.Union(Rectangle.Union(h.InventoryButton,h.SettingsButton),Rectangle.Union(h.GetSlot(0),h.GetSlot(9))));
            float controlScale=MobileJoystickLayout.GetControlScale(MobileJoystickConfig.Instance,packet.width,packet.height);int inset=System.Math.Max(4,(int)(MobileJoystickConfig.Instance.EdgePadding*controlScale*.5f));safe["Hotbar"]=SourceRect(new Rectangle(inset,4,System.Math.Max(1,packet.width-2*inset),System.Math.Max(1,packet.height-8)));
            var output=new {session=uiSession,width=packet.width,height=packet.height,elements=interfaceElements,defaults,safe};
            var target=Path.Combine(root,"ui-interface-elements.json");var temporary=target+".tmp";
            File.WriteAllText(temporary,JsonConvert.SerializeObject(output));if(File.Exists(target))File.Delete(target);File.Move(temporary,target);
        }finally {
            if(begun)editorPreviewBatch.End();sourceInventoryPreview=false;Main.spriteBatch=previousBatch;Main.mouseX=mx;Main.mouseY=my;Main.inventoryScale=inventoryScale;Main.mouseLeft=ml;Main.mouseRight=mr;Main.mouseLeftRelease=mlr;Main.mouseRightRelease=mrr;Main.HoverItem=hover;Main.hoverItemName=hoverName;selectedSlot=oldSelected;layout=oldLayout;MobileJoystickConfig.Instance.InterfaceLayout=oldProfile;MobileMenuSystem.InterfaceLayoutDraft=oldDraft;
            device.BlendState=blend;device.RasterizerState=raster;device.DepthStencilState=depth;device.SamplerStates[0]=sampler;
        }
    }
    static PortraitRect SourceRect(Rectangle r)=>new PortraitRect{x=r.X,y=r.Y,width=r.Width,height=r.Height};
    sealed class InterfaceCommit {public string session;public MobileInterfaceLayoutProfile profile;}
    bool CommitSourceInterface() {
        var path=Path.Combine(root,"ui-interface.pending.json");if(!File.Exists(path)||new FileInfo(path).Length>1024*1024)return false;
        var commit=JsonConvert.DeserializeObject<InterfaceCommit>(File.ReadAllText(path));if(commit?.session!=uiSession||commit.profile==null)return false;
        commit.profile.Validate();var final=Path.Combine(root,"ui-interface.json");var temporary=final+".tmp";
        File.WriteAllText(temporary,JsonConvert.SerializeObject(commit.profile));if(File.Exists(final))File.Replace(temporary,final,null);else File.Move(temporary,final);
        MobileJoystickConfig.Instance.InterfaceLayout=commit.profile;File.Delete(path);return true;
    }
}
