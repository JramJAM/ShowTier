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

        private static void Respond(string title, ResponseType response, System.Action<Dialog> inspect = null)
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
                appearance.Test();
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
