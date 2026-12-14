using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;

namespace OpenDFT
{
    // Legacy and indexed NV_UE_IMEI_I. Subscription selection never falls back to legacy.
    public static class DiagImeiRepair
    {
        public static byte[] EncodeImei(string imei)
        {
            if (string.IsNullOrEmpty(imei) || imei.Length != 15 || imei.Any(c => c < '0' || c > '9') || imei.All(c => c == '0'))
                throw new ArgumentException("Enter a 15-digit numeric IMEI (not all zeros).");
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
        public static void Repair(Func<byte[], byte[]> exchange, string imei, Action<byte[]> saveBackup, Func<bool> cancelled, int subscription = -1)
        {
            var encoded = EncodeImei(imei);
            if (cancelled()) throw new OperationCanceledException();
            var original = DiagNvSession.Parse(DiagNvSession.Request(550, subscription, false, null), exchange(DiagNvSession.Request(550, subscription, false, null)));
            saveBackup((byte[])original.Clone()); // Must complete before sending any write.
            var updated = (byte[])original.Clone();
            Array.Copy(encoded, updated, encoded.Length); // Preserve all unrelated bytes.
            if (cancelled()) throw new OperationCanceledException();
            // Read again to ensure the pre-write backup still describes the current record.
            if (!original.SequenceEqual(DiagNvSession.Parse(DiagNvSession.Request(550, subscription, false, null), exchange(DiagNvSession.Request(550, subscription, false, null)))))
                throw new IOException("NV record changed during backup. Write cancelled.");
            if (cancelled()) throw new OperationCanceledException();
            try
            {
                DiagNvSession.Parse(DiagNvSession.Request(550, subscription, true, updated), exchange(DiagNvSession.Request(550, subscription, true, updated)));
                // Finish bounded verification even when STOP arrives after the write started.
                var actual = DiagNvSession.Parse(DiagNvSession.Request(550, subscription, false, null), exchange(DiagNvSession.Request(550, subscription, false, null)));
                if (!actual.SequenceEqual(updated)) throw new IOException("NV read-back differs from the requested record.");
            }
            catch (Exception ex)
            {
                throw new IOException("Write was attempted but verification did not complete. Device state may have changed. Keep the backup. " + ex.Message, ex);
            }
        }

        public static void RepairPort(string portName, string imei, Action<byte[]> saveBackup, Func<bool> cancelled, int subscription = -1)
        {
            RepairPortSlots(portName, new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(subscription, imei) },
                (sub, orig) => saveBackup(orig), cancelled);
        }

        public static void RepairPortSlots(string portName, IEnumerable<KeyValuePair<int, string>> slots, Action<int, byte[]> saveBackup, Func<bool> cancelled)
        {
            var slotList = slots == null ? new List<KeyValuePair<int, string>>() : slots.ToList();
            if (slotList.Count == 0) throw new ArgumentException("Select at least one IMEI slot.");
            foreach (var entry in slotList) EncodeImei(entry.Value);
            if (!System.Text.RegularExpressions.Regex.IsMatch(portName ?? "", @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new ArgumentException("Select a Diagnostics COM port.");
            using (var session = new DiagNvSession(portName))
            {
                foreach (var entry in slotList)
                    Repair(session.Exchange, entry.Value, orig => saveBackup(entry.Key, orig), cancelled, entry.Key);
            }
        }
    }
}