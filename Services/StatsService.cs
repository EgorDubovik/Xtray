using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Xtray.Models;

namespace Xtray.Services
{
    /// <summary>
    /// Tracks and persists application launch counts and last-used timestamps in usage_stats.json.
    /// </summary>
    public sealed class StatsService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly object _syncLock = new object();
        private readonly string _statsPath;
        private readonly Dictionary<string, UsageStat> _stats = new Dictionary<string, UsageStat>(StringComparer.OrdinalIgnoreCase);

        public StatsService()
            : this(Path.Combine(AppContext.BaseDirectory, "usage_stats.json"))
        {
        }

        public StatsService(string statsPath)
        {
            _statsPath = statsPath;
            Load();
        }

        public UsageStat? GetStat(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            lock (_syncLock)
            {
                return _stats.TryGetValue(id, out UsageStat? stat)
                    ? new UsageStat
                    {
                        Id = stat.Id,
                        LaunchCount = stat.LaunchCount,
                        LastUsed = stat.LastUsed,
                        IsHidden = stat.IsHidden
                    }
                    : null;
            }
        }

        public void SetHidden(string id, bool isHidden)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            lock (_syncLock)
            {
                if (_stats.TryGetValue(id, out UsageStat? existing))
                {
                    existing.IsHidden = isHidden;
                }
                else
                {
                    _stats[id] = new UsageStat
                    {
                        Id = id,
                        LaunchCount = 0,
                        LastUsed = DateTime.MinValue,
                        IsHidden = isHidden
                    };
                }

                SaveInternal();
            }
        }

        public void RecordLaunch(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            lock (_syncLock)
            {
                if (_stats.TryGetValue(id, out UsageStat? existing))
                {
                    existing.LaunchCount += 1;
                    existing.LastUsed = DateTime.Now;
                }
                else
                {
                    _stats[id] = new UsageStat
                    {
                        Id = id,
                        LaunchCount = 1,
                        LastUsed = DateTime.Now
                    };
                }

                SaveInternal();
            }
        }

        private void Load()
        {
            lock (_syncLock)
            {
                _stats.Clear();
                if (!File.Exists(_statsPath))
                {
                    return;
                }

                try
                {
                    string json = File.ReadAllText(_statsPath);
                    List<UsageStat>? items = JsonSerializer.Deserialize<List<UsageStat>>(json, JsonOptions);
                    if (items is null)
                    {
                        return;
                    }

                    foreach (UsageStat item in items)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Id))
                        {
                            _stats[item.Id] = item;
                        }
                    }
                }
                catch
                {
                    // Ignore corrupted stats file and start cleanly.
                }
            }
        }

        private void SaveInternal()
        {
            try
            {
                string? directory = Path.GetDirectoryName(_statsPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                List<UsageStat> ordered = _stats.Values
                    .OrderByDescending(s => s.LaunchCount)
                    .ThenByDescending(s => s.LastUsed)
                    .ToList();

                string tempPath = _statsPath + ".tmp";
                string json = JsonSerializer.Serialize(ordered, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _statsPath, overwrite: true);
            }
            catch
            {
                // Ignore disk write failures so launches are never blocked.
            }
        }
    }
}
