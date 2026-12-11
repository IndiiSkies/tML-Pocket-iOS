using Terraria;
using Terraria.UI;
static void Check(bool value,string message){if(!value)throw new Exception(message);}
var root=Path.Combine(Path.GetTempPath(),"pocket-inventory-"+Guid.NewGuid());
try {
 var bridge=new PocketUIBridge(root);
 bridge.Queue(1,"down",.1f,.2f);bridge.Queue(2,"up",.2f,.3f);bridge.Read();
 Check(!bridge.State.down&&bridge.State.pressed&&bridge.State.released,"Lost a short tap between frames");
 Check(bridge.CapturedPress!.Value.X==100&&bridge.State.x==200,"Lost captured press versus release positions");
 bridge.Queue(3,"down",.3f,.2f,session:"stale");bridge.Read();Check(!bridge.State.down,"Accepted stale-session pointer");
 bridge.Queue(4,"down",.3f,.2f);bridge.Queue(5,"down",.8f,.8f,"2");bridge.Queue(6,"move",.9f,.9f,"2");bridge.Read();
 Check(bridge.State.down&&bridge.State.finger=="1"&&bridge.State.x==300,"A second contact stole pointer ownership");
 bridge.Queue(7,"cancel",.3f,.2f);bridge.Read();Check(!bridge.State.down&&!bridge.Dragging,"Cancellation retained ownership");
 bridge.Queue(8,"down",.3f,.2f);bridge.Close();bridge.Read();Check(!bridge.State.down,"Replayed a contact after closing the view");
 bridge.Mouse(true,40,70);bridge.Mouse(false,40,70);bridge.Read();
 Check(bridge.State.pressed&&bridge.State.released&&!bridge.State.down&&bridge.CapturedPress!.Value.X==40,"Simulator mouse tap was consumed before source inventory handling");
 bridge.Mouse(true,60,80);bridge.Read();Check(bridge.State.down&&bridge.State.finger=="mouse","Mouse press did not acquire inventory ownership");
 bridge.Close();bridge.Mouse(false,60,80,false);bridge.Read();Check(!bridge.State.down&&bridge.State.finger==null,"Native fallback retained source mouse ownership");
 var source=Main.LocalPlayer.inventory;source[0]=new Item{type=1,stack=5};var item=source[0];
 bridge.Begin(source,0,0);bridge.Distance(107,100);Check(!bridge.IsDragging,"Drag began below source threshold");bridge.Distance(108,100);Check(bridge.IsDragging,"Drag did not begin at exact source threshold");
 item.stack=4;bridge.Validate();Check(!bridge.Dragging,"A mutated stack retained its drag token");
 source[0]=new Item{type=1,stack=5};var target=new[]{new Item()};
 bridge.Begin(source,0,0);ItemSlot.Calls.Clear();ItemSlot.Accept=(_,_)=>-1;bridge.Transfer(target,10,0);
 Check(source[0].type==1&&target[0].type==0&&Main.mouseItem.type==0&&!ItemSlot.Calls.Any(s=>s.StartsWith("click")),"Rejected slot moved an item");
 ItemSlot.Accept=(_,_)=>0;bridge.Transfer(target,10,0);
 Check(source[0].type==0&&target[0].type==1&&target[0].stack==5&&Main.mouseItem.type==0,"Native slot callbacks lost item ownership");
 source[0]=new Item{type=2,stack=1};bridge.Begin(source,0,0);Main.LocalPlayer.itemAnimation=1;ItemSlot.Calls.Clear();bridge.Transfer(target,10,0);
 Check(source[0].type==2&&target[0].type==1&&ItemSlot.Calls.Count==0,"Transferred during an active item animation");
 Console.WriteLine("PASS: actual inventory touch/mouse pointer queue, retained tap edges, primary contact, cancellation, stale item guards, exact drag threshold and native slot callback transfers");
} finally {Directory.Delete(root,true);}
