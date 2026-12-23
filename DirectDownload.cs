using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Net.Http.Json;
using System.Diagnostics;
using System.Text.Json;
namespace BlackmagicLauncher;
record Transfer(long Received,long? Total,double Speed);
static class DirectDownload {
 static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};
 static Uri Safe(string value){var u=new Uri(value);if(u.Scheme!=Uri.UriSchemeHttps||!u.IsDefaultPort||u.UserInfo.Length!=0||!(u.Host.Equals("blackmagicdesign.com",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".blackmagicdesign.com",StringComparison.OrdinalIgnoreCase)))throw new IOException("Download-Ziel nicht auf der Blackmagic-Allowlist.");return u;}
 record ResumeInfo(string Name,string Validator,bool ETag,long? Total);
 static string IdHash(Release r)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(r.Id)))[..24];
 static string DefaultRoot=>Path.Combine(Installer.DownloadsFolder(),"Blackmagic");
 public static string Root{get;private set;}=DefaultRoot;
 public static void SetRoot(string path)=>Root=Path.GetFullPath(path);
 static string ProductName(Release r){
 var key=ProductIdentity.Family(r.Product);var titleKey=ProductIdentity.Family(MainWindow.TitleOf(r));
 string? Name(string k)=>k switch{"atem"=>"ATEM Switchers","desktopvideo"=>"Desktop Video","videoassist"=>"Video Assist","videohub"=>"Videohub","hyperdeck"=>"HyperDeck","converters"=>"Converters","camera"=>"Blackmagic Camera","braw"=>"Blackmagic RAW","braw-player"=>"Blackmagic RAW Player","braw-speed"=>"Blackmagic RAW Speed Test","resolve"=>"DaVinci Resolve","resolve-studio"=>"DaVinci Resolve Studio","smartview"=>"SmartView","multiview"=>"MultiView","multibridge"=>"Multibridge",_=>null};
 var name=Name(key)??Name(titleKey)??MainWindow.TitleOf(r);
 name=new string(name.Select(c=>char.IsLetterOrDigit(c)||c==' '||c=='-'||c=='_'?c:' ').ToArray()).Trim();name=string.Join(" ",name.Split(' ',StringSplitOptions.RemoveEmptyEntries));
 if(name.Length>100)name=name[..100].Trim();return string.IsNullOrWhiteSpace(name)||Installer.ReservedWindowsName(name)?"Blackmagic Software":name;
 }
 public static string ProductFolder(Release r)=>Path.Combine(Root,ProductName(r));
 static string Folder(Release r)=>ProductFolder(r);
 static IEnumerable<string> Locations(Release r)=>new[]{Folder(r)};
 static bool SafeFolder(string path)=>OperatingSystem.IsWindows()?WindowsSecurity.SafeDirectory(path):Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
 static bool SafeFile(string path)=>OperatingSystem.IsWindows()?WindowsSecurity.SafeRegularFile(path):File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0&&SafeFolder(Path.GetDirectoryName(path)!);
 public static bool IsManaged(Release r,string path)=>Locations(r).Any(x=>string.Equals(Path.GetFullPath(x),Path.GetDirectoryName(Path.GetFullPath(path)),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))&&(OperatingSystem.IsMacOS()?new[]{".zip",".dmg",".pkg"}:new[]{".zip",".exe",".msi"}).Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
 static string Part(Release r,string folder)=>Path.Combine(folder,"."+IdHash(r)+".part");
 static string Resume(Release r,string folder)=>Path.Combine(folder,"."+IdHash(r)+".resume.json");
 record Completed(string Id,string Name,long Length,string Sha256);
 static readonly object indexLock=new();
 static string IndexPath(string folder)=>Path.Combine(folder,"complete.json");
 static List<Completed> ReadIndex(string folder){
 var meta=IndexPath(folder);if(!File.Exists(meta))return new();if(!SafeFile(meta))throw new IOException("Unsichere Installer-Indexdatei.");
 var raw=File.ReadAllText(meta);using var doc=JsonDocument.Parse(raw);
 var items=JsonSerializer.Deserialize<List<Completed>>(raw);
 return (items??new()).Where(x=>x!=null&&!string.IsNullOrWhiteSpace(x.Id)&&!string.IsNullOrWhiteSpace(x.Name)&&Path.GetFileName(x.Name)==x.Name&&x.Length>0&&!string.IsNullOrWhiteSpace(x.Sha256)).ToList();
 }
 static void WriteIndex(string folder,List<Completed> items){var meta=IndexPath(folder);if(items.Count==0){if(File.Exists(meta))File.Delete(meta);return;}var tmp=meta+"."+Guid.NewGuid().ToString("N")+".tmp";try{using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(stream,items);}File.Move(tmp,meta,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
 static async Task<string> Hash(string path,CancellationToken ct){await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,128*1024,true);return Convert.ToHexString(await SHA256.HashDataAsync(stream,ct));}
 static async Task Remember(Release r,string path,CancellationToken ct){var manifest=new Completed(r.Id,Path.GetFileName(path),new FileInfo(path).Length,await Hash(path,ct));var folder=Path.GetDirectoryName(path)!;lock(indexLock){var items=ReadIndex(folder);if(items.Any(x=>x.Id!=r.Id&&string.Equals(x.Name,manifest.Name,StringComparison.OrdinalIgnoreCase)))throw new IOException("Dateiname gehört zu einem anderen Installer.");items.RemoveAll(x=>x.Id==r.Id);items.Add(manifest);WriteIndex(folder,items);}}
 static async Task<string?> FindComplete(Release r,CancellationToken ct){foreach(var folder in Locations(r)){try{if(!SafeFolder(folder))continue;List<Completed> items;lock(indexLock)items=ReadIndex(folder);foreach(var item in items.Where(x=>x.Id==r.Id)){var path=Path.Combine(folder,item.Name);if(!IsManaged(r,path)||!SafeFile(path)||new FileInfo(path).Length!=item.Length)continue;if(await Hash(path,ct)==item.Sha256)return path;}}catch(OperationCanceledException){throw;}catch{}}return null;}

 // The returned handle denies writes and deletion on Windows. The installer
 // consumes these exact verified bytes instead of reopening the path.
 public static async Task<FileStream> OpenVerifiedAsync(Release r,string path,CancellationToken ct)
 {
     if(!IsManaged(r,path)||!SafeFile(path))throw new IOException("Installer nicht im verwalteten Download-Ordner.");
     Completed? item;
     lock(indexLock)item=ReadIndex(Path.GetDirectoryName(path)!).FirstOrDefault(x=>x.Id==r.Id&&x.Name==Path.GetFileName(path));
     if(item==null)throw new IOException("Gespeicherter Installer wurde nicht bestätigt. Bitte erneut herunterladen.");
     var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,128*1024,true);
     try
     {
         if(!SafeFile(path)||stream.Length!=item.Length||Convert.ToHexString(await SHA256.HashDataAsync(stream,ct))!=item.Sha256)
             throw new IOException("Gespeicherter Installer wurde verändert. Bitte erneut herunterladen.");
         stream.Position=0;return stream;
     }
     catch{stream.Dispose();throw;}
 }
 public static async Task VerifyManagedAsync(Release r,string path,CancellationToken ct)
 {using var stream=await OpenVerifiedAsync(r,path,ct);}
 public static void RemoveCompleted(Release r,string path){if(!IsManaged(r,path))throw new IOException("Unbekannter Installer-Pfad.");var folder=Path.GetDirectoryName(path)!;if(!Directory.Exists(folder))return;if(!SafeFolder(folder))throw new IOException("Unsicherer Installer-Ordner.");lock(indexLock){var items=ReadIndex(folder);if(!items.Any(x=>x.Id==r.Id&&x.Name==Path.GetFileName(path)))return;if(items.Any(x=>x.Id!=r.Id&&string.Equals(x.Name,Path.GetFileName(path),StringComparison.OrdinalIgnoreCase)))throw new IOException("Installer wird von mehreren Indexeinträgen verwendet.");if(File.Exists(path)){if(!SafeFile(path))throw new IOException("Unsicherer Installer-Pfad.");File.Delete(path);}items.RemoveAll(x=>x.Id==r.Id&&x.Name==Path.GetFileName(path));WriteIndex(folder,items);}}
 public static void Clear(Release r){foreach(var folder in Locations(r)){if(!SafeFolder(folder))continue;foreach(var path in new[]{Part(r,folder),Resume(r,folder)})if(SafeFile(path))File.Delete(path);}}
 internal static async Task RunRegressionTests(){void Assert(bool result,string name){if(!result)throw new InvalidOperationException("Regression: "+name);Console.WriteLine("PASS "+name);}var tmp=Path.Combine(Path.GetTempPath(),"bml-library-test-"+Guid.NewGuid().ToString("N"));var original=Root;try{SetRoot(tmp);var r=new Release("videohub","Blackmagic Videohub 11.0",new Version(11,0,0,0),255,"test-"+Guid.NewGuid(),"","",DateTime.UnixEpoch,false,false);var second=r with{Id=r.Id+"-2",Version=new Version(11,1,0,0)};var folder=Folder(r);Directory.CreateDirectory(folder);Assert(folder==Path.Combine(tmp,"Videohub")&&Folder(second)==folder,"flat folder across versions");var a=Path.Combine(folder,"videohub-11.zip");var b=Path.Combine(folder,"videohub-11.1.zip");File.WriteAllText(a,"one");File.WriteAllText(b,"two");await Task.WhenAll(Remember(r,a,CancellationToken.None),Remember(second,b,CancellationToken.None));Assert(ReadIndex(folder).Count==2,"shared index retains concurrent entries");Assert(await FindComplete(r,CancellationToken.None)==a&&await FindComplete(second,CancellationToken.None)==b,"reuse exact versions");
 using(var verified=await OpenVerifiedAsync(r,a,CancellationToken.None)){Assert(verified.Length==3&&verified.Position==0,"verified source handle");}
 File.WriteAllText(Part(r,folder),"partial");File.WriteAllText(Part(second,folder),"partial");Clear(r);Assert(!File.Exists(Part(r,folder))&&File.Exists(Part(second,folder)),"partial downloads isolated by release");RemoveCompleted(r,a);Assert(!File.Exists(a)&&File.Exists(b)&&ReadIndex(folder).Count==1,"cleanup preserves other versions");File.WriteAllText(b,"bad");Assert(await FindComplete(second,CancellationToken.None)==null,"changed cached bytes rejected");bool changed=false;try{using var verified=await OpenVerifiedAsync(second,b,CancellationToken.None);}catch(IOException){changed=true;}Assert(changed,"changed cached bytes cannot be opened for launch");var other=Path.Combine(tmp,"other");SetRoot(other);Assert(await FindComplete(second,CancellationToken.None)==null,"only current root searched");}finally{SetRoot(original);if(Directory.Exists(tmp))Directory.Delete(tmp,true);}}
 public static async Task<string> Run(Release r,Action<Transfer> progress,CancellationToken ct,Action<string>? state=null){
 state?.Invoke("Lokale Installer werden geprüft …");var existing=await FindComplete(r,ct);if(existing!=null){var size=new FileInfo(existing).Length;progress(new(size,size,0));var marked=false;if(OperatingSystem.IsWindows()){try{marked=WindowsSecurity.MarkDownload(existing);}catch(Exception e) when(e is IOException or UnauthorizedAccessException){/* read-only libraries are staged and marked before launch */}}state?.Invoke(OperatingSystem.IsWindows()&&!marked?"Installer lokal vorhanden · wird vor Start lokal abgesichert":"Installer lokal vorhanden");return existing;}
 if(r.Registration||r.Terms)throw new InvalidOperationException("Registrierung oder Lizenzannahme erforderlich. Bitte die offizielle Downloadseite im Menü öffnen.");
 using var request=new HttpRequestMessage(HttpMethod.Post,Safe("https://www.blackmagicdesign.com/api/register/us/download/"+Uri.EscapeDataString(r.Id))){Content=JsonContent.Create(new{country="us",platform=Catalog.PlatformName,product=r.Product})};
 request.Headers.UserAgent.ParseAdd("Mozilla/5.0");request.Headers.Referrer=new Uri("https://www.blackmagicdesign.com/support");
 using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(45));
 using var reply=await Client.SendAsync(request,timeout.Token);reply.EnsureSuccessStatusCode();var raw=(await reply.Content.ReadAsStringAsync(timeout.Token)).Trim();if(raw.StartsWith('"'))raw=JsonSerializer.Deserialize<string>(raw)??"";var url=Safe(raw);
 var folder=Locations(r).FirstOrDefault(x=>SafeFile(Part(r,x))&&SafeFile(Resume(r,x)))??Folder(r);Directory.CreateDirectory(folder);if(!SafeFolder(folder))throw new IOException("Unsicherer Download-Ordner.");var partial=Part(r,folder);var meta=Resume(r,folder);if((File.Exists(partial)&&!SafeFile(partial))||(File.Exists(meta)&&!SafeFile(meta)))throw new IOException("Unsichere temporäre Download-Datei.");ResumeInfo? previous=null;try{if(File.Exists(meta))previous=JsonSerializer.Deserialize<ResumeInfo>(File.ReadAllText(meta));}catch{} long offset=File.Exists(partial)&&previous!=null&&!string.IsNullOrEmpty(previous.Validator)?new FileInfo(partial).Length:0;
 HttpResponseMessage? response=null;try{for(int i=0;i<8;i++){using var get=new HttpRequestMessage(HttpMethod.Get,url);if(offset>0){get.Headers.Range=new RangeHeaderValue(offset,null);get.Headers.TryAddWithoutValidation("If-Range",previous!.Validator);}response=await Client.SendAsync(get,HttpCompletionOption.ResponseHeadersRead,timeout.Token);if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){var next=response.Headers.Location??throw new IOException("Weiterleitung ohne Ziel.");url=Safe(new Uri(url,next).AbsoluteUri);response.Dispose();response=null;continue;}break;}
 if(response==null)throw new IOException("Zu viele Weiterleitungen.");if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable)throw new IOException("Server akzeptiert den gespeicherten Bereich nicht. Bitte Abbrechen und neu herunterladen.");response.EnsureSuccessStatusCode();var name=response.Content.Headers.ContentDisposition?.FileNameStar??response.Content.Headers.ContentDisposition?.FileName??Uri.UnescapeDataString(url.Segments.Last());name=Path.GetFileName(name.Trim('"'));if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains(':')||Installer.ReservedWindowsName(name)||!(OperatingSystem.IsMacOS()?new[]{".zip",".dmg",".pkg"}:new[]{".zip",".exe",".msi"}).Contains(Path.GetExtension(name),StringComparer.OrdinalIgnoreCase))throw new IOException("Unerwarteter Dateityp.");
 if(response.StatusCode==HttpStatusCode.PartialContent){if(offset==0||response.Content.Headers.ContentRange?.From!=offset)throw new IOException("Ungültiger Fortsetzungsbereich.");}else offset=0;
 var etag=response.Headers.ETag;var modified=response.Content.Headers.LastModified;var validator=etag!=null&&!etag.IsWeak?etag.ToString():modified?.ToString("R")??"";var total=response.Content.Headers.ContentRange?.Length??response.Content.Headers.ContentLength; if(offset>0&&(previous!.Name!=name||previous.Validator!=validator||(previous.Total.HasValue&&total.HasValue&&previous.Total!=total)))throw new IOException("Datei auf dem Server geändert. Bitte abbrechen und neu starten.");
 var destination=folder;Directory.CreateDirectory(destination);if(!SafeFolder(destination))throw new IOException("Unsicherer Download-Ordner.");var path=Path.Combine(destination,name);if(File.Exists(path))path=Path.Combine(destination,Path.GetFileNameWithoutExtension(name)+"-"+r.Version+"-"+Guid.NewGuid().ToString("N")[..8]+Path.GetExtension(name));if(total.HasValue&&new DriveInfo(folder).AvailableFreeSpace<total.Value-offset)throw new IOException("Nicht genug Speicherplatz.");
 // Truncate before recording new metadata, so old bytes cannot be paired with a new validator.
 if(offset==0){using(var reset=File.Create(partial)){} }File.WriteAllText(meta,JsonSerializer.Serialize(new ResumeInfo(name,validator,etag!=null&&!etag.IsWeak,total)));
 using var input=await response.Content.ReadAsStreamAsync(ct);long received=offset;var watch=Stopwatch.StartNew();var last=0L;var buffer=new byte[128*1024];progress(new(received,total,0));await using(var output=new FileStream(partial,FileMode.Append,FileAccess.Write,FileShare.None,buffer.Length,true)){while(true){using var idle=CancellationTokenSource.CreateLinkedTokenSource(ct);idle.CancelAfter(TimeSpan.FromSeconds(45));var n=await input.ReadAsync(buffer.AsMemory(),idle.Token);if(n==0)break;await output.WriteAsync(buffer.AsMemory(0,n),ct);received+=n;if(watch.ElapsedMilliseconds-last>=250){last=watch.ElapsedMilliseconds;progress(new(received,total,(received-offset)/Math.Max(.1,watch.Elapsed.TotalSeconds)));}}}if(total.HasValue&&received!=total.Value)throw new IOException("Download unvollständig.");if(received==0)throw new IOException("Leere Datei.");if(OperatingSystem.IsWindows()&&!WindowsSecurity.MarkDownload(partial))
 state?.Invoke("Dateisystem ohne Herkunftskennzeichnung · Installer wird lokal abgesichert.");
 File.Move(partial,path);File.Delete(meta);await Remember(r,path,ct);progress(new(received,total,(received-offset)/Math.Max(.1,watch.Elapsed.TotalSeconds)));return path;
 }finally{response?.Dispose();}}
}
