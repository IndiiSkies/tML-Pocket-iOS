using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using Terraria;

namespace MobileJoystick {
    // Native UIKit connector for the original MobileTouchInput edge contract.
    // No FNA detour or Android native entry point is installed.
    internal static class MobileTouchInput {
        sealed class Contact {internal Vector2 Position;internal readonly Queue<TouchLocation> Edges=new Queue<TouchLocation>();}
        static readonly Dictionary<int,Contact> contacts=new Dictionary<int,Contact>();
        static long sequence;static string session,connection;
        static DateTime pointerMovedAt;
        internal static bool DragCursorVisible => contacts.Count != 0 &&
            DateTime.UtcNow - pointerMovedAt < TimeSpan.FromMilliseconds(300);
        internal static bool UsingTouch {get;private set;}
        static TouchCollection snapshot=new TouchCollection(new TouchLocation[0]);
        static long connectionChecked;
        static string checkedRoot,checkedSession,cachedConnection;
        static string ReadConnection(bool force=false) {
            string root=PocketUIBridge.SourceInputRoot,currentSession=PocketUIBridge.SourceInputSession;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            // Repeated cursor/input queries in one frame share one validated
            // lease. A new session always invalidates it immediately.
            if(!force&&root==checkedRoot&&currentSession==checkedSession&&now-connectionChecked<System.Diagnostics.Stopwatch.Frequency/60)return cachedConnection;
            checkedRoot=root;checkedSession=currentSession;connectionChecked=now;
            cachedConnection=ReadConnectionFile(root);return cachedConnection;
        }
        static string ReadConnectionFile(string root) {
            if(root==null)return null;var path=Path.Combine(root,"ui-touch-lease");
            try{if(!File.Exists(path)||new FileInfo(path).Length!=65||System.Math.Abs((File.GetLastWriteTimeUtc(path)-DateTime.UtcNow).TotalSeconds)>2)return null;var value=File.ReadAllText(path).Split('|');Guid token;return value.Length==2&&value[0]==PocketUIBridge.SourceInputSession&&Guid.TryParseExact(value[1],"N",out token)?value[1]:null;}
            catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
        internal static bool Live=>ReadConnection()!=null;
        internal static void Reset(){pointerMovedAt=default;contacts.Clear();snapshot=new TouchCollection(new TouchLocation[0]);UsingTouch=false;}
        internal static void BeginFrame(){
            string nextConnection=ReadConnection(true);
            if(session!=PocketUIBridge.SourceInputSession||connection!=nextConnection){Reset();sequence=0;session=PocketUIBridge.SourceInputSession;connection=nextConnection;}
            if(connection==null){Reset();return;}
            string queue=Path.Combine(PocketUIBridge.SourceInputRoot,"ui-touch-input");
            if(Directory.Exists(queue))foreach(var path in Directory.GetFiles(queue,"*.txt").OrderBy(p=>p,StringComparer.Ordinal).Take(256)){
                try {
                    if(new FileInfo(path).Length>512||DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(2))continue;
                    var f=File.ReadAllText(path).Split('|');long serial;int id;float x,y;
                    if(f.Length!=7||f[0]!=session||f[1]!=connection||!long.TryParse(f[2],out serial)||serial<=sequence||!int.TryParse(f[3],out id)||id<0||!float.TryParse(f[5],NumberStyles.Float,CultureInfo.InvariantCulture,out x)||!float.TryParse(f[6],NumberStyles.Float,CultureInfo.InvariantCulture,out y)||!LegacyNumbers.IsFinite(x)||!LegacyNumbers.IsFinite(y)||x< -4||x>5||y< -4||y>5)continue;
                    if(f[4]!="down"&&f[4]!="move"&&f[4]!="up"&&f[4]!="cancel")continue;
                    sequence=serial;Contact contact;bool known=contacts.TryGetValue(id,out contact);
                    var position=new Vector2(x*(TouchPanel.DisplayWidth>0?TouchPanel.DisplayWidth:Main.screenWidth),y*(TouchPanel.DisplayHeight>0?TouchPanel.DisplayHeight:Main.screenHeight));
                    if(f[4]=="down"){if(known||contacts.Count>=16)continue;contact=new Contact{Position=position};contacts[id]=contact;contact.Edges.Enqueue(new TouchLocation(id,TouchLocationState.Pressed,position));}
                    else if(known){if(f[4]=="move"&&Vector2.DistanceSquared(contact.Position,position)>1f)pointerMovedAt=DateTime.UtcNow;contact.Position=position;if(f[4]=="up"||f[4]=="cancel")contact.Edges.Enqueue(new TouchLocation(id,f[4]=="up"?TouchLocationState.Released:TouchLocationState.Invalid,position));}
                }catch(IOException){}finally{try{File.Delete(path);}catch(IOException){}}
            }
            var values=new List<TouchLocation>();var remove=new List<int>();
            foreach(var pair in contacts.OrderBy(p=>p.Key)){
                var c=pair.Value;var touch=c.Edges.Count>0?c.Edges.Dequeue():new TouchLocation(pair.Key,TouchLocationState.Moved,c.Position);values.Add(touch);
                if(touch.State==TouchLocationState.Released||touch.State==TouchLocationState.Invalid)remove.Add(pair.Key);
            }
            foreach(int id in remove)contacts.Remove(id);snapshot=new TouchCollection(values.ToArray());UsingTouch=true;
        }
        internal static TouchCollection GetState()=>snapshot;
        internal static void Consume(int id) =>
            snapshot = new TouchCollection(snapshot.Where(touch => touch.Id != id).ToArray());
    }
}
