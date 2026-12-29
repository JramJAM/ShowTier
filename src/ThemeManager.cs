// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Microsoft.Win32;

namespace AnimeOrganizer
{
    internal sealed class ThemeManager
    {
        private readonly Window dialog;
        private readonly ListBox list;
        private readonly Button add, remove, save;
        private readonly TextBlock empty, changes;
        private readonly List<ColorTheme> original;
        private readonly List<ColorTheme> draft;
        private readonly ColorTheme active;

        internal static string[] ChooseFiles(Window owner)
        {
            var picker = new OpenFileDialog { Title = "Add themes or collections",
                Filter = "JSON themes (*.json)|*.json", Multiselect = true, RestoreDirectory = true };
            return picker.ShowDialog(owner) == true ? picker.FileNames : null;
        }

        internal ThemeManager(Window owner, List<ColorTheme> themes, ColorTheme selected, string path,
            Func<Window, string[]> pickFiles)
        {
            original = themes;
            draft = themes.Skip(1).ToList();
            active = selected;
            Grid body;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemeManager.xaml"))
                body = (Grid)XamlReader.Load(stream);
            double scale = (double)owner.FindResource("TextScale");
            dialog = ReviewWindows.Dialog(owner, "Add/remove themes", body, (int)(540 * scale), (int)(410 * scale));
            dialog.MinWidth = 430;
            dialog.MinHeight = 400;
            list = (ListBox)body.FindName("CustomThemes");
            add = (Button)body.FindName("AddThemes");
            remove = (Button)body.FindName("RemoveThemes");
            save = (Button)body.FindName("SaveChanges");
            empty = (TextBlock)body.FindName("EmptyList");
            changes = (TextBlock)body.FindName("Changes");
            list.ItemsSource = draft;
            list.SelectionChanged += delegate { remove.IsEnabled = list.SelectedItems.Count > 0; };
            add.Click += async delegate
            {
                var files = pickFiles(dialog);
                if (files != null) await Import(files);
            };
            remove.Click += delegate
            {
                var selectedItems = new HashSet<ColorTheme>(list.SelectedItems.Cast<ColorTheme>());
                draft.RemoveAll(selectedItems.Contains);
                Refresh("Removed " + selectedItems.Count + ". ");
            };
            save.Click += delegate
            {
                try { ColorTheme.Save(path, draft); }
                catch (Exception ex)
                {
                    ReviewWindows.Prompt(dialog, "Your changes could not be saved. " + ex.Message, "Save themes");
                    return;
                }
                dialog.DialogResult = true;
            };
            dialog.Loaded += delegate { add.Focus(); };
            Refresh("");
        }

        internal List<ColorTheme> Show()
        {
            if (dialog.ShowDialog() != true) return original;
            draft.Insert(0, ColorTheme.SystemDefault);
            return draft;
        }

        private void Refresh(string message)
        {
            list.UnselectAll();
            list.Items.Refresh();
            empty.Visibility = draft.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            save.IsEnabled = !draft.SequenceEqual(original.Skip(1));
            changes.Text = message + (active != null && !draft.Any(t => t.Id == active.Id)
                ? "Saving will switch to System Default." : draft.Count + (draft.Count == 1 ? " imported theme" : " imported themes"));
        }

        private async Task Import(string[] paths)
        {
            add.IsEnabled = list.IsEnabled = remove.IsEnabled = save.IsEnabled = false;
            changes.Text = "Reading themes...";
            string message;
            try
            {
                var incoming = await Task.Run(() => paths.SelectMany(ColorTheme.Read).ToList());
                if (!dialog.IsVisible) return;
                var ids = new HashSet<string>(draft.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
                int count = draft.Count;
                draft.AddRange(incoming.Where(t => ids.Add(t.Id)));
                int added = draft.Count - count;
                message = incoming.Count == 0 ? "No themes in this collection. " : "Added " + added + ". ";
                if (added < incoming.Count)
                    message += "Skipped " + (incoming.Count - added) + " duplicate IDs. Remove existing themes first to replace them. ";
            }
            catch (Exception ex)
            {
                message = "No files added. " + ex.Message + " ";
            }
            finally
            {
                add.IsEnabled = list.IsEnabled = true;
            }
            Refresh(message);
            if (draft.Count > 0) list.ScrollIntoView(draft.Last());
        }
    }
}
