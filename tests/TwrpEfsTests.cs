using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace OpenDFT.Tests
{
    internal static class TwrpEfsTests
    {
        const string Fstab = "/efs1 emmc /dev/block/bootdevice/by-name/modemst1 flags=backup=1;display=EFS\n/efs2 emmc /dev/block/bootdevice/by-name/modemst2 flags=backup=1;subpartitionof=/efs1";

        static byte[] Header(string name, int offset, Action<byte[]> init = null)
        {
            var bytes = new byte[512];
            Encoding.ASCII.GetBytes("TWRP").CopyTo(bytes, 0);
            Encoding.ASCII.GetBytes(name).CopyTo(bytes, 8);
            if (init != null) init(bytes);
            BitConverter.GetBytes(TwrpEfs.Crc(bytes)).CopyTo(bytes, offset);
            return bytes;
        }

        static byte[] Archive(byte marker, int size = 4096, RecoveryPartition partition = RecoveryPartition.EFS,
            byte? dataMarker = null, int? dataSize = null, string[] overrideMembers = null, byte[] tar = null, bool compressed = false)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                var members = overrideMembers ?? (partition == RecoveryPartition.EFS ? new[] { "efs1", "efs2" } :
                    partition == RecoveryPartition.NVRAM_NVDATA ? new[] { "nvram", "nvdata" } :
                    new[] { partition.ToString().ToLowerInvariant() });
                writer.Write(Header("twstreamheader", 40, b => { b[24] = (byte)members.Length; b[32] = 3; }));
                foreach (var member in members)
                {
                    int length = member == "nvdata" ? dataSize ?? size : size;
                    byte content = member == "nvdata" ? dataMarker ?? marker : marker;
                    bool ext4 = tar != null && member == "nvdata";
                    writer.Write(Header(ext4 ? "twfilename" : "twimage", 40, b =>
                    {
                        BitConverter.GetBytes((long)length).CopyTo(b, 24);
                        b[32] = ext4 ? (byte)(compressed ? 1 : 0) : (byte)0x56;
                        Encoding.ASCII.GetBytes(member + (ext4 ? ".ext4.win" : ".emmc.win")).CopyTo(b, 44);
                    }));
                    const int chunk = 1024 * 1024 - 512;
                    int payload = ext4 ? tar.Length : length;
                    byte[] data = new byte[((payload + chunk - 1) / chunk) * chunk];
                    if (ext4) tar.CopyTo(data, 0);
                    else data[0] = data[length - 1] = content;
                    for (int offset = 0; offset < data.Length; offset += chunk)
                    {
                        writer.Write(Header("twdatablock", 24));
                        writer.Write(data, offset, chunk);
                    }
                    using (var hash = MD5.Create())
                    {
                        var digest = BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                        var trailer = Header("md5trailer", 24, b => Encoding.ASCII.GetBytes(digest).CopyTo(b, 32));
                        BitConverter.GetBytes(TwrpEfs.Crc(trailer.Concat(BitConverter.GetBytes((long)length)).ToArray())).CopyTo(trailer, 28);
                        writer.Write(trailer);
                    }
                }
                writer.Write(Header("twendadb", 24));
                return stream.ToArray();
            }
        }

        static bool Reject(Action action)
        {
            try { action(); return false; }
            catch (InvalidDataException) { return true; }
            catch (IOException) { return true; }
        }

        static byte[] FileTar(byte[] bytes, string path = "radio/sample", char type = '0', bool reverse = false, int mode = 384)
        {
            using (var output = new MemoryStream())
            {
                foreach (string name in reverse ? new[] { path, "info" } : new[] { "info", path })
                {
                    byte[] header = new byte[512];
                    byte[] body = name == "info" ? new byte[] { 7 } : bytes;
                    Encoding.ASCII.GetBytes(name).CopyTo(header, 0);
                    Encoding.ASCII.GetBytes(Convert.ToString(mode, 8).PadLeft(7, '0')).CopyTo(header, 100);
                    Encoding.ASCII.GetBytes("0001000").CopyTo(header, 108);
                    Encoding.ASCII.GetBytes("0001000").CopyTo(header, 116);
                    Encoding.ASCII.GetBytes(Convert.ToString(body.Length, 8).PadLeft(11, '0')).CopyTo(header, 124);
                    Encoding.ASCII.GetBytes(reverse ? "00001234567" : "00000000001").CopyTo(header, 136);
                    Encoding.ASCII.GetBytes("        ").CopyTo(header, 148);
                    header[156] = (byte)(name == "info" ? '0' : type);
                    Encoding.ASCII.GetBytes("ustar").CopyTo(header, 257);
                    Encoding.ASCII.GetBytes(Convert.ToString(header.Sum(b => (int)b), 8).PadLeft(6, '0') + "\0 ").CopyTo(header, 148);
                    output.Write(header, 0, header.Length);
                    output.Write(body, 0, body.Length);
                    int fill = (512 - body.Length % 512) % 512;
                    output.Write(new byte[fill], 0, fill);
                }
                output.Write(new byte[1024], 0, 1024);
                return output.ToArray();
            }
        }

        public static void Run(Action<bool, string> check)
        {
            const string nvTable = "/nvram emmc /dev/block/bootdevice/by-name/nvram flags=display=NVRAM;backup=1";
            const string dataTable = "/nvdata emmc /dev/block/by-name/nvdata flags=display=nvdata;backup";
            const RecoveryPartition dataKind = RecoveryPartition.NVDATA;
            const RecoveryPartition pairKind = RecoveryPartition.NVRAM_NVDATA;
            check(Reject(() => TwrpEfs.ParseProfile(nvTable, "test", pairKind)) &&
                Reject(() => TwrpEfs.ParseProfile(dataTable, "test", pairKind)), "Combined backup requires both recovery entries");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable, "test", dataKind)), "NVDATA cannot fall back to NVRAM");
            const string extTable = "/nvdata ext4 /dev/block/by-name/nvdata flags=display=nvdata;backup=1";
            var extProfile = TwrpEfs.ParseProfile(extTable, "test", dataKind);
            check(extProfile.Targets.Single() == "nvdata" && extProfile.Ext4Mount == "/nvdata" &&
                Reject(() => TwrpEfs.ParseProfile("/mnt/vendor" + extTable, "test", dataKind)),
                "EXT4 requires a top-level NVDATA target for TWRP path resolution");
            check(Reject(() => TwrpEfs.ParseProfile(extTable.Replace(";backup=1", ""), "test", dataKind)) &&
                Reject(() => TwrpEfs.ParseProfile(extTable + "\n" + dataTable, "test", dataKind)),
                "EXT4 rejects missing backup permission or ambiguous NVDATA");
            var sample = new byte[] { 5, 1, 4, 1 };
            Func<byte[], string> inspectTar = bytes => TwrpEfs.Inspect(new MemoryStream(Archive(0, 1, dataKind, tar: bytes)), extProfile);
            string snapshot = inspectTar(FileTar(sample));
            Func<string, byte[]> withMetadata = text =>
            {
                string field = (text.Length + 4) + " " + text + "\n";
                var ext = FileTar(Encoding.ASCII.GetBytes(field), type: 'x', reverse: true);
                return ext.Take(1024).Concat(FileTar(sample, reverse: true)).ToArray();
            };
            string context = inspectTar(withMetadata("RHT.security.selinux=u:object_r:sample:s0"));
            check(context != snapshot && context != inspectTar(withMetadata("RHT.security.selinux=u:object_r:other:s0")) &&
                Reject(() => inspectTar(withMetadata("path=unsafe"))), "EXT4 compares SELinux labels and blocks PAX path overrides");
            var corruptTransport = Archive(0, 1, dataKind, tar: FileTar(sample));
            corruptTransport[6 * 512] ^= 1;
            check(Reject(() => TwrpEfs.Inspect(new MemoryStream(corruptTransport), extProfile)),
                "EXT4 transport digest rejects a changed file with intact TAR headers");
            check(snapshot == inspectTar(FileTar(sample, reverse: true)) && snapshot != inspectTar(FileTar(sample, mode: 420)),
                "EXT4 ignores TAR order and times but checks access mode");
            check(snapshot != inspectTar(FileTar(new byte[] { 5, 1, 4, 2 })), "EXT4 detects file content changes");
            check(Reject(() => inspectTar(FileTar(sample, "info/child"))) &&
                Reject(() => inspectTar(FileTar(sample, "info/child", reverse: true))), "EXT4 rejects files used as directories in either order");
            check(inspectTar(FileTar(new byte[1100000])).StartsWith("nvdata=ext4/"), "EXT4 TAR spans transport chunks independently of size estimate");
            check(Reject(() => inspectTar(FileTar(sample, "../wrong"))) && Reject(() => inspectTar(FileTar(sample, type: '2'))) &&
                Reject(() => inspectTar(FileTar(sample, "info"))), "EXT4 rejects traversal, symlinks and duplicate names");
            var damaged = FileTar(sample);
            damaged[0] ^= 1;
            check(Reject(() => inspectTar(damaged)) && Reject(() => inspectTar(new byte[1024])), "EXT4 rejects broken TAR checksum and empty TAR");
            check(Reject(() => TwrpEfs.Inspect(new MemoryStream(Archive(1, 20, dataKind, tar: FileTar(sample), compressed: true)), extProfile)) &&
                Reject(() => TwrpEfs.Inspect(new MemoryStream(Archive(1, 20, dataKind)), extProfile)),
                "EXT4 blocks compressed streams and raw images");
            var mixed = TwrpEfs.ParseProfile(nvTable + "\n" + extTable, "test", pairKind);
            string mixedHashes = TwrpEfs.Inspect(new MemoryStream(Archive(3, 4096, pairKind, tar: FileTar(sample))), mixed);
            check(mixedHashes.Contains("nvram=4096/") && mixedHashes.Contains(snapshot), "EXT4 NVDATA and raw NVRAM verify together");
            check(Reject(() => TwrpEfs.ParseProfile(dataTable + ";backup=0", "test", dataKind)), "NVDATA rejects conflicting backup flags");
            check(Reject(() => TwrpEfs.ParseProfile(dataTable + ";subpartitionof=/nvram", "test", dataKind)), "NVDATA rejects grouped partitions");
            check(Reject(() => TwrpEfs.ParseProfile(dataTable.Replace("by-name/nvdata", "by-name/nvram"), "test", dataKind)),
                "NVDATA rejects another block target");
            check(Reject(() => TwrpEfs.ParseProfile(Fstab, "test", RecoveryPartition.NVRAM)), "NVRAM cannot fall back to EFS");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable.Replace("backup=1", "backup=0"), "test", RecoveryPartition.NVRAM)), "NVRAM requires recovery backup permission");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable.Replace("by-name/nvram", "by-name/userdata"), "test", RecoveryPartition.NVRAM)), "NVRAM rejects mismatched partition");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable + "\n" + nvTable, "test", RecoveryPartition.NVRAM)), "NVRAM rejects ambiguous definitions");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable + "\n/data ext4 /dev/block/foo flags=subpartitionof=/nvram", "test", RecoveryPartition.NVRAM)), "NVRAM rejects extra image groups");
            check(TwrpEfs.Crc(Encoding.ASCII.GetBytes("123456789")) == 0xcbf43926, "TWRP CRC32 reference vector");
            check(Reject(() => TwrpEfs.ParseProfile("/data ext4 /dev/testing/a flags=backup=1","test")), "EFS requires a declared recovery group");
            check(Reject(() => TwrpEfs.ParseProfile(Fstab.Split('\n')[0],"test")), "Missing second EFS image rejected");
            check(Reject(() => TwrpEfs.ParseProfile(Fstab.Replace("/efs2", "/data"),"test")), "Unrelated subpartition rejected");
            check(Reject(() => TwrpEfs.ParseProfile(Fstab.Replace("modemst1", "userdata"), "test")), "Unexpected EFS partition rejected");
            check(Reject(() => TwrpEfs.ParseProfile(Fstab + "\n/efs2 emmc /dev/block/by-name/data flags=backup=1", "test")), "Ambiguous EFS mapping rejected");
            check(TwrpEfs.ParseProfile(Fstab + "\n/efsc emmc /dev/block/by-name/fsc flags=backup=1;subpartitionof=/efs1\n/efsg emmc /dev/block/by-name/fsg flags=backup=1;subpartitionof=/efs1", "test").Members.Length == 4, "Four-member recovery layout");
            string folder = Path.Combine(Path.GetTempPath(), "OpenDFT-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string uid = "2000", hardware = "TEST-HW1";
                string extFile = Path.Combine(folder, "simulated-nvdata-sample");
                int extWrites = 0;
                byte[] device = Archive(1);
                byte[] nvDevice = Archive(7, 4096, RecoveryPartition.NVRAM);
                byte[] dataDevice = Archive(10, 4096, dataKind);
                byte[] pairedDevice = Archive(21, 4096, pairKind, 22, 8192);
                int pairBackups = 0, pairRestores = 0;
                bool duplicateBlock = false, partialRestore = false;
                const string unmounted = "24 1 0:1 / / rw - rootfs rootfs rw";
                string mountTable = unmounted, dataLayout = dataTable;
                int dataRestores = 0;
                string nvLayout = nvTable;
                int nvRestores = 0;
                bool failNvBackup = false;
                int restores = 0;
                bool ignore = false, stop = false, swapDuringBackup = false;
                var recovery = new TwrpEfs("TEST", (args, timeout) =>
                {
                    var ok = new ActionResult { Success = true, ExitCode = 0 };
                    if (args[0] != "-s" || args[1] != "TEST") throw new Exception("Missing ADB target");
                    if (args[2] == "shell")
                    {
                        if (args[3] == "id -u") ok.Stdout = uid;
                        else if (args[3].Contains("ro.twrp.version")) ok.Stdout = "3.7.0";
                        else if (args[3].Contains("ro.boot.serialno")) ok.Stdout = hardware;
                        else if (args[3].Contains("ro.product.device")) ok.Stdout = "test";
                        else if (args[3].Contains("fstab")) ok.Stdout = Fstab + "\n" + nvLayout;
                        else if (args[3].Contains("/etc/twrp.flags")) ok.Stdout = dataLayout;
                        else if (args[3] == "readlink -f /dev/block/bootdevice/by-name/nvram") ok.Stdout = "/dev/block/mmcblk0p11";
                        else if (args[3] == "cat /sys/class/block/mmcblk0p11/dev") ok.Stdout = duplicateBlock ? "179:12" : "179:11";
                        else if (args[3] == "readlink -f /dev/block/by-name/nvdata") ok.Stdout = "/dev/block/mmcblk0p12";
                        else if (args[3] == "cat /sys/class/block/mmcblk0p12/dev") ok.Stdout = "179:12";
                        else if (args[3] == "cat /proc/self/mountinfo") ok.Stdout = mountTable;
                        else throw new Exception("Unknown probe");
                    }
                    else if (args[2] == "backup" && args[3] == "-f" && args[5] == "--twrp" && args[6] == "efs1")
                    {
                        File.WriteAllBytes(args[4], device);
                        if (swapDuringBackup) hardware = "TEST-HW2";
                    }
                    else if (args[2] == "backup" && args.Length == 8 && args[3] == "-f" &&
                        args[5] == "--twrp" && args[6] == "nvram" && args[7] == "nvdata")
                    {
                        pairBackups++;
                        File.WriteAllBytes(args[4], pairedDevice);
                    }
                    else if (args[2] == "backup" && args[3] == "-f" && args[5] == "--twrp" && args[6] == "nvram")
                    {
                        if (failNvBackup) throw new IOException("Simulated backup failure");
                        File.WriteAllBytes(args[4], nvDevice);
                    }
                    else if (args[2] == "backup" && args[3] == "-f" && args[5] == "--twrp" && args[6] == "nvdata")
                    {
                        if (dataLayout == extTable)
                        {
                            var bytes = File.ReadAllBytes(extFile);
                            File.WriteAllBytes(args[4], Archive(0, bytes.Length, dataKind, tar: FileTar(bytes, reverse: extWrites > 0)));
                        }
                        else File.WriteAllBytes(args[4], dataDevice);
                    }
                    else if (args[2] == "restore")
                    {
                        var incoming = File.ReadAllBytes(args[3]);
                        if (Encoding.ASCII.GetString(incoming, 512 + 44, 15) == "nvdata.ext4.win")
                        {
                            // Fixture only. The second regular file follows three TWRP and three TAR blocks.
                            extWrites++;
                            if (!ignore) File.WriteAllBytes(extFile, incoming.Skip(6 * 512).Take(sample.Length).ToArray());
                        }
                        else if (incoming[24] == 2 && Encoding.ASCII.GetString(incoming, 512 + 44, 15) == "nvram.emmc.win\0")
                        {
                            pairRestores++;
                            pairedDevice = partialRestore ? Archive(21, 4096, pairKind, 44, 8192) : incoming;
                        }
                        else if (Encoding.ASCII.GetString(incoming, 512 + 44, 16) == "nvdata.emmc.win\0")
                        {
                            dataRestores++;
                            if (!ignore) dataDevice = incoming;
                        }
                        else if (Encoding.ASCII.GetString(incoming, 512 + 44, 15) == "nvram.emmc.win\0")
                        {
                            nvRestores++;
                            if (!ignore) nvDevice = incoming;
                        }
                        else
                        {
                            restores++;
                            if (!ignore) device = incoming;
                        }
                    }
                    else throw new Exception("Unexpected ADB operation");
                    return ok;
                }, () => stop);
                check(Reject(() => recovery.Probe()), "Non-root recovery rejected");
                check(Reject(() => recovery.Probe(RecoveryPartition.NVRAM)), "NVRAM requires a root recovery");
                check(Reject(() => recovery.Probe(dataKind)), "NVDATA requires root TWRP");
                uid = "0";
                var profile = recovery.Probe();
                var nv = recovery.Probe(RecoveryPartition.NVRAM);
                string nvPath = Path.Combine(folder, "nvram.ab");
                check(recovery.Backup(nv, nvPath).StartsWith("nvram=4096/") &&
                    TwrpEfs.VerifyBackup(nvPath, () => false, RecoveryPartition.NVRAM) == new FileInfo(nvPath).Length,
                    "NVRAM image and offline receipt verified");
                check(Reject(() => TwrpEfs.VerifyBackup(nvPath, () => false)) &&
                    Reject(() => recovery.Restore(profile, nvPath, folder, s => {})) &&
                    restores == 0 && nvRestores == 0,
                    "NVRAM cannot be used by EFS verify or restore");
                Func<string, string> nvFolder = name => Directory.CreateDirectory(Path.Combine(folder, "nv-" + name)).FullName;
                dataLayout = extTable;
                mountTable = "25 24 179:12 / /nvdata rw - ext4 /dev/alias rw";
                var ext = recovery.Probe(dataKind);
                File.WriteAllBytes(extFile, sample);
                string extSource = Path.Combine(folder, "ext4.ab");
                recovery.Backup(ext, extSource);
                File.WriteAllBytes(extFile, new byte[] { 8, 9 });
                hardware = "TEST-HW2";
                check(Reject(() => recovery.Restore(recovery.Probe(dataKind), extSource, nvFolder("ext-other"), s => {})) &&
                    extWrites == 0, "EXT4 rejects another device before writing");
                hardware = "TEST-HW1";
                string extSaved = nvFolder("ext-saved");
                check(recovery.Restore(ext, extSource, extSaved, s => {}) && extWrites == 1 &&
                    File.ReadAllBytes(extFile).SequenceEqual(sample) &&
                    TwrpEfs.VerifyBackup(Path.Combine(extSaved, "before.ab"), () => false, dataKind) > 0 &&
                    TwrpEfs.VerifyBackup(Path.Combine(extSaved, "after.ab"), () => false, dataKind) > 0,
                    "EXT4 disk-backed simulated restore replaces file, re-reads content and verifies both copies");
                check(!recovery.Restore(ext, extSource, nvFolder("ext-same"), s => {}) && extWrites == 1,
                    "EXT4 unchanged content skips writes despite different TAR order");
                File.WriteAllBytes(extFile, new byte[] { 6, 6, 6, 6 });
                ignore = true;
                check(Reject(() => recovery.Restore(ext, extSource, nvFolder("ext-ignored"), s => {})) && extWrites == 2,
                    "EXT4 rejects simulated success if recovery did not change the file");
                ignore = false;
                mountTable += "\n26 25 179:13 / /nvdata/other rw - ext4 /dev/other rw";
                check(Reject(() => recovery.Probe(dataKind)), "EXT4 rejects nested mounts");
                mountTable = "25 24 179:13 / /nvdata rw - ext4 /dev/other rw";
                check(Reject(() => recovery.Probe(dataKind)), "EXT4 rejects a different mounted device on the target path");
                dataLayout = dataTable;
                mountTable = unmounted;
                check(Reject(() => recovery.Restore(recovery.Probe(dataKind), extSource, nvFolder("ext-raw"), s => {})) &&
                    extWrites == 2 && dataRestores == 0, "EXT4 receipt cannot restore to a raw partition");
                var pair = recovery.Probe(pairKind);
                string pairPath = Path.Combine(folder, "nvram_nvdata.ab");
                var bothImages = recovery.Backup(pair, pairPath);
                check(pairBackups == 1 && bothImages.Contains("nvram=4096/") && bothImages.Contains("nvdata=8192/") &&
                    TwrpEfs.VerifyBackup(pairPath, () => false, pairKind) == pairedDevice.Length,
                    "Combined backup uses one TWRP request and one verified archive with two images");
                check(Reject(() => recovery.Restore(pair, nvPath, nvFolder("single-as-pair"), s => {})) &&
                    Reject(() => recovery.Restore(nv, pairPath, nvFolder("pair-as-single"), s => {})) &&
                    Reject(() => TwrpEfs.VerifyBackup(pairPath, () => false, dataKind)) && pairRestores == 0,
                    "Combined receipts remain separate from individual backups");
                duplicateBlock = true;
                check(Reject(() => recovery.Probe(pairKind)), "Combined backup rejects two aliases of one block device");
                duplicateBlock = false;
                mountTable = "25 24 179:11 / /other rw - ext4 /dev/alias rw";
                check(Reject(() => recovery.Probe(pairKind)), "Combined backup detects mounted NVRAM");
                mountTable = unmounted;
                hardware = "TEST-HW2";
                check(Reject(() => recovery.Restore(recovery.Probe(pairKind), pairPath, nvFolder("foreign-pair"), s => {})) &&
                    pairRestores == 0 && pairBackups == 1, "Combined restore rejects another device before creating a rollback");
                hardware = "TEST-HW1";
                check(!recovery.Restore(pair, pairPath, nvFolder("same-pair"), s => {}) && pairRestores == 0,
                    "Combined restore skips identical images");
                pairedDevice = Archive(23, 4096, pairKind, 24, 4096);
                check(Reject(() => recovery.Restore(pair, pairPath, nvFolder("wrong-size-pair"), s => {})) && pairRestores == 0,
                    "Combined restore blocks second image size mismatch before writing either");
                string incomplete = Path.Combine(folder, "incomplete.ab");
                pairedDevice = nvDevice;
                check(Reject(() => recovery.Backup(pair, incomplete)) && !File.Exists(incomplete) &&
                    !File.Exists(incomplete + ".binding") && !File.Exists(incomplete + ".partial"),
                    "Combined backup never publishes a partial archive");
                pairedDevice = Archive(23, 4096, pairKind, overrideMembers: new[] { "nvram", "nvram" });
                check(Reject(() => recovery.Backup(pair, incomplete)), "Combined backup rejects duplicate members");
                pairedDevice = Archive(23, 4096, pairKind, 24, 8192);
                var originalPair = pairedDevice;
                string savedPair = nvFolder("saved-pair");
                int previousBackups = pairBackups;
                check(recovery.Restore(pair, pairPath, savedPair, s => {}) && pairRestores == 1 && pairBackups == previousBackups + 2 &&
                    File.ReadAllBytes(Path.Combine(savedPair, "before.ab")).SequenceEqual(originalPair) &&
                    File.ReadAllBytes(Path.Combine(savedPair, "after.ab")).SequenceEqual(File.ReadAllBytes(pairPath)),
                    "Combined restore uses one write between verified before and after backups");
                check(recovery.Restore(pair, Path.Combine(savedPair, "before.ab"), nvFolder("pair-revert"), s => {}) &&
                    pairedDevice.SequenceEqual(originalPair), "Combined rollback restores both prior images");
                partialRestore = true;
                string partial = nvFolder("pair-partial");
                bool detected = false;
                try { recovery.Restore(pair, pairPath, partial, s => {}); }
                catch (IOException ex) { detected = ex.Message.Contains("mismatch for nvdata"); }
                check(detected && pairRestores == 3 &&
                    TwrpEfs.VerifyBackup(Path.Combine(partial, "before.ab"), () => false, pairKind) == originalPair.Length,
                    "Combined restore reports second image mismatch, retains recovery copy and never retries");
                partialRestore = false;
                using (var file = File.OpenWrite(pairPath)) { file.Position = file.Length - 1; file.WriteByte(1); }
                check(Reject(() => recovery.Restore(pair, pairPath, nvFolder("changed-pair"), s => {})) &&
                    pairRestores == 3 && nvRestores == 0 && dataRestores == 0, "Combined restore blocks tampered input");
                var data = recovery.Probe(dataKind);
                string dataPath = Path.Combine(folder, "nvdata.ab");
                check(recovery.Backup(data, dataPath).StartsWith("nvdata=4096/") &&
                    TwrpEfs.VerifyBackup(dataPath, () => false, dataKind) == dataDevice.Length,
                    "NVDATA standalone twrp.flags backup verifies offline");
                check(Reject(() => TwrpEfs.VerifyBackup(dataPath, () => false, RecoveryPartition.NVRAM)) &&
                    Reject(() => TwrpEfs.VerifyBackup(nvPath, () => false, dataKind)) &&
                    Reject(() => recovery.Restore(nv, dataPath, nvFolder("data-as-ram"), s => {})) &&
                    Reject(() => recovery.Restore(data, nvPath, nvFolder("ram-as-data"), s => {})) && dataRestores == 0 && nvRestores == 0,
                    "NVDATA and NVRAM receipts are not interchangeable");
                check(!recovery.Restore(data, dataPath, nvFolder("data-same"), s => {}) && dataRestores == 0,
                    "NVDATA skips identical content");
                mountTable = "25 24 179:12 / /other rw - ext4 /dev/alias rw";
                check(Reject(() => recovery.Probe(dataKind)), "NVDATA detects mounted block device under another path");
                mountTable = "unknown";
                check(Reject(() => recovery.Probe(dataKind)), "NVDATA rejects unreadable mount table");
                mountTable = unmounted;
                hardware = "TEST-HW2";
                check(Reject(() => recovery.Restore(recovery.Probe(dataKind), dataPath, nvFolder("data-foreign"), s => {})) &&
                    dataRestores == 0, "NVDATA rejects a different phone of the same model");
                hardware = "TEST-HW1";
                dataLayout = dataTable + "=1";
                check(Reject(() => recovery.Restore(recovery.Probe(dataKind), dataPath, nvFolder("data-layout"), s => {})) &&
                    dataRestores == 0, "NVDATA rejects changed recovery definition");
                dataLayout = dataTable;
                dataDevice = Archive(11, 8192, dataKind);
                check(Reject(() => recovery.Restore(data, dataPath, nvFolder("data-size"), s => {})) && dataRestores == 0,
                    "NVDATA blocks size mismatch");
                dataDevice = Archive(11, 4096, dataKind);
                check(Reject(() => recovery.Restore(data, dataPath, nvFolder("data-mounted"), s =>
                    { if (s.StartsWith("Restoring")) mountTable = "25 24 0:2 / /mnt/vendor/nvdata rw - ext4 /dev/dm-1 rw"; })) &&
                    dataRestores == 0, "NVDATA checks mounts again immediately before restore");
                mountTable = unmounted;
                string savedData = nvFolder("data-success");
                var previousData = dataDevice;
                check(recovery.Restore(data, dataPath, savedData, s => {}) && dataRestores == 1 &&
                    File.ReadAllBytes(Path.Combine(savedData, "before.ab")).SequenceEqual(previousData) &&
                    File.ReadAllBytes(Path.Combine(savedData, "after.ab")).SequenceEqual(File.ReadAllBytes(dataPath)) &&
                    TwrpEfs.VerifyBackup(Path.Combine(savedData, "after.ab"), () => false, dataKind) == dataDevice.Length,
                    "NVDATA same-device restore backs up and verifies read-back");
                check(recovery.Restore(data, Path.Combine(savedData, "before.ab"), nvFolder("data-rollback"), s => {}) &&
                    dataDevice.SequenceEqual(previousData) && dataRestores == 2, "NVDATA can restore the automatic recovery copy");
                ignore = true;
                check(Reject(() => recovery.Restore(data, dataPath, nvFolder("data-missed"), s => {})) && dataRestores == 3,
                    "NVDATA failed read-back never retries writes");
                ignore = false;
                using (var file = File.OpenWrite(dataPath)) { file.Position = 1600; file.WriteByte(1); }
                check(Reject(() => recovery.Restore(data, dataPath, nvFolder("data-corrupt"), s => {})) &&
                    dataRestores == 3 && nvRestores == 0 && restores == 0, "NVDATA modified archive is rejected without affecting other partitions");
                check(!recovery.Restore(nv, nvPath, nvFolder("same"), s => {}) && nvRestores == 0,
                    "NVRAM identical image skips write");
                hardware = "TEST-HW2";
                check(Reject(() => recovery.Restore(recovery.Probe(RecoveryPartition.NVRAM), nvPath, nvFolder("other"), s => {})) && nvRestores == 0,
                    "NVRAM rejects another phone of the same model");
                hardware = "TEST-HW1";
                nvLayout += ";display=Changed";
                check(Reject(() => recovery.Restore(recovery.Probe(RecoveryPartition.NVRAM), nvPath, nvFolder("layout"), s => {})) && nvRestores == 0,
                    "NVRAM rejects changed recovery layout");
                nvLayout = nvTable;
                nvDevice = Archive(8, 8192, RecoveryPartition.NVRAM);
                check(Reject(() => recovery.Restore(nv, nvPath, nvFolder("size"), s => {})) && nvRestores == 0,
                    "NVRAM rejects a different partition size");
                nvDevice = Archive(8, 4096, RecoveryPartition.NVRAM);
                failNvBackup = true;
                check(Reject(() => recovery.Restore(nv, nvPath, nvFolder("failed-before"), s => {})) && nvRestores == 0,
                    "NVRAM requires a successful pre-restore backup");
                failNvBackup = false;
                check(Reject(() => recovery.Restore(nv, nvPath, nvFolder("swap"), s =>
                    { if (s.StartsWith("Restoring")) hardware = "TEST-HW2"; })) && nvRestores == 0,
                    "NVRAM detects phone swap immediately before write");
                hardware = "TEST-HW1";
                bool cancelledWrite = false;
                try { recovery.Restore(nv, nvPath, nvFolder("cancel"), s => {}, () => stop = true); }
                catch (OperationCanceledException) { cancelledWrite = true; }
                stop = false;
                check(cancelledWrite && nvRestores == 0, "NVRAM cancellation before write is honored");
                string saved = nvFolder("restored");
                var oldNv = nvDevice;
                check(recovery.Restore(nv, nvPath, saved, s => {}) && nvRestores == 1 &&
                    File.ReadAllBytes(Path.Combine(saved, "before.ab")).SequenceEqual(oldNv) &&
                    File.ReadAllBytes(Path.Combine(saved, "after.ab")).SequenceEqual(File.ReadAllBytes(nvPath)) &&
                    TwrpEfs.VerifyBackup(Path.Combine(saved, "before.ab"), () => false, RecoveryPartition.NVRAM) == oldNv.Length &&
                    TwrpEfs.VerifyBackup(Path.Combine(saved, "after.ab"), () => false, RecoveryPartition.NVRAM) == nvDevice.Length,
                    "NVRAM same-device restore preserves original and verifies read-back");
                nvDevice = oldNv;
                ignore = true;
                string missed = nvFolder("missed");
                check(Reject(() => recovery.Restore(nv, nvPath, missed, s => {})) && nvRestores == 2 &&
                    File.Exists(Path.Combine(missed, "before.ab.binding")), "NVRAM read-back mismatch fails without retry");
                ignore = false;
                string unbound = Path.Combine(nvFolder("unbound"), "nvram.ab");
                File.Copy(nvPath, unbound);
                check(Reject(() => recovery.Restore(nv, unbound, nvFolder("no-receipt"), s => {})) && nvRestores == 2,
                    "NVRAM rejects missing receipt");
                using (var file = File.OpenWrite(nvPath)) { file.Position = 1024; file.WriteByte(1); }
                check(Reject(() => TwrpEfs.VerifyBackup(nvPath, () => false, RecoveryPartition.NVRAM)), "NVRAM receipt detects changed bytes");
                check(Reject(() => recovery.Restore(nv, nvPath, nvFolder("corrupt"), s => {})) && nvRestores == 2,
                    "NVRAM blocks a modified archive before writing");
                nvDevice = Archive(9, 4096, RecoveryPartition.NVRAM);
                check(recovery.Restore(nv, Path.Combine(saved, "before.ab"), nvFolder("rollback"), s => {}) &&
                    nvRestores == 3 && nvDevice.SequenceEqual(oldNv), "NVRAM recovery copy can be restored on the same phone");
                check(TwrpEfs.Inspect(new MemoryStream(Archive(5, 1048576)), profile).Contains("efs2=1048576/"),
                    "Multiple TWRP data blocks per image with final padding");
                string path = Path.Combine(folder, "backup.ab");
                File.WriteAllBytes(path, device);
                check(Reject(() => recovery.Restore(profile, path, folder, s => {})) && restores == 0, "Missing EFS device binding blocks restore");
                File.Delete(path);
                swapDuringBackup = true;
                check(Reject(() => recovery.Backup(profile, path)) && !File.Exists(path) &&
                    !File.Exists(path + ".partial") && !File.Exists(path + ".binding"),
                    "Device changed during EFS backup leaves no trusted archive");
                swapDuringBackup = false;
                hardware = "TEST-HW1";
                recovery.Backup(profile, path);
                check(Reject(() => recovery.Restore(nv, path, nvFolder("wrong-kind"), s => {})) && restores == 0,
                    "NVRAM rejects an EFS archive");
                check(File.Exists(path + ".binding") && File.ReadAllBytes(path).SequenceEqual(device), "Verified recovery backup and device binding");
                check(TwrpEfs.VerifyBackup(path, () => false) == device.Length, "Offline verification matches the EFS archive to its receipt");
                int calls = 0;
                bool cancelledHash = false;
                try { TwrpEfs.VerifyBackup(path, () => ++calls == 2); }
                catch (OperationCanceledException) { cancelledHash = true; }
                check(cancelledHash, "Offline EFS verification respects STOP while hashing");
                var receipt = File.ReadAllBytes(path + ".binding");
                File.WriteAllBytes(path + ".binding", new byte[16385]);
                check(Reject(() => TwrpEfs.VerifyBackup(path, () => false)), "Oversized EFS receipt rejected");
                File.WriteAllBytes(path + ".binding", new byte[128]);
                check(Reject(() => TwrpEfs.VerifyBackup(path, () => false)), "Invalid EFS receipt rejected");
                File.WriteAllBytes(path + ".binding", receipt);
                check(Reject(() => recovery.Backup(profile, path)), "Existing EFS archive preserved");
                hardware = "TEST-HW2";
                check(Reject(() => recovery.Restore(recovery.Probe(), path, folder, s => {})) && restores == 0, "Foreign-device recovery rejected");
                hardware = "TEST-HW1";
                byte[] corrupt = (byte[])device.Clone();
                corrupt[1600] ^= 1;
                check(Reject(() => TwrpEfs.Inspect(new MemoryStream(corrupt), profile)), "Corrupt EFS payload rejected");
                check(Reject(() => TwrpEfs.Inspect(new MemoryStream(device, 0, device.Length - 1), profile)), "Truncated EFS footer rejected");
                File.WriteAllBytes(path, corrupt);
                check(Reject(() => TwrpEfs.VerifyBackup(path, () => false)), "Offline EFS verification detects archive changes");
                check(Reject(() => recovery.Restore(profile, path, folder, s => {})) && restores == 0, "Modified backup blocked before restore");
                File.WriteAllBytes(path, device);
                check(!recovery.Restore(profile, path, folder, s => {}) && restores == 0, "EFS match skips restore");
                device = Archive(2);
                string cancelled = Directory.CreateDirectory(Path.Combine(folder, "cancelled")).FullName;
                bool stopped = false;
                try { recovery.Restore(profile, path, cancelled, message => stop = message.StartsWith("Restoring")); }
                catch (OperationCanceledException) { stopped = true; }
                check(stopped && restores == 0 && File.Exists(Path.Combine(cancelled, "before.ab.binding")), "Stop before restore preserves recovery copy");
                stop = false;
                string mismatch = Directory.CreateDirectory(Path.Combine(folder, "size")).FullName;
                device = Archive(2, 8192);
                check(Reject(() => recovery.Restore(profile, path, mismatch, s => {})) && restores == 0, "Different EFS image size blocks restore");
                device = Archive(2);
                string other = Directory.CreateDirectory(Path.Combine(folder, "restore")).FullName;
                check(recovery.Restore(profile, path, other, s => {}) && restores == 1 &&
                    File.Exists(Path.Combine(other,"before.ab.binding")) && File.Exists(Path.Combine(other,"after.ab.binding")),
                    "Simulated EFS rollback, restore and independent read-back");
                device = Archive(3);
                ignore = true;
                string failed = Directory.CreateDirectory(Path.Combine(folder, "failed")).FullName;
                check(Reject(() => recovery.Restore(profile, path, failed, s => {})) && restores == 2,
                    "No success when mock recovery acknowledges but fails to apply backup");
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
