"""Gives a GNOME desktop that is only in memory a keyboard. Without one, no program may use the clipboard there.

It also answers for GNOME when a program asks the user whether it may press keys, because nobody is there to click. The
rest is the real thing: the portal in between, and the keys, which GNOME presses.
"""
import os
import pathlib

from gi.repository import Gio, GLib

NAME = "org.gnome.Mutter.RemoteDesktop"
bus = Gio.bus_get_sync(Gio.BusType.SESSION)


def call(path, kind, method, values=None):
    return bus.call_sync(NAME, path, kind, method, values, None, Gio.DBusCallFlags.NONE, 10000, None)


keyboard = call("/org/gnome/Mutter/RemoteDesktop", NAME, "CreateSession").unpack()[0]
call(keyboard, NAME + ".Session", "Start")


def press(method, key, down):
    call(keyboard, NAME + ".Session", method, GLib.Variant("(ub)", (key, down)))


for down in (True, False):  # Escape, because GNOME starts with its overview, where no window has the focus
    press("NotifyKeyboardKeycode", 1, down)

ASKED = Gio.DBusNodeInfo.new_for_xml("""<node>
  <interface name="org.freedesktop.impl.portal.RemoteDesktop">
    <method name="CreateSession"><arg type="o" direction="in"/><arg type="o" direction="in"/><arg type="s" direction="in"/><arg type="a{sv}" direction="in"/><arg type="u" direction="out"/><arg type="a{sv}" direction="out"/></method>
    <method name="SelectDevices"><arg type="o" direction="in"/><arg type="o" direction="in"/><arg type="s" direction="in"/><arg type="a{sv}" direction="in"/><arg type="u" direction="out"/><arg type="a{sv}" direction="out"/></method>
    <method name="Start"><arg type="o" direction="in"/><arg type="o" direction="in"/><arg type="s" direction="in"/><arg type="s" direction="in"/><arg type="a{sv}" direction="in"/><arg type="u" direction="out"/><arg type="a{sv}" direction="out"/></method>
    <method name="NotifyKeyboardKeycode"><arg type="o" direction="in"/><arg type="a{sv}" direction="in"/><arg type="i" direction="in"/><arg type="u" direction="in"/></method>
    <method name="NotifyKeyboardKeysym"><arg type="o" direction="in"/><arg type="a{sv}" direction="in"/><arg type="i" direction="in"/><arg type="u" direction="in"/></method>
    <property name="AvailableDeviceTypes" type="u" access="read"/>
    <property name="version" type="u" access="read"/>
  </interface>
</node>""")


def asked(_bus, _sender, _path, _kind, method, values, answer):
    if method.startswith("Notify"):
        key, state = values.unpack()[2:]
        press(method, key, state == 1)
        answer.return_value(None)
        return
    print(f"The desktop was asked: {method}", flush=True)
    results = {"devices": GLib.Variant("u", 1), "persist_mode": GLib.Variant("u", 2),
               "restore_data": GLib.Variant("(suv)", ("check", 1, GLib.Variant("s", "yes")))} if method == "Start" else {}
    answer.return_value(GLib.Variant("(ua{sv})", (0, results)))


def known(_bus, _sender, _path, _kind, name):
    return GLib.Variant("u", 1 if name == "AvailableDeviceTypes" else 2)


bus.register_object("/org/freedesktop/portal/desktop", ASKED.interfaces[0], asked, known, None)
Gio.bus_own_name_on_connection(bus, "org.freedesktop.impl.portal.desktop.check", Gio.BusNameOwnerFlags.NONE, None, None)
folder = pathlib.Path(os.environ.get("XDG_CONFIG_HOME", pathlib.Path.home() / ".config")) / "xdg-desktop-portal"
folder.mkdir(parents=True, exist_ok=True)
(folder / "portals.conf").write_text("[preferred]\ndefault=none\norg.freedesktop.impl.portal.RemoteDesktop=check\n")

print("The desktop has a keyboard.", flush=True)
GLib.MainLoop().run()
