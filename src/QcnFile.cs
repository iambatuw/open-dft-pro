using System;
using System.Collections.Generic;
using System.IO;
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
        public static List<NvRecord> Load(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".qcn" && ext != ".xqcn") throw new InvalidDataException("Expected a .qcn or .xqcn file.");
            if (new FileInfo(path).Length > MaxBytes * 3L) throw new InvalidDataException("Backup is too large.");
            var streams = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (ext == ".xqcn") ReadXml(path, streams); else ReadCompound(path, streams);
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
            return result;
        }
        static void AddStream(Dictionary<string, byte[]> streams, string path, byte[] data)
        {
            string[] parts = path.Split('/'); string name = parts[parts.Length - 1];
            bool metadata = false; foreach (string part in parts) if (part.Equals("Mobile_Property_Info", StringComparison.OrdinalIgnoreCase) || part.Equals("Feature_Mask", StringComparison.OrdinalIgnoreCase)) metadata = true;
            if (metadata) return;
            bool known = parts.Length == 4 && parts[0] == "00000000" && parts[1] == "default" && parts[2] == "NV_NUMBERED_ITEMS" && Array.IndexOf(Names, name) >= 0;
            if (!known) { if (data.Length != 0) throw new InvalidDataException("Unsupported nonempty backup stream: " + path); return; }
            if (streams.ContainsKey(name)) throw new InvalidDataException("Duplicate NV stream."); streams.Add(name, data);
        }
        static void ReadXml(string path, Dictionary<string, byte[]> streams)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes * 3L };
            using (var reader = XmlReader.Create(path, settings)) {
                var stack = new List<string>(); var siblings = new Stack<HashSet<string>>(); bool root = false;
                while (reader.Read()) {
                    if (reader.NodeType == XmlNodeType.Element) {
                        if (reader.Name == "Storage") {
                            string name = reader.GetAttribute("Name"); if (String.IsNullOrEmpty(name) || stack.Count > 12) throw new InvalidDataException("Invalid storage.");
                            if (!root) { root = true; if (stack.Count != 0) throw new InvalidDataException("Invalid XML root."); }
                            else if (stack.Count == 0) throw new InvalidDataException("Multiple roots.");
                            if (siblings.Count > 0 && !siblings.Peek().Add("S:" + name)) throw new InvalidDataException("Duplicate storage.");
                            stack.Add(name); siblings.Push(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                            if (reader.IsEmptyElement) { stack.RemoveAt(stack.Count-1); siblings.Pop(); }
                        } else if (reader.Name == "Stream" && stack.Count > 0) {
                            string name = reader.GetAttribute("Name"), value = reader.GetAttribute("Value"), len = reader.GetAttribute("Length"); int length;
                            if (String.IsNullOrEmpty(name) || value == null || !Int32.TryParse(len, out length) || length < 0 || length > MaxBytes || !siblings.Peek().Add("T:" + name)) throw new InvalidDataException("Invalid stream.");
                            var hex = new StringBuilder(); foreach (char c in value) if (!Char.IsWhiteSpace(c)) hex.Append(c);
                            if (hex.Length != length * 2) throw new InvalidDataException("Invalid stream length.");
                            byte[] data = new byte[length]; try { for (int i=0;i<length;i++) data[i] = Convert.ToByte(hex.ToString(i*2, 2),16); } catch (Exception e) { throw new InvalidDataException("Invalid hex stream.", e); }
                            AddStream(streams, String.Join("/", stack.GetRange(1, stack.Count-1).ToArray()) + "/" + name, data);
                            if (!reader.IsEmptyElement) throw new InvalidDataException("Invalid stream element.");
                        } else throw new InvalidDataException("Unsupported XML element.");
                    } else if (reader.NodeType == XmlNodeType.EndElement && reader.Name == "Storage") { stack.RemoveAt(stack.Count-1); siblings.Pop(); }
                    else if ((reader.NodeType == XmlNodeType.Text || reader.NodeType == XmlNodeType.CDATA) && !String.IsNullOrWhiteSpace(reader.Value)) throw new InvalidDataException("Unexpected XML content.");
                }
                if (!root || stack.Count != 0) throw new InvalidDataException("Invalid XML document.");
            }
        }
        static void ReadCompound(string path, Dictionary<string, byte[]> streams) { IStorage root = null; try { StgOpenStorage(path, null, ModeRead, IntPtr.Zero, 0, out root); Walk(root, "", 0, streams); } finally { Release(root); } }
        static void Walk(IStorage storage, string path, int depth, Dictionary<string, byte[]> streams)
        {
            if (depth > 12) throw new InvalidDataException("Backup nesting too deep."); IEnumSTATSTG e = null;
            try { storage.EnumElements(0, IntPtr.Zero, 0, out e); var stats = new System.Runtime.InteropServices.ComTypes.STATSTG[1]; int count = 0;
                while (e.Next(1, stats, IntPtr.Zero) == 0) { if (++count > 10000) throw new InvalidDataException("Too many backup entries."); var st = stats[0]; string p = path.Length == 0 ? st.pwcsName : path + "/" + st.pwcsName;
                    if (st.type == 1) { IStorage child = null; try { storage.OpenStorage(st.pwcsName, null, ModeRead, IntPtr.Zero, 0, out child); Walk(child, p, depth + 1, streams); } finally { Release(child); } }
                    else if (st.type == 2) { if (st.cbSize < 0 || st.cbSize > MaxBytes) throw new InvalidDataException("Stream too large."); IStream stream = null; try { storage.OpenStream(st.pwcsName, IntPtr.Zero, ModeRead, 0, out stream); byte[] b = new byte[(int)st.cbSize]; IntPtr read = Marshal.AllocCoTaskMem(4); try { stream.Read(b, b.Length, read); if (Marshal.ReadInt32(read) != b.Length) throw new InvalidDataException("Truncated stream."); } finally { Marshal.FreeCoTaskMem(read); } AddStream(streams, p, b); } finally { Release(stream); } }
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
            // Reserve atomically; both XML and compound writers only touch the file we created.
            using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            try { if (ext == ".xqcn") WriteXml(path, arrays); else WriteCompound(path, arrays); } catch { try { File.Delete(path); } catch { } throw; }
        }
        static void WriteXml(string path, MemoryStream[] arrays)
        {
            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
            using (var w = XmlWriter.Create(path, settings)) { w.WriteStartDocument(); w.WriteStartElement("Storage"); w.WriteAttributeString("Name", Path.GetFileName(path));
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

