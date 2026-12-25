using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;
using UnityEngine;
using Random = System.Random;

namespace Hexabout.Leagues.Infrastructure
{
    /// <summary>
    /// JSON file queue (D18). Every save writes a temp file and renames it over the old one, so a
    /// crash mid-write leaves either the previous list or the new one, never a half file. Entries
    /// keep their owner; the store never decides who may send.
    /// </summary>
    public sealed class JsonFileReportQueueStore : IReportQueueStore
    {
        public const int DefaultMaxEntries = 500;

        private const int SaveAttempts = 3;
        private const int SaveRetryDelayMilliseconds = 50;

        private readonly string filePath;
        private readonly int maxEntries;
        private readonly Action<string> log;

        public JsonFileReportQueueStore(string filePath, Action<string> log = null, int maxEntries = DefaultMaxEntries)
        {
            this.filePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
            this.maxEntries = Math.Max(1, maxEntries);
            this.log = log ?? (message => { });
        }

        public IReadOnlyList<MatchReportEntry> Load()
        {
            if (!File.Exists(filePath))
            {
                return new List<MatchReportEntry>();
            }

            QueueFile file;
            try
            {
                file = JsonUtility.FromJson<QueueFile>(File.ReadAllText(filePath));
            }
            catch (Exception e)
            {
                // Unreadable: keep the bytes for inspection rather than pretending nothing was queued.
                MoveAside(e);
                return new List<MatchReportEntry>();
            }

            var entries = new List<MatchReportEntry>();
            if (file == null || file.entries == null)
            {
                return entries;
            }

            foreach (QueueEntry data in file.entries)
            {
                MatchReportEntry entry = data != null ? data.ToEntry() : null;
                if (entry == null || !entry.IsValid())
                {
                    log("Match report queue: skipped an unreadable entry in " + filePath);
                    continue;
                }

                entries.Add(entry);
            }

            return entries;
        }

        public void Save(IReadOnlyList<MatchReportEntry> entries)
        {
            var list = entries as List<MatchReportEntry> ?? new List<MatchReportEntry>(entries);

            // Size cap: the oldest reports go first, and each drop is logged.
            while (list.Count > maxEntries)
            {
                MatchReportEntry dropped = list[0];
                for (int i = 1; i < list.Count; i++)
                {
                    if (string.CompareOrdinal(list[i].FinishedAtUtc, dropped.FinishedAtUtc) < 0)
                    {
                        dropped = list[i];
                    }
                }

                list.Remove(dropped);
                log("Match report queue is full (" + maxEntries + "): dropped the oldest report " + dropped.ReportId + " of player " + dropped.OwnerPlayerId + ".");
            }

            var file = new QueueFile();
            foreach (MatchReportEntry entry in list)
            {
                file.entries.Add(QueueEntry.From(entry));
            }

            string directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string payload = JsonUtility.ToJson(file);

            // A concurrent reader (cloud sync, antivirus) can hold the file for a moment: retry
            // briefly before giving up, so a transient lock does not lose the queue change.
            IOException lastError = null;
            for (int attempt = 1; attempt <= SaveAttempts; attempt++)
            {
                string temp = filePath + ".tmp" + attempt;
                try
                {
                    File.WriteAllText(temp, payload);

                    // Rename over the previous file: the replace is atomic on the same volume.
                    if (File.Exists(filePath))
                    {
                        File.Replace(temp, filePath, null);
                    }
                    else
                    {
                        File.Move(temp, filePath);
                    }

                    return;
                }
                catch (IOException e)
                {
                    lastError = e;
                    TryDelete(temp);
                    if (attempt < SaveAttempts)
                    {
                        Thread.Sleep(SaveRetryDelayMilliseconds);
                    }
                }
            }

            log("Could not save the match report queue at " + filePath + " after " + SaveAttempts + " attempts: " + lastError.Message + ". The entries stay in memory and the save is retried on the next change.");
            throw new IOException("Could not save the match report queue at " + filePath + ".", lastError);
        }

        private void MoveAside(Exception reason)
        {
            string aside = filePath + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            try
            {
                File.Move(filePath, aside);
                log("Match report queue file was unreadable and moved to " + aside + ": " + reason.Message);
            }
            catch (IOException)
            {
                // Nothing more can be done safely; the file stays and will be reported again next load.
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // A leftover temp file is harmless; the next save overwrites it.
            }
        }

        [Serializable]
        internal sealed class QueueFile
        {
            public List<QueueEntry> entries = new List<QueueEntry>();
        }

        [Serializable]
        internal sealed class QueueEntry
        {
            public string reportId;
            public string ownerPlayerId;
            public string matchId;
            public string opponentId;
            public string outcome;
            public string finishedAtUtc;
            public int attempts;
            public double retryWaitTime;

            public static QueueEntry From(MatchReportEntry entry)
            {
                return new QueueEntry
                {
                    reportId = entry.ReportId,
                    ownerPlayerId = entry.OwnerPlayerId,
                    matchId = entry.MatchId,
                    opponentId = entry.OpponentId,
                    outcome = entry.Outcome,
                    finishedAtUtc = entry.FinishedAtUtc,
                    attempts = entry.Attempts,
                    retryWaitTime = entry.RetryWaitTime,
                };
            }

            public MatchReportEntry ToEntry()
            {
                return new MatchReportEntry
                {
                    ReportId = reportId,
                    OwnerPlayerId = ownerPlayerId,
                    MatchId = matchId,
                    OpponentId = opponentId,
                    Outcome = outcome,
                    FinishedAtUtc = finishedAtUtc,
                    Attempts = attempts,
                    RetryWaitTime = retryWaitTime,
                };
            }
        }
    }

    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;

        /// <summary>UTC in the exact form the API expects, e.g. 2026-12-21T18:04:11Z.</summary>
        public static string FormatUtc(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }
    }

    public sealed class SystemRandomSource : IRandomSource
    {
        private readonly Random random = new Random();

        public double NextDouble()
        {
            return random.NextDouble();
        }
    }
}
