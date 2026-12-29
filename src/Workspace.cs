// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace AnimeOrganizer
{
    internal sealed partial class MainWindow
    {
        private bool updatingRows;
        private bool libraryOpen;
        private bool inspectorOpen = true;
        private int reviewTab = 1;
        private double settingsWidth = 240;
        private double inspectorWidth = 346;
        private Row shownRow;
        private EpisodeChart chart;

        private void ConfigureWorkspace()
        {
            Window.Width = Math.Max(Window.MinWidth, Math.Min(Window.Width, SystemParameters.WorkArea.Width));
            var quick = Find<ComboBox>("QuickPreset");
            quick.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("ItemsSource") { Source = presetPicker });
            quick.SetBinding(Selector.SelectedItemProperty, new Binding("SelectedItem")
                { Source = presetPicker, Mode = BindingMode.TwoWay });
            var workspace = Find<Grid>("Workspace");
            workspace.SizeChanged += delegate { ArrangePanes(); };
            Find<Button>("CollapseSidebar").Click += delegate { ShowLibrary(false); };
            Find<Button>("ExpandSidebar").Click += delegate { ShowLibrary(!libraryOpen); };
            Find<Button>("OpenReview").Click += delegate { ShowReviewTab(reviewTab); };
            Find<Button>("CloseReview").Click += delegate
            {
                inspectorOpen = false;
                ArrangePanes();
                ShowDetails();
                Find<Button>("OpenReview").Focus();
            };
            var tableColumns = grid.Columns.Skip(2).Take(7).ToList();
            var wideWidths = tableColumns.Select(column => column.Width).ToArray();
            bool narrowTable = false;
            Find<Grid>("Preview").SizeChanged += delegate
            {
                double width = Find<Grid>("Preview").ActualWidth;
                Find<Grid>("SearchField").Width = width < 640 ? 135 : width < 780 ? 170 : 220;
                grid.RowHeight = workspace.ActualHeight < 640 ? 26 : 29;
                // Multiple star columns at their minimums can force a redundant
                // scrollbar in WPF. Let the folder column take the balance here.
                if (narrowTable != (width < 785))
                {
                    narrowTable = !narrowTable;
                    for (int i = 0; i < tableColumns.Count; i++)
                    {
                        var column = tableColumns[i];
                        if (narrowTable) wideWidths[i] = column.Width;
                        column.Width = narrowTable ? new DataGridLength(column.MinWidth) : wideWidths[i];
                    }
                }
            };
            Find<GridSplitter>("LocationSplitter").DragCompleted += delegate { RememberWidths(); };
            Find<GridSplitter>("ReviewSplitter").DragCompleted += delegate { RememberWidths(); };
            foreach (var name in new[] { "LocationSplitter", "ReviewSplitter" })
                Find<GridSplitter>(name).KeyUp += delegate { RememberWidths(); };

            InitializeReviewDock();
            var allChecks = (CheckBox)grid.Columns[0].Header;
            allChecks.Click += delegate { CheckMoves(allChecks.IsChecked == true); };
            chart = new EpisodeChart(Find<Canvas>("EpisodeChart"), Find<TextBlock>("EpisodeReading"));
            Find<Button>("DecisionButton").Click += delegate { ShowReviewTab(1); };
            Find<Button>("PreviewMerge").Click += delegate { CompareSelection(); };
            Find<Button>("NextReview").Click += delegate { NavigateReview(1); };
            Find<Button>("PreviousReview").Click += delegate { NavigateReview(-1); };
            Find<Button>("HelpButton").Click += delegate { ShowHelp(); };
            Find<Button>("RestoreReview").Click += delegate { Assign(grid.SelectedItem as Row, -1); };
            Find<Button>("OpenFolder").Click += delegate { OpenFolder(grid.SelectedItem as Row); };
            for (int i = 0; i < Organizer.Tiers.Length; i++)
            {
                int tier = i;
                Find<Button>("Assign" + Organizer.Tiers[i]).Click += delegate { Assign(grid.SelectedItem as Row, tier); };
            }
            var folder = Find<Button>("FolderActions");
            folder.ContextMenu = FolderMenu(() => grid.SelectedItem as Row);
            folder.ContextMenu.PlacementTarget = folder;
            folder.ContextMenu.Placement = PlacementMode.Top;
            folder.Click += delegate { folder.ContextMenu.IsOpen = true; };
            parallelPicker.SelectionChanged += delegate { UpdateScanInfo(); };
            grid.Sorting += delegate { Window.Dispatcher.BeginInvoke(new Action(UpdateReviewIndex)); };
            Window.PreviewKeyDown += WorkspaceKey;
        }

        private void RememberWidths()
        {
            if (libraryOpen) settingsWidth = Find<ColumnDefinition>("SidebarColumn").Width.Value;
            if (Find<Grid>("ReviewPane").Visibility == Visibility.Visible)
                inspectorWidth = Find<ColumnDefinition>("ReviewColumn").Width.Value;
            ArrangePanes();
        }

        private void ShowLibrary(bool open)
        {
            libraryOpen = open;
            ArrangePanes();
            ShowDetails();
        }

        private void ArrangePanes()
        {
            var workspace = Find<Grid>("Workspace");
            double width = workspace.ActualWidth > 0 ? workspace.ActualWidth : Window.Width - 16;
            bool showReview = inspectorOpen && (!libraryOpen || width >= 1200);
            // Keep enough room for the result columns. On a small desktop the
            // two side panes take turns, preserving both the selection and widths.
            double available = Math.Max(width - 635, 319);
            if (libraryOpen) available -= 5;
            if (showReview) available -= 5;
            double right = showReview ? Math.Max(310, Math.Min(inspectorWidth, available - (libraryOpen ? 235 : 0))) : 0;
            double left = libraryOpen ? Math.Max(235, Math.Min(settingsWidth, available - right)) : 0;
            var sidebar = Find<ColumnDefinition>("SidebarColumn");
            var inspector = Find<ColumnDefinition>("ReviewColumn");
            sidebar.MinWidth = libraryOpen ? 235 : 0;
            sidebar.MaxWidth = Math.Max(235, Math.Min(365, available - right));
            sidebar.Width = new GridLength(left);
            inspector.MinWidth = showReview ? 310 : 0;
            inspector.MaxWidth = Math.Max(310, Math.Min(515, available - left));
            inspector.Width = new GridLength(right);
            Find<Border>("LocationsCard").Visibility = Find<GridSplitter>("LocationSplitter").Visibility =
                libraryOpen ? Visibility.Visible : Visibility.Collapsed;
            var pane = Find<Grid>("ReviewPane");
            var previous = pane.Visibility;
            pane.Visibility = Find<GridSplitter>("ReviewSplitter").Visibility = showReview ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("OpenReview").Visibility = showReview ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("ExpandSidebar").SetResourceReference(Control.ForegroundProperty, libraryOpen ? "LinkBrush" : "Text");
            Find<StackPanel>("LimitsBar").Visibility = width < 1120 ? Visibility.Collapsed : Visibility.Visible;
            if (previous != pane.Visibility) UpdateReviewDock(grid.SelectedItem as Row, showReview ? reviewTab : 0);
        }

        private void ShowReviewTab(int tab)
        {
            inspectorOpen = true;
            reviewTab = tab;
            if (Find<Grid>("Workspace").ActualWidth > 0 && Find<Grid>("Workspace").ActualWidth < 1200) libraryOpen = false;
            ArrangePanes();
            var names = new[] { "Decision", "Compare", "History" };
            for (int i = 0; i < names.Length; i++)
            {
                var button = Find<Button>(names[i] + "Button");
                button.Tag = tab == i + 1 ? "active" : null;
                AutomationProperties.SetItemStatus(button, tab == i + 1 ? "Selected" : "");
                Find<Grid>(names[i] + "Host").Visibility = tab == i + 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            ShowDetails();
        }

        private void UpdateScanInfo()
        {
            Find<TextBlock>("ScanInfo").Text = (mode == SortingMode.Bitrate ? "Bitrate" : "File size") +
                "  ·  " + parallelPicker.SelectedItem + " at once";
        }

        private void RefreshLimits(string error)
        {
            var fields = sizeLimits.Select(box => box.Text.Trim()).ToArray();
            bool bitrate = mode == SortingMode.Bitrate;
            Find<TextBlock>("ScanMode").Text = error == null ? (bitrate ? "Bitrate" : "File size") : "Check tier limits";
            Find<TextBlock>("GigasSummary").Text = "Gigas ≥ " + fields[0];
            Find<TextBlock>("HighSummary").Text = "High " + fields[1] + (fields[2] == fields[0] ? " to <" : " to ") + fields[2];
            Find<TextBlock>("LowSummary").Text = "Low < " + fields[3];
            Find<TextBlock>("ScanUnit").Text = bitrate ? "Mbps" : "GB";
            Find<StackPanel>("LimitsBar").ToolTip = error ?? string.Join("  ·  ", new[] { "GigasSummary", "HighSummary", "LowSummary" }
                .Select(name => Find<TextBlock>(name).Text));
            UpdateScanInfo();
        }

        private void NavigateReview(int direction)
        {
            var next = Preview.NextReview(grid.Items.Cast<Row>().ToList(), grid.SelectedItem as Row, direction);
            if (next == null) { SetStatus("No folders need review in this view."); return; }
            grid.SelectedItem = next;
            ShowReviewTab(1);
            grid.ScrollIntoView(next);
        }

        private void UpdateReviewIndex()
        {
            var pending = grid.Items.Cast<Row>().Where(Preview.NeedsReview).ToList();
            int index = pending.IndexOf(grid.SelectedItem as Row);
            Find<TextBlock>("ReviewIndex").Text = index < 0 ? pending.Count + " to review" :
                "Review " + (index + 1) + " of " + pending.Count;
            Find<Button>("NextReview").IsEnabled = Find<Button>("PreviousReview").IsEnabled =
                pending.Count > 0 && !(index == 0 && pending.Count == 1);
        }

        private void ShowDetails()
        {
            var row = grid.SelectedItem as Row;
            var enabled = row != null && operation == null;
            explainButton.IsEnabled = Find<Button>("FolderActions").IsEnabled = enabled;
            compareButton.IsEnabled = operation == null;
            UpdateReviewDock(row, Find<Grid>("ReviewPane").Visibility == Visibility.Visible ? reviewTab : 0);
            UpdateReviewIndex();
            var scroll = Find<ScrollViewer>("DecisionScroll");
            scroll.Visibility = row != null ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("NoSelection").Visibility = row == null ? Visibility.Visible : Visibility.Collapsed;
            if (row != shownRow) scroll.ScrollToTop();
            shownRow = row;
            if (row == null) { chart.Clear(); return; }

            Find<TextBlock>("ShowName").Text = row.Show;
            Find<TextBlock>("FolderPath").Text = row.FolderPath;
            var badge = Find<TextBlock>("DecisionBadge");
            var reason = Find<TextBlock>("DecisionReason");
            string brush = Preview.NeedsReview(row) ? "WarningBrush" : row.CanSelect ? "LinkBrush" : "Text";
            badge.Text = (Preview.NeedsReview(row) ? "⚠  " : "") + row.Decision;
            badge.SetResourceReference(TextBlock.ForegroundProperty, brush);
            reason.SetResourceReference(TextBlock.ForegroundProperty, brush);
            reason.Text = row.Note;
            details.Text = row.Note == row.Detail ? "" : row.Detail;
            details.Visibility = string.IsNullOrEmpty(details.Text) ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("EpisodeCount").Text = row.Episodes.ToString("N0") + (row.Episodes == 1 ? " main episode" : " main episodes");
            Find<StackPanel>("Statistics").Visibility = row.Episodes > 0 ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("ChartCaption").Text = mode == SortingMode.Bitrate ? "Episode bitrate" : "Episode size";
            var counts = new[] { row.Gigas, row.High, row.Low, Math.Max(0, row.Episodes - row.Gigas - row.High - row.Low) };
            var band = Find<Grid>("Distribution");
            for (int i = 0; i < counts.Length; i++)
            {
                band.ColumnDefinitions[i].Width = new GridLength(counts[i], GridUnitType.Star);
                if (i < 3) Find<TextBlock>(Organizer.Tiers[i] + "Count").Text = counts[i].ToString("N0");
            }
            var unrated = Find<TextBlock>("UnratedCount");
            unrated.Visibility = counts[3] > 0 ? Visibility.Visible : Visibility.Collapsed;
            unrated.Text = counts[3] + " outside tiers or unreadable";
            TierCriteria criteria;
            if (ReadCriteria(mode, out criteria) == null) chart.Show(row, mode, criteria);
            else chart.Clear();
            Find<StackPanel>("Assignment").Visibility = row.CanOverride ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("RestoreReview").Visibility = row.IsManualMove ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("PreviewMerge").Visibility = row.HasDuplicateMergeConflict ? Visibility.Visible : Visibility.Collapsed;
            foreach (string tier in Organizer.Tiers)
                Find<Button>("Assign" + tier).IsEnabled = enabled && scannedRoots != null && row.Snapshot != null && tier != row.Current;
        }

        private void Assign(Row row, int tier)
        {
            if (row == null || operation != null || scannedRoots == null || rows == null || !rows.Contains(row)) return;
            try
            {
                if (tier < 0) Organizer.ClearReviewOverride(row);
                else Organizer.QueueReviewMove(row, tier, scannedRoots, rows);
                grid.SelectedItem = row;
                UpdateView();
                SetStatus(tier < 0 ? "Restored the Review decision for “" + row.Show + "”." :
                    "“" + row.Show + "” is checked to move to " + row.Destination + ".");
            }
            catch (Exception ex) { ShowError("Could not override the review decision", ex); }
        }

        private void OpenFolder(Row row)
        {
            if (row == null || operation != null) return;
            try
            {
                string path = row.FolderPath;
                if (!Directory.Exists(path))
                    throw new DirectoryNotFoundException("The show folder is unavailable." + Environment.NewLine + path);
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                using (Process.Start(new ProcessStartInfo(explorer, "\"" + path + "\"") { UseShellExecute = true })) { }
            }
            catch (Exception ex) { ShowError("Could not open the show folder", ex); }
        }

        private ContextMenu FolderMenu(Func<Row> target)
        {
            var menu = new ContextMenu { Resources = Window.Resources };
            menu.SetResourceReference(Control.BackgroundProperty, "PopupSurface");
            menu.SetResourceReference(Control.ForegroundProperty, "Text");
            var open = new MenuItem { Header = "_Open folder in Explorer" };
            var explain = new MenuItem { Header = "_Explain decision" };
            var compare = new MenuItem { Header = "_Compare folders" };
            var change = new MenuItem { Header = "O_verride decision" };
            var restore = new MenuItem { Header = "_Restore Review decision" };
            var note = new MenuItem();
            var noteColumn = grid.Columns.First(c => Equals(c.Header, "Note"));
            open.Click += delegate { OpenFolder(target()); };
            explain.Click += delegate { grid.SelectedItem = target(); ExplainSelection(); };
            compare.Click += delegate { grid.SelectedItem = target(); CompareSelection(); };
            restore.Click += delegate { Assign(target(), -1); };
            note.Click += delegate
            {
                noteColumn.Visibility = noteColumn.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            for (int i = 0; i < Organizer.Tiers.Length; i++)
            {
                int tier = i;
                var assign = new MenuItem { Header = "Move to " + Organizer.Tiers[i] };
                assign.Click += delegate { Assign(target(), tier); };
                change.Items.Add(assign);
            }
            foreach (var item in new[] { open, explain, compare, change, restore, note }) menu.Items.Add(item);
            menu.Opened += delegate
            {
                var row = target();
                bool enabled = row != null && operation == null;
                open.IsEnabled = explain.IsEnabled = enabled;
                compare.IsEnabled = enabled && rows != null && rows.Count > 1;
                compare.Header = enabled && row.HasDuplicateMergeConflict ? "_Preview merge" : "_Compare folders";
                note.Header = noteColumn.Visibility == Visibility.Visible ? "Hide _note column" : "Show _note column";
                bool canOverride = enabled && row.CanOverride && scannedRoots != null;
                change.Visibility = canOverride ? Visibility.Visible : Visibility.Collapsed;
                restore.Visibility = canOverride && row.IsManualMove ? Visibility.Visible : Visibility.Collapsed;
                for (int i = 0; i < change.Items.Count; i++)
                    ((MenuItem)change.Items[i]).Visibility = canOverride && Organizer.Tiers[i] != row.Current
                        ? Visibility.Visible : Visibility.Collapsed;
            };
            return menu;
        }

        private void WorkspaceKey(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            var search = Find<TextBox>("SearchBox");
            var focus = Keyboard.FocusedElement;
            bool editing = (focus is TextBox && !((TextBox)focus).IsReadOnly) || focus is ComboBox || focus is ComboBoxItem;
            if (operation != null || e.Handled) return;
            if (mods == ModifierKeys.Alt)
            {
                switch (key)
                {
                    case Key.L: ShowLibrary(!libraryOpen); break;
                    case Key.P: ShowLibrary(true); presetPicker.Focus(); break;
                    case Key.T: ShowLibrary(true); modePicker.Focus(); break;
                    case Key.G: ShowLibrary(true); paths[3].Focus(); break;
                    case Key.W: ShowLibrary(true); parallelPicker.Focus(); break;
                    case Key.O: ((ListBoxItem)filterPicker.SelectedItem).Focus(); break;
                    case Key.S: scanButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
                    case Key.H: ShowReviewTab(3); break;
                    case Key.E: ExplainSelection(); break;
                    case Key.F:
                    case Key.C: CompareSelection(); break;
                    case Key.A: ShowFolderActions(); break;
                    case Key.M: if (applyButton.IsEnabled) applyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
                    default: return;
                }
            }
            else if ((mods == ModifierKeys.Control && key == Key.F) ||
                     (mods == ModifierKeys.None && key == Key.OemQuestion && !editing))
            {
                search.Focus();
                search.SelectAll();
            }
            else if (mods == ModifierKeys.Control && key == Key.Enter && applyButton.IsEnabled)
                applyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (key == Key.F8 && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
                NavigateReview(mods == ModifierKeys.Shift ? -1 : 1);
            else if (key == Key.F10 && mods == ModifierKeys.Shift && grid.IsKeyboardFocusWithin)
                ShowFolderActions();
            else if (mods != ModifierKeys.None) return;
            else if (key == Key.F5) scanButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (key == Key.F1) ShowHelp();
            else if (editing) return;
            else if (key == Key.Escape && search.Text.Length != 0) search.Clear();
            else if (key >= Key.D1 && key <= Key.D3) ShowReviewTab(key - Key.D0);
            else if (key == Key.Space && grid.IsKeyboardFocusWithin)
            {
                var row = grid.SelectedItem as Row;
                if (row != null && row.CanSelect) row.SelectedForMove = !row.SelectedForMove;
            }
            else if (key == Key.Enter && grid.IsKeyboardFocusWithin) ExplainSelection();
            else return;
            e.Handled = true;
        }

        private void ShowFolderActions()
        {
            if (grid.SelectedItem == null) return;
            ShowReviewTab(1);
            Find<Button>("FolderActions").ContextMenu.IsOpen = true;
        }

        private void ShowHelp()
        {
            var body = new DockPanel { Margin = new Thickness(16) };
            var window = ReviewWindows.Dialog(Window, "Keyboard shortcuts", body, 515, 580);
            window.MinWidth = 420;
            var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
            DockPanel.SetDock(footer, Dock.Bottom);
            body.Children.Add(footer);
            var license = ReviewWindows.Action(window, "_License");
            license.Click += delegate { LicenseInteraction.Show(window); };
            footer.Children.Add(license);
            var done = ReviewWindows.Action(window, "Done");
            done.IsCancel = true;
            done.IsDefault = true;
            done.Click += delegate { window.Close(); };
            DockPanel.SetDock(done, Dock.Right);
            footer.Children.Add(done);
            var keys = new StackPanel();
            keys.Children.Add(ReviewWindows.Text("System Default follows Windows. Use the palette to add themes. Right-click the sun or moon to follow Windows again."));
            var shortcuts = new[]
            {
                new[] { "Find a show", "Ctrl+F  or  /" }, new[] { "Select a row", "↑  ↓" },
                new[] { "Check a move", "Space" }, new[] { "Folder actions", "Shift+F10  or  Alt+A" },
                new[] { "Clear search or close a dialog", "Esc" }, new[] { "Library settings / preset", "Alt+L / P" },
                new[] { "Sort by / Staging / Parallel Scan", "Alt+T / G / W" },
                new[] { "Scan library", "F5  or  Alt+S" }, new[] { "Filter results", "Alt+O" },
                new[] { "Explain decision / Compare", "Alt+E / C" }, new[] { "History / Apply moves", "Alt+H / M" },
                new[] { "Decision / Compare / History", "1 / 2 / 3" }, new[] { "Review checked moves", "Ctrl+Enter" },
                new[] { "Next / previous review", "F8 / Shift+F8" }
            };
            foreach (var entry in shortcuts)
            {
                var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var shortcut = ReviewWindows.Text(entry[1]);
                shortcut.FontWeight = FontWeights.SemiBold;
                DockPanel.SetDock(shortcut, Dock.Right);
                line.Children.Add(shortcut);
                line.Children.Add(ReviewWindows.Text(entry[0]));
                keys.Children.Add(line);
            }
            body.Children.Add(new ScrollViewer { Content = keys, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            window.ShowDialog();
        }
    }
}
