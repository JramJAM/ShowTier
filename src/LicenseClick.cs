// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.IO;

namespace AnimeOrganizer
{
    internal sealed class LicenseClick
    {
        internal const int Size = 8;
        private double startX, startY;
        internal bool Active { get; private set; }

        internal static string Text
        {
            get
            {
                using (var stream = typeof(LicenseClick).Assembly.GetManifestResourceStream("ShowTier.LICENSE"))
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
        }

        // Both toolkits supply logical coordinates relative to the current target.
        private static bool Inside(double x, double y)
        {
            return x >= 0 && y >= 0 && x < Size && y < Size;
        }

        internal bool Begin(double x, double y, bool eligible)
        {
            startX = x;
            startY = y;
            Active = !Active && eligible && Inside(x, y);
            return Active;
        }

        internal void Move(double x, double y, bool eligible)
        {
            if (!eligible || !Inside(x, y) || Math.Abs(x - startX) >= 4 || Math.Abs(y - startY) >= 4)
                Cancel();
        }

        internal bool End(double x, double y, bool eligible)
        {
            Move(x, y, eligible);
            bool accepted = Active;
            Cancel();
            return accepted;
        }

        internal void Cancel()
        {
            Active = false;
        }
    }
}
