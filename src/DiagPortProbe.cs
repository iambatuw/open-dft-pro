using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Linq;
using System.Text;

namespace OpenDFT
{
    public sealed class DiagDeviceInfo
    {
        public string ComPort { get; set; }
        public string CompileDate { get; set; }
        public string CompileTime { get; set; }
        public string MsmVersion { get; set; }
        public string MobileModel { get; set; }
        public string RawSummary { get; set; }
        public string LegacyImei { get; set; }
        public string Imei1 { get; set; }
        public string Imei2 { get; set; }
        public string WifiMac { get; set; }
        public string BtMac { get; set; }
    }

    // Minimal Qualcomm DIAG version & read-only NV telemetry probe.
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

        public static string FormatInstallFailure(ActionResult result)
        {
            if (result == null) return "Install not confirmed (no response).";
            var parts = new List<string>();
            foreach (var raw in new[] { result.Error, result.Stderr, result.Stdout })
            {
                string s = (raw ?? "").Trim();
                if (!string.IsNullOrEmpty(s) && !parts.Any(p => string.Equals(p, s, StringComparison.Ordinal)))
                    parts.Add(s);
            }
            string detail = string.Join(" | ", parts);
            if (detail.IndexOf("INSTALL_PARSE_FAILED_BAD_SHARED_USER_ID", StringComparison.OrdinalIgnoreCase) >= 0 ||
                detail.IndexOf("android.uid.system", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Android blocked this APK because it requests shared system UID (android.uid.system) on a non-preload build. " +
                       "Use Enable Diag(No Root) -> Auto (MIUI / HyperOS) dialer code (*#*#717717#*#* or *#*#73694364#*#*), or Enable Diag with root. Details: " + detail;
            }
            return string.IsNullOrEmpty(detail) ? "Install not confirmed." : "Install not confirmed. " + detail;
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

        public static DiagDeviceInfo ParseVersionResponse(string comPort, byte[] response)
        {
            if (response == null || response.Length <= 1 || response[0] != 0x00) return null;
            var info = new DiagDeviceInfo { ComPort = comPort };
            info.CompileDate = ReadAsciiSlice(response, 1, 11);
            info.CompileTime = ReadAsciiSlice(response, 12, 8);
            info.MsmVersion = ReadAsciiSlice(response, 39, 8);
            if (response.Length > 49) info.MobileModel = response[49].ToString();
            var text = new StringBuilder();
            for (int i = 1; i < response.Length && text.Length < 80; i++)
                if (response[i] >= 32 && response[i] <= 126) text.Append((char)response[i]);
            info.RawSummary = text.ToString().Trim();
            return info;
        }

        private static string ReadAsciiSlice(byte[] data, int offset, int length)
        {
            if (data == null || data.Length < offset + length) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < length; i++)
            {
                byte b = data[offset + i];
                if (b == 0) break;
                if (b >= 32 && b <= 126) sb.Append((char)b);
            }
            string s = sb.ToString().Trim();
            return s.Length > 0 ? s : null;
        }

        public static string FormatMac(byte[] data, bool reverse)
        {
            if (data == null || data.Length < 6) return null;
            bool allZero = true, allFf = true;
            var sb = new StringBuilder(12);
            for (int i = 0; i < 6; i++)
            {
                byte b = data[reverse ? (5 - i) : i];
                if (b != 0x00) allZero = false;
                if (b != 0xFF) allFf = false;
                sb.Append(b.ToString("X2"));
            }
            return (allZero || allFf) ? null : sb.ToString();
        }

        public static DiagDeviceInfo ReadDiagDeviceInfo(string comPort, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(comPort) || !System.Text.RegularExpressions.Regex.IsMatch(comPort, @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                error = "Invalid DIAG COM port.";
                return null;
            }
            DiagDeviceInfo info = null;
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
                        info = ParseVersionResponse(comPort, response);
                        if (info != null) break;
                    }
                    if (info == null)
                    {
                        error = comPort + " did not answer the DIAG version request.";
                        return null;
                    }
                    ReadIdentityArrays(info, subscription => TryReadNvRaw(port, 550, subscription));
                    info.WifiMac = FormatMac(TryReadNvRaw(port, 4678, -1), false);
                    info.BtMac = FormatMac(TryReadNvRaw(port, 447, -1), true);
                }
                return info;
            }
            catch (Exception ex)
            {
                if (info != null) return info;
                error = comPort + ": " + ex.Message;
                return null;
            }
        }

        private static byte[] TryReadNvRaw(SerialPort port, ushort item, int subscription)
        {
            try
            {
                var req = DiagNvSession.Request(item, subscription, false, null);
                return DiagNvSession.Parse(req, DiagNvSession.Exchange(port, req, 1500));
            }
            catch { return null; }
        }

        internal static void ReadIdentityArrays(DiagDeviceInfo info, Func<int, byte[]> read)
        {
            // An indexed read failure must never relabel the legacy record as an indexed one.
            info.LegacyImei = DescribeIdentity(read(-1));
            info.Imei1 = DescribeIdentity(read(0));
            info.Imei2 = DescribeIdentity(read(1));
        }

        private static string DescribeIdentity(byte[] data)
        {
            if (data == null || data.Length != 128) return "Protected / Unavailable";
            if (DiagImeiRepair.IsEmptyIdentity(data)) return "Empty";
            string value = DiagImeiRepair.DecodeImei(data);
            if (!OutputParsers.IsValidImei(value)) return "Unrecognized record";
            return "***********" + value.Substring(11);
        }

        public static ActionResult ReadVersion(string comPort)
        {
            string err;
            var info = ReadDiagDeviceInfo(comPort, out err);
            if (info == null) return new ActionResult { Success = false, Error = err };
            return new ActionResult { Success = true, Stdout = comPort + " DIAG responded" + (!string.IsNullOrEmpty(info.RawSummary) ? " | " + info.RawSummary : "") };
        }
    }
}
