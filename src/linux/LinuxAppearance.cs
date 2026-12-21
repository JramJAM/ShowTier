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
        private readonly Button gallery = new Button("_Themes") { UseUnderline = true };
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
            };
            Apply(desktop.ThemeName);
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
            bool contrast = desktopName.Replace("-", "").Replace(" ", "").Contains("highcontrast", StringComparison.OrdinalIgnoreCase);
            toggle.Sensitive = !contrast && error == null;
            toggle.TooltipText = error ?? (contrast ? "Desktop high contrast is active" :
                "Switch light or dark mode. Choose System Default in Themes to follow the desktop.");
            toggle.Label = contrast ? "Contrast" : IsDark() ? "Light" : "Dark";
            if (contrast || choice == ColorTheme.SystemDefault.Id) return;

            // Load an app-local variant so desktop settings keep emitting notifications.
            var variant = IsDark() ? "gtk-dark.css" : "gtk.css";
            var css = $"@import url(\"resource:///org/gtk/libgtk/theme/Adwaita/{variant}\");\n";
            if (Selected != null) css += ThemeCss(Selected);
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
