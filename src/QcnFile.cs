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
                while (e.Next(1, stats, IntPtr.Zero) == 0)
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
        public sealed class Archive
        {
            public List<NvRecord> Records { get; internal set; }
            internal readonly Dictionary<string, byte[]> Efs = new Dictionary<string, byte[]>();
            public int EfsPairs { get { return Efs.Count / 2; } }
            public int ProvisioningPairs { get; internal set; }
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
            readonly HashSet<string> provisioning = new HashSet<string>();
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
                if (path == "File_Version" && data.Length <= 64) return;
                string[] parts = path.Split('/');
                if (parts.Length < 3 || !IsId(parts[0]) || parts[1] != "default")
                    throw new InvalidDataException("Unsupported QCN profile.");
                if (profile != null && parts[0] != profile) throw new InvalidDataException("Multiple QCN profiles.");
                profile = parts[0];
                if (parts.Length == 3 && (parts[2] == "Mobile_Property_Info" || parts[2] == "Feature_Mask")) return;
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
                    if (parts[2] == "Provisioning_Item_Files" && provisioning.Add(key)) return;
                }
                throw new InvalidDataException("Unsupported or duplicate QCN stream.");
            }

            public void ValidatePairs()
            {
                foreach (var keys in new[] { new HashSet<string>(Archive.Efs.Keys), provisioning })
                    foreach (string key in keys)
                    {
                        string id = key.Substring(key.IndexOf('/') + 1);
                        if (!keys.Contains("EFS_Dir/" + id) || !keys.Contains("EFS_Data/" + id))
                            throw new InvalidDataException("Unpaired QCN file streams.");
                    }
                Archive.ProvisioningPairs = provisioning.Count / 2;
            }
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
                            var hex = new StringBuilder(); foreach (char c in value) if (!Char.IsWhiteSpace(c)) hex.Append(c);
                            if (hex.Length != length * 2) throw new InvalidDataException("Invalid stream length.");
                            byte[] data = new byte[length]; try { for (int i=0;i<length;i++) data[i] = Convert.ToByte(hex.ToString(i*2, 2),16); } catch (Exception e) { throw new InvalidDataException("Invalid hex stream.", e); }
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
                while (e.Next(1, stats, IntPtr.Zero) == 0) { streams.CountEntry(); var st = stats[0]; string p = path.Length == 0 ? st.pwcsName : path + "/" + st.pwcsName;
                    if (st.type == 1) { IStorage child = null; try { storage.OpenStorage(st.pwcsName, null, ModeRead, IntPtr.Zero, 0, out child); Walk(child, p, depth + 1, streams); } finally { Release(child); } }
                    else if (st.type == 2) { if (st.cbSize < 0 || st.cbSize > MaxBytes) throw new InvalidDataException("Stream too large."); IStream stream = null; try { storage.OpenStream(st.pwcsName, IntPtr.Zero, ModeRead, 0, out stream); byte[] b = new byte[(int)st.cbSize]; IntPtr read = Marshal.AllocCoTaskMem(4); try { stream.Read(b, b.Length, read); if (Marshal.ReadInt32(read) != b.Length) throw new InvalidDataException("Truncated stream."); } finally { Marshal.FreeCoTaskMem(read); } streams.Add(p, b); } finally { Release(stream); } }
                    else throw new InvalidDataException("Unsupported compound entry.");
                }
            } finally { Release(e); }
        }
        public static void Save(string path, IEnumerable<NvRecord> records)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant(); if (ext != ".qcn" && ext != ".xqcn") throw new InvalidDataException("Expected a .qcn or .xqcn file.");
            var arrays = new MemoryStream[] { new MemoryStream(), new MemoryStream(), new MemoryStream() }; var seen = new HashSet<string>(); int count = 0;
            foreach (var r in records) { if (r == null || r.Subscription < -1 || r.Subscription > 1 || r.Data == null || r.Data.Length != 128 || !seen.Add(r.Subscription + ":" + r.Item) || ++count > MaxBytes / 136) throw new InvalidDataException("Invalid or duplicate NV record.");
                byte[] b = new byte[136]; b[0]=136; b[2]=1; b[4]=(byte)r.Item; b[5]=(byte)(r.Item >> 8); Buffer.BlockCopy(r.Data,0,b,8,128); arrays[r.Subscription+1].Write(b,0,b.Length); }
            if (count == 0) throw new InvalidDataException("No NV records to save.");
            SaveVerified(path, temp =>
            {
                if (ext == ".xqcn") WriteXml(temp, arrays, Path.GetFileName(path)); else WriteCompound(temp, arrays);
                var verified = Load(temp);
                if (verified.Count != count) throw new IOException("NV backup count mismatch.");
                int index = 0;
                for (int s = 0; s < arrays.Length; s++)
                {
                    byte[] bytes = arrays[s].ToArray();
                    for (int p = 0; p < bytes.Length; p += 136)
                    {
                        var r = verified[index++];
                        if (r.Subscription != s - 1 || r.Item != BitConverter.ToUInt16(bytes, p + 4))
                            throw new IOException("NV backup key mismatch.");
                        for (int j = 0; j < 128; j++)
                            if (r.Data[j] != bytes[p + 8 + j]) throw new IOException("NV backup payload mismatch.");
                    }
                }
            });
        }

        static void SaveVerified(string path, Action<string> writeAndCheck)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid().ToString("N") + Path.GetExtension(path));
            using (new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            try
            {
                writeAndCheck(temp);
                using (var file = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.None)) file.Flush(true);
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        static void WriteXml(string path, MemoryStream[] arrays, string documentName)
        {
            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
            using (var w = XmlWriter.Create(path, settings)) { w.WriteStartDocument(); w.WriteStartElement("Storage"); w.WriteAttributeString("Name", documentName);
                foreach (string n in new string[] { "00000000", "default", "NV_NUMBERED_ITEMS" }) { w.WriteStartElement("Storage"); w.WriteAttributeString("Name", n); }
                for (int i=0;i<3;i++) { byte[] b=arrays[i].ToArray(); var hex=new StringBuilder(b.Length*2); foreach (byte x in b) hex.Append(x.ToString("X2")); w.WriteStartElement("Stream"); w.WriteAttributeString("Name",Names[i]); w.WriteAttributeString("Length",b.Length.ToString()); w.WriteAttributeString("Value",hex.ToString()); w.WriteEndElement(); }
                for (int i=0;i<4;i++) w.WriteEndElement(); w.WriteEndDocument(); }
        }
        static void WriteCompound(string path, MemoryStream[] arrays)
        {
            IStorage root=null, a=null, b=null, c=null; try { StgCreateDocfile(path, 0x1000 | ModeWrite, 0, out root); root.CreateStorage("00000000", ModeWrite, 0, 0, out a); a.CreateStorage("default", ModeWrite, 0, 0, out b); b.CreateStorage("NV_NUMBERED_ITEMS", ModeWrite, 0, 0, out c);
                for (int i=0;i<3;i++) { IStream s=null; try { c.CreateStream(Names[i], ModeWrite, 0, 0, out s); byte[] bytes=arrays[i].ToArray(); s.Write(bytes, bytes.Length, IntPtr.Zero); s.Commit(0); } finally { Release(s); } } c.Commit(0); b.Commit(0); a.Commit(0); root.Commit(0);
            } finally { Release(c); Release(b); Release(a); Release(root); }
        }
    }
}

