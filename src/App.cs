// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using Forms = System.Windows.Forms;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("JAM ShowTier")]
[assembly: AssemblyProduct("JAM ShowTier")]
[assembly: AssemblyCopyright("Copyright (c) 2026 JAM ShowTier contributors")]
[assembly: AssemblyMetadata("SPDX-License-Identifier", "LicenseRef-MIT-Commons-Clause-1.0")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace AnimeOrganizer
{
    internal static class Program
    {
        internal const string Title = "JAM ShowTier";

        [STAThread]
        private static void Main()
        {
            bool first;
            using (var instance = new Mutex(true, @"Local\IntelligentAnimeLibraryOrganizer", out first))
            {
                if (!first)
                {
                    MessageBox.Show("JAM ShowTier is already open.", Title);
                    return;
                }
                try
                {
                    var app = new Application();
                    var controller = new MainWindow();
                    app.Run(controller.Window);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.GetBaseException().Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    internal sealed partial class MainWindow
    {
        public readonly Window Window;
        private readonly SystemAppearance appearance;
        internal Func<Window, string[]> PickThemeFiles = ThemeManager.ChooseFiles;
        private readonly ComboBox presetPicker;
        private readonly ComboBox modePicker;
        private readonly ComboBox parallelPicker;
        private readonly ListBox filterPicker;
        private readonly TextBox[] paths;
        private readonly TextBox[] sizeLimits;
        private readonly TextBlock criteriaError;
        private readonly MenuItem saveButton;
        private readonly MenuItem deleteButton;
        private readonly Button scanButton;
        private readonly Button applyButton;
        private readonly Button cancelButton;
        private readonly Button historyButton;
        private readonly Button selectMoves;
        private readonly Button clearMoves;
        private readonly Button explainButton;
        private readonly Button compareButton;
        private const int ConflictFilter = Preview.ConflictFilter;
        private readonly DataGrid grid;
        private readonly TextBox details;
        private readonly TextBlock status;
        private readonly TextBlock summary;
        private Settings settings;
        private List<Row> rows;
        private string[] scannedRoots;
        private CancellationTokenSource operation;
        private bool loading;
        private SortingMode mode;
        private readonly string[][] criteriaDrafts = new string[2][];
        private readonly Lazy<MediaCache> mediaCache = new Lazy<MediaCache>(() =>
            new MediaCache(Path.Combine(Path.GetDirectoryName(Settings.FilePath), "episode-durations-v1.json")));
        private readonly MoveHistory history = new MoveHistory(Path.Combine(Path.GetDirectoryName(Settings.FilePath), "MoveHistory"));
        private bool changingChecks;

        public MainWindow() : this(Path.Combine(Path.GetDirectoryName(Settings.FilePath), "appearance.json")) { }

        internal MainWindow(string appearancePath)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("MainWindow.xaml"))
                Window = (Window)XamlReader.Load(stream);
            string startup = "Ready";
            string themePath = Path.Combine(Path.GetDirectoryName(appearancePath), "themes.local.json");
            var themes = new List<ColorTheme> { ColorTheme.SystemDefault };
            string themeError = null;
            try
            {
                if (File.Exists(themePath)) themes.AddRange(ColorTheme.Read(themePath));
            }
            catch (Exception)
            {
                startup = "Saved themes could not be loaded. Choose Add/remove themes in Color themes for help.";
                themeError = "ShowTier could not read the saved themes. Repair or rename this file and reopen ShowTier to try again."
                    + Environment.NewLine + themePath;
            }
            ColorTheme selected = null;
            bool? darkMode = null;
            try
            {
                if (File.Exists(appearancePath))
                {
                    object saved = LocalData.Read<object>(appearancePath);
                    // Older versions saved a Boolean. Unrecognized selections follow Windows.
                    if (saved is bool) darkMode = (bool)saved;
                    else if (Equals(saved, "system:dark")) darkMode = true;
                    else if (Equals(saved, "system:light")) darkMode = false;
                    else selected = themes.Skip(1).FirstOrDefault(t => Equals(saved, "custom:" + t.Id));
                }
            }
            catch (Exception ex)
            {
                startup = "Saved appearance could not be read. " + ex.Message;
            }
            appearance = new SystemAppearance(Window, darkMode, selected);
            LicenseInteraction.Attach(Window);
            if (Application.Current != null) Application.Current.Resources = Window.Resources;
            Window.TaskbarItemInfo = new TaskbarItemInfo();
            Window.Height = Math.Max(Window.MinHeight, Math.Min(Window.Height, SystemParameters.WorkArea.Height));
            presetPicker = Find<ComboBox>("PresetPicker");
            modePicker = Find<ComboBox>("ModePicker");
            parallelPicker = Find<ComboBox>("ParallelPicker");
            // Keep the previous Alt+W shortcut after renaming the label.
            System.Windows.Input.AccessKeyManager.Register("W", Find<Label>("ParallelLabel"));
            parallelPicker.ItemsSource = Enumerable.Range(1, Organizer.MaxParallelShows).ToArray();
            filterPicker = Find<ListBox>("FilterPicker");
            paths = Organizer.SourceNames.Select(name => Find<TextBox>(name + "Path")).ToArray();
            sizeLimits = new[] { Find<TextBox>("GigasOver"), Find<TextBox>("HighMin"),
                Find<TextBox>("HighMax"), Find<TextBox>("LowUnder") };
            criteriaError = Find<TextBlock>("CriteriaError");
            var actions = Find<Button>("PresetActions");
            var menu = actions.ContextMenu;
            menu.Resources = Window.Resources;
            menu.PlacementTarget = actions;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            actions.Click += delegate { menu.IsOpen = true; };
            saveButton = Find<MenuItem>("SavePreset");
            deleteButton = Find<MenuItem>("DeletePreset");
            scanButton = Find<Button>("ScanButton");
            applyButton = Find<Button>("ApplyButton");
            cancelButton = Find<Button>("CancelButton");
            historyButton = Find<Button>("HistoryButton");
            selectMoves = Find<Button>("SelectMoves");
            clearMoves = Find<Button>("ClearMoves");
            explainButton = Find<Button>("ExplainButton");
            compareButton = Find<Button>("CompareButton");
            grid = Find<DataGrid>("ResultGrid");
            details = Find<TextBox>("Details");
            status = Find<TextBlock>("StatusLine");
            summary = Find<TextBlock>("Summary");
            ConfigureWorkspace();
            var modeButton = Find<Button>("AppearanceButton");
            var followWindows = new MenuItem { Header = "_Follow Windows", IsEnabled = darkMode.HasValue || selected != null };
            modeButton.ContextMenu = new ContextMenu { Resources = Window.Resources };
            modeButton.ContextMenu.Items.Add(followWindows);
            Func<bool?, ColorTheme, bool> setMode = delegate(bool? dark, ColorTheme choice)
            {
                darkMode = dark;
                selected = choice;
                appearance.SetMode(dark, choice);
                followWindows.IsEnabled = dark.HasValue || choice != null;
                string key = choice != null ? "custom:" + choice.Id :
                    !dark.HasValue ? "system:default" : dark.Value ? "system:dark" : "system:light";
                try { LocalData.Write(appearancePath, key); return true; }
                catch (Exception ex) { SetStatus("Could not save the appearance for next time. " + ex.Message); return false; }
            };
            modeButton.Click += delegate { setMode(appearance.NextMode, null); };
            followWindows.Click += delegate { setMode(null, null); };
            var paletteButton = Find<Button>("ThemesButton");
            var colors = new MenuItem { Header = "_Color themes…" };
            colors.Click += delegate { paletteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            modeButton.ContextMenu.Items.Add(colors);
            paletteButton.Click += delegate
            {
                Grid body;
                using (var stream = assembly.GetManifestResourceStream("ThemeGallery.xaml"))
                    body = (Grid)XamlReader.Load(stream);
                var dialog = ReviewWindows.Dialog(Window, "Color themes", body, 1056, 860);
                var screen = Forms.Screen.FromHandle(new WindowInteropHelper(Window).Handle).WorkingArea;
                var scale = PresentationSource.FromVisual(Window).CompositionTarget.TransformFromDevice;
                double maxWidth = Math.Min(1056, screen.Width * scale.M11 - 16);
                double maxHeight = Math.Min(860, screen.Height * scale.M22 - 16);
                dialog.MinWidth = Math.Min(420, maxWidth);
                dialog.MinHeight = Math.Min(250, maxHeight);
                Action sizeGallery = delegate
                {
                    double textScale = (double)Window.FindResource("TextScale");
                    dialog.Width = themes.Count <= 3 ? Math.Min(680 * textScale, maxWidth) : maxWidth;
                    dialog.Height = themes.Count <= 3 ? Math.Min((themes.Count == 1 ? 260 : 450) * textScale, maxHeight) : maxHeight;
                    if (!dialog.IsVisible) return;
                    dialog.Left = screen.Left * scale.M11 + (screen.Width * scale.M11 - dialog.Width) / 2;
                    dialog.Top = screen.Top * scale.M22 + (screen.Height * scale.M22 - dialog.Height) / 2;
                };
                sizeGallery();
                var list = (ListBox)body.FindName("ThemeList");
                var notice = (TextBlock)body.FindName("Notice");
                ThemePanel.Configure(list);
                var manage = (Button)body.FindName("ManageThemesButton");
                bool refreshing = false;
                Action refresh = delegate
                {
                    refreshing = true;
                    list.ItemsSource = themes;
                    list.SelectedItem = selected ?? (darkMode.HasValue ? null : ColorTheme.SystemDefault);
                    list.Tag = themes.Count - 1;
                    AutomationProperties.SetHelpText(list, themeError != null ? "Saved themes could not be read. Choose Add/remove themes for help." : themes.Count == 1
                        ? "Use Add/remove themes to import a JSON theme or collection."
                        : "Select a theme to apply it");
                    notice.Text = darkMode.HasValue ? "A manual light or dark mode is active." :
                        ((ColorTheme)list.SelectedItem).Name + " selected.";
                    refreshing = false;
                };
                refresh();
                list.SelectionChanged += delegate
                {
                    var theme = list.SelectedItem as ColorTheme;
                    if (refreshing || theme == null) return;
                    notice.Text = setMode(null, theme == ColorTheme.SystemDefault ? null : theme)
                        ? theme.Name + " selected." : "Could not save this choice for next time.";
                };
                manage.Click += delegate
                {
                    if (themeError != null)
                    {
                        ReviewWindows.Prompt(dialog, themeError, "Saved themes");
                        return;
                    }
                    var updated = new ThemeManager(dialog, themes, selected, themePath, PickThemeFiles).Show();
                    if (updated == themes) return;
                    bool resize = themes.Count != updated.Count;
                    themes = updated;
                    if (resize && dialog.WindowState == WindowState.Normal) sizeGallery();
                    var current = selected == null ? null : themes.Skip(1).FirstOrDefault(t => t.Id == selected.Id);
                    bool saved = current == selected || setMode(null, current);
                    refresh();
                    if (!saved) notice.Text = "Could not save this choice for next time.";
                    if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
                    manage.Focus();
                };
                dialog.Loaded += delegate
                {
                    if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
                    list.Focus();
                };
                dialog.PreviewKeyDown += (sender, args) =>
                {
                    if (args.Key != System.Windows.Input.Key.Escape) return;
                    args.Handled = true;
                    dialog.Close();
                };
                dialog.ShowDialog();
                paletteButton.Focus();
            };
            try { settings = Settings.Load(); }
            catch (Exception ex)
            {
                settings = Settings.Defaults();
                startup = "Saved presets could not be read. " + ex.Message;
            }
            ShowPresets(settings.Selected);
            ShowLibrary(paths.Take(3).Any(box => string.IsNullOrWhiteSpace(box.Text)) || !scanButton.IsEnabled);
            ShowReviewTab(1);
            UpdateView();
            SetStatus(startup);
            presetPicker.SelectionChanged += SelectPreset;
            modePicker.SelectionChanged += SelectMode;
            for (int i = 0; i < paths.Length; i++)
            {
                var box = paths[i];
                var name = Organizer.SourceNames[i];
                box.TextChanged += delegate
                {
                    if (!loading)
                    {
                        ResetPreview();
                        SetStatus("Library locations edited. Scan to refresh the preview.");
                    }
                };
                Find<Button>("Browse" + name).Click += delegate { Browse(box, name); };
            }
            foreach (var limit in sizeLimits)
                limit.TextChanged += delegate
                {
                    if (loading) return;
                    ResetPreview();
                    UpdateCriteriaControls();
                    SetStatus("Tier limits edited. Scan to refresh the preview.");
                };
            saveButton.Click += delegate { SavePreset(); };
            deleteButton.Click += delegate { DeletePreset(); };
            grid.SelectionChanged += delegate { if (!updatingRows) ShowDetails(); };
            grid.LoadingRow += AddResultMenu;
            filterPicker.SelectionChanged += delegate { UpdateView(); };
            var search = Find<TextBox>("SearchBox");
            search.TextChanged += delegate { UpdateView(); };
            search.PreviewKeyDown += (sender, args) =>
            {
                if (args.Key != System.Windows.Input.Key.Escape || search.Text.Length == 0) return;
                search.Clear();
                args.Handled = true;
            };
            scanButton.Click += async delegate { await Scan(); };
            applyButton.Click += async delegate { await Apply(); };
            selectMoves.Click += delegate { CheckMoves(true); };
            clearMoves.Click += delegate { CheckMoves(false); };
            historyButton.Click += delegate { ShowReviewTab(3); };
            explainButton.Click += delegate { ExplainSelection(); };
            compareButton.Click += delegate { CompareSelection(); };
            Find<Button>("ShowHidden").Click += delegate
            {
                search.Clear();
                filterPicker.SelectedIndex = 0;
            };
            cancelButton.Click += delegate
            {
                if (operation == null) return;
                operation.Cancel();
                cancelButton.IsEnabled = false;
                SetStatus("Canceling safely…");
            };
            Window.Closing += OnClosing;
        }

        private T Find<T>(string name) where T : class
        {
            return (T)Window.FindName(name);
        }

        private async void OnClosing(object sender, CancelEventArgs args)
        {
            if (operation == null)
            {
                CancelReviewDock();
                var pendingRead = WaitForReviewDockAsync();
                if (!pendingRead.IsCompleted)
                {
                    args.Cancel = true;
                    Window.IsEnabled = false;
                    await pendingRead;
                    if (Window.IsVisible) Window.Close();
                }
                return;
            }
            args.Cancel = true;
            await Window.Dispatcher.InvokeAsync(new Action(delegate
            {
                if (Window.IsVisible && operation != null)
                    ReviewWindows.Prompt(Window, "Use Cancel and wait for the current operation to finish before closing.", Program.Title);
            }));
        }

        private void SetStatus(string message)
        {
            status.Text = message;
        }

        private void Browse(TextBox box, string name)
        {
            using (var picker = new Forms.FolderBrowserDialog())
            {
                picker.Description = "Choose the " + name + " folder.";
                picker.ShowNewFolderButton = true;
                if (Directory.Exists(box.Text.Trim()))
                    picker.SelectedPath = box.Text.Trim();
                var owner = new DialogOwner(new WindowInteropHelper(Window).Handle);
                if (picker.ShowDialog(owner) == Forms.DialogResult.OK)
                    box.Text = picker.SelectedPath;
            }
        }

        private sealed class DialogOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public DialogOwner(IntPtr handle) { Handle = handle; }
        }

        private void ShowPresets(string selected)
        {
            loading = true;
            var ordered = settings.Presets.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            presetPicker.ItemsSource = ordered;
            var preset = ordered.FirstOrDefault(item => item.Name == selected) ?? ordered.FirstOrDefault();
            presetPicker.SelectedItem = preset;
            SetPresetInputs(preset);
            loading = false;
        }

        private void SetPresetInputs(Preset preset)
        {
            for (int i = 0; i < paths.Length; i++)
                paths[i].Text = preset != null && i < preset.Paths.Length ? preset.Paths[i] : "";
            int workers = preset == null ? 0 : preset.ParallelShows;
            parallelPicker.SelectedItem = workers >= 1 ? Math.Min(workers, Organizer.MaxParallelShows)
                : Organizer.DefaultParallelShows;
            var size = preset == null ? null : preset.Criteria;
            var bitrate = preset == null ? null : preset.BitrateCriteria;
            criteriaDrafts[(int)SortingMode.FileSize] = Preview.FormatCriteria(size ?? TierCriteria.DefaultSize, SortingMode.FileSize);
            criteriaDrafts[(int)SortingMode.Bitrate] = Preview.FormatCriteria(bitrate ?? TierCriteria.DefaultBitrate, SortingMode.Bitrate);
            mode = preset != null && preset.Mode == SortingMode.Bitrate ? SortingMode.Bitrate : SortingMode.FileSize;
            modePicker.SelectedIndex = (int)mode;
            ShowModeCriteria();
            deleteButton.IsEnabled = preset != null;
        }

        private void ShowModeCriteria()
        {
            bool bitrate = mode == SortingMode.Bitrate;
            string unit = bitrate ? "Mbps" : "GB";
            Find<TextBlock>("GigasUnit").Text = unit;
            Find<TextBlock>("HighUnit").Text = unit;
            Find<TextBlock>("LowUnit").Text = unit;
            AutomationProperties.SetName(sizeLimits[0], "Gigas cutoff in " + unit);
            AutomationProperties.SetName(sizeLimits[1], "High minimum in " + unit);
            AutomationProperties.SetName(sizeLimits[2], "High maximum in " + unit);
            AutomationProperties.SetName(sizeLimits[3], "Low limit in " + unit);
            Find<TextBlock>("CriteriaHelp").Text = bitrate
                ? "A tier needs at least half the main episodes. Bitrate includes audio. Shared cutoffs go to the higher tier."
                : "A tier needs at least half the main episodes. Sizes use decimal GB. Shared cutoffs go to the higher tier. Episodes in gaps count toward the total without qualifying for a tier.";
            for (int i = 0; i < sizeLimits.Length; i++)
                sizeLimits[i].Text = criteriaDrafts[(int)mode][i];
            UpdateCriteriaControls();
        }

        private void SelectMode(object sender, SelectionChangedEventArgs args)
        {
            if (loading || modePicker.SelectedIndex < 0) return;
            criteriaDrafts[(int)mode] = sizeLimits.Select(box => box.Text).ToArray();
            mode = (SortingMode)modePicker.SelectedIndex;
            loading = true;
            ShowModeCriteria();
            loading = false;
            ResetPreview();
            SetStatus("Sorting mode changed. Scan to refresh the preview.");
        }

        private void SelectPreset(object sender, SelectionChangedEventArgs args)
        {
            if (loading) return;
            var preset = (Preset)presetPicker.SelectedItem;
            loading = true;
            SetPresetInputs(preset);
            loading = false;
            ResetPreview();
            if (preset == null) return;
            SetStatus("Loaded preset “" + preset.Name + "”.");
            try
            {
                var updated = new Settings { Presets = settings.Presets, Selected = preset.Name };
                updated.Save();
                settings = updated;
            }
            catch (Exception ex) { SetStatus("Preset loaded. The selection could not be saved. " + ex.Message); }
        }

        private string[] ReadPaths()
        {
            return Organizer.NormalizePaths(paths.Select(box => box.Text).ToArray());
        }

        private string ReadCriteria(SortingMode selectedMode, out TierCriteria criteria)
        {
            var fields = selectedMode == mode ? sizeLimits.Select(box => box.Text).ToArray() : criteriaDrafts[(int)selectedMode];
            return Preview.ReadCriteria(selectedMode, fields, out criteria);
        }

        private void UpdateCriteriaControls()
        {
            TierCriteria criteria;
            string error = ReadCriteria(mode, out criteria);
            criteriaError.Text = error ?? "";
            criteriaError.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
            scanButton.IsEnabled = operation == null && error == null;
            saveButton.IsEnabled = error == null;
            RefreshLimits(error);
        }

        private void SavePreset()
        {
            try
            {
                var locations = ReadPaths();
                TierCriteria size;
                TierCriteria bitrate;
                string sizeError = ReadCriteria(SortingMode.FileSize, out size);
                string bitrateError = ReadCriteria(SortingMode.Bitrate, out bitrate);
                if (sizeError != null) throw new InvalidDataException("File size mode. " + sizeError);
                if (bitrateError != null) throw new InvalidDataException("Bitrate mode. " + bitrateError);
                var selected = (Preset)presetPicker.SelectedItem;
                var name = PromptName(selected == null ? "" : selected.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                name = name.Trim();
                var existing = settings.Presets.FirstOrDefault(item =>
                    string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
                if (existing != null && !ReviewWindows.Prompt(Window, "Replace the saved settings for “" + existing.Name + "”?",
                    "Replace preset", true))
                    return;
                var updated = new Settings
                {
                    Presets = settings.Presets.Where(preset => preset != existing).ToList(),
                    Selected = name
                };
                updated.Presets.Add(new Preset
                {
                    Name = name, Paths = locations, Criteria = size, BitrateCriteria = bitrate,
                    Mode = mode, ParallelShows = (int)parallelPicker.SelectedItem
                });
                updated.Save();
                settings = updated;
                ShowPresets(name);
                SetStatus("Saved preset “" + name + "”.");
            }
            catch (Exception ex) { ShowError("Preset could not be saved", ex); }
        }

        private string PromptName(string initial)
        {
            var name = new TextBox { Text = initial, MaxLength = 100, MinHeight = 32, Padding = new Thickness(6, 4, 6, 4) };
            AutomationProperties.SetName(name, "Preset name");
            var confirm = new Button { Content = "_Save", IsDefault = true, MinWidth = 86, Height = 32 };
            var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 86, Height = 32, Margin = new Thickness(7, 0, 0, 0) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0) };
            actions.Children.Add(confirm);
            actions.Children.Add(cancel);
            var body = new StackPanel { Margin = new Thickness(18) };
            body.Children.Add(new TextBlock { Text = "Preset name", Margin = new Thickness(0, 0, 0, 6) });
            body.Children.Add(name);
            body.Children.Add(actions);
            var dialog = new Window { Title = "Save library preset", Owner = Window, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Resources = Window.Resources, Background = Window.Background, Foreground = Window.Foreground,
                ResizeMode = ResizeMode.NoResize, Width = 370, SizeToContent = SizeToContent.Height,
                Content = body, ShowInTaskbar = false, FontSize = 14, FontFamily = Window.FontFamily, Icon = Window.Icon };
            SystemAppearance.Attach(dialog);
            confirm.IsEnabled = !string.IsNullOrWhiteSpace(initial);
            name.TextChanged += delegate { confirm.IsEnabled = !string.IsNullOrWhiteSpace(name.Text); };
            confirm.Click += delegate { dialog.DialogResult = true; };
            dialog.Loaded += delegate { name.Focus(); name.SelectAll(); };
            return dialog.ShowDialog() == true ? name.Text : null;
        }

        private void DeletePreset()
        {
            var preset = (Preset)presetPicker.SelectedItem;
            if (preset == null || !ReviewWindows.Prompt(Window, "Delete the saved preset “" + preset.Name + "”?",
                "Delete preset", true)) return;
            try
            {
                var updated = new Settings { Presets = settings.Presets.Where(item => item != preset).ToList() };
                var next = updated.Presets.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault();
                updated.Selected = next == null ? null : next.Name;
                updated.Save();
                settings = updated;
                ShowPresets(updated.Selected);
                ResetPreview();
                SetStatus("Deleted preset “" + preset.Name + "”.");
            }
            catch (Exception ex) { ShowError("Preset could not be deleted", ex); }
        }

        private async Task Scan()
        {
            if (operation != null) return;
            var selectedMode = mode;
            int parallelShows = (int)parallelPicker.SelectedItem;
            TierCriteria criteria;
            if (ReadCriteria(selectedMode, out criteria) != null)
            {
                ShowLibrary(true);
                UpdateCriteriaControls();
                return;
            }
            string[] roots;
            try { roots = ReadPaths(); }
            catch (Exception ex) { ShowLibrary(true); ShowError("Check the library locations", ex); return; }
            ResetPreview();
            var current = StartOperation("Checking library locations…");
            try
            {
                await WaitForReviewDockAsync();
                current.Token.ThrowIfCancellationRequested();
                var progress = CreateProgress(current);
                int cached = 0;
                rows = await Task.Run(() =>
                {
                    var cache = selectedMode == SortingMode.Bitrate ? mediaCache.Value : null;
                    int previousHits = cache == null ? 0 : cache.Hits;
                    try { return Organizer.Scan(roots, selectedMode, criteria, cache, parallelShows, current.Token, progress); }
                    finally
                    {
                        if (cache != null)
                        {
                            cached = cache.Hits - previousHits;
                            cache.Save();
                        }
                    }
                });
                foreach (var row in rows) row.PropertyChanged += MoveCheckChanged;
                scannedRoots = roots;
                ShowLibrary(false);
                ShowReviewTab(1);
                SetStatus(cached == 0 ? "Scan complete." : string.Format(CultureInfo.CurrentCulture,
                    "Scan complete. Reused {0:N0} cached episode durations.", cached));
            }
            catch (OperationCanceledException) { SetStatus("Scan canceled."); }
            catch (AggregateException ex) { ShowError("Scan could not finish", ex.Flatten().InnerExceptions[0]); }
            catch (Exception ex) { ShowError("Scan could not finish", ex); }
            finally { FinishOperation(); }
        }

        private async Task Apply()
        {
            if (operation != null || scannedRoots == null || rows == null) return;
            var batch = new MoveBatch(rows);
            if (batch.Count == 0) return;
            if (!ReviewWindows.Confirm(Window, Preview.Confirmation(batch, grid.Items.Cast<Row>()),
                "Apply planned moves", batch.Count == 1 ? "_Apply move" : "_Apply moves")) return;
            var current = StartOperation("Checking the move destinations…");
            try
            {
                await WaitForReviewDockAsync();
                current.Token.ThrowIfCancellationRequested();
                await batch.ApplyAsync(scannedRoots, history, current.Token, CreateProgress(current), done =>
                {
                    Window.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Normal;
                    Window.TaskbarItemInfo.ProgressValue = (double)done / batch.Count;
                    if (done % 10 == 0) UpdateView();
                });
                SetStatus(batch.Summary);
                if (!batch.Canceled && filterPicker.SelectedIndex == 1 && !rows.Any(row => row.CanSelect))
                    filterPicker.SelectedIndex = batch.Failed > 0 ? 2 : 4;
            }
            catch (OperationCanceledException) { SetStatus("Moves canceled."); }
            catch (Exception ex)
            {
                ResetPreview();
                ShowError("Moves could not finish", ex);
            }
            finally { FinishOperation(); }
        }

        private CancellationTokenSource StartOperation(string message)
        {
            operation = new CancellationTokenSource();
            CancelReviewDock();
            Find<Border>("LocationsCard").IsEnabled = false;
            Find<ComboBox>("QuickPreset").IsEnabled = false;
            Find<Grid>("ReviewPane").IsEnabled = false;
            filterPicker.IsEnabled = Find<TextBox>("SearchBox").IsEnabled = false;
            scanButton.IsEnabled = false;
            parallelPicker.IsEnabled = false;
            grid.IsEnabled = false;
            historyButton.IsEnabled = false;
            UpdateMoveControls();
            ShowDetails();
            cancelButton.IsEnabled = true;
            cancelButton.Visibility = Visibility.Visible;
            Find<ProgressBar>("BusyIndicator").Visibility = Visibility.Visible;
            Window.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Indeterminate;
            SetStatus(message);
            return operation;
        }

        private IProgress<string> CreateProgress(CancellationTokenSource current)
        {
            return new Progress<string>(message =>
            {
                if (operation == current && !current.IsCancellationRequested) SetStatus(message);
            });
        }

        private void FinishOperation()
        {
            operation.Dispose();
            operation = null;
            Find<Border>("LocationsCard").IsEnabled = true;
            Find<ComboBox>("QuickPreset").IsEnabled = true;
            Find<Grid>("ReviewPane").IsEnabled = true;
            filterPicker.IsEnabled = Find<TextBox>("SearchBox").IsEnabled = true;
            grid.IsEnabled = true;
            historyButton.IsEnabled = true;
            parallelPicker.IsEnabled = true;
            UpdateCriteriaControls();
            cancelButton.Visibility = Visibility.Collapsed;
            Find<ProgressBar>("BusyIndicator").Visibility = Visibility.Collapsed;
            Window.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None;
            UpdateView();
        }

        private void ResetPreview()
        {
            CancelReviewDock();
            if (rows != null)
                foreach (var row in rows) row.PropertyChanged -= MoveCheckChanged;
            rows = null;
            scannedRoots = null;
            Find<TextBox>("SearchBox").Clear();
            filterPicker.SelectedIndex = 0;
            UpdateView();
        }

        private void UpdateView()
        {
            var selected = grid.SelectedItem as Row;
            var current = rows ?? new List<Row>();
            string query = Find<TextBox>("SearchBox").Text.Trim();
            var view = Preview.Filter(current, query, filterPicker.SelectedIndex);
            var sort = grid.Items.SortDescriptions.ToArray();
            updatingRows = true;
            try
            {
                grid.ItemsSource = view;
                if (sort.Length != 0)
                {
                    grid.Items.SortDescriptions.Clear();
                    foreach (var order in sort) grid.Items.SortDescriptions.Add(order);
                }
                foreach (var column in grid.Columns)
                    foreach (var order in sort)
                        if (column.SortMemberPath == order.PropertyName) column.SortDirection = order.Direction;
                grid.SelectedItem = selected != null && view.Contains(selected) ? selected : grid.Items.Cast<Row>().FirstOrDefault();
            }
            finally { updatingRows = false; }
            Find<Border>("EmptyOverlay").Visibility = view.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("EmptyText").Text = rows == null ? "Scan your library to see where each show belongs."
                : current.Count == 0 ? "No show folders were found in these locations."
                : query.Length > 0 ? "No matches in these results. Press Esc in the search box to clear it."
                : "No shows match this filter.";
            var counts = Preview.FilterCounts(current, query);
            var labels = new[] { "All folders", "Moves", "Review", "Kept", "Moved", "Conflicts" };
            for (int i = 0; i < labels.Length; i++)
            {
                var tab = (ListBoxItem)filterPicker.Items[i];
                tab.Content = labels[i] + "  " + counts[i].ToString("N0");
                tab.Visibility = i == 4 && counts[i] == 0 && !tab.IsSelected ? Visibility.Collapsed : Visibility.Visible;
            }
            UpdateMoveControls();
            ShowDetails();
        }

        private void UpdateMoveControls()
        {
            var moves = rows == null ? new List<Row>() : rows.Where(row => row.CanSelect).ToList();
            int checkedCount = moves.Count(row => row.SelectedForMove);
            var allChecks = (CheckBox)grid.Columns[0].Header;
            allChecks.IsEnabled = moves.Count > 0 && operation == null;
            allChecks.IsChecked = checkedCount == 0 ? false : checkedCount == moves.Count ? true : (bool?)null;
            int hidden = checkedCount - grid.Items.Cast<Row>().Count(r => r.CanSelect && r.SelectedForMove);
            var showHidden = Find<Button>("ShowHidden");
            showHidden.Visibility = hidden > 0 && operation == null ? Visibility.Visible : Visibility.Collapsed;
            showHidden.Content = hidden.ToString("N0") + " hidden";
            summary.Text = checkedCount.ToString("N0") + " checked";
            Find<AccessText>("ApplyLabel").Text = checkedCount == 0 ? "Apply _moves" : string.Format(CultureInfo.CurrentCulture, "Apply {0:N0} _move{1}",
                checkedCount, checkedCount == 1 ? "" : "s");
            AutomationProperties.SetName(applyButton, Find<AccessText>("ApplyLabel").Text.Replace("_", ""));
            applyButton.IsEnabled = checkedCount > 0 && operation == null;
            selectMoves.IsEnabled = checkedCount < moves.Count && operation == null;
            clearMoves.IsEnabled = checkedCount > 0 && operation == null;
            var primary = (Style)Window.FindResource("Primary");
            if (applyButton.IsEnabled)
            {
                applyButton.Style = primary;
                scanButton.ClearValue(FrameworkElement.StyleProperty);
            }
            else
            {
                applyButton.ClearValue(FrameworkElement.StyleProperty);
                scanButton.Style = primary;
            }
        }

        private void CheckMoves(bool check)
        {
            if (rows == null || operation != null) return;
            changingChecks = true;
            foreach (var row in rows.Where(item => item.CanSelect))
                row.SelectedForMove = check;
            changingChecks = false;
            UpdateMoveControls();
        }

        private void MoveCheckChanged(object sender, PropertyChangedEventArgs args)
        {
            if (operation == null && !changingChecks && args.PropertyName == "SelectedForMove") UpdateMoveControls();
        }

        private void ShowFullHistory()
        {
            if (operation != null) return;
            try
            {
                if (new HistoryWindow(Window, history).Show())
                {
                    ResetPreview();
                    SetStatus("Scan again to refresh the library after undo.");
                }
            }
            catch (Exception ex) { ShowError("Could not open move history", ex); }
        }

        private void ExplainSelection()
        {
            var row = grid.SelectedItem as Row;
            TierCriteria criteria;
            if (row != null && operation == null && ReadCriteria(mode, out criteria) == null)
                ReviewWindows.Explain(Window, row, mode, criteria);
        }

        private void CompareSelection()
        {
            ShowReviewTab(2);
        }

        private void AddResultMenu(object sender, DataGridRowEventArgs args)
        {
            var container = args.Row;
            container.MouseDoubleClick -= PreviewConflict;
            container.MouseDoubleClick += PreviewConflict;
            container.ContextMenu = FolderMenu(() => container.Item as Row);
        }

        private void PreviewConflict(object sender, System.Windows.Input.MouseButtonEventArgs args)
        {
            var row = ((DataGridRow)sender).Item as Row;
            if (args.ChangedButton != System.Windows.Input.MouseButton.Left ||
                row == null || !row.HasDuplicateMergeConflict || operation != null) return;
            args.Handled = true;
            grid.SelectedItem = row;
            CompareSelection();
        }

        private void ShowError(string title, Exception ex)
        {
            SetStatus(title + ".");
            ReviewWindows.Prompt(Window, ex.Message, title);
        }
    }
}
