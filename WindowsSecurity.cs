using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace BlackmagicLauncher;

// Only Windows. Treat download/cache names and registration data as untrusted.
// These checks reduce the local file-replacement window; they are not a sandbox
// against an attacker running as the same user or administrator.
internal static class WindowsSecurity
{
    const uint ReadAccess = 0x80000000, WriteAccess = 0x40000000;
    const uint ShareRead = 1, ShareWrite = 2, OpenExisting = 3, CreateAlways = 2;
    const uint NamedStreams = 0x00040000, PersistentAcls = 0x00000008;
    const uint Machine = 4, UserManaged = 1, UserUnmanaged = 2;
    const uint UnknownProduct = 1605;
    const string ZoneData = "[ZoneTransfer]\r\nZoneId=3\r\n";
    const string ZoneSuffix = ":Zone.Identifier:$DATA";

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetVolumeInformationW(string root, IntPtr name, uint nameSize, out uint serial,
        out uint maxComponent, out uint flags, IntPtr fs, uint fsSize);
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint MsiGetProductInfoExW(string code, string? userSid, uint context,
        string property, [Out] StringBuilder value, ref uint length);

    internal static bool SafeDirectory(string path)
    {
        try
        {
            for (DirectoryInfo? d = new(Path.GetFullPath(path)); d != null; d = d.Parent)
            {
                var a = File.GetAttributes(d.FullName);
                if ((a & FileAttributes.Directory) == 0 || (a & FileAttributes.ReparsePoint) != 0)
                    return false;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return false; }
    }

    internal static bool SafeRegularFile(string path)
    {
        try
        {
            if (!SafeDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!)) return false;
            var a = File.GetAttributes(path);
            return (a & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return false; }
    }

    static uint VolumeFlags(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path)) ?? throw new IOException("Kein Dateisystem für Installer.");
        if (!GetVolumeInformationW(root, IntPtr.Zero, 0, out _, out _, out uint flags, IntPtr.Zero, 0))
            throw new IOException("Dateisystem-Sicherheitsmerkmale nicht ermittelbar.", new Win32Exception(Marshal.GetLastWin32Error()));
        return flags;
    }

    internal static bool SupportsMark(string path) => (VolumeFlags(path) & NamedStreams) != 0;

    static SafeFileHandle OpenStream(string path, uint access, uint disposition)
        => CreateFileW(path + ZoneSuffix, access, ShareRead, IntPtr.Zero, disposition, 0, IntPtr.Zero);

    // Keep an existing stricter zone. Refuse an unreadable or oversized marker;
    // never remove a marker or use Unblock-File.
    internal static int? ReadZone(string path)
    {
        if (!SafeRegularFile(path)) throw new IOException("Unsicherer Pfad für Windows-Herkunftskennzeichnung.");
        if (!SupportsMark(path)) return null;
        using var handle = OpenStream(path, ReadAccess, OpenExisting);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            if (error == 2 || error == 3) return null;
            throw new IOException("Windows-Herkunftskennzeichnung nicht lesbar.", new Win32Exception(error));
        }
        using var stream = new FileStream(handle, FileAccess.Read);
        if (stream.Length > 16384) throw new IOException("Ungültige Windows-Herkunftskennzeichnung.");
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        var zones = Regex.Matches(reader.ReadToEnd(), @"(?im)^\s*ZoneId\s*=\s*(\d+)\s*$")
            .Cast<Match>().Select(m => int.TryParse(m.Groups[1].Value, out var zone) ? zone : int.MaxValue).ToArray();
        return zones.Length == 0 ? null : zones.Max();
    }

    // FAT/exFAT and other volumes without streams remain usable as download libraries.
    // They will never be the location from which a launcher starts an installer.
    internal static bool MarkDownload(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;
        if (!SafeRegularFile(path)) throw new IOException("Unsicherer Download-Pfad.");
        if (!SupportsMark(path)) return false;
        if (ReadZone(path) is >= 3) return true;
        using (var handle = OpenStream(path, WriteAccess, CreateAlways))
        {
            if (handle.IsInvalid)
                throw new IOException("Windows-Herkunftskennzeichnung konnte nicht gesetzt werden.", new Win32Exception(Marshal.GetLastWin32Error()));
            using var stream = new FileStream(handle, FileAccess.Write);
            stream.Write(Encoding.ASCII.GetBytes(ZoneData));
            stream.Flush(true);
        }
        if (ReadZone(path) != 3) throw new IOException("Windows-Herkunftskennzeichnung nicht bestätigt.");
        return true;
    }

    internal static void RequireInternetMark(string path)
    {
        if (ReadZone(path) != 3)
            throw new IOException("Installer hat keine gültige Internet-Herkunftskennzeichnung oder stammt aus einer gesperrten Zone.");
    }

    internal static void RequireLocalStage(string path)
    {
        if (!SafeDirectory(path) || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed
            || (VolumeFlags(path) & (NamedStreams | PersistentAcls)) != (NamedStreams | PersistentAcls))
            throw new IOException("Kein sicherer lokaler Installationsordner mit Windows-Herkunftskennzeichnung verfügbar.");
    }

    // Prevent ordinary rename/delete of the staging directories while the payload
    // is in use, including intermediate parents. No permanent filesystem changes.
    internal sealed class DirectoryPins : IDisposable
    {
        readonly Dictionary<string, SafeFileHandle> handles = new(StringComparer.OrdinalIgnoreCase);
        public void Pin(string directory)
        {
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            if (handles.ContainsKey(path)) return;
            if (Directory.GetParent(path) is { } parent) Pin(parent.FullName);
            if (!SafeDirectory(path)) throw new IOException("Unsicherer Installer-Arbeitsordner.");
            var handle = CreateFileW(path, 0x80, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting,
                0x02000000 | 0x00200000, IntPtr.Zero); // BACKUP_SEMANTICS | OPEN_REPARSE_POINT
            if (handle.IsInvalid)
            {
                var error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new IOException("Installer-Arbeitsordner konnte nicht gesperrt werden.", new Win32Exception(error));
            }
            if (!SafeDirectory(path)) { handle.Dispose(); throw new IOException("Installer-Arbeitsordner wurde verändert."); }
            handles.Add(path, handle);
        }
        public void Dispose()
        {
            foreach (var handle in handles.Values.Reverse()) handle.Dispose();
            handles.Clear();
        }
    }

    // Copy from the already-open verified source (not its pathname). Record the
    // hash of copied bytes, then compare while holding a deny-write/delete handle.
    internal static async Task<FileStream> StagePayloadAsync(Stream input, string target, long expectedLength)
    {
        if (!SafeDirectory(Path.GetDirectoryName(target)!)) throw new IOException("Unsicherer Installer-Zielordner.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long written = 0;
        var buffer = new byte[128 * 1024];
        await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, true))
        {
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory())) != 0)
            {
                written = checked(written + read);
                if (written > expectedLength) throw new IOException("Installer-Dateigröße stimmt nicht.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read));
            }
            if (written != expectedLength) throw new IOException("Installer-Datei unvollständig.");
            await output.FlushAsync();
        }
        var expected = hash.GetHashAndReset();
        if (!MarkDownload(target)) throw new IOException("Installationsordner unterstützt keine Windows-Herkunftskennzeichnung.");
        RequireInternetMark(target);
        var locked = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read, buffer.Length, true);
        try
        {
            if (!SafeRegularFile(target) || locked.Length != expectedLength ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(locked), expected))
                throw new IOException("Vorbereitete Installer-Datei wurde verändert.");
            locked.Position = 0;
            return locked; // caller owns it until the installer has exited
        }
        catch { locked.Dispose(); throw; }
    }

    internal static bool IsBlackmagicPublisher(string? value) => value != null &&
        Regex.IsMatch(value.Trim(), @"^Blackmagic Design(?: Pty\.? Ltd\.?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static async Task VerifyPublisherAsync(string target)
    {
        // Use the system PowerShell exclusively; no profile, user arguments or
        // script interpolation. Authenticode must validate, not just exist.
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command",
            "$ErrorActionPreference='Stop'; $s=Get-AuthenticodeSignature -LiteralPath $env:BML_INSTALLER; if($s.Status -eq 'Valid' -and $s.SignerCertificate.GetNameInfo([System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -match '^Blackmagic Design(?: Pty\\.? Ltd\\.?)?$'){exit 0}else{exit 1}" })
            psi.ArgumentList.Add(arg);
        psi.Environment["BML_INSTALLER"] = target;
        using var check = Process.Start(psi) ?? throw new IOException("Signaturprüfung nicht gestartet.");
        var stdout = check.StandardOutput.ReadToEndAsync();
        var stderr = check.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await check.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { if (!check.HasExited) check.Kill(); } catch (Exception) { }
            throw new IOException("Signaturprüfung hat zu lange gedauert. Kein automatischer Start.");
        }
        await Task.WhenAll(stdout, stderr);
        if (check.ExitCode != 0)
            throw new IOException("Signatur oder Herausgeber nicht eindeutig verifiziert. Kein automatischer Start.");
    }

    static (uint Status, string Value) ProductProperty(string code, uint context, string property)
    {
        uint length = 4096;
        var value = new StringBuilder((int)length);
        var rc = MsiGetProductInfoExW(code, null, context, property, value, ref length);
        return (rc, rc == 0 ? value.ToString() : "");
    }

    // Only installed, machine-context MSI products are eligible. No execution of
    // UninstallString, no EXE command parsing. Per-user, ambiguous and non-MSI
    // products remain uninstallable through the normal Windows Apps UI.
    internal static string? VerifiedMachineProduct(Installed local, Release release,
        Func<string, uint, string, (uint Status, string Value)> query)
    {
        if (!local.MachineMsi || !Guid.TryParse(local.ProductCode, out var id) || id == Guid.Empty) return null;
        var code = id.ToString("B").ToUpperInvariant();
        if (query(code, UserManaged, "ProductState").Status != UnknownProduct ||
            query(code, UserUnmanaged, "ProductState").Status != UnknownProduct) return null;
        var state = query(code, Machine, "ProductState");
        var name = query(code, Machine, "InstalledProductName");
        var publisher = query(code, Machine, "Publisher");
        if (state.Status != 0 || state.Value != "5" || name.Status != 0 ||
            !string.Equals(name.Value.Trim(), local.Name.Trim(), StringComparison.OrdinalIgnoreCase) ||
            publisher.Status != 0 || !IsBlackmagicPublisher(publisher.Value)) return null;
        var verified = local with { Name = name.Value };
        return ProductIdentity.Match(release, new List<Installed> { verified }) == verified ? code : null;
    }

    internal static string? VerifiedMachineProduct(Installed local, Release release)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try { return VerifiedMachineProduct(local, release, ProductProperty); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or Win32Exception)
        { return null; }
    }

    internal static ProcessStartInfo UninstallStart(string verifiedCode)
    {
        if (!Guid.TryParseExact(verifiedCode, "B", out var id) || id == Guid.Empty)
            throw new IOException("Ungültiger MSI-Produktcode.");
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
        { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory };
        psi.ArgumentList.Add("/x");
        psi.ArgumentList.Add(id.ToString("B"));
        psi.ArgumentList.Add("/norestart");
        return psi;
    }

    internal static async Task RunRegressionTests()
    {
        void Assert(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Security regression: " + name);
            Console.WriteLine("PASS " + name);
        }
        var release = new Release("desktop-video", "Desktop Video 16.6", new Version(16, 6), 255, "test", "", "", DateTime.UnixEpoch, false, false);
        var local = new Installed("Blackmagic Desktop Video", new Version(16, 6), null,
            "untrusted registry command", "{e5479474-32f8-4d7c-aafc-3a65b7cc8ac0}", true);
        (uint, string) Query(string code, uint context, string property)
            => context != Machine ? (UnknownProduct, "") : property switch
            {
                "ProductState" => (0u, "5"), "InstalledProductName" => (0u, local.Name),
                "Publisher" => (0u, "Blackmagic Design Pty Ltd"), _ => (1608u, "")
            };
        Assert(VerifiedMachineProduct(local, release, Query) != null, "machine MSI identity and publisher");
        Assert(VerifiedMachineProduct(local with { MachineMsi = false }, release, Query) == null, "per-user registration blocked");
        Assert(VerifiedMachineProduct(local with { ProductCode = "not-a-guid" }, release, Query) == null, "invalid product code blocked");
        Assert(VerifiedMachineProduct(local, release, (c, x, p) => x != Machine ? (0u, "5") : Query(c, x, p)) == null, "ambiguous MSI context blocked");
        Assert(VerifiedMachineProduct(local, release, (c, x, p) => x == Machine && p == "Publisher" ? (0u, "Not Blackmagic Design") : Query(c, x, p)) == null, "publisher spoof blocked");
        Assert(VerifiedMachineProduct(local, release, (c, x, p) => x == Machine && p == "InstalledProductName" ? (0u, "Other product") : Query(c, x, p)) == null, "mismatched MSI identity blocked");
        Assert(VerifiedMachineProduct(local, release, (c, x, p) => x == Machine && p == "ProductState" ? (0u, "1") : Query(c, x, p)) == null, "advertised MSI blocked");
        Assert(IsBlackmagicPublisher("Blackmagic Design Pty. Ltd.") && !IsBlackmagicPublisher("Blackmagic Design Fake"), "exact approved publisher");
        if (!OperatingSystem.IsWindows()) return;
        var path = Path.Combine(Path.GetTempPath(), "bml-security-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            RequireLocalStage(path);
            var partial = Path.Combine(path, "download.part");
            var downloaded = Path.Combine(path, "download.zip");
            File.WriteAllText(partial, "test bytes");
            Assert(MarkDownload(partial) && ReadZone(partial) == 3, "new download marked before rename");
            File.Move(partial, downloaded);
            Assert(ReadZone(downloaded) == 3 && File.ReadAllText(downloaded) == "test bytes", "mark survives rename without changing bytes");
            var file = Path.Combine(path, "unsigned.exe");
            using (var pins = new DirectoryPins())
            {
                pins.Pin(path);
                using var input = new MemoryStream(Encoding.UTF8.GetBytes("not an executable"));
                using var locked = await StagePayloadAsync(input, file, input.Length);
                Assert(ReadZone(file) == 3, "staged payload has internet zone");
                bool writeBlocked = false;
                try { using var other = File.Open(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
                catch (IOException) { writeBlocked = true; }
                Assert(writeBlocked, "staged file denies write");
                bool deleteBlocked = false;
                try { File.Delete(file); }
                catch (IOException) { deleteBlocked = true; }
                catch (UnauthorizedAccessException) { deleteBlocked = true; }
                Assert(deleteBlocked, "staged file denies delete");
                bool rejected = false;
                try { await VerifyPublisherAsync(file); }
                catch (IOException) { rejected = true; }
                Assert(rejected, "unsigned installer rejected");
            }
            using (var handle = OpenStream(file, WriteAccess, CreateAlways))
            using (var stream = new FileStream(handle, FileAccess.Write))
                stream.Write(Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=4\r\n"));
            Assert(MarkDownload(file) && ReadZone(file) == 4, "stricter zone not lowered");
            bool blocked = false;
            try { RequireInternetMark(file); } catch (IOException) { blocked = true; }
            Assert(blocked, "restricted zone blocks automatic start");
            var psi = UninstallStart(VerifiedMachineProduct(local, release, Query)!);
            Assert(psi.FileName == Path.Combine(Environment.SystemDirectory, "msiexec.exe") &&
                psi.ArgumentList.Count == 3 && psi.ArgumentList[0] == "/x" && psi.ArgumentList[2] == "/norestart",
                "uninstall only fixed system MSI command");
            Assert(VerifiedMachineProduct(local, release) == null, "unregistered real MSI code rejected");
        }
        finally { Directory.Delete(path, true); }
        Console.WriteLine("PASS Windows security update 1");
    }
}
