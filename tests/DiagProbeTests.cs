using System;
using System.IO;
using System.Linq;

namespace OpenDFT.Tests
{
    internal static class DiagProbeTests
    {
        private static bool Rejects<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return true; }
            return false;
        }

        // Synthetic records only. Never instantiate a serial port in these tests.
        private static byte[] Reply(byte[] request)
        {
            bool indexed = request[0] == 0x4b && request[1] == 0x30 && request[2] == 1;
            if (!indexed && request[0] != 0x26) throw new Exception("Unexpected command in read-only probe.");
            var reply = (byte[])request.Clone();
            int offset = indexed ? 8 : 3;
            int item = BitConverter.ToUInt16(request, indexed ? 4 : 1);
            if (item == 550)
                DiagImeiRepair.EncodeImei(indexed ? "356938035643809" : "490154203237518").CopyTo(reply, offset);
            else if (!indexed && (item == 4678 || item == 447))
                new byte[] { 2, 3, 4, 5, 6, 7 }.CopyTo(reply, offset);
            else throw new Exception("Unexpected read field.");
            return reply;
        }

        internal static void Run(Action<bool, string> assert)
        {
            var info = new DiagDeviceInfo();
            var version = new byte[55];
            assert(DiagPortProbe.ParseVersionResponse("TEST", version) == null, "Blank version frame cannot establish a connection");
            version[1] = (byte)'X';
            assert(Enumerable.Range(0, 55).All(size => DiagPortProbe.ParseVersionResponse("TEST", version.Take(size).ToArray()) == null),
                "Truncated version frame cannot establish a connection");
            assert(DiagPortProbe.ParseVersionResponse("TEST", version.Concat(new byte[12]).ToArray()) != null,
                "Version packet with additional vendor data retains a complete prefix");
            version[0] = 1;
            assert(DiagPortProbe.ParseVersionResponse("TEST", version) == null, "Unrelated opcode is not a version frame");
            int calls = 0;
            DiagPortProbe.ReadNvFields(info, request =>
            {
                calls++;
                var reply = Reply(request);
                if (request[0] == 0x4b && request[6] == 2) reply[reply.Length - 2] = 6;
                return reply;
            }, () => false);
            assert(calls == 5 && info.LegacyImei == "490154203237518" && info.Imei1 == "356938035643809" &&
                info.Imei2 == "Bad parameter (NV status 6)" && info.UnavailableFields == 1,
                "Default and NV 1 survive an unavailable NV 2 without assigning physical SIM slots");
            assert(info.WifiMac == "020304050607" && info.BtMac == "070605040302", "MAC reads follow a field-specific rejection");
            calls = 0;
            DiagPortProbe.ReadNvFields(info, request =>
            {
                switch (++calls)
                {
                    case 1: throw new NvStatusException(5);
                    case 2: throw new NvStatusException(8);
                    case 3: DiagNvSession.CheckRejection(request, new byte[] { 0x14 }.Concat(request).ToArray()); break;
                    case 4: throw new TimeoutException();
                }
                return (byte[])request.Clone();
            }, () => false);
            assert(info.UnavailableFields == 5 && info.LegacyImei.Contains("status 5") && info.Imei1.Contains("status 8") &&
                info.Imei2.Contains("0x14") && info.WifiMac == "Timed out" && info.BtMac == "Unrecognized record",
                "Rejected, inactive, timed-out and malformed fields are distinguished from success");
            DiagPortProbe.ReadNvFields(info, Reply, () => false);
            assert(info.UnavailableFields == 0 && info.Imei2 == "356938035643809", "A clean probe resets all previous field errors");
            DiagPortProbe.ReadIdentityArrays(info, sub => Enumerable.Repeat((byte)0x32, 128).ToArray());
            assert(info.UnavailableFields == 3 && info.LegacyImei == "Unrecognized record", "Unrecognized identity data stays unavailable");

            calls = 0;
            assert(Rejects<OperationCanceledException>(() => DiagPortProbe.ReadNvFields(info,
                request => { calls++; return Reply(request); }, () => calls == 2)) && calls == 2, "STOP prevents any further field requests");
            calls = 0;
            assert(Rejects<OperationCanceledException>(() => DiagPortProbe.ReadNvFields(info,
                request => { calls++; return Reply(request); }, () => calls == 5)), "STOP after the last response prevents completion");
            calls = 0;
            assert(Rejects<IOException>(() => DiagPortProbe.ReadNvFields(info, request =>
            {
                if (++calls == 2) throw new IOException("Disconnected");
                return Reply(request);
            }, () => false)) && calls == 2, "Disconnect after a successful field cannot return a successful report");
            assert(Rejects<IOException>(() => DiagPortProbe.ReadNvFields(info, request =>
            {
                var reply = Reply(request);
                reply[1] ^= 1;
                return reply;
            }, () => false)), "Wrong NV response aborts the probe");
            assert(Rejects<InvalidDataException>(() => DiagPortProbe.ReadNvFields(info,
                request => { throw new InvalidDataException("Bad frame"); }, () => false)), "Malformed transport data is not a missing field");
            assert(Rejects<NvStatusException>(() => DiagPortProbe.ReadNvFields(info,
                request => { throw new NvStatusException(7); }, () => false)), "Unexpected modem error is not silently discarded");
            assert(Rejects<IOException>(() => DiagPortProbe.ReadNvFields(info, request =>
            {
                DiagNvSession.CheckRejection(request, new byte[] { 0x14, request[0] });
                return Reply(request);
            }, () => false)), "Ambiguous error echo cannot be attributed to a single field");
            assert(!DiagImeiRepair.IsEmptyIdentity(null) && !DiagImeiRepair.IsEmptyIdentity(new byte[0]) &&
                !DiagImeiRepair.IsEmptyIdentity(new byte[127]) && !DiagImeiRepair.IsEmptyIdentity(new byte[129]),
                "Missing or truncated records cannot be treated as blank identities");
            assert(Rejects<InvalidDataException>(() => DiagImeiRepair.PrepareOriginalRestore(new byte[1], new byte[128])) &&
                Rejects<InvalidDataException>(() => DiagImeiRepair.PrepareOriginalRestore(new byte[128], null)),
                "Malformed originals and requests cannot reach a restore");
            calls = 0;
            foreach (var bad in new[] { null, new NvRecord(), new NvRecord { Data = new byte[127] }, new NvRecord { Data = new byte[128], Subscription = 2 } })
            {
                assert(Rejects<InvalidDataException>(() => NvBackupService.Restore(request => { calls++; return Reply(request); },
                    new[] { new NvRecord { Data = new byte[128] }, bad }, false, records => calls++, () => false, line => { }, (i, n) => { })) &&
                    calls == 0, "An invalid record anywhere in a batch blocks all transport and backup callbacks");
            }
        }
    }
}
