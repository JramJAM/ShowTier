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
            foreach (var role in new[] { "appBackground", "controlBorder", "navigationBackground", "navigationText",
                "selectedBackground", "selectedForeground", "successBackground", "successForeground", "primaryText",
                "surface", "decorativeBorder", "secondaryText", "inputBackground", "inputBorder", "inputText",
                "secondaryAction", "onSecondaryAction", "primaryAction", "onPrimaryAction" })
                sample.Resources[role] = item.Role(role);
            ((Border)sample.FindName("Landscape")).Child = new AlbumCover(item);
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

    // Theme Builder's illustrative landscape uses palette colors exclusively.
    internal sealed class AlbumCover : FrameworkElement
    {
        private readonly DrawingGroup sky = new DrawingGroup(), landscape = new DrawingGroup();
        private readonly Brush background, accent;

        internal AlbumCover(ColorTheme item)
        {
            AutomationProperties.SetName(this, "Mountain lake at sunset, drawn with the theme colors");
            var s1 = item.Swatches[0];
            var s2 = item.Swatches[1];
            var s4 = (SolidColorBrush)item.Swatches[3];
            var s5 = (SolidColorBrush)item.Swatches[4];
            accent = item.Role("graphicAccent");
            background = item.Role("alternateSurface");
            var snow = item.Role("primaryText");
            var dusk = new LinearGradientBrush(((SolidColorBrush)background).Color, ((SolidColorBrush)accent).Color, 90);
            dusk.GradientStops.Insert(1, new GradientStop(s4.Color, .63));
            var lake = new LinearGradientBrush(s4.Color, s5.Color, 90);
            long seed = 1945;
            Func<double> Sample = () => (seed = seed * 16807 % 2147483647) / 2147483647.0;
            using (var dc = sky.Open())
            {
                dc.DrawRectangle(dusk, null, new Rect(0, 0, 600, 211));
                for (int i = 0; i < 43; i++)
                {
                    var center = new Point(Sample() * 600, Sample() * 108);
                    double radius = Sample() * .95 + .4;
                    dc.PushOpacity(Sample() * .45 + .4);
                    dc.DrawEllipse(s1, null, center, radius, radius);
                    dc.Pop();
                }
                dc.PushOpacity(.8);
                dc.DrawGeometry(null, new Pen(s1, 1.8), Geometry.Parse("M305 46h9m-4.5-4.5v9M523 27h6m-3-3v6M129 55h7m-3.5-3.5v7"));
                dc.Pop();
            }

            using (var scene = landscape.Open())
            {
                Action<Brush, double, string> Fill = (brush, opacity, path) =>
                {
                    if (opacity < 1) scene.PushOpacity(opacity);
                    scene.DrawGeometry(brush, null, Geometry.Parse("F1 " + path));
                    if (opacity < 1) scene.Pop();
                };

                Fill(s1, .37, "M308 107l37-3 21-4 21 2 76 5zM38 83l57-7 28 3 49 4zM449 74l44-5 23 2 29 3z");
                Fill(s4, 1, "M0 156l61-40 67 42 60-40 43 26 88-55 37 37 18-10 34 25 79-51 22 11 48-35 43 17v124H0Z");
                Fill(s5, .54, "M0 164l80-28 68 35 63-53 23 21 78-39-20 34 23-7 30 34 62-16 61-34 19-21 14 31 42-20 57-48v154H0Z");
                Fill(s5, 1, "M0 178l45-45 28 8 42-39 22 17 76-63 25 25 21 6 33 33 15-7 80 57 26-9 45 30v17H0Z");
                Fill(snow, 1, "M82 132l33-30 22 17 76-63 25 25 21 6 33 33-39-24-4 10-15-9-13-16-7 19-9-6-15 22 1-11-32 22-2-11-23 15-16-18-7 12-5-4z");
                Fill(s4, .56, "M213 56l-28 44-28 16-23 15 29-33zm2 8 23 17 21 6 33 33-39-24-4 10-15-9z");
                Fill(s2, .58, "M0 130l92 30 36-9 70 25 22-8 87 32 18 5H0ZM600 106l-38-7-75 48-23-5-95 36-37 18-30 10h298z");
                scene.DrawRectangle(lake, null, new Rect(0, 203, 600, 97));
                Fill(s5, .55, "M0 203h600l-53 15-66-4-93 27 16-17-46-5-51-12-35 19-49 22-43-19-65-1L0 274z");

                Action<double, double, double, double, Brush, double> Ripple = (x, y, length, width, brush, opacity) =>
                {
                    scene.PushOpacity(opacity);
                    scene.DrawLine(new Pen(brush, width), new Point(x, y), new Point(x + length, y));
                    scene.Pop();
                };
                for (int i = 0; i < 65; i++)
                    Ripple(Sample() * 600, 204 + Sample() * 94, Sample() * 52, Sample() * 1.5, s1, .3);
                for (int i = 0; i < 24; i++)
                    Ripple(386 + Sample() * 34, 205 + i * 3, Sample() * 50, 2.3 - i * .07, accent, .9);

                var pine = Geometry.Parse("F1 M0 0v-75l-5 18h2l-5 12h3l-6 16h4l-9 19 6-1-7 10zM0 0v-75l6 20-3-1 6 15-4-1 7 16-5-1 8 16-6-1 8 11z");
                Action<int, int, int, int, double> Trees = (x, count, spacing, y, scale) =>
                {
                    for (int i = 0; i < count; i++)
                    {
                        double size = scale * (.25 + Sample() * .8) * (1 - (double)i / count * .63);
                        scene.PushTransform(new MatrixTransform(size, 0, 0, size, x + spacing * i, y + i * .48));
                        scene.DrawGeometry(s2, null, pine);
                        scene.Pop();
                    }
                };

                Fill(s2, 1, "M0 171l54 6 45 16 33-1 54 11 71 6-257 6zm600-32-42 12-25 15-26 4-41 16-57 5-48 9-51 4 290 1z");
                Trees(0, 52, 4, 182, .9);
                Trees(600, 58, -4, 172, 1.05);
                Fill(s2, 1, "M0 214l71 8 82 32 50 5 74 29 44 12H0zm600 12-66 14-33 24-47 7-66 29h212z");
                Trees(0, 40, 4, 250, 1.13);
                Trees(600, 36, -4, 254, 1.22);
                Fill(s2, 1, "M0 219l65 16 52 17 60 10 41 19 46 19H0Zm600 17-80 10-39 16-37 6-43 27-36 5h235Z");
            }
            landscape.Freeze();
            sky.Freeze();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = RenderSize.Width, h = RenderSize.Height;
            if (w <= 0 || h <= 0) return;

            var scale = new ScaleTransform(w / 600, h / 300);
            dc.PushClip(new RectangleGeometry(new Rect(RenderSize), 4, 4));
            dc.DrawRectangle(background, null, new Rect(RenderSize));
            dc.PushTransform(scale);
            dc.DrawDrawing(sky);
            dc.Pop();

            // Paint in display coordinates to keep the sun round as the preview changes shape.
            double radius = Math.Min(.175 * h, .135 * w);
            dc.DrawEllipse(accent, null, new Point(.6835 * w, .3133 * h), radius, radius);

            dc.PushTransform(scale);
            dc.DrawDrawing(landscape);
            dc.Pop();
            dc.Pop();
        }
    }
}
