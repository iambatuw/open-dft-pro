using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenDFT
{
    // Keep the reference's structure and identity checks only. Payloads always come from a new read.
    internal sealed class ReferenceQcn
    {
        sealed class Entry
        {
            internal string Id;
            internal byte[] Directory;
            internal bool Provisioning;
        }

        readonly string profile;
        readonly byte[] version;
        readonly List<Entry> files = new List<Entry>();
        readonly List<NvRecord> keys = new List<NvRecord>();
        readonly List<NvRecord> identities = new List<NvRecord>();
        internal int RecordCount { get { return keys.Count; } }
        internal int ProvisioningCount { get { return files.Count(f => f.Provisioning); } }
        internal int EfsCount { get { return files.Count - ProvisioningCount; } }

        internal ReferenceQcn(QcnFile.Archive reference)
        {
            if (reference.HasDeviceMetadata)
                throw new InvalidDataException("This reference contains device metadata that cannot be refreshed.");
            profile = reference.Profile;
            version = reference.Version == null ? null : (byte[])reference.Version.Clone();
            foreach (var record in reference.Records)
            {
                var key = new NvRecord { Item = record.Item, Subscription = record.Subscription };
                if (record.Item == 550)
                {
                    if (!OutputParsers.IsValidImei(DiagImeiRepair.DecodeImei(record.Data)))
                        throw new InvalidDataException("Invalid identity in the reference QCN.");
                    key.Data = record.Data.Take(9).ToArray();
                    identities.Add(key);
                }
                keys.Add(key);
            }
            if (identities.Count == 0) throw new InvalidDataException("A same-device reference with a valid IMEI record is required.");

            var paths = new HashSet<string>(StringComparer.Ordinal);
            AddFiles(reference.Efs, false, paths);
            AddFiles(reference.Provisioning, true, paths);
        }

        void AddFiles(Dictionary<string, byte[]> section, bool provisioning, HashSet<string> paths)
        {
            foreach (var pair in section.Where(p => p.Key.StartsWith("EFS_Dir/", StringComparison.Ordinal))
                .OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string id = pair.Key.Substring("EFS_Dir/".Length);
                var directory = (byte[])pair.Value.Clone();
                if (!section.ContainsKey("EFS_Data/" + id) || !paths.Add(DiagQcnFiles.ParseDirectory(directory, provisioning)))
                    throw new InvalidDataException("Missing or duplicate radio file in the reference QCN.");
                files.Add(new Entry { Id = id, Directory = directory, Provisioning = provisioning });
            }
        }

        static NvRecord ReadRecord(Func<byte[], byte[]> exchange, NvRecord key)
        {
            var request = DiagNvSession.Request(key.Item, key.Subscription, false, null);
            try
            {
                var data = DiagNvSession.Parse(request, exchange(request));
                if (key.Item == 550 && !key.Data.SequenceEqual(data.Take(9)))
                    throw new IOException("The reference identity does not match the selected modem.");
                return new NvRecord { Subscription = key.Subscription, Item = key.Item, Data = data };
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is TimeoutException)) throw;
                string array = key.Subscription < 0 ? "Default" : "NV " + (key.Subscription + 1);
                throw new IOException(array + ", item " + key.Item + ". " + ex.Message, ex);
            }
        }

        internal QcnFile.Archive Read(Func<byte[], byte[]> exchange, Func<bool> cancelled, Action<int, int> progress)
        {
            var result = new QcnFile.Archive { Profile = profile, Version = version, Records = new List<NvRecord>() };
            int total = keys.Count + files.Count + identities.Count;
            int count = 0;
            var verified = new Dictionary<int, NvRecord>();
            foreach (var key in identities)
            {
                if (cancelled()) throw new OperationCanceledException();
                verified.Add(key.Subscription, ReadRecord(exchange, key));
                progress(++count, total);
            }
            foreach (var key in keys)
            {
                if (cancelled()) throw new OperationCanceledException();
                if (key.Item == 550) result.Records.Add(verified[key.Subscription]);
                else
                {
                    result.Records.Add(ReadRecord(exchange, key));
                    progress(++count, total);
                }
            }
            if (files.Count != 0)
            {
                var reader = new DiagQcnFiles(exchange, cancelled);
                foreach (var entry in files)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    var section = entry.Provisioning ? result.Provisioning : result.Efs;
                    byte[] data;
                    try { data = reader.ReadEntry(entry.Directory, entry.Provisioning); }
                    catch (Exception ex)
                    {
                        if (!(ex is IOException || ex is TimeoutException)) throw;
                        throw new IOException((entry.Provisioning ? "Provisioning" : "EFS") +
                            " pair " + entry.Id + ". " + ex.Message, ex);
                    }
                    section.Add("EFS_Dir/" + entry.Id, entry.Directory);
                    section.Add("EFS_Data/" + entry.Id, data);
                    progress(++count, total);
                }
            }
            foreach (var key in identities)
            {
                if (cancelled()) throw new OperationCanceledException();
                ReadRecord(exchange, key);
                progress(++count, total);
            }
            if (cancelled()) throw new OperationCanceledException();
            return result;
        }
    }
}
