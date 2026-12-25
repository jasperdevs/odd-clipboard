// The same as target.py for macOS, where Python often comes without windows: a text box, which writes what is in it to a file.
import AppKit

let path = CommandLine.arguments[1]
let app = NSApplication.shared
app.setActivationPolicy(.regular)

// ⌘V only works in programs with a menu that has it.
let menu = NSMenu(), item = NSMenuItem(), edit = NSMenu(title: "Edit")
edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
item.submenu = edit
menu.addItem(item)
app.mainMenu = menu

let window = NSWindow(contentRect: NSRect(x: 100, y: 400, width: 500, height: 300), styleMask: [.titled, .closable], backing: .buffered, defer: false)
window.title = "Paste target"
let text = NSTextView(frame: window.contentView!.bounds)
text.isRichText = false
window.contentView!.addSubview(text)
window.makeKeyAndOrderFront(nil)
window.makeFirstResponder(text)
app.activate(ignoringOtherApps: true)

Timer.scheduledTimer(withTimeInterval: 0.1, repeats: true) { _ in
    // Questions of the system come up now and then on a runner, and take the front. OddClipboard may have it.
    if !app.isActive, NSWorkspace.shared.frontmostApplication?.bundleIdentifier?.hasPrefix("com.apple.") ?? true { app.activate(ignoringOtherApps: true); window.makeKeyAndOrderFront(nil) }
    try? text.string.write(toFile: path, atomically: true, encoding: .utf8)
}
Timer.scheduledTimer(withTimeInterval: 60, repeats: false) { _ in app.terminate(nil) }
app.run()
