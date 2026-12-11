using System;
class Program {
 static void Equal(int wanted,int actual){if(wanted!=actual)throw new Exception($"Expected {wanted}, got {actual}");}
 static void Main(){
  var c=new NativeTeamCooldown();
  Equal(300,c.Refresh(300,0)); // Unowned engine cooldown is untouched.
  Equal(300,c.Begin(300,1000));
  Equal(300,c.Refresh(300,1000));
  Equal(240,c.Refresh(300,1060)); // Frozen engine resumes on UI time.
  Equal(240,c.Refresh(240,1060)); // Repeated draw does not decrement.
  Equal(180,c.Refresh(180,1120)); // Normal engine ticks aren't counted twice.
  Equal(0,c.Refresh(180,1300));
  Equal(300,c.Begin(300,1400)); // Second selection gets a fresh cooldown.
  Equal(0,c.Refresh(300,1700));
  c.Begin(300,1800);Equal(20,c.Refresh(20,1801)); // Faster engine stays authoritative.
  Equal(400,c.Refresh(400,1802));Equal(400,c.Refresh(400,2200)); // External replacement is preserved.
  c.Begin(300,2300);Equal(0,c.Refresh(0,2301));Equal(100,c.Refresh(100,2700));
  Console.WriteLine("PASS: team cooldown expiry, repeated selections, engine ticks and external ownership");
 }
}
