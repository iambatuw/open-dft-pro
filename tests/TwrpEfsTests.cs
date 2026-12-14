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

        static byte[] Archive(byte marker, int size = 4096, bool nvram = false)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                var members = nvram ? new[] { "nvram" } : new[] { "efs1", "efs2" };
                writer.Write(Header("twstreamheader", 40, b => { b[24] = (byte)members.Length; b[32] = 3; }));
                foreach (var member in members)
                {
                    writer.Write(Header("twimage", 40, b =>
                    {
                        BitConverter.GetBytes((long)size).CopyTo(b, 24);
                        b[32] = 0x56; // Unused for raw TWRP images.
                        Encoding.ASCII.GetBytes(member + ".emmc.win").CopyTo(b, 44);
                    }));
                    const int chunk = 1024 * 1024 - 512;
                    byte[] data = new byte[((size + chunk - 1) / chunk) * chunk];
                    data[0] = marker;
                    data[size - 1] = marker;
                    for (int offset = 0; offset < data.Length; offset += chunk)
                    {
                        writer.Write(Header("twdatablock", 24));
                        writer.Write(data, offset, chunk);
                    }
                    using (var hash = MD5.Create())
                    {
                        var digest = BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                        var trailer = Header("md5trailer", 24, b => Encoding.ASCII.GetBytes(digest).CopyTo(b, 32));
                        BitConverter.GetBytes(TwrpEfs.Crc(trailer.Concat(BitConverter.GetBytes((long)size)).ToArray())).CopyTo(trailer, 28);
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

        public static void Run(Action<bool, string> check)
        {
            const string nvTable = "/nvram emmc /dev/block/bootdevice/by-name/nvram flags=display=NVRAM;backup=1";
            check(Reject(() => TwrpEfs.ParseProfile(Fstab, "test", true)), "NVRAM cannot fall back to EFS");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable.Replace("backup=1", "backup=0"), "test", true)), "NVRAM requires recovery backup permission");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable.Replace("by-name/nvram", "by-name/userdata"), "test", true)), "NVRAM rejects mismatched partition");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable + "\n" + nvTable, "test", true)), "NVRAM rejects ambiguous definitions");
            check(Reject(() => TwrpEfs.ParseProfile(nvTable + "\n/data ext4 /dev/block/foo flags=subpartitionof=/nvram", "test", true)), "NVRAM rejects extra image groups");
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
                byte[] device = Archive(1);
                byte[] nvDevice = Archive(7, 4096, true);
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
                        else throw new Exception("Unknown probe");
                    }
                    else if (args[2] == "backup" && args[3] == "-f" && args[5] == "--twrp" && args[6] == "efs1")
                    {
                        File.WriteAllBytes(args[4], device);
                        if (swapDuringBackup) hardware = "TEST-HW2";
                    }
                    else if (args[2] == "backup" && args[3] == "-f" && args[5] == "--twrp" && args[6] == "nvram")
                    {
                        if (failNvBackup) throw new IOException("Simulated backup failure");
                        File.WriteAllBytes(args[4], nvDevice);
                    }
                    else if (args[2] == "restore")
                    {
                        var incoming = File.ReadAllBytes(args[3]);
                        if (Encoding.ASCII.GetString(incoming, 512 + 44, 15) == "nvram.emmc.win\0")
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
                check(Reject(() => recovery.Probe(true)), "NVRAM requires a root recovery");
                uid = "0";
                var profile = recovery.Probe();
                var nv = recovery.Probe(true);
                string nvPath = Path.Combine(folder, "nvram.ab");
                check(recovery.Backup(nv, nvPath).StartsWith("nvram=4096/") &&
                    TwrpEfs.VerifyBackup(nvPath, () => false, true) == new FileInfo(nvPath).Length,
                    "NVRAM image and offline receipt verified");
                check(Reject(() => TwrpEfs.VerifyBackup(nvPath, () => false)) &&
                    Reject(() => recovery.Restore(profile, nvPath, folder, s => {})) &&
                    restores == 0 && nvRestores == 0,
                    "NVRAM cannot be used by EFS verify or restore");
                Func<string, string> nvFolder = name => Directory.CreateDirectory(Path.Combine(folder, "nv-" + name)).FullName;
                check(!recovery.Restore(nv, nvPath, nvFolder("same"), s => {}) && nvRestores == 0,
                    "NVRAM identical image skips write");
                hardware = "TEST-HW2";
                check(Reject(() => recovery.Restore(recovery.Probe(true), nvPath, nvFolder("other"), s => {})) && nvRestores == 0,
                    "NVRAM rejects another phone of the same model");
                hardware = "TEST-HW1";
                nvLayout += ";display=Changed";
                check(Reject(() => recovery.Restore(recovery.Probe(true), nvPath, nvFolder("layout"), s => {})) && nvRestores == 0,
                    "NVRAM rejects changed recovery layout");
                nvLayout = nvTable;
                nvDevice = Archive(8, 8192, true);
                check(Reject(() => recovery.Restore(nv, nvPath, nvFolder("size"), s => {})) && nvRestores == 0,
                    "NVRAM rejects a different partition size");
                nvDevice = Archive(8, 4096, true);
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
                    TwrpEfs.VerifyBackup(Path.Combine(saved, "before.ab"), () => false, true) == oldNv.Length &&
                    TwrpEfs.VerifyBackup(Path.Combine(saved, "after.ab"), () => false, true) == nvDevice.Length,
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
                check(Reject(() => TwrpEfs.VerifyBackup(nvPath, () => false, true)), "NVRAM receipt detects changed bytes");
                check(Reject(() => recovery.Restore(nv, nvPath, nvFolder("corrupt"), s => {})) && nvRestores == 2,
                    "NVRAM blocks a modified archive before writing");
                nvDevice = Archive(9, 4096, true);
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
