using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace OpenDFT
{
    // Read TAR records in transport order without unpacking device files on the host.
    // Compare sorted file and directory records, ignoring ordering, timestamps and transport padding.
    internal sealed class TwrpTar : IDisposable
    {
        const int Block = 512;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        readonly SortedDictionary<string, string> records = new SortedDictionary<string, string>(StringComparer.Ordinal);
        readonly SHA256 sha = SHA256.Create();
        long remaining;
        string name, description, metadata;
        int zeros, files;
        bool extension;

        static string ReadText(byte[] header, int start, int length)
        {
            int end = Array.IndexOf(header, (byte)0, start, length);
            return Utf8.GetString(header, start, end < 0 ? length : end - start);
        }

        static string EntryPath(byte[] header)
        {
            string path = ReadText(header, 0, 100);
            string prefix = ReadText(header, 345, 155);
            if (prefix.Length != 0) path = prefix + "/" + path;
            // TWRP Strip_Root_Dir can retain one leading slash.
            if (path.StartsWith("./", StringComparison.Ordinal)) path = path.Substring(2);
            else if (path.StartsWith("/", StringComparison.Ordinal)) path = path.Substring(1);
            path = path.TrimEnd('/');
            if (path.Length == 0 || path.Contains("\\") || path.Contains(":") || path.Any(char.IsControl) ||
                path.Split('/').Any(p => p.Length == 0 || p == "." || p == ".."))
                throw new InvalidDataException("Unsafe EXT4 TAR path.");
            return path;
        }

        void BeginEntry(byte[] header)
        {
            long checksum = FirmwareInspector.TarNumber(header, 148, 8);
            for (int i = 148; i < 156; i++) header[i] = 32;
            if (header.Sum(b => (int)b) != checksum) throw new InvalidDataException("EXT4 TAR header checksum failed.");
            remaining = FirmwareInspector.TarNumber(header, 124, 12);
            if (remaining > 512L * 1024 * 1024) throw new InvalidDataException("EXT4 TAR member too large.");
            char type = (char)header[156];
            extension = type == 'x';
            if (extension)
            {
                if (metadata != null || remaining == 0 || remaining > Block)
                    throw new InvalidDataException("Unsupported EXT4 TAR metadata.");
                return;
            }
            bool directory = type == '5';
            if ((!directory && type != '0' && type != '\0') || (directory && remaining != 0) || header[157] != 0)
                throw new InvalidDataException("Unsupported EXT4 TAR entry type.");
            name = EntryPath(header);
            if (records.Count >= 65536 || records.ContainsKey(name))
                throw new InvalidDataException("Duplicate or excessive EXT4 TAR entries.");
            description = (directory ? "D" : "F") + "/" + FirmwareInspector.TarNumber(header, 100, 8) +
                "/" + FirmwareInspector.TarNumber(header, 108, 8) + "/" + FirmwareInspector.TarNumber(header, 116, 8) +
                "/" + remaining + "/" + metadata;
            metadata = null;
            if (!directory) files++;
            sha.Initialize();
            if (remaining == 0) EndEntry();
        }

        void EndEntry()
        {
            sha.TransformFinalBlock(new byte[0], 0, 0);
            records.Add(name, description + "/" + BitConverter.ToString(sha.Hash));
        }

        public void Append(byte[] data)
        {
            if (data.Length % Block != 0) throw new InvalidDataException("Misaligned EXT4 TAR stream.");
            for (int offset = 0; offset < data.Length; offset += Block)
            {
                if (remaining > 0)
                {
                    int used = (int)Math.Min(remaining, Block);
                    for (int i = used; i < Block; i++)
                        if (data[offset + i] != 0) throw new InvalidDataException("Invalid EXT4 TAR padding.");
                    if (extension)
                    {
                        // Only accept one SELinux attribute. Never allow PAX path or size overrides.
                        string record = Utf8.GetString(data, offset, used);
                        if (!record.StartsWith(used + " RHT.security.selinux=", StringComparison.Ordinal) ||
                            !record.EndsWith("\n", StringComparison.Ordinal) || record.IndexOf('\n') != used - 1 || record.Contains("\0"))
                            throw new InvalidDataException("Unsupported EXT4 TAR extension.");
                        metadata = Convert.ToBase64String(data, offset, used);
                    }
                    else sha.TransformBlock(data, offset, used, null, 0);
                    remaining -= used;
                    if (!extension && remaining == 0) EndEntry();
                    continue;
                }
                int pos = offset;
                while (pos < offset + Block && data[pos] == 0) pos++;
                if (pos == offset + Block) { zeros++; continue; }
                if (zeros > 0) throw new InvalidDataException("Unexpected data after EXT4 TAR end.");
                var header = new byte[Block];
                Buffer.BlockCopy(data, offset, header, 0, Block);
                BeginEntry(header);
            }
        }

        public string Finish()
        {
            if (remaining != 0 || metadata != null || zeros < 2 || files == 0)
                throw new InvalidDataException("Empty or incomplete EXT4 TAR backup.");
            sha.Initialize();
            foreach (var record in records)
            {
                for (int i = record.Key.IndexOf('/'); i >= 0; i = record.Key.IndexOf('/', i + 1))
                {
                    string parent;
                    if (records.TryGetValue(record.Key.Substring(0, i), out parent) && parent[0] != 'D')
                        throw new InvalidDataException("EXT4 TAR file used as a directory.");
                }
                byte[] bytes = Utf8.GetBytes(record.Key + "\0" + record.Value + "\n");
                sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
            }
            sha.TransformFinalBlock(new byte[0], 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "");
        }

        public void Dispose() { sha.Dispose(); }
    }
}
