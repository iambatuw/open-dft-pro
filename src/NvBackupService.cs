using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenDFT
{
    public static class NvBackupService
    {
        public static List<NvRecord> Scan(Func<byte[], byte[]> exchange, int subscription, int maxId,
            Func<bool> cancelled, Action<int, int> progress, Action<int> rejectedParameter = null,
            Action<int> rejectedCommand = null)
        {
            if (maxId < 0 || maxId > 65535) throw new ArgumentException("NV limit must be between 0 and 65535.");
            var records = new List<NvRecord>();
            for (int id = 0; id <= maxId; id++)
            {
                if (cancelled()) throw new OperationCanceledException("NV scan cancelled; no complete backup was produced.");
                var request = DiagNvSession.Request((ushort)id, subscription, false, null);
                try
                {
                    records.Add(new NvRecord { Item = (ushort)id, Subscription = subscription, Data = DiagNvSession.Parse(request, exchange(request)) });
                }
                catch (DiagParameterException)
                {
                    if (rejectedCommand == null) throw;
                    rejectedCommand(id);
                }
                catch (NvStatusException ex)
                {
                    // Only callers that can label and document a partial backup may continue on BAD_PARAMETER.
                    if (ex.Status == 6 && rejectedParameter != null) rejectedParameter(id);
                    else if (ex.Status != 5 && ex.Status != 8) throw;
                }
                catch (IOException ex)
                {
                    throw new IOException("While reading NV " + id + ": " + ex.Message, ex);
                }
                if (cancelled()) throw new OperationCanceledException("NV scan cancelled; no complete backup was produced.");
                progress(id + 1, maxId + 1);
            }
            if (cancelled()) throw new OperationCanceledException("NV scan cancelled; no complete backup was produced.");
            if (records.Count == 0) throw new IOException("No readable NV records in the selected range/subscription.");
            return records;
        }

        private static byte[] ReadTarget(Func<byte[], byte[]> exchange, NvRecord record)
        {
            var request = DiagNvSession.Request(record.Item, record.Subscription, false, null);
            try { return DiagNvSession.Parse(request, exchange(request)); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is TimeoutException)) throw;
                throw new IOException("Cannot read NV " + record.Item + " on " +
                    (record.Subscription == -1 ? "Legacy" : "index " + (record.Subscription + 1)) +
                    ". " + ex.Message, ex);
            }
        }

        public static int Compare(Func<byte[], byte[]> exchange, List<NvRecord> records, Func<bool> cancelled,
            Action<int, int> progress, Action<string> identityReport = null)
        {
            int differences = 0;
            for (int i = 0; i < records.Count; i++)
            {
                if (cancelled()) throw new OperationCanceledException();
                var record = records[i];
                var actual = ReadTarget(exchange, record);
                if (record.Item == 550)
                {
                    // Restore preserves bytes after the identity. Compare only what could change.
                    bool same = record.Data.Take(9).SequenceEqual(actual.Take(9));
                    if (!same) differences++;
                    if (identityReport != null)
                    {
                        string state = !OutputParsers.IsValidImei(DiagImeiRepair.DecodeImei(record.Data)) ? "Backup is invalid or empty" :
                            same ? "Matches the selected array" : DiagImeiRepair.IsEmptyIdentity(actual) ? "Device record is empty" :
                            "Different or unrecognized device record. Restore blocked";
                        identityReport(state);
                    }
                }
                else if (!record.Data.SequenceEqual(actual)) differences++;
                progress(i + 1, records.Count);
            }
            if (cancelled()) throw new OperationCanceledException();
            return differences;
        }

        public static int Restore(Func<byte[], byte[]> exchange, IEnumerable<NvRecord> source, bool skipImei,
            Action<List<NvRecord>> saveRollback, Func<bool> cancelled, Action<string> journal, Action<int, int> progress)
        {
            var records = source.Where(r => !skipImei || r.Item != 550)
                .Select(r => new NvRecord { Item = r.Item, Subscription = r.Subscription, Data = (byte[])r.Data.Clone() }).ToList();
            if (records.Count == 0) throw new IOException("No records remain after the Skip IMEI filter.");
            if (records.Any(r => r.Data.Length != 128 || r.Subscription < -1 || r.Subscription > 1) ||
                records.GroupBy(r => r.Subscription + ":" + r.Item).Any(g => g.Count() != 1)) throw new IOException("Invalid or duplicate NV records.");
            var originals = new List<NvRecord>();
            foreach (var record in records)
            {
                if (cancelled()) throw new OperationCanceledException("Restore cancelled before writing.");
                var data = ReadTarget(exchange, record);
                if (record.Item == 550) DiagImeiRepair.PrepareOriginalRestore(data, record.Data);
                originals.Add(new NvRecord { Item = record.Item, Subscription = record.Subscription, Data = data });
            }
            if (cancelled()) throw new OperationCanceledException("Restore cancelled before writing.");
            saveRollback(originals);
            if (cancelled()) throw new OperationCanceledException("Restore cancelled before writing.");
            int attempted = 0, verified = 0, unchanged = 0;
            try
            {
                for (int i = 0; i < records.Count; i++)
                {
                    if (cancelled()) throw new OperationCanceledException("Stop requested.");
                    var record = records[i];
                    var read = DiagNvSession.Request(record.Item, record.Subscription, false, null);
                    if (!originals[i].Data.SequenceEqual(DiagNvSession.Parse(read, exchange(read))))
                        throw new IOException("Target NV record changed after the rollback backup.");
                    if (cancelled()) throw new OperationCanceledException("Stop requested.");
                    if (originals[i].Data.SequenceEqual(record.Data))
                    {
                        unchanged++;
                        journal("unchanged " + record.Subscription + " " + record.Item);
                        progress(verified + unchanged, records.Count);
                        continue;
                    }
                    journal("attempt " + record.Subscription + " " + record.Item);
                    if (cancelled()) throw new OperationCanceledException("Stop requested.");
                    attempted++;
                    var write = DiagNvSession.Request(record.Item, record.Subscription, true, record.Data);
                    DiagNvSession.Parse(write, exchange(write));
                    if (!record.Data.SequenceEqual(DiagNvSession.Parse(read, exchange(read)))) throw new IOException("NV read-back mismatch.");
                    verified++;
                    journal("verified " + record.Subscription + " " + record.Item);
                    progress(verified + unchanged, records.Count);
                }
            }
            catch (Exception ex)
            {
                if (ex is OperationCanceledException && attempted == 0)
                    throw new OperationCanceledException("Restore cancelled before writing. Unchanged: " + unchanged + ".", ex);
                throw new IOException("Restore stopped. Attempted " + attempted + ", verified " + verified + ", unchanged " + unchanged + "." +
                    (attempted > 0 ? " Device state may have changed. Keep the rollback backup. " : " No writes were attempted. ") + ex.Message, ex);
            }
            return verified;
        }
    }
}
