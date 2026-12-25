"""A window with a text box, which writes what is in it to a file. SystemCheck pastes into it."""
import sys
import tkinter

window = tkinter.Tk()
window.title("Paste target")
window.geometry("500x300+100+100")
text = tkinter.Text(window)
text.pack(fill="both", expand=True)


def keep():
    with open(sys.argv[1], "w", encoding="utf-8", newline="") as file:
        file.write(text.get("1.0", "end-1c"))
    window.after(100, keep)


def front():
    window.lift()
    window.attributes("-topmost", True)
    window.after(200, lambda: window.attributes("-topmost", False))
    window.focus_force()
    text.focus_set()


window.after(300, front)
window.after(600, keep)
window.after(60000, window.destroy)
window.mainloop()
