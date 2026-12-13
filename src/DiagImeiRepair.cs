using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;

namespace OpenDFT
{
    // Standard, non-indexed NV_UE_IMEI_I only. No security unlocking or SIM mapping.
    public static class DiagImeiRepair
    {
        public static byte[] EncodeImei(string imei)
        {
            if (!OutputParsers.IsValidImei(imei) || imei.All(c => c == '0'))
                throw new ArgumentException("Enter the original 15-digit factory IMEI with a valid check digit.");
            var data = new byte[9];
            data[0] = 8;
            data[1] = (byte)(((imei[0] - '0') << 4) | 10);
            for (int i = 1; i < 15; i += 2)
                data[2 + (i - 1) / 2] = (byte)((imei[i] - '0') | ((imei[i + 1] - '0') << 4));
            return data;
        }

        public static byte[] Request(bool write, byte[] data)
        {
            if (write && (data == null || data.Length != 128)) throw new ArgumentException("Expected 128 NV bytes.");
            var packet = new byte[133];
            packet[0] = write ? (byte)0x27 : (byte)0x26;
            packet[1] = 0x26; packet[2] = 0x02; // NV item 550, little endian
            if (write) Array.Copy(data, 0, packet, 3, 128);
            return packet;
        }

        public static byte[] ParseResponse(byte[] response, bool write)
        {
            if (response == null || response.Length != 133 || response[0] != (write ? 0x27 : 0x26) ||
                response[1] != 0x26 || response[2] != 0x02)
                throw new IOException("Invalid or unsupported NV 550 response.");
            int status = response[131] | (response[132] << 8);
            if (status != 0) throw new IOException("Modem rejected NV 550 with status " + status + ". No retry or unlock attempted.");
            return response.Skip(3).Take(128).ToArray();
        }

        public static void Repair(Func<byte[], byte[]> exchange, string imei, Action<byte[]> saveBackup, Func<bool> cancelled)
        {
            var encoded = EncodeImei(imei);
            if (cancelled()) throw new OperationCanceledException();
            var original = ParseResponse(exchange(Request(false, null)), false);
            saveBackup((byte[])original.Clone()); // Must complete before sending any write.
            var updated = (byte[])original.Clone();
            Array.Copy(encoded, updated, encoded.Length); // Preserve all unrelated bytes.
            if (cancelled()) throw new OperationCanceledException();
            // Read again to ensure the pre-write backup still describes the current record.
            if (!original.SequenceEqual(ParseResponse(exchange(Request(false, null)), false)))
                throw new IOException("NV record changed during backup. Write cancelled.");
            if (cancelled()) throw new OperationCanceledException();
            try
            {
                ParseResponse(exchange(Request(true, updated)), true);
                // Finish bounded verification even when STOP arrives after the write started.
                var actual = ParseResponse(exchange(Request(false, null)), false);
                if (!actual.SequenceEqual(updated)) throw new IOException("NV read-back differs from the requested record.");
            }
            catch (Exception ex)
            {
                throw new IOException("Write was attempted but verification did not complete. Device state may have changed. Keep the backup. " + ex.Message, ex);
            }
        }

        public static void RepairPort(string portName, string imei, Action<byte[]> saveBackup, Func<bool> cancelled)
        {
            EncodeImei(imei);
            if (!System.Text.RegularExpressions.Regex.IsMatch(portName ?? "", @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new ArgumentException("Select a Diagnostics COM port.");
            using (var port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One))
            {
                port.ReadTimeout = 200; port.WriteTimeout = 1000;
                port.Open();
                Repair(request => Exchange(port, request), imei, saveBackup, cancelled);
            }
        }

        private static byte[] Exchange(SerialPort port, byte[] request)
        {
            port.DiscardInBuffer();
            var frame = DiagPortProbe.Encode(request);
            port.Write(frame, 0, frame.Length);
            var buffer = new List<byte>();
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 5000)
            {
                int value;
                try { value = port.ReadByte(); } catch (TimeoutException) { continue; }
                buffer.Add((byte)value);
                if (buffer.Count > 16384) throw new IOException("Oversized DIAG frame.");
                if (value != 0x7e) continue;
                var reply = DiagPortProbe.Decode(buffer.ToArray());
                buffer.Clear();
                if (reply == null || reply.Length == 0) continue;
                if (reply[0] == request[0] && reply.Length >= 3 && reply[1] == request[1] && reply[2] == request[2]) return reply;
                if (reply[0] == 0x13 || reply[0] == 0x14 || reply[0] == 0x15 || reply[0] == 0x18 || reply[0] == 0x42)
                    throw new IOException("DIAG request rejected (0x" + reply[0].ToString("X2") + ").");
            }
            throw new TimeoutException("No matching NV 550 response within 5 seconds.");
        }
    }
}
