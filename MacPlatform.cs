using System.Diagnostics;
using System.Xml.Linq;
using System.Text.RegularExpressions;
namespace BlackmagicLauncher;
sealed class MacPlatform:IPlatform {
 // Match package identities, not substrings or a single exact display name.
 static string Key(string value)=>new string(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
 static string Family(string value){
 var n=Key(value);
 if(n.Contains("davinciresolve")&&!n.Contains("projectserver")&&!n.Contains("proxygenerator")&&!n.Contains("controlpanel")&&!n.Contains("keyboard")&&!n.Contains("raw"))return n.Contains("studio")?"resolve-studio":"resolve";
 if(n is "atem" or "atemswitcher" or "atemswitchers" or "atemsoftwarecontrol" or "atemsetup" or "blackmagicatemswitchers" or "blackmagicatemsoftwarecontrol" or "blackmagicatemsetup")return "atem";
 if(n is "desktopvideo" or "desktopvideosetup" or "blackmagicdesktopvideo" or "blackmagicdesktopvideosetup" or "decklink" or "desktopvideodriver")return "desktopvideo";
 if(n is "videoassist" or "videoassistsetup" or "blackmagicvideoassist" or "blackmagicvideoassistsetup")return "videoassist";
 if(n is "videohub" or "videohubsetup" or "blackmagicvideohub" or "blackmagicvideohubsetup" or "videohubcontrol" or "blackmagicvideohubcontrol")return "videohub";
 if(n is "hyperdeck" or "hyperdecksetup" or "blackmagichyperdeck" or "blackmagichyperdecksetup")return "hyperdeck";
 if(n is "converterutility" or "converters" or "blackmagicconverters" or "blackmagicconverterutility" or "blackmagicconvertersetup" or "convertersetup" or "miniconverterutility")return "converters";
 if(n is "blackmagiccamera" or "blackmagiccameras" or "blackmagiccamerasetup" or "camerasetup")return "camera";
 if(n is "blackmagicraw" or "blackmagicrawplayer" or "blackmagicrawspeedtest")return "braw";
 return n;
 }
 public static Installed? Match(string title,List<Installed> installed){
 var f=Family(title);var candidates=installed.Where(x=>Family(x.Name)==f).ToList();
 // Resolve Free/Studio share a bundle on some releases; do not infer edition.
 if(candidates.Count==0)return null;
 // Prefer main bundle or package receipt over companion utilities; then known version.
 return candidates.OrderByDescending(x=>x.Location?.StartsWith("receipt:",StringComparison.Ordinal)==true)
 .ThenByDescending(x=>x.Version!=null).ThenByDescending(x=>x.Version).First();
 }
 static Version? ParseVersion(string? value){
 if(string.IsNullOrWhiteSpace(value))return null;
 var m=Regex.Match(value.Trim(),@"^\d+(?:\.\d+){1,3}");
 return m.Success&&Version.TryParse(m.Value,out var v)?v:null;
 }
 static string? Read(string exe,params string[] args){
 try{var psi=new ProcessStartInfo(exe){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};foreach(var a in args)psi.ArgumentList.Add(a);
 using var proc=Process.Start(psi);if(proc==null)return null;
 var output=proc.StandardOutput.ReadToEndAsync();var error=proc.StandardError.ReadToEndAsync();
 if(!proc.WaitForExit(5000)){try{proc.Kill();}catch{}return null;}
 return proc.ExitCode==0?output.GetAwaiter().GetResult():null;
 }catch{return null;}
 }
 static Dictionary<string,string> Plist(string xml){
 var d=new Dictionary<string,string>(StringComparer.Ordinal);var elements=XDocument.Parse(xml).Root?.Element("dict")?.Elements().ToArray()??Array.Empty<XElement>();
 for(int j=0;j+1<elements.Length;j++)if(elements[j].Name.LocalName=="key")d[elements[j].Value]=elements[j+1].Value;
 return d;
 }
 public List<Installed> Scan(){
 var found=new List<Installed>();if(!OperatingSystem.IsMacOS())return found;
 var log=new List<string>();
 foreach(var root in new[]{"/Applications",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Applications"),"/Library/Application Support/Blackmagic Design","/Library/PreferencePanes"})ScanFolder(root,0,found,log);
 var receipts=Read("/usr/sbin/pkgutil","--pkgs")??"";
 foreach(var id in receipts.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)){
 var key=Key(id);if(!key.Contains("blackmagic")&&!key.StartsWith("comdavinci"))continue;
 // Only use receipts for unambiguous product packages, not drivers/components or generic vendor receipts.
 string? name=null;
 if(key.Contains("desktopvideo")&&!key.Contains("driver")&&!key.Contains("framework")&&!key.Contains("extension")&&!key.Contains("plugin")&&!key.Contains("setup"))name="Desktop Video";
 if(key.Contains("atemswitchers")&&!key.Contains("driver")&&!key.Contains("sdk"))name="ATEM Switchers";
 if(key.Contains("videoassist")&&!key.Contains("driver"))name="Blackmagic Video Assist";
 if(key.Contains("videohub")&&!key.Contains("driver"))name="Blackmagic Videohub";
 if(key.Contains("hyperdeck")&&!key.Contains("driver"))name="HyperDeck";
 if(key.Contains("converterutility")||key.EndsWith("converters"))name="Blackmagic Converters";
 var info=Read("/usr/sbin/pkgutil","--pkg-info-plist",id);if(info==null)continue;
 try{var dict=Plist(info);var v=ParseVersion(dict.GetValueOrDefault("pkg-version"));log.Add("Receipt: "+id+" | "+v);
 // A receipt alone can survive manual deletion. Use it only to enrich a detected app.
 if(name!=null&&v!=null&&found.Any(x=>Family(x.Name)==Family(name)))found.Add(new(name,v,"receipt:"+id));
 }catch(Exception e){log.Add("Receipt parse: "+id+" | "+e.GetType().Name);}
 }
 try{Directory.CreateDirectory(Catalog.Root);File.WriteAllLines(Path.Combine(Catalog.Root,"macos-detection.log"),log.Concat(found.Select(x=>"Detected: "+x.Name+" | "+(x.Version?.ToString()??"unknown")+" | "+x.Location)));}catch{}
 return found.Distinct().ToList();
 }
 static void ScanFolder(string root,int depth,List<Installed> found,List<string> log){
 if(depth>4||!Directory.Exists(root))return;
 try{foreach(var dir in Directory.EnumerateDirectories(root)){
 try{
 if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
 if(!dir.EndsWith(".app",StringComparison.OrdinalIgnoreCase)&&!dir.EndsWith(".prefPane",StringComparison.OrdinalIgnoreCase)){ScanFolder(dir,depth+1,found,log);continue;}
 var plist=Path.Combine(dir,"Contents","Info.plist");if(!File.Exists(plist))continue;
 var xml=Read("/usr/bin/plutil","-convert","xml1","-o","-",plist);if(xml==null){log.Add("Unreadable plist: "+Path.GetFileName(dir));continue;}
 var dict=Plist(xml);var id=dict.GetValueOrDefault("CFBundleIdentifier")??"";var bundle=Path.GetFileNameWithoutExtension(dir);
 var name=dict.GetValueOrDefault("CFBundleDisplayName")??dict.GetValueOrDefault("CFBundleName")??bundle;
 var vendor=Key(id);var known=new[]{"atem","desktopvideo","videoassist","videohub","hyperdeck","converters","camera","braw","resolve","resolve-studio"};
 var family=Family(bundle);if(!known.Contains(family))family=Family(name);
 // Some Blackmagic apps use com.blackmagic-design or legacy DaVinci bundle identifiers.
 // For an unfamiliar identifier, require a known app name inside a Blackmagic installation folder.
 bool trusted=vendor.StartsWith("comblackmagicdesign")||vendor.StartsWith("comblackmagic")||vendor.StartsWith("comdavinciresolve")||
 (known.Contains(family)&&dir.Split(Path.DirectorySeparatorChar).Any(x=>Key(x).StartsWith("blackmagicdesign")));
 if(!trusted){if(known.Contains(family))log.Add("Unmatched vendor: "+bundle+" | "+id);continue;}
 var version=ParseVersion(dict.GetValueOrDefault("CFBundleShortVersionString"))??ParseVersion(dict.GetValueOrDefault("CFBundleVersion"));
 var chosen=known.Contains(Family(bundle))?bundle:name;
 found.Add(new(chosen,version,dir));log.Add("Bundle: "+bundle+" | "+id+" | "+version);
 }catch(Exception e){log.Add("Bundle scan: "+Path.GetFileName(dir)+" | "+e.GetType().Name);}
 }}catch(Exception e){log.Add("Folder scan: "+root+" | "+e.GetType().Name);}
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
