// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AnimeOrganizer
{
    internal static class Preview
    {
        public const int ConflictFilter = 5;

        internal static bool NeedsReview(Row row)
        {
            return row.Status == "Review" || row.Status == "Failed";
        }

        // Walk in display order, including any sort applied by the desktop client.
        internal static Row NextReview(IList<Row> visible, Row selected, int direction)
        {
            int origin = visible.IndexOf(selected);
            if (origin < 0 && direction < 0) origin = 0;
            for (int i = 1; i <= visible.Count; i++)
            {
                var candidate = visible[(origin + visible.Count + direction * i) % visible.Count];
                if (NeedsReview(candidate)) return candidate;
            }
            return null;
        }

        internal static decimal? Measure(EpisodeResult episode, SortingMode mode)
        {
            if (!episode.Counts) return null;
            if (mode == SortingMode.FileSize) return episode.Entry.Length / TierCriteria.BytesPerGb;
            if (episode.Duration.GetValueOrDefault() <= 0) return null;
            return episode.Entry.Length * 8000m / episode.Duration.Value / TierCriteria.BitsPerMegabit;
        }

        internal static string Confirmation(MoveBatch batch, IEnumerable<Row> visible)
        {
            int hidden = batch.Count - visible.Count(row => row.CanSelect && row.SelectedForMove);
            string question = string.Format(CultureInfo.CurrentCulture, "Move {0:N0} checked show {1}?",
                batch.Count, batch.Count == 1 ? "folder" : "folders");
            string warning = hidden <= 0 ? "" : Environment.NewLine + string.Format(CultureInfo.CurrentCulture,
                "{0:N0} checked {1} hidden by the current filter and will also move.",
                hidden, hidden == 1 ? "folder is" : "folders are");
            return question + warning + Environment.NewLine + Environment.NewLine + batch.Breakdown;
        }

        internal static string[] FormatCriteria(TierCriteria criteria, SortingMode selectedMode)
        {
            var values = new[] { criteria.GigasOver, criteria.HighMin, criteria.HighMax, criteria.LowUnder };
            var scale = selectedMode == SortingMode.Bitrate ? TierCriteria.BitsPerMegabit : TierCriteria.BytesPerGb;
            return values.Select(value => (value / scale).ToString("0.#########", CultureInfo.CurrentCulture)).ToArray();
        }

        internal static string ReadCriteria(SortingMode selectedMode, string[] fields, out TierCriteria criteria)
        {
            criteria = null;
            var values = new long[fields.Length];
            var labels = new[] { "Gigas cutoff", "High minimum", "High maximum", "Low limit" };
            const NumberStyles numberStyle = NumberStyles.Number & ~NumberStyles.AllowThousands;
            bool bitrate = selectedMode == SortingMode.Bitrate;
            string unit = bitrate ? "Mbps" : "GB";
            decimal scale = bitrate ? TierCriteria.BitsPerMegabit : TierCriteria.BytesPerGb;
            decimal largest = long.MaxValue / scale;
            for (int i = 0; i < fields.Length; i++)
            {
                decimal quantity;
                string text = fields[i];
                if (!decimal.TryParse(text, numberStyle, CultureInfo.CurrentCulture, out quantity) &&
                    !decimal.TryParse(text, numberStyle, CultureInfo.InvariantCulture, out quantity))
                    return "Enter a number in " + unit + " for " + labels[i] + ".";
                if (quantity < 0 || quantity > largest)
                    return labels[i] + " must be between 0 and " + largest.ToString(CultureInfo.CurrentCulture) + " " + unit + ".";
                decimal value = quantity * scale;
                if (value != decimal.Truncate(value))
                    return labels[i] + (bitrate ? " can use up to six decimal places." : " can use up to nine decimal places.");
                values[i] = (long)value;
            }
            criteria = new TierCriteria(values[0], values[1], values[2], values[3]);
            return criteria.ValidationError();
        }

        private static int StatusFilter(Row row)
        {
            if (NeedsReview(row)) return 2;
            switch (row.Status)
            {
                case "Move": return 1;
                case "Keep": return 3;
                case "Moved": return 4;
                default: return 0;
            }
        }

        private static bool Matches(Row row, string query)
        {
            return query.Length == 0 || row.Show.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static int[] FilterCounts(IEnumerable<Row> rows, string query)
        {
            var counts = new int[ConflictFilter + 1];
            foreach (var row in rows)
            {
                if (!Matches(row, query)) continue;
                counts[0]++;
                int status = StatusFilter(row);
                if (status != 0) counts[status]++;
                if (row.HasDuplicateMergeConflict) counts[ConflictFilter]++;
            }
            return counts;
        }

        internal static List<Row> Filter(IEnumerable<Row> current, string query, int filter)
        {
            return current.Where(row => Matches(row, query) && (filter == ConflictFilter
                ? row.HasDuplicateMergeConflict : filter <= 0 || filter > ConflictFilter || StatusFilter(row) == filter)).ToList();
        }
    }
}
