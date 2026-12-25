---
title: What clipboard history apps do with your passwords
description: Password managers can mark a copy as secret. How that works, when it doesn't, and how to keep a password out of your history.
date: 2026-12-24
order: 4
group: Guides
picture: secrets
---
A clipboard history keeps what you copy, and that can be a password. Many password managers mark what they copy as secret, and good clipboard apps then don't keep it. A password you copy from an email or a text file has no such mark. It is kept like any other text.

## How the mark works

When an app copies something, it can add a note to it that says "don't keep this". Each system has its own:

- **Windows:** formats with names like ExcludeClipboardContentFromMonitorProcessing. The clipboard history of Windows follows them.
- **Mac:** a type called org.nspasteboard.ConcealedType, which app makers agreed on.
- **Linux:** a hint that began in KDE, called x-kde-passwordManagerHint.

KeePassXC adds all three, as its source code shows. Nothing forces a clipboard app to follow the mark, though. It is an agreement, not a lock.

## Which apps follow it

The clipboard history of Windows, Ditto, CopyQ, and Maccy all skip marked copies unless you change that. Our own app, OddClipboard, never keeps them, and there is no setting to change it.

## Where it doesn't help

- The password is in a note, an email, or a chat. The app you copy from doesn't know that it is a password.
- An older password manager doesn't add the mark.
- You copy a card number or an access key from a website.

OddClipboard also looks for the last kind. Card numbers and the keys of well-known services have a shape that can be recognized. It keeps those off the disk and forgets them after 10 minutes. It does the same with one word that has capitals, small letters, numbers, and signs. No app can do that for an easy password, because it looks like any other word.

## What you can do

1. **Let the password manager type it.** What never gets copied can't be kept. Most of them fill in the browser for you.
2. **Pause the history** before you copy something secret, if your app can do that.
3. **Leave out apps** where you often copy secrets, like a banking app.
4. **Delete the copy** right after. On Windows, press [[Win+V]] and choose the three dots next to it.
5. **Turn off syncing** if you don't want your copies on a server.

## Is an encrypted history safe?

Safer, but not from everything. Encryption helps when someone gets your disk or a backup. It doesn't help against someone who sits at your computer while you're signed in. It doesn't help against a bad app that runs there either, which can read the clipboard itself.

So the best password in a history is one that isn't there.

## Questions

### Can websites read my clipboard?

Not without you. A browser only hands over the clipboard when you paste, or after it has asked you.

### Does clearing the clipboard also clear the history?

Often not. Many password managers empty the clipboard after some seconds, but a history that already kept the copy still has it. That's why the mark matters.

## Sources

- [Microsoft: Clipboard formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats)
- [NSPasteboard.org: The agreement on the Mac](https://nspasteboard.org/)
- [KeePassXC: Source code](https://github.com/keepassxreboot/keepassxc/blob/develop/src/gui/Clipboard.cpp)
- [Ditto: Source code](https://github.com/sabrogden/Ditto/blob/master/src/ClipboardViewer.cpp)
- [CopyQ: Security](https://copyq.readthedocs.io/en/latest/security.html)
- [Maccy on GitHub](https://github.com/p0deje/Maccy#ignore-custom-copy-types)
- [MDN: Clipboard API](https://developer.mozilla.org/en-US/docs/Web/API/Clipboard_API)
