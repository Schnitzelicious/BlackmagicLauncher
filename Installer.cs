using System.Diagnostics;
using System.IO.Compression;
namespace BlackmagicLauncher;
static class Installer {
 [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
 internal static string DownloadsFolder(){if(OperatingSystem.IsWindows()){IntPtr ptr=IntPtr.Zero;try{var id=new Guid("374DE290-123F-4565-9164-39C4925E467B");if(SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out ptr)==0&&System.Runtime.InteropServices.Marshal.PtrToStringUni(ptr) is string path&&!string.IsNullOrWhiteSpace(path))return path;}catch{}finally{if(ptr!=IntPtr.Zero)System.Runtime.InteropServices.Marshal.FreeCoTaskMem(ptr);}}return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");}
 internal static bool ReservedWindowsName(string name){var stem=name.Split('.')[0].TrimEnd(' ');return new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(stem,StringComparer.OrdinalIgnoreCase);}
 static string Work(string path)=>Path.Combine(Catalog.Root,"InstallerWorkWindows",Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..32]);
 static ZipArchiveEntry[] Candidates(ZipArchive zip)=>zip.Entries.Where(e=>!string.IsNullOrEmpty(e.Name)&&new[]{".exe",".msi"}.Contains(Path.GetExtension(e.Name),StringComparer.OrdinalIgnoreCase)&&!e.Name.Contains("uninstall",StringComparison.OrdinalIgnoreCase)&&!e.Name.Contains("unins",StringComparison.OrdinalIgnoreCase)&&!e.Name.Contains("deinstall",StringComparison.OrdinalIgnoreCase)&&!e.FullName.StartsWith("__MACOSX/",StringComparison.OrdinalIgnoreCase)).ToArray();
 static bool ValidEntry(string path){if(string.IsNullOrEmpty(path)||path.Contains('\\')||path.Contains(':')||path.StartsWith('/'))return false;return path.TrimEnd('/').Split('/').All(s=>s.Length>0&&s!="."&&s!=".."&&!s.EndsWith(' ')&&!s.EndsWith('.')&&!ReservedWindowsName(s)&&s.IndexOfAny(new[]{'<','>','"','|','?','*','\0'})<0&&!s.Any(char.IsControl));}
 static void ValidateArchive(ZipArchive zip){var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var e in zip.Entries){if(!ValidEntry(e.FullName)||!names.Add(e.FullName.TrimEnd('/'))||((e.ExternalAttributes>>16)&0xF000)==0xA000||(e.ExternalAttributes&0x400)!=0)throw new IOException("Unsicherer oder doppelter Archivpfad.");}}
 internal static List<MacInstaller.Component> Inspect(string path,Release release){
 if(!Path.GetExtension(path).Equals(".zip",StringComparison.OrdinalIgnoreCase))return new();
 using var zip=ZipFile.OpenRead(path);ValidateArchive(zip);var entries=Candidates(zip);if(entries.Length==0)throw new IOException("ZIP enthält keinen EXE-/MSI-Installer.");
 var result=new List<MacInstaller.Component>();var family=ProductIdentity.Family(MainWindow.TitleOf(release));foreach(var entry in entries){
 var stem=Path.GetFileNameWithoutExtension(entry.Name).Replace('_',' ').Replace('-',' ');var match=System.Text.RegularExpressions.Regex.Match(stem,@"\d+(?:\.\d+){1,3}");Version? version=null;if(match.Success)Version.TryParse(match.Value,out version);
 var name=match.Success?stem[..match.Index].Trim():stem;name=System.Text.RegularExpressions.Regex.Replace(name,@"\s+(?:Windows|Win64|x64|Setup|Installer|Install)$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();var sameProduct=ProductIdentity.Family(name)==family;bool main=sameProduct&&version!=null&&MacInstaller.Confirmed(new("", "", "",release.Version,true),new("",version,null));result.Add(new(entry.FullName,entry.Name,main?MainWindow.TitleOf(release):name,main?release.Version:version,main));}
 if(result.Count(x=>x.Main)!=1)result=result.Select(x=>x with{Main=false}).ToList();return result.OrderByDescending(x=>x.Main).ToList();
 }
 internal static async Task<bool> Cleanup(string source){if(OperatingSystem.IsMacOS())return await MacInstaller.Cleanup(source);var work=Work(source);if(!Directory.Exists(work))return true;try{if((File.GetAttributes(work)&FileAttributes.ReparsePoint)!=0)return false;var dirs=new Stack<string>();dirs.Push(work);while(dirs.Count>0){var dir=dirs.Pop();foreach(var entry in Directory.EnumerateFileSystemEntries(dir)){var attr=File.GetAttributes(entry);if((attr&FileAttributes.ReparsePoint)!=0)return false;if((attr&FileAttributes.Directory)!=0)dirs.Push(entry);}}Directory.Delete(work,true);return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
 internal static void RunRegressionTests(){void Assert(bool ok,string name){if(!ok)throw new InvalidOperationException("Regression: "+name);Console.WriteLine("PASS "+name);}var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".zip");try{using(var zip=ZipFile.Open(path,ZipArchiveMode.Create)){zip.CreateEntry("Multibridge 7.9.4.exe");zip.CreateEntry("Media Express 2.3.msi");zip.CreateEntry("Uninstall.exe");}var release=new Release("multibridge","Multibridge 7.9.4",new Version(7,9,4,0),255,"test","","",DateTime.UnixEpoch,false,false);var options=Inspect(path,release);Assert(options.Count==2&&options[0].Main&&!options[1].Main,"Windows multiple installers and uninstall exclusion");Assert(!ValidEntry("../bad.exe")&&!ValidEntry("C:/bad.exe")&&!ValidEntry("CON.exe")&&!ValidEntry("folder/evil.exe:stream")&&ValidEntry("Folder/setup.exe"),"Windows archive path safety");Assert(ReservedWindowsName("NUL.exe")&&!ReservedWindowsName("Videohub"),"Windows reserved filenames");}finally{File.Delete(path);}}

 // Only delete a private preparation directory if no installer was started.
 // Never follow a reparse point or clean the user's reusable download library.
 static void DiscardUnstartedStage(string root)
 {
     try
     {
         if (!WindowsSecurity.SafeDirectory(root)) return;
         var pending = new Stack<string>();
         pending.Push(root);
         while (pending.Count > 0)
         {
             var dir = pending.Pop();
             foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
             {
                 var attr = File.GetAttributes(entry);
                 if ((attr & FileAttributes.ReparsePoint) != 0) return;
                 if ((attr & FileAttributes.Directory) != 0) pending.Push(entry);
             }
         }
         Directory.Delete(root, true);
     }
     catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
 }

 static void CheckRunningBlackmagic()
 {
     // Never close or kill somebody's running production software.
     var names=new[]{"Resolve","Fusion","ATEM Software Control","ATEM Setup","Desktop Video Setup","Blackmagic Videohub Setup","HyperDeck Setup","Blackmagic RAW Player","Blackmagic Camera Setup","Blackmagic Converter Utility"};
     foreach(var name in names)
     {
         var running=Process.GetProcessesByName(name);
         try
         {
             if(running.Length>0)throw new IOException("Blackmagic-Software läuft noch: "+name+". Bitte schließen und Installer erneut starten.");
         }
         finally{foreach(var p in running)p.Dispose();}
     }
 }

 public static async Task<int> Run(Release release, string file, Action<string> state, Func<bool> canStart, string? selected=null)
 {
     if(OperatingSystem.IsMacOS())return await MacInstaller.Run(file,state,canStart,selected);
     if(!OperatingSystem.IsWindows())throw new IOException("Installer-Start nur unter Windows.");
     if(!canStart())throw new OperationCanceledException("Launcher wird geschlossen.");
     CheckRunningBlackmagic();
     var ext=Path.GetExtension(file).ToLowerInvariant();
     if(ext is not (".zip" or ".exe" or ".msi"))throw new IOException("Nicht unterstützter Windows-Installer.");
     var work=Work(file);
     var root=Path.Combine(work,Guid.NewGuid().ToString("N"));
     var staged=new Dictionary<string,FileStream>(StringComparer.OrdinalIgnoreCase);
     using var pins=new WindowsSecurity.DirectoryPins();
     bool started=false;
     try
     {
         Directory.CreateDirectory(work);
         WindowsSecurity.RequireLocalStage(work);
         pins.Pin(work);
         // Resolve a fresh private destination. Never run from a USB drive, a
         // network share, a stale extraction folder or the download directory.
         Directory.CreateDirectory(root);
         pins.Pin(root);
         string target;
         state("Download-Integrität wird geprüft …");
         using(var source=await DirectDownload.OpenVerifiedAsync(release,file,CancellationToken.None))
         {
             if(WindowsSecurity.ReadZone(file) is >=4)
                 throw new IOException("Windows kennzeichnet den Download als gesperrte Herkunft. Kein automatischer Start.");
             // All existing cache data is reused; missing ADS on USB/read-only
             // storage is handled by applying the mark to the local stage.
             if(ext==".zip")
             {
                 state("ZIP wird sicher entpackt …");
                 using var archive=new ZipArchive(source,ZipArchiveMode.Read,true);
                 ValidateArchive(archive);
                 var candidates=Candidates(archive);
                 var entry=selected!=null?candidates.SingleOrDefault(e=>e.FullName==selected):candidates.Length==1?candidates[0]:null;
                 if(entry==null)throw new IOException("Installer nicht eindeutig. Bitte Auswahl prüfen.");
                 long needed=0;
                 foreach(var e in archive.Entries)
                 {
                     checked{needed+=e.Length;}
                     var dest=Path.GetFullPath(Path.Combine(root,e.FullName));
                     if(!dest.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                         throw new IOException("Unsicherer Archivpfad.");
                 }
                 if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace<needed)
                     throw new IOException("Nicht genug lokaler Speicher zum Entpacken.");
                 foreach(var e in archive.Entries)
                 {
                     if(!canStart())throw new OperationCanceledException("Launcher wird geschlossen.");
                     var dest=Path.GetFullPath(Path.Combine(root,e.FullName));
                     if(string.IsNullOrEmpty(e.Name))
                     {
                         if(e.Length!=0)throw new IOException("Ungültiger Verzeichniseintrag im ZIP.");
                         Directory.CreateDirectory(dest);
                         pins.Pin(dest);
                         continue;
                     }
                     var directory=Path.GetDirectoryName(dest)!;
                     Directory.CreateDirectory(directory);
                     pins.Pin(directory);
                     using var input=e.Open();
                     staged.Add(dest,await WindowsSecurity.StagePayloadAsync(input,dest,e.Length));
                 }
                 target=Path.GetFullPath(Path.Combine(root,entry.FullName));
             }
             else
             {
                 state("Installer wird lokal abgesichert …");
                 var name=Path.GetFileName(file);
                 if(!ValidEntry(name))throw new IOException("Unsicherer Installer-Dateiname.");
                 if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace<source.Length)
                     throw new IOException("Nicht genug lokaler Speicher für die sichere Installation.");
                 target=Path.Combine(root,name);
                 staged.Add(target,await WindowsSecurity.StagePayloadAsync(source,target,source.Length));
             }
         }
         // The same protected target stays locked during Authenticode validation,
         // process creation and installer exit; archive companions are locked too.
         if(!staged.ContainsKey(target)||!WindowsSecurity.SafeRegularFile(target))
             throw new IOException("Vorbereiteter Installer nicht bestätigt.");
         state("Digitale Signatur wird geprüft …");
         WindowsSecurity.RequireInternetMark(target);
         await WindowsSecurity.VerifyPublisherAsync(target);
         CheckRunningBlackmagic();
         if(!canStart())throw new OperationCanceledException("Launcher wird geschlossen.");
         // Reject any additional files or reparse points introduced into the stage.
         var directories=new Stack<string>();
         directories.Push(root);
         int count=0;
         while(directories.Count>0)
         {
             var dir=directories.Pop();
             if(!WindowsSecurity.SafeDirectory(dir))throw new IOException("Installer-Arbeitsordner wurde verändert.");
             foreach(var path in Directory.EnumerateFileSystemEntries(dir))
             {
                 var attr=File.GetAttributes(path);
                 if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("Installer-Arbeitsordner wurde verändert.");
                 if((attr&FileAttributes.Directory)!=0)directories.Push(path);
                 else if(!staged.ContainsKey(path))throw new IOException("Unerwartete Datei im Installer-Arbeitsordner.");
                 else count++;
             }
         }
         if(count!=staged.Count)throw new IOException("Installer-Arbeitsordner wurde verändert.");
         WindowsSecurity.RequireInternetMark(target);
         if(!canStart())throw new OperationCanceledException("Launcher wird geschlossen.");
         state("Installation läuft …");
         var msi=Path.GetExtension(target).Equals(".msi",StringComparison.OrdinalIgnoreCase);
         var start=new ProcessStartInfo(msi?Path.Combine(Environment.SystemDirectory,"msiexec.exe"):target)
         {UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)!};
         if(msi){start.ArgumentList.Add("/i");start.ArgumentList.Add(target);start.ArgumentList.Add("/norestart");}
         using var installer=Process.Start(start)??throw new IOException("Installer nicht gestartet.");
         started=true;
         await installer.WaitForExitAsync();
         return installer.ExitCode;
     }
     finally
     {
         foreach(var handle in staged.Values)handle.Dispose();
         pins.Dispose();
         if(!started)DiscardUnstartedStage(root);
     }
 }
}
