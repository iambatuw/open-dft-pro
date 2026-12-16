using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace OpenDFT.Tests
{
    internal static class QcnFileTests
    {
        static bool Rejects<T>(Action run) where T : Exception
        {
            try { run(); return false; }
            catch (T) { return true; }
        }

        static void TestMixedArchive(string dir, Action<bool, string> assert)
        {
            string path = Path.Combine(dir, "mixed.xqcn");
            byte[] factory = new byte[128];
            DiagImeiRepair.EncodeImei("490154203237518").CopyTo(factory, 0);
            QcnFile.Save(path, new[] {
                new NvRecord { Subscription = -1, Item = 550, Data = factory },
                new NvRecord { Subscription = 0, Item = 550, Data = factory },
                new NvRecord { Subscription = 0, Item = 80, Data = new byte[128] },
                new NvRecord { Subscription = 1, Item = 80, Data = new byte[128] }
            });
            string pairs = "<Storage Name='EFS_Backup'>" +
                "<Storage Name='EFS_Dir'><Stream Name='00000001' Length='3' Value='2E2E2F'/></Storage>" +
                "<Storage Name='EFS_Data'><Stream Name='00000001' Length='1' Value='FB'/></Storage></Storage>";
            string xml = File.ReadAllText(path).Replace("Name=\"00000000\"", "Name=\"00000334\"")
                .Replace("<Storage Name=\"default\">", "<Storage Name=\"default\">" + pairs + pairs.Replace("EFS_Backup", "Provisioning_Item_Files"));
            File.WriteAllText(path, xml);
            var archive = QcnFile.Inspect(path);
            assert(archive.Records.Count == 4 && archive.EfsPairs == 1 && archive.ProvisioningPairs == 1,
                "Non-zero profile separates numbered NV, EFS and provisioning");
            assert(Rejects<InvalidDataException>(() => QcnFile.Load(path)), "Strict load refuses implicit partial restore");
            assert(archive.SelectRecords(0, false, true).Single().Item == 550 &&
                archive.SelectRecords(0, true, false).Single().Item == 80 &&
                archive.SelectRecords(0, false, false).All(r => r.Subscription == 0),
                "Restore selection respects array and identity filters");
            assert(Rejects<InvalidDataException>(() => archive.SelectRecords(1, false, true)) &&
                Rejects<InvalidDataException>(() => archive.SelectRecords(-1, true, false)),
                "No substitution for missing identity or empty selection");
            string zipPath = Path.Combine(dir, "efs.zip");
            archive.ExportEfs(zipPath);
            using (var zip = ZipFile.OpenRead(zipPath))
            using (var data = zip.GetEntry("EFS_Data/00000001").Open())
                assert(zip.Entries.Count == 2 && zip.GetEntry("EFS_Dir/00000001") != null && data.ReadByte() == 251,
                    "Export keeps raw EFS pairs, ignores embedded paths and excludes provisioning");
            assert(Rejects<IOException>(() => archive.ExportEfs(zipPath)), "EFS export refuses overwrite");
            foreach (var broken in new[] {
                xml.Replace("EFS_Data", "Unknown"),
                xml.Replace("Name='00000001' Length='1'", "Name='00000002' Length='1'"),
                xml.Replace("EFS_Backup", "Mobile_Property_Info"),
                xml.Replace("Name='00000001'", "Name='../bad'"),
                xml.Replace("NV_ITEM_ARRAY_SIM_2", "NV_ITEM_ARRAY_SIM_1"),
                xml.Replace("88000100", "88000200")
            })
            {
                File.WriteAllText(path, broken);
                assert(Rejects<InvalidDataException>(() => QcnFile.Inspect(path)), "Reject malformed mixed backup");
            }
        }

        static void TestRepairBackup(string dir, Action<bool, string> assert)
        {
            var port = new ComPortInfo { ComPort = "TEST", PnpDeviceId = "SYNTHETIC" };
            var data = new Dictionary<int, byte[]> { { 0, new byte[128] }, { 1, Enumerable.Repeat((byte)0xff, 128).ToArray() } };
            string folder = Directory.CreateDirectory(Path.Combine(dir, "repair")).FullName;
            string first = Path.Combine(folder, "nv550_subscription0.original.bin");
            string second = Path.Combine(folder, "nv550_subscription1.original.bin");
            string manifest = Path.Combine(folder, "manifest.txt");
            NvBackupService.SaveRepairBackup(folder, port, data);
            assert(File.ReadAllBytes(first).SequenceEqual(data[0]) && File.ReadAllBytes(second).SequenceEqual(data[1]),
                "Both raw pre-operation records are preserved on disk");
            string text = File.ReadAllText(manifest);
            using (var sha = System.Security.Cryptography.SHA256.Create())
                assert(text.Contains("not QCN") && data.All(pair => text.Contains("Array=" + DiagNvSession.ArrayLabel(pair.Key)) &&
                    text.Contains(BitConverter.ToString(sha.ComputeHash(pair.Value)).Replace("-", ""))),
                    "Repair backup describes both arrays and their actual SHA-256 digests");
            assert(Rejects<IOException>(() => NvBackupService.SaveRepairBackup(folder, port, data)) &&
                File.ReadAllText(manifest) == text, "An existing repair snapshot cannot be replaced");
            folder = Directory.CreateDirectory(Path.Combine(dir, "incomplete")).FullName;
            manifest = Path.Combine(folder, "manifest.txt");
            second = Path.Combine(folder, Path.GetFileName(second));
            File.WriteAllText(second, "existing");
            assert(Rejects<IOException>(() => NvBackupService.SaveRepairBackup(folder, port, data)) &&
                !File.Exists(manifest) && File.ReadAllText(second) == "existing",
                "A second backup collision cannot publish a completed manifest or replace the old file");
            folder = Directory.CreateDirectory(Path.Combine(dir, "invalid")).FullName;
            data[1] = new byte[127];
            assert(Rejects<InvalidDataException>(() => NvBackupService.SaveRepairBackup(folder, port, data)) &&
                Directory.GetFiles(folder).Length == 0, "All backup lengths must match before creating any raw file");
        }

        public static void Run(Action<bool, string> assert)
        {
            string dir = Path.Combine(Path.GetTempPath(), "opendft-qcn-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try {
                TestRepairBackup(dir, assert);
                byte[] data = new byte[128]; for (int i=0; i<data.Length; i++) data[i]=(byte)i;
                var records = new List<NvRecord> { new NvRecord { Item=42, Subscription=-1, Data=data }, new NvRecord { Item=65535, Subscription=1, Data=data } };
                foreach (string ext in new string[] { ".qcn", ".xqcn" }) {
                    string path=Path.Combine(dir,"backup"+ext); QcnFile.Save(path,records); var loaded=QcnFile.Load(path);
                    assert(loaded.Count==2 && loaded[0].Item==42 && loaded[0].Subscription == -1 && loaded[1].Item==65535 && loaded[1].Subscription==1 && loaded[1].Data[127]==127, ext + " NV round trip");
                    if (ext == ".qcn")
                    {
                        var structure = QcnFile.InspectStructure(path);
                        assert(structure.Exists(e => e.Path.EndsWith("NV_ITEM_ARRAY") && e.Size == 136) &&
                               structure.Exists(e => e.Path.EndsWith("NV_ITEM_ARRAY_SIM_2") && e.Size == 136),
                            "Binary QCN structure can be inspected without reading payloads");
                    }
                    bool rejected=false; try { QcnFile.Save(path,records); } catch (IOException) { rejected=true; } assert(rejected, ext + " refuses overwrite");
                }
                string bad=Path.Combine(dir,"bad.xqcn");
                string[] cases = { "<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///C:/Windows/win.ini'>]><Storage Name='x'>&e;</Storage>",
                    "<Storage Name='x'><Storage Name='00000000'><Storage Name='default'><Storage Name='NV_NUMBERED_ITEMS'><Stream Name='NV_ITEM_ARRAY' Length='1' Value='FF'/></Storage></Storage></Storage></Storage>",
                    "<Storage Name='x'><Storage Name='00000000'><Storage Name='default'><Storage Name='EFS_Backup'><Stream Name='file' Length='1' Value='FF'/></Storage></Storage></Storage></Storage>" };
                foreach (string xml in cases) { File.WriteAllText(bad,xml); bool rejected=false; try { QcnFile.Load(bad); } catch (Exception) { rejected=true; } assert(rejected,"Reject malformed, XXE or unsupported backup"); }

                TestMixedArchive(dir, assert);
                // NvBackupService Scan and Restore tests
                var simModem = new Dictionary<string, byte[]>();
                var d10 = new byte[128]; d10[0] = 0xAA;
                var d550 = new byte[128]; d550[0] = 0x55;
                simModem["2:10"] = d10;
                simModem["2:550"] = d550;
                assert(DiagNvSession.Request(550, 0, false, null)[6] == 1 &&
                    DiagNvSession.Request(550, 1, false, null)[6] == 2,
                    "Indexed NV arrays use distinct DIAG indices 1 and 2");

                Func<byte[], byte[]> exchange = req =>
                {
                    int sub = req[0] == 0x4b ? req[6] : -1;
                    int idOff = req[0] == 0x4b ? 4 : 1;
                    ushort item = (ushort)(req[idOff] | (req[idOff + 1] << 8));
                    bool isWrite = req[0] == 0x4b ? req[2] == 2 : req[0] == 0x27;
                    int dataOff = req[0] == 0x4b ? 8 : 3;
                    var reply = new byte[req.Length];
                    Array.Copy(req, reply, dataOff);
                    string key = sub + ":" + item;
                    if (isWrite)
                    {
                        var val = new byte[128];
                        Array.Copy(req, dataOff, val, 0, 128);
                        simModem[key] = val;
                    }
                    else
                    {
                        byte[] val;
                        if (!simModem.TryGetValue(key, out val))
                        {
                            reply[dataOff + 128] = (item == 7) ? (byte)7 : (byte)5; // 7=readonly/perm error, 5=not active
                            return reply;
                        }
                        Array.Copy(val, 0, reply, dataOff, 128);
                    }
                    return reply;
                };

                bool scanAbortedOnPerm = false;
                try { NvBackupService.Scan(exchange, 1, 20, () => false, (a, b) => { }); }
                catch (NvStatusException ex) { scanAbortedOnPerm = ex.Status == 7; }
                assert(scanAbortedOnPerm, "NvBackupService.Scan aborts on permission error (status 7)");
                var skipped = new List<int>();
                var commandErrors = new List<int>();
                var legacy = DiagNvSession.Request(22, -1, false, null);
                byte[] echo = new byte[] { 0x14 }.Concat(legacy.Take(3)).ToArray();
                assert(Rejects<DiagParameterException>(() => DiagNvSession.CheckRejection(legacy, echo)),
                    "A matching bad parameter echo identifies the read item");
                DiagNvSession.CheckRejection(DiagNvSession.Request(23, -1, false, null), echo);
                var indexedRequest = DiagNvSession.Request(22, 0, false, null);
                var indexedEcho = new byte[] { 0x14 }.Concat(indexedRequest.Take(8)).ToArray();
                DiagNvSession.CheckRejection(DiagNvSession.Request(22, 1, false, null), indexedEcho);
                assert(Rejects<DiagParameterException>(() => DiagNvSession.CheckRejection(indexedRequest, indexedEcho)),
                    "Indexed rejection must match the current array");
                foreach (var invalid in new[] { echo.Take(2).ToArray(), echo.Take(3).ToArray(), new byte[] { 0x42, 0x26, 22, 0 } })
                {
                    bool stopped = false;
                    try { DiagNvSession.CheckRejection(legacy, invalid); }
                    catch (IOException ex) { stopped = !(ex is DiagParameterException); }
                    assert(stopped, "Short or protected error responses stop the scan");
                }
                Func<byte[], byte[]> missingParameter = req =>
                {
                    var reply = (byte[])req.Clone();
                    reply[reply.Length - 2] = 6;
                    return reply;
                };
                assert(Rejects<NvStatusException>(() => NvBackupService.Scan(missingParameter, -1, 1, () => false, (a,b) => { })),
                    "Status 6 remains fatal without a partial backup reporter");
                assert(Rejects<IOException>(() => NvBackupService.Scan(missingParameter, -1, 2, () => false, (a,b) => { }, skipped.Add))
                    && skipped.SequenceEqual(new[] { 0, 1, 2 }), "All rejected items cannot produce an empty backup");
                assert(Rejects<NvStatusException>(() => NvBackupService.Scan(exchange, 1, 20, () => false, (a,b) => { }, skipped.Add)),
                    "Partial backup reporting never suppresses status 7");
                skipped.Clear();
                int seq = 0;
                var partialRecords = NvBackupService.Scan(req => ++seq == 2 ? missingParameter(req) : (byte[])req.Clone(),
                    -1, 2, () => false, (a,b) => { }, skipped.Add);
                assert(skipped.SequenceEqual(new[] { 1 }) && partialRecords.Select(r => (int)r.Item).SequenceEqual(new[] { 0, 2 }),
                    "Good records on both sides of a bad parameter are retained without placeholders");
                skipped.Clear();
                var mixedRead = NvBackupService.Scan(req =>
                {
                    if (req[1] == 22) return missingParameter(req);
                    if (req[1] == 24) DiagNvSession.CheckRejection(req, new byte[] { 0x14 }.Concat(req.Take(3)).ToArray());
                    return (byte[])req.Clone();
                }, -1, 25, () => false, (a,b) => { }, skipped.Add, commandErrors.Add);
                assert(skipped.SequenceEqual(new[] {22}) && commandErrors.SequenceEqual(new[] {24}) &&
                    mixedRead.Count == 24 && mixedRead.Last().Item == 25, "Status 6 and 0x14 reported separately, later items still read");
                foreach (string suffix in new[] { ".qcn", ".xqcn" })
                {
                    string partialPath = Path.Combine(dir, "qcn_partial_test" + suffix);
                    QcnFile.Save(partialPath, partialRecords);
                    assert(QcnFile.Load(partialPath).Select(r => (int)r.Item).SequenceEqual(new[] { 0, 2 }),
                        "Partial scan survives file verification without a fabricated record in " + suffix);
                }

                var d7 = new byte[128]; d7[0] = 0x07;
                simModem["2:7"] = d7;
                var scanned = NvBackupService.Scan(exchange, 1, 560, () => false, (a, b) => { });
                assert(scanned.Count == 3 && scanned[0].Item == 7 && scanned[1].Item == 10 && scanned[2].Item == 550, "NvBackupService.Scan collects active NV records and skips absent items");

                var mod10 = new byte[128]; mod10[0] = 0xBB;
                var mod550 = new byte[128]; mod550[0] = 0x99;
                var toRestore = new List<NvRecord>
                {
                    new NvRecord { Item = 10, Subscription = 1, Data = mod10 },
                    new NvRecord { Item = 550, Subscription = 1, Data = mod550 }
                };
                bool rollbackSaved = false;
                int restoredCount = NvBackupService.Restore(exchange, toRestore, true, orig =>
                {
                    rollbackSaved = orig.Count == 1 && orig[0].Item == 10 && orig[0].Data[0] == 0xAA;
                }, () => false, line => { }, (a, b) => { });
                assert(rollbackSaved && restoredCount == 1 && simModem["2:10"][0] == 0xBB && simModem["2:550"][0] == 0x55,
                    "NvBackupService.Restore skips NV 550 when requested, saves rollback first, and writes remaining items");
                int writes = 0;
                Func<byte[], byte[]> counted = req =>
                {
                    if (req[2] == 2) writes++;
                    return exchange(req);
                };
                assert(NvBackupService.Compare(counted, toRestore, () => false, (a,b) => {}) == 1 && writes == 0,
                    "Comparison counts mismatches without writing");
                int progress = 0;
                assert(NvBackupService.Restore(counted, toRestore, true, orig => {}, () => false, line => {}, (a,b) => progress = a) == 0 &&
                    progress == 1 && writes == 0, "Already identical records advance progress without writing");
                bool stop = false;
                assert(Rejects<OperationCanceledException>(() => NvBackupService.Scan(counted, 1, 10, () => stop, (a,b) => stop = a == b)),
                    "STOP on final scan entry suppresses a completed backup");
                stop = false;
                assert(Rejects<OperationCanceledException>(() => NvBackupService.Restore(counted, toRestore, true, orig => stop = true,
                    () => stop, line => {}, (a,b) => {})) && writes == 0, "STOP during rollback is a pre-write cancellation");

                var slots = new[] { new KeyValuePair<int, string>(0, "490154203237518"), new KeyValuePair<int, string>(1, "356938035643809") };
                simModem["1:550"] = new byte[128];
                simModem.Remove("2:550");
                int saved = 0;
                assert(Rejects<IOException>(() => DiagImeiRepair.RepairSlots(counted, slots, (sub,bytes) => saved++, () => false))
                    && writes == 0 && saved == 0, "Unavailable second slot prevents any first-slot mutation");
                simModem["2:550"] = new byte[128];
                assert(Rejects<IOException>(() => DiagImeiRepair.RepairSlots(counted, slots, (sub,bytes) => {
                    if (sub == 1) throw new IOException("disk full");
                }, () => false)) && writes == 0, "Second backup failure prevents all mutations");
                int repaired = DiagImeiRepair.RepairSlots(req =>
                {
                    if (req[2] == 2 && saved != 2) throw new Exception("Missing pre-write backup");
                    return counted(req);
                }, slots, (sub,bytes) => saved++, () => false);
                assert(repaired == 2 && writes == 2 && saved == 2 &&
                    DiagImeiRepair.DecodeImei(simModem["1:550"]) == slots[0].Value &&
                    DiagImeiRepair.DecodeImei(simModem["2:550"]) == slots[1].Value,
                    "Both simulated subscriptions backed up first, independently restored and verified");
                string state = null;
                var identity = new NvRecord { Item = 550, Subscription = 1, Data = (byte[])simModem["2:550"].Clone() };
                identity.Data[127] ^= 1;
                var onlyIdentity = new List<NvRecord> { identity };
                assert(NvBackupService.Compare(counted, onlyIdentity, () => false, (a,b) => {}, s => state = s) == 0 &&
                    state.Contains("Matches") && writes == 2, "Identity comparison ignores bytes outside restored field");
                simModem["2:550"] = new byte[128];
                assert(NvBackupService.Compare(counted, onlyIdentity, () => false, (a,b) => {}, s => state = s) == 1 &&
                    state.Contains("empty") && writes == 2, "Identity comparison reports blank without writing");
                assert(NvBackupService.Restore(counted, onlyIdentity, false, orig => {}, () => false, line => {}, (a,b) => {}) == 1 &&
                    simModem["2:550"][127] == 0 && writes == 3, "Restore preserves unrelated bytes in a numbered backup");
                simModem["1:550"] = new byte[128];
                simModem["2:550"] = new byte[128];
                bool partial = false;
                try { DiagImeiRepair.RepairSlots(counted, slots, (sub, bytes) => {}, () => writes == 4); }
                catch (IOException ex) { partial = ex.Message.Contains("verified 1") && ex.Message.Contains("state may have changed"); }
                assert(partial && writes == 4 && simModem["2:550"][0] == 0, "STOP after first mutation reports partial progress and leaves next slot untouched");

                // Use framed synthetic replies and an on-disk rollback, without opening a serial port.
                string restorePath = Path.Combine(dir, "factory.qcn");
                string rollbackPath = Path.Combine(dir, "before.qcn");
                QcnFile.Save(restorePath, onlyIdentity);
                var source = QcnFile.Inspect(restorePath).SelectRecords(1, false, true);
                simModem["2:550"][100] = 0x7e;
                simModem["2:550"][101] = 0x7d;
                int frameCount = 0;
                Func<byte[], byte[]> framed = request =>
                {
                    byte[] decoded = DiagPortProbe.Decode(DiagPortProbe.Encode(request));
                    if (!decoded.SequenceEqual(request) || decoded[6] != 2) throw new Exception("Unexpected framed request");
                    if (decoded[2] == 2 && !File.Exists(rollbackPath)) throw new Exception("Missing rollback");
                    frameCount++;
                    return DiagPortProbe.Decode(DiagPortProbe.Encode(counted(decoded)));
                };
                int verified = NvBackupService.Restore(framed, source, false, orig => QcnFile.Save(rollbackPath, orig),
                    () => false, line => {}, (a,b) => {});
                var before = QcnFile.Load(rollbackPath).Single();
                assert(verified == 1 && frameCount == 4 && writes == 5 && before.Subscription == 1 &&
                    before.Data[0] == 0 && before.Data[100] == 0x7e && simModem["2:550"][101] == 0x7d &&
                    DiagImeiRepair.DecodeImei(simModem["2:550"]) == slots[1].Value,
                    "Synthetic framed DIAG restore reads QCN, saves verified rollback, writes once and reads back");
                bool wrongIndex = Rejects<IOException>(() => NvBackupService.Restore(req =>
                {
                    var reply = framed(req);
                    reply[6] = 1;
                    return reply;
                }, source, false, orig => { throw new Exception("Unexpected backup"); }, () => false, line => {}, (a,b) => {}));
                assert(wrongIndex && writes == 5, "Reply for the wrong index stops restore before mutation");
            } finally { Directory.Delete(dir,true); }
        }
    }
}
