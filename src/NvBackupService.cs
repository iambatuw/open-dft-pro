using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenDFT
{
    public static class NvBackupService
    {
        public static List<NvRecord> Scan(Func<byte[], byte[]> exchange, int subscription, int maxId,
            Func<bool> cancelled, Action<int, int> progress)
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
                catch (NvStatusException ex)
                {
                    // Only explicitly absent entries may be skipped. Permissions and protocol failures abort.
                    if (ex.Status != 5 && ex.Status != 8) throw;
                }
                progress(id + 1, maxId + 1);
            }
            if (records.Count == 0) throw new IOException("No readable NV records in the selected range/subscription.");
            return records;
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
                var request = DiagNvSession.Request(record.Item, record.Subscription, false, null);
                originals.Add(new NvRecord { Item = record.Item, Subscription = record.Subscription, Data = DiagNvSession.Parse(request, exchange(request)) });
            }
            saveRollback(originals);
            int attempted = 0, verified = 0;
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
                    journal("attempt " + record.Subscription + " " + record.Item);
                    attempted++;
                    var write = DiagNvSession.Request(record.Item, record.Subscription, true, record.Data);
                    DiagNvSession.Parse(write, exchange(write));
                    if (!record.Data.SequenceEqual(DiagNvSession.Parse(read, exchange(read)))) throw new IOException("NV read-back mismatch.");
                    verified++;
                    journal("verified " + record.Subscription + " " + record.Item);
                    progress(verified, records.Count);
                }
            }
            catch (Exception ex)
            {
                throw new IOException("Restore stopped. Attempted " + attempted + ", verified " + verified + ". Device may be partially restored. Keep rollback backup and journal. " + ex.Message, ex);
            }
            return verified;
        }
    }
}
