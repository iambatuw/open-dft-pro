using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        public string ModemModel { get; set; }
        public string MsmVersion { get; set; }
        public string MobileModel { get; set; }
        public string RawSummary { get; set; }
        public string LegacyImei { get; set; }
        public string Imei1 { get; set; }
        public string Imei2 { get; set; }
        public string WifiMac { get; set; }
        public string BtMac { get; set; }
        public int UnavailableFields { get; internal set; }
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
                       "On supported Xiaomi devices use Enable Diag to open the built-in MTB main screen. Details: " + detail;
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
            // libqcdm DMCmdVersionInfoRsp has a fixed 55-byte prefix. model[8] and msm_ver are distinct.
            if (response == null || response.Length < 55 || response[0] != 0x00) return null;
            var info = new DiagDeviceInfo { ComPort = comPort };
            info.CompileDate = ReadAsciiSlice(response, 1, 11);
            info.CompileTime = ReadAsciiSlice(response, 12, 8);
            info.ModemModel = ReadAsciiSlice(response, 39, 8);
            if (info.CompileDate == null && info.CompileTime == null && info.ModemModel == null) return null;
            info.MobileModel = response[49].ToString();
            info.MsmVersion = response[53].ToString();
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
            return ReadDiagDeviceInfo(comPort, out error, () => false);
        }

        public static DiagDeviceInfo ReadDiagDeviceInfo(string comPort, out string error, Func<bool> cancelled)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(comPort) || !System.Text.RegularExpressions.Regex.IsMatch(comPort, @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                error = "Invalid DIAG COM port.";
                return null;
            }
            if (cancelled == null) cancelled = () => false;
            if (cancelled()) throw new OperationCanceledException();
            try
            {
                using (var port = new SerialPort(comPort, 115200, Parity.None, 8, StopBits.One))
                {
                    DiagDeviceInfo info = null;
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
                        if (cancelled()) throw new OperationCanceledException();
                        int next;
                        try { next = port.ReadByte(); }
                        catch (TimeoutException) { continue; }
                        frame.Add((byte)next);
                        if (frame.Count > 16384) throw new IOException("Oversized DIAG version frame.");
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
                    ReadNvFields(info, nvRequest => DiagNvSession.Exchange(port, nvRequest, 1500), cancelled);
                    return info;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                error = comPort + ": " + ex.Message;
                return null;
            }
        }

        internal static void ReadNvFields(DiagDeviceInfo info, Func<byte[], byte[]> exchange, Func<bool> cancelled)
        {
            Func<ushort, int, byte[]> read = (item, subscription) =>
            {
                if (cancelled()) throw new OperationCanceledException();
                var request = DiagNvSession.Request(item, subscription, false, null);
                return DiagNvSession.Parse(request, exchange(request));
            };
            ReadIdentityArrays(info, subscription => read(550, subscription));
            info.WifiMac = ReadField(info, () => read(4678, -1), data => FormatMac(data, false));
            info.BtMac = ReadField(info, () => read(447, -1), data => FormatMac(data, true));
            if (cancelled()) throw new OperationCanceledException();
        }

        // A field-specific rejection is not a dead port. Transport errors and malformed frames must propagate.
        private static string ReadField(DiagDeviceInfo info, Func<byte[]> read, Func<byte[], string> format)
        {
            string reason;
            try
            {
                byte[] data = read();
                if (data == null || data.Length != 128) reason = "Unavailable";
                else
                {
                    string result = format(data);
                    if (result != null) return result;
                    reason = "Unrecognized record";
                }
            }
            catch (NvStatusException ex)
            {
                switch (ex.Status)
                {
                    case 5: reason = "Inactive (NV status 5)"; break;
                    case 6: reason = "Bad parameter (NV status 6)"; break;
                    case 8: reason = "Not defined (NV status 8)"; break;
                    default: throw;
                }
            }
            catch (DiagParameterException) { reason = "Bad parameter (DIAG 0x14)"; }
            catch (TimeoutException) { reason = "Timed out"; }
            info.UnavailableFields++;
            return reason;
        }

        internal static void ReadIdentityArrays(DiagDeviceInfo info, Func<int, byte[]> read)
        {
            // An indexed read failure must never relabel the legacy record as an indexed one.
            info.UnavailableFields = 0;
            info.LegacyImei = ReadField(info, () => read(-1), DescribeIdentity);
            info.Imei1 = ReadField(info, () => read(0), DescribeIdentity);
            info.Imei2 = ReadField(info, () => read(1), DescribeIdentity);
        }

        private static string DescribeIdentity(byte[] data)
        {
            if (DiagImeiRepair.IsEmptyIdentity(data)) return "Empty";
            string value = DiagImeiRepair.DecodeImei(data);
            return OutputParsers.IsValidImei(value) ? value : null;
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
