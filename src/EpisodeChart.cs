// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AnimeOrganizer
{
    // Render a bounded number of bars even when a show has thousands of episodes.
    // The full per-file measurements are always available under Explain decision.
    internal sealed class EpisodeChart
    {
        private readonly Canvas canvas;
        private readonly TextBlock reading;
        private EpisodeResult[] episodes;
        private SortingMode mode;
        private TierCriteria criteria;
        private string unit;

        public EpisodeChart(Canvas canvas, TextBlock reading)
        {
            this.canvas = canvas;
            this.reading = reading;
            canvas.SizeChanged += delegate { Draw(); };
            canvas.MouseLeave += delegate { reading.Text = unit; };
        }

        public void Clear()
        {
            episodes = null;
            canvas.Children.Clear();
        }

        public void Show(Row row, SortingMode sorting, TierCriteria limits)
        {
            mode = sorting;
            criteria = limits;
            episodes = row.EpisodeResults.Where(e => e.Counts).ToArray();
            unit = mode == SortingMode.Bitrate ? "Mbps" : "GB";
            reading.Text = unit;
            AutomationProperties.SetName(canvas, string.Format("{0} episodes. Gigas {1}, High {2}, Low {3}. See Explain decision for each value.",
                row.Episodes, row.Gigas, row.High, row.Low));
            Draw();
        }

        private void Add(FrameworkElement item, double x, double y)
        {
            Canvas.SetLeft(item, x);
            Canvas.SetTop(item, y);
            canvas.Children.Add(item);
        }

        private void Label(string text, double x, double y, double width, TextAlignment alignment)
        {
            var label = new TextBlock { Text = text, FontSize = 11, Width = width, TextAlignment = alignment,
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Add(label, x, y);
        }

        private void Draw()
        {
            canvas.Children.Clear();
            double width = canvas.ActualWidth, bottom = canvas.ActualHeight - 20;
            if (episodes == null || episodes.Length == 0 || width < 90 || bottom <= 0) return;
            decimal scale = mode == SortingMode.Bitrate ? TierCriteria.BitsPerMegabit : TierCriteria.BytesPerGb;
            decimal[] ticks = { 0, criteria.HighMin / scale, criteria.GigasOver / scale };
            decimal maximum = Math.Max(ticks.Max(), episodes.Max(e => Preview.Measure(e, mode) ?? 0));
            if (maximum == 0) maximum = 1;
            double left = Math.Min(78, Math.Max(24, ticks.Max(t => t.ToString("0.###").Length) * 7 + 4));
            double lastY = bottom + 20;
            foreach (decimal tick in ticks)
            {
                double y = bottom - (double)(tick / maximum) * (bottom - 10);
                if (lastY - y < 14) continue;
                var rule = new Line { X1 = left, X2 = width, Y1 = y, Y2 = y, StrokeThickness = 1 };
                rule.SetResourceReference(Shape.StrokeProperty, tick == 0 ? "SurfaceBorder" : "RuleBrush");
                if (tick > 0) rule.StrokeDashArray = new DoubleCollection { 3, 3 };
                Add(rule, 0, 0);
                Label(tick.ToString("0.###"), 0, y - 8, left - 4, TextAlignment.Right);
                lastY = y;
            }
            int count = Math.Min(episodes.Length, (int)(width - left) / 5);
            double step = (width - left) / count;
            double barWidth = Math.Min(26, step * .65);
            double labelWidth = Math.Max(21, episodes.Length.ToString().Length * 7 + 5);
            int stride = Math.Max(1, (int)Math.Ceiling(labelWidth / step));
            for (int i = 0; i < count; i++)
            {
                int start = (int)((long)i * episodes.Length / count);
                int end = (int)((long)(i + 1) * episodes.Length / count);
                EpisodeResult peak = episodes[start];
                for (int j = start + 1; j < end; j++)
                    if ((Preview.Measure(episodes[j], mode) ?? -1) > (Preview.Measure(peak, mode) ?? -1)) peak = episodes[j];
                var value = Preview.Measure(peak, mode);
                string number = (start + 1).ToString("00");
                string range = end == start + 1 ? number : number + "–" + end + " peak";
                string desc = range + "  ·  " + (value.HasValue ? value.Value.ToString("0.###") + " " + unit : "Unavailable");
                double h = Math.Max(2, (double)((value ?? 0) / maximum) * (bottom - 10));
                var bar = new Rectangle { Width = barWidth, Height = h, RadiusX = 1.5, RadiusY = 1.5,
                    ToolTip = peak.File + Environment.NewLine + desc + "  ·  " + peak.Outcome };
                bar.SetResourceReference(Shape.FillProperty, Organizer.Tiers.Contains(peak.Outcome) ? peak.Outcome + "Brush" : "Muted");
                bar.MouseEnter += delegate { reading.Text = desc; };
                double x = left + (i + .5) * step;
                Add(bar, x - barWidth / 2, bottom - h);
                if (i % stride == 0 && x + labelWidth / 2 <= width + 1)
                    Label(number, x - labelWidth / 2, bottom + 2, labelWidth, TextAlignment.Center);
            }
        }
    }
}
