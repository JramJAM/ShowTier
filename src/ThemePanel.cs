// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace AnimeOrganizer
{
    // Each dialog owns its previews. Only a card selection changes the application.
    internal sealed class ThemePanel
    {
        private readonly PaletteLibrary library;
        private readonly SystemAppearance appearance;
        private readonly Window dialog;
        private readonly Grid body, choices;
        private readonly ScrollViewer viewport;
        private readonly Button manage;
        private readonly List<Card> cards = new List<Card>();
        private bool compact;

        private sealed class Card
        {
            internal FrameworkElement Root;
            internal RadioButton Option;
            internal Button Switch;
            internal PalettePreview Preview;
        }

        internal ThemePanel(Window owner, PaletteLibrary palettes, SystemAppearance current,
            Func<Window, string> pickFile, Func<Window, string, bool, string> pickExport)
        {
            library = palettes;
            library.Reload();
            appearance = current;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemeGallery.xaml"))
                body = (Grid)XamlReader.Load(stream);
            compact = library.Themes.Length == 0;
            dialog = ReviewWindows.Dialog(owner, "Color themes", body, compact ? 640 : 1056, compact ? 310 : 730);
            dialog.MinWidth = 330;
            dialog.MinHeight = 310;
            dialog.UseLayoutRounding = true;
            dialog.FontSize = 14;
            choices = (Grid)body.FindName("Choices");
            viewport = (ScrollViewer)body.FindName("Viewport");
            viewport.ScrollChanged += (sender, e) => { if (e.ViewportWidthChange != 0) Reflow(); };
            manage = (Button)body.FindName("Manage");
            manage.Click += delegate
            {
                var before = library.Themes;
                new ThemeManager(dialog, library, pickFile, pickExport).Show();
                if (before != library.Themes) Populate();
                if (compact && library.Themes.Length > 0) Enlarge();
                manage.Focus();
            };
            ((Button)body.FindName("Done")).Click += delegate { dialog.Close(); };
            dialog.PreviewKeyDown += Navigate;
            dialog.Loaded += delegate
            {
                Reflow();
                Focus(cards.FirstOrDefault(c => c.Option.IsChecked == true) ?? cards[0]);
            };
            Populate();
        }

        internal void Show()
        {
            library.Changed += Refresh;
            appearance.Changed += Refresh;
            try { dialog.ShowDialog(); }
            finally
            {
                library.Changed -= Refresh;
                appearance.Changed -= Refresh;
            }
        }

        private void Enlarge()
        {
            compact = false;
            var area = SystemParameters.WorkArea;
            double width = Math.Min(area.Width, 1056), height = Math.Min(area.Height, 730);
            dialog.Left = Math.Max(area.Left, Math.Min(area.Right - width, dialog.Left + (dialog.ActualWidth - width) / 2));
            dialog.Top = Math.Max(area.Top, Math.Min(area.Bottom - height, dialog.Top + (dialog.ActualHeight - height) / 2));
            dialog.Width = width;
            dialog.Height = height;
        }

        private void Populate()
        {
            var previews = library.CreatePreviews(appearance.IsDark, cards.Select(c => c.Preview).Where(p => p != null));
            choices.Children.Clear();
            cards.Clear();
            Add(null);
            foreach (var preview in previews) Add(preview);
            Reflow();
            Refresh();
        }

        private void Add(PalettePreview preview)
        {
            var root = (FrameworkElement)((DataTemplate)body.FindResource("PaletteCard")).LoadContent();
            var card = new Card { Root = root, Preview = preview, Option = (RadioButton)root.FindName("Option"),
                Switch = (Button)root.FindName("Switch") };
            card.Option.Click += delegate { Select(card); };
            if (preview != null && preview.Alternate != null)
            {
                card.Switch.Click += delegate
                {
                    preview.Toggle();
                    Render(card);
                    if (preview.ChangesName) Resort();
                    Refresh();
                    card.Root.BringIntoView();
                };
            }
            Render(card);
            cards.Add(card);
            choices.Children.Add(root);
        }

        private void Render(Card card)
        {
            var item = card.Preview == null ? null : card.Preview.Current;
            string name = item == null ? "System Default" : item.Name;
            string description = item == null ? "" : item.Description ?? "";
            string label = item == null ? name : name + ", " + item.Mode;
            AutomationProperties.SetName(card.Option, label);
            AutomationProperties.SetHelpText(card.Option, item == null ? "Follow Windows colors and appearance." : description);
            card.Option.ToolTip = description.Length == 0 ? label : label + Environment.NewLine + description;
            bool paired = card.Preview != null && card.Preview.Alternate != null;
            card.Root.DataContext = new
            {
                Name = name, Description = description, Sample = item == null ? null : Sample(item),
                Mode = item == null ? "" : item.Mode,
                Glyph = item != null && item.Dark ? "\uE708" : "\uE706",
                ToggleHelp = paired ? card.Preview.ToggleHelp : "",
                SwitchVisibility = paired ? Visibility.Visible : Visibility.Collapsed,
                SystemVisibility = item == null ? Visibility.Visible : Visibility.Collapsed,
                BadgeVisibility = item != null && !paired ? Visibility.Visible : Visibility.Collapsed,
                DetailVisibility = description.Length == 0 ? Visibility.Collapsed : Visibility.Visible
            };
        }

        private StackPanel Sample(ColorTheme item)
        {
            var content = new StackPanel { IsHitTestVisible = false };
            var sample = (FrameworkElement)((DataTemplate)body.FindResource("Sample")).LoadContent();
            sample.DataContext = item;
            content.Children.Add(sample);
            var swatches = new UniformGrid { Rows = 1, Height = 15, Margin = new Thickness(-1, 9, -1, 6) };
            foreach (var brush in item.Swatches)
            {
                var chip = new Border { Margin = new Thickness(1, 0, 1, 0), CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1), Background = brush };
                chip.SetResourceReference(Border.BorderBrushProperty, "ControlBorder");
                swatches.Children.Add(chip);
            }
            content.Children.Add(swatches);
            return content;
        }

        private void Select(Card card)
        {
            library.Select(card.Preview == null ? null : card.Preview.Current.Id);
            Focus(card);
        }

        private void Focus(Card card)
        {
            dialog.UpdateLayout();
            card.Option.Focus();
            card.Root.BringIntoView();
        }

        private void Refresh()
        {
            bool renamed = false;
            foreach (var card in cards)
            {
                if (card.Preview != null && card.Preview.FollowMode(appearance.IsDark))
                {
                    renamed |= card.Preview.ChangesName;
                    Render(card);
                }
                card.Option.IsChecked = !library.DarkMode.HasValue && (card.Preview == null
                    ? library.Selected == null : library.Selected != null && card.Preview.Current.Id == library.Selected.Id);
            }
            if (renamed) Resort();
            ((TextBlock)body.FindName("Hint")).Text =
                appearance.Contrast ? "Windows contrast is active. Your choice will apply when it ends."
                : library.Themes.Length == 0 ? "Use Add/remove themes to import a JSON theme or collection."
                : cards.Any(c => c.Preview != null && c.Preview.Alternate != null)
                    ? "Use the sun or moon to preview. Select a card to apply it."
                : library.DarkMode.HasValue ? "Choose System Default to follow Windows."
                : "Choose a theme to apply it immediately.";
            var selection = (TextBlock)body.FindName("Selection");
            selection.Text = library.SelectionLabel + " selected.";
            selection.ToolTip = selection.Text;
            var warning = (TextBlock)body.FindName("Warning");
            warning.Text = library.Warning ?? "";
            warning.ToolTip = warning.Text;
            warning.Visibility = warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Resort()
        {
            cards.Sort((a, b) => PalettePreview.Compare(a.Preview, b.Preview));
            if (choices.Children.Cast<FrameworkElement>().SequenceEqual(cards.Select(c => c.Root))) return;
            var focused = choices.IsKeyboardFocusWithin ? Keyboard.FocusedElement : null;
            choices.Children.Clear();
            foreach (var card in cards) choices.Children.Add(card.Root);
            Reflow();
            if (focused != null) focused.Focus();
        }

        private void Reflow()
        {
            DockPanel.SetDock((StackPanel)body.FindName("Actions"), viewport.ViewportWidth < 470 ? Dock.Bottom : Dock.Right);
            int columns = Math.Max(1, Math.Min(3, (int)(viewport.ViewportWidth / 300)));
            choices.ColumnDefinitions.Clear();
            choices.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) choices.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumnSpan(cards[0].Root, columns);
            choices.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 1; i < cards.Count; i++)
            {
                int col = (i - 1) % columns;
                if (col == 0) choices.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(cards[i].Root, col);
                Grid.SetRow(cards[i].Root, 1 + (i - 1) / columns);
            }
            var focused = cards.FirstOrDefault(c => c.Root.IsKeyboardFocusWithin);
            if (focused != null)
                dialog.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    if (focused.Root.IsKeyboardFocusWithin) focused.Root.BringIntoView();
                }));
        }

        private void Navigate(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); return; }
            int index = cards.FindIndex(c => c.Option == e.OriginalSource);
            if (index < 0) return;
            int columns = choices.ColumnDefinitions.Count;
            int last = cards.Count - 1;
            switch (e.Key)
            {
                case Key.Home: index = 0; break;
                case Key.End: index = last; break;
                case Key.Left: index--; break;
                case Key.Right: index++; break;
                case Key.Up: index = Math.Max(0, index - columns); break;
                case Key.Down:
                    if (index == 0) index = 1;
                    else if (Grid.GetRow(cards[index].Root) < choices.RowDefinitions.Count - 1)
                        index = Math.Min(last, index + columns);
                    break;
                case Key.Enter: break;
                default: return;
            }
            e.Handled = true;
            if (index >= 0 && index <= last) Select(cards[index]);
        }
    }
}
