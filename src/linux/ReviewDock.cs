// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Linq;
using Gtk;
using static AnimeOrganizer.Widgets;

namespace AnimeOrganizer
{
    internal sealed partial class ShowTierWindow
    {
        private readonly ToggleButton[] pages = new ToggleButton[3];
        private readonly Box decision = Stack(0), comparison = Stack(0), recordsPage = Stack(0);
        private readonly Label decisionTitle = Heading(""), decisionState = Heading(""), folder = Text("");
        private readonly Label reasonTitle = Text("", true), reason = Text("", true), episodes = Heading("");
        private readonly Label queue = Text(""), noSelection = Text("Select a folder for details.", true);
        private readonly Box overrides = Stack(), breakdown = Stack(9);
        private readonly Button[] destinations = new Button[3];
        private Button previous, next, actions, restoreOverride, merge;
        private int activePage;
        private bool switching;

        private void ConfigureDock()
        {
            var tabs = Bar();
            tabs.Spacing = 0;
            tabs.MarginStart = tabs.MarginEnd = 5;
            string[] names = { "Decision", "Compare", "History" };
            for (int i = 0; i < pages.Length; i++)
            {
                int index = i;
                pages[i] = Tab($"{names[i]}  {i+1}", () => { if (!switching) OpenDock(index); });
                pages[i].TooltipText = names[i] + " (" + (i + 1) + ")";
                tabs.PackStart(pages[i], false, false, 0);
            }
            tabs.PackEnd(Icon("sidebar-show-right-symbolic", "Hide review tools", () => SetDockVisible(false)), false, false, 0);
            dock.PackStart(tabs, false, false, 0);
            dock.PackStart(new Separator(Orientation.Horizontal), false, false, 0);
            noSelection.Margin = 14;
            dock.PackStart(noSelection, false, false, 0);
            dock.PackStart(decision, true, true, 0);
            dock.PackStart(comparison, true, true, 0);
            dock.PackStart(recordsPage, true, true, 0);
            ConfigureDecision();
            ConfigureComparison();
            ConfigureHistory();
        }

        private void SetDockVisible(bool visible)
        {
            if (!visible) CancelComparison();
            dock.Visible = visible;
            showDock.Visible = !visible;
            if (!visible) return;
            if (compact && panel.Active) panel.Active = false;
            switching = true;
            for (int i = 0; i < pages.Length; i++) pages[i].Active = activePage == i;
            switching = false;
            SelectionChanged();
            if (activePage == 2 && operation == null) TrackRead(LoadHistory());
        }

        private void OpenDock(int index)
        {
            activePage = index;
            SetDockVisible(true);
        }

        private void ConfigureDecision()
        {
            var content = Stack(12);
            content.Margin = 14;
            var identity = Line();
            decisionTitle.StyleContext.AddClass("title");
            decisionTitle.Ellipsize = Pango.EllipsizeMode.End;
            identity.PackStart(decisionTitle, true, true, 0);
            identity.PackEnd(decisionState, false, false, 0);
            content.PackStart(identity, false, false, 0);
            var location = Line(4);
            folder.Ellipsize = Pango.EllipsizeMode.Middle;
            folder.Selectable = true;
            folder.StyleContext.AddClass("caption");
            location.PackStart(Image.NewFromIconName("folder-symbolic", IconSize.Menu), false, false, 0);
            location.PackStart(folder, true, true, 0);
            location.PackEnd(Icon("document-open-symbolic", "Open folder", () => OpenFolder(Selected)), false, false, 0);
            content.PackStart(location, false, false, 0);
            content.PackStart(new Separator(Orientation.Horizontal), false, false, 0);
            content.PackStart(reasonTitle, false, false, 0);
            reason.Selectable = true;
            content.PackStart(reason, false, false, 0);
            content.PackStart(new Separator(Orientation.Horizontal), false, false, 0);
            var explain = Line();
            episodes.StyleContext.AddClass("strong");
            var link = Command("_Explain decision  ›", Explain);
            link.StyleContext.AddClass("link");
            link.Relief = ReliefStyle.None;
            explain.PackStart(episodes, true, true, 0);
            explain.PackEnd(link, false, false, 0);
            content.PackStart(explain, false, false, 0);
            ConfigureChart();
            content.PackStart(breakdown, false, false, 0);
            overrides.PackStart(new Separator(Orientation.Horizontal), false, false, 0);
            var caption = Line();
            caption.PackStart(Heading("Override decision"), true, true, 0);
            caption.PackEnd(Text("This scan only"), false, false, 0);
            overrides.PackStart(caption, false, false, 0);
            var choices = Line();
            choices.Homogeneous = true;
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                destinations[i] = Command(Organizer.Tiers[i], () => Plan(Selected, index));
                choices.PackStart(destinations[i], true, true, 0);
            }
            overrides.PackStart(choices, false, false, 0);
            restoreOverride = Command("Restore Review decision", () => Plan(Selected, -1));
            overrides.PackStart(restoreOverride, false, false, 0);
            merge = Command("Preview merge", () => OpenDock(1));
            overrides.PackStart(merge, false, false, 0);
            content.PackStart(overrides, false, false, 0);
            decision.PackStart(Scroll(content), true, true, 0);
            var nav = Bar();
            nav.Spacing = 1;
            previous = Icon("go-previous-symbolic", "Previous review (Shift+F8)", () => Navigate(-1));
            next = Icon("go-next-symbolic", "Next review (F8)", () => Navigate(1));
            actions = Command("Folder _actions  ▾", () => FolderActions(actions));
            queue.StyleContext.AddClass("caption");
            queue.Ellipsize = Pango.EllipsizeMode.End;
            nav.PackStart(previous, false, false, 0);
            nav.PackStart(queue, false, false, 0);
            nav.PackStart(next, false, false, 0);
            nav.PackEnd(actions, false, false, 0);
            decision.PackEnd(nav, false, false, 0);
        }

        private void SelectionChanged()
        {
            var row = Selected;
            decision.Visible = activePage == 0 && row != null;
            comparison.Visible = activePage == 1 && row != null;
            noSelection.Visible = activePage != 2 && row == null;
            recordsPage.Visible = activePage == 2;
            if (!dock.Visible || !comparison.Visible) CancelComparison();
            if (!dock.Visible || row == null || activePage == 2) return;
            if (activePage == 1) { ShowComparison(row); return; }
            decisionTitle.Text = decisionTitle.TooltipText = row.Show;
            decisionState.Text = DecisionLabel(row);
            foreach (var label in new[] { decisionState, reasonTitle })
            {
                if (Preview.NeedsReview(row)) label.StyleContext.AddClass("attention");
                else label.StyleContext.RemoveClass("attention");
            }
            folder.Text = folder.TooltipText = row.FolderPath;
            reasonTitle.Markup = "<b>" + GLib.Markup.EscapeText(row.Note ?? row.Decision) + "</b>";
            reason.Text = row.Detail;
            reason.Visible = row.Note != row.Detail;
            episodes.Text = $"{row.Episodes:N0} main episode" + (row.Episodes == 1 ? "" : "s");
            UpdateChart(row);
            overrides.Visible = row.CanOverride;
            restoreOverride.Visible = row.IsManualMove;
            merge.Visible = row.HasDuplicateMergeConflict;
            for (int i = 0; i < 3; i++)
                destinations[i].Sensitive = row.Snapshot != null && row.Current != Organizer.Tiers[i] &&
                    (!row.IsManualMove || row.Destination != Organizer.Tiers[i]);
            UpdateQueue();
        }

        private List<Row> DisplayOrder()
        {
            var ordered = new List<Row>();
            if (store.GetIterFirst(out var iter))
                do { ordered.Add(rows[(int)store.GetValue(iter, 0)]); } while (store.IterNext(ref iter));
            return ordered;
        }

        private void UpdateQueue()
        {
            var reviews = DisplayOrder().Where(Preview.NeedsReview).ToList();
            int at = reviews.IndexOf(Selected);
            queue.Text = queue.TooltipText = at < 0 ? $"{reviews.Count:N0} to review" : $"Review {at + 1:N0} of {reviews.Count:N0}";
            previous.Sensitive = next.Sensitive = reviews.Count > 1 || reviews.Count == 1 && at < 0;
        }

        private void Navigate(int direction)
        {
            var ordered = DisplayOrder();
            var row = Preview.NextReview(ordered, Selected, direction);
            if (row == null) { status.Text = "No reviews in this view."; return; }
            using var path = new TreePath(new[] { ordered.IndexOf(row) });
            table.SetCursor(path, table.Columns[1], false);
            table.ScrollToCell(path, null, false, 0, 0);
            OpenDock(0);
            table.GrabFocus();
        }

        [GLib.ConnectBefore]
        private void OnShortcut(object sender, KeyPressEventArgs e)
        {
            if (operation != null) return;
            var state = e.Event.State & (Gdk.ModifierType.ShiftMask | Gdk.ModifierType.ControlMask | Gdk.ModifierType.Mod1Mask);
            if (Shortcut(e.Event.Key, state)) e.RetVal = true;
        }

        private bool Shortcut(Gdk.Key key, Gdk.ModifierType state)
        {
            const Gdk.ModifierType shift = Gdk.ModifierType.ShiftMask;
            const Gdk.ModifierType ctrl = Gdk.ModifierType.ControlMask;
            if (state == Gdk.ModifierType.Mod1Mask)
            {
                switch (key)
                {
                    case Gdk.Key.p: presets.GrabFocus(); break;
                    case Gdk.Key.l: panel.Active = !panel.Active; break;
                    case Gdk.Key.s: _ = Scan(); break;
                    case Gdk.Key.g: panel.Active = true; paths[3].GrabFocus(); break;
                    case Gdk.Key.t: panel.Active = true; mode.GrabFocus(); break;
                    case Gdk.Key.o: filters[activeFilter].GrabFocus(); break;
                    case Gdk.Key.h: OpenDock(2); break;
                    case Gdk.Key.e: Explain(); break;
                    case Gdk.Key.c: case Gdk.Key.f: OpenDock(1); break;
                    case Gdk.Key.a: FolderActions(table); break;
                    case Gdk.Key.m: _ = Apply(); break;
                    default: return false;
                }
                return true;
            }
            bool typing = Window.Focus is Gtk.Entry or ComboBox;
            if (key == Gdk.Key.Escape && search.Text.Length > 0) { search.Text = ""; table.GrabFocus(); }
            else if (key == Gdk.Key.f && state == ctrl || key == Gdk.Key.slash && !typing && state == 0)
            { search.GrabFocus(); search.SelectRegion(0, -1); }
            else if (key == Gdk.Key.F5 && state == 0) _ = Scan();
            else if (key == Gdk.Key.F1 && state == 0) Help();
            else if (key == Gdk.Key.F8 && (state == 0 || state == shift)) Navigate(state == shift ? -1 : 1);
            else if (typing) return false;
            else if (key is Gdk.Key.Return or Gdk.Key.KP_Enter && state == ctrl) _ = Apply();
            else if (key is >= Gdk.Key.Key_1 and <= Gdk.Key.Key_3 && state == 0) OpenDock(key - Gdk.Key.Key_1);
            else if (key == Gdk.Key.space && state == 0 && Window.Focus == table && table.Selection.GetSelected(out var iter))
                ToggleMove(iter);
            else return false;
            return true;
        }

        private void Help()
        {
            var dialog = Sheet(Window, "Keyboard shortcuts and help", 510, 480);
            var list = Table("Keyboard shortcuts", "Shortcut", "Action");
            var model = (ListStore)list.Model;
            model.AppendValues("Alt+P / Alt+L", "Preset / library settings");
            model.AppendValues("Alt+T / Alt+G", "Sorting mode / Staging folder");
            model.AppendValues("F5 / Alt+S", "Scan library");
            model.AppendValues("Ctrl+F or /", "Find shows. Escape clears the search.");
            model.AppendValues("Alt+O", "Focus the active filter");
            model.AppendValues("↑ / ↓ / Home / End", "Select a folder in the preview");
            model.AppendValues("1 / 2 / 3", "Decision / Compare / History");
            model.AppendValues("F8 / Shift+F8", "Next / previous review in this view");
            model.AppendValues("Space", "Check or clear the selected move");
            model.AppendValues("Enter / Alt+E", "Explain decision or inspect a conflict");
            model.AppendValues("Alt+C / Alt+F", "Compare folders or preview a merge");
            model.AppendValues("Shift+F10 / Alt+A", "Folder actions in the preview");
            model.AppendValues("Ctrl+Enter / Alt+M", "Confirm checked moves, including hidden ones");
            model.AppendValues("Alt+H", "Move history and undo");
            dialog.ContentArea.PackStart(Scroll(list), true, true, 0);
            dialog.ShowAll();
            dialog.Run();
            Widgets.CloseDialog(dialog);
        }
    }
}
