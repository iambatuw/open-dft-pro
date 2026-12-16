using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenDFT
{
    // Read-only container checks. No path in the archive is used as a filesystem path.
    internal static class FirmwareInspector
    {
        private static readonly ushort[] ArcTable = BuildArcTable();

        private static ushort[] BuildArcTable()
        {
            var table = new ushort[256];
            for (int i = 0; i < table.Length; i++)
            {
                int value = i;
                for (int bit = 0; bit < 8; bit++)
                    value = (value >> 1) ^ ((value & 1) != 0 ? 0xA001 : 0);
                table[i] = (ushort)value;
            }
            return table;
        }

        internal static ushort Arc(ushort crc, byte[] data, int length)
        {
            for (int i = 0; i < length; i++)
                crc = (ushort)((crc >> 8) ^ ArcTable[(crc ^ data[i]) & 255]);
            return crc;
        }

        private static ulong Wide(byte[] data, int high, int low)
        {
            return ((ulong)BitConverter.ToUInt32(data, high) << 32) | BitConverter.ToUInt32(data, low);
        }

        private static string Field(byte[] bytes, int offset, int length)
        {
            string text = Encoding.Unicode.GetString(bytes, offset, length).Split('\0')[0].Trim();
            return Regex.Replace(text, @"\p{C}", "");
        }

        private static void ReadBlock(Stream input, byte[] buffer)
        {
            for (int offset = 0; offset < buffer.Length;)
            {
                int read = input.Read(buffer, offset, buffer.Length - offset);
                if (read == 0) throw new InvalidDataException("Truncated archive.");
                offset += read;
            }
        }

        private static void CheckStop(Func<bool> cancelled)
        {
            if (cancelled()) throw new OperationCanceledException();
        }

        internal static List<string> InspectPac(Stream input, Func<bool> cancelled)
        {
            const int headerLength = 2124, entryLength = 2580;
            var header = new byte[headerLength];
            ReadBlock(input, header);
            ulong fileSize = (ulong)input.Length;
            if (BitConverter.ToUInt32(header, 2116) != 0xFFFAFFFA || Wide(header, 44, 48) != fileSize)
                throw new InvalidDataException("Invalid PAC magic or package length.");
            if (Arc(0, header, 2120) != BitConverter.ToUInt16(header, 2120))
                throw new InvalidDataException("PAC header CRC mismatch.");
            uint count = BitConverter.ToUInt32(header, 1076);
            ulong table = BitConverter.ToUInt32(header, 1080);
            ulong end = table + (ulong)count * entryLength;
            if (count == 0 || count > 65536 || table < headerLength || end > fileSize)
                throw new InvalidDataException("Invalid PAC file table.");
            var lines = new List<string> {
                "Product: " + Field(header, 52, 512), "Version: " + Field(header, 564, 512),
                "Files: " + count
            };
            input.Position = (long)table;
            var entry = new byte[entryLength];
            for (int i = 0; i < count; i++)
            {
                CheckStop(cancelled);
                ReadBlock(input, entry);
                ulong offset = Wide(entry, 1536, 1552);
                ulong size = Wide(entry, 1532, 1540);
                if (BitConverter.ToUInt32(entry, 0) != entryLength ||
                    (size > 0 && (offset < end || offset > fileSize || size > fileSize - offset)))
                    throw new InvalidDataException("Invalid PAC entry at row " + (i + 1) + ".");
                lines.Add(Field(entry, 4, 512) + "   " + Field(entry, 516, 512) + "   " + size.ToString("N0") + " bytes");
            }
            input.Position = headerLength;
            var buffer = new byte[1024 * 1024];
            ushort crc = 0;
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                CheckStop(cancelled);
                crc = Arc(crc, buffer, n);
            }
            if (crc != BitConverter.ToUInt16(header, 2122))
                throw new InvalidDataException("PAC table or data CRC mismatch.");
            return lines;
        }

        internal static long TarNumber(byte[] header, int start, int length)
        {
            long number = 0;
            if (header[start] == 0x80 && length == 12)
            {
                for (int i = 1; i < length; i++) number = checked(number * 256 + header[start + i]);
                return number;
            }
            string field = Encoding.ASCII.GetString(header, start, length).Trim(' ', '\0');
            if (field.Length == 0 || field.Any(c => c < '0' || c > '7'))
                throw new InvalidDataException("Invalid TAR numeric field.");
            foreach (char digit in field) number = checked(number * 8 + digit - '0');
            return number;
        }

        // Common Odin suffix: MD5 hex alone or md5sum's hex + filename line.
        private static long VerifyMd5(Stream input, Func<bool> cancelled)
        {
            var tail = new byte[(int)Math.Min(4096L, input.Length)];
            input.Position = input.Length - tail.Length;
            ReadBlock(input, tail);
            var match = Regex.Match(Encoding.ASCII.GetString(tail), @"([a-fA-F0-9]{32})(?:[ \t]+[^\r\n\0]*)?\r?\n?\z");
            if (!match.Success) throw new InvalidDataException("Missing or unsupported Odin MD5 trailer.");
            long length = input.Length - tail.Length + match.Index;
            input.Position = 0;
            using (var md5 = MD5.Create())
            {
                var block = new byte[1024 * 1024];
                while (input.Position < length)
                {
                    CheckStop(cancelled);
                    int read = input.Read(block, 0, (int)Math.Min(length - input.Position, block.Length));
                    if (read == 0) throw new InvalidDataException("Truncated TAR.");
                    md5.TransformBlock(block, 0, read, null, 0);
                }
                md5.TransformFinalBlock(new byte[0], 0, 0);
                if (!string.Equals(BitConverter.ToString(md5.Hash).Replace("-", ""), match.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Odin MD5 mismatch.");
            }
            input.Position = 0;
            return length;
        }

        internal static List<string> InspectTar(Stream input, bool checkMd5, Func<bool> cancelled)
        {
            long length = checkMd5 ? VerifyMd5(input, cancelled) : input.Length;
            var header = new byte[512];
            var items = new List<string>();
            int zeros = 0;
            while (input.Position + 512 <= length)
            {
                CheckStop(cancelled);
                ReadBlock(input, header);
                if (header.All(b => b == 0)) { zeros++; continue; }
                if (zeros > 0) throw new InvalidDataException("Unexpected data following TAR end marker.");
                long checksum = TarNumber(header, 148, 8);
                for (int i = 148; i < 156; i++) header[i] = 32;
                if (header.Sum(b => (int)b) != checksum) throw new InvalidDataException("TAR header checksum mismatch.");
                long size = TarNumber(header, 124, 12);
                if (size > length - input.Position) throw new InvalidDataException("Truncated TAR entry.");
                string name = Encoding.UTF8.GetString(header, 0, 100).Split('\0')[0];
                if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
                    throw new InvalidDataException("Invalid TAR filename.");
                if (header[156] == 0 || header[156] == '0')
                {
                    if (items.Count >= 65536) throw new InvalidDataException("Too many TAR entries.");
                    items.Add(name + "   " + size.ToString("N0") + " bytes");
                }
                input.Position += checked((size + 511) / 512 * 512);
            }
            if (input.Position != length || zeros < 2 || items.Count == 0)
                throw new InvalidDataException("Empty or incomplete TAR archive.");
            return items;
        }
    }
}
