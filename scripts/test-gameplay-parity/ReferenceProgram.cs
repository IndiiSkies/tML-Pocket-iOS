using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MobileJoystick;
using System.Text.Json;
var output=new List<object>();
object Rect(Rectangle r)=>new{x=r.X,y=r.Y,width=r.Width,height=r.Height};
void Add(string name,Rectangle rect,float scale)=>output.Add(new{name,rect=Rect(rect),scale});
foreach(var (w,h) in new[]{(1280,576),(2400,1080),(2556,1179),(2340,1080),(1179,2556),(1366,768),(1180,820)}){
 foreach(bool world in new[]{false,true})foreach(bool multi in new[]{false,true}){
 var l=new MobileSelectionLayout(w,h,multi,world);var key=$"select/{w}/{h}/{world}/{multi}";
 Add(key+"/panel",l.Panel,l.Scale);Add(key+"/title",l.Title,l.Scale);Add(key+"/list",l.List,l.Scale);Add(key+"/back",l.Back,l.Scale);Add(key+"/new",l.New,l.Scale);
 foreach(bool expanded in new[]{false,true})foreach(float top in new[]{0f,97f,-42.75f}){
 var c=l.Card(top,expanded);var ck=key+$"/card/{expanded}/{top}";Add(ck,c,l.Scale);Add(ck+"/play",l.Play(c),l.Scale);for(int i=0;i<4;i++)Add(ck+$"/action/{i}",l.Action(c,i),l.Scale);
 }
 }
 foreach(float wanted in new[]{.5f,1f,2f})foreach(bool settings in new[]{false,true})foreach(int rows in new[]{6,7,8}){
 Terraria.Main.UIScaleWanted=wanted;var l=new MobileMenuLayout(w,h,settings,rows);var key=$"menu/{w}/{h}/{wanted}/{settings}/{rows}";
 Add(key+"/panel",l.Panel,l.Scale);Add(key+"/title",l.Title,l.Scale);Add(key+"/viewport",l.Viewport,l.Scale);Add(key+"/back",l.Back,l.Scale);
 for(int i=0;i<8;i++){Add(key+$"/pause/{i}",l.PauseButton(i),l.Scale);Add(key+$"/row/{i}",l.Row(i,31.25f),l.Scale);Add(key+$"/tab/{i}",l.Tab(i),l.Scale);}
 }
}
foreach(var (w,h) in new[]{(1280,576),(2400,1080),(2556,1179),(1179,2556),(1180,820)})foreach(bool guide in new[]{false,true})foreach(int padding in new[]{18,32}){
 Terraria.Main.UIScaleWanted=1;Terraria.Main.InGuideCraftMenu=guide;
 var l=new MobileInventoryLayout(w,h,padding);var k=$"inventory/{w}/{h}/{guide}/{padding}";
 Add(k+"/safe",l.SafeViewport,l.Scale);Add(k+"/left",l.LeftArea,l.Scale);
 for(int i=0;i<50;i++){Add(k+$"/slot/{i}",l.Inventory(i),l.Scale);Add(k+$"/housing/{i}",l.Housing(i),l.Scale);}
 for(int i=0;i<40;i++){Add(k+$"/container/{i}",l.Container(i),l.Scale);Add(k+$"/hit/{i}",l.ContainerHit(i),l.Scale);Add(k+$"/recipe/{i}",l.Recipe(i),l.Scale);Add(k+$"/shop/{i}",l.ShopSlot(i),l.Scale);}
 for(int i=50;i<58;i++)Add(k+$"/coin/{i}",l.CoinAmmo(i),l.Scale);
 for(int c=0;c<8;c++)for(int r=0;r<5;r++)Add(k+$"/gear/{c}/{r}",l.Gear(c,r),l.Scale);
 foreach(var region in new[]{MobileInterfaceRegion.InventoryItems,MobileInterfaceRegion.CoinAmmo,MobileInterfaceRegion.InventoryActions,MobileInterfaceRegion.Equipment,MobileInterfaceRegion.Housing,MobileInterfaceRegion.Pvp,MobileInterfaceRegion.Container,MobileInterfaceRegion.Shop,MobileInterfaceRegion.Reforge,MobileInterfaceRegion.StackSplit,MobileInterfaceRegion.Crafting})Add(k+"/region/"+region,l.RegionBounds(region),l.Scale);
}
foreach(var (w,h) in new[]{(1280,576),(2400,1080),(2556,1179),(1179,2556),(1180,820)}){
 var l=new MobileMultiplayerLayout(w,h);var k=$"multi/{w}/{h}";
 Add(k+"/panel",l.Panel,l.Scale);Add(k+"/title",l.Title,l.Scale);Add(k+"/join",l.JoinTab,l.Scale);Add(k+"/host",l.HostTab,l.Scale);
 Add(k+"/localRow",l.LocalRow,l.Scale);Add(k+"/localStatus",l.LocalStatus,l.Scale);Add(k+"/status",l.Status,l.Scale);Add(k+"/back",l.Back,l.Scale);Add(k+"/add",l.Add,l.Scale);Add(k+"/hint",l.Hint,l.Scale);
 Add(k+"/formPanel",l.FormPanel,l.Scale);Add(k+"/formTitle",l.FormTitle,l.Scale);Add(k+"/formBack",l.FormBack,l.Scale);Add(k+"/formJoin",l.FormJoin,l.Scale);
 Add(k+"/hostPanel",l.HostPanel,l.Scale);Add(k+"/hostTitle",l.HostTitle,l.Scale);Add(k+"/summary",l.WorldSummary,l.Scale);Add(k+"/slider",l.Slider,l.Scale);Add(k+"/hostBack",l.HostBack,l.Scale);Add(k+"/hostStart",l.HostStart,l.Scale);
 for(int i=0;i<4;i++){Add(k+$"/field/{i}",l.Field(i),l.Scale);Add(k+$"/option/{i}",l.HostOption(i),l.Scale);foreach(bool on in new[]{false,true})Add(k+$"/toggle/{i}/{on}",l.Toggle(l.HostOption(i),on),l.Scale);}
 foreach(bool expanded in new[]{false,true}){Add(k+$"/remoteHeader/{expanded}",l.RemoteHeader(expanded),l.Scale);Add(k+$"/remoteStatus/{expanded}",l.RemoteStatus(expanded),l.Scale);}
}
var slices=new List<object>();
foreach(var (w,h) in new[]{(64,64),(52,52),(32,18)})foreach(var scale in new[]{.5f,.625f,1f,1.875f})foreach(int corner in new[]{8,12,20})foreach(var r in new[]{new Rectangle(17,29,548,488),new Rectangle(1,2,11,9),new Rectangle(-20,0,184,46)}){
 var batch=new SpriteBatch();MobileMenuFrame.DrawTexture(batch,new Texture2D(w,h),r,Color.White,scale,corner);
 slices.Add(new{w,h,scale,corner,destination=Rect(r),parts=batch.Parts.Select(p=>new{source=Rect(p.Source),destination=Rect(p.Destination)})});
}
var profiles=new List<object>();
foreach(var (w,h) in new[]{(1280,576),(2400,1080),(2556,1179)})foreach(float cx in new[]{-.2f,0f,.12345f,.5f,1f,1.2f})foreach(float cy in new[]{0f,.5f,1f})foreach(float scale in new[]{.1f,.5f,1f,1.375f,2f,3f})foreach(var group in new[]{new Rectangle(18,4,498,248),new Rectangle(700,20,460,355),new Rectangle(0,0,2400,1200)}){
 var entry=new ReferenceProfile.MobileInterfaceRegionLayout{CenterX=cx,CenterY=cy,Scale=scale};var rect=new Rectangle(group.X+51,group.Y+73,48,44);var viewport=new Rectangle(0,0,w,h);var usable=new Rectangle(18,4,w-36,h-8);
 var actual=ReferenceProfile.MobileInterfaceLayoutProfile.Transform(entry,rect,group,viewport,usable);
 profiles.Add(new{cx,cy,scale,rectangle=Rect(rect),group=Rect(group),viewport=Rect(viewport),usable=Rect(usable),actual=Rect(actual)});
}
// UIKit safe insets enter the unchanged Android constructor as edge padding.
// The action must stay outside either landscape notch, without per-button offsets.
foreach(var (width,height) in new[]{(1278,589),(2556,1179)}) {
 float inset=59f/852f,viewportScale=Math.Min(width/1280f,height/576f);
 int padding=Math.Max(18,(int)Math.Ceiling(inset*width/viewportScale));
 var safe=new MobileInventoryLayout(width,height,padding);
 Rectangle craft=safe.CraftAction,team=safe.Team(0);
 if(craft.Right>width-(int)Math.Ceiling(inset*width)||team.X<(int)Math.Ceiling(inset*width))throw new Exception("Native safe-area padding failed");
}
Console.Write(JsonSerializer.Serialize(new{geometry=output,slices,profiles}));
