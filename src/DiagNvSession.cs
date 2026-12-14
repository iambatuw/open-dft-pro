using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;

namespace OpenDFT
{
    public sealed class NvStatusException : IOException
    {
        public readonly int Status;
        public NvStatusException(int status) : base("Modem NV status " + status + ".") { Status = status; }
    }

    public sealed class DiagNvSession : IDisposable
    {
        private readonly SerialPort port;
        public DiagNvSession(string name)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name ?? "", @"^COM\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) throw new ArgumentException("Invalid COM port.");
            port = new SerialPort(name, 115200, Parity.None, 8, StopBits.One) { ReadTimeout = 200, WriteTimeout = 1000 };
            try { port.Open(); } catch { port.Dispose(); throw; }
        }
        public void Dispose() { port.Dispose(); }

        public static byte[] Request(ushort item, int subscription, bool write, byte[] data)
        {
            if (subscription < -1 || subscription > 1) throw new ArgumentException("Unsupported subscription.");
            if (write && (data == null || data.Length != 128)) throw new ArgumentException("Expected 128 bytes.");
            int offset = subscription == -1 ? 3 : 8;
            var request = new byte[offset + 130];
            if (subscription == -1) request[0] = write ? (byte)0x27 : (byte)0x26;
            else
            {
                request[0] = 0x4b; request[1] = 0x30; request[2] = write ? (byte)2 : (byte)1;
                request[6] = (byte)(subscription + 1); // DIAG indexed NV uses 1 for SIM 1 and 2 for SIM 2.
            }
            int idOffset = subscription == -1 ? 1 : 4;
            request[idOffset] = (byte)item; request[idOffset + 1] = (byte)(item >> 8);
            if (write) Array.Copy(data, 0, request, offset, 128);
            return request;
        }

        public static bool Matches(byte[] request, byte[] reply)
        {
            int header = request[0] == 0x4b ? 8 : 3;
            return reply != null && reply.Length >= header && request.Take(header).SequenceEqual(reply.Take(header));
        }

        public static byte[] Parse(byte[] request, byte[] reply)
        {
            if (!Matches(request, reply) || reply.Length != request.Length) throw new IOException("Unexpected NV reply (item or subscription mismatch).");
            int offset = request[0] == 0x4b ? 8 : 3;
            int status = reply[offset + 128] | (reply[offset + 129] << 8);
            if (status != 0) throw new NvStatusException(status);
            return reply.Skip(offset).Take(128).ToArray();
        }

        public byte[] Exchange(byte[] request)
        {
            return Exchange(port, request, 5000);
        }

        public static byte[] Exchange(SerialPort port, byte[] request, int timeoutMs = 5000)
        {
            port.DiscardInBuffer();
            var frame = DiagPortProbe.Encode(request);
            port.Write(frame, 0, frame.Length);
            var buffer = new List<byte>();
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < timeoutMs)
            {
                int value;
                try { value = port.ReadByte(); } catch (TimeoutException) { continue; }
                buffer.Add((byte)value);
                if (buffer.Count > 16384) throw new IOException("Oversized DIAG frame.");
                if (value != 0x7e) continue;
                var reply = DiagPortProbe.Decode(buffer.ToArray()); buffer.Clear();
                if (reply == null || reply.Length == 0) continue;
                if (Matches(request, reply)) return reply;
                // DIAG error packets echo the rejected command. Ignore unrelated traffic.
                if ((reply[0] == 0x13 || reply[0] == 0x14 || reply[0] == 0x15 || reply[0] == 0x18 || reply[0] == 0x42) &&
                    reply.Length > 1 && reply[1] == request[0])
                    throw new IOException("DIAG command rejected (0x" + reply[0].ToString("X2") + ").");
            }
            throw new TimeoutException("No matching NV response within " + (timeoutMs / 1000.0).ToString("0.#") + " seconds.");
        }
    }
}
