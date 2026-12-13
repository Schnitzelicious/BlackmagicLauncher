using System.Diagnostics;
using System.Xml.Linq;
namespace BlackmagicLauncher;
sealed class MacPlatform:IPlatform {
 public List<Installed> Scan(){
 var found=new List<Installed>();if(!OperatingSystem.IsMacOS())return found;
 foreach(var root in new[]{"/Applications",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Applications")})ScanFolder(root,0,found);
 return found.Distinct().ToList();
 }
 static void ScanFolder(string root,int depth,List<Installed> found){
 if(depth>3||!Directory.Exists(root))return;
 try{foreach(var dir in Directory.EnumerateDirectories(root)){
 if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
 if(!dir.EndsWith(".app",StringComparison.OrdinalIgnoreCase)){ScanFolder(dir,depth+1,found);continue;}
 try{var plist=Path.Combine(dir,"Contents","Info.plist");if(!File.Exists(plist))continue;
 var psi=new ProcessStartInfo("/usr/bin/plutil"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};foreach(var a in new[]{"-convert","xml1","-o","-",plist})psi.ArgumentList.Add(a);
 using var proc=Process.Start(psi);if(proc==null)continue;var xml=proc.StandardOutput.ReadToEnd();proc.WaitForExit();if(proc.ExitCode!=0)continue;
 var dict=XDocument.Parse(xml).Root?.Element("dict");string? Get(string k)=>dict?.Elements("key").FirstOrDefault(e=>e.Value==k)?.ElementsAfterSelf().FirstOrDefault()?.Value;
 var id=Get("CFBundleIdentifier")??"";if(!id.StartsWith("com.blackmagicdesign.",StringComparison.OrdinalIgnoreCase))continue;
 var name=Get("CFBundleDisplayName")??Get("CFBundleName")??Path.GetFileNameWithoutExtension(dir);
 Version.TryParse(Get("CFBundleShortVersionString"),out var version);
 found.Add(new(name,version,dir));
 }catch{}
 }}catch{}
 }
}
static class MacInstaller {
 static async Task<(int,string)> Exec(string executable,params string[] args){
 var psi=new ProcessStartInfo(executable){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};foreach(var a in args)psi.ArgumentList.Add(a);
 using var p=Process.Start(psi)??throw new IOException("macOS-Systemwerkzeug konnte nicht gestartet werden.");var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();await p.WaitForExitAsync();return(p.ExitCode,(await output)+"\n"+(await error));
 }
 public static async Task<int> Run(string file,Action<string> state,Func<bool> canStart){
 // Preview: let Finder mount disk images and show archives. No privileged commands,
 // no automatic execution of extracted apps, and no bypass of Gatekeeper.
 var ext=Path.GetExtension(file).ToLowerInvariant();
 if(ext is not (".dmg" or ".pkg" or ".zip"))throw new IOException("Nicht unterstütztes macOS-Paket.");
 if(ext==".pkg"){
 state("Paket-Signatur wird geprüft …");
 var signature=await Exec("/usr/sbin/pkgutil","--check-signature",file);
 if(signature.Item1!=0||!signature.Item2.Contains("Blackmagic Design",StringComparison.OrdinalIgnoreCase))throw new IOException("Blackmagic-Paketsignatur nicht bestätigt.");
 var assessment=await Exec("/usr/sbin/spctl","--assess","--type","install",file);
 if(assessment.Item1!=0)throw new IOException("Gatekeeper hat das Paket nicht bestätigt.");
 }
 if(!canStart())throw new OperationCanceledException();
 state("macOS-Installer / Finder wird geöffnet …");
 var opened=await Exec("/usr/bin/open",file);if(opened.Item1!=0)throw new IOException("macOS konnte die Datei nicht öffnen: "+opened.Item2);
 return 0;
 }
}
