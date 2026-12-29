// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gtk;

namespace AnimeOrganizer
{
    internal sealed partial class LinuxAppearance
    {
        private readonly Window owner;
        private readonly Button toggle = new Button();
        private readonly Button gallery = new Button(Image.NewFromIconName("color-select-symbolic", IconSize.Menu));
        private readonly CssProvider layout = new CssProvider();
        private bool contrast;
        private static readonly string[] darkInk = { "#bcbaff", "#80baff", "#88d9ba", "#ffd592", "#ff8d88" };
        private static readonly string[] lightInk = { "#5444a3", "#175fad", "#146246", "#875100", "#bd2323" };

        internal bool UseTierColors => !contrast && (Selected == null || Selected == ColorTheme.SystemDefault);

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
            var theme = Selected;
            if (theme != null && theme != ColorTheme.SystemDefault)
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
        private readonly string path = Path.Combine(LocalData.Root, "appearance.json");
        private readonly string collection = Path.Combine(LocalData.Root, "themes.local.json");
        private readonly List<ColorTheme> themes = new List<ColorTheme> { ColorTheme.SystemDefault };
        private readonly Gtk.Settings desktop = Gtk.Settings.Default;
        private string choice = ColorTheme.SystemDefault.Id;
        private string error;
        private CssProvider provider;
        internal Widget Controls { get; }

        internal LinuxAppearance(Window owner)
        {
            this.owner = owner;
            try
            {
                if (File.Exists(collection)) themes.AddRange(ColorTheme.Read(collection));
                if (File.Exists(path))
                {
                    var saved = LocalData.Read<object>(path);
                    choice = saved is bool dark ? (dark ? "system:dark" : "system:light") : saved as string;
                    if (choice != "system:dark" && choice != "system:light" && Selected == null)
                        choice = ColorTheme.SystemDefault.Id;
                }
            }
            catch (Exception)
            {
                error = "Could not read saved appearance. Repair or rename appearance.json or themes.local.json in "
                    + LocalData.Root + " and restart ShowTier.";
            }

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
            ");
            StyleContext.AddProviderForScreen(Gdk.Screen.Default, layout, 601);
            gallery.Relief = toggle.Relief = ReliefStyle.None;
            gallery.Accessible.Name = "Color themes";
            toggle.PopupMenu += (_, e) => { FollowMenu(null); e.RetVal = true; };
            toggle.ButtonPressEvent += ToggleMenu;
            var box = new Box(Orientation.Horizontal, 4);
            box.PackStart(gallery, false, false, 0);
            box.PackStart(toggle, false, false, 0);
            Controls = box;
            gallery.TooltipText = error ?? "Choose, import or remove color themes";
            gallery.Clicked += delegate { ShowGallery(); };
            toggle.Clicked += delegate
            {
                try { Select(IsDark() ? "system:light" : "system:dark"); }
                catch (Exception ex) { Warn(owner, ex.Message); }
            };
            desktop.AddNotification("gtk-theme-name", DesktopChanged);
            desktop.AddNotification("gtk-application-prefer-dark-theme", DesktopChanged);
            owner.Destroyed += delegate
            {
                desktop.RemoveNotification("gtk-theme-name", DesktopChanged);
                desktop.RemoveNotification("gtk-application-prefer-dark-theme", DesktopChanged);
                RemoveStyle();
                StyleContext.RemoveProviderForScreen(Gdk.Screen.Default, layout);
                layout.Dispose();
            };
            Apply(desktop.ThemeName);
        }

        [GLib.ConnectBefore]
        private void ToggleMenu(object sender, ButtonPressEventArgs e)
        {
            if (e.Event.Button != 3) return;
            FollowMenu(e.Event);
            e.RetVal = true;
        }

        private void FollowMenu(Gdk.EventButton trigger)
        {
            var menu = new Menu();
            var follow = new MenuItem("Follow desktop · System Default");
            follow.Activated += delegate {
                try { Select(ColorTheme.SystemDefault.Id); }
                catch (Exception ex) { Warn(owner, ex.Message); }
            };
            menu.Append(follow);
            var colors = new MenuItem("Color themes…");
            colors.Activated += delegate { ShowGallery(); };
            menu.Append(colors);
            menu.ShowAll();
            if (trigger != null) menu.PopupAtPointer(trigger);
            else menu.PopupAtWidget(toggle, Gdk.Gravity.SouthEast, Gdk.Gravity.NorthEast, null);
        }

        private static string Key(ColorTheme theme) =>
            theme == ColorTheme.SystemDefault ? theme.Id : "custom:" + theme.Id;

        private ColorTheme Selected => themes.FirstOrDefault(t => Key(t) == choice);

        private bool IsDark()
        {
            if (choice == "system:dark") return true;
            if (choice == "system:light") return false;
            if (Selected != ColorTheme.SystemDefault) return Selected.Dark;
            if (owner.StyleContext.LookupColor("theme_bg_color", out var bg))
                return bg.Red * .213 + bg.Green * .715 + bg.Blue * .072 < .5;
            return desktop.ApplicationPreferDarkTheme || desktop.ThemeName.Contains("dark", StringComparison.OrdinalIgnoreCase);
        }

        private void DesktopChanged(object sender, GLib.NotifyArgs args) => Apply(desktop.ThemeName);

        private void Select(string key)
        {
            if (error != null) throw new IOException(error);
            LocalData.Write(path, key);
            choice = key;
            Apply(desktop.ThemeName);
        }

        private void RemoveStyle()
        {
            if (provider == null) return;
            StyleContext.RemoveProviderForScreen(Gdk.Screen.Default, provider);
            provider.Dispose();
            provider = null;
        }

        private void Apply(string desktopName)
        {
            RemoveStyle();
            contrast = desktopName.Replace("-", "").Replace(" ", "").Contains("highcontrast", StringComparison.OrdinalIgnoreCase);
            toggle.Sensitive = !contrast && error == null;
            toggle.TooltipText = error ?? (contrast ? "Desktop high contrast is active" :
                "Switch light or dark mode. Choose System Default in Themes to follow the desktop.");
            bool dark = IsDark();
            toggle.Image = Image.NewFromIconName(dark ? "weather-clear-symbolic" : "weather-clear-night-symbolic", IconSize.Menu);
            toggle.Accessible.Name = contrast ? "High contrast" : dark ? "Use light mode" : "Use dark mode";
            owner.QueueDraw();
            if (contrast || choice == ColorTheme.SystemDefault.Id) return;

            // Load an app-local variant so desktop settings keep emitting notifications.
            var variant = IsDark() ? "gtk-dark.css" : "gtk.css";
            var css = $"@import url(\"resource:///org/gtk/libgtk/theme/Adwaita/{variant}\");\n";
            if (Selected != null) css += ThemeCss(Selected);
            else if (dark) css += @"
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
            provider = new CssProvider();
            provider.LoadFromData(css);
            StyleContext.AddProviderForScreen(Gdk.Screen.Default, provider, 600);
        }

        private static string ThemeCss(ColorTheme theme)
        {
            string Rule(string selector, string background, string foreground, string border) =>
                $"{selector} {{background-image:none; background-color:{theme[background]}; color:{theme[foreground]}; " +
                $"border-color:{theme[border]}; text-shadow:none;}}\n";
            return Rule("window, .background", "WindowSurface", "Text", "SurfaceBorder") +
                Rule("treeview.view, list, textview text, viewport", "Surface", "Text", "SurfaceBorder") +
                Rule("menu, popover, tooltip", "PopupSurface", "Text", "SurfaceBorder") +
                Rule("entry, spinbutton", "InputSurface", "InputText", "InputBorder") +
                Rule("button", "ButtonSurface", "ButtonText", "ControlBorder") +
                Rule("button.suggested-action, progress", "Selection", "SelectionText", "SelectedBorder") +
                Rule("button:hover, menuitem:hover", "ActionHover", "HoverText", "SelectedBorder") +
                Rule("button:active, button:checked", "ActionPressed", "PressedText", "SelectedBorder") +
                Rule("row:selected, treeview.view:selected, selection", "OptionSelection", "OptionText", "SelectedBorder") +
                $"*:focus {{outline-color:{theme["AccentEdge"]};}} *:disabled {{color:{theme["DisabledText"]};}}";
        }
    }
}
