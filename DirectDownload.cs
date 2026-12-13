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
 static string Folder(Release r)=>Path.Combine(Catalog.Root,"Downloads",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(r.Id)))[..24]);
 public static void Clear(Release r){var folder=Folder(r);foreach(var name in new[]{"payload.part","resume.json"}){var path=Path.Combine(folder,name);if(File.Exists(path))File.Delete(path);}}
 public static async Task<string> Run(Release r,Action<Transfer> progress,CancellationToken ct){
 if(r.Registration||r.Terms)throw new InvalidOperationException("Registrierung oder Lizenzannahme erforderlich. Bitte die offizielle Downloadseite im Menü öffnen.");
 using var request=new HttpRequestMessage(HttpMethod.Post,Safe("https://www.blackmagicdesign.com/api/register/us/download/"+Uri.EscapeDataString(r.Id))){Content=JsonContent.Create(new{country="us",platform=Catalog.PlatformName,product=r.Product})};
 request.Headers.UserAgent.ParseAdd("Mozilla/5.0");request.Headers.Referrer=new Uri("https://www.blackmagicdesign.com/support");
 using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(45));
 using var reply=await Client.SendAsync(request,timeout.Token);reply.EnsureSuccessStatusCode();var raw=(await reply.Content.ReadAsStringAsync(timeout.Token)).Trim();if(raw.StartsWith('"'))raw=JsonSerializer.Deserialize<string>(raw)??"";var url=Safe(raw);
 var folder=Folder(r);Directory.CreateDirectory(folder);var partial=Path.Combine(folder,"payload.part");var meta=Path.Combine(folder,"resume.json");ResumeInfo? previous=null;try{if(File.Exists(meta))previous=JsonSerializer.Deserialize<ResumeInfo>(File.ReadAllText(meta));}catch{} long offset=File.Exists(partial)&&previous!=null&&!string.IsNullOrEmpty(previous.Validator)?new FileInfo(partial).Length:0;
 HttpResponseMessage? response=null;try{for(int i=0;i<8;i++){using var get=new HttpRequestMessage(HttpMethod.Get,url);if(offset>0){get.Headers.Range=new RangeHeaderValue(offset,null);get.Headers.TryAddWithoutValidation("If-Range",previous!.Validator);}response=await Client.SendAsync(get,HttpCompletionOption.ResponseHeadersRead,timeout.Token);if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){var next=response.Headers.Location??throw new IOException("Weiterleitung ohne Ziel.");url=Safe(new Uri(url,next).AbsoluteUri);response.Dispose();response=null;continue;}break;}
 if(response==null)throw new IOException("Zu viele Weiterleitungen.");if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable)throw new IOException("Server akzeptiert den gespeicherten Bereich nicht. Bitte Abbrechen und neu herunterladen.");response.EnsureSuccessStatusCode();var name=response.Content.Headers.ContentDisposition?.FileNameStar??response.Content.Headers.ContentDisposition?.FileName??Uri.UnescapeDataString(url.Segments.Last());name=Path.GetFileName(name.Trim('"'));if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||!(OperatingSystem.IsMacOS()?new[]{".zip",".dmg",".pkg"}:new[]{".zip",".exe",".msi"}).Contains(Path.GetExtension(name),StringComparer.OrdinalIgnoreCase))throw new IOException("Unerwarteter Dateityp.");
 if(response.StatusCode==HttpStatusCode.PartialContent){if(offset==0||response.Content.Headers.ContentRange?.From!=offset)throw new IOException("Ungültiger Fortsetzungsbereich.");}else offset=0;
 var etag=response.Headers.ETag;var modified=response.Content.Headers.LastModified;var validator=etag!=null&&!etag.IsWeak?etag.ToString():modified?.ToString("R")??"";var total=response.Content.Headers.ContentRange?.Length??response.Content.Headers.ContentLength; if(offset>0&&(previous!.Name!=name||previous.Validator!=validator||(previous.Total.HasValue&&total.HasValue&&previous.Total!=total)))throw new IOException("Datei auf dem Server geändert. Bitte abbrechen und neu starten.");
 var path=Path.Combine(folder,name);if(File.Exists(path))path=Path.Combine(folder,Guid.NewGuid().ToString("N")[..8]+"-"+name);if(total.HasValue&&new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace<total.Value-offset)throw new IOException("Nicht genug Speicherplatz.");
 // Truncate before recording new metadata, so old bytes cannot be paired with a new validator.
 if(offset==0){using(var reset=File.Create(partial)){} }File.WriteAllText(meta,JsonSerializer.Serialize(new ResumeInfo(name,validator,etag!=null&&!etag.IsWeak,total)));
 using var input=await response.Content.ReadAsStreamAsync(ct);long received=offset;var watch=Stopwatch.StartNew();var last=0L;var buffer=new byte[128*1024];progress(new(received,total,0));await using(var output=new FileStream(partial,FileMode.Append,FileAccess.Write,FileShare.None,buffer.Length,true)){while(true){using var idle=CancellationTokenSource.CreateLinkedTokenSource(ct);idle.CancelAfter(TimeSpan.FromSeconds(45));var n=await input.ReadAsync(buffer.AsMemory(),idle.Token);if(n==0)break;await output.WriteAsync(buffer.AsMemory(0,n),ct);received+=n;if(watch.ElapsedMilliseconds-last>=250){last=watch.ElapsedMilliseconds;progress(new(received,total,(received-offset)/Math.Max(.1,watch.Elapsed.TotalSeconds)));}}}if(total.HasValue&&received!=total.Value)throw new IOException("Download unvollständig.");if(received==0)throw new IOException("Leere Datei.");File.Move(partial,path);File.Delete(meta);progress(new(received,total,(received-offset)/Math.Max(.1,watch.Elapsed.TotalSeconds)));return path;
 }finally{response?.Dispose();}}
}
