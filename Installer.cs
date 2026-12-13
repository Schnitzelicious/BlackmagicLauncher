using System.Diagnostics;
using System.IO.Compression;
namespace BlackmagicLauncher;
static class Installer {
 public static async Task<int> Run(string file,Action<string> state,Func<bool> canStart){
 if(OperatingSystem.IsMacOS())return await MacInstaller.Run(file,state,canStart);
 if(!OperatingSystem.IsWindows())throw new IOException("Installer-Start nur unter Windows.");
 string target=file;
 if(Path.GetExtension(file).Equals(".zip",StringComparison.OrdinalIgnoreCase)){
 var root=Path.Combine(Path.GetDirectoryName(file)!,"extract-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
 using(var archive=ZipFile.OpenRead(file)){
 long needed=0;foreach(var e in archive.Entries){checked{needed+=e.Length;}var dest=Path.GetFullPath(Path.Combine(root,e.FullName));if(!dest.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||e.FullName.Contains(':')||((e.ExternalAttributes>>16)&0xF000)==0xA000)throw new IOException("Unsicherer Archivpfad.");}
 if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace<needed)throw new IOException("Nicht genug Speicher zum Entpacken.");archive.ExtractToDirectory(root);}
 var candidates=Directory.GetFiles(root,"*",SearchOption.AllDirectories).Where(p=>new[]{".exe",".msi"}.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase)).ToArray();
 var named=candidates.Where(p=>Path.GetFileNameWithoutExtension(p).Contains("setup",StringComparison.OrdinalIgnoreCase)||Path.GetFileNameWithoutExtension(p).Contains("installer",StringComparison.OrdinalIgnoreCase)).ToArray();
 target=candidates.Length==1?candidates[0]:named.Length==1?named[0]:throw new IOException("Installer nicht eindeutig. Bitte Downloadordner prüfen.");}
 state("Digitale Signatur wird geprüft …");
 var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
 psi.ArgumentList.Add("-NoProfile");psi.ArgumentList.Add("-NonInteractive");psi.ArgumentList.Add("-Command");psi.ArgumentList.Add("$s=Get-AuthenticodeSignature -LiteralPath $env:BML_INSTALLER; if($s.Status -eq 'Valid' -and $s.SignerCertificate.GetNameInfo([System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -match '^Blackmagic Design(?: Pty\\.? Ltd\\.?)?$'){exit 0}else{exit 1}");psi.Environment["BML_INSTALLER"]=target;
 using(var check=Process.Start(psi)??throw new IOException("Signaturprüfung nicht gestartet.")){await check.WaitForExitAsync();if(check.ExitCode!=0)throw new IOException("Signatur oder Herausgeber nicht eindeutig verifiziert. Kein automatischer Start.");}
 // Conservative check for known Blackmagic UI processes. Never terminate applications.
 var names=new[]{"Resolve","Fusion","ATEM Software Control","ATEM Setup","Desktop Video Setup","Blackmagic Videohub Setup","HyperDeck Setup","Blackmagic RAW Player","Blackmagic Camera Setup","Blackmagic Converter Utility"};
 foreach(var name in names){var running=Process.GetProcessesByName(name);try{if(running.Length>0)throw new IOException("Blackmagic-Software läuft noch: "+name+". Bitte schließen und Installer erneut starten.");}finally{foreach(var p in running)p.Dispose();}}
 if(!canStart())throw new OperationCanceledException("Launcher wird geschlossen.");state("Installation läuft …");var start=new ProcessStartInfo(target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)!};using var installer=Process.Start(start)??throw new IOException("Installer nicht gestartet.");await installer.WaitForExitAsync();return installer.ExitCode;
 }
}
