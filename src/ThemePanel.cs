// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AnimeOrganizer
{
    // Keep System Default and the grid in one selection and tab order.
    public sealed class ThemePanel : Panel
    {
        private const int MinimumCellWidth = 302;
        private int columns = 1;

        protected override Size MeasureOverride(Size available)
        {
            double width = Double.IsInfinity(available.Width) ? 960 : available.Width;
            columns = Math.Max(1, Math.Min(3, (int)(width / MinimumCellWidth)));
            return new Size(width, LayoutRows(width, true));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            LayoutRows(finalSize.Width, false);
            return finalSize;
        }

        private double LayoutRows(double width, bool measure)
        {
            double top = 0;
            for (int first = 0; first < InternalChildren.Count; )
            {
                int count = first == 0 ? 1 : columns;
                double cell = width / count;
                int end = Math.Min(first + count, InternalChildren.Count);
                double height = 0;
                for (int i = first; i < end; i++)
                {
                    var child = InternalChildren[i];
                    if (measure) child.Measure(new Size(cell, Double.PositiveInfinity));
                    height = Math.Max(height, child.DesiredSize.Height);
                }
                if (!measure)
                    for (int i = first; i < end; i++)
                        InternalChildren[i].Arrange(new Rect((i - first) * cell, top, cell, height));
                top += height;
                first = end;
            }
            return top;
        }

        internal static void Configure(ListBox list)
        {
            list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(ThemePanel)));
            list.PreviewKeyDown += Navigate;
            list.SizeChanged += delegate
            {
                if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            };
        }

        private static void Navigate(object sender, KeyEventArgs args)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            var list = (ListBox)sender;
            var first = list.ItemContainerGenerator.ContainerFromIndex(0);
            if (first == null) return;
            var panel = VisualTreeHelper.GetParent(first) as ThemePanel;
            if (panel == null) return;
            int index = list.SelectedIndex;
            int last = list.Items.Count - 1;
            switch (args.Key)
            {
                case Key.Home: index = 0; break;
                case Key.End: index = last; break;
                case Key.Left: index--; break;
                case Key.Right: index++; break;
                case Key.Up: index -= panel.columns; break;
                case Key.Down:
                    if (index <= 0) index++;
                    else if ((index - 1) / panel.columns < (last - 1) / panel.columns) index += panel.columns;
                    break;
                default: return;
            }
            args.Handled = true;
            list.SelectedIndex = Math.Max(0, Math.Min(index, last));
            list.ScrollIntoView(list.SelectedItem);
            var card = list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
            if (card != null) card.Focus();
        }
    }
}
