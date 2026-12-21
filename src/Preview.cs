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

        internal static List<Row> Filter(IEnumerable<Row> current, string query, int filter)
        {
            return current.Where(row =>
            {
                if (query.Length > 0 && row.Show.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) return false;
                switch (filter)
                {
                    case 1: return row.Status == "Move";
                    case 2: return row.Status == "Review" || row.Status == "Failed";
                    case 3: return row.Status == "Keep";
                    case 4: return row.Status == "Moved";
                    case ConflictFilter: return row.HasDuplicateMergeConflict;
                    default: return true;
                }
            }).ToList();
        }
    }
}
