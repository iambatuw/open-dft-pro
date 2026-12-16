using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Xml;

namespace OpenDFT
{
    public sealed class NvRecord { public ushort Item; public int Subscription; public byte[] Data; }
    public static class QcnFile
    {
        public sealed class StructureEntry { public string Path; public long Size; }
        public static List<StructureEntry> InspectStructure(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".qcn", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected a binary .qcn file.");
            var entries = new List<StructureEntry>();
            IStorage root = null;
            try { StgOpenStorage(path, null, ModeRead, IntPtr.Zero, 0, out root); WalkStructure(root, "", 0, entries); }
            finally { Release(root); }
            return entries;
        }
        static void WalkStructure(IStorage storage, string prefix, int depth, List<StructureEntry> output)
        {
            if (depth > 12) throw new InvalidDataException("QCN nesting too deep.");
            IEnumSTATSTG e = null;
            try
            {
                storage.EnumElements(0, IntPtr.Zero, 0, out e);
                var stats = new System.Runtime.InteropServices.ComTypes.STATSTG[1];
                while (NextEntry(e, stats))
                {
                    if (output.Count >= 20000) throw new InvalidDataException("Too many QCN entries.");
                    var st = stats[0];
                    string itemPath = prefix.Length == 0 ? st.pwcsName : prefix + "/" + st.pwcsName;
                    output.Add(new StructureEntry { Path = itemPath, Size = st.type == 2 ? st.cbSize : -1 });
                    if (st.type == 1)
                    {
                        IStorage child = null;
                        try { storage.OpenStorage(st.pwcsName, null, ModeRead, IntPtr.Zero, 0, out child); WalkStructure(child, itemPath, depth + 1, output); }
                        finally { Release(child); }
                    }
                    else if (st.type != 2) throw new InvalidDataException("Unsupported QCN entry type.");
                }
            }
            finally { Release(e); }
        }
        const int MaxBytes = 32 * 1024 * 1024;
        const int ModeRead = 0x10, ModeWrite = 0x12;
        static readonly string[] Names = { "NV_ITEM_ARRAY", "NV_ITEM_ARRAY_SIM_1", "NV_ITEM_ARRAY_SIM_2" };
        [DllImport("ole32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void StgOpenStorage(string name, IStorage priority, int mode, IntPtr exclude, int reserved, out IStorage storage);
        [DllImport("ole32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void StgCreateDocfile(string name, int mode, int reserved, out IStorage storage);
        [ComImport, Guid("0000000B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStorage
        {
            void CreateStream([MarshalAs(UnmanagedType.LPWStr)] string name, int mode, int reserved1, int reserved2, out IStream stream);
            void OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr reserved1, int mode, int reserved2, out IStream stream);
            void CreateStorage([MarshalAs(UnmanagedType.LPWStr)] string name, int mode, int reserved1, int reserved2, out IStorage storage);
            void OpenStorage([MarshalAs(UnmanagedType.LPWStr)] string name, IStorage priority, int mode, IntPtr exclude, int reserved, out IStorage storage);
            void CopyTo(int count, IntPtr iid, IntPtr exclude, IStorage destination);
            void MoveElementTo(string name, IStorage destination, string newName, int flags);
            void Commit(int flags); void Revert();
            void EnumElements(int reserved1, IntPtr reserved2, int reserved3, out IEnumSTATSTG enumerator);
            void DestroyElement(string name); void RenameElement(string oldName, string newName);
            void SetElementTimes(string name, IntPtr creation, IntPtr access, IntPtr modification);
            void SetClass(ref Guid clsid); void SetStateBits(int bits, int mask); void Stat(out System.Runtime.InteropServices.ComTypes.STATSTG stat, int flags);
        }
        [ComImport, Guid("0000000D-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumSTATSTG { [PreserveSig] int Next(int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex=0)] System.Runtime.InteropServices.ComTypes.STATSTG[] stats, IntPtr fetched); void Skip(int count); void Reset(); void Clone(out IEnumSTATSTG other); }
        static void Release(object o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
        static bool NextEntry(IEnumSTATSTG e, System.Runtime.InteropServices.ComTypes.STATSTG[] stats)
        {
            int status = e.Next(1, stats, IntPtr.Zero);
            if (status == 1) return false; // S_FALSE is the only normal end of enumeration.
            if (status != 0) throw new InvalidDataException("Could not enumerate all QCN streams.");
            return true;
        }
        public sealed class Archive
        {
            public List<NvRecord> Records { get; internal set; }
            internal string Profile = "00000000";
            internal byte[] Version;
            internal bool HasDeviceMetadata;
            internal readonly Dictionary<string, byte[]> Efs = new Dictionary<string, byte[]>();
            internal readonly Dictionary<string, byte[]> Provisioning = new Dictionary<string, byte[]>();
            public int EfsPairs { get { return Efs.Count / 2; } }
            public int ProvisioningPairs { get { return Provisioning.Count / 2; } }
            public bool HasExtraSections { get { return EfsPairs + ProvisioningPairs != 0; } }

            public List<NvRecord> SelectRecords(int subscription, bool skipImei, bool identityOnly)
            {
                if (subscription < -1 || subscription > 1 || (identityOnly && skipImei))
                    throw new ArgumentException("Invalid NV selection.");
                var source = Records.Where(r => r.Subscription == subscription).ToList();
                if (source.Count == 0) throw new InvalidDataException("Selected NV array is empty or absent. No fallback.");
                if (!skipImei && source.All(r => r.Item != 550))
                    throw new InvalidDataException("No NV 550 in this array. Select Skip IMEI to process other records.");
                var result = source.Where(r => r.Item == 550 ? !skipImei : !identityOnly).ToList();
                if (result.Count == 0) throw new InvalidDataException("No records remain after filtering this array.");
                return result;
            }

            public void ExportEfs(string path)
            {
                if (EfsPairs == 0) throw new InvalidDataException("This backup contains no EFS file pairs.");
                SaveVerified(path, temp =>
                {
                    using (var file = new FileStream(temp, FileMode.Truncate, FileAccess.Write, FileShare.None))
                    using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                    {
                        foreach (var pair in Efs)
                            using (var output = zip.CreateEntry(pair.Key).Open())
                                output.Write(pair.Value, 0, pair.Value.Length);
                    }
                    using (var zip = ZipFile.OpenRead(temp))
                    {
                        if (zip.Entries.Count != Efs.Count) throw new IOException("Incomplete EFS export.");
                        foreach (var pair in Efs)
                        {
                            using (var input = zip.GetEntry(pair.Key).Open())
                            using (var copy = new MemoryStream())
                            {
                                input.CopyTo(copy);
                                if (!copy.ToArray().SequenceEqual(pair.Value)) throw new IOException("EFS verification failed.");
                            }
                        }
                    }
                });
            }
        }

        public static List<NvRecord> Load(string path)
        {
            var archive = Inspect(path);
            if (archive.HasExtraSections) throw new InvalidDataException("Mixed QCN needs explicit numbered NV selection.");
            return archive.Records;
        }

        public static Archive Inspect(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".qcn" && ext != ".xqcn") throw new InvalidDataException("Expected a .qcn or .xqcn file.");
            if (new FileInfo(path).Length > MaxBytes * 3L) throw new InvalidDataException("Backup is too large.");
            var input = new ArchiveReader();
            if (ext == ".xqcn") ReadXml(path, input); else ReadCompound(path, input);
            input.ValidatePairs();
            var streams = input.Arrays;
            var result = new List<NvRecord>(); var seen = new HashSet<string>();
            for (int s = 0; s < Names.Length; s++) { byte[] data; if (!streams.TryGetValue(Names[s], out data)) continue;
                if (data.Length % 136 != 0) throw new InvalidDataException("Invalid NV array length.");
                for (int p = 0; p < data.Length; p += 136) {
                    uint item = (uint)(data[p+4] | data[p+5] << 8 | data[p+6] << 16 | data[p+7] << 24);
                    if (data[p] != 136 || data[p+1] != 0 || data[p+2] != 1 || data[p+3] != 0 || item > ushort.MaxValue) throw new InvalidDataException("Invalid NV record.");
                    string key = s + ":" + item; if (!seen.Add(key)) throw new InvalidDataException("Duplicate NV item.");
                    var value = new byte[128]; Buffer.BlockCopy(data, p + 8, value, 0, 128);
                    result.Add(new NvRecord { Item = (ushort)item, Subscription = s - 1, Data = value });
                }
            }
            if (result.Count == 0) throw new InvalidDataException("Backup contains no NV records.");
            input.Archive.Records = result;
            return input.Archive;
        }

        sealed class ArchiveReader
        {
            public readonly Archive Archive = new Archive();
            public readonly Dictionary<string, byte[]> Arrays = new Dictionary<string, byte[]>();
            string profile;
            int entries;
            long bytes;

            public void CountEntry()
            {
                if (++entries > 20000) throw new InvalidDataException("Too many QCN entries.");
            }

            static bool IsId(string s)
            {
                return s.Length == 8 && s.All(c => Uri.IsHexDigit(c));
            }

            public void Add(string path, byte[] data)
            {
                bytes += data.Length;
                if (bytes > MaxBytes * 3L) throw new InvalidDataException("Too much QCN stream data.");
                if (path == "File_Version" && data.Length <= 64 && Archive.Version == null)
                {
                    Archive.Version = data;
                    return;
                }
                string[] parts = path.Split('/');
                if (parts.Length < 3 || !IsId(parts[0]) || parts[1] != "default")
                    throw new InvalidDataException("Unsupported QCN profile.");
                if (profile != null && parts[0] != profile) throw new InvalidDataException("Multiple QCN profiles.");
                Archive.Profile = profile = parts[0];
                if (parts.Length == 3 && (parts[2] == "Mobile_Property_Info" || parts[2] == "Feature_Mask"))
                {
                    Archive.HasDeviceMetadata = true;
                    return;
                }
                if (parts.Length == 4 && parts[2] == "NV_NUMBERED_ITEMS" && Array.IndexOf(Names, parts[3]) >= 0)
                {
                    if (Arrays.ContainsKey(parts[3])) throw new InvalidDataException("Duplicate NV stream.");
                    Arrays.Add(parts[3], data);
                    return;
                }
                if (parts.Length == 5 && (parts[3] == "EFS_Dir" || parts[3] == "EFS_Data") && IsId(parts[4]))
                {
                    // Only fixed section names and numeric IDs become ZIP paths. Never use a phone path.
                    string key = parts[3] + "/" + parts[4].ToUpperInvariant();
                    if (parts[2] == "EFS_Backup" && !Archive.Efs.ContainsKey(key))
                    {
                        Archive.Efs.Add(key, data);
                        return;
                    }
                    if (parts[2] == "Provisioning_Item_Files" && !Archive.Provisioning.ContainsKey(key))
                    {
                        Archive.Provisioning.Add(key, data);
                        return;
                    }
                }
                throw new InvalidDataException("Unsupported or duplicate QCN stream.");
            }

            public void ValidatePairs()
            {
                foreach (var section in new[] { Archive.Efs, Archive.Provisioning })
                    foreach (string key in section.Keys)
                    {
                        string id = key.Substring(key.IndexOf('/') + 1);
                        if (!section.ContainsKey("EFS_Dir/" + id) || !section.ContainsKey("EFS_Data/" + id))
                            throw new InvalidDataException("Unpaired QCN file streams.");
                    }
            }
        }

        static byte[] ReadHex(string value, int length)
        {
            if (value.Length < 2 * length) throw new InvalidDataException("Invalid stream length.");
            var data = new byte[length];
            int pos = 0;
            foreach (char c in value)
            {
                if (Char.IsWhiteSpace(c)) continue;
                if (pos >= length * 2 || !Uri.IsHexDigit(c)) throw new InvalidDataException("Invalid hex stream.");
                int digit = Uri.FromHex(c);
                if ((pos & 1) == 0) data[pos / 2] = (byte)(digit << 4);
                else data[pos / 2] |= (byte)digit;
                pos++;
            }
            if (pos != 2 * length) throw new InvalidDataException("Invalid stream length.");
            return data;
        }

        static void ReadXml(string path, ArchiveReader streams)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes * 3L };
            using (var reader = XmlReader.Create(path, settings)) {
                var stack = new List<string>(); var siblings = new Stack<HashSet<string>>(); bool root = false;
                while (reader.Read()) {
                    if (reader.NodeType == XmlNodeType.Element) {
                        streams.CountEntry();
                        if (reader.Name == "Storage") {
                            string name = reader.GetAttribute("Name"); if (String.IsNullOrEmpty(name) || name.Contains("/") || stack.Count > 12) throw new InvalidDataException("Invalid storage.");
                            if (!root) { root = true; if (stack.Count != 0) throw new InvalidDataException("Invalid XML root."); }
                            else if (stack.Count == 0) throw new InvalidDataException("Multiple roots.");
                            if (siblings.Count > 0 && !siblings.Peek().Add("S:" + name)) throw new InvalidDataException("Duplicate storage.");
                            stack.Add(name); siblings.Push(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                            if (reader.IsEmptyElement) { stack.RemoveAt(stack.Count-1); siblings.Pop(); }
                        } else if (reader.Name == "Stream" && stack.Count > 0) {
                            string name = reader.GetAttribute("Name"), value = reader.GetAttribute("Value"), len = reader.GetAttribute("Length"); int length;
                            if (String.IsNullOrEmpty(name) || name.Contains("/") || value == null || !Int32.TryParse(len, out length) || length < 0 || length > MaxBytes || !siblings.Peek().Add("T:" + name)) throw new InvalidDataException("Invalid stream.");
                            byte[] data = ReadHex(value, length);
                            streams.Add(stack.Count == 1 ? name : String.Join("/", stack.Skip(1)) + "/" + name, data);
                            if (!reader.IsEmptyElement) throw new InvalidDataException("Invalid stream element.");
                        } else throw new InvalidDataException("Unsupported XML element.");
                    } else if (reader.NodeType == XmlNodeType.EndElement && reader.Name == "Storage") { stack.RemoveAt(stack.Count-1); siblings.Pop(); }
                    else if ((reader.NodeType == XmlNodeType.Text || reader.NodeType == XmlNodeType.CDATA) && !String.IsNullOrWhiteSpace(reader.Value)) throw new InvalidDataException("Unexpected XML content.");
                }
                if (!root || stack.Count != 0) throw new InvalidDataException("Invalid XML document.");
            }
        }
        static void ReadCompound(string path, ArchiveReader streams) { IStorage root = null; try { StgOpenStorage(path, null, ModeRead, IntPtr.Zero, 0, out root); Walk(root, "", 0, streams); } finally { Release(root); } }
        static void Walk(IStorage storage, string path, int depth, ArchiveReader streams)
        {
            if (depth > 12) throw new InvalidDataException("Backup nesting too deep."); IEnumSTATSTG e = null;
            try { storage.EnumElements(0, IntPtr.Zero, 0, out e); var stats = new System.Runtime.InteropServices.ComTypes.STATSTG[1];
                while (NextEntry(e, stats)) { streams.CountEntry(); var st = stats[0]; string p = path.Length == 0 ? st.pwcsName : path + "/" + st.pwcsName;
                    if (st.type == 1) { IStorage child = null; try { storage.OpenStorage(st.pwcsName, null, ModeRead, IntPtr.Zero, 0, out child); Walk(child, p, depth + 1, streams); } finally { Release(child); } }
                    else if (st.type == 2) { if (st.cbSize < 0 || st.cbSize > MaxBytes) throw new InvalidDataException("Stream too large."); IStream stream = null; try { storage.OpenStream(st.pwcsName, IntPtr.Zero, ModeRead, 0, out stream); byte[] b = new byte[(int)st.cbSize]; IntPtr read = Marshal.AllocCoTaskMem(4); try { stream.Read(b, b.Length, read); if (Marshal.ReadInt32(read) != b.Length) throw new InvalidDataException("Truncated stream."); } finally { Marshal.FreeCoTaskMem(read); } streams.Add(p, b); } finally { Release(stream); } }
                    else throw new InvalidDataException("Unsupported compound entry.");
                }
            } finally { Release(e); }
        }
        public static void Save(string path, IEnumerable<NvRecord> records)
        {
            SaveArchive(path, new Archive { Records = records.ToList() }, () => false);
        }

        internal static void SaveArchive(string path, Archive archive, Func<bool> cancelled)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".qcn" && ext != ".xqcn") throw new InvalidDataException("Expected a .qcn or .xqcn file.");
            if (archive.HasDeviceMetadata) throw new InvalidDataException("Device metadata cannot be recreated.");
            var arrays = new[] { new MemoryStream(), new MemoryStream(), new MemoryStream() };
            var seen = new HashSet<int>();
            foreach (var record in archive.Records)
            {
                if (record == null || record.Subscription < -1 || record.Subscription > 1 ||
                    record.Data == null || record.Data.Length != 128 ||
                    !seen.Add((record.Subscription + 1) * 65536 + record.Item))
                    throw new InvalidDataException("Invalid or duplicate NV record.");
                var array = arrays[record.Subscription + 1];
                var header = new byte[] { 136, 0, 1, 0, (byte)record.Item, (byte)(record.Item >> 8), 0, 0 };
                array.Write(header, 0, header.Length);
                array.Write(record.Data, 0, record.Data.Length);
            }
            if (seen.Count == 0) throw new InvalidDataException("No NV records to save.");

            var root = new StorageNode();
            if (archive.Version != null) root.Streams.Add("File_Version", archive.Version);
            var profile = root.Child(archive.Profile).Child("default");
            var numbered = profile.Child("NV_NUMBERED_ITEMS");
            for (int i = 0; i < Names.Length; i++) numbered.Streams.Add(Names[i], arrays[i].ToArray());
            profile.AddPairs("EFS_Backup", archive.Efs);
            profile.AddPairs("Provisioning_Item_Files", archive.Provisioning);
            SaveVerified(path, temp =>
            {
                if (cancelled()) throw new OperationCanceledException();
                if (ext == ".xqcn")
                {
                    var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
                    using (var writer = XmlWriter.Create(temp, settings))
                        root.WriteXml(writer, Path.GetFileName(path), cancelled);
                }
                else
                {
                    IStorage storage = null;
                    try
                    {
                        StgCreateDocfile(temp, 0x1000 | ModeWrite, 0, out storage);
                        root.WriteCompound(storage, cancelled);
                    }
                    finally { Release(storage); }
                }

                var verified = Inspect(temp);
                if (verified.Profile != archive.Profile ||
                    (archive.Version == null ? verified.Version != null : verified.Version == null || !archive.Version.SequenceEqual(verified.Version)) ||
                    verified.Records.Count != archive.Records.Count)
                    throw new IOException("QCN profile or record count mismatch.");
                int index = 0;
                foreach (var record in archive.Records.OrderBy(r => r.Subscription))
                {
                    var actual = verified.Records[index++];
                    if (record.Subscription != actual.Subscription || record.Item != actual.Item || !record.Data.SequenceEqual(actual.Data))
                        throw new IOException("NV backup verification failed.");
                }
                VerifySection(archive.Efs, verified.Efs);
                VerifySection(archive.Provisioning, verified.Provisioning);
            }, cancelled);
        }

        private static void VerifySection(Dictionary<string, byte[]> expected, Dictionary<string, byte[]> actual)
        {
            if (expected.Count != actual.Count) throw new IOException("QCN stream count mismatch.");
            foreach (var entry in expected)
            {
                byte[] data;
                if (!actual.TryGetValue(entry.Key, out data) || !entry.Value.SequenceEqual(data))
                    throw new IOException("QCN file pair verification failed.");
            }
        }

        static void SaveVerified(string path, Action<string> writeAndCheck, Func<bool> cancelled = null)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid().ToString("N") + Path.GetExtension(path));
            using (new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            try
            {
                writeAndCheck(temp);
                using (var file = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.None)) file.Flush(true);
                if (cancelled != null && cancelled()) throw new OperationCanceledException();
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // Both container formats use the same storage tree. Only fixed names and checked IDs become entries.
        sealed class StorageNode
        {
            internal readonly Dictionary<string, byte[]> Streams = new Dictionary<string, byte[]>();
            readonly Dictionary<string, StorageNode> children = new Dictionary<string, StorageNode>();

            internal StorageNode Child(string name)
            {
                StorageNode child;
                if (!children.TryGetValue(name, out child)) children.Add(name, child = new StorageNode());
                return child;
            }

            internal void AddPairs(string section, Dictionary<string, byte[]> entries)
            {
                foreach (var entry in entries)
                {
                    var fields = entry.Key.Split('/');
                    if (fields.Length != 2 || (fields[0] != "EFS_Dir" && fields[0] != "EFS_Data") ||
                        fields[1].Length != 8 || !fields[1].All(Uri.IsHexDigit))
                        throw new InvalidDataException("Invalid QCN file pair key.");
                    Child(section).Child(fields[0]).Streams.Add(fields[1], entry.Value);
                }
            }

            internal void WriteXml(XmlWriter writer, string name, Func<bool> cancelled)
            {
                writer.WriteStartElement("Storage");
                writer.WriteAttributeString("Name", name);
                foreach (var stream in Streams)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    writer.WriteStartElement("Stream");
                    writer.WriteAttributeString("Name", stream.Key);
                    writer.WriteAttributeString("Length", stream.Value.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    writer.WriteStartAttribute("Value");
                    writer.WriteBinHex(stream.Value, 0, stream.Value.Length);
                    writer.WriteEndAttribute();
                    writer.WriteEndElement();
                }
                foreach (var child in children) child.Value.WriteXml(writer, child.Key, cancelled);
                writer.WriteEndElement();
            }

            internal void WriteCompound(IStorage storage, Func<bool> cancelled)
            {
                foreach (var entry in Streams)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    IStream stream = null;
                    try
                    {
                        storage.CreateStream(entry.Key, ModeWrite, 0, 0, out stream);
                        if (entry.Value.Length != 0) stream.Write(entry.Value, entry.Value.Length, IntPtr.Zero);
                        stream.Commit(0);
                    }
                    finally { Release(stream); }
                }
                foreach (var child in children)
                {
                    IStorage sub = null;
                    try
                    {
                        storage.CreateStorage(child.Key, ModeWrite, 0, 0, out sub);
                        child.Value.WriteCompound(sub, cancelled);
                    }
                    finally { Release(sub); }
                }
                storage.Commit(0);
            }
        }
    }
}

