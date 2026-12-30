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
            Panel("surface", 0, 0, w, 116, 5);
            Panel("navigationBackground", 0, 0, w, 30);
            cr.SelectFontFace("Sans", Cairo.FontSlant.Normal, Cairo.FontWeight.Bold);
            Text("JAM ShowTier", 10, 20, "navigationText", 13);

            double tier = w * .47, decision = w * .70;
            cr.SelectFontFace("Sans", Cairo.FontSlant.Normal, Cairo.FontWeight.Normal);
            Text("Show folder", 10, 49, "secondaryText", 11);
            Text("To", tier, 49, "secondaryText", 11);
            Text("Decision", decision, 49, "secondaryText", 11);

            Panel("selectedBackground", 0, 58, w, 29, 1);
            Panel("selectedBorder", 0, 58, 3, 29, 1);
            cr.SelectFontFace("Sans", Cairo.FontSlant.Normal, Cairo.FontWeight.Bold);
            Text("Alder Creek", 10, 77, "selectedForeground", 11);
            Text("High", tier, 77, "selectedForeground", 11);
            Text("→  Move", decision, 77, "selectedForeground", 11);
            cr.SelectFontFace("Sans", Cairo.FontSlant.Normal, Cairo.FontWeight.Normal);
            Text("Atlas Station", 10, 106, "primaryText", 11);
            Text("Gigas", tier, 106, "primaryText", 11);
            Text("=  Keep", decision, 106, "primaryText", 11);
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
