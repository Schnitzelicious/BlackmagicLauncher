using System.Diagnostics;
using System.Xml.Linq;
using System.Text.RegularExpressions;
namespace BlackmagicLauncher;
sealed class MacPlatform:IPlatform {
 // Match package identities, not substrings or a single exact display name.
 static string Key(string value)=>new string(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
 internal static string Family(string value){
 if(value is "mediaexpress")return value;
 if(value is "resolve" or "resolve-studio" or "braw" or "braw-player" or "braw-speed" or "camera")return value;
 var n=Key(value);if(n is "mediaexpress" or "blackmagicmediaexpress")return "mediaexpress";
 if(n.Contains("davinciresolve")&&!n.Contains("projectserver")&&!n.Contains("proxygenerator")&&!n.Contains("controlpanel")&&!n.Contains("keyboard")&&!n.Contains("raw"))return n.Contains("studio")?"resolve-studio":"resolve";
 if(n is "atemsoftwarecontrolsetup" or "blackmagicatemsoftwarecontrolsetup" or "atem" or "atemswitcher" or "atemswitchers" or "atemsoftwarecontrol" or "atemsetup" or "blackmagicatemswitchers" or "blackmagicatemsoftwarecontrol" or "blackmagicatemsetup" or "switchers" or "blackmagicdesignatemswitchers" or "blackmagicdesignatemswitcher" or "blackmagicatemswitchers64bit" or "atemswitchers64bit" or "atemswitcherssetup" or "blackmagicatemswitcherssetup" or "blackmagicatemswitcher")return "atem";
 if(n is "desktopvideo" or "desktopvideosetup" or "blackmagicdesktopvideo" or "blackmagicdesktopvideosetup" or "decklink" or "desktopvideodriver")return "desktopvideo";
 if(n is "videoassist" or "videoassistsetup" or "blackmagicvideoassist" or "blackmagicvideoassistsetup")return "videoassist";
 if(n is "videohub" or "videohubsetup" or "blackmagicvideohub" or "blackmagicvideohubsetup" or "videohubcontrol" or "blackmagicvideohubcontrol")return "videohub";
 if(n is "hyperdeck" or "hyperdecksetup" or "blackmagichyperdeck" or "blackmagichyperdecksetup")return "hyperdeck";
 if(n is "converterutility" or "converters" or "blackmagicconverters" or "blackmagicconverterutility" or "blackmagicconvertersetup" or "convertersetup" or "converterssetup" or "blackmagicconverterssetup" or "convertersutility" or "blackmagicconvertersutility" or "miniconverterutility")return "converters";
 if(n is "blackmagiccamera" or "blackmagiccameras" or "blackmagiccamerasetup" or "camerasetup")return "camera";
 if(n is "smartview" or "smartviewsetup" or "smartviewutility" or "blackmagicsmartview" or "blackmagicsmartviewsetup" or "blackmagicsmartviewutility" or "smartviewandsmartscope" or "blackmagicsmartviewandsmartscope" or "smartscope" or "smartscopesetup")return "smartview";
 if(n is "multiview" or "multiviewsetup" or "multiviewutility" or "blackmagicmultiview" or "blackmagicmultiviewsetup" or "blackmagicmultiviewutility")return "multiview";
 if(n is "multibridge" or "multibridgesetup" or "multibridgeutility" or "blackmagicmultibridge" or "blackmagicmultibridgesetup" or "blackmagicmultibridgeutility")return "multibridge";
 if(n is "blackmagicraw" or "blackmagicrawsdk")return "braw";if(n=="blackmagicrawplayer")return "braw-player";if(n=="blackmagicrawspeedtest")return "braw-speed";
 return n;
 }
 public static Installed? Match(Release release,List<Installed> installed){var identity=Family(release.Product);if(new[]{"atem","desktopvideo","videoassist","videohub","hyperdeck","converters","camera","braw","braw-player","braw-speed","resolve","resolve-studio","smartview","multiview","multibridge"}.Contains(identity)){var match=Match(identity,installed);if(match!=null)return match;}return Match(MainWindow.TitleOf(release),installed);}
 static bool IsAtemPackageName(string name){var n=Key(System.Text.RegularExpressions.Regex.Replace(name,@"\s+(?:v(?:ersion)?\s*)?\d+(?:\.\d+){1,3}(?:\s*\((?:x64|64-bit|x86|32-bit)\))?$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase));return n is "atem" or "atemswitchers" or "atemswitcher" or "blackmagicatemswitchers" or "blackmagicatemswitcher" or "blackmagicdesignatemswitchers" or "blackmagicatemswitchers64bit" or "switchers";}
 public static Installed? Match(string title,List<Installed> installed){
 var f=Family(title);if(f=="braw"){var player=Match("Blackmagic RAW Player",installed);var speed=Match("Blackmagic RAW Speed Test",installed);if(player==null&&speed==null)return null;return new Installed("Blackmagic RAW",player?.Version is Version pv&&speed?.Version is Version sv?(pv<=sv?pv:sv):null,player?.Location??speed?.Location);}var candidates=installed.Where(x=>Family(x.Name)==f).ToList();
 // Resolve Free/Studio share a bundle on some releases; do not infer edition.
 if(candidates.Count==0)return null;
 // Prefer main bundle or package receipt over companion utilities; then known version.
 return candidates.OrderByDescending(x=>x.Location?.StartsWith("receipt:",StringComparison.Ordinal)==true)
 .ThenByDescending(x=>f=="atem"&&x.Version!=null&&IsAtemPackageName(x.Name))
 .ThenByDescending(x=>x.Version!=null).ThenByDescending(x=>x.Version).First();
 }
 static Version? ParseVersion(string? value){
 if(string.IsNullOrWhiteSpace(value))return null;
 var m=Regex.Match(value.Trim(),@"(?<![\d.])\d+(?:\.\d+){1,3}(?![\d.])");
 return m.Success&&Version.TryParse(Regex.Match(m.Value,@"\d+(?:\.\d+){1,3}").Value,out var v)?v:null;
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
 // ATEM package is resolved from the exact Switchers receipt below.
 if(key.Contains("videoassist")&&!key.Contains("driver"))name="Blackmagic Video Assist";
 if(key.Contains("videohub")&&!key.Contains("driver"))name="Blackmagic Videohub";
 if(key.Contains("hyperdeck")&&!key.Contains("driver"))name="HyperDeck";
 if(key.Contains("converters")&&!key.Contains("firmware")&&!key.Contains("driver"))name="Blackmagic Converters";
 if(key.Contains("converterutility")||key.Contains("converterssetup")||key.Contains("convertersetup")||key.EndsWith("converters"))name="Blackmagic Converters";
 if(key.Contains("mediaexpress")&&!key.Contains("driver"))name="Media Express";
 if(key.Contains("smartview")&&!key.Contains("firmware")&&!key.Contains("driver"))name="SmartView";
 if(key.Contains("multiview")&&!key.Contains("firmware")&&!key.Contains("driver"))name="MultiView";
 if(key.Contains("multibridge")&&!key.Contains("firmware")&&!key.Contains("driver"))name="Multibridge";
 var info=Read("/usr/sbin/pkgutil","--pkg-info-plist",id);if(info==null)continue;
 try{var dict=Plist(info);var v=ParseVersion(dict.GetValueOrDefault("pkg-version"));log.Add("Receipt: "+id+" | "+v);
 if(id.Equals("com.blackmagic-design.Switchers",StringComparison.OrdinalIgnoreCase)){if(AddAtemPackageVersion(id,v,found))log.Add("ATEM product receipt selected: "+v);continue;}
 // A stale receipt is not enough. Require a matching live app or a matching installed app from its file list.
 if(name!=null&&v!=null){
 var live=found.FirstOrDefault(x=>Family(x.Name)==Family(name)&&x.Location!=null&&Directory.Exists(x.Location));
 var knownVersion=found.Any(x=>Family(x.Name)==Family(name)&&x.Version!=null);
 var payload=(!knownVersion?live?.Location:null)??FindReceiptApp(id,dict,Family(name));
 // Prefer app versions when available; retain receipt versions as independent diagnostics, not silent substitutes.
 if(payload!=null&&!knownVersion)found.Add(new(name,v,"receipt:"+id));else if(payload!=null)log.Add("Live receipt evidence: "+name+" | "+v+" | "+payload);
 }
 }catch(Exception e){log.Add("Receipt parse: "+id+" | "+e.GetType().Name);}
 }
 try{Directory.CreateDirectory(Catalog.Root);File.WriteAllLines(Path.Combine(Catalog.Root,"macos-detection.log"),log.Concat(found.Select(x=>"Detected: "+x.Name+" | "+(x.Version?.ToString()??"unknown")+" | "+x.Location)));}catch{}
 return found.Distinct().ToList();
 }
 internal static bool AddAtemPackageVersion(string id,Version? version,List<Installed> found){
 if(!id.Equals("com.blackmagic-design.Switchers",StringComparison.OrdinalIgnoreCase)||version==null)return false;
 // Only use a receipt with an actual discovered application, never SDK samples or uninstaller alone.
 if(!found.Any(x=>Family(x.Name)=="atem"&&x.Location!=null&&x.Location.EndsWith(".app",StringComparison.OrdinalIgnoreCase)&&!x.Name.Contains("uninstall",StringComparison.OrdinalIgnoreCase)))return false;
 found.RemoveAll(x=>x.Location=="receipt:"+id);
 found.Add(new("ATEM Switchers",version,"receipt:"+id));return true;
 }
 static string? FindReceiptApp(string id,Dictionary<string,string> info,string family){
 var volume=info.GetValueOrDefault("volume")??"/";if(volume!="/")return null;
 var location=info.GetValueOrDefault("install-location")??"/";if(location.StartsWith("/Volumes/",StringComparison.Ordinal))return null;
 var root=Path.GetFullPath(Path.Combine("/",location.TrimStart('/')));
 var paths=Read("/usr/sbin/pkgutil","--files",id);if(paths==null)return null;
 foreach(var relative in paths.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)){
 var index=relative.IndexOf(".app/",StringComparison.OrdinalIgnoreCase);if(index<0){if(!relative.EndsWith(".app",StringComparison.OrdinalIgnoreCase))continue;index=relative.Length-4;}
 var app=Path.GetFullPath(Path.Combine(root,relative[..(index+4)].TrimStart('/')));
 if(!(app.StartsWith("/Applications/",StringComparison.Ordinal)||app.StartsWith("/Library/Application Support/Blackmagic Design/",StringComparison.Ordinal)))continue;
 if(Family(Path.GetFileNameWithoutExtension(app))!=family||!Directory.Exists(app))continue;
 var plist=Read("/usr/bin/plutil","-convert","xml1","-o","-",Path.Combine(app,"Contents","Info.plist"));if(plist==null)continue;
 var dict=Plist(plist);var executable=dict.GetValueOrDefault("CFBundleExecutable");var bundleId=Key(dict.GetValueOrDefault("CFBundleIdentifier")??"");
 if(!bundleId.StartsWith("comblackmagic",StringComparison.Ordinal)||string.IsNullOrEmpty(executable)||Path.GetFileName(executable)!=executable||!File.Exists(Path.Combine(app,"Contents","MacOS",executable)))continue;
 return app;
 }return null;
 }
 static void ScanFolder(string root,int depth,List<Installed> found,List<string> log){
 if(depth>6||!Directory.Exists(root))return;
 try{foreach(var dir in Directory.EnumerateDirectories(root)){
 try{
 if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
 if(!dir.EndsWith(".app",StringComparison.OrdinalIgnoreCase)&&!dir.EndsWith(".prefPane",StringComparison.OrdinalIgnoreCase)){ScanFolder(dir,depth+1,found,log);continue;}
 var plist=Path.Combine(dir,"Contents","Info.plist");if(!File.Exists(plist))continue;
 var xml=Read("/usr/bin/plutil","-convert","xml1","-o","-",plist);if(xml==null){log.Add("Unreadable plist: "+Path.GetFileName(dir));continue;}
 var dict=Plist(xml);var id=dict.GetValueOrDefault("CFBundleIdentifier")??"";var bundle=Path.GetFileNameWithoutExtension(dir);
 var name=dict.GetValueOrDefault("CFBundleDisplayName")??dict.GetValueOrDefault("CFBundleName")??bundle;
 var vendor=Key(id);var known=new[]{"atem","desktopvideo","videoassist","videohub","hyperdeck","converters","camera","braw","braw-player","braw-speed","resolve","resolve-studio","smartview","multiview","multibridge","mediaexpress"};
 var family=Family(bundle);if(!known.Contains(family))family=Family(name);
 // Some Blackmagic apps use com.blackmagic-design or legacy DaVinci bundle identifiers.
 // For an unfamiliar identifier, require a known app name inside a Blackmagic installation folder.
 bool trusted=vendor.StartsWith("comblackmagicdesign")||vendor.StartsWith("comblackmagic")||vendor.StartsWith("comdavinciresolve")||
 (known.Contains(family)&&dir.Split(Path.DirectorySeparatorChar).Any(x=>Key(x).StartsWith("blackmagicdesign")));
 if(!trusted){if(known.Contains(family))log.Add("Unmatched vendor: "+bundle+" | "+id);continue;}
 var version=ParseVersion(dict.GetValueOrDefault("CFBundleShortVersionString"))??ParseVersion(Read("/usr/bin/mdls","-raw","-name","kMDItemVersion",dir)?.Trim().Trim('"'))??ParseVersion(dict.GetValueOrDefault("CFBundleGetInfoString"))??ParseVersion(dict.GetValueOrDefault("CFBundleVersion"));
 var chosen=known.Contains(Family(bundle))?bundle:name;
 found.Add(new(chosen,version,dir));log.Add("Bundle: "+bundle+" | "+id+" | "+version+" | Short="+dict.GetValueOrDefault("CFBundleShortVersionString")+" | Build="+dict.GetValueOrDefault("CFBundleVersion"));
 }catch(Exception e){log.Add("Bundle scan: "+Path.GetFileName(dir)+" | "+e.GetType().Name);}
 }}catch(Exception e){log.Add("Folder scan: "+root+" | "+e.GetType().Name);}
 }
}
static class MacInstaller {
 static async Task<(int,string)> Exec(string executable,params string[] args){
 var psi=new ProcessStartInfo(executable){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};foreach(var a in args)psi.ArgumentList.Add(a);
 using var p=Process.Start(psi)??throw new IOException("macOS-Systemwerkzeug konnte nicht gestartet werden.");var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();await p.WaitForExitAsync();var stdout=await output;var stderr=await error;return(p.ExitCode,p.ExitCode==0?stdout:stdout+"\n"+stderr);
 }
 static string Work(string path)=>Path.Combine(Catalog.Root,"InstallerWork",Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path))))[..32]);
 static async Task Quarantine(string path){var result=await Exec("/usr/bin/xattr","-w","com.apple.quarantine","0081;"+DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString("x")+";SchnitzelmagicLauncher;",path);if(result.Item1!=0)throw new IOException("Download-Sicherheitskennzeichnung konnte nicht gesetzt werden.");}
 internal sealed record Component(string Entry,string Name,string Product,Version? Version,bool Main);
 static System.IO.Compression.ZipArchiveEntry[] Candidates(System.IO.Compression.ZipArchive archive)=>archive.Entries.Where(e=>!e.FullName.StartsWith("__MACOSX/",StringComparison.Ordinal)&&!string.IsNullOrEmpty(e.Name)&&new[]{".dmg",".pkg"}.Contains(Path.GetExtension(e.Name),StringComparer.OrdinalIgnoreCase)&&!e.Name.Contains("uninstall",StringComparison.OrdinalIgnoreCase)&&!e.Name.Contains("un-install",StringComparison.OrdinalIgnoreCase)&&!e.Name.Contains("deinstall",StringComparison.OrdinalIgnoreCase)).ToArray();
 internal static List<Component> Inspect(string path,Release release){
 if(!Path.GetExtension(path).Equals(".zip",StringComparison.OrdinalIgnoreCase))return new();
 using var archive=System.IO.Compression.ZipFile.OpenRead(path);var entries=Candidates(archive);if(entries.Length==0)throw new IOException("ZIP enthält keinen unterstützten DMG-/PKG-Installer.");
 if(entries.GroupBy(e=>e.FullName,StringComparer.Ordinal).Any(g=>g.Count()>1))throw new IOException("Mehrdeutige Archivpfade.");
 var result=new List<Component>();var family=MacPlatform.Family(MainWindow.TitleOf(release));foreach(var entry in entries){
 var stem=Path.GetFileNameWithoutExtension(entry.Name);var match=Regex.Match(stem,@"\d+(?:\.\d+){1,3}");Version? version=null;if(match.Success)Version.TryParse(match.Value,out version);
 var name=match.Success?stem[..match.Index].Trim(' ','-','_'):stem;var product=MacPlatform.Family(name);bool main=product==family&&version!=null&&Equivalent(version,release.Version);result.Add(new(entry.FullName,entry.Name,main?MainWindow.TitleOf(release):name,main?release.Version:version,main));}
 if(result.Count(x=>x.Main)!=1)result=result.Select(x=>x with{Main=false}).ToList();return result.OrderByDescending(x=>x.Main).ToList();
 }
 static bool Equivalent(Version a,Version b)=>a.Major==b.Major&&a.Minor==b.Minor&&Math.Max(0,a.Build)==Math.Max(0,b.Build)&&(a.Revision<0||b.Revision<0||a.Revision==b.Revision);
 internal static bool Confirmed(Component c,Installed? installed)=>c.Version!=null&&installed?.Version!=null&&Equivalent(c.Version,installed.Version);
 internal static void RunRegressionTests(){var tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");try{using(var zip=System.IO.Compression.ZipFile.Open(tmp,System.IO.Compression.ZipArchiveMode.Create)){zip.CreateEntry("Media Express 2.3.dmg");zip.CreateEntry("Multibridge 7.9.4.dmg");zip.CreateEntry("Uninstall.pkg");}var r=new Release("multibridge","Multibridge 7.9.4",new Version(7,9,4,0),255,"test","","",DateTime.UnixEpoch,false,false);var options=Inspect(tmp,r);if(options.Count!=2||!options[0].Main||options[1].Main||!Confirmed(options[1],new Installed("Media Express",new Version(2,3),null))||Confirmed(options[1],null))throw new InvalidOperationException("Multi installer regression");Console.WriteLine("PASS multiple installer selection and independent version checks");}finally{File.Delete(tmp);}}
 static async Task<string> Prepare(string path,string? selected){
 if(!Path.GetExtension(path).Equals(".zip",StringComparison.OrdinalIgnoreCase))return path;
 var work=Work(path);Directory.CreateDirectory(work);
 // Extract only a single top-level disk image or flat package; never execute archive content.
 using var archive=System.IO.Compression.ZipFile.OpenRead(path);
 var entries=Candidates(archive);if(selected!=null)entries=entries.Where(e=>e.FullName==selected).ToArray();
 if(entries.Length!=1)throw new IOException("ZIP enthält keinen eindeutigen DMG-/PKG-Installer.");
 var entry=entries[0];if(((entry.ExternalAttributes>>16)&0xF000)==0xA000||entry.Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||entry.Name.Contains(':')||entry.Name.Contains('\\'))throw new IOException("Unsicherer Archivpfad.");
 if(entry.Length<=0||new DriveInfo(work).AvailableFreeSpace<entry.Length)throw new IOException("Nicht genug Speicher zum Entpacken.");
 var target=Path.Combine(work,Guid.NewGuid().ToString("N")+"-"+entry.Name);
 await using(var input=entry.Open())await using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await input.CopyToAsync(output);}
 return target;
 }
 public static async Task<int> Run(string file,Action<string> state,Func<bool> canStart,string? selected=null){
 state("Installer wird entpackt / vorbereitet …");var target=await Prepare(file,selected);var ext=Path.GetExtension(target).ToLowerInvariant();
 if(ext is not (".dmg" or ".pkg"))throw new IOException("Nicht unterstütztes macOS-Paket.");
 await Quarantine(target);
 if(ext==".pkg"){
 state("Paket-Signatur wird geprüft …");
 var signature=await Exec("/usr/sbin/pkgutil","--check-signature",target);
 if(signature.Item1!=0||!signature.Item2.Contains("Blackmagic Design",StringComparison.OrdinalIgnoreCase))throw new IOException("Blackmagic-Paketsignatur nicht bestätigt.");
 var assessment=await Exec("/usr/sbin/spctl","--assess","--type","install",target);
 if(assessment.Item1!=0)throw new IOException("Gatekeeper hat das Paket nicht bestätigt.");
 }else{state("DMG-Integrität wird geprüft …");var verified=await Exec("/usr/bin/hdiutil","verify",target);if(verified.Item1!=0)throw new IOException("DMG-Integrität konnte nicht bestätigt werden.");}
 if(!canStart())throw new OperationCanceledException();
 state("macOS-Installer / Finder wird geöffnet …");
 var opened=await Exec("/usr/bin/open",target);if(opened.Item1!=0)throw new IOException("macOS konnte die Datei nicht öffnen: "+opened.Item2);
 return 0;
 }
 // Never force-eject a volume; only delete our own staged installer after unmount.
 public static async Task<bool> Cleanup(string source){
 var work=Work(source);var paths=new List<string>{Path.GetFullPath(source)};if(Directory.Exists(work))paths.AddRange(Directory.GetFiles(work));
 if(paths.Any(x=>Path.GetExtension(x).Equals(".dmg",StringComparison.OrdinalIgnoreCase))){
 var info=await Exec("/usr/bin/hdiutil","info","-plist");if(info.Item1!=0)return false;
 try{var plist=XDocument.Parse(info.Item2.Trim());foreach(var key in plist.Descendants("key").Where(k=>k.Value=="image-path")){var value=key.ElementsAfterSelf().FirstOrDefault()?.Value;if(value!=null&&paths.Contains(value,StringComparer.OrdinalIgnoreCase))return false;}}catch{return false;}
 }
 if(Process.GetProcessesByName("Installer").Any(p=>{p.Dispose();return true;}))return false;
 if(Directory.Exists(work)){foreach(var path in Directory.GetFiles(work)){if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;File.Delete(path);}Directory.Delete(work,false);}
 return true;
 }
}
