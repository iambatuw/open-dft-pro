using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Text;

namespace OpenDFT
{
    // Minimal Qualcomm DIAG version probe. It never sends NV or EFS commands.
    public static class DiagPortProbe
    {
        public static bool IsCandidate(ComPortInfo port)
        {
            if (port == null || string.IsNullOrWhiteSpace(port.ComPort)) return false;
            string label = (port.Name + " " + port.Description).ToUpperInvariant();
            string id = (port.PnpDeviceId ?? "").ToUpperInvariant();
            if (id.Contains("PID_9008") || label.Contains("9008") || label.Contains("QDLOADER") ||
                label.Contains("EDL") || label.Contains("NMEA")) return false;
            return label.Contains("DIAG") && (port.ChipHint == "Qualcomm" || port.ChipHint == "Xiaomi USB");
        }

        public static bool InstallConfirmed(ActionResult result)
        {
            if (result == null || !result.Success) return false;
            string output = result.Stdout + "\n" + result.Stderr;
            if (output.IndexOf("Failure", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return Array.Exists(output.Split('\n'), line => line.Trim() == "Success");
        }

        public static ushort Crc16(byte[] data)
        {
            ushort crc = 0xffff;
            foreach (byte value in data)
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0x8408 : crc >> 1);
            }
            return (ushort)(crc ^ 0xffff);
        }

        public static byte[] Encode(byte[] payload)
        {
            ushort crc = Crc16(payload);
            var frame = new List<byte>();
            foreach (byte value in Combine(payload, (byte)(crc & 0xff), (byte)(crc >> 8)))
            {
                if (value == 0x7e || value == 0x7d) { frame.Add(0x7d); frame.Add((byte)(value ^ 0x20)); }
                else frame.Add(value);
            }
            frame.Add(0x7e);
            return frame.ToArray();
        }

        private static byte[] Combine(byte[] payload, byte low, byte high)
        {
            var data = new byte[payload.Length + 2];
            Array.Copy(payload, data, payload.Length);
            data[data.Length - 2] = low;
            data[data.Length - 1] = high;
            return data;
        }

        public static byte[] Decode(byte[] frame)
        {
            if (frame == null || frame.Length < 4 || frame[frame.Length - 1] != 0x7e) return null;
            var bytes = new List<byte>();
            for (int i = 0; i < frame.Length - 1; i++)
            {
                byte value = frame[i];
                if (value == 0x7d)
                {
                    if (++i >= frame.Length - 1) return null;
                    value = (byte)(frame[i] ^ 0x20);
                }
                bytes.Add(value);
            }
            if (bytes.Count < 3) return null;
            int len = bytes.Count - 2;
            var payload = bytes.GetRange(0, len).ToArray();
            ushort received = (ushort)(bytes[len] | (bytes[len + 1] << 8));
            return Crc16(payload) == received ? payload : null;
        }

        public static ActionResult ReadVersion(string comPort)
        {
            if (string.IsNullOrWhiteSpace(comPort) || !System.Text.RegularExpressions.Regex.IsMatch(comPort, @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return new ActionResult { Success = false, Error = "Invalid DIAG COM port." };
            try
            {
                using (var port = new SerialPort(comPort, 115200, Parity.None, 8, StopBits.One))
                {
                    port.ReadTimeout = 300;
                    port.WriteTimeout = 1000;
                    port.Open();
                    port.DiscardInBuffer();
                    byte[] request = Encode(new byte[] { 0x00 });
                    port.Write(request, 0, request.Length);
                    var frame = new List<byte>();
                    var timer = Stopwatch.StartNew();
                    while (timer.ElapsedMilliseconds < 3000)
                    {
                        int next;
                        try { next = port.ReadByte(); }
                        catch (TimeoutException) { continue; }
                        frame.Add((byte)next);
                        if (next != 0x7e) continue;
                        byte[] response = Decode(frame.ToArray());
                        frame.Clear();
                        if (response == null || response.Length <= 1 || response[0] != 0x00) continue;
                        var text = new StringBuilder();
                        for (int i = 1; i < response.Length && text.Length < 80; i++)
                            if (response[i] >= 32 && response[i] <= 126) text.Append((char)response[i]);
                        return new ActionResult { Success = true, Stdout = comPort + " DIAG responded" + (text.Length > 0 ? " | " + text.ToString().Trim() : "") };
                    }
                }
                return new ActionResult { Success = false, Error = comPort + " did not answer the DIAG version request." };
            }
            catch (Exception ex) { return new ActionResult { Success = false, Error = comPort + ": " + ex.Message }; }
        }
    }
}
