// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AnimeOrganizer
{
    internal static class LicenseInteraction
    {
        private static bool Eligible(MouseEventArgs e)
        {
            return e.StylusDevice == null && Keyboard.Modifiers == ModifierKeys.Shift &&
                e.RightButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released &&
                e.XButton1 == MouseButtonState.Released && e.XButton2 == MouseButtonState.Released;
        }

        internal static void Attach(Window owner)
        {
            var click = new LicenseClick();
            bool showing = false;
            Action cancel = delegate
            {
                if (!click.Active) return;
                click.Cancel();
                if (owner.IsMouseCaptured) owner.ReleaseMouseCapture();
            };
            owner.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (click.Active) { cancel(); return; }
                if (showing || e.ChangedButton != MouseButton.Left || Mouse.Captured != null || !Eligible(e)) return;
                var p = e.GetPosition(owner);
                if (!click.Begin(p.X, p.Y, true)) return;
                if (!owner.CaptureMouse()) { click.Cancel(); return; }
                e.Handled = true;
            };
            owner.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (!click.Active) return;
                var p = e.GetPosition(owner);
                click.Move(p.X, p.Y, Eligible(e));
                if (!click.Active && owner.IsMouseCaptured) owner.ReleaseMouseCapture();
            };
            owner.PreviewMouseUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!click.Active) return;
                var p = e.GetPosition(owner);
                bool open = click.End(p.X, p.Y, owner.IsMouseCaptured &&
                    e.ChangedButton == MouseButton.Left && Eligible(e));
                owner.ReleaseMouseCapture();
                if (!open) return;
                e.Handled = true;
                showing = true;
                try { Show(owner); }
                finally { showing = false; }
            };
            owner.LostMouseCapture += delegate { click.Cancel(); };
            owner.MouseLeave += delegate { cancel(); };
            owner.PreviewMouseWheel += delegate { cancel(); };
            owner.Deactivated += delegate { cancel(); };
            owner.LostKeyboardFocus += delegate { cancel(); };
            owner.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.LeftShift && e.Key != Key.RightShift) cancel();
            };
            owner.PreviewKeyUp += delegate { cancel(); };
        }

        internal static void Show(Window owner)
        {
            var body = new DockPanel { Name = "LicenseBody", Margin = new Thickness(18) };
            var dialog = ReviewWindows.Dialog(owner, Program.Title + " License", body, 646, 520);
            dialog.MinWidth = 380;
            dialog.MinHeight = 300;
            var heading = ReviewWindows.Heading("MIT + Commons Clause");
            DockPanel.SetDock(heading, Dock.Top);
            body.Children.Add(heading);
            var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var close = ReviewWindows.Action(owner, "Close");
            close.MinWidth = 86;
            close.IsCancel = true;
            close.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(close, Dock.Right);
            footer.Children.Add(close);
            footer.Children.Add(ReviewWindows.Text("MediaInfo license in app/MediaInfo.License.html"));
            DockPanel.SetDock(footer, Dock.Bottom);
            body.Children.Add(footer);
            var text = new TextBox
            {
                Text = LicenseClick.Text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10),
                Margin = new Thickness(0, 12, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            AutomationProperties.SetName(text, "License text");
            body.Children.Add(text);
            dialog.Loaded += delegate { text.ScrollToHome(); close.Focus(); };
            dialog.ShowDialog();
        }
    }
}
