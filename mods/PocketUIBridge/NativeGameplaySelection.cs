using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.IO;
using Terraria.UI;
using Terraria.GameContent.UI.Elements;
using Terraria.GameContent.UI.States;
using Terraria.Localization;

public sealed partial class PocketUIBridge
{
    sealed class NativeSelectionEntry
    {
        public string id,name,difficulty,extra,worldSize,previewAsset;
        public bool favorite;
        public int life,mana;
        public object difficultyColor;
    }
    const BindingFlags UiHidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    UIState selectionOwner;
    bool selectionFallback;
    long selectionGeneration,selectionItemCounter,selectionHandoffUntil;
    readonly Dictionary<UIElement,string> selectionIds=new Dictionary<UIElement,string>();
    readonly Dictionary<string,UIElement> selectionItems=new Dictionary<string,UIElement>(StringComparer.Ordinal);
    static FieldInfo SelectionListField(Type type)=>type.GetField(type==typeof(UICharacterSelect)?"_playerList":"_worldList",UiHidden);
    bool IsNativeSelection {get{return Main.gameMenu && Main.menuMode==888 && Main.MenuUI!=null && (Main.MenuUI.CurrentState is UICharacterSelect || Main.MenuUI.CurrentState is UIWorldSelect);}}
    void PrepareNativeSelection()
    {
        if(!enabled || uiSession==null)return;
        // 1.3 keeps the same engine-owned select states but does not consistently
        // enter them through menuMode 1/6. Activate the existing state, not a new
        // save-file model or a replacement Play/Delete implementation.
        if(Main.gameMenu && (Main.menuMode==1 || Main.menuMode==6)){
            string fieldName=Main.menuMode==1?"_characterSelectMenu":"_worldSelectMenu";
            var cached=typeof(Main).GetField(fieldName,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
            UIState owner=cached==null?null:cached.GetValue(null) as UIState;
            if(owner==null)owner=Main.menuMode==1?(UIState)new UICharacterSelect():new UIWorldSelect();
            Main.MenuUI.SetState(owner);Main.menuMode=888;
        }
        if(!IsNativeSelection){selectionOwner=null;selectionIds.Clear();selectionItems.Clear();return;}
        if(!ReferenceEquals(selectionOwner,Main.MenuUI.CurrentState)){
            selectionOwner=Main.MenuUI.CurrentState;selectionGeneration++;selectionItemCounter=0;
            selectionHandoffUntil=System.Diagnostics.Stopwatch.GetTimestamp()+2*System.Diagnostics.Stopwatch.Frequency;
            selectionFallback=false;selectionIds.Clear();selectionItems.Clear();portraitLayout=null;nativePortraitsReady=false;portraitSurfaceActive=false;portraitLayoutTime=default(DateTime);
        }
    }
    List<UIElement> CurrentSelectionItems()
    {
        if(selectionOwner==null)return new List<UIElement>();
        var field=SelectionListField(selectionOwner.GetType());
        var list=field==null?null:field.GetValue(selectionOwner) as UIList;
        if(list==null){selectionFallback=true;return new List<UIElement>();}
        var itemsField=typeof(UIList).GetField("_items",UiHidden);
        var elements=itemsField==null?null:itemsField.GetValue(list) as IEnumerable<UIElement>;
        if(elements==null){selectionFallback=true;return new List<UIElement>();}
        var items=elements.Where(x=>x is UICharacterListItem || x is UIWorldListItem).ToList();
        selectionItems.Clear();
        foreach(var item in items){string id;if(!selectionIds.TryGetValue(item,out id))selectionIds[item]=id=selectionGeneration+":"+(++selectionItemCounter);selectionItems[id]=item;}
        foreach(var item in selectionIds.Keys.Where(x=>!items.Contains(x)).ToArray())selectionIds.Remove(item);
        return items;
    }
    static FileData SelectionData(UIElement item)
    {
        var field=item.GetType().GetField("_data",UiHidden);
        return field==null?null:field.GetValue(item) as FileData;
    }
    List<NativeSelectionEntry> NativeSelectionEntries()
    {
        var entries=new List<NativeSelectionEntry>();
        foreach(var item in CurrentSelectionItems()){
            FileData data=SelectionData(item);if(data==null){selectionFallback=true;continue;}
            var player=data as PlayerFileData;var world=data as WorldFileData;
            if((player!=null && player.Player==null)||(player==null && world==null)){selectionFallback=true;continue;}
            string difficulty,extra;int life=0,mana=0;
            if(player!=null){
                life=player.Player.statLifeMax;mana=player.Player.statManaMax;
                difficulty=Language.GetTextValue(player.Player.difficulty==1?"UI.Mediumcore":player.Player.difficulty==2?"UI.Hardcore":"UI.Softcore");
                TimeSpan played=player.GetPlayTime();extra=string.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}",(int)played.TotalHours,played.Minutes,played.Seconds);
            }else{difficulty=Language.GetTextValue(world.IsExpertMode?"UI.Expert":"UI.Normal");extra=world.CreationTime.ToString("d",Language.ActiveCulture.CultureInfo);}
            entries.Add(new NativeSelectionEntry{id=selectionIds[item],name=data.Name,favorite=data.IsFavorite,life=life,mana=mana,difficulty=difficulty,
                difficultyColor=new{r=255,g=255,b=255,a=255},extra=extra,worldSize=world==null?"":world.WorldSizeName,previewAsset="BridgePreview/"+selectionIds[item]});
        }
        return entries;
    }
    void InvokeSelection(object target,string method,UIElement element)
    {
        var callback=target.GetType().GetMethod(method,UiHidden,null,new[]{typeof(UIMouseEvent),typeof(UIElement)},null);
        if(callback==null){selectionFallback=true;return;}
        callback.Invoke(target,new object[]{new UIMouseEvent(element,Vector2.Zero),element});
    }
    void ExecuteNativeSelection(NativeRequest request)
    {
        if(!IsNativeSelection || selectionOwner==null || selectionFallback || request.value!=(int)request.value)return;
        int action=(int)request.value;
        if(action==0){InvokeSelection(selectionOwner,"GoBackClick",selectionOwner);return;}
        if(action==1){InvokeSelection(selectionOwner,selectionOwner is UICharacterSelect?"NewCharacterClick":"NewWorldClick",selectionOwner);return;}
        CurrentSelectionItems();UIElement item;
        if(!selectionItems.TryGetValue(request.key??"",out item))return;
        FileData data=SelectionData(item);if(data==null)return;
        if(action==5 && data.IsFavorite)return;
        if(action==6){
            var children=typeof(UIElement).GetField("Elements",UiHidden).GetValue(item) as IEnumerable<UIElement>;
            var button=(children??Enumerable.Empty<UIElement>()).OfType<UIImageButton>().FirstOrDefault(b=>{SnapPoint snap;return b.GetSnapPoint(out snap)&&snap.Name=="Favorite";});
            if(button!=null)InvokeSelection(item,"FavoriteButtonClick",button);
            return;
        }
        if(action==8 && data is WorldFileData && ((WorldFileData)data).WorldGeneratorVersion==0)return;
        if(action==4 || action==5 || action==7 || action==8)InvokeSelection(item,action==4?"PlayGame":action==5?"DeleteButtonClick":action==7?"RenameButtonClick":"SeedButtonClick",item);
    }
}
