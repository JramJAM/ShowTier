using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.UI.ViewManagement;

namespace AnimeOrganizer
{
    // WPF 4.8 system brushes alone do not track the Windows app-mode preference.
    internal sealed class SystemAppearance
    {
        private readonly Window main;
        private readonly UISettings settings = new UISettings();
        internal readonly ThemeLibrary Library;
        internal string SelectedId { get; private set; }
        internal bool WindowsDark { get; private set; }
        internal event Action Changed;
        private object lastSettings;
        private ResourceDictionary activeResources;
        private bool pending;
        private bool closed;

        internal SystemAppearance(Window main, ThemeLibrary library, string selected)
        {
            this.main = main;
            Library = library;
            SelectedId = library.Normalize(selected);
            Attach(main);
            ReadWindows();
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

        internal void Select(string id)
        {
            SelectedId = Library.Normalize(id);
            ReadWindows();
        }

        internal string OppositeMode()
        {
            bool dark = !(bool)main.FindResource("DarkFrame");
            var active = Library.Resolve(SelectedId, WindowsDark);
            if (active != null)
            {
                var companion = Library.Resolve(ThemeLibrary.FamilyPrefix + active.Family, dark);
                if (companion != null) return companion.Id;
            }
            return dark ? ThemeLibrary.Dark : ThemeLibrary.Light;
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
            WindowsDark = Luminance(background) < Luminance(foreground);
            bool dark = WindowsDark;
            var state = new { background, foreground, accent, lightAccent, darkAccent, contrast, SelectedId,
                effects = advancedEffects && !contrast, scale, motion };
            var dictionaries = main.Resources.MergedDictionaries;
            if (state.Equals(lastSettings) && dictionaries.Count > 0 && dictionaries[0] == activeResources) return;
            var windows = CreateResources(background, foreground, accent, dark ? lightAccent : darkAccent, contrast);
            var resources = windows;
            if (!contrast && (SelectedId == ThemeLibrary.Dark || SelectedId == ThemeLibrary.Light) &&
                (SelectedId == ThemeLibrary.Dark) != dark)
            {
                resources = CreateResources(foreground, background, accent, dark ? darkAccent : lightAccent, false);
            }
            var palette = Library.Resolve(SelectedId, WindowsDark);
            if (!contrast && palette != null)
            {
                resources = CreatePaletteResources(palette);
                var other = Library.Resolve(ThemeLibrary.FamilyPrefix + palette.Family, palette.Appearance != "dark");
                resources["ModeAction"] = other == null
                    ? "Switch to Windows " + (palette.Appearance == "dark" ? "light" : "dark") + " mode"
                    : "Switch to " + other.Name;
            }
            foreach (string role in ThemePicker.SampleRoles) resources["Sample" + role] = windows[role];
            resources["AdvancedEffects"] = state.effects;
            resources["TextScale"] = state.scale;
            resources["ProgressMotion"] = state.motion;
            resources["WindowIcon"] = WindowIcon((Brush)resources["Selection"], (Brush)resources["SelectionText"]);
            activeResources = resources;
            lastSettings = state;
            if (dictionaries.Count == 0) dictionaries.Add(resources);
            else dictionaries[0] = resources;
            RefreshFrame(main);
            if (Changed != null) Changed();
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
            r["ContrastMode"] = contrast;
            r["ContrastLabelVisibility"] = contrast ? Visibility.Visible : Visibility.Collapsed;
            if (contrast)
            {
                bg = SystemColors.WindowColor;
                fg = SystemColors.WindowTextColor;
                accent = SystemColors.HighlightColor;
                variant = SystemColors.HotTrackColor;
            }
            bool darkSurface = Luminance(bg) < Luminance(fg);
            r["ModeGlyph"] = darkSurface ? "\uE708" : "\uE706";
            r["ModeAction"] = contrast ? "Windows contrast theme is active" :
                (darkSurface ? "Switch to light mode" : "Switch to dark mode");
            r["CanSwitchMode"] = !contrast;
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
            // Windows exposes no success/error pair through UISettings. Use the catalog's first matching
            // variant for these two organizer-specific cues, and keep the system surfaces and accent.
            var feedback = Library.Themes.FirstOrDefault(p => p.Appearance == (dark ? "dark" : "light"));
            var positive = feedback == null ? fg : feedback.Colors["success"];
            var negative = feedback == null ? fg : feedback.Colors["error"];
            if (feedback == null) r["ContrastLabelVisibility"] = Visibility.Visible;
            Brush(r, contrast ? bg : Blend(surface, positive, .28), "DuplicateRow", "StatusMoved");
            Brush(r, contrast ? bg : Blend(surface, negative, .28), "ConflictRow", "StatusFailed");
            Brush(r, contrast ? bg : Blend(surface, variant, .14), "StatusReview");
            var tint = ink == Colors.Black ? Colors.White : Colors.Black;
            Brush(r, contrast ? accent : Blend(accent, tint, .1), "ActionHover");
            Brush(r, contrast ? accent : Blend(accent, tint, .2), "ActionPressed");
            r["DisabledText"] = r[SystemColors.GrayTextBrushKey];
            r["AccentDetail"] = r["AccentEdge"];
            r["SecondaryInk"] = r["Muted"];
            r["SuccessText"] = r["WarningText"] = r["InfoText"] = r["Text"];
            r["ModalOverlay"] = Brushes.Transparent;
            return r;
        }

        internal static ResourceDictionary CreatePaletteResources(Palette p)
        {
            var c = p.Colors;
            var r = new ResourceDictionary();
            bool dark = p.Appearance == "dark";
            r["DarkFrame"] = dark;
            r["ContrastMode"] = false;
            r["CustomCaption"] = true;
            r["ContrastLabelVisibility"] = Visibility.Collapsed;
            r["ModeGlyph"] = dark ? "\uE708" : "\uE706";
            r["CanSwitchMode"] = true;
            Brush(r, c["background"], "WindowSurface", SystemColors.WindowBrushKey);
            Brush(r, c["surface"], "Surface", "StatusNeutral");
            Brush(r, c["surfaceSecondary"], "InputSurface", "AlternateRow", "HeaderSurface", SystemColors.ScrollBarBrushKey);
            Brush(r, c["surfaceElevated"], "ButtonSurface", "PopupSurface", SystemColors.MenuBrushKey, SystemColors.ControlBrushKey);
            Brush(r, c["textPrimary"], "Text", "HeadingText", "ButtonText", "ArrowBrush", SystemColors.ControlTextBrushKey,
                SystemColors.WindowTextBrushKey, SystemColors.MenuTextBrushKey, SystemColors.HighlightTextBrushKey,
                SystemColors.InactiveSelectionHighlightTextBrushKey);
            Brush(r, c["textSecondaryAccessible"], "Muted");
            Brush(r, c["textSecondary"], "SecondaryInk");
            Brush(r, c["textDisabled"], "DisabledText", SystemColors.GrayTextBrushKey);
            Brush(r, c["border"], "SurfaceBorder", "GridLine");
            Brush(r, c["borderStrong"], "InputBorder", SystemColors.ControlDarkBrushKey);
            Brush(r, c["accentPrimary"], "Selection");
            Brush(r, c["accentHover"], "ActionHover");
            Brush(r, c["accentActive"], "ActionPressed");
            Brush(r, c["accentForeground"], "SelectionText");
            Brush(r, c["accentSecondary"], "AccentDetail");
            Brush(r, c["focusRing"], "AccentEdge");
            Brush(r, c["selectionBackground"], "OptionSelection", SystemColors.HighlightBrushKey,
                SystemColors.InactiveSelectionHighlightBrushKey);
            Brush(r, c["success"], "SuccessText");
            Brush(r, c["warning"], "WarningText");
            Brush(r, c["error"], "ErrorText", "ConflictText");
            Brush(r, c["information"], "InfoText");
            Brush(r, c["overlay"], "ModalOverlay");
            // Tinted rows preserve the organizer's duplicate and conflict cues. Status ink uses an opaque surface.
            Brush(r, Blend(c["surface"], c["success"], .16), "DuplicateRow");
            Brush(r, Blend(c["surface"], c["error"], .16), "ConflictRow");
            foreach (string key in new[] { "StatusMove", "StatusMoved", "StatusFailed", "StatusReview" })
                r[key] = r["StatusNeutral"];
            return r;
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
            bool custom = Equals(window.TryFindResource("CustomCaption"), true);
            SetFrameColor(window, hwnd, 34, "SurfaceBorder", custom);
            SetFrameColor(window, hwnd, 35, "HeaderSurface", custom);
            SetFrameColor(window, hwnd, 36, "Text", custom);
            // Let DWM render the non-client backdrop when transparency effects are enabled.
            int backdrop = Equals(window.TryFindResource("AdvancedEffects"), true) ? 2 : 1;
            DwmSetWindowAttribute(hwnd, 38, ref backdrop, sizeof(int));
            ScaleContent(window, (double)window.FindResource("TextScale"));
            foreach (Window dialog in window.OwnedWindows) RefreshFrame(dialog);
        }

        private static void SetFrameColor(Window window, IntPtr hwnd, int attribute, string role, bool custom)
        {
            int value = -1; // DWMWA_COLOR_DEFAULT restores Windows non-client rendering.
            if (custom)
            {
                var c = ((SolidColorBrush)window.FindResource(role)).Color;
                value = c.R | (c.G << 8) | (c.B << 16);
            }
            DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        }

        private sealed class ModalShade : Adorner
        {
            private static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill",
                typeof(Brush), typeof(ModalShade), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
            internal ModalShade(UIElement body) : base(body)
            {
                IsHitTestVisible = false;
                SetResourceReference(FillProperty, "ModalOverlay");
            }
            protected override void OnRender(DrawingContext context)
            {
                context.DrawRectangle((Brush)GetValue(FillProperty), null, new Rect(AdornedElement.RenderSize));
            }
        }

        internal static bool? ShowModal(Window dialog)
        {
            var body = dialog.Owner.Content as UIElement;
            var layer = body == null ? null : AdornerLayer.GetAdornerLayer(body);
            var shade = layer == null ? null : new ModalShade(body);
            if (layer != null) layer.Add(shade);
            try { return dialog.ShowDialog(); }
            finally { if (layer != null) layer.Remove(shade); }
        }

        private static void ScaleContent(Window window, double scale)
        {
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
