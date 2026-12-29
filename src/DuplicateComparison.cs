// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AnimeOrganizer
{
    internal sealed class CoverageLine
    {
        public string Episode { get; set; }
        public string Result { get; set; }
        public string Left { get; set; }
        public string Right { get; set; }
        internal EpisodeResult LeftEpisode;
        internal EpisodeResult RightEpisode;
    }

    internal sealed class ComparisonChoice
    {
        public string Label { get; set; }
        internal Row Show;
        internal bool IsSuggested;
    }

    internal sealed class DuplicateComparison
    {
        private static readonly Regex ReleasePrefix = new Regex(@"^(?:\[[^\]]+\]\s*)+(?=\S)", RegexOptions.Compiled);
        private static readonly Regex ReleaseTag = new Regex(
            @"[\[(][^\])]*(?:\b(?:\d{3,4}p|x26[45]|hevc|av1|blu[ -]?ray|web[ .-]?dl|remux|bd|1080i|4k|uhd)\b)[^\])]*[\])]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex SeasonEpisode = new Regex(
            @"(?<![\p{L}\p{N}])(?:s(?<season>\d{1,3})[ ._-]*e|(?<season>\d{1,3})x)(?<episode>\d{1,4})(?!\d)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex EpisodeNumber = new Regex(
            @"(?:^|\s[-–—]\s*|(?<![\p{L}\p{N}])e(?:p(?:isode)?)?[ ._-]*)(?<episode>\d{1,3})(?:v\d+)?(?![\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex SeasonFolder = new Regex(
            @"^(?:season[ ._-]*|s)(?<season>\d{1,3})(?:$|[ ._-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public readonly List<CoverageLine> Lines;
        public readonly string LeftSummary;
        public readonly string RightSummary;
        public readonly string CoverageSummary;

        public static List<ComparisonChoice> Choices(Row selected, IEnumerable<Row> rows)
        {
            string name = NormalizeName(selected.Show);
            return rows.Where(row => row != selected).Select(row =>
            {
                bool exact = Organizer.PathComparer.Equals(row.Show, selected.Show);
                bool likely = name.Length > 0 && name == NormalizeName(row.Show);
                return new { Row = row, Rank = exact ? 0 : likely ? 1 : 2 };
            }).OrderBy(item => item.Rank).ThenBy(item => item.Row.Show, StringComparer.CurrentCultureIgnoreCase)
                .Select(item => new ComparisonChoice
                {
                    Show = item.Row, IsSuggested = item.Rank < 2,
                    Label = item.Row.Show + " · " + item.Row.Library +
                        (item.Rank == 0 ? " · same name" : item.Rank == 1 ? " · possible match" : "")
                }).ToList();
        }

        public DuplicateComparison(Row left, Row right, MediaCache cache, CancellationToken token)
        {
            var leftEpisodes = Coverage(left);
            var rightEpisodes = Coverage(right);
            var keys = leftEpisodes.Keys.Union(rightEpisodes.Keys).OrderBy(key => key, StringComparer.Ordinal).ToArray();
            Lines = new List<CoverageLine>();
            foreach (var key in keys)
            {
                List<EpisodeResult> leftFiles;
                List<EpisodeResult> rightFiles;
                leftEpisodes.TryGetValue(key, out leftFiles);
                rightEpisodes.TryGetValue(key, out rightFiles);
                Lines.Add(new CoverageLine
                {
                    Episode = key.StartsWith("~", StringComparison.Ordinal) ? "Name match only" : key,
                    Left = leftFiles == null ? "—" : string.Join(Environment.NewLine, leftFiles.Select(file => file.File)),
                    Right = rightFiles == null ? "—" : string.Join(Environment.NewLine, rightFiles.Select(file => file.File)),
                    LeftEpisode = leftFiles != null && leftFiles.Count == 1 ? leftFiles[0] : null,
                    RightEpisode = rightFiles != null && rightFiles.Count == 1 ? rightFiles[0] : null
                });
            }
            string[] leftSeasons = Seasons(leftEpisodes.Keys);
            string[] rightSeasons = Seasons(rightEpisodes.Keys);
            CoverageSummary = string.Format(CultureInfo.CurrentCulture,
                "{0:N0} matching entries · {1:N0} only on left · {2:N0} only on right" + Environment.NewLine +
                "Seasons only on left: {3} · only on right: {4}",
                leftEpisodes.Keys.Intersect(rightEpisodes.Keys).Count(), leftEpisodes.Keys.Except(rightEpisodes.Keys).Count(),
                rightEpisodes.Keys.Except(leftEpisodes.Keys).Count(), SeasonList(leftSeasons.Except(rightSeasons)),
                SeasonList(rightSeasons.Except(leftSeasons)));
            LeftSummary = Summarize(left, leftSeasons, cache, token);
            RightSummary = Summarize(right, rightSeasons, cache, token);
        }

        private static Dictionary<string, List<EpisodeResult>> Coverage(Row row)
        {
            var coverage = new Dictionary<string, List<EpisodeResult>>(StringComparer.Ordinal);
            foreach (var episode in row.EpisodeResults.Where(item => item.Counts))
            {
                string key = EpisodeKey(episode.File);
                List<EpisodeResult> files;
                if (!coverage.TryGetValue(key, out files))
                {
                    files = new List<EpisodeResult>();
                    coverage.Add(key, files);
                }
                files.Add(episode);
            }
            return coverage;
        }

        internal static string EpisodeKey(string path)
        {
            string name = CleanName(Path.GetFileNameWithoutExtension(path));
            var explicitNumber = SeasonEpisode.Match(name);
            // A multi-episode release cannot be paired with a single episode on its first number.
            if (explicitNumber.Success && Regex.IsMatch(name.Substring(explicitNumber.Index + explicitNumber.Length),
                @"^\s*(?:[-–+]\s*(?:s\d+e|e)?\d+|e\d+)", RegexOptions.IgnoreCase))
                return "~" + NormalizeName(name);
            if (explicitNumber.Success)
                return FormatEpisode(explicitNumber.Groups["season"].Value, explicitNumber.Groups["episode"].Value);
            var number = EpisodeNumber.Match(name);
            if (!number.Success) return "~" + NormalizeName(name);
            foreach (var part in path.Split(Path.DirectorySeparatorChar).Reverse().Skip(1))
            {
                var season = SeasonFolder.Match(part);
                if (season.Success)
                    return FormatEpisode(season.Groups["season"].Value, number.Groups["episode"].Value);
            }
            return FormatEpisode("1", number.Groups["episode"].Value);
        }

        private static string FormatEpisode(string season, string episode)
        {
            return "S" + int.Parse(season, CultureInfo.InvariantCulture).ToString("00", CultureInfo.InvariantCulture) +
                "E" + int.Parse(episode, CultureInfo.InvariantCulture).ToString("00", CultureInfo.InvariantCulture);
        }

        private static string[] Seasons(IEnumerable<string> episodes)
        {
            return episodes.Where(key => !key.StartsWith("~", StringComparison.Ordinal))
                .Select(key => key.Substring(0, key.IndexOf('E'))).Distinct().OrderBy(key => key).ToArray();
        }

        private static string SeasonList(IEnumerable<string> seasons)
        {
            var names = seasons.ToArray();
            return names.Length == 0 ? "—" : string.Join(", ", names);
        }

        private static string CleanName(string name)
        {
            return ReleaseTag.Replace(ReleasePrefix.Replace(name, ""), "").Trim();
        }

        private static string NormalizeName(string name)
        {
            return Regex.Replace(CleanName(name).Normalize().ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
        }

        private static string Summarize(Row row, string[] seasons, MediaCache cache, CancellationToken token)
        {
            decimal bytes = 0;
            decimal duration = 0;
            int measured = 0;
            foreach (var item in row.EpisodeResults.Where(episode => episode.Counts))
            {
                token.ThrowIfCancellationRequested();
                var length = item.Duration;
                if (!length.HasValue && cache != null)
                    length = cache.ReadDuration(Path.Combine(row.FolderPath, item.File), item.Entry, token);
                if (!length.HasValue) continue;
                duration += length.Value;
                bytes += item.Entry.Length;
                measured++;
            }
            string bitrate = measured > 0 ? (bytes * 8000m / duration / TierCriteria.BitsPerMegabit).ToString("0.##") + " Mbps" : "Unavailable";
            return string.Format(CultureInfo.CurrentCulture,
                "{0:N0} main episodes · {1:0.###} GB total folder size" + Environment.NewLine +
                "Recognized seasons: {2}" + Environment.NewLine + "Average bitrate: {3} ({4:N0}/{0:N0} episodes measured)",
                row.Episodes, row.TotalBytes / TierCriteria.BytesPerGb, SeasonList(seasons), bitrate, measured);
        }
    }
}
