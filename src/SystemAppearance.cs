// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.UI.ViewManagement;

namespace AnimeOrganizer
{
    // WPF 4.8 system brushes alone do not track the Windows app-mode preference.
    internal sealed class SystemAppearance
    {
        private static readonly Geometry Sun = Geometry.Parse(
            "M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12 Z " +
            "M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22 " +
            "M6,6 L4.93,4.93 M18,6 L19.07,4.93 M6,18 L4.93,19.07 M18,18 L19.07,19.07");
        private static readonly Geometry Moon = Geometry.Parse("M21,12.8 A9,9 0 1 1 11.2,3 A7,7 0 0 0 21,12.8 Z");

        internal bool? NextMode { get; private set; }

        private static void SetModeButton(ResourceDictionary resources, bool dark, bool contrast)
        {
            resources["ModeIcon"] = dark ? Sun : Moon;
            resources["ModeAction"] = contrast ? "Use system default" :
                (dark ? "Switch to light mode" : "Switch to dark mode");
        }

        private readonly Window main;
        private readonly UISettings settings = new UISettings();
        private bool? darkOverride;
        private ColorTheme selectedTheme;
        private object lastSettings;
        private ResourceDictionary activeResources;
        private bool pending;
        private bool closed;

        internal SystemAppearance(Window main, bool? darkMode, ColorTheme theme)
        {
            this.main = main;
            Attach(main);
            SetMode(darkMode, theme);
            settings.ColorValuesChanged += ColorsChanged;
            settings.AdvancedEffectsEnabledChanged += EffectsChanged;
            settings.TextScaleFactorChanged += ScaleChanged;
            SystemParameters.StaticPropertyChanged += ParametersChanged;
            main.SourceInitialized += delegate
            {
                HwndSource.FromHwnd(new WindowInteropHelper(main).Handle).AddHook(WindowMessage);
            };
            main.Closed += delegate
            {
                closed = true;
                settings.ColorValuesChanged -= ColorsChanged;
                settings.AdvancedEffectsEnabledChanged -= EffectsChanged;
                settings.TextScaleFactorChanged -= ScaleChanged;
                SystemParameters.StaticPropertyChanged -= ParametersChanged;
            };
        }

        internal static void Attach(Window window)
        {
            window.SetResourceReference(Control.BackgroundProperty, "WindowSurface");
            window.SetResourceReference(Control.ForegroundProperty, "Text");
            window.SetResourceReference(Window.IconProperty, "WindowIcon");
            window.SetResourceReference(Control.FontFamilyProperty, SystemFonts.MessageFontFamilyKey);
            window.SourceInitialized += delegate { RefreshFrame(window); };
        }

        internal void SetMode(bool? darkMode, ColorTheme theme)
        {
            darkOverride = darkMode;
            selectedTheme = theme;
            ReadWindows();
        }

        private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // WM_SETTINGCHANGE, WM_SYSCOLORCHANGE, WM_THEMECHANGED, WM_DWMCOLORIZATIONCOLORCHANGED.
            if (message == 0x1a || message == 0x15 || message == 0x31a || message == 0x320) Schedule();
            return IntPtr.Zero;
        }

        private void ColorsChanged(UISettings sender, object args) { Schedule(); }
        private void EffectsChanged(UISettings sender, object args) { Schedule(); }
        private void ScaleChanged(UISettings sender, object args) { Schedule(); }
        private void ParametersChanged(object sender, PropertyChangedEventArgs args) { Schedule(); }

        private void Schedule()
        {
            var dispatcher = main.Dispatcher;
            if (dispatcher.HasShutdownStarted) return;
            dispatcher.BeginInvoke(new Action(delegate
            {
                if (closed || pending) return;
                pending = true;
                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    pending = false;
                    if (!closed) ReadWindows();
                }));
            }));
        }

        private Color Read(UIColorType type)
        {
            var value = settings.GetColorValue(type);
            return Color.FromRgb(value.R, value.G, value.B);
        }

        private void ReadWindows()
        {
            ApplyWindows(Read(UIColorType.Background), Read(UIColorType.Foreground), Read(UIColorType.Accent),
                Read(UIColorType.AccentLight1), Read(UIColorType.AccentDark1), SystemParameters.HighContrast,
                settings.TextScaleFactor, settings.AdvancedEffectsEnabled,
                settings.AnimationsEnabled && SystemParameters.ClientAreaAnimation);
        }

        private void ApplyWindows(Color background, Color foreground, Color accent, Color lightAccent, Color darkAccent,
            bool contrast, double scale, bool advancedEffects, bool motion)
        {
            var state = new { background, foreground, accent, lightAccent, darkAccent, contrast, darkOverride, selectedTheme,
                effects = advancedEffects && !contrast, scale, motion };
            var dictionaries = main.Resources.MergedDictionaries;
            if (state.Equals(lastSettings) && dictionaries.Count > 0 && dictionaries[0] == activeResources) return;
            bool windowsDark = Luminance(background) < Luminance(foreground);
            bool dark = contrast ? windowsDark : selectedTheme != null ? selectedTheme.Dark : darkOverride ?? windowsDark;
            // Match the desktop by following it, so future system changes still apply.
            NextMode = contrast || dark != windowsDark ? (bool?)null : !dark;
            bool invert = dark != windowsDark;
            var resources = CreateResources(invert ? foreground : background, invert ? background : foreground,
                accent, dark ? lightAccent : darkAccent, contrast);
            if (!contrast && selectedTheme != null) selectedTheme.Apply(resources);
            resources["DesktopMode"] = windowsDark ? "Dark mode" : "Light mode";
            SetWorkspaceColors(resources, dark, contrast, selectedTheme != null && !contrast);
            SetModeButton(resources, dark, contrast);
            resources["SwatchVisibility"] = contrast ? Visibility.Collapsed : Visibility.Visible;
            resources["ContrastNoticeVisibility"] = contrast ? Visibility.Visible : Visibility.Collapsed;
            resources["AdvancedEffects"] = state.effects;
            resources["TextScale"] = state.scale;
            resources["ProgressMotion"] = state.motion;
            resources["WindowIcon"] = WindowIcon((Brush)resources["Selection"], (Brush)resources["SelectionText"]);
            activeResources = resources;
            lastSettings = state;
            if (dictionaries.Count == 0) dictionaries.Add(resources);
            else dictionaries[0] = resources;
            RefreshFrame(main);
        }

        private static double Channel(byte value)
        {
            double s = value / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        private static ImageSource WindowIcon(Brush accent, Brush ink)
        {
            var shape = new DrawingGroup();
            using (var drawing = shape.Open())
            {
                drawing.DrawRoundedRectangle(accent, null, new Rect(0, 0, 48, 48), 10, 10);
                drawing.DrawRoundedRectangle(ink, null, new Rect(10, 12, 28, 5), 2, 2);
                drawing.DrawRoundedRectangle(ink, null, new Rect(13, 21, 22, 5), 2, 2);
                drawing.DrawRoundedRectangle(ink, null, new Rect(17, 30, 14, 5), 2, 2);
            }
            var icon = new DrawingImage(shape);
            icon.Freeze();
            return icon;
        }

        private static double Luminance(Color c)
        {
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }

        private static Color Blend(Color basis, Color tint, double amount)
        {
            return Color.FromRgb((byte)(basis.R + (tint.R - basis.R) * amount),
                (byte)(basis.G + (tint.G - basis.G) * amount), (byte)(basis.B + (tint.B - basis.B) * amount));
        }

        private static void Brush(ResourceDictionary resources, Color color, params object[] keys)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            foreach (var key in keys) resources[key] = brush;
        }

        private ResourceDictionary CreateResources(Color bg, Color fg, Color accent, Color variant, bool contrast)
        {
            var r = new ResourceDictionary();
            bool dark = Luminance(bg) < Luminance(fg);
            r["DarkFrame"] = dark && !contrast;
            r["ContrastLabelVisibility"] = contrast ? Visibility.Visible : Visibility.Collapsed;
            if (contrast)
            {
                bg = SystemColors.WindowColor;
                fg = SystemColors.WindowTextColor;
                accent = SystemColors.HighlightColor;
                variant = SystemColors.HotTrackColor;
            }
            Color surface = contrast ? bg : Blend(bg, fg, dark ? .105 : .035);
            Color control = contrast ? SystemColors.ControlColor : Blend(bg, fg, dark ? .18 : .065);
            Color edge = contrast ? fg : Blend(bg, fg, .43);
            double level = Luminance(accent) + .05;
            Color ink = contrast ? SystemColors.HighlightTextColor :
                (level / .05 >= 1.05 / level ? Colors.Black : Colors.White);
            Brush(r, bg, "WindowSurface", "InputSurface", SystemColors.WindowBrushKey);
            Brush(r, surface, "Surface", "PopupSurface", "StatusNeutral", SystemColors.MenuBrushKey);
            Brush(r, control, "ButtonSurface", "HeaderSurface", SystemColors.ControlBrushKey,
                SystemColors.ScrollBarBrushKey);
            Brush(r, contrast ? SystemColors.ControlTextColor : fg, "ButtonText", SystemColors.ControlTextBrushKey);
            Brush(r, fg, "Text", "HeadingText", "ArrowBrush", "ConflictText", "ErrorText",
                SystemColors.WindowTextBrushKey, SystemColors.MenuTextBrushKey);
            Brush(r, contrast ? fg : Blend(fg, bg, .25), "Muted");
            Brush(r, contrast ? SystemColors.GrayTextColor : Blend(fg, bg, .38), SystemColors.GrayTextBrushKey);
            Brush(r, edge, "InputBorder", "SurfaceBorder", "GridLine", SystemColors.ControlDarkBrushKey);
            Brush(r, accent, "Selection", SystemColors.HighlightBrushKey);
            Brush(r, ink, "SelectionText", SystemColors.HighlightTextBrushKey);
            Brush(r, contrast ? SystemColors.InactiveSelectionHighlightBrush.Color : Blend(surface, variant, .20),
                SystemColors.InactiveSelectionHighlightBrushKey);
            Brush(r, contrast ? SystemColors.InactiveSelectionHighlightTextBrush.Color : fg,
                SystemColors.InactiveSelectionHighlightTextBrushKey);
            Brush(r, variant, "AccentEdge");
            Brush(r, contrast ? bg : Blend(surface, fg, .035), "AlternateRow");
            Brush(r, contrast ? bg : Blend(surface, variant, .2), "OptionSelection", "StatusMove");
            Brush(r, contrast ? bg : DuplicateTint(surface, dark), "DuplicateRow", "StatusMoved");
            Brush(r, contrast ? bg : ConflictTint(surface, dark), "ConflictRow", "StatusFailed");
            Brush(r, contrast ? bg : Blend(surface, variant, .14), "StatusReview");
            var tint = ink == Colors.Black ? Colors.White : Colors.Black;
            Brush(r, contrast ? accent : Blend(accent, tint, .1), "ActionHover");
            Brush(r, contrast ? accent : Blend(accent, tint, .2), "ActionPressed");
            r["DisabledText"] = r[SystemColors.GrayTextBrushKey];
            r["SuccessText"] = r["WarningText"] = r["InfoText"] = r["Text"];
            r["HeaderText"] = r["InputText"] = r["OptionText"] = r["Text"];
            r["HeaderSecondaryText"] = r["Muted"];
            r["HoverText"] = r["PressedText"] = r["SelectionText"];
            r["ControlBorder"] = r["InputBorder"];
            r["SelectedBorder"] = r["AccentEdge"];
            return r;
        }

        private static bool Readable(Color color, Color background)
        {
            double surface = Luminance(background) + .05;
            double ink = Luminance(color) + .05;
            return Math.Max(ink, surface) / Math.Min(ink, surface) >= 4.5;
        }

        private static Color Legible(Color color, Color background, Color stripe, Color text)
        {
            for (int i = 0; i < 12; i++)
            {
                if (Readable(color, background) && Readable(color, stripe)) return color;
                color = Blend(color, text, .18);
            }
            return text;
        }

        // Derive the workspace from the active palette after applying any imported roles.
        private static void SetWorkspaceColors(ResourceDictionary r, bool dark, bool contrast, bool custom)
        {
            Func<string, Color> color = key => ((SolidColorBrush)r[key]).Color;
            Color text = color("Text"), surface = color("Surface");
            Color panel = contrast || custom ? surface : Blend(surface, text, dark ? .045 : .018);
            Color stripe = color("AlternateRow");
            if (!custom || stripe == surface || !Readable(text, stripe))
                stripe = Blend(surface, text, dark ? .09 : .06);
            Brush(r, contrast ? surface : stripe, "ScanAlternateRow");
            Color accent = color(custom ? "Selection" : "AccentEdge");
            Color link = contrast ? text : Legible(accent, panel, stripe, text);
            Brush(r, panel, "PanelBrush");
            Brush(r, contrast ? text : Blend(surface, text, .12), "RuleBrush");
            Brush(r, contrast ? text : Blend(surface, text, .072), "RowRuleBrush");
            Brush(r, link, "LinkBrush", "HighBrush");
            Brush(r, contrast ? text : Legible(custom ? color("InfoText") :
                (dark ? Colors.LightSteelBlue : Colors.SlateBlue), panel, stripe, text), "GigasBrush");
            Brush(r, contrast ? text : Legible(custom ? color("SuccessText") :
                (dark ? Colors.MediumAquamarine : Colors.SeaGreen), panel, stripe, text), "LowBrush");
            Brush(r, contrast ? text : Legible(custom ? color("WarningText") :
                (dark ? Colors.NavajoWhite : Colors.SaddleBrown), panel, stripe, text), "WarningBrush");
            Brush(r, contrast ? SystemColors.HighlightColor :
                (custom ? color("OptionSelection") : Blend(surface, accent, .28)), "RowSelection");
            Brush(r, contrast ? SystemColors.HighlightTextColor :
                (custom ? color("OptionText") : text), "RowSelectionText");
        }

        // Duplicate and empty-folder rows keep their organizer-specific green and red cues.
        private static Color DuplicateTint(Color surface, bool dark)
        {
            return Blend(surface, dark ? Colors.LightGreen : Colors.ForestGreen, .28);
        }

        private static Color ConflictTint(Color surface, bool dark)
        {
            return Blend(surface, dark ? Colors.LightCoral : Colors.Firebrick, .28);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int bytes);

        private static void RefreshFrame(Window window)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = Equals(window.TryFindResource("DarkFrame"), true) ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            // Let DWM render the non-client backdrop when transparency effects are enabled.
            int backdrop = Equals(window.TryFindResource("AdvancedEffects"), true) ? 2 : 1;
            DwmSetWindowAttribute(hwnd, 38, ref backdrop, sizeof(int));
            ScaleContent(window, (double)window.FindResource("TextScale"));
            foreach (Window dialog in window.OwnedWindows) RefreshFrame(dialog);
        }

        private static void ScaleContent(Window window, double scale)
        {
            // Keep dialogs with their own scrolling regions bounded.
            var panel = window.Content as FrameworkElement;
            if (panel != null && (panel.Name == "ThemeGallery" || panel.Name == "LicenseBody"))
            {
                panel.LayoutTransform = scale > 1 ? new ScaleTransform(scale, scale) : Transform.Identity;
                return;
            }
            var host = window.Content as ScrollViewer;
            if (host == null && scale <= 1) return;
            if (host == null)
            {
                var body = (FrameworkElement)window.Content;
                window.Content = null;
                host = new ScrollViewer { Content = body };
                window.Content = host;
            }
            var content = (FrameworkElement)host.Content;
            content.LayoutTransform = scale > 1 ? new ScaleTransform(scale, scale) : Transform.Identity;
            host.HorizontalScrollBarVisibility = host.VerticalScrollBarVisibility =
                scale > 1 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            content.MinWidth = scale > 1 ? Math.Max(0, window.MinWidth - 16) : 0;
        }
    }
}
