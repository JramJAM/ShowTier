// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Gtk;

namespace AnimeOrganizer
{
    internal sealed partial class LinuxAppearance
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("GTK appearance: " + message);
        }

        internal async Task Test()
        {
            string preference = Path.Combine(LocalData.Root, "appearance.json");
            string personal = Path.Combine(LocalData.Root, "User Themes.json");
            string defaults = Path.Combine(AppContext.BaseDirectory, "assets", "JAM Themes.json");
            string work = Path.GetDirectoryName(Environment.GetEnvironmentVariable("SHOWTIER_TEST_HOME"));
            Require(defaults.StartsWith(Path.Combine(work, "gui", "bin") + "/", StringComparison.Ordinal) &&
                !File.Exists(personal), "disposable test build and fresh personal library");
            var original = library.Themes;
            Require(original.Length == 26 && original.All(t => library.Partner(t) != null) &&
                library.Warning == null && library.Selected == null && library.DarkMode == null, "defaults");
            Require(gallery.CanFocus && toggle.CanFocus && gallery.Accessible.Name == "Color themes" &&
                toggle.TooltipText.Contains("Shift-click"), "toolbar controls");
            // Only exercise actual GSettings writes with the process-local memory
            // backend selected by the isolated test runner. Never touch the desktop.
            if (Environment.GetEnvironmentVariable("GSETTINGS_BACKEND") == "memory" && scheme != null)
            {
                try
                {
                    scheme.SetString("color-scheme", "prefer-dark");
                    Require(IsDark() && provider != null && toggle.Accessible.Name.Contains("Dark"), "live dark desktop");
                    scheme.SetString("color-scheme", "prefer-light");
                    Require(!IsDark() && toggle.Accessible.Name.Contains("Light"), "live light desktop");
                    if (accessibility != null)
                    {
                        accessibility.SetBoolean("high-contrast", true);
                        Require(contrast && provider == null && fade == null, "live contrast");
                    }
                }
                finally
                {
                    accessibility?.Reset("high-contrast");
                    scheme.Reset("color-scheme");
                }
                Require(!contrast && library.DarkMode == null, "desktop preference restore");
            }
            var picker = new Picker(this);
            Exception failure = null;
            GLib.Timeout.Add(175, delegate {
                try
                {
                    var cards = picker.Cards;
                    Require(cards.Count == 14 && cards[0].Button.Active && cards[0].Preview == null &&
                        cards[1].Preview.Current.Name == "Apple" && cards.Skip(1).All(c =>
                            c.Preview.Current.Dark == IsDark() && c.Variant.CanFocus && c.Button.CanFocus),
                        "pinned System Default, order, mode and focus");
                    var first = cards[1];
                    var initial = first.Preview.Current;
                    first.Variant.GrabFocus();
                    Require(!picker.Key(Gdk.Key.space), "variant button keeps Space");
                    first.Variant.Click();
                    Require(initial == first.Preview.Alternate && library.Selected == null &&
                        cards[0].Button.Active && first.Variant.Accessible.Name == first.Preview.ToggleHelp, "preview only");
                    RefreshAppearance();
                    Require(initial == first.Preview.Alternate, "same-mode update keeps preview");
                    first.Button.GrabFocus();
                    Require(picker.Key(Gdk.Key.Return) && first.Button.Active && first.Check.Text == "✓" &&
                        provider != null && library.Selected == first.Preview.Current &&
                        cards.Skip(1).All(c => c.Preview.Current.Dark == IsDark()), "apply and follow mode");
                    var selected = library.Selected;
                    first.Variant.Click();
                    Require(!first.Button.Active && first.Check.Text == "" && library.Selected == selected &&
                        picker.Status.Text.Contains(library.SelectionLabel), "preview retains selection in footer");
                    first.Button.Click();
                    Require(library.Selected == initial && first.Button.Active &&
                        new PaletteLibrary(preference).Selected?.Id == initial.Id, "pointer selection restored on reopen");
                    toggle.Click();
                    Require(library.Selected == selected && first.Preview.Current == selected && first.Button.Active,
                        "paired toolbar switch");
                    Apply("HighContrast");
                    Require(provider == null && fade == null && !first.Artwork.Visible &&
                        library.Selected == selected && picker.Status.Text.Contains("High contrast"), "contrast override");
                    Apply("Adwaita");
                    Require(provider != null && first.Artwork.Visible && library.Selected == selected, "contrast restore");
                    picker.Arrange(450);
                    Require(picker.Columns == 1 && picker.Key(Gdk.Key.Down) && cards[2].Button.Active,
                        "narrow keyboard navigation");
                    picker.Arrange(1100);
                    Require(picker.Columns > 1 && picker.Key(Gdk.Key.End) && cards[^1].Button.Active &&
                        picker.Key(Gdk.Key.Home) && cards[0].Button.Active, "Home and End navigation");
                    ShowTierWindow.Respond("Add/remove themes", ResponseType.Close, dialog => {
                        Require(dialog.Modal && dialog.TransientFor == picker.Dialog, "manager owner");
                    });
                    picker.Manage.Click();
                    Require(picker.Dialog.Focus == picker.Manage, "restore focus after manager");
                }
                catch (Exception ex) { failure = ex; }
                finally { picker.Key(Gdk.Key.Escape); }
                return false;
            });
            picker.Show();
            if (failure != null) throw failure;
            Require(!Shade.Visible, "modal shade dismissal");
            bool dark = IsDark();
            toggle.Click();
            Require(IsDark() != dark && library.DarkMode == !dark, "manual mode");
            toggle.Click();
            Require(IsDark() == dark && library.DarkMode == dark, "other manual mode");
            Switch(true);
            Require(library.DarkMode == null && library.Selected == null, "reset");

            var item = library.Themes[0];
            string copy = Path.Combine(LocalData.Root, "test-theme.json");
            library.Export(copy, item);
            var exported = File.ReadAllBytes(copy);
            library.Select(item.Id);
            var manager = new Manager(owner, library);
            try
            {
                manager.Dialog.ShowAll();
                await manager.Import(copy);
                Require(!File.Exists(personal) && manager.Status.Text.Contains("Skipped"),
                    "importing an identical default does not create a personal file");
                var row = (Box)manager.Rows.Children[0];
                var remove = row.Children.OfType<Button>().Single(b => b.Label == "Remove…");
                var export = row.Children.OfType<MenuButton>().Single();
                Require(manager.Rows.Children.Length == 26 && manager.Add.CanFocus && manager.ExportAll.CanFocus &&
                    remove.Accessible.Name.Contains(item.Id) && export.CanFocus && export.Popup.Children.Length == 3,
                    "separate variants, accessible remove and export commands");
                ShowTierWindow.Respond("Remove theme", ResponseType.Cancel);
                remove.Click();
                Require(library.Selected?.Id == item.Id && library.Themes.Length == 26, "cancel removal");
                ShowTierWindow.Respond("Remove theme", ResponseType.Accept);
                remove.Click();
                var reopened = new PaletteLibrary(preference);
                Require(library.Selected == null && reopened.Selected == null && reopened.DarkMode == null &&
                    reopened.Themes.Length == 25 && !File.Exists(personal) &&
                    reopened.CreatePreviews(false).Count(c => c.Alternate == null) == 1,
                    "selected removal restores System Default and leaves unpaired partner");
                var edited = File.ReadAllBytes(defaults);
                var remaining = library.Themes.Single(t => t.Id == item.PairedThemeId);
                library.Select(remaining.Id);
                toggle.Click();
                Require(library.Selected == null && library.DarkMode == !remaining.Dark, "unpaired toolbar fallback");
                Switch(true);
                await manager.Import(copy);
                Require(manager.Rows.Children.Length == 26 && new PaletteLibrary(preference).Themes.Length == 26 &&
                    library.Partner(remaining)?.Id == item.Id && File.Exists(personal) &&
                    File.ReadAllBytes(defaults).SequenceEqual(edited), "reimport creates a cross-file pair without editing defaults");
                await manager.Import(copy);
                Require(library.Themes.Length == 26 && manager.Status.Text.Contains("Skipped") &&
                    File.ReadAllBytes(copy).SequenceEqual(exported), "duplicate import and unchanged source");
            }
            finally { Widgets.CloseDialog(manager.Dialog); }
            library.Select(item.Id);
            File.Move(defaults, defaults + ".disabled");
            try
            {
                var personalPicker = new Picker(this);
                try
                {
                    Require(personalPicker.Cards.Count == 2 && library.Selected?.Id == item.Id &&
                        personalPicker.Cards[1].Button.Active && !File.Exists(defaults),
                        "picker reload keeps active personal theme with defaults missing");
                }
                finally { Widgets.CloseDialog(personalPicker.Dialog); }
            }
            finally { File.Move(defaults + ".disabled", defaults); }
            var restored = new Picker(this);
            try
            {
                Require(restored.Cards.Count == 14 && library.Selected?.Id == item.Id &&
                    library.Partner(library.Selected)?.Id == item.PairedThemeId, "picker reload restores cross-file pair");
            }
            finally { Widgets.CloseDialog(restored.Dialog); }
            Switch(true);
            await Task.Delay(280);
            Require(fade == null, "transition cleanup");
        }
    }

    // Built only into the isolated test process. Use GTK signals on the real
    // windows without changing desktop settings or sending system input.
    internal sealed partial class ShowTierWindow
    {
        [DllImport("libgobject-2.0.so.0")]
        private static extern IntPtr g_type_name_from_instance(IntPtr instance);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Respond(string title, ResponseType response, System.Action<Dialog> inspect = null)
        {
            GLib.Timeout.Add(100, delegate {
                var dialog = Gtk.Window.ListToplevels().OfType<Dialog>().FirstOrDefault(d => d.Title == title && d.Visible);
                if (dialog == null) return true;
                try { inspect?.Invoke(dialog); }
                catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; response = ResponseType.Cancel; }
                dialog.Respond(response);
                return false;
            });
        }

        private void CheckLicense()
        {
            const Gdk.ModifierType shift = Gdk.ModifierType.ShiftMask;
            const Gdk.ModifierType held = shift | Gdk.ModifierType.Button1Mask;
            Require(ShiftOnly(shift, false) && ShiftOnly(held, true) && !ShiftOnly(shift, true)
                && !ShiftOnly(held | Gdk.ModifierType.ControlMask, true)
                && !ShiftOnly(held | Gdk.ModifierType.Button3Mask, true), "Mouse modifier filtering");
            const string title = "JAM ShowTier License";
            Respond(title, ResponseType.Close, dialog => {
                Require(dialog.TransientFor == Window && dialog.Modal && dialog.Resizable &&
                    dialog.DestroyWithParent && dialog.WindowPosition == WindowPosition.CenterOnParent &&
                    dialog.WidthRequest == 380 && dialog.HeightRequest == 300 &&
                    dialog.GetWidgetForResponse((int)ResponseType.Close) is Button, "License window");
                var labels = dialog.ContentArea.Children.OfType<Label>().Select(label => label.Text);
                Require(labels.Contains("MIT + Commons Clause") && labels.Any(s =>
                    s.Contains("app/GtkSharp.LICENSE") && s.Contains("app/GtkSharp.NOTICE")), "License notices");
                var scroll = dialog.ContentArea.Children.OfType<ScrolledWindow>().Single();
                var view = (TextView)scroll.Child;
                Require(!view.Editable && view.WrapMode == WrapMode.WordChar && scroll.Vadjustment.Value == 0 &&
                    view.Buffer.Text == File.ReadAllText(Environment.GetEnvironmentVariable("SHOWTIER_TEST_LICENSE")),
                    "License text and initial scroll position");
                view.Buffer.SelectRange(view.Buffer.StartIter, view.Buffer.EndIter);
                Require(view.Buffer.HasSelection, "License text selection");
                ShowLicense();
                Require(Gtk.Window.ListToplevels().Count(w => w.Visible && w.Title == title) == 1, "Single license dialog");
            });
            ShowLicense();
            Require(!showingLicense && !Gtk.Window.ListToplevels().Any(w => w.Visible && w.Title == title),
                "License dismissal");
        }

        private void CheckScanStripes()
        {
            if (!appearance.ScanStripe(table.StyleContext).HasValue) return;
            using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, table.AllocatedWidth, table.AllocatedHeight);
            using var context = new Cairo.Context(image);
            table.Draw(context);
            image.Flush();
            int Pixel(int row, int column)
            {
                using var path = new TreePath(new[] { row });
                var area = table.GetBackgroundArea(path, table.Columns[column]);
                table.ConvertBinWindowToWidgetCoords(area.X + 1, area.Y + 4, out int x, out int y);
                Require(x >= 0 && x < image.Width && y >= 0 && y < image.Height, "Scan test pixel visible");
                return Marshal.ReadInt32(image.DataPtr, y * image.Stride + 4 * x);
            }
            // The first row is selected. The others include both checked moves and blank checkboxes.
            Require(Pixel(1, 0) == Pixel(3, 0) && Pixel(2, 0) == Pixel(4, 0) &&
                Pixel(1, 0) != Pixel(2, 0) && Pixel(3, 0) == Pixel(3, 2), "Alternating scan row backgrounds");
        }

        internal async void RunChecks()
        {
            try
            {
                var test = Environment.GetEnvironmentVariable("SHOWTIER_TEST_HOME");
                Require(!string.IsNullOrEmpty(test) && LocalData.Root == Path.Combine(test, "config", "jam-video-library-sorter")
                    && !File.Exists(Settings.FilePath) && !Directory.Exists(Path.Combine(LocalData.Root, "MoveHistory")),
                    "Use the isolated Linux test script.");
                await Task.Delay(150);
                Require(Window.IsMapped && Window.IsRealized && scan.CanFocus && search.CanFocus && table.CanFocus,
                    "Window and focus targets");
                var backend = Marshal.PtrToStringUTF8(g_type_name_from_instance(Window.Display.Handle));
                Console.WriteLine("GTK display type: " + backend);
                switch (Environment.GetEnvironmentVariable("GDK_BACKEND"))
                {
                    case "wayland": Require(backend == "GdkWaylandDisplay", "Expected native Wayland"); break;
                    case "x11": Require(backend == "GdkX11Display", "Expected X11"); break;
                }
                CheckLicense();
                // Exercise GtkSharp cleanup while the main window is still active.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(120);
                await appearance.Test();
                for (int i = 0; i < paths.Length; i++)
                    paths[i].Text = Directory.CreateDirectory(Path.Combine(test, "Synthetic é", Organizer.SourceNames[i])).FullName;
                void Episode(int i, string name)
                {
                    var folder = Directory.CreateDirectory(Path.Combine(paths[i].Text, name)).FullName;
                    File.WriteAllText(Path.Combine(folder, "01.mkv"), "fixture");
                }
                Episode(0, "Twin");
                Episode(1, "Twin");
                Episode(3, "Plan A");
                Episode(3, "Plan B");
                Directory.CreateDirectory(Path.Combine(paths[2].Text, "Empty"));
                limits[0].Text = "bad";
                Require(!scan.Sensitive && validation.Visible, "Limit validation");
                limits[0].Text = "4";
                mode.Active = 1;
                limits[0].Text = "45";
                mode.Active = 0;
                Require(limits[0].Text == "4" && scan.Sensitive, "Mode-specific limits");
                Respond("Save library preset", ResponseType.Ok, dialog => {
                    dialog.ContentArea.Children.OfType<Gtk.Entry>().Single().Text = "Synthetic";
                });
                save.Click();
                var preset = Settings.Load().Presets.Single(p => p.Name == "Synthetic");
                Require(preset.BitrateCriteria.GigasOver == 45000000 && preset.Paths.Length == 4, "Saved preset");
                panel.Active = false;
                await Scan();
                Require(rows.Count == 5 && store.IterNChildren() == 5 && filters[5].Label.Contains("2") && apply.Sensitive, "Initial scan");
                await Task.Delay(150);
                CheckScanStripes();
                Require(!noteColumn.Visible && noteColumn.SortColumnId == 12, "Optional sortable notes");
                Require(dock.Visible && decision.Visible && !settingsPane.Visible && previous.Sensitive, "Decision dock");
                var emptyRow = rows.Single(r => r.IsEmptyFolder);
                store.SetSortColumnId(3, SortType.Descending);
                Require(Shortcut(Gdk.Key.F8, 0) && Selected.HasDuplicateMergeConflict, "Next review in display order");
                Require(Shortcut(Gdk.Key.F8, Gdk.ModifierType.ShiftMask) && Selected == emptyRow, "Previous review wraps");
                store.SetSortColumnId(3, SortType.Ascending);
                destinations[1].Click();
                Require(emptyRow.IsManualMove && emptyRow.SelectedForMove && restoreOverride.Visible, "Manual review override");
                restoreOverride.Click();
                Require(!emptyRow.IsManualMove && !emptyRow.SelectedForMove && emptyRow.Status == "Review", "Restore decision");
                Navigate(1);
                Require(Selected.HasDuplicateFolder && plotted.Length == 1 && merge.Visible, "Episode chart and duplicate details");
                await Task.Delay(250);
                if (Environment.GetEnvironmentVariable("SHOWTIER_TEST_CAPTURE") == "1")
                {
                    using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, Window.AllocatedWidth, Window.AllocatedHeight);
                    using var context = new Cairo.Context(image);
                    Window.Draw(context);
                    image.WriteToPng(Path.Combine(test, "preview.png"));
                }
                filters[Preview.ConflictFilter].Click();
                Require(store.IterNChildren() == 2 && Selected.HasDuplicateMergeConflict, "Merge conflicts");
                merge.Click();
                Require(activePage == 1 && comparison.Visible, "Open merge preview");
                while (comparing != null) await Task.Delay(20);
                Require(paired.Model.IterNChildren() == 1 && comparisonInfo.Text.Contains("Identical"), "Read-only merge preview");
                Respond("Preview duplicate merge", ResponseType.Close);
                Compare();
                filters[0].Click();
                search.Text = "Plan A";
                Require(store.IterNChildren() == 1 && Selected.Show == "Plan A", "Search");
                while (comparing != null) await Task.Delay(20);
                Require(comparison.Visible && !paired.Columns[3].Visible && paired.Model.IterNChildren() == 1,
                    "Side by side comparisons");
                Require(Shortcut(Gdk.Key.Key_1, 0) && decision.Visible, "Decision shortcut");
                SetDockVisible(false);
                Require(!dock.Visible && showDock.Visible, "Hide dock");
                showDock.Click();
                Require(dock.Visible && !showDock.Visible, "Show dock");
                Respond("Scan decision", ResponseType.Close);
                Explain();
                Respond("Compare show folders", ResponseType.Close);
                Compare();
                clear.Click();
                Require(!apply.Sensitive, "Clear all moves");
                selectAll.Click();
                Require(rows.Count(r => r.SelectedForMove) == 2 && hidden.Visible && hidden.Label == "1 hidden", "Select hidden moves");
                Respond("Apply planned moves", ResponseType.No);
                await Apply();
                Require(history.Load().Count == 0, "Declined move");
                Respond("Apply planned moves", ResponseType.Yes);
                await Apply();
                Require(history.Load().Count == 2 && rows.Count(r => r.Status == "Moved") == 2 &&
                    status.Text.Contains("2 moved") && !apply.Sensitive, "Apply checked moves");
                OpenDock(2);
                while (recordInfo.Text == "Reading move history…") await Task.Delay(20);
                Require(recordsPage.Visible && undo.Sensitive && undoBatch.Sensitive && SelectedBatch().Length == 2, "History dock");
                Respond("Move history", ResponseType.Close);
                await History();
                Respond("Undo moves", ResponseType.Yes);
                undoBatch.Click();
                while (operation != null || recordInfo.Text == "Reading move history…") await Task.Delay(20);
                Require(history.Load().All(r => r.State == MoveState.Undone) && roots == null &&
                    Directory.GetDirectories(paths[3].Text).Length == 2, "Undo batch");
                var scanning = Scan();
                Cancel();
                await scanning;
                Require(operation == null && scan.Sensitive, "Cancel and re-enable scan");
                Console.WriteLine("GTK window, themes, presets, scan, search, review, confirmations, moves and batch undo passed.");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Environment.ExitCode = 1;
            }
            finally { Window.Destroy(); }
        }
    }
}
