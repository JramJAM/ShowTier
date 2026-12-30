// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using Forms = System.Windows.Forms;
using Microsoft.Win32;

namespace AnimeOrganizer
{
    internal sealed class ThemeManager
    {
        private readonly Window dialog;
        private readonly PaletteLibrary library;
        private readonly Button add, exportAll, dismiss, cancel;
        private readonly TextBlock status, prompt;
        private readonly StackPanel rows, confirm;
        private readonly Func<Window, string, bool, string> pickExport;
        private ColorTheme pending;
        private bool reading;

        internal static string ChooseFile(Window owner)
        {
            var picker = new OpenFileDialog { Title = "Add themes", Filter = "JSON files (*.json)|*.json",
                RestoreDirectory = true };
            return picker.ShowDialog(owner) == true ? picker.FileName : null;
        }

        internal static string ChooseExport(Window owner, string name, bool separate)
        {
            if (separate)
            {
                using (var picker = new Forms.FolderBrowserDialog { Description = "Export light and dark separately" })
                {
                    var handle = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
                    return picker.ShowDialog(new MainWindow.DialogOwner(handle)) == Forms.DialogResult.OK ? picker.SelectedPath : null;
                }
            }
            var save = new SaveFileDialog { Title = "Export to a new JSON file", FileName = name,
                DefaultExt = ".json", Filter = "JSON files (*.json)|*.json", RestoreDirectory = true,
                OverwritePrompt = false };
            return save.ShowDialog(owner) == true ? save.FileName : null;
        }

        internal ThemeManager(Window owner, PaletteLibrary palettes, Func<Window, string> pickFile,
            Func<Window, string, bool, string> pickExport)
        {
            library = palettes;
            this.pickExport = pickExport;
            Grid body;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemeManager.xaml"))
                body = (Grid)XamlReader.Load(stream);
            double scale = (double)owner.FindResource("TextScale");
            dialog = ReviewWindows.Dialog(owner, "Add/remove themes", body, (int)(560 * scale), (int)(560 * scale));
            dialog.MinWidth = 390;
            dialog.MinHeight = 405;
            dialog.FontSize = 14;
            dialog.UseLayoutRounding = true;
            rows = (StackPanel)body.FindName("Rows");
            confirm = (StackPanel)body.FindName("Confirm");
            status = (TextBlock)body.FindName("Status");
            prompt = (TextBlock)body.FindName("Prompt");
            cancel = (Button)body.FindName("Cancel");
            add = (Button)body.FindName("Add");
            exportAll = (Button)body.FindName("ExportAll");
            dismiss = (Button)body.FindName("Dismiss");
            add.Click += async delegate
            {
                var path = pickFile(dialog);
                if (path == null || reading || pending != null) return;
                reading = true;
                add.IsEnabled = exportAll.IsEnabled = rows.IsEnabled = dismiss.IsEnabled = false;
                status.Text = "Reading themes…";
                try { Populate(await library.ImportAsync(path)); }
                catch (Exception ex) { Reset("Could not add themes. " + ex.Message); }
                finally { reading = false; }
            };
            exportAll.Click += delegate { Export(null, false, false); };
            ((Button)body.FindName("Remove")).Click += delegate
            {
                if (pending != null) Populate(library.Remove(pending.Id));
            };
            cancel.Click += delegate { Reset(null); };
            dismiss.Click += delegate { dialog.Close(); };
            dialog.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (pending != null) Reset(null);
                else dialog.Close();
            };
            dialog.Closing += (sender, args) => args.Cancel = reading;
            dialog.Loaded += delegate { add.Focus(); };
            Populate(library.Warning);
        }

        internal void Show() { dialog.ShowDialog(); }

        private void Populate(string message)
        {
            rows.Children.Clear();
            var template = (DataTemplate)rows.FindResource("ThemeRow");
            foreach (var item in library.Themes)
            {
                var row = (FrameworkElement)template.LoadContent();
                var label = item.Name + ", " + item.Mode + " (" + item.Id + ")";
                row.DataContext = new { item.Name, Id = item.Mode + " · " + library.OwnerName(item) + " · " + item.Id,
                    Action = "Remove " + label, ExportAction = "Export " + label };
                ((Button)row.FindName("Request")).Click += delegate
                {
                    pending = item;
                    prompt.Text = "Remove “" + item.Name + "” (" + item.Mode + ") from " + library.OwnerName(item) + "?" +
                        (library.Selected == item ? " This will restore System Default." : "");
                    prompt.ToolTip = prompt.Text;
                    confirm.Visibility = Visibility.Visible;
                    status.Text = "";
                    rows.IsEnabled = add.IsEnabled = exportAll.IsEnabled = false;
                    cancel.Focus();
                };
                var export = (Button)row.FindName("Export");
                if (library.Partner(item) == null) export.Click += delegate { Export(item, false, false); };
                else
                {
                    var menu = new ContextMenu { Resources = dialog.Resources, PlacementTarget = export,
                        Placement = PlacementMode.Bottom };
                    AddCommand(menu, "Export " + item.Mode.ToLowerInvariant() + " only…", () => Export(item, false, false));
                    AddCommand(menu, "Export light and dark together…", () => Export(item, true, false));
                    AddCommand(menu, "Export light and dark separately…", () => Export(item, true, true));
                    export.ContextMenu = menu;
                    export.Click += delegate { menu.IsOpen = true; };
                }
                rows.Children.Add(row);
            }
            Reset(message);
        }

        private static void AddCommand(ContextMenu menu, string label, Action execute)
        {
            var command = new MenuItem { Header = label };
            command.Click += delegate { execute(); };
            menu.Items.Add(command);
        }

        private void Export(ColorTheme item, bool pair, bool separate)
        {
            try
            {
                string name = item == null ? "JAM Themes.json" : library.FileName(item, pair);
                string path = pickExport(dialog, name, separate);
                if (path == null) return;
                if (separate) library.ExportSeparate(path, item);
                else library.Export(path, item, pair);
                status.Text = separate ? "Exported light and dark separately." : pair ? "Exported light and dark together."
                    : item == null ? "Exported collection." : "Exported 1 theme.";
            }
            catch (Exception ex) { status.Text = "Could not export themes. " + ex.Message; }
            status.ToolTip = status.Text;
        }

        private void Reset(string message)
        {
            pending = null;
            confirm.Visibility = Visibility.Collapsed;
            rows.IsEnabled = add.IsEnabled = dismiss.IsEnabled = true;
            exportAll.IsEnabled = rows.Children.Count > 0;
            status.Text = message ?? (rows.Children.Count == 0 ? "No themes added yet." : "");
            status.ToolTip = status.Text;
            if (dialog.IsLoaded) add.Focus();
        }
    }
}
