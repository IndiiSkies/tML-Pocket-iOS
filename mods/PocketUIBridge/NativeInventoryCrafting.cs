using System;
using Math = System.Math;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Newtonsoft.Json;
using Terraria;
using Terraria.UI;
using MobileJoystick;

// MobileInventoryCrafting.cs: original recipe order, geometry, navigation,
// categories, search, selection and hold-to-craft. Only game API adapters differ.
public sealed partial class PocketUIBridge {
    bool craftingExpanded=true,craftingCategoryOpen;
    int craftingCategory=9,selectedRecipe=-1,heldCraftRecipe=-1,recipeStart;
    ulong nextLegacyCraft;
    string craftingSearch="",craftSearchRequest;
    readonly List<int> craftingRecipes=new List<int>();
    int CraftPageSize=>craftingExpanded?40:5;
    static readonly MethodInfo legacyCraft=typeof(Main).GetMethod("CraftItem",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(Recipe)},null);
    static readonly MethodInfo modernCraft=typeof(Main).GetMethod("HoverOverCraftingItemButton",BindingFlags.Static|BindingFlags.NonPublic,null,new[]{typeof(int)},null);
    static readonly string[] craftCategories={"Vanity","Furniture","Equipment","Consumables","Materials","Tools","Blocks","Other","Accessories","All","Weapons","Armor"};
    static readonly string[] craftFilterTypes={"Vanity","Furniture","MiscAccessories","Consumables","Materials","Tools","BuildingBlock",null,"Accessories",null,"Weapon","Armor"};
    readonly object[] craftFilters=new object[12];
    bool craftFiltersRead;
    bool SourceCraftCategory(Item item,int category) {
        if(category==9)return true;
        if(category==7){for(int i=0;i<12;i++)if(i!=7&&i!=9&&SourceCraftCategory(item,i))return false;return true;}
        if(!craftFiltersRead){craftFiltersRead=true;for(int i=0;i<12;i++){if(craftFilterTypes[i]==null)continue;var t=typeof(Main).Assembly.GetType("Terraria.GameContent.Creative.ItemFilters+"+craftFilterTypes[i]);if(t!=null)try{craftFilters[i]=Activator.CreateInstance(t);}catch(Exception e){SourceWarn("Craft category API unavailable",e);}}}
        var filter=craftFilters[category];if(filter!=null)return (bool)filter.GetType().GetMethod("FitsFilter").Invoke(filter,new object[]{item});
        // Legacy equivalents of upstream ItemFilters, evaluated on real items.
        switch(category){case 0:return item.vanity;case 1:return item.createTile>=0&&!Main.tileSolid[item.createTile];case 2:return item.mountType>=0||item.shoot>0&&Main.projHook[item.shoot];case 3:return item.consumable&&item.createTile<0&&item.createWall<0;case 4:return item.material;case 5:return item.pick>0||item.axe>0||item.hammer>0||item.fishingPole>0;case 6:return item.createWall>=0||item.createTile>=0&&Main.tileSolid[item.createTile];case 8:return item.accessory;case 10:return item.damage>0;case 11:return item.headSlot>=0||item.bodySlot>=0||item.legSlot>=0;default:return false;}
    }
    void RefreshSourceCrafting() {
        craftingRecipes.Clear();
        for(int i=0;i<Main.numAvailableRecipes;i++){int id=Main.availableRecipe[i];if(id<0||id>=Main.recipe.Length)continue;var item=Main.recipe[id].createItem;if(SourceCraftCategory(item,craftingCategory)&&(craftingSearch.Length==0||item.Name.IndexOf(craftingSearch,StringComparison.CurrentCultureIgnoreCase)>=0))craftingRecipes.Add(id);}
        if(!craftingRecipes.Contains(selectedRecipe))selectedRecipe=craftingRecipes.Count==0?-1:craftingRecipes[0];
        recipeStart=Math.Max(0,Math.Min(recipeStart,Math.Max(0,(craftingRecipes.Count-1)/CraftPageSize*CraftPageSize)));
    }
    void ToggleSourceCraftingSize(){craftingExpanded=!craftingExpanded;craftingCategoryOpen=false;heldCraftRecipe=-1;recipeStart=Math.Max(0,craftingRecipes.IndexOf(selectedRecipe))/CraftPageSize*CraftPageSize;}
    void CraftItemIcon(Item item,Rectangle r,Color tint) {
        float previous=Main.inventoryScale;try{Main.inventoryScale=r.Width/(float)Main.inventoryBackTexture.Width*.9f;ItemSlot.Draw(Main.spriteBatch,ref item,ItemSlot.Context.ChatItem,new Vector2(r.X+r.Width*.05f,r.Y+r.Height*.05f),tint);}finally{Main.inventoryScale=previous;}
    }
    void DrawSourceCrafting() {
        ReadSourceCraftSearch();
        if(craftingCategoryOpen&&pointerPressed&&!inventoryUsed){for(int i=0;i<12;i++)if(Click(layout.CraftCategoryButton(i,craftingExpanded))){craftingCategory=i;recipeStart=0;craftingCategoryOpen=false;break;}if(!inventoryUsed&&!layout.CraftFilterButton(craftingExpanded).Bounds.Contains(pointer.ToPoint())){craftingCategoryOpen=false;inventoryUsed=true;}}
        RefreshSourceCrafting();
        for(int cell=0;cell<CraftPageSize;cell++){
            var element=layout.Recipe(cell);Rectangle r=element;int index=recipeStart+cell;
            string material=index<craftingRecipes.Count?(craftingRecipes[index]==selectedRecipe?"SlotSelected":"SlotPurple"):"Slot";Color tint=Color.White*(index<craftingRecipes.Count?.86f:.24f);
            RecordSourceElement(element,material);if(!DrawElementOverride(element,tint))InventorySurface(r,material,tint);
            if(index>=craftingRecipes.Count){InventoryGlyph("CraftEmpty",r,Color.White*.18f,.68f);continue;}
            int id=craftingRecipes[index];Item item=Main.recipe[id].createItem;CraftItemIcon(item,r,Color.White);
            if(Hover(r)&&!craftingCategoryOpen){Main.HoverItem=item.Clone();Main.hoverItemName=item.Name;Main.LocalPlayer.mouseInterface=true;if(Click(r)){selectedRecipe=id;Main.focusRecipe=Array.IndexOf(Main.availableRecipe,id,0,Main.numAvailableRecipes);heldCraftRecipe=-1;}}
        }
        if(IconButton(layout.CraftFilterButton(craftingExpanded),"Category"+craftingCategory,T(craftCategories[craftingCategory]),craftingCategoryOpen)){craftingCategoryOpen=!craftingCategoryOpen;heldCraftRecipe=-1;}
        if(IconButton(layout.CraftSearchButton(craftingExpanded),"Search",T("Search"),craftingSearch.Length>0))OpenSourceCraftSearch();
        if(craftingSearch.Length>0){int offset=craftingExpanded?0:100;Text(craftingSearch,layout.CraftAt(126+offset,260,192,44),.7f);if(HousingTextButton(layout.CraftClearSearch(craftingExpanded),"×")){craftingSearch="";recipeStart=0;}}
        if(craftingRecipes.Count>CraftPageSize){int max=(craftingRecipes.Count-1)/CraftPageSize*CraftPageSize;if(HousingTextButton(layout.CraftPrevious,"<"))recipeStart=Math.Max(0,recipeStart-CraftPageSize);Text((recipeStart/CraftPageSize+1)+"/"+(max/CraftPageSize+1),layout.CraftAt(280,312,90,32),.65f);if(HousingTextButton(layout.CraftNext,">"))recipeStart=Math.Min(max,recipeStart+CraftPageSize);}
        if(craftingRecipes.Count==0)Text(T("NoMatchingRecipes"),layout.CraftAt(78,108,344,44),.75f);
        DrawSourceCraftAction();
        if(craftingCategoryOpen){InventorySurface(layout.CraftCategoryPanel(craftingExpanded),"Tool",Color.White);for(int i=0;i<12;i++)IconButton(layout.CraftCategoryButton(i,craftingExpanded),"Category"+i,T(craftCategories[i]));}
    }
    void DrawSourceCraftAction() {
        Rectangle r=layout.CraftAction;
        bool enabled=!sourceInventoryPreview&&Main.guideItem.type<=0&&selectedRecipe>=0&&Main.mouseItem.type<=0&&(legacyCraft!=null||modernCraft!=null)&&Main.LocalPlayer.ItemSpace(Main.recipe[selectedRecipe].createItem);
        RecordSourceElement(layout.CraftAction,"Craft");if(!DrawElementOverride(layout.CraftAction,enabled?Color.White:Color.White*.4f))InventorySurface(r,"SlotPurple",Color.White*(enabled?.86f:.3f));
        if(selectedRecipe>=0)CraftItemIcon(Main.recipe[selectedRecipe].createItem,ActionInset(r,10,4,42,42),enabled?Color.White:Color.Gray);
        Text(T("Craft"),ActionInset(r,0,42,62,20),.8f);
        if((!pointerDown&&!pointerPressed)||!Hover(r)||!enabled||craftingCategoryOpen){heldCraftRecipe=-1;return;}
        if(pointerPressed&&!inventoryUsed){heldCraftRecipe=selectedRecipe;nextLegacyCraft=0;}
        if(inventoryUsed||heldCraftRecipe!=selectedRecipe)return;
        if(modernCraft==null&&InventoryUiTick<nextLegacyCraft)return;
        inventoryUsed=true;
        // Revalidate immediately; never consume a cached/stale recipe selection.
        Recipe.FindRecipes();int available=Array.IndexOf(Main.availableRecipe,selectedRecipe,0,Main.numAvailableRecipes);if(available<0)return;Main.focusRecipe=available;
        try{
            if(modernCraft!=null){bool down=Main.mouseLeft,release=Main.mouseLeftRelease;try{Main.mouseLeft=pointerDown||pointerPressed;Main.mouseLeftRelease=pointerPressed;modernCraft.Invoke(null,new object[]{available});}finally{Main.mouseLeft=down;Main.mouseLeftRelease=release;}}else {legacyCraft.Invoke(null,new object[]{Main.recipe[selectedRecipe]});nextLegacyCraft=InventoryUiTick+(ulong)(nextLegacyCraft==0?15:Math.Max(1,Main.stackDelay));}
            if(Main.mouseItem.type>0)Main.mouseItem=Main.LocalPlayer.GetItem(Main.myPlayer,Main.mouseItem,false,false);
            Recipe.FindRecipes();
        }catch(Exception e){uiError="Crafting failed in "+typeof(Main).Assembly.FullName+": "+(e.InnerException??e).Message;Main.NewText(uiError,255,90,90);SourceWarn("Source crafting action failed",e);heldCraftRecipe=-1;}
    }
    void OpenSourceCraftSearch(){craftingCategoryOpen=false;heldCraftRecipe=-1;craftSearchRequest=Guid.NewGuid().ToString("N");File.WriteAllText(Path.Combine(root,"ui-craft-search.json"),JsonConvert.SerializeObject(new{session=uiSession,id=craftSearchRequest,text=craftingSearch,title=T("Search")}));}
    void ReadSourceCraftSearch(){if(craftSearchRequest==null)return;string path=Path.Combine(root,"ui-craft-search-result.json");if(!File.Exists(path)||new FileInfo(path).Length>8192)return;var packet=JsonConvert.DeserializeObject<CraftSearchResult>(File.ReadAllText(path));File.Delete(path);if(packet?.session!=uiSession||packet.id!=craftSearchRequest)return;craftSearchRequest=null;if(!packet.cancelled){craftingSearch=(packet.text??"").Trim();if(craftingSearch.Length>128)craftingSearch=craftingSearch.Substring(0,128);recipeStart=0;}}
    sealed class CraftSearchResult {public string session,id,text;public bool cancelled;}
}
