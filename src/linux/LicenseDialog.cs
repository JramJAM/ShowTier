// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using Gtk;
using static AnimeOrganizer.Widgets;
using static Gdk.ModifierType;

namespace AnimeOrganizer
{
    internal sealed partial class ShowTierWindow
    {
        private readonly LicenseClick licenseClick = new LicenseClick();
        private bool showingLicense;

        private static bool ShiftOnly(Gdk.ModifierType state, bool pressed)
        {
            // Ignore Caps Lock and the usual Num Lock bit.
            return (state & ModifierMask & ~(LockMask | Mod2Mask)) ==
                (pressed ? ShiftMask | Button1Mask : ShiftMask);
        }

        private static bool PrimaryMouse(Gdk.EventButton button)
        {
            if (button.Button != 1 || Gdk.EventHelper.GetPointerEmulated(button)) return false;
            return Gdk.EventHelper.GetSourceDevice(button)?.Source is
                Gdk.InputSource.Mouse or Gdk.InputSource.Touchpad or Gdk.InputSource.Trackpoint;
        }

        private void ConfigureLicenseClick(Box body)
        {
            // GTK implicitly grabs the pointer on press. Keep all motion samples
            // during a candidate click so leaving and returning cancels it.
            bool compress = true;
            void CancelClick()
            {
                if (!licenseClick.Active) return;
                licenseClick.Cancel();
                Window.Window.EventCompression = compress;
            }
            Window.GrabNotify += delegate { CancelClick(); };
            Window.Unmapped += delegate { CancelClick(); };
            Window.WidgetEvent += (_, args) => {
                var ev = args.Event;
                if (!licenseClick.Active && ev.Type != Gdk.EventType.ButtonPress) return;

                // The box allocation excludes its border and any client-side
                // title bar. Measure from the client corner in GTK logical units.
                double x = body.Allocation.X - body.BorderWidth;
                double y = body.Allocation.Y - body.BorderWidth;
                switch (ev.Type)
                {
                    case Gdk.EventType.ButtonPress:
                        var down = (Gdk.EventButton)ev;
                        if (licenseClick.Active) { CancelClick(); return; }
                        if (showingLicense || down.Window != Window.Window ||
                            !ShiftOnly(down.State, false) || !PrimaryMouse(down)) return;
                        if (licenseClick.Begin(down.X - x, down.Y - y, true))
                        {
                            compress = Window.Window.EventCompression;
                            Window.Window.EventCompression = false;
                            args.RetVal = true;
                        }
                        break;
                    case Gdk.EventType.MotionNotify:
                        var move = (Gdk.EventMotion)ev;
                        licenseClick.Move(move.X - x, move.Y - y,
                            move.Window == Window.Window && ShiftOnly(move.State & ~Button1Mask, false));
                        if (!licenseClick.Active) Window.Window.EventCompression = compress;
                        break;
                    case Gdk.EventType.ButtonRelease:
                        var up = (Gdk.EventButton)ev;
                        Window.Window.EventCompression = compress;
                        if (licenseClick.End(up.X - x, up.Y - y, up.Window == Window.Window &&
                            PrimaryMouse(up) && ShiftOnly(up.State & ~Button1Mask, false)))
                        {
                            args.RetVal = true;
                            ShowLicense();
                        }
                        break;
                    case Gdk.EventType.KeyPress:
                        var key = ((Gdk.EventKey)ev).Key;
                        if (key != Gdk.Key.Shift_L && key != Gdk.Key.Shift_R) CancelClick();
                        break;
                    case Gdk.EventType.KeyRelease:
                    case Gdk.EventType.LeaveNotify:
                    case Gdk.EventType.FocusChange:
                    case Gdk.EventType.GrabBroken:
                    case Gdk.EventType.Scroll:
                    case Gdk.EventType.TouchBegin:
                        CancelClick();
                        break;
                }
            };
        }

        private void ShowLicense()
        {
            if (showingLicense) return;
            var dialog = Sheet(Window, "JAM ShowTier License", 646, 520);
            showingLicense = true;
            try
            {
                dialog.SetPosition(WindowPosition.CenterOnParent);
                dialog.SetSizeRequest(380, 300);
                dialog.Resizable = true;
                dialog.ContentArea.PackStart(Heading("MIT + Commons Clause"), false, false, 0);
                var text = new TextView { Editable = false, WrapMode = WrapMode.WordChar,
                    LeftMargin = 10, RightMargin = 10, TopMargin = 8, BottomMargin = 8 };
                text.Accessible.Name = "JAM ShowTier license";
                text.Buffer.Text = LicenseClick.Text;
                text.Buffer.PlaceCursor(text.Buffer.StartIter);
                dialog.ContentArea.PackStart(Scroll(text), true, true, 0);
                dialog.ContentArea.PackStart(Text("For GtkSharp and related libraries, see app/GtkSharp.LICENSE " +
                    "and app/GtkSharp.NOTICE.", true), false, false, 0);
                dialog.ShowAll();
                dialog.Run();
            }
            finally
            {
                Widgets.CloseDialog(dialog);
                showingLicense = false;
            }
        }
    }
}
