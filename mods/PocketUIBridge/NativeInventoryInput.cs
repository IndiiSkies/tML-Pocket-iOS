using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.UI;

public sealed partial class PocketUIBridge {
    struct SourceInventorySlot {
        internal Item[] Items;internal int Context,Index;internal Rectangle Bounds;internal bool Locked;
        internal Item Item=>Items[Index];
        internal bool SameSlot(SourceInventorySlot other)=>ReferenceEquals(Items,other.Items)&&Index==other.Index;
    }
    readonly List<SourceInventorySlot> gestureSlots=new List<SourceInventorySlot>();
    SourceInventorySlot? dragSource,lastTappedSlot;
    Item dragItem,lastTappedItem;
    int dragStack,dragType,dragPrefix;
    Vector2 pointer,dragStart,pointerReleasePosition;
    Vector2? pendingTouchPress;
    bool sourceWorldUse;
    readonly List<Rectangle> visibleInventoryAreas=new List<Rectangle>(),drawingInventoryAreas=new List<Rectangle>();
    internal static PocketUIBridge SourceInstance;
    internal static bool SourceWorldUse=>SourceInstance!=null&&SourceInstance.sourceWorldUse;
    long inventoryPointerSequence,lastItemTapMs;
    ulong dragStartedAt;
    string inventoryFinger;
    bool pointerDown,pointerPressed,pointerReleased,dragging;
    static long InventoryMilliseconds=>(long)(Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency));
    static ulong InventoryUiTick=>(ulong)(Stopwatch.GetTimestamp()*(60.0/Stopwatch.Frequency));
    bool sourceSelectedUse;
    internal static bool TakeSourceSelectedUse(){var source=SourceInstance;if(source==null||!source.sourceSelectedUse)return false;source.sourceSelectedUse=false;return true;}
    void PublishInventoryOwner(bool active) {
        string value=uiSession+"|"+(active?"1":"0"),path=Path.Combine(root,"ui-inventory");
        if(!File.Exists(path)||File.ReadAllText(path)!=value||DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(.5)) {
            File.WriteAllText(path+".tmp",value);if(File.Exists(path))File.Delete(path);File.Move(path+".tmp",path);
        }
        if(!active){CaptureInventoryMouse(false,false,0,0);inventoryFinger=null;pointerDown=pointerPressed=pointerReleased=sourceWorldUse=false;dragSource=null;dragging=false;pendingTouchPress=null;
            var queue=Path.Combine(root,"ui-inventory-input");if(Directory.Exists(queue))foreach(var file in Directory.GetFiles(queue,"*.txt").Take(64))File.Delete(file);
        }
    }
    bool inventoryMouseWasDown,inventoryMouseDown,inventoryMousePressed,inventoryMouseReleased;
    Vector2 inventoryMousePosition,inventoryMousePress;
    void CaptureInventoryMouse(bool active,bool down,float x,float y) {
        if(!active){inventoryMouseWasDown=inventoryMouseDown=inventoryMousePressed=inventoryMouseReleased=false;return;}
        inventoryMousePosition=new Vector2(x,y);
        if(down&&!inventoryMouseWasDown){inventoryMousePressed=true;inventoryMousePress=inventoryMousePosition;}
        if(!down&&inventoryMouseWasDown)inventoryMouseReleased=true;
        inventoryMouseDown=inventoryMouseWasDown=down;
    }
    void ReadInventoryMouse() {
        // Simulator/desktop pointers bypass UIKit's direct-touch connector. Feed
        // their retained edges into the same source gesture and ItemSlot path.
        if(inventoryFinger==null&&inventoryMousePressed){inventoryFinger="mouse";pointerPressed=true;pendingTouchPress=inventoryMousePress;dragStart=inventoryMousePress;sourceWorldUse=Main.mouseItem.type<=0&&!visibleInventoryAreas.Any(r=>r.Contains((int)inventoryMousePress.X,(int)inventoryMousePress.Y));}
        if(inventoryFinger=="mouse") {
            pointer=inventoryMousePosition;pointerDown=inventoryMouseDown;
            if(inventoryMouseReleased){pointerReleased=true;pointerReleasePosition=pointer;inventoryFinger=null;sourceWorldUse=false;}
        }
        inventoryMousePressed=inventoryMouseReleased=false;
    }
    void ReadInventoryPointer() {
        pointerPressed=pointerReleased=false;
        string queue=Path.Combine(root,"ui-inventory-input");if(!Directory.Exists(queue)){ReadInventoryMouse();return;}
        foreach(string path in Directory.GetFiles(queue,"*.txt").OrderBy(p=>p,StringComparer.Ordinal).Take(64)) {
            try {
                if(new FileInfo(path).Length>256||DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(2))continue;
                var f=File.ReadAllText(path).Split('|');long sequence;float x,y;
                if(f.Length!=7||f[0]!=uiSession||!long.TryParse(f[1],out sequence)||sequence<=inventoryPointerSequence||!float.TryParse(f[4],NumberStyles.Float,CultureInfo.InvariantCulture,out x)||!float.TryParse(f[5],NumberStyles.Float,CultureInfo.InvariantCulture,out y)||float.IsNaN(x)||float.IsInfinity(x)||float.IsNaN(y)||float.IsInfinity(y)||x<0||x>1||y<0||y>1)continue;
                inventoryPointerSequence=sequence;
                string finger=f[2],phase=f[3];
                if(phase=="down"&&inventoryFinger==null){inventoryFinger=finger;pointerDown=true;pointerPressed=true;pointer=new Vector2(x*Main.screenWidth,y*Main.screenHeight);dragStart=pointer;pendingTouchPress=pointer;sourceWorldUse=Main.mouseItem.type<=0&&!visibleInventoryAreas.Any(area=>area.Contains((int)pointer.X,(int)pointer.Y));}
                else if(finger==inventoryFinger){
                    pointer=new Vector2(x*Main.screenWidth,y*Main.screenHeight);
                    if(phase=="up"){pointerDown=false;pointerReleased=true;pointerReleasePosition=pointer;inventoryFinger=null;sourceWorldUse=false;}
                    else if(phase=="cancel"){pointerDown=pointerPressed=pointerReleased=false;inventoryFinger=null;dragSource=null;dragging=false;sourceWorldUse=false;}
                }
            } finally {File.Delete(path);}
        }
        ReadInventoryMouse();
    }
    void BeginSourceInventoryGesture() {
        gestureSlots.Clear();drawingInventoryAreas.Clear();
        if(dragSource.HasValue&&(!ReferenceEquals(dragSource.Value.Item,dragItem)||dragItem.stack!=dragStack||dragItem.type!=dragType||dragItem.prefix!=dragPrefix)){dragSource=null;dragging=false;sourceWorldUse=false;}
        if(pointerDown||pointerReleased)UpdateSourceDragDistance(pointerReleased?pointerReleasePosition:pointer);
    }
    void UpdateSourceDragDistance(Vector2 position) {
        if(dragging||!dragSource.HasValue||Vector2.DistanceSquared(position,dragStart)<64*layout.Scale*layout.Scale)return;
        dragging=true;lastTappedSlot=null;
    }
    void BeginSourceInventoryDrag(SourceInventorySlot source) {
        if(source.Item.type<=0){lastTappedSlot=null;return;}
        dragSource=source;dragItem=source.Item;dragStack=source.Item.stack;dragType=source.Item.type;dragPrefix=source.Item.prefix;
        dragStart=pointer;dragStartedAt=InventoryUiTick;dragging=false;
    }
    void SourceCursorClick(SourceInventorySlot slot) {
        bool left=Main.mouseLeft,release=Main.mouseLeftRelease;int cursor=Main.cursorOverride;
        try{Main.mouseLeft=Main.mouseLeftRelease=true;Main.cursorOverride=0;ItemSlot.LeftClick(slot.Items,slot.Context,slot.Index);Recipe.FindRecipes();}
        finally{Main.mouseLeft=left;Main.mouseLeftRelease=release;Main.cursorOverride=cursor;}
    }
    void CommitSourceInventoryDrag(SourceInventorySlot target) {
        var source=dragSource.Value;
        if(source.SameSlot(target)||Main.mouseItem.type>0||Main.LocalPlayer.itemAnimation!=0||Main.LocalPlayer.itemTime!=0)return;
        if(ItemSlot.PickItemMovementAction(target.Items,target.Context,target.Index,source.Item)<0)return;
        if(target.Item.type>0&&target.Item.type!=source.Item.type&&(source.Locked||ItemSlot.PickItemMovementAction(source.Items,source.Context,source.Index,target.Item)<0))return;
        bool left=Main.mouseLeft,release=Main.mouseLeftRelease;int cursor=Main.cursorOverride;
        try {
            Main.mouseLeft=Main.mouseLeftRelease=true;Main.cursorOverride=0;
            ItemSlot.LeftClick(source.Items,source.Context,source.Index);if(Main.mouseItem.type<=0)return;
            ItemSlot.LeftClick(target.Items,target.Context,target.Index);
            if(Main.mouseItem.type>0)ItemSlot.LeftClick(source.Items,source.Context,source.Index);
            if(ReferenceEquals(target.Items,Main.LocalPlayer.inventory)&&target.Index<50){selectedSlot=target.Index;Main.LocalPlayer.selectedItem=target.Index;}
            Recipe.FindRecipes();
        } finally {Main.mouseLeft=left;Main.mouseLeftRelease=release;Main.cursorOverride=cursor;}
    }
    void FinishSourceInventoryGesture() {
        if(!dragSource.HasValue)return;
        if(dragging&&pointerDown){var preview=dragItem.Clone();float old=Main.inventoryScale;Main.inventoryScale=layout.At(0,0).Width/52f;try{ItemSlot.Draw(Main.spriteBatch,ref preview,ItemSlot.Context.ChatItem,pointer-new Vector2(layout.At(0,0).Width/2f),Color.White);}finally{Main.inventoryScale=old;}}
        if(!pointerReleased)return;
        UpdateSourceDragDistance(pointerReleasePosition);var held=dragSource.Value;Point drop=new Point((int)pointerReleasePosition.X,(int)pointerReleasePosition.Y);
        if(!dragging&&Main.mouseItem.type<=0) {
            bool shortTap=InventoryUiTick-dragStartedAt<24;
            bool same=lastTappedSlot.HasValue&&held.SameSlot(lastTappedSlot.Value)&&held.Context==lastTappedSlot.Value.Context&&ReferenceEquals(lastTappedItem,held.Item);
            bool doubleTap=shortTap&&same&&InventoryMilliseconds-lastItemTapMs<=300;
            lastTappedSlot=null;lastTappedItem=null;
            foreach(var slot in gestureSlots)if(!slot.Locked&&held.SameSlot(slot)&&slot.Bounds.Contains(drop)) {
                if(doubleTap)SourceCursorClick(slot);
                else if(shortTap){lastTappedSlot=slot;lastTappedItem=slot.Item;lastItemTapMs=InventoryMilliseconds;}
                break;
            }
        }
        if(dragging)foreach(var target in gestureSlots)if(target.Bounds.Contains(drop)){if(!target.Locked)CommitSourceInventoryDrag(target);break;}
        dragSource=null;dragging=false;
    }
}

public sealed class PocketInventoryPlayer : Terraria.ModLoader.ModPlayer {
    public override void SetControls() {
        if(PocketUIBridge.SourceNativeInputLive){MobileJoystick.MobileJoystickPlayer.SetControls(player);return;}
        if((PocketUIBridge.SourceWorldUse||PocketUIBridge.TakeSourceSelectedUse())&&Terraria.Main.mouseItem.type<=0&&!player.dead&&!player.noItems&&!player.CCed) { player.controlUseItem=true;player.mouseInterface=false; }
    }
}
