using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MobileJoystick;
using Newtonsoft.Json;
using Terraria;

public sealed partial class PocketUIBridge {
    sealed class EditorIcon {public string action,texture;public PortraitRect rect,row;public float centerX,centerY,size;}
    sealed class EditorPreviewPacket {
        public EditorIcon[] icons;
        public string session,selected;
        public int width,height,mode;
        public float scale,x,y,pressX,pressY;
        public bool down,blocked,editing,background=true,hud=true;
        public MobileCustomPreset preset;
        public PortraitRect panel;
    }
    EditorPreviewPacket editorPreview;
    DateTime editorPreviewStamp;
    SpriteBatch editorPreviewBatch;
    bool sourceControlsArtworkLoaded;
    void ReadEditorPreview() {
        var path=Path.Combine(root,"ui-editor-preview.json");
        if(!File.Exists(path)||DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(2)) {editorPreview=null;return;}
        var stamp=File.GetLastWriteTimeUtc(path);if(stamp==editorPreviewStamp)return;
        if(new FileInfo(path).Length>1024*1024)return;
        var value=JsonConvert.DeserializeObject<EditorPreviewPacket>(File.ReadAllText(path));
        if(value==null||value.session!=uiSession||value.width<16||value.height<16||value.width>8192||value.height>8192||value.mode<0||value.mode>2||value.scale<=0||value.scale>16||!LegacyNumbers.IsFinite(value.scale)||!LegacyNumbers.IsFinite(value.x)||!LegacyNumbers.IsFinite(value.y)||!LegacyNumbers.IsFinite(value.pressX)||!LegacyNumbers.IsFinite(value.pressY)||!ValidPortraitRect(value.panel,value.width,value.height)||value.preset==null||value.preset.Controls==null||value.preset.Controls.Count>256)return;
        MobileCustomControls.Validate(value.preset);editorPreview=value;editorPreviewStamp=stamp;
    }
    void DrawEditorPreview() {
        if(uiPage!="touch-editor"||!nativeUiOwned||System.Diagnostics.Stopwatch.GetTimestamp()>=nativeUiExpires)return;
        try {ReadEditorPreview();}catch(IOException){return;}catch(JsonException){return;}catch(ArgumentException){return;}
        var p=editorPreview;if(p==null)return;
        Main.LocalPlayer.mouseInterface=true;Main.LocalPlayer.controlUseItem=Main.LocalPlayer.controlUseTile=false;
        if(!sourceControlsArtworkLoaded&&SourceArtworkReady){DefaultControlTextures.Load();sourceControlsArtworkLoaded=true;}
        var device=Main.instance.GraphicsDevice;var view=device.Viewport;
        var blend=device.BlendState;var raster=device.RasterizerState;var depth=device.DepthStencilState;var sampler=device.SamplerStates[0];
        if(editorPreviewBatch==null)editorPreviewBatch=new SpriteBatch(device);
        var config=MobileJoystickConfig.Instance;var old=config.ControlLayout;var oldBatch=Main.spriteBatch;float oldInventoryScale=Main.inventoryScale;bool oldInventoryUsed=inventoryUsed;
        bool begun=false;
        try {
            config.ControlLayout=(MobileControlLayoutMode)p.mode;Main.spriteBatch=editorPreviewBatch;
            editorPreviewBatch.Begin(SpriteSortMode.Deferred,BlendState.AlphaBlend,SamplerState.LinearClamp,DepthStencilState.None,RasterizerState.CullNone,null,Matrix.CreateScale(view.Width/(float)p.width,view.Height/(float)p.height,1));begun=true;

            if(p.hud)DrawSourceHotbarLayout(p.width,p.height,true);
            new SourceEditorPreview {width=p.width,height=p.height,down=p.down,editorInputBlocked=p.blocked,presetPickerOpen=p.blocked,pressPosition=new Vector2(p.pressX,p.pressY),pointer=new Vector2(p.x,p.y),touchEditorPanel=new Rectangle(p.panel.x,p.panel.y,p.panel.width,p.panel.height),selectedControlId=p.selected,touchEditorView=p.editing?SourceEditorPreview.TouchEditorView.Edit:SourceEditorPreview.TouchEditorView.Overview,layout=new SourceEditorPreview.Layout{Scale=p.scale}}.Draw(editorPreviewBatch,p.preset);
            if(p.icons!=null&&p.icons.Length<=32)foreach(var icon in p.icons) {
                MobileControlAction action;if(icon==null||!System.Enum.TryParse(icon.action,out action)||!System.Enum.IsDefined(typeof(MobileControlAction),action)||!ValidPortraitRect(icon.rect,p.width,p.height)||!ValidPortraitRect(icon.row,p.width,p.height)||!LegacyNumbers.IsFinite(icon.centerX)||!LegacyNumbers.IsFinite(icon.centerY)||!LegacyNumbers.IsFinite(icon.size)||icon.size<=0||icon.size>512)continue;
                var r=icon.rect;var row=icon.row;string texture="EditorButton";foreach(var name in new[]{"EditorPressed","EditorSelected","EditorActionGreen","EditorActionUnbound","EditorActionTeal","EditorButton"})if(icon.texture=="MobileMenu/"+name){texture=name;break;}
                MobileMenuFrame.Draw(editorPreviewBatch,UiTextureAssets.Request("MobileMenu/"+texture).Value,new Rectangle(row.x,row.y,row.width,row.height),Color.White,p.scale,8,new Color(185,185,215));
                var center=new Vector2(icon.centerX,icon.centerY);
                if(!MobileControlArtwork.DrawActionIcon(editorPreviewBatch,action,center,icon.size,Color.White))NativeControlTheme.Legacy(editorPreviewBatch,MobileJoystickLayout.GetDefaultTexture(action),center,r.width,Color.White);
            }
        } finally {if(begun)editorPreviewBatch.End();Main.spriteBatch=oldBatch;Main.inventoryScale=oldInventoryScale;inventoryUsed=oldInventoryUsed;config.ControlLayout=old;device.BlendState=blend;device.RasterizerState=raster;device.DepthStencilState=depth;device.SamplerStates[0]=sampler;}
    }
    void DisposeEditorPreview(){editorPreviewBatch?.Dispose();editorPreviewBatch=null;editorPreview=null;NativeControlTheme.Unload();DefaultControlTextures.Unload();sourceControlsArtworkLoaded=false;}
}
