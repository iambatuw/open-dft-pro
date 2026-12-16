using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenDFT
{
    // Legacy and indexed NV_UE_IMEI_I. Subscription selection never falls back to legacy.
    public static class DiagImeiRepair
    {
        public static byte[] EncodeImei(string imei)
        {
            if (!OutputParsers.IsValidImei(imei))
                throw new ArgumentException("Check the 15 digits of the original factory IMEI and its checksum.");
            var data = new byte[9];
            data[0] = 8;
            data[1] = (byte)(((imei[0] - '0') << 4) | 10);
            for (int i = 1; i < 15; i += 2)
                data[2 + (i - 1) / 2] = (byte)((imei[i] - '0') | ((imei[i + 1] - '0') << 4));
            return data;
        }

        public static string DecodeImei(byte[] data)
        {
            if (data == null || data.Length < 9 || data[0] != 8) return null;
            if ((data[1] & 0x0F) != 0x0A) return null;
            var chars = new char[15];
            int d0 = (data[1] >> 4) & 0x0F;
            if (d0 > 9) return null;
            chars[0] = (char)('0' + d0);
            for (int i = 0; i < 7; i++)
            {
                int lo = data[2 + i] & 0x0F;
                int hi = (data[2 + i] >> 4) & 0x0F;
                if (lo > 9 || hi > 9) return null;
                chars[1 + i * 2] = (char)('0' + lo);
                chars[2 + i * 2] = (char)('0' + hi);
            }
            return new string(chars);
        }

        public static byte[] Request(bool write, byte[] data)
        {
            return DiagNvSession.Request(550, -1, write, data);
        }

        public static byte[] ParseResponse(byte[] response, bool write)
        {
            return DiagNvSession.Parse(Request(write, write ? new byte[128] : null), response);
        }
        internal static bool IsEmptyIdentity(byte[] data)
        {
            if (data == null || data.Length != 128) return false;
            return DecodeImei(data) == "000000000000000" || data.Take(9).All(b => b == 0) ||
                data.Take(9).All(b => b == 255);
        }

        internal static void PrepareOriginalRestore(byte[] original, byte[] requested)
        {
            if (original == null || requested == null || original.Length != 128 || requested.Length != 128)
                throw new InvalidDataException("Incomplete NV identity record. No overwrite.");
            string imei = DecodeImei(requested);
            if (!OutputParsers.IsValidImei(imei))
                throw new InvalidDataException("Invalid factory IMEI in the selected stream.");
            string current = DecodeImei(original);
            if (current != imei && !IsEmptyIdentity(original))
                throw new InvalidDataException("The selected record already contains a different or unrecognized identity. No overwrite.");
            // A restore must not replace device-specific padding with bytes from another record.
            Array.Copy(original, 9, requested, 9, 119);
        }

        public static void Repair(Func<byte[], byte[]> exchange, string imei, Action<byte[]> saveBackup, Func<bool> cancelled, int subscription = -1)
        {
            RepairSlots(exchange, new[] { new KeyValuePair<int, string>(subscription, imei) },
                (sub, original) => saveBackup(original), cancelled);
        }

        public static int RepairSlots(Func<byte[], byte[]> exchange, IEnumerable<KeyValuePair<int, string>> slots,
            Action<int, byte[]> saveBackup, Func<bool> cancelled)
        {
            var targets = new List<NvRecord>();
            var seen = new HashSet<string>();
            foreach (var slot in slots ?? Enumerable.Empty<KeyValuePair<int, string>>())
            {
                if (!seen.Add(slot.Value)) throw new ArgumentException("Duplicate factory IMEI across subscriptions.");
                var data = new byte[128];
                EncodeImei(slot.Value).CopyTo(data, 0);
                targets.Add(new NvRecord { Subscription = slot.Key, Item = 550, Data = data });
            }
            if (targets.Count == 0 || (targets.Count > 1 && targets.Any(r => r.Subscription == -1)))
                throw new ArgumentException("Select either Legacy or indexed subscriptions.");
            return NvBackupService.Restore(exchange, targets, false, originals =>
            {
                foreach (var record in originals)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    saveBackup(record.Subscription, (byte[])record.Data.Clone());
                }
            }, cancelled, line => { }, (current, total) => { });
        }

        public static void RepairPort(string portName, string imei, Action<byte[]> saveBackup, Func<bool> cancelled, int subscription = -1)
        {
            RepairPortSlots(portName, new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(subscription, imei) },
                (sub, orig) => saveBackup(orig), cancelled);
        }

        public static int RepairPortSlots(string portName, IEnumerable<KeyValuePair<int, string>> slots, Action<int, byte[]> saveBackup, Func<bool> cancelled)
        {
            if (cancelled()) throw new OperationCanceledException();
            if (!System.Text.RegularExpressions.Regex.IsMatch(portName ?? "", @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new ArgumentException("Select a Diagnostics COM port.");
            using (var session = new DiagNvSession(portName))
            {
                return RepairSlots(session.Exchange, slots, saveBackup, cancelled);
            }
        }
    }
}
