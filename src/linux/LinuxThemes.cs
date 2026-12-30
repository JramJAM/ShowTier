// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Linq;
using Gtk;
using static AnimeOrganizer.Widgets;

namespace AnimeOrganizer
{
    internal sealed partial class LinuxAppearance
    {
        private const string PickerStyle = @"
            .palette-dialog .palette-title { font-size:1.56em; font-weight:bold; }
            .palette-dialog button { padding:7px 15px; min-height:20px; border-radius:6px; }
            .palette-dialog button.palette-variant { padding:4px 8px; }
            .palette-dialog button.palette-card, .palette-dialog .palette-item {
                padding:10px; border:1px solid alpha(currentColor,.24); border-radius:12px;
                background:transparent; color:inherit; text-shadow:none; box-shadow:none;
            }
            .palette-dialog button.palette-card:hover { background:alpha(currentColor,.06); border-color:currentColor; }
            .palette-dialog button.palette-card:checked { border-color:currentColor; box-shadow:inset 0 0 0 1.5px currentColor; }
            .palette-dialog button.palette-card:focus { outline:2px dashed currentColor; outline-offset:-6px; }
            .palette-dialog .palette-item { background:alpha(currentColor,.04); padding:8px 11px; }
            .palette-dialog .palette-name { font-size:1.08em; font-weight:bold; }
            .palette-dialog .palette-badge { border:1px solid alpha(currentColor,.3); border-radius:5px;
                padding:1px 5px; font-size:.87em; }
            .palette-dialog .palette-check { border:1px solid currentColor; border-radius:50%; font-weight:bold;
                min-width:20px; min-height:20px; }
            .palette-dialog button:checked .palette-check { background:@theme_selected_bg_color; color:@theme_selected_fg_color; }
        ";

        private static Box NewShade()
        {
            var shade = Stack(0);
            shade.StyleContext.AddClass("modal-shade");
            shade.NoShowAll = true;
            return shade;
        }

        internal static Overlay WithShade(Widget body, Box shade)
        {
            var overlay = new Overlay { Visible = true };
            overlay.Add(body);
            overlay.AddOverlay(shade);
            overlay.SetOverlayPassThrough(shade, true);
            return overlay;
        }

        private static Dialog ThemeDialog(Window parent, string title, Box body, Box shade)
        {
            var dialog = new Dialog {
                TransientFor = parent, Title = title, DestroyWithParent = true,
                Modal = true, WindowPosition = WindowPosition.CenterOnParent
            };
            dialog.StyleContext.AddClass("palette-dialog");
            body.Margin = 20;
            dialog.ContentArea.PackStart(WithShade(body, shade), true, true, 0);
            return dialog;
        }

        private static Label Caption(string text = "", string style = null)
        {
            var label = Text(text.ReplaceLineEndings(" "));
            label.Ellipsize = Pango.EllipsizeMode.End;
            label.SingleLineMode = true;
            if (style != null) label.StyleContext.AddClass(style);
            return label;
        }

        private static void Feedback(Label target, string message)
        {
            target.Text = message.ReplaceLineEndings(" ");
            target.TooltipText = target.Accessible.Name = message;
        }

        private sealed record Card(Widget Cell, ToggleButton Button, PalettePreview Preview,
            Label Check, Button Variant, Widget Artwork, System.Action Render);

        private sealed class Picker
        {
            private readonly LinuxAppearance app;
            private PaletteLibrary Library => app.library;
            internal readonly Dialog Dialog;
            internal readonly List<Card> Cards = new();
            internal readonly Button Manage;
            internal readonly Label Status = Caption();
            internal int Columns { get; private set; } = 1;
            private readonly Box shade = NewShade();
            private readonly Box heading = Line(14), footer = Line(8);
            private readonly Label hint = Caption();
            private readonly Grid grid = new Grid {
                ColumnSpacing = 14, RowSpacing = 14, ColumnHomogeneous = true, Valign = Align.Start, MarginEnd = 6
            };
            private readonly ScrolledWindow scroll;
            private ColorTheme[] catalog;
            private bool updating;

            internal Picker(LinuxAppearance app)
            {
                this.app = app;
                Library.Reload();
                var body = Stack(14);
                Dialog = ThemeDialog(app.owner, "Color themes", body, shade);
                Size(Library.Themes.Length == 0);
                heading.PackStart(Caption("Color themes", "palette-title"), false, false, 0);
                heading.PackStart(hint, true, true, 0);
                body.PackStart(heading, false, false, 0);
                grid.Accessible.Name = "Color themes";
                scroll = new ScrolledWindow { HscrollbarPolicy = PolicyType.Never, MinContentHeight = 90 };
                scroll.Add(grid);
                scroll.Vadjustment.Changed += delegate { Reveal(); };
                body.PackStart(scroll, true, true, 0);
                Status.Accessible.Role = Atk.Role.Statusbar;
                footer.PackStart(Status, true, true, 0);
                var commands = Line(8);
                Manage = Command("_Add/remove themes", () => {
                    app.ManageThemes(Dialog, shade);
                    Manage.GrabFocus();
                });
                var done = Command("_Done", () => Dialog.Respond(ResponseType.Close));
                done.StyleContext.AddClass("suggested-action");
                done.WidthRequest = 84;
                commands.PackStart(Manage, false, false, 0);
                commands.PackStart(done, false, false, 0);
                footer.PackEnd(commands, false, false, 0);
                body.PackStart(footer, false, false, 0);
                Dialog.KeyPressEvent += Navigate;
                Dialog.SizeAllocated += (_, args) => Arrange(args.Allocation.Width);
                Update();
            }

            private void Size(bool compact)
            {
                var monitor = app.owner.Display.GetMonitorAtWindow(app.owner.Window)?.Workarea;
                int width = Math.Min(compact ? 660 : 1040, (int)((monitor?.Width ?? 1200) * .95));
                int height = Math.Min(compact ? 238 : 680, (int)((monitor?.Height ?? 800) * .9));
                if (Dialog.IsMapped) Dialog.Resize(width, height);
                else Dialog.SetDefaultSize(width, height);
                Arrange(width);
            }

            internal void Show()
            {
                app.Changed += Update;
                app.Shade.Show();
                try
                {
                    Dialog.ShowAll();
                    (Cards.Find(c => c.Button.Active) ?? Cards[0]).Button.GrabFocus();
                    Reveal();
                    Dialog.Run();
                }
                finally
                {
                    app.Shade.Hide();
                    app.Changed -= Update;
                    CloseDialog(Dialog);
                }
            }

            private void Update()
            {
                if (catalog != Library.Themes)
                {
                    if (catalog?.Length == 0 && Library.Themes.Length > 0) Size(false);
                    catalog = Library.Themes;
                    var previews = Library.CreatePreviews(app.IsDark(), Cards.Select(c => c.Preview));
                    Feedback(hint, previews.Count == 0 ? "Use Add/remove themes to import a JSON theme or collection." :
                        previews.Any(p => p.Alternate != null) ? "Use the sun or moon to preview. Select a card to apply it." :
                        "Choose a theme to apply it immediately.");
                    foreach (var card in Cards) card.Cell.Destroy();
                    Cards.Clear();
                    AddCard(null);
                    foreach (var preview in previews) AddCard(preview);
                    Position();
                    grid.ShowAll();
                }
                bool renamed = false;
                bool dark = app.IsDark();
                foreach (var card in Cards)
                {
                    if (card.Preview?.FollowMode(dark) == true)
                    {
                        card.Render();
                        renamed |= card.Preview.ChangesName;
                    }
                    Mark(card);
                }
                if (renamed) Resort();
                Feedback(Status, Library.Warning ?? Library.SelectionLabel + " selected." +
                    (app.contrast ? " High contrast takes priority." : ""));
            }

            private void Mark(Card card)
            {
                bool active = Library.DarkMode == null && Library.Selected == card.Preview?.Current;
                updating = true;
                card.Button.Active = active;
                updating = false;
                card.Check.Text = active ? "✓" : "";
                if (card.Artwork != null) card.Artwork.Visible = !app.contrast;
            }

            private void AddCard(PalettePreview preview)
            {
                var button = new ToggleButton { Hexpand = true };
                button.StyleContext.AddClass("palette-card");
                var content = Stack(6);
                button.Add(content);
                var artwork = preview == null ? null : PaletteSample.Artwork(preview);
                if (artwork != null) content.PackStart(artwork, false, false, 0);
                var title = Line(8);
                content.PackStart(title, false, false, 0);
                var name = Caption("", "palette-name");
                var caption = Caption();
                var check = Caption("", "palette-check");
                check.Xalign = .5f;
                check.Valign = Align.Center;
                Widget cell = button;
                Button variant = null;
                if (preview == null)
                    title.PackStart(Image.NewFromIconName("video-display-symbolic", IconSize.Menu), false, false, 0);
                title.PackStart(name, preview != null, preview != null, 0);
                if (preview == null) title.PackStart(caption, true, true, 0);
                else
                {
                    content.PackStart(caption, false, false, 0);
                    if (preview.Alternate == null)
                    {
                        var badge = Caption(preview.Current.Mode, "palette-badge");
                        badge.Valign = Align.Center;
                        title.PackStart(badge, false, false, 0);
                    }
                }
                title.PackStart(check, false, false, 0);
                if (preview?.Alternate != null)
                {
                    // The preview button is a sibling, so Space and pointer clicks
                    // only operate the control that actually received the event.
                    var overlay = new Overlay();
                    overlay.Add(button);
                    variant = new Button();
                    variant.StyleContext.AddClass("palette-variant");
                    var slot = Line(0);
                    var size = new SizeGroup(SizeGroupMode.Both);
                    size.AddWidget(variant);
                    size.AddWidget(slot);
                    title.PackStart(slot, false, false, 0);
                    var controls = Stack(6);
                    controls.Halign = controls.Valign = Align.End;
                    controls.MarginBottom = controls.MarginEnd = 11;
                    controls.PackStart(variant, false, false, 0);
                    var spacer = Line(0);
                    var height = new SizeGroup(SizeGroupMode.Vertical);
                    height.AddWidget(spacer);
                    height.AddWidget(caption);
                    controls.PackStart(spacer, false, false, 0);
                    overlay.AddOverlay(controls);
                    cell = overlay;
                }

                void Render()
                {
                    var theme = preview?.Current ?? ColorTheme.SystemDefault;
                    name.Text = theme.Name.ReplaceLineEndings(" ");
                    caption.Text = (theme.Description ?? "").ReplaceLineEndings(" ");
                    button.Accessible.Name = button.TooltipText = $"{theme.Name} ({theme.Mode})" +
                        (caption.Text.Length == 0 ? "" : "\n" + caption.Text);
                    artwork?.QueueDraw();
                    if (variant == null) return;
                    variant.Label = theme.Mode;
                    variant.AlwaysShowImage = true;
                    variant.Image = Image.NewFromIconName(theme.Dark ? "weather-clear-night-symbolic" :
                        "weather-clear-symbolic", IconSize.Menu);
                    variant.TooltipText = variant.Accessible.Name = preview.ToggleHelp;
                }

                var card = new Card(cell, button, preview, check, variant, artwork, Render);
                button.Clicked += delegate { if (!updating) Choose(card); };
                if (variant != null) variant.Clicked += delegate {
                    preview.Toggle();
                    Render();
                    Mark(card);
                    if (preview.ChangesName) Resort();
                };
                Render();
                grid.Attach(cell, 0, Cards.Count, 1, 1);
                Cards.Add(card);
            }

            private void Choose(Card card)
            {
                try { Library.Select(card.Preview?.Current.Id); }
                catch (Exception ex) { Feedback(Status, ex.Message); }
                Mark(card);
            }

            private void Resort()
            {
                Cards.Sort((x, y) => PalettePreview.Compare(x.Preview, y.Preview));
                Position();
            }

            internal void Arrange(int width)
            {
                using var font = grid.CreatePangoLayout("M");
                font.GetPixelSize(out int em, out _);
                bool narrow = width < Math.Max(540, 46 * em);
                heading.Orientation = footer.Orientation = narrow ? Orientation.Vertical : Orientation.Horizontal;
                heading.Spacing = narrow ? 4 : 14;
                int count = Math.Clamp((width - 40) / Math.Max(300, 20 * em), 1, 3);
                if (count == Columns) return;
                Columns = count;
                Position();
            }

            private void Position()
            {
                for (int i = 0; i < Cards.Count; i++)
                {
                    var pos = (Grid.GridChild)grid[Cards[i].Cell];
                    if (i == 0) pos.Width = Columns;
                    else
                    {
                        pos.LeftAttach = (i - 1) % Columns;
                        pos.TopAttach = 1 + (i - 1) / Columns;
                    }
                }
                Reveal();
            }

            private bool revealPending;
            private void Reveal()
            {
                if (revealPending || !Dialog.IsMapped) return;
                revealPending = true;
                GLib.Idle.Add(delegate {
                    revealPending = false;
                    if (Dialog.Handle == IntPtr.Zero || !Dialog.IsMapped) return false;
                    var card = Cards.Find(c => c.Button == Dialog.Focus || c.Variant != null && c.Variant == Dialog.Focus);
                    if (card != null)
                    {
                        var rect = card.Cell.Allocation;
                        scroll.Vadjustment.ClampPage(rect.Y, rect.Y + rect.Height);
                    }
                    return false;
                });
            }

            [GLib.ConnectBefore]
            private void Navigate(object sender, KeyPressEventArgs e)
            {
                if (Key(e.Event.Key)) e.RetVal = true;
            }

            internal bool Key(Gdk.Key key)
            {
                if (key == Gdk.Key.Escape) { Dialog.Respond(ResponseType.Close); return true; }
                int index = Cards.FindIndex(c => c.Button == Dialog.Focus);
                if (index < 0) return false;
                int last = Cards.Count - 1;
                int next = key switch {
                    Gdk.Key.Home => 0, Gdk.Key.End => last,
                    Gdk.Key.Left => index - 1, Gdk.Key.Right => index + 1,
                    Gdk.Key.Up => index - Columns, Gdk.Key.Down when index == 0 => 1,
                    Gdk.Key.Down => (index - 1) / Columns == (last - 1) / Columns ? index : index + Columns,
                    Gdk.Key.Return or Gdk.Key.space or Gdk.Key.KP_Enter => index,
                    _ => int.MinValue
                };
                if (next == int.MinValue) return false;
                var target = Cards[Math.Clamp(next, 0, last)];
                target.Button.GrabFocus();
                Choose(target);
                Reveal();
                return true;
            }
        }

        private void ShowGallery() => new Picker(this).Show();
    }
}
