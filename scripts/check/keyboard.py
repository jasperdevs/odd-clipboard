"""Gives a GNOME desktop that is only in memory a keyboard. Without one, no program may use the clipboard there."""
from gi.repository import Gio, GLib

NAME = "org.gnome.Mutter.RemoteDesktop"
bus = Gio.bus_get_sync(Gio.BusType.SESSION)


def call(path, kind, method, values=None):
    return bus.call_sync(NAME, path, kind, method, values, None, Gio.DBusCallFlags.NONE, 10000, None)


session = call("/org/gnome/Mutter/RemoteDesktop", NAME, "CreateSession").unpack()[0]
call(session, NAME + ".Session", "Start")
for down in (True, False):  # Escape, because GNOME starts with its overview, where no window has the focus
    call(session, NAME + ".Session", "NotifyKeyboardKeycode", GLib.Variant("(ub)", (1, down)))
print("The desktop has a keyboard.", flush=True)
GLib.MainLoop().run()
