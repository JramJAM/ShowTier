// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Linq;
using Gtk;
using static AnimeOrganizer.Widgets;

namespace AnimeOrganizer
{
    internal sealed partial class ShowTierWindow
    {
        private readonly DrawingArea chart = new DrawingArea { HeightRequest = 150, HasTooltip = true };
        private readonly Label chartCaption = Text("");
        private readonly Label[] metrics = { Text(""), Text(""), Text("") };
        private EpisodeResult[] plotted = Array.Empty<EpisodeResult>();
        private double[] ticks = Array.Empty<double>();
        private double chartLeft;

        private void ConfigureChart()
        {
            chartCaption.StyleContext.AddClass("caption");
            breakdown.PackStart(chartCaption, false, false, 0);
            breakdown.PackStart(chart, false, false, 0);
            var legend = Line();
            legend.Homogeneous = true;
            for (int i = 0; i < 3; i++)
            {
                metrics[i].Xalign = i * .5f;
                metrics[i].StyleContext.AddClass("tier" + i);
                legend.PackStart(metrics[i], true, true, 0);
            }
            breakdown.PackStart(legend, false, false, 0);
            chart.Drawn += (_, e) => DrawChart(e.Cr);
            chart.QueryTooltip += (_, e) => {
                double width = chart.AllocatedWidth - chartLeft;
                if (width <= 0 || e.X < chartLeft) return;
                int index = (int)((e.X - chartLeft) * plotted.Length / width);
                if (index >= plotted.Length) return;
                var episode = plotted[index];
                e.Tooltip.Text = episode.File + "\n" + (selectedMode == SortingMode.Bitrate ? episode.Bitrate : episode.Size)
                    + " · " + episode.Outcome;
                e.RetVal = true;
            };
        }

        private void UpdateChart(Row row)
        {
            plotted = row.EpisodeResults.Where(e => e.Counts).ToArray();
            breakdown.Visible = plotted.Length > 0;
            if (!breakdown.Visible || ReadLimits(selectedMode, out var criteria) != null) return;
            bool bitrate = selectedMode == SortingMode.Bitrate;
            chartCaption.Text = bitrate ? "Episode bitrate  ·  Mbps" : "Episode size  ·  GB";
            double unit = (double)(bitrate ? TierCriteria.BitsPerMegabit : TierCriteria.BytesPerGb);
            ticks = new[] { 0L, criteria.LowUnder, criteria.HighMin, criteria.HighMax, criteria.GigasOver }
                .Distinct().Select(v => v / unit).ToArray();
            int[] counts = { row.Gigas, row.High, row.Low };
            for (int i = 0; i < 3; i++) metrics[i].Text = $"●  {Organizer.Tiers[i]}  {counts[i]:N0}";
            chart.Accessible.Name = chartCaption.Text + ". " + string.Join(", ", metrics.Select(m => m.Text)) +
                ". Use Explain decision for filenames and measurements.";
            chart.QueueDraw();
        }

        private void DrawChart(Cairo.Context cr)
        {
            if (plotted.Length == 0 || ticks.Length == 0) return;
            var foreground = chart.StyleContext.GetColor(StateFlags.Normal);
            var inks = Enumerable.Range(0, 4).Select(appearance.Ink).ToArray();
            var values = plotted.Select(e => (double?)Preview.Measure(e, selectedMode)).ToArray();
            double maximum = Math.Max(ticks.Max() * 1.3, values.Max().GetValueOrDefault() * 1.1);
            if (maximum <= 0) maximum = 1;
            using var text = chart.CreatePangoLayout("");
            string Format(double value) => value.ToString("G4");
            text.SetText(Format(ticks.Max()));
            text.GetPixelSize(out int axisWidth, out int height);
            double right = chart.AllocatedWidth, baseline = chart.AllocatedHeight - height - 20;
            chartLeft = Math.Min(right / 3, Math.Max(25, axisWidth + 9));
            double step = (right - chartLeft) / plotted.Length;
            if (step <= 0 || baseline < height) return;

            void LabelAt(string label, double x, double y, double align)
            {
                text.SetText(label);
                text.GetPixelSize(out int width, out _);
                cr.MoveTo(Math.Round(x - width * align), Math.Round(y));
                Gdk.CairoHelper.SetSourceRgba(cr, foreground);
                Pango.CairoHelper.ShowLayout(cr, text);
            }
            double last = baseline + height;
            foreach (var value in ticks)
            {
                double y = Math.Round(baseline - value / maximum * (baseline - height)) + .5;
                if (last - y >= height - .5)
                {
                    LabelAt(Format(value), chartLeft - 6, y - height / 2, 1);
                    last = y;
                }
                cr.LineWidth = 1;
                cr.SetSourceRGBA(foreground.Red, foreground.Green, foreground.Blue, .27);
                cr.SetDash(value == 0 ? Array.Empty<double>() : new[] { 3d, 3d }, 0);
                cr.MoveTo(chartLeft, y);
                cr.LineTo(right, y);
                cr.Stroke();
            }
            var totals = new int[4];
            double barWidth = Math.Min(26, Math.Max(.5, step * .67));
            int interval = Math.Max(1, (int)Math.Ceiling((plotted.Length >= 100 ? 32 : 20) / step));
            for (int i = 0; i < plotted.Length; i++)
            {
                int tier = Array.IndexOf(Organizer.Tiers, plotted[i].Outcome);
                if (tier < 0) tier = 3;
                totals[tier]++;
                double center = chartLeft + (i + .5) * step;
                if (values[i].HasValue)
                {
                    double h = Math.Max(1, values[i].Value / maximum * (baseline - height));
                    Gdk.CairoHelper.SetSourceRgba(cr, inks[tier]);
                    cr.Rectangle(center - barWidth / 2, baseline - h, barWidth, h);
                    cr.Fill();
                }
                else if (step > 10) LabelAt("?", center, baseline - height, .5);
                if (i % interval == 0) LabelAt((i + 1).ToString("00"), center, baseline + 3, .5);
            }
            double x = 0;
            for (int i = 0; i < totals.Length; i++)
            {
                double span = right * totals[i] / plotted.Length;
                if (span == 0) continue;
                Gdk.CairoHelper.SetSourceRgba(cr, inks[i]);
                cr.Rectangle(x, chart.AllocatedHeight - 5, Math.Max(1, span - 1), 5);
                cr.Fill();
                x += span;
            }
        }
    }
}
