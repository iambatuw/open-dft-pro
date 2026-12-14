using System;
using System.Collections.Generic;
using System.IO;

namespace OpenDFT.Tests
{
    internal static class QcnFileTests
    {
        public static void Run(Action<bool, string> assert)
        {
            string dir = Path.Combine(Path.GetTempPath(), "opendft-qcn-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try {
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

                // NvBackupService Scan and Restore tests
                var simModem = new Dictionary<string, byte[]>();
                var d10 = new byte[128]; d10[0] = 0xAA;
                var d550 = new byte[128]; d550[0] = 0x55;
                simModem["2:10"] = d10;
                simModem["2:550"] = d550;
                assert(DiagNvSession.Request(550, 0, false, null)[6] == 1 &&
                    DiagNvSession.Request(550, 1, false, null)[6] == 2,
                    "SIM 1 and SIM 2 map to DIAG subscription indices 1 and 2");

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
            } finally { Directory.Delete(dir,true); }
        }
    }
}
