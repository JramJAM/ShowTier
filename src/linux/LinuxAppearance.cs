// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Gtk;

namespace AnimeOrganizer
{
    internal sealed partial class LinuxAppearance
    {
        private readonly Window owner;
        private readonly Button toggle = new Button();
        private readonly Button gallery = new Button(PaletteSample.Icon());
        private readonly CssProvider layout = new CssProvider();
        private bool contrast;
        private static readonly string[] darkInk = { "#bcbaff", "#80baff", "#88d9ba", "#ffd592", "#ff8d88" };
        private static readonly string[] lightInk = { "#5444a3", "#175fad", "#146246", "#875100", "#bd2323" };

        internal bool UseTierColors => !contrast && library.Selected == null;

        private static double Luminance(Gdk.RGBA color)
        {
            double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
            return .2126 * Linear(color.Red) + .7152 * Linear(color.Green) + .0722 * Linear(color.Blue);
        }

        internal Gdk.RGBA? ScanStripe(StyleContext style)
        {
            if (contrast) return null;
            using var background = style.GetProperty("background-color", StateFlags.Normal);
            var surface = (Gdk.RGBA)background.Val;
            var text = style.GetColor(StateFlags.Normal);
            var theme = library.Selected;
            if (theme != null)
            {
                var alternate = new Gdk.RGBA();
                alternate.Parse(theme["AlternateRow"]);
                double a = Luminance(alternate) + .05, b = Luminance(text) + .05;
                if (!alternate.Equals(surface) && Math.Max(a, b) / Math.Min(a, b) >= 4.5)
                    return alternate;
            }
            double tint = IsDark() ? .09 : .06;
            return new Gdk.RGBA {
                Red = surface.Red + (text.Red - surface.Red) * tint,
                Green = surface.Green + (text.Green - surface.Green) * tint,
                Blue = surface.Blue + (text.Blue - surface.Blue) * tint,
                Alpha = 1
            };
        }

        internal Gdk.RGBA Ink(int index)
        {
            if (!UseTierColors) return owner.StyleContext.GetColor(StateFlags.Normal);
            var color = new Gdk.RGBA();
            color.Parse((IsDark() ? darkInk : lightInk)[index]);
            return color;
        }

        private readonly PaletteLibrary library = new PaletteLibrary(Path.Combine(LocalData.Root, "appearance.json"));
        private readonly Gtk.Settings desktop = Gtk.Settings.Default;
        private readonly GLib.Settings scheme;
        private readonly GLib.Settings accessibility;
        private CssProvider provider;
        private CssProvider fade;
        private uint transition;
        private event System.Action Changed;
        internal Widget Controls { get; }
        internal readonly Box Shade = NewShade();

        [DllImport("libgtk-3.so.0")]
        private static extern bool gtk_get_current_event_state(out Gdk.ModifierType state);

        internal LinuxAppearance(Window owner)
        {
            this.owner = owner;
            scheme = Watch("org.gnome.desktop.interface", "color-scheme");
            accessibility = Watch("org.gnome.desktop.a11y.interface", "high-contrast");
            // Layout is independent of the selected colors, including in high contrast.
            layout.LoadFromData(@"
                #showtier button { min-height: 22px; min-width: 16px; padding: 3px 7px; }
                #showtier button.flat { box-shadow: none; }
                #showtier entry, #showtier spinbutton { min-height: 26px; }
                #showtier .title { font-size: 120%; font-weight: bold; }
                #showtier .strong { font-weight: bold; }
                #showtier .caption, #showtier treeview header button { font-size: 93%; }
                #showtier .tab { font-weight: bold; border-radius: 0; border-bottom: 2px solid transparent; }
                #showtier .tab:checked { border-bottom-color: currentColor; }
                #showtier treeview header button { padding: 2px 3px; font-weight: bold; }
                #showtier paned > separator.wide { min-width: 4px; }
                #showtier .suggested-action { font-weight: bold; padding: 3px 12px; }
            " + PickerStyle);
            StyleContext.AddProviderForScreen(Gdk.Screen.Default, layout, 599);
            gallery.Relief = toggle.Relief = ReliefStyle.None;
            toggle.AlwaysShowImage = true;
            gallery.Accessible.Name = gallery.TooltipText = "Color themes";
            gallery.Clicked += delegate {
                try { ShowGallery(); }
                finally { gallery.GrabFocus(); }
            };
            toggle.Clicked += delegate {
                Switch(gtk_get_current_event_state(out var state) && state.HasFlag(Gdk.ModifierType.ShiftMask));
            };
            toggle.ButtonPressEvent += Reset;
            toggle.PopupMenu += (_, e) => { Switch(true); e.RetVal = true; };
            var box = Widgets.Line(4);
            box.PackStart(toggle, false, false, 0);
            box.PackStart(gallery, false, false, 0);
            Controls = box;
            desktop.AddNotification("gtk-theme-name", DesktopChanged);
            desktop.AddNotification("gtk-application-prefer-dark-theme", DesktopChanged);
            desktop.AddNotification("gtk-enable-animations", DesktopChanged);
            library.Changed += RefreshAppearance;
            owner.Destroyed += delegate {
                library.Changed -= RefreshAppearance;
                scheme?.Dispose();
                accessibility?.Dispose();
                desktop.RemoveNotification("gtk-theme-name", DesktopChanged);
                desktop.RemoveNotification("gtk-application-prefer-dark-theme", DesktopChanged);
                desktop.RemoveNotification("gtk-enable-animations", DesktopChanged);
                EndFade();
                RemoveStyle(ref provider);
                StyleContext.RemoveProviderForScreen(Gdk.Screen.Default, layout);
                layout.Dispose();
            };
            RefreshAppearance();
        }

        private GLib.Settings Watch(string schema, string key)
        {
            // Minimal GTK desktops may not install the GNOME settings schemas.
#pragma warning disable CS0612 // GtkSharp 3 has no SettingsSchemaSource binding.
            if (GLib.Settings.ListSchemas()?.Contains(schema) != true) return null;
            var settings = new GLib.Settings(schema);
            if (settings.ListKeys()?.Contains(key) != true) { settings.Dispose(); return null; }
#pragma warning restore CS0612
            settings.Changed += (_, e) => { if (e.Key == key) RefreshAppearance(); };
            return settings;
        }

        [GLib.ConnectBefore]
        private void Reset(object sender, ButtonPressEventArgs e)
        {
            if (e.Event.Button != 3) return;
            Switch(true);
            e.RetVal = true;
        }

        private void Switch(bool reset)
        {
            try { library.ToggleAppearance(IsDark(), reset); }
            catch (Exception ex) { Widgets.Error(owner, "App appearance", ex); }
        }

        private bool? RequestedMode => contrast ? null : library.Selected?.Dark ?? library.DarkMode ??
            (scheme?.GetString("color-scheme") switch { "prefer-dark" => true, "prefer-light" => false, _ => (bool?)null });

        private bool IsDark()
        {
            if (RequestedMode is bool mode) return mode;
            if (owner.StyleContext.LookupColor("theme_bg_color", out var bg))
                return bg.Red * .213 + bg.Green * .715 + bg.Blue * .072 < .5;
            return desktop.ApplicationPreferDarkTheme || desktop.ThemeName.Contains("dark", StringComparison.OrdinalIgnoreCase);
        }

        private void DesktopChanged(object sender, GLib.NotifyArgs args) => RefreshAppearance();

        private void RefreshAppearance() => Apply(Environment.GetEnvironmentVariable("GTK_THEME") ?? desktop.ThemeName);

        private static void RemoveStyle(ref CssProvider style)
        {
            if (style == null) return;
            StyleContext.RemoveProviderForScreen(Gdk.Screen.Default, style);
            style.Dispose();
            style = null;
        }

        private void EndFade()
        {
            if (transition != 0) GLib.Source.Remove(transition);
            transition = 0;
            RemoveStyle(ref fade);
        }

        private void BeginFade()
        {
            if (fade == null)
            {
                fade = new CssProvider();
                fade.LoadFromData(@"window, headerbar, button, entry, treeview, viewport, scrollbar slider,
                    selection, .palette-item, .palette-check, .sidebar, separator, .modal-shade {
                    transition-property: color, background-color, background-image, border-color, box-shadow;
                    transition-duration: 200ms; transition-timing-function: ease-out; }");
                StyleContext.AddProviderForScreen(Gdk.Screen.Default, fade, 602);
            }
            if (transition != 0) GLib.Source.Remove(transition);
            transition = GLib.Timeout.Add(210, delegate { transition = 0; EndFade(); return false; });
        }

        private string appliedStyle;

        private void Apply(string desktopName)
        {
            contrast = desktopName.Replace("-", "").Replace(" ", "").Contains("highcontrast", StringComparison.OrdinalIgnoreCase)
                || accessibility?.GetBoolean("high-contrast") == true;
            if (contrast || !desktop.EnableAnimations) EndFade();

            // GTK 3 can lack a matching variant. Keep overrides local to the app and
            // leave desktop settings untouched, so System Default follows changes.
            string css = null;
            if (RequestedMode is bool mode)
            {
                string variant = mode ? "gtk-dark.css" : "gtk.css";
                css = $"@import url(\"resource:///org/gtk/libgtk/theme/Adwaita/{variant}\");\n";
                if (library.Selected != null) css += ThemeCss(library.Selected);
                else if (mode) css += @"
                    window#showtier, #showtier viewport { background-color:#252629; color:#e7e7e7; }
                    #showtier treeview.view { background-color:#1c1c1c; color:#e7e7e7; }
                    #showtier treeview.view:selected { background-color:#1c3959; color:white; }
                    #showtier .tier0 { color:#bcbaff; }
                    #showtier .tier1, #showtier .link { color:#80baff; }
                    #showtier .tier2 { color:#88d9ba; }
                    #showtier .attention { color:#ffd592; }
                    #showtier treeview header button { color:#d0d0d0; }
                    #showtier button.tab:checked { color:#83bdff; background:#243549; }
                    #showtier button.suggested-action { background:#79b9ff; color:#101820; text-shadow:none; }
                    #showtier button.suggested-action:hover { background:#98c8ff; }
                    #showtier button.suggested-action:disabled { background:#353535; color:#a4a4a4; }
                ";
            }
            if (css != appliedStyle)
            {
                if (!contrast && desktop.EnableAnimations && owner.IsMapped) BeginFade();
                RemoveStyle(ref provider);
                if (css != null)
                {
                    provider = new CssProvider();
                    provider.LoadFromData(css);
                    StyleContext.AddProviderForScreen(Gdk.Screen.Default, provider, 600);
                }
                appliedStyle = css;
            }
            bool dark = IsDark();
            toggle.Image = Image.NewFromIconName(dark ? "weather-clear-night-symbolic" : "weather-clear-symbolic", IconSize.Menu);
            string source = contrast ? "system high contrast" : library.Selected?.Name ??
                (library.DarkMode == null ? "System Default" : "app preference");
            string state = $"{(dark ? "Dark" : "Light")} mode ({source})";
            toggle.Accessible.Name = "App appearance, " + state;
            toggle.TooltipText = state + ". " + library.ToggleHelp(dark) +
                (contrast ? " High contrast takes priority." : "");
            owner.QueueDraw();
            Changed?.Invoke();
        }

        private static string ThemeCss(ColorTheme theme)
        {
            double Light(string hex)
            {
                var color = new Gdk.RGBA();
                color.Parse(hex);
                return Luminance(color) + .05;
            }
            // Keep focus, text and recovery commands usable even with monochrome imports.
            string Ink(string fg, string bg, double minimum = 4.5)
            {
                double a = Light(theme.Role(fg)), b = Light(theme.Role(bg));
                if (Math.Max(a, b) / Math.Min(a, b) >= minimum) return theme.Role(fg);
                return b / .05 >= 4.5 ? "#000000" : "#FFFFFF";
            }
            string Pair(string bg, string fg) => $"background:{theme.Role(bg)};color:{Ink(fg, bg)};";
            string outline = Ink("selectedBorder", "surface", 3);
            var opacity = theme.ScrimOpacity.ToString("F8", System.Globalization.CultureInfo.InvariantCulture);
            return $$"""
                window, window.background, headerbar { {{Pair("appBackground", "primaryText")}} text-shadow:none; }
                .sidebar { {{Pair("navigationBackground", "navigationText")}} }
                treeview.view, list, viewport, progressbar trough { {{Pair("surface", "primaryText")}} }
                window.dialog, menu, popover, tooltip { {{Pair("elevatedSurface", "primaryText")}} }
                .modal-shade { background:{{theme.Role("modalScrim")}}; opacity:{{opacity}}; }
                separator { background:{{theme.Role("decorativeBorder")}}; }
                entry, spinbutton, textview, textview text {
                    {{Pair("inputBackground", "inputText")}} border-color:{{theme.Role("inputBorder")}};
                    caret-color:{{Ink("inputText", "inputBackground")}};
                }
                entry placeholder { color:{{Ink("placeholder", "inputBackground")}}; }
                button {
                    {{Pair("secondaryAction", "onSecondaryAction")}} border-color:{{theme.Role("controlBorder")}};
                    text-shadow:none; box-shadow:none; -gtk-icon-shadow:none;
                }
                button:hover, menuitem:hover { {{Pair("alternateSurface", "primaryText")}} border-color:{{outline}}; }
                button.suggested-action, progress { {{Pair("primaryAction", "onPrimaryAction")}} }
                button.suggested-action:hover { {{Pair("primaryHover", "onPrimaryHover")}} }
                button:active, button.suggested-action:active { {{Pair("primaryPressed", "onPrimaryPressed")}} }
                button:checked, row:selected, treeview.view:selected, selection {
                    {{Pair("selectedBackground", "selectedForeground")}} border-color:{{theme.Role("selectedBorder")}};
                }
                button:disabled { {{Pair("surface", "disabledText")}} }
                *:focus { outline:2px solid {{Ink("focusIndicator", "appBackground", 3)}}; outline-offset:-2px; }
                .sidebar *:focus { outline-color:{{Ink("navigationFocus", "navigationBackground", 3)}}; }
                link, .link { color:{{Ink("linkText", "appBackground")}}; }
                link:hover, .link:hover { color:{{Ink("linkHover", "appBackground")}}; }
                scrollbar, scrollbar trough { background:{{theme.Role("surface")}}; }
                scrollbar slider, scale slider { background:{{Ink("graphicAccent", "surface", 3)}}; }
                .attention { {{Pair("warningBackground", "warningForeground")}} }
                .palette-dialog button.palette-card, .palette-dialog .palette-item {
                    {{Pair("surface", "primaryText")}} border-color:{{theme.Role("decorativeBorder")}};
                }
                .palette-dialog button.palette-card:hover { border-color:{{outline}}; }
                .palette-dialog button.palette-card:checked {
                    {{Pair("surface", "primaryText")}} border-color:{{outline}}; box-shadow:inset 0 0 0 1.5px {{outline}};
                }
                .palette-dialog button:checked .palette-check {
                    background:{{Ink("primaryText", "surface")}}; color:{{theme.Role("surface")}};
                }
                """;
        }
    }
}
