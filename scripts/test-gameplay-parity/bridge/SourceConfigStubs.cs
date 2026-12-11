namespace MobileJoystick {
 public class MobileCustomPreset{}
 public class MobileInterfaceLayoutProfile {public void Validate(){}}
 internal static class MobileCustomControls {internal static void EnsureInitialized(MobileJoystickConfig config){}}
}
public sealed partial class PocketUIBridge {
 internal static int SourceSaveCalls;
 internal static void SourceSaveOptions(MobileJoystick.MobileJoystickConfig config){SourceSaveCalls++;}
}
