// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.IO;
using System.Threading;
using Gtk;

namespace AnimeOrganizer
{
    internal static class Desktop
    {
        // Keep asynchronous UI continuations on GTK's main loop, including
        // inside modal dialogs. File enumeration, hashing and moves run on workers.
        private sealed class GtkContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object state)
            {
                Application.Invoke(delegate { callback(state); });
            }
        }

        public static int Main(string[] args)
        {
            const string title = "JAM ShowTier";
            GLib.Global.ApplicationName = title;
            Application.Init();
            SynchronizationContext.SetSynchronizationContext(new GtkContext());
            try
            {
                Directory.CreateDirectory(LocalData.Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                using var instance = new FileStream(Path.Combine(LocalData.Root, "instance.lock"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                var app = new ShowTierWindow();
                app.Window.Show();
                app.UpdateButtons();
#if DESKTOP_TESTS
                GLib.Idle.Add(delegate { app.RunChecks(); return false; });
#else
                if (args.Length == 1 && args[0] == "--check-startup")
                    GLib.Timeout.Add(400, delegate {
                        Environment.ExitCode = app.Window.IsMapped && app.Window.IsRealized ? 0 : 1;
                        app.Window.Destroy();
                        return false;
                    });
#endif
                Application.Run();
                return Environment.ExitCode;
            }
            catch (Exception ex)
            {
                string message = ex is IOException io && io.HResult == 11
                    ? "JAM ShowTier is already open." : ex.GetBaseException().Message;
                var error = new MessageDialog(null, DialogFlags.Modal, MessageType.Error, ButtonsType.Close, false, "{0}", message);
                error.Title = title;
                error.Run();
                Widgets.CloseDialog(error);
                return 1;
            }
        }
    }

    internal static class Widgets
    {
        [System.Runtime.InteropServices.DllImport("libgobject-2.0.so.0")]
        private static extern IntPtr g_object_ref(IntPtr instance);

        internal static void CloseDialog(Dialog dialog)
        {
            // GTK 3 drops the native top-level reference on Destroy. Keep the object
            // alive until GtkSharp detaches its toggle reference, then release it now.
            g_object_ref(dialog.Handle);
            dialog.Destroy();
            dialog.Dispose();
        }

        internal static Box Stack(int gap = 8) => new Box(Orientation.Vertical, gap);
        internal static Box Line(int gap = 6) => new Box(Orientation.Horizontal, gap);

        internal static Label Text(string text, bool wrap = false)
        {
            return new Label(text) { Xalign = 0, Wrap = wrap, MaxWidthChars = wrap ? 42 : -1,
                LineWrapMode = Pango.WrapMode.WordChar };
        }

        internal static Label Heading(string text) =>
            new Label { Markup = "<b>" + GLib.Markup.EscapeText(text) + "</b>", Xalign = 0 };

        internal static Button Command(string label, System.Action action)
        {
            var button = new Button(label) { UseUnderline = true };
            button.Clicked += delegate { action(); };
            return button;
        }

        internal static ComboBoxText Options(string name, params string[] options)
        {
            var combo = new ComboBoxText();
            combo.Accessible.Name = name;
            foreach (var item in options) combo.AppendText(item);
            if (options.Length != 0) combo.Active = 0;
            return combo;
        }

        internal static ScrolledWindow Scroll(Widget child)
        {
            var scroll = new ScrolledWindow { ShadowType = ShadowType.In };
            scroll.Add(child);
            return scroll;
        }

        internal static bool Confirm(Window owner, string title, string text)
        {
            var dialog = new MessageDialog(owner, DialogFlags.Modal, MessageType.Question,
                ButtonsType.YesNo, false, "{0}", text) { Title = title, DefaultResponse = ResponseType.No };
            var result = (ResponseType)dialog.Run();
            Widgets.CloseDialog(dialog);
            return result == ResponseType.Yes;
        }

        internal static void Error(Window owner, string title, Exception error)
        {
            var dialog = new MessageDialog(owner, DialogFlags.Modal, MessageType.Error,
                ButtonsType.Close, false, "{0}", error.Message) { Title = title };
            dialog.Run();
            Widgets.CloseDialog(dialog);
        }

        internal static Dialog Sheet(Window owner, string title, int width, int height)
        {
            var dialog = new Dialog { Title = title, Modal = true, TransientFor = owner,
                DestroyWithParent = true, BorderWidth = 10 };
            dialog.ContentArea.Spacing = 8;
            dialog.SetDefaultSize(width, height);
            dialog.AddButton("_Close", ResponseType.Close);
            return dialog;
        }

        internal static TreeView Table(string name, params string[] headings) => Table(name, false, headings);

        internal static TreeView Table(string name, bool indexed, params string[] headings)
        {
            var table = new TreeView { HeadersVisible = true };
            table.Accessible.Name = name;
            var types = new Type[headings.Length + (indexed ? 1 : 0)];
            if (indexed) types[headings.Length] = typeof(int);
            for (int i = 0; i < headings.Length; i++)
            {
                types[i] = typeof(string);
                var cell = new CellRendererText { Ypad = 6, WrapMode = Pango.WrapMode.WordChar,
                    WrapWidth = i == 0 ? 160 : 290 };
                var column = new TreeViewColumn(headings[i], cell, "text", i)
                    { Expand = i > 0, Resizable = true, SortColumnId = i };
                table.AppendColumn(column);
            }
            table.Model = new ListStore(types);
            return table;
        }
    }
}
