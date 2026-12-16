using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace OpenDFT
{
    public sealed class UsbPnpAuditItem
    {
        public string Name { get; set; }
        public string PnpDeviceId { get; set; }
        public int ErrorCode { get; set; }
    }

    public sealed class InfDriverMetadata
    {
        public string InfPath { get; set; }
        public string Provider { get; set; }
        public string DriverVer { get; set; }
        public string ClassName { get; set; }
        public string HardwareVids { get; set; }
        public bool HasCatalog { get; set; }
    }

    internal static class GoogleUsbDriver
    {
        internal const string Terms = "https://developer.android.com/studio/run/win-usb";
        internal const string FileName = "usb_driver_r13-windows.zip";
        private const string Url = "https://dl.google.com/android/repository/" + FileName;
        private const long PackageSize = 8682039;
        private const string PackageHash = "360B01D3DFB6C41621A3A64AE570DFAC2C9A40CCA1B5A1F136AE90D02F5E9E0B";
        internal static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenDFT", "Drivers");

        private static bool Matches(Stream stream, long size, string hash)
        {
            if (stream.Length != size) return false;
            stream.Position = 0;
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").Equals(hash, StringComparison.OrdinalIgnoreCase);
        }

        internal static void Verify(Stream stream)
        {
            if (!Matches(stream, PackageSize, PackageHash))
                throw new InvalidDataException("Google USB Driver r13 size or SHA-256 mismatch.");
        }

        internal static string ImportLocal(string appDir, string folder, Func<bool> cancelled)
        {
            string target = Path.Combine(folder, FileName);
            foreach (string root in new[] { folder, appDir, Path.Combine(appDir, "drivers") })
            {
                if (!Directory.Exists(root)) continue;
                foreach (string path in Directory.GetFiles(root, "*" + FileName))
                {
                    if (cancelled()) throw new OperationCanceledException();
                    using (var input = File.OpenRead(path))
                    {
                        if (!Matches(input, PackageSize, PackageHash)) continue;
                        if (string.Equals(path, target, StringComparison.OrdinalIgnoreCase)) return target;
                        input.Position = 0;
                        return SaveVerified(input, target, PackageSize, PackageHash, cancelled);
                    }
                }
            }
            return null;
        }

        internal static string Download(Func<bool> cancelled)
        {
            // The app targets legacy .NET Framework. Use Windows' current TLS policy.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.SystemDefault;
            var request = (HttpWebRequest)WebRequest.Create(Url);
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 15000;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK ||
                    (response.ContentLength >= 0 && response.ContentLength != PackageSize))
                    throw new InvalidDataException("Unexpected response from Google. Check the official driver page.");
                using (var input = response.GetResponseStream())
                    return SaveVerified(input, Path.Combine(Folder, FileName), PackageSize, PackageHash, cancelled);
            }
        }

        internal static string SaveVerified(Stream input, string target, long size, string hash, Func<bool> cancelled)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string partial = target + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    byte[] buffer = new byte[81920];
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (cancelled()) throw new OperationCanceledException();
                        if (output.Length + read > size) throw new InvalidDataException("Driver ZIP exceeds expected size.");
                        output.Write(buffer, 0, read);
                    }
                    if (!Matches(output, size, hash)) throw new InvalidDataException("Driver ZIP size or SHA-256 mismatch.");
                }
                if (cancelled()) throw new OperationCanceledException();
                if (File.Exists(target)) File.Replace(partial, target, null);
                else File.Move(partial, target);
                return target;
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }
    }

    public static class DriverService
    {
        private const int MaxZipEntries = 200;
        private const long MaxZipUncompressedBytes = 64L * 1024 * 1024;

        public static List<UsbPnpAuditItem> ListUsbAndProblemDevices()
        {
            var items = new List<UsbPnpAuditItem>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity " +
                    "WHERE ConfigManagerErrorCode <> 0 OR PNPDeviceID LIKE '%VID_18D1%' " +
                    "OR PNPDeviceID LIKE '%VID_05C6%' OR PNPDeviceID LIKE '%VID_2717%' " +
                    "OR PNPDeviceID LIKE '%VID_0E8D%' OR PNPDeviceID LIKE '%VID_04E8%' OR PNPDeviceID LIKE '%VID_1782%'"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string pnp = Convert.ToString(obj["PNPDeviceID"] ?? "");
                        int err;
                        if (!int.TryParse(Convert.ToString(obj["ConfigManagerErrorCode"]), out err)) err = -1;
                        if (err != 0 || pnp.IndexOf("USB\\", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            items.Add(new UsbPnpAuditItem
                            {
                                Name = Convert.ToString(obj["Name"] ?? "(Unknown USB Device)"),
                                PnpDeviceId = pnp,
                                ErrorCode = err
                            });
                        }
                    }
                }
            }
            catch (ManagementException ex)
            {
                throw new IOException("Windows driver scan failed: " + ex.Message, ex);
            }
            return items;
        }

        public static InfDriverMetadata ParseInfMetadata(string infPath)
        {
            if (string.IsNullOrWhiteSpace(infPath) || !File.Exists(infPath))
                throw new FileNotFoundException("INF file not found.", infPath);

            string content = File.ReadAllText(infPath);
            var strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inStrings = false;
            foreach (var rawLine in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.StartsWith(";") || line.Length == 0) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    inStrings = line.Equals("[Strings]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inStrings) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim().Trim('"');
                strings[key] = val;
            }

            Func<string, string> resolve = v =>
            {
                if (string.IsNullOrEmpty(v)) return "-";
                if (v.Length >= 3 && v[0] == '%' && v[v.Length - 1] == '%')
                {
                    string mapped;
                    if (strings.TryGetValue(v.Substring(1, v.Length - 2), out mapped)) return mapped;
                }
                return v;
            };

            Func<string, string> readField = key =>
            {
                var m = Regex.Match(content, @"^\s*" + Regex.Escape(key) + @"\s*=\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                return m.Success ? resolve(m.Groups[1].Value.Trim()) : "-";
            };

            var vids = Regex.Matches(content, @"VID_[0-9A-F]{4}", RegexOptions.IgnoreCase)
                .Cast<Match>()
                .Select(m => m.Value.ToUpperInvariant())
                .Distinct()
                .ToList();

            string dir = Path.GetDirectoryName(infPath) ?? "";
            bool hasCat = Directory.Exists(dir) && Directory.GetFiles(dir, "*.cat", SearchOption.TopDirectoryOnly).Length > 0;

            return new InfDriverMetadata
            {
                InfPath = infPath,
                Provider = readField("Provider"),
                DriverVer = readField("DriverVer"),
                ClassName = readField("Class"),
                HardwareVids = vids.Count > 0 ? string.Join(", ", vids) : "None detected",
                HasCatalog = hasCat
            };
        }

        public static List<string> ExtractDriverZipSafely(string zipPath, string destinationDir, Func<bool> cancelled = null)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
                throw new FileNotFoundException("Driver ZIP file not found.", zipPath);

            using (var fs = File.OpenRead(zipPath))
            {
                if (fs.ReadByte() != 'P' || fs.ReadByte() != 'K')
                    throw new InvalidDataException("Invalid ZIP archive header.");
            }

            if (Directory.Exists(destinationDir) || File.Exists(destinationDir))
                throw new IOException("Driver extraction requires a new folder.");
            Directory.CreateDirectory(destinationDir);

            string fullBase = Path.GetFullPath(destinationDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            int entryCount = 0;
            long totalBytes = 0;

            var buffer = new byte[81920];
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in archive.Entries)
                {
                    if (cancelled != null && cancelled()) throw new OperationCanceledException();
                    if (++entryCount > MaxZipEntries)
                        throw new InvalidDataException("Driver archive contains too many entries.");

                    string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    if (Path.IsPathRooted(relative) || relative.Contains(":") ||
                        relative.Split(Path.DirectorySeparatorChar).Any(part => part == ".."))
                        throw new InvalidDataException("Unsafe archive path rejected: " + entry.FullName);
                    string target = Path.GetFullPath(Path.Combine(destinationDir, relative));
                    if (!target.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unsafe archive path rejected: " + entry.FullName);

                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        Directory.CreateDirectory(target);
                        continue;
                    }

                    if (entry.Length > MaxZipUncompressedBytes - totalBytes)
                        throw new InvalidDataException("Driver archive exceeds maximum allowed size.");

                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var input = entry.Open())
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                    {
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (cancelled != null && cancelled()) throw new OperationCanceledException();
                            totalBytes += read;
                            if (totalBytes > MaxZipUncompressedBytes || output.Length + read > entry.Length)
                                throw new InvalidDataException("Invalid driver archive size.");
                            output.Write(buffer, 0, read);
                        }
                        if (output.Length != entry.Length) throw new InvalidDataException("Incomplete driver archive entry.");
                    }
                }
            }

            var infs = Directory.GetFiles(destinationDir, "*.inf", SearchOption.AllDirectories).ToList();
            if (infs.Count == 0)
                throw new InvalidDataException("No .inf driver files found inside the selected archive.");
            return infs;
        }

        public static List<string> FindLocalDriverPackages()
        {
            var found = new List<string>();
            var roots = new[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "drivers"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "extras", "google", "usb_driver")
            };
            foreach (var root in roots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    foreach (var inf in Directory.GetFiles(root, "*.inf", SearchOption.AllDirectories))
                        found.Add(inf);
                }
                catch { }
            }
            return found;
        }

        internal static bool InstallSucceeded(int code)
        {
            return code == 0 || code == 3010 || code == 1641;
        }

        public static int InstallDriverInfElevated(string infPath)
        {
            if (string.IsNullOrWhiteSpace(infPath) || !File.Exists(infPath) ||
                !string.Equals(Path.GetExtension(infPath), ".inf", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Valid .inf driver file is required.");

            string sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string pnpUtil = Path.Combine(sysDir, "pnputil.exe");
            if (!File.Exists(pnpUtil))
                throw new FileNotFoundException("Windows pnputil.exe not found.", pnpUtil);

            var psi = new ProcessStartInfo
            {
                FileName = pnpUtil,
                Arguments = "/add-driver \"" + infPath.Replace("\"", "") + "\" /install",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Normal
            };
            using (var proc = Process.Start(psi))
            {
                if (proc == null) throw new IOException("Failed to start pnputil.exe.");
                proc.WaitForExit(120000);
                if (!proc.HasExited)
                {
                    try { proc.Kill(); } catch { }
                    throw new TimeoutException("Driver installation timed out.");
                }
                return proc.ExitCode;
            }
        }
    }
}
