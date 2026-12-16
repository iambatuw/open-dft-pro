using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenDFT
{
    internal enum RecoveryPartition { EFS, NVRAM, NVDATA, NVRAM_NVDATA }

    // Only TWRP's own host backup/restore protocol. Never infer a block path from a model.
    internal sealed class TwrpEfs
    {
        internal sealed class Profile
        {
            internal string[] Targets;
            internal string Binding;
            internal string[] Members;
            internal RecoveryPartition Partition;
            internal string[] BlockPaths;
            internal string Ext4Mount;
        }

        internal static string Label(RecoveryPartition partition)
        {
            return partition == RecoveryPartition.NVRAM_NVDATA ? "NVRAM + NVDATA" : partition.ToString();
        }

        readonly Func<string[], int, ActionResult> run;
        readonly Func<bool> cancelled;
        readonly string serial;

        internal TwrpEfs(string serial, Func<string[], int, ActionResult> run, Func<bool> cancelled)
        {
            this.serial = SafetyGuard.SanitizeSerial(serial);
            this.run = run;
            this.cancelled = cancelled;
        }

        string Run(int timeout, params string[] args)
        {
            if (cancelled()) throw new OperationCanceledException();
            var result = run(new[] { "-s", serial }.Concat(args).ToArray(), timeout);
            if (cancelled()) throw new OperationCanceledException();
            if (!result.Success || result.ExitCode != 0)
                throw new IOException("ADB " + args[0] + " failed. " + (result.Error ?? result.Stderr));
            return (result.Stdout ?? "").Trim();
        }

        internal Profile Probe(RecoveryPartition partition = RecoveryPartition.EFS)
        {
            if (Run(5000, "shell", "id -u") != "0")
                throw new IOException("A root ADB session in TWRP recovery is required.");
            string version = Run(5000, "shell", "getprop ro.twrp.version");
            if (string.IsNullOrWhiteSpace(version)) throw new IOException("TWRP recovery was not detected.");
            string hardware = Run(5000, "shell", "getprop ro.boot.serialno");
            string product = Run(5000, "shell", "getprop ro.product.device");
            if (!Regex.IsMatch(hardware, @"^[A-Za-z0-9_.-]{4,80}$") ||
                Regex.IsMatch(hardware, @"^(unknown|0+|0123456789abcdef)$", RegexOptions.IgnoreCase) ||
                !Regex.IsMatch(product, @"^[A-Za-z0-9_.-]+$"))
                throw new IOException("The device identity cannot be verified.");
            string table = Run(5000, "shell", "if [ -s /etc/twrp.fstab ]; then cat /etc/twrp.fstab; else cat /etc/recovery.fstab; fi");
            if (partition != RecoveryPartition.EFS)
            {
                string flags = Run(5000, "shell", "if [ -s /etc/twrp.flags ]; then cat /etc/twrp.flags; fi");
                if (flags.Length != 0) table += "\n" + flags;
            }
            var profile = ParseProfile(table, serial + "\n" + hardware + "\n" + product, partition);
            if (partition == RecoveryPartition.NVDATA || partition == RecoveryPartition.NVRAM_NVDATA)
                CheckRecoveryMounts(profile);
            return profile;
        }

        private void CheckRecoveryMounts(Profile profile)
        {
            // Compare kernel device numbers as the mount source may use a different symlink.
            var devices = new HashSet<string>();
            string ext4Device = null;
            foreach (string block in profile.BlockPaths)
            {
                string path = Run(5000, "shell", "readlink -f " + block);
                if (!Regex.IsMatch(path, @"\A/dev/block/[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\z"))
                    throw new IOException("Cannot resolve the recovery block device for " + Path.GetFileName(block) + ".");
                string device = Run(5000, "shell", "cat /sys/class/block/" + Path.GetFileName(path) + "/dev");
                if (!Regex.IsMatch(device, @"\A[0-9]+:[0-9]+\z") || !devices.Add(device))
                    throw new IOException("Missing or duplicate block device for " + Label(profile.Partition) + ".");
                if (profile.Ext4Mount != null && Path.GetFileName(block) == "nvdata") ext4Device = device;
            }
            string mounts = Run(5000, "shell", "cat /proc/self/mountinfo");
            if (mounts.Length == 0) throw new IOException("Cannot verify recovery mount status.");
            bool matchedExt4 = false;
            foreach (var line in mounts.Split('\n'))
            {
                string[] fields = line.Trim().Split(' ');
                if (fields.Length < 10 || !Regex.IsMatch(fields[2], @"^[0-9]+:[0-9]+$") || !line.Contains(" - "))
                    throw new IOException("Invalid recovery mount information.");
                if (!matchedExt4 && fields[2] == ext4Device && fields[3] == "/" && fields[4] == profile.Ext4Mount && line.Contains(" - ext4 "))
                {
                    matchedExt4 = true;
                    continue;
                }
                if (profile.Ext4Mount != null && fields[4].StartsWith(profile.Ext4Mount + "/", StringComparison.Ordinal))
                    throw new IOException("Nested mount inside NVDATA.");
                if (devices.Contains(fields[2]) || profile.Members.Any(m => fields[4] == "/" + m || fields[4] == "/mnt/vendor/" + m))
                    throw new IOException("Recovery image is mounted at " + fields[4] + ".");
            }
        }

        internal static Profile ParseProfile(string table, string device, RecoveryPartition partitionKind = RecoveryPartition.EFS)
        {
            if (partitionKind == RecoveryPartition.NVRAM_NVDATA)
            {
                // Use one identity and one recovery table for the two independent image definitions.
                var ram = ParseProfile(table, device, RecoveryPartition.NVRAM);
                var data = ParseProfile(table, device, RecoveryPartition.NVDATA);
                return new Profile
                {
                    Partition = partitionKind,
                    Targets = ram.Targets.Concat(data.Targets).ToArray(),
                    Members = ram.Members.Concat(data.Members).ToArray(),
                    BlockPaths = ram.BlockPaths.Concat(data.BlockPaths).ToArray(),
                    Ext4Mount = data.Ext4Mount,
                    Binding = Digest(Encoding.UTF8.GetBytes(ReceiptType(partitionKind) + "\n" + ram.Binding + "\n" + data.Binding))
                };
            }
            var lines = table.Split('\n').Select(line => line.Split('#')[0].Trim()).Where(line => line.Length > 0).ToList();
            if (partitionKind != RecoveryPartition.EFS)
            {
                // Accept only a standalone image offered for backup by this recovery.
                if (partitionKind != RecoveryPartition.NVRAM && partitionKind != RecoveryPartition.NVDATA)
                    throw new ArgumentOutOfRangeException("partitionKind");
                string name = partitionKind.ToString().ToLowerInvariant();
                string mount = partitionKind == RecoveryPartition.NVDATA ? @"/(?:mnt/vendor/)?nvdata" : "/nvram";
                var entries = lines.Where(line => Regex.IsMatch(line, "^" + mount + @"(?:\s|$)")).ToArray();
                if (entries.Length != 1 || lines.Any(line => Regex.IsMatch(line, @"\bsubpartitionof=" + mount + @"(?:;|\s|$)")))
                    throw new InvalidDataException("No unique standalone " + partitionKind + " image in this recovery.");
                var fields = new Regex(@"\s+").Split(entries[0], 4);
                bool ext4 = fields.Length == 4 && partitionKind == RecoveryPartition.NVDATA && fields[1] == "ext4";
                // TeamWin Find_Partition_By_Path resolves only the first path component.
                if (fields[0] != "/" + name)
                    throw new InvalidDataException("TWRP requires a standalone /" + name + " target. Nested mount paths are unsafe.");
                if (fields.Length != 4 || (!ext4 && fields[1] != "emmc") ||
                    !Regex.IsMatch(fields[2], @"^/dev/block/(?:[a-zA-Z0-9_-][a-zA-Z0-9_.-]*/)*by-name/" + name + "$") ||
                    !fields[3].StartsWith("flags=", StringComparison.Ordinal) || fields[3].Contains("subpartitionof="))
                    throw new InvalidDataException("TWRP does not declare a supported " + partitionKind + " image backup.");
                var flags = fields[3].Substring(6).Split(';').Select(f => f.Trim())
                    .Where(f => f == "backup" || f.StartsWith("backup=", StringComparison.Ordinal)).ToArray();
                if (flags.Length != 1 || (flags[0] != "backup=1" && flags[0] != "backup"))
                    throw new InvalidDataException("TWRP backup is not enabled for " + partitionKind + ".");
                return new Profile { Partition = partitionKind, BlockPaths = new[] { fields[2] },
                    Targets = new[] { name }, Members = new[] { name }, Ext4Mount = ext4 ? fields[0] : null,
                    Binding = Digest(Encoding.UTF8.GetBytes(device + "\n" + entries[0])) };
            }
            var roots = lines.Where(line => Regex.IsMatch(line, @"^/efs1?\s") && !line.Contains("subpartitionof=")).ToList();
            if (roots.Count != 1) throw new InvalidDataException("No unique EFS backup group in this recovery.");
            string target = Regex.Split(roots[0], @"\s+")[0];
            var group = lines.Where(line => line == roots[0] ||
                Regex.IsMatch(line, @"\bsubpartitionof=" + target + @"(?:;|\s|$)")).ToList();
            var names = new HashSet<string>();
            var partitions = new Dictionary<string, string> {
                { "/efs", "efs" }, { "/efs1", "modemst1" }, { "/efs2", "modemst2" },
                { "/efsc", "fsc" }, { "/efsg", "fsg" }
            };
            foreach (string line in group)
            {
                var fields = Regex.Split(line, @"\s+");
                string partition;
                if (fields.Length < 4 || fields[1] != "emmc" ||
                    !partitions.TryGetValue(fields[0], out partition) ||
                    !Regex.IsMatch(fields[2], @"^/dev/block/(?:[a-zA-Z0-9_-][a-zA-Z0-9_.-]*/)*by-name/" + partition + "$") ||
                    lines.Count(l => Regex.Split(l, @"\s+")[0] == fields[0]) != 1 ||
                    !Regex.IsMatch(line, @"\bbackup=1(?:;|\s|$)") || !names.Add(fields[0].Substring(1)))
                    throw new InvalidDataException("Unsupported EFS layout. Only explicit TWRP EFS image groups are accepted.");
            }
            if ((target == "/efs1" && !names.Contains("efs2")) ||
                (target == "/efs" && names.Count != 1))
                throw new InvalidDataException("Incomplete or ambiguous EFS group.");
            return new Profile { Targets = new[] { target.Substring(1) }, Members = names.OrderBy(n => n).ToArray(),
                Binding = Digest(Encoding.UTF8.GetBytes(device + "\n" + string.Join("\n", group))) };
        }

        static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", ""); }
        static string Digest(byte[] bytes) { using (var h = SHA256.Create()) return Hex(h.ComputeHash(bytes)); }

        internal static uint Crc(byte[] bytes)
        {
            uint crc = 0xffffffff;
            foreach (byte b in bytes)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
            return ~crc;
        }

        static string Field(byte[] block, int offset, int length)
        {
            int end = Array.IndexOf(block, (byte)0, offset, length);
            if (end < 0) throw new InvalidDataException("Unterminated TWRP field.");
            return Encoding.ASCII.GetString(block, offset, end - offset);
        }

        // TWRP v3 framing: adbbu/twadbstream.h and adbbu/twrpback.cpp in TeamWin recovery.
        static byte[] Header(BinaryReader input, string type, int crcOffset, long imageSize = 0)
        {
            var h = input.ReadBytes(512);
            if (h.Length != 512 || Field(h, 0, 8) != "TWRP" || Field(h, 8, 16) != type)
                throw new InvalidDataException("Invalid or incomplete TWRP stream (" + type + ").");
            if (type == "md5trailer")
            {
                uint ident = BitConverter.ToUInt32(h, 28);
                Array.Clear(h, 28, 4);
                if (ident != Crc(h.Concat(BitConverter.GetBytes(imageSize)).ToArray()))
                    throw new InvalidDataException("Invalid TWRP image trailer.");
            }
            uint crc = BitConverter.ToUInt32(h, crcOffset);
            Array.Clear(h, crcOffset, 4);
            if (crc != Crc(h)) throw new InvalidDataException("TWRP header checksum failed.");
            return h;
        }

        static string PeekType(BinaryReader input)
        {
            var prefix = input.ReadBytes(24);
            if (prefix.Length != 24) throw new EndOfStreamException("Incomplete TWRP header.");
            input.BaseStream.Position -= prefix.Length;
            return Field(prefix, 8, 16);
        }

        // TWFN.size describes the filesystem backup estimate. The framed TAR ends at the trailer.
        static string InspectExt4(BinaryReader input, long size, Func<bool> stop)
        {
            const int chunk = 1024 * 1024 - 512;
            long total = 0;
            using (var tar = new TwrpTar())
            using (var md5 = MD5.Create())
            {
                while (PeekType(input) == "twdatablock")
                {
                    if (stop != null && stop()) throw new OperationCanceledException();
                    if ((total += chunk) > 512L * 1024 * 1024) throw new InvalidDataException("EXT4 backup too large.");
                    Header(input, "twdatablock", 24);
                    byte[] data = input.ReadBytes(chunk);
                    if (data.Length != chunk) throw new EndOfStreamException("Truncated EXT4 backup.");
                    md5.TransformBlock(data, 0, data.Length, null, 0);
                    tar.Append(data);
                }
                md5.TransformFinalBlock(new byte[0], 0, 0);
                var trailer = Header(input, "md5trailer", 24, size);
                if (!string.Equals(Field(trailer, 32, 40), Hex(md5.Hash), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("EXT4 transport checksum failed.");
                return "ext4/" + tar.Finish();
            }
        }

        internal static string Inspect(Stream file, Profile profile, Func<bool> stop = null)
        {
            file.Position = 0;
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
            using (var input = new BinaryReader(file, Encoding.ASCII, true))
            {
                byte[] header = Header(input, "twstreamheader", 40);
                if (BitConverter.ToInt64(header, 32) != 3 || BitConverter.ToInt64(header, 24) != profile.Members.Length)
                    throw new InvalidDataException("Wrong TWRP version or image count.");
                foreach (string unused in profile.Members)
                {
                    bool tar = PeekType(input) == "twfilename";
                    byte[] entry = Header(input, tar ? "twfilename" : "twimage", 40);
                    long size = BitConverter.ToInt64(entry, 24);
                    string fullName = Field(entry, 44, 468);
                    if (fullName.Contains("\\") || fullName.Split('/').Contains(".."))
                        throw new InvalidDataException("Invalid recovery filename.");
                    string name = Path.GetFileName(fullName);
                    string member = name.Split('.')[0];
                    if (tar)
                    {
                        if (profile.Ext4Mount == null || name != "nvdata.ext4.win" || hashes.ContainsKey(member) ||
                            size < 0 || size > 512L * 1024 * 1024 || BitConverter.ToInt64(entry, 32) != 0)
                            throw new InvalidDataException("Expected a standalone uncompressed NVDATA EXT4 backup.");
                        hashes.Add(member, InspectExt4(input, size, stop));
                        continue;
                    }
                    // Write_TWIMG leaves the compression field at offset 32 unspecified.
                    if (size <= 0 || size > 512L * 1024 * 1024 || (profile.Ext4Mount != null && member == "nvdata") ||
                        !profile.Members.Contains(member) || hashes.ContainsKey(member) || name != member + ".emmc.win")
                        throw new InvalidDataException("Unexpected or duplicate recovery image.");
                    using (var md5 = MD5.Create())
                    using (var sha = SHA256.Create())
                    {
                        // The transport digest includes padding, the image digest does not.
                        long left = size;
                        while (left > 0)
                        {
                            if (stop != null && stop()) throw new OperationCanceledException();
                            Header(input, "twdatablock", 24);
                            const int chunk = 1024 * 1024 - 512;
                            byte[] data = input.ReadBytes(chunk);
                            if (data.Length != chunk) throw new EndOfStreamException("Truncated recovery image.");
                            int used = (int)Math.Min(left, chunk);
                            for (int i = used; i < data.Length; i++)
                                if (data[i] != 0) throw new InvalidDataException("Invalid image padding.");
                            sha.TransformBlock(data, 0, used, null, 0);
                            md5.TransformBlock(data, 0, data.Length, null, 0);
                            left -= used;
                        }
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        md5.TransformFinalBlock(new byte[0], 0, 0);
                        var trailer = Header(input, "md5trailer", 24, size);
                        if (!string.Equals(Field(trailer, 32, 40), Hex(md5.Hash), StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Recovery image checksum failed.");
                        hashes.Add(member, size + "/" + Hex(sha.Hash));
                    }
                }
                Header(input, "twendadb", 24);
                if (file.Position != file.Length) throw new InvalidDataException("Unexpected data after TWRP archive.");
            }
            return string.Join("\n", hashes.Select(pair => pair.Key + "=" + pair.Value));
        }

        static string ArchiveHash(Stream file, Func<bool> stop)
        {
            file.Position = 0;
            using (var h = SHA256.Create())
            {
                var buffer = new byte[1024 * 1024];
                int count;
                while ((count = file.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (stop()) throw new OperationCanceledException();
                    h.TransformBlock(buffer, 0, count, null, 0);
                }
                h.TransformFinalBlock(new byte[0], 0, 0);
                return Hex(h.Hash);
            }
        }

        // Offline verification compares the bytes to the original local receipt only.
        // Restore additionally checks the current device profile and TWRP framing.
        internal static long VerifyBackup(string source, Func<bool> stop, RecoveryPartition partition = RecoveryPartition.EFS)
        {
            using (var file = File.OpenRead(source))
            {
                CheckReceipt(file, source, partition, null, stop);
                return file.Length;
            }
        }

        static string ReceiptType(RecoveryPartition partition) { return "OpenDFT-" + partition + "-v1"; }

        static void CheckReceipt(Stream file, string source, RecoveryPartition partition, string binding, Func<bool> stop)
        {
            if (stop()) throw new OperationCanceledException();
            if (!source.EndsWith(".ab", StringComparison.OrdinalIgnoreCase) || !File.Exists(source + ".binding"))
                throw new InvalidDataException("Select an OpenDFT backup with its original .binding file.");
            if (file.Length < 1024 || file.Length > 3L * 1024 * 1024 * 1024)
                throw new InvalidDataException("Invalid backup archive length.");
            string[] proof;
            using (var input = new BinaryReader(File.OpenRead(source + ".binding")))
            {
                long size = input.BaseStream.Length;
                if (size < 1 || size > 16384) throw new InvalidDataException("Invalid backup binding length.");
                try
                {
                    var data = ProtectedData.Unprotect(input.ReadBytes((int)size), null, DataProtectionScope.CurrentUser);
                    proof = Encoding.UTF8.GetString(data).Split('\n');
                }
                catch (CryptographicException ex)
                {
                    throw new InvalidDataException("Cannot read this binding. Check the file and Windows user account.", ex);
                }
            }
            if (proof.Length != 3 || proof[0] != ReceiptType(partition) || !Regex.IsMatch(proof[1], @"\A[A-F0-9]{64}\z") ||
                (binding != null && proof[1] != binding) || proof[2] != ArchiveHash(file, stop))
                throw new InvalidDataException("Backup, device or partition layout mismatch.");
        }

        internal string Backup(Profile profile, string path)
        {
            if (Probe(profile.Partition).Binding != profile.Binding) throw new IOException("Device or partition layout changed.");
            string partial = path + ".partial";
            if (File.Exists(path) || File.Exists(partial) || File.Exists(path + ".binding"))
                throw new IOException("Backup destination is already in use.");
            bool createdBinding = false, published = false;
            try
            {
                var args = new[] { "backup", "-f", partial, "--twrp" }.Concat(profile.Targets).ToArray();
                Run(300000 * profile.Targets.Length, args);
                if (Probe(profile.Partition).Binding != profile.Binding) throw new IOException("Device or partition layout changed during backup.");
                string images;
                using (var file = File.OpenRead(partial))
                {
                    images = Inspect(file, profile, cancelled);
                    var data = Encoding.UTF8.GetBytes(ReceiptType(profile.Partition) + "\n" + profile.Binding + "\n" + ArchiveHash(file, cancelled));
                    var receipt = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
                    using (var bind = new FileStream(path + ".binding", FileMode.CreateNew, FileAccess.Write))
                    {
                        createdBinding = true;
                        bind.Write(receipt, 0, receipt.Length);
                        bind.Flush(true);
                    }
                }
                if (cancelled()) throw new OperationCanceledException();
                File.Move(partial, path);
                published = true;
                return images;
            }
            finally
            {
                if (createdBinding && !published) File.Delete(path + ".binding");
                if (File.Exists(partial)) File.Delete(partial);
            }
        }

        internal bool Restore(Profile profile, string source, string folder, Action<string> status, Action beginWrite = null)
        {
            string kind = Label(profile.Partition);
            using (var file = File.OpenRead(source))
            {
                CheckReceipt(file, source, profile.Partition, profile.Binding, cancelled);
                string expected = Inspect(file, profile, cancelled);
                status("Backing up current " + kind + " before restore...");
                string before = Path.Combine(folder, "before.ab");
                string after = Path.Combine(folder, "after.ab");
                string current = Backup(profile, before);
                if (current == expected) return false;
                if (!current.Split('\n').Select(x => x.Split('/')[0]).SequenceEqual(expected.Split('\n').Select(x => x.Split('/')[0])))
                    throw new InvalidDataException("Current " + kind + " image sizes differ from the backup.");
                if (File.Exists(after) || File.Exists(after + ".partial") || File.Exists(after + ".binding"))
                    throw new IOException("Read-back destination is already in use.");
                // Ensure the recovery copy and its Windows-bound receipt can be reopened before writing.
                using (var rollback = File.OpenRead(before))
                    CheckReceipt(rollback, before, profile.Partition, profile.Binding, cancelled);
                status("Restoring " + kind + " through TWRP. Keep the device connected.");
                if (Probe(profile.Partition).Binding != profile.Binding)
                    throw new IOException("Device or " + kind + " layout changed.");
                if (cancelled()) throw new OperationCanceledException();
                if (beginWrite != null) beginWrite();
                if (cancelled()) throw new OperationCanceledException();
                try
                {
                    Run(300000 * profile.Targets.Length, "restore", source);
                    status("Checking " + kind + " against a fresh recovery backup...");
                    string actual = Backup(profile, after);
                    if (actual != expected)
                    {
                        var differing = expected.Split('\n').Except(actual.Split('\n')).Select(x => x.Split('=')[0]);
                        throw new IOException("Read-back mismatch for " + string.Join(", ", differing) + ".");
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    throw new IOException("Restore could not be verified. The device may have changed. Keep before.ab and its binding. " + ex.Message, ex);
                }
            }
        }
    }
}
