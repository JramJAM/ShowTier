using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;

namespace AnimeOrganizer
{
    internal static class ThemePicker
    {
        internal static readonly string[] SampleRoles = {
            "WindowSurface", "Surface", "HeaderSurface", "Text", "Muted", "Selection", "AccentDetail", "InputBorder"
        };

        private sealed class Choice
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string Description { get; set; }
        }

        internal static Window Create(Window owner, SystemAppearance appearance, Action<string> select)
        {
            FrameworkElement body;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemePicker.xaml"))
                body = (FrameworkElement)XamlReader.Load(stream);
            var window = ReviewWindows.Dialog(owner, "Appearance", body, 810, 640);
            var list = (ListBox)body.FindName("ThemeCards");
            var choices = new List<Choice> { new Choice { Id = ThemeLibrary.SystemDefault, Name = "System Default",
                Description = "Follow the Windows app mode and accent color." } };
            foreach (var p in appearance.Library.Themes)
                choices.Add(new Choice { Id = p.Id, Name = p.Name, Description = p.Description });
            foreach (var family in appearance.Library.Themes.GroupBy(p => p.Family).Where(g => g.Count() == 2))
                choices.Add(new Choice { Id = ThemeLibrary.FamilyPrefix + family.Key, Name = family.First().Name + " · Auto",
                    Description = "Follow Windows and switch between " + string.Join(" and ", family.Select(p => p.Name)) + "." });
            foreach (var choice in choices)
            {
                var item = new ListBoxItem { Content = choice, DataContext = choice };
                AutomationProperties.SetName(item, choice.Name);
                AutomationProperties.SetHelpText(item, choice.Description);
                list.Items.Add(item);
                if (choice.Id == appearance.SelectedId) item.IsSelected = true;
            }
            var current = (TextBlock)body.FindName("CurrentTheme");
            Action refresh = delegate
            {
                bool contrast = (bool)owner.FindResource("ContrastMode");
                foreach (ListBoxItem item in list.Items)
                {
                    var choice = (Choice)item.Content;
                    var palette = contrast ? null : appearance.Library.Resolve(choice.Id, appearance.WindowsDark);
                    if (item.Tag == palette) continue;
                    item.Tag = palette;
                    item.Resources.Clear();
                    if (palette == null) continue;
                    var colors = SystemAppearance.CreatePaletteResources(palette);
                    foreach (string role in SampleRoles) item.Resources["Sample" + role] = colors[role];
                }
                var selected = choices.FirstOrDefault(c => c.Id == appearance.SelectedId);
                string name = selected == null ? (appearance.SelectedId == ThemeLibrary.Dark ? "Windows dark" : "Windows light") : selected.Name;
                current.Text = contrast ? name + " · Windows contrast theme active" : name;
            };
            refresh();
            list.SelectionChanged += delegate
            {
                var item = list.SelectedItem as ListBoxItem;
                if (item != null) select(((Choice)item.Content).Id);
            };
            appearance.Changed += refresh;
            window.Closed += delegate { appearance.Changed -= refresh; };
            window.Loaded += delegate
            {
                var item = list.SelectedItem as ListBoxItem;
                if (item != null) { list.ScrollIntoView(item); item.Focus(); }
            };
            return window;
        }
    }
}
