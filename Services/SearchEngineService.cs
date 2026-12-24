using System;
using System.Collections.Generic;
using System.Linq;
using Xtray.Models;

namespace Xtray.Services
{
    /// <summary>
    /// Provides substring, fuzzy/abbreviation matching, bidirectional RU/EN keyboard layout transliteration,
    /// and usage-weighted ranking.
    /// </summary>
    public sealed class SearchEngineService
    {
        private static readonly Dictionary<char, char> RuToEnMap = new Dictionary<char, char>
        {
            ['й'] = 'q', ['ц'] = 'w', ['у'] = 'e', ['к'] = 'r', ['е'] = 't', ['н'] = 'y',
            ['г'] = 'u', ['ш'] = 'i', ['щ'] = 'o', ['з'] = 'p', ['х'] = '[', ['ъ'] = ']',
            ['ф'] = 'a', ['ы'] = 's', ['в'] = 'd', ['а'] = 'f', ['п'] = 'g', ['р'] = 'h',
            ['о'] = 'j', ['л'] = 'k', ['д'] = 'l', ['ж'] = ';', ['э'] = '\'',
            ['я'] = 'z', ['ч'] = 'x', ['с'] = 'c', ['м'] = 'v', ['и'] = 'b', ['т'] = 'n',
            ['ь'] = 'm', ['б'] = ',', ['ю'] = '.', ['ё'] = '`'
        };

        private static readonly Dictionary<char, char> EnToRuMap = BuildReverseMap(RuToEnMap);

        private readonly StatsService _statsService;

        public SearchEngineService(StatsService statsService)
        {
            _statsService = statsService;
        }

        public IReadOnlyList<SearchResultItem> Search(
            string? query,
            IReadOnlyList<AppEntry> entries,
            int? maxResults = null,
            bool includeHiddenInSearch = true,
            bool ignoreHidden = false,
            bool preserveOrder = false)
        {
            if (entries is null || entries.Count == 0 || maxResults is <= 0)
            {
                return Array.Empty<SearchResultItem>();
            }

            string trimmed = (query ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return GetTopUsedEntries(entries, maxResults, ignoreHidden, preserveOrder);
            }

            string normalizedQuery = trimmed.ToLowerInvariant();
            string ruToEn = Transliterate(normalizedQuery, RuToEnMap);
            string enToRu = Transliterate(normalizedQuery, EnToRuMap);

            var queryVariants = new List<(string Text, double WeightMultiplier)>
            {
                (normalizedQuery, 1.0)
            };

            if (!string.Equals(ruToEn, normalizedQuery, StringComparison.Ordinal))
            {
                queryVariants.Add((ruToEn, 0.95));
            }

            if (!string.Equals(enToRu, normalizedQuery, StringComparison.Ordinal))
            {
                queryVariants.Add((enToRu, 0.95));
            }

            DateTime now = DateTime.Now;
            var matches = new List<(SearchResultItem Item, int OriginalIndex)>();

            for (int index = 0; index < entries.Count; index++)
            {
                AppEntry entry = entries[index];
                double bestMatchScore = ScoreEntry(entry, queryVariants);
                if (bestMatchScore <= 0)
                {
                    continue;
                }

                UsageStat? stat = _statsService.GetStat(entry.Id);
                int launchCount = stat?.LaunchCount ?? 0;
                DateTime? lastUsed = stat?.LastUsed;
                bool isHidden = stat?.IsHidden ?? false;

                if (!ignoreHidden && !includeHiddenInSearch && isHidden)
                {
                    continue;
                }

                double totalScore = preserveOrder
                    ? bestMatchScore
                    : bestMatchScore + ComputeUsageBonus(launchCount, lastUsed, now);

                matches.Add((new SearchResultItem(entry, totalScore, launchCount, lastUsed, ignoreHidden ? false : isHidden), index));
            }

            IEnumerable<SearchResultItem> ordered = preserveOrder
                ? matches
                    .OrderByDescending(m => m.Item.Score)
                    .ThenBy(m => m.OriginalIndex)
                    .Select(m => m.Item)
                : matches
                    .OrderByDescending(m => m.Item.Score)
                    .ThenByDescending(m => m.Item.LaunchCount)
                    .ThenBy(m => m.Item.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(m => m.Item);

            if (maxResults.HasValue)
            {
                ordered = ordered.Take(maxResults.Value);
            }

            return ordered.ToList();
        }

        private IReadOnlyList<SearchResultItem> GetTopUsedEntries(
            IReadOnlyList<AppEntry> entries,
            int? maxResults,
            bool ignoreHidden,
            bool preserveOrder)
        {
            IEnumerable<SearchResultItem> query = entries
                .Select(entry => (Entry: entry, Stat: _statsService.GetStat(entry.Id)))
                .Where(x => ignoreHidden || x.Stat?.IsHidden != true)
                .Select(x =>
                {
                    int launchCount = x.Stat?.LaunchCount ?? 0;
                    DateTime? lastUsed = x.Stat?.LastUsed;
                    return new SearchResultItem(x.Entry, launchCount, launchCount, lastUsed, isHidden: false);
                });

            if (!preserveOrder)
            {
                query = query
                    .OrderByDescending(item => item.LaunchCount)
                    .ThenByDescending(item => item.LastUsed ?? DateTime.MinValue)
                    .ThenBy(item => item.Entry.EntryType == AppEntryType.Application ? 0 : 1)
                    .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase);
            }

            if (maxResults.HasValue)
            {
                query = query.Take(maxResults.Value);
            }

            return query.ToList();
        }

        private static double ScoreEntry(AppEntry entry, List<(string Text, double WeightMultiplier)> queryVariants)
        {
            double bestScore = 0;

            foreach ((string queryText, double multiplier) in queryVariants)
            {
                double nameScore = ScoreText(queryText, entry.Name) * multiplier;
                if (nameScore > bestScore)
                {
                    bestScore = nameScore;
                }

                if (entry.SearchAliases.Count > 0)
                {
                    foreach (string alias in entry.SearchAliases)
                    {
                        double aliasScore = ScoreText(queryText, alias) * multiplier * 0.90;
                        if (aliasScore > bestScore)
                        {
                            bestScore = aliasScore;
                        }
                    }
                }
            }

            return bestScore;
        }

        private static double ScoreText(string queryLower, string targetOriginal)
        {
            if (string.IsNullOrWhiteSpace(queryLower) || string.IsNullOrWhiteSpace(targetOriginal))
            {
                return 0;
            }

            string targetLower = targetOriginal.ToLowerInvariant();

            if (string.Equals(targetLower, queryLower, StringComparison.Ordinal))
            {
                return 1000.0;
            }

            if (targetLower.StartsWith(queryLower, StringComparison.Ordinal))
            {
                double ratio = (double)queryLower.Length / targetLower.Length;
                return 800.0 + ratio * 80.0;
            }

            int substringIndex = targetLower.IndexOf(queryLower, StringComparison.Ordinal);
            if (substringIndex > 0)
            {
                double ratio = (double)queryLower.Length / targetLower.Length;
                if (IsSeparator(targetOriginal[substringIndex - 1]))
                {
                    return 650.0 + ratio * 60.0;
                }

                return 500.0 + ratio * 50.0;
            }

            return ScoreFuzzySubsequence(queryLower, targetOriginal, targetLower);
        }

        private static double ScoreFuzzySubsequence(string queryLower, string targetOriginal, string targetLower)
        {
            if (queryLower.Length > targetLower.Length)
            {
                return 0;
            }

            int queryIdx = 0;
            int prevMatchIdx = -1;
            double bonus = 0;
            int totalGapPenalty = 0;

            for (int targetIdx = 0; targetIdx < targetLower.Length && queryIdx < queryLower.Length; targetIdx++)
            {
                if (targetLower[targetIdx] != queryLower[queryIdx])
                {
                    continue;
                }

                if (targetIdx == 0)
                {
                    bonus += 45.0;
                }
                else if (IsWordBoundary(targetOriginal, targetIdx))
                {
                    bonus += 40.0;
                }

                if (prevMatchIdx >= 0)
                {
                    int gap = targetIdx - prevMatchIdx - 1;
                    if (gap == 0)
                    {
                        bonus += 30.0;
                    }
                    else
                    {
                        totalGapPenalty += gap * 2;
                    }
                }

                prevMatchIdx = targetIdx;
                queryIdx++;
            }

            if (queryIdx != queryLower.Length)
            {
                return 0;
            }

            double coverageBonus = ((double)queryLower.Length / targetLower.Length) * 60.0;
            double acronymBonus = MatchesAcronymPrefix(queryLower, targetOriginal) ? 80.0 : 0.0;
            double clampedPenalty = Math.Min(totalGapPenalty, 120);

            return Math.Max(40.0, 220.0 + bonus + coverageBonus + acronymBonus - clampedPenalty);
        }

        private static bool MatchesAcronymPrefix(string queryLower, string targetOriginal)
        {
            if (queryLower.Length < 2)
            {
                return false;
            }

            int qIdx = 0;
            for (int i = 0; i < targetOriginal.Length && qIdx < queryLower.Length; i++)
            {
                if (!char.IsLetterOrDigit(targetOriginal[i]))
                {
                    continue;
                }

                if (i == 0 || IsWordBoundary(targetOriginal, i))
                {
                    if (char.ToLowerInvariant(targetOriginal[i]) != queryLower[qIdx])
                    {
                        return false;
                    }

                    qIdx++;
                }
            }

            return qIdx == queryLower.Length;
        }

        private static bool IsWordBoundary(string text, int index)
        {
            if (index <= 0)
            {
                return true;
            }

            char prev = text[index - 1];
            char curr = text[index];
            return IsSeparator(prev) || (char.IsLower(prev) && char.IsUpper(curr));
        }

        private static bool IsSeparator(char c)
        {
            return c == ' ' || c == '-' || c == '_' || c == '.' || c == '/' || c == '\\' || c == '(' || c == ')';
        }

        private static double ComputeUsageBonus(int launchCount, DateTime? lastUsed, DateTime now)
        {
            if (launchCount <= 0)
            {
                return 0;
            }

            double frequencyBonus = Math.Log2(launchCount + 1) * 45.0;
            double recencyBonus = 0;

            if (lastUsed.HasValue)
            {
                double daysAgo = Math.Max(0, (now - lastUsed.Value).TotalDays);
                if (daysAgo < 7.0)
                {
                    recencyBonus = (1.0 - daysAgo / 7.0) * 15.0;
                }
            }

            return frequencyBonus + recencyBonus;
        }

        private static string Transliterate(string input, Dictionary<char, char> map)
        {
            char[] buffer = input.ToCharArray();
            bool changed = false;

            for (int i = 0; i < buffer.Length; i++)
            {
                if (map.TryGetValue(buffer[i], out char mapped))
                {
                    buffer[i] = mapped;
                    changed = true;
                }
            }

            return changed ? new string(buffer) : input;
        }

        private static Dictionary<char, char> BuildReverseMap(Dictionary<char, char> source)
        {
            var reversed = new Dictionary<char, char>(source.Count);
            foreach (KeyValuePair<char, char> kvp in source)
            {
                reversed[kvp.Value] = kvp.Key;
            }

            return reversed;
        }
    }
}
