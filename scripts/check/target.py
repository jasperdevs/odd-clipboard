"""A window with a text box, which writes what is in it to a file. SystemCheck pastes into it.

target.py <file> [gtk]: with "gtk" it is a window of Wayland, else one of Tk, which only knows X on Linux.
"""
import os
import sys


last = None


def keep(text):
    global last
    if text == last:
        return
    # In one go, so that nobody reads half of it.
    with open(sys.argv[1] + ".new", "w", encoding="utf-8", newline="") as file:
        file.write(text)
    try:
        os.replace(sys.argv[1] + ".new", sys.argv[1])
        last = text
    except PermissionError:
        pass  # being read right now, so again in a moment


def gtk():
    import gi
    gi.require_version("Gdk", "3.0")
    gi.require_version("Gtk", "3.0")
    from gi.repository import Gdk, GLib, Gtk

    window = Gtk.Window(title="Paste target")
    window.set_default_size(500, 300)
    view = Gtk.TextView()
    window.add(view)
    # For the log, when nothing arrives.
    view.connect("key-press-event", lambda _, event: print(f"  the window got key {event.keyval} ({event.hardware_keycode}), modifiers {int(event.state)}", flush=True))
    view.connect("paste-clipboard", lambda *_: print("  the window pastes", flush=True))
    clipboard = Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD)

    def look():
        found, names = clipboard.wait_for_targets()
        print(f"  the window sees {[name.name() for name in names] if found else 'nothing'}, text: {clipboard.wait_for_text()!r}", flush=True)

    view.connect("key-release-event", lambda *_: GLib.timeout_add(1500, look) and False)
    window.connect("focus-in-event", lambda *_: print("  the window has the focus", flush=True))
    window.show_all()
    window.present()
    view.grab_focus()

    def write():
        text = view.get_buffer()
        keep(text.get_text(text.get_start_iter(), text.get_end_iter(), False))
        return True

    GLib.timeout_add(100, write)
    GLib.timeout_add(60000, Gtk.main_quit)
    Gtk.main()


def tk():
    import tkinter

    window = tkinter.Tk()
    window.title("Paste target")
    window.geometry("500x300+100+100")
    text = tkinter.Text(window)
    text.pack(fill="both", expand=True)

    def write():
        keep(text.get("1.0", "end-1c"))
        window.after(100, write)

    def is_front():
        if sys.platform != "win32":
            return True
        import ctypes
        user = ctypes.windll.user32
        user.GetForegroundWindow.restype = ctypes.c_void_p
        return user.GetForegroundWindow() == int(window.frame(), 16)

    def start(attempt=0):
        # Windows does not always let a new window to the front. Without it the keys would go to another program.
        if is_front() or attempt == 40:
            write()
            return
        front()
        window.after(300, start, attempt + 1)

    def front():
        window.lift()
        window.attributes("-topmost", True)
        window.after(200, lambda: window.attributes("-topmost", False))
        window.focus_force()
        text.focus_set()

    window.after(300, front)
    window.after(600, start)
    window.after(60000, window.destroy)
    window.mainloop()


gtk() if sys.argv[2:] == ["gtk"] else tk()
