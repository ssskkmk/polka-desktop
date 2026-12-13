using Microsoft.Win32;

internal sealed partial class Shelf {
 const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 const string StartupName="PolkaDesktop";
 readonly string testKey=@"Software\PolkaDesktopTest-"+Guid.NewGuid().ToString("N");
 string StartupKey=>test?testKey:RunKey;
 static string StartupCommand=>"\""+Environment.ProcessPath+"\" --tray";
 bool StartupEnabled(){
  using var key=Registry.CurrentUser.OpenSubKey(StartupKey);
  return string.Equals(key?.GetValue(StartupName) as string,StartupCommand,StringComparison.OrdinalIgnoreCase);
 }
 bool SetStartup(bool enable){
  using var key=Registry.CurrentUser.CreateSubKey(StartupKey,true);
  if(enable)key.SetValue(StartupName,StartupCommand,RegistryValueKind.String);
  else if(StartupEnabled())key.DeleteValue(StartupName,false);
  var active=StartupEnabled();
  if(active!=enable)throw new IOException("Windows не сохранила настройку автозапуска.");
  return active;
 }
}
