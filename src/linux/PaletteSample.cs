// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using Gtk;

namespace AnimeOrganizer
{
    // These drawings never read the user's media library or the applied theme.
    internal static class PaletteSample
    {
        internal static DrawingArea Icon()
        {
            var icon = new DrawingArea { WidthRequest = 19, HeightRequest = 19 };
            icon.Drawn += (_, e) => {
                var cr = e.Cr;
                Gdk.CairoHelper.SetSourceRgba(cr, icon.StyleContext.GetColor(icon.StateFlags));
                cr.Translate(icon.AllocatedWidth / 2d, icon.AllocatedHeight / 2d);
                cr.LineWidth = 1.5;
                cr.Arc(0, 0, 8, Math.PI / 2, 2 * Math.PI);
                cr.CurveTo(8, 6, 0, 0, 2, 5);
                cr.CurveTo(3, 7, 2, 8, 0, 8);
                cr.Stroke();
                foreach (var (x, y) in new[] { (-4.5, 0d), (-2.5, -3.5), (1.4, -4), (4.6, -1.6) })
                {
                    cr.Arc(x, y, 1.3, 0, Math.Tau);
                    cr.Fill();
                }
            };
            return icon;
        }

        internal static Widget Artwork(PalettePreview preview)
        {
            var canvas = new DrawingArea { HeightRequest = 140, Hexpand = true, NoShowAll = true };
            canvas.Drawn += (_, e) => Paint(e.Cr, canvas.AllocatedWidth, canvas.AllocatedHeight, preview.Current);
            return canvas;
        }

        private static void Paint(Cairo.Context cr, int width, int height, ColorTheme theme)
        {
            void Source(string hex)
            {
                var color = new Gdk.RGBA();
                color.Parse(hex);
                Gdk.CairoHelper.SetSourceRgba(cr, color);
            }

            void Round(double x, double y, double w, double h, double r)
            {
                cr.NewSubPath();
                cr.Arc(x + w - r, y + r, r, -Math.PI / 2, 0);
                cr.Arc(x + w - r, y + h - r, r, 0, Math.PI / 2);
                cr.Arc(x + r, y + h - r, r, Math.PI / 2, Math.PI);
                cr.Arc(x + r, y + r, r, Math.PI, Math.PI * 1.5);
                cr.ClosePath();
            }

            void Panel(string role, double x, double y, double w, double h, double radius = 4)
            {
                Source(theme.Role(role));
                Round(x, y, w, h, radius);
                cr.Fill();
            }

            void Text(string text, double x, double y, string role, int size = 9)
            {
                Source(theme.Role(role));
                cr.SetFontSize(size);
                cr.MoveTo(x, y);
                cr.ShowText(text);
            }

            double scale = Math.Min(width / 288d, (height - 24) / 116d);
            if (scale <= 0) return;
            cr.Save();
            cr.Scale(scale, scale);
            double w = width / scale;
            Panel("appBackground", 0, 0, w, 116, 6);
            cr.SelectFontFace("Sans", Cairo.FontSlant.Normal, Cairo.FontWeight.Bold);
            Text("Live preview", 9, 17, "primaryText", 12);
            Panel("selectedBackground", w - 65, 5, 58, 16, 8);
            Text("Normal", w - 55, 16, "selectedForeground");
            Panel("surface", 6, 26, w - 12, 84);
            Panel("navigationBackground", 6, 26, 64, 84);
            Text("Gallery", 14, 43, "navigationText", 11);
            Text("Library", 14, 61, "navigationText");
            Panel("selectedBackground", 10, 66, 55, 17);
            Text("Albums", 14, 78, "selectedForeground");
            Text("Favorites", 14, 98, "navigationText");
            Text("Edit album", 75, 43, "primaryText", 11);
            Text("Album name", w - 103, 59, "secondaryText");
            Panel("inputBackground", w - 103, 64, 90, 17);
            Text("Weekend away", w - 98, 76, "inputText");
            Panel("primaryAction", w - 59, 86, 46, 17);
            Text("Save", w - 49, 98, "onPrimaryAction", 10);

            // A mountain lake uses every swatch even if multiple roles coincide.
            cr.Translate(75, 49);
            cr.Scale((w - 185) / 100, 1);
            void Ridge(int swatch, params int[] points)
            {
                Source(theme.Swatches[swatch]);
                cr.MoveTo(0, 54);
                for (int i = 0; i < points.Length; i += 2) cr.LineTo(points[i], points[i + 1]);
                cr.LineTo(100, 54);
                cr.Fill();
            }
            Panel("alternateSurface", 0, 0, 100, 54, 2);
            Source(theme.Role("graphicAccent"));
            cr.Arc(70, 14, 6, 0, Math.Tau);
            cr.Fill();
            Ridge(3, 0, 26, 12, 18, 43, 28, 56, 14, 70, 26, 94, 9, 100, 15);
            Ridge(4, 0, 33, 34, 9, 59, 31, 81, 21, 100, 29);
            Source(theme.Swatches[0]);
            cr.MoveTo(19, 20);
            cr.LineTo(34, 9);
            cr.LineTo(47, 20);
            cr.LineTo(36, 15);
            cr.LineTo(33, 19);
            cr.LineTo(32, 15);
            cr.Fill();
            Ridge(2, 0, 35, 100, 35);
            Ridge(1, 0, 28, 45, 36, 11, 38, 47, 53, 91, 36, 59, 35, 100, 24);
            cr.Restore();

            double step = (width + 3) / 5d;
            for (int i = 0; i < 5; i++)
            {
                Source(theme.Swatches[i]);
                Round(i * step + .5, height - 14.5, step - 4, 14, 3);
                cr.FillPreserve();
                cr.SetSourceRGBA(.52, .55, .6, .65);
                cr.LineWidth = 1;
                cr.Stroke();
            }
        }
    }
}
