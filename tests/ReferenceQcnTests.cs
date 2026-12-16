using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenDFT.Tests
{
    internal static class ReferenceQcnTests
    {
        static byte[] DirectoryEntry(string path, bool provisioning)
        {
            var ascii = Encoding.ASCII.GetBytes(path);
            if (provisioning) return ascii.Concat(new byte[] { 0 }).ToArray();
            return new byte[] { 1, 0, 1, 1, 0, 0, 0, 0 }.Concat(ascii).ToArray();
        }

        static void AddFile(QcnFile.Archive a, string path, int index, bool provisioning)
        {
            var target = provisioning ? a.Provisioning : a.Efs;
            target.Add("EFS_Dir/" + index.ToString("X8"), DirectoryEntry(path, provisioning));
            target.Add("EFS_Data/" + index.ToString("X8"), new byte[] { 0xff, 0x01 });
        }

        static NvRecord Identity(int array)
        {
            byte[] data = new byte[128];
            DiagImeiRepair.EncodeImei(array < 0 ? "490154203237518" : "356938035643809").CopyTo(data, 0);
            data[120] = 0xff;
            return new NvRecord { Subscription = array, Item = 550, Data = data };
        }

        static QcnFile.Archive Sample()
        {
            var a = new QcnFile.Archive
            {
                Profile = "000001AB", Version = new byte[] { 1, 0, 2, 0, 0, 0 },
                Records = new List<NvRecord>
                {
                    new NvRecord { Item = 8, Subscription = -1, Data = new byte[128] }, Identity(-1),
                    new NvRecord { Item = 8, Subscription = 0, Data = new byte[128] }, Identity(0),
                    new NvRecord { Item = 120, Subscription = 1, Data = new byte[128] }
                }
            };
            AddFile(a, "/rfc/testing", 1, false);
            AddFile(a, "/nv/item_files/empty", 2, false);
            AddFile(a, "/nv/item_files/test", 1, true);
            return a;
        }

        // This fake implements only the expected read requests and requires the exact array on the wire.
        sealed class Modem
        {
            internal int Requests, Identities, Closed, Opened, Chunks;
            internal bool InUse, Cancel;
            internal string Fault;
            internal readonly List<string> Keys = new List<string>();
            int size;
            static int Int(byte[] b, int pos) { return BitConverter.ToInt32(b, pos); }
            static void Put(byte[] b, int pos, int number) { BitConverter.GetBytes(number).CopyTo(b, pos); }
            static byte[] Reply(byte[] command, int count)
            {
                var data = new byte[count];
                Array.Copy(command, data, 4);
                return data;
            }

            byte[] Nv(byte[] req)
            {
                bool indexed = req[0] == 0x4b;
                int start = indexed ? 8 : 3;
                int array = indexed ? req[6] - 1 : -1;
                int item = BitConverter.ToUInt16(req, indexed ? 4 : 1);
                if ((indexed ? req[1] != 0x30 || req[2] != 1 : req[0] != 0x26) ||
                    req.Length != start + 130 || req.Skip(start).Any(v => v != 0))
                    throw new Exception("Unexpected write or malformed request.");
                Keys.Add(array + ":" + item);
                var resp = (byte[])req.Clone();
                if (item == 550)
                {
                    Identities++;
                    Identity(array).Data.CopyTo(resp, start);
                    if ((Fault == "wrong" && Identities == 2) || (Fault == "changed" && Identities == 3))
                        resp[start + 1] ^= 0x10;
                }
                else
                {
                    if (Fault == "status") resp[start + 128] = 6;
                    if (Fault == "inactive") resp[start + 128] = 5;
                    if (Fault == "reject") DiagNvSession.CheckRejection(req, new byte[] { 0x14 }.Concat(req).ToArray());
                    if (Fault == "disconnect") throw new TimeoutException();
                    if (Fault == "other") resp[1] ^= 1;
                    resp[start] = (byte)(array + 10);
                }
                resp[start + 120] = 0x41;
                return resp;
            }

            internal byte[] Exchange(byte[] req)
            {
                Requests++;
                if (req[0] != 0x4b || req[1] == 0x30) return Nv(req);
                if (req[1] != 0x13 || req[3] != 0) throw new Exception("Unexpected file service.");
                byte[] reply;
                switch (req[2])
                {
                    case 0:
                        if (req.Length != 44 || Int(req, 28) != 1) throw new Exception("Bad service handshake.");
                        if (Fault == "hello") return new byte[0];
                        return (byte[])req.Clone();
                    case 15:
                        if (InUse || req[req.Length - 1] != 0) throw new Exception("Missing close or terminator.");
                        string path = Encoding.ASCII.GetString(req, 4, req.Length - 5);
                        bool item = path.StartsWith("/nv/item_files/test", StringComparison.Ordinal);
                        size = path.Contains("empty") ? 0 : item ? 7 : 2049;
                        reply = Reply(req, 32);
                        Put(reply, 8, item ? 0xe000 : 0x8000);
                        Put(reply, 12, size);
                        if (Fault == "denied") Put(reply, 4, 13);
                        if (Fault == "huge") Put(reply, 12, int.MaxValue);
                        if (Fault == "symlink") Put(reply, 8, 0xa000);
                        if (Fault == "badstat") return reply.Take(12).ToArray();
                        return reply;
                    case 39:
                        reply = Reply(req, 12 + size);
                        Put(reply, 4, size);
                        if (Fault == "short-item") return reply.Take(reply.Length - 1).ToArray();
                        reply[12] = 0x12;
                        return reply;
                    case 2:
                        if (Int(req, 4) != 0 || Int(req, 8) != 0 || req[12] != '/' || req[req.Length - 1] != 0 || InUse)
                            throw new Exception("Open must be read-only.");
                        reply = Reply(req, 12);
                        Put(reply, 4, 11);
                        InUse = true;
                        Opened++;
                        return reply;
                    case 4:
                        if (!InUse || req.Length != 16 || Int(req, 4) != 11 || Int(req, 8) > 1024)
                            throw new Exception("Bad file read request.");
                        int offset = Int(req, 12);
                        int count = Math.Min(Int(req, 8), size - offset);
                        Chunks++;
                        if (Fault == "cancel") Cancel = true;
                        if (Fault == "early-end") count = 0;
                        if (Fault == "grew" && offset == size) count = 1;
                        reply = Reply(req, 20 + count);
                        Put(reply, 4, Fault == "handle" ? 42 : 11);
                        Put(reply, 8, Fault == "offset" ? 100 : offset);
                        Put(reply, 12, Fault == "short" ? count + 1 : count);
                        if (Fault == "read-error") Put(reply, 16, 13);
                        for (int i = 0; i < count; i++) reply[20 + i] = (byte)((i + offset) % 199);
                        return reply;
                    case 3:
                        if (!InUse || req.Length != 8 || Int(req, 4) != 11) throw new Exception("Bad close.");
                        InUse = false;
                        Closed++;
                        reply = Reply(req, 8);
                        if (Fault == "close") Put(reply, 4, 1);
                        return reply;
                    default: throw new Exception("No other operation is allowed.");
                }
            }
        }

        static bool Fails<T>(Action operation) where T : Exception
        {
            try { operation(); return false; }
            catch (T) { return true; }
        }

        internal static void Run(Action<bool, string> check)
        {
            var plan = new ReferenceQcn(Sample());
            var modem = new Modem();
            int step = 0;
            var actual = plan.Read(request =>
            {
                byte[] wire = DiagPortProbe.Encode(request);
                byte[] answer = modem.Exchange(DiagPortProbe.Decode(wire));
                return DiagPortProbe.Decode(DiagPortProbe.Encode(answer));
            }, () => false, (current, total) =>
            {
                if (current != ++step || total != 10) throw new Exception("Reference backup progress mismatch.");
            });
            check(step == 10 && modem.Closed == 2 && modem.Opened == 2 && modem.Chunks == 5,
                "Reference read checks EOF, closes regular files and reads item files");
            check(modem.Keys.SequenceEqual(new[] { "-1:550", "0:550", "-1:8", "0:8", "1:120", "-1:550", "0:550" }),
                "Sparse reference matches both identities twice and asks only for listed array keys");
            check(actual.Records[0].Data[0] == 9 && actual.Records[2].Data[0] == 10 &&
                actual.Records[4].Data[0] == 11 && actual.Records.All(r => r.Data[120] == 0x41) &&
                actual.Efs["EFS_Data/00000001"][2048] == 2048 % 199 &&
                actual.Efs["EFS_Data/00000002"].Length == 0 && actual.Provisioning["EFS_Data/00000001"][0] == 0x12,
                "No old NV bytes or file payloads are copied into the new read");
            foreach (var reason in new[] { "wrong", "changed", "status", "inactive", "reject", "disconnect", "other",
                "hello", "denied", "badstat", "huge", "symlink", "short-item", "early-end", "grew",
                "offset", "handle", "short", "read-error", "close" })
            {
                var bad = new Modem { Fault = reason };
                bool failed = Fails<IOException>(() => plan.Read(bad.Exchange, () => false, (n,t) => { }));
                check(failed && bad.Closed == bad.Opened && (reason != "wrong" || bad.Requests == 2) &&
                    (reason != "denied" || bad.Opened == 0), "Strict reference read rejects " + reason);
            }
            var stop = new Modem { Fault = "cancel" };
            check(Fails<OperationCanceledException>(() => plan.Read(stop.Exchange, () => stop.Cancel, (n,t) => { }))
                && !stop.InUse && stop.Closed == 1, "Cancelled read closes the file without reading the next chunk");
            var nvOnly = Sample();
            nvOnly.Efs.Clear();
            nvOnly.Provisioning.Clear();
            var nvModem = new Modem();
            var nvRead = new ReferenceQcn(nvOnly).Read(nvModem.Exchange, () => false, (n,t) => { });
            check(nvModem.Requests == 7 && !nvRead.HasExtraSections && nvRead.Records.Count == 5,
                "A numbered-only reference never enters the file service");
            var handshake = new Modem { Fault = "hello" };
            try { plan.Read(handshake.Exchange, () => false, (n,t) => { }); check(false, "Handshake failure missing"); }
            catch (IOException ex) { check(ex.Message.Contains("EFS connection failed"), "File service rejection is distinct from an NV rejection"); }
            var missing = Sample();
            missing.Records.RemoveAll(n => n.Item == 550);
            check(Fails<InvalidDataException>(() => new ReferenceQcn(missing)), "No reference read without device identity");
            var invalid = Sample();
            invalid.Records[1].Data[0] = 0;
            check(Fails<InvalidDataException>(() => new ReferenceQcn(invalid)), "Invalid reference identity rejected");
            var extra = Sample();
            extra.HasDeviceMetadata = true;
            check(Fails<InvalidDataException>(() => new ReferenceQcn(extra)), "Unrefreshable metadata cannot be silently dropped");
            foreach (string path in new[] { "/etc/test", "/nv/item_files/../other", "/nv/item_files/./other",
                "/nv/item_files//sub", "/nv/item_files/other\0more", "/nv/item_files/test",
                "/nv/item_files/test\\path", "/nv/item_files/" + new string('x', 240) })
            {
                var bad = Sample();
                AddFile(bad, path, 3, true);
                check(Fails<InvalidDataException>(() => new ReferenceQcn(bad)), "Unsafe or duplicate path rejected before connecting");
            }
            foreach (bool provisioning in new[] { false, true })
            {
                var dir = DirectoryEntry("/nv/item_files/x", provisioning);
                dir[provisioning ? dir.Length - 1 : 0] = 99;
                check(Fails<InvalidDataException>(() => DiagQcnFiles.ParseDirectory(dir, provisioning)),
                    "Reject invalid file path metadata");
            }
            var dirPath = Path.Combine(Path.GetTempPath(), "opendft-reference-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dirPath);
            try
            {
                foreach (var ext in new[] { ".qcn", ".xqcn" })
                {
                    string output = Path.Combine(dirPath, "mixed" + ext);
                    QcnFile.SaveArchive(output, actual, () => false);
                    var reopened = QcnFile.Inspect(output);
                    check(reopened.Version.SequenceEqual(actual.Version) && reopened.Profile == actual.Profile &&
                        reopened.Records.Count == 5 && reopened.EfsPairs == 2 && reopened.ProvisioningPairs == 1 &&
                        reopened.Efs["EFS_Data/00000002"].Length == 0 &&
                        reopened.Provisioning["EFS_Data/00000001"].SequenceEqual(actual.Provisioning["EFS_Data/00000001"]) &&
                        new ReferenceQcn(reopened).RecordCount == 5, ext + " reference backup round-trip including empty file");
                    check(Fails<InvalidDataException>(() => QcnFile.Load(output)), "Mixed backup still requires explicit restore filters");
                    if (ext == ".xqcn")
                    {
                        string xml = File.ReadAllText(output);
                        File.WriteAllText(output, xml.Replace("010002000000", "01 00 02 00 00 00"));
                        check(QcnFile.Inspect(output).Version.SequenceEqual(actual.Version), "XQCN accepts whitespace between hex bytes");
                        File.WriteAllText(output, xml.Replace("010002000000", "0100020000GG"));
                        check(Fails<InvalidDataException>(() => QcnFile.Inspect(output)), "Invalid hex in the version stream stops reference loading");
                    }
                    int calls = 0;
                    check(Fails<OperationCanceledException>(() => QcnFile.SaveArchive(Path.Combine(dirPath, "stopped" + ext),
                        actual, () => ++calls == 5)) && Directory.GetFiles(dirPath, "*" + ext).Length == 1,
                        ext + " interrupted save leaves no partial file");
                }
                TestScale(dirPath, check);
            }
            finally { Directory.Delete(dirPath, true); }
        }

        static void TestScale(string folder, Action<bool,string> check)
        {
            // Only cardinalities are reproduced. All keys, paths and file data are synthetic.
            var a = Sample();
            a.Efs.Clear();
            a.Provisioning.Clear();
            for (int i = 0; i < 261; i++)
                a.Records.Add(new NvRecord { Subscription = -1, Item = (ushort)(2000 + i), Data = new byte[128] });
            for (int i = 0; i < 71; i++)
                a.Records.Add(new NvRecord { Subscription = 0, Item = (ushort)(3000 + i), Data = new byte[128] });
            a.Records.Add(new NvRecord { Subscription = 1, Item = 4001, Data = new byte[128] });
            for (int i = 0; i < 63; i++) AddFile(a, "/rfc/test" + i, i, false);
            for (int i = 0; i < 785; i++)
                AddFile(a, "/nv/item_files/" + (i < 111 ? "empty" : "test") + i, i, true);
            var modem = new Modem();
            var fresh = new ReferenceQcn(a).Read(modem.Exchange, () => false, (n,t) => { });
            foreach (string ext in new[] { ".qcn", ".xqcn" })
            {
                string file = Path.Combine(folder, "large" + ext);
                QcnFile.SaveArchive(file, fresh, () => false);
                var b = QcnFile.Inspect(file);
                if (ext == ".qcn")
                    check(QcnFile.InspectStructure(file).Count == 1709,
                        "Binary reference backup preserves all 1700 streams and 9 storages");
                check(b.Records.Count == 338 && b.EfsPairs == 63 && b.ProvisioningPairs == 785 &&
                    b.Provisioning.Values.Count(bytes => bytes.Length == 0) == 111 &&
                    b.Records.Count(r => r.Subscription < 0) == 263 && b.Records.Count(r => r.Subscription == 0) == 73 &&
                    b.Records.Count(r => r.Subscription == 1) == 2 && modem.Opened == modem.Closed &&
                    !modem.Keys.Any(k => k.EndsWith(":22")), ext + " sparse profile with 338 NV and 848 radio file pairs");
            }
        }
    }
}
