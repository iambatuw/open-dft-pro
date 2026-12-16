using System;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenDFT
{
    // Standard modem file service. No alternate route, unlock, modification or directory traversal.
    internal sealed class DiagQcnFiles
    {
        internal const byte Subsystem = 0x13;
        const byte Hello = 0, Open = 2, Close = 3, Read = 4, Stat = 15, GetItem = 39;
        const int Chunk = 1024;
        readonly Func<byte[], byte[]> exchange;
        readonly Func<bool> cancelled;
        int remaining = 32 * 1024 * 1024;

        internal DiagQcnFiles(Func<byte[], byte[]> exchange, Func<bool> cancelled)
        {
            this.exchange = exchange;
            this.cancelled = cancelled;
            var hello = Packet(Hello, 44);
            for (int offset = 4; offset < 28; offset += 4) Put(hello, offset, 0x100000);
            for (int offset = 28; offset < 40; offset += 4) Put(hello, offset, 1);
            Put(hello, 40, -1);
            try
            {
                var reply = Send(hello, 44);
                if (Get(reply, 28) != 1) throw new IOException("Unsupported modem file service version.");
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is TimeoutException)) throw;
                throw new IOException("EFS connection failed after reading numbered NV. " + ex.Message, ex);
            }
        }

        static byte[] Packet(byte command, int length)
        {
            var data = new byte[length];
            data[0] = 0x4b;
            data[1] = Subsystem;
            data[2] = command;
            return data;
        }

        static int Get(byte[] bytes, int offset) { return BitConverter.ToInt32(bytes, offset); }
        static void Put(byte[] data, int offset, int value) { BitConverter.GetBytes(value).CopyTo(data, offset); }

        byte[] Send(byte[] request, int minimum)
        {
            if (request[2] != Close && cancelled()) throw new OperationCanceledException();
            var reply = exchange(request);
            if (!DiagNvSession.Matches(request, reply) || reply.Length < minimum)
                throw new IOException("Unexpected or truncated modem file reply.");
            return reply;
        }

        static void CheckStatus(byte[] response, int offset)
        {
            int error = Get(response, offset);
            if (error != 0) throw new IOException("Modem file service error " + error + ".");
        }

        // The reference is untrusted. Only radio backup directories are accepted.
        // Validate the entire list before sending the first request. No OS file paths are derived from it.
        internal static string ParseDirectory(byte[] bytes, bool provisioning)
        {
            const string error = "Unsupported QCN radio file directory entry.";
            if (bytes == null || bytes.Length < (provisioning ? 3 : 10)) throw new InvalidDataException(error);
            int start = provisioning ? 0 : 8;
            int end = bytes.Length - (provisioning ? 1 : 0);
            if ((provisioning ? bytes[end] != 0 : Get(bytes, 0) != 0x01010001) || end - start > 251)
                throw new InvalidDataException(error);
            for (int i = start; i < end; i++)
            {
                byte b = bytes[i];
                if (!(b >= 'a' && b <= 'z' || b >= 'A' && b <= 'Z' || b >= '0' && b <= '9' ||
                    b == '/' || b == '_' || b == '.' || b == '-')) throw new InvalidDataException(error);
            }
            string path = Encoding.ASCII.GetString(bytes, start, end - start);
            string[] roots = provisioning ? new[] { "/nv/item_files/", "/cgps/", "/sd/" }
                                          : new[] { "/nv/item_files/", "/nv/reg_files/", "/rfc/" };
            if (!roots.Any(root => path.StartsWith(root, StringComparison.Ordinal)) ||
                path.Split('/').Skip(1).Any(p => p.Length == 0 || p.StartsWith(".", StringComparison.Ordinal)))
                throw new InvalidDataException(error);
            return path;
        }

        static byte[] PathPacket(byte command, string path)
        {
            int offset = command == Open ? 12 : 4;
            // Zero flags and mode open the existing file for reading only.
            var packet = Packet(command, offset + path.Length + 1);
            Encoding.ASCII.GetBytes(path).CopyTo(packet, offset);
            return packet;
        }

        internal byte[] ReadEntry(byte[] directory, bool provisioning)
        {
            string path = ParseDirectory(directory, provisioning);
            var stat = Send(PathPacket(Stat, path), 8);
            CheckStatus(stat, 4);
            if (stat.Length < 32) throw new IOException("Truncated modem file metadata.");
            int type = Get(stat, 8) & 0xf000;
            int size = Get(stat, 12);
            if (size < 0 || size > remaining) throw new IOException("QCN radio files exceed the size limit.");
            remaining -= size;
            if (type == 0xe000)
            {
                if (size > 4096) throw new IOException("Unsupported modem item size.");
                var item = Send(PathPacket(GetItem, path), 12);
                CheckStatus(item, 8);
                if (Get(item, 4) != size || item.Length != size + 12)
                    throw new IOException("Modem item size mismatch.");
                return item.Skip(12).ToArray();
            }
            if (type != 0x8000) throw new IOException("Unsupported modem file type.");
            var opened = Send(PathPacket(Open, path), 12);
            CheckStatus(opened, 8);
            int descriptor = Get(opened, 4);
            if (descriptor < 0) throw new IOException("Invalid modem file handle.");
            bool complete = false;
            try
            {
                byte[] data = new byte[size];
                int offset = 0;
                while (true)
                {
                    var request = Packet(Read, 16);
                    int requested = Math.Min(Chunk, size - offset + 1);
                    Put(request, 4, descriptor);
                    Put(request, 8, requested);
                    Put(request, 12, offset);
                    var reply = Send(request, 20);
                    CheckStatus(reply, 16);
                    int count = Get(reply, 12);
                    if (Get(reply, 4) != descriptor || Get(reply, 8) != offset || count < 0 ||
                        count > requested || count > size - offset || reply.Length != 20 + count)
                        throw new IOException("Modem file handle, offset or size mismatch.");
                    if (count == 0)
                    {
                        if (offset != size) throw new IOException("Modem file ended early.");
                        break;
                    }
                    Buffer.BlockCopy(reply, 20, data, offset, count);
                    offset += count;
                }
                complete = true;
                return data;
            }
            finally
            {
                var close = Packet(Close, 8);
                Put(close, 4, descriptor);
                try { CheckStatus(Send(close, 8), 4); }
                catch (Exception) { if (complete) throw; } // Preserve the first failure on read or cancellation.
            }
        }
    }
}
