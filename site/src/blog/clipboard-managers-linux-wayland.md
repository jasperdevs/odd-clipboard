---
title: Clipboard managers on Linux, and what Wayland changes
description: What KDE Plasma, GNOME, Sway, and Hyprland can do, which clipboard app to use on each, and why some stop working on Wayland.
date: 2026-12-24
order: 3
group: Comparisons
picture: kinds
---
It depends on your desktop. KDE Plasma has a clipboard history already: press [[Meta+V]]. GNOME has none, so you add an extension or an app. On Sway, Hyprland, and similar desktops you pick a small app yourself.

## Why Wayland matters

On X11, any app can see what is copied. Wayland only gives the clipboard to the window you are using, which is safer but leaves a clipboard app in the background with nothing to see.

So there is an extra agreement for these apps, called data-control. A desktop has to support it. In December 2026 it looks like this:

| Desktop | Lets clipboard apps see copies |
|---|---|
| KDE Plasma | Yes |
| Sway, Hyprland, niri, COSMIC | Yes |
| GNOME | No, but there are other ways |
| Cinnamon with Wayland | No |
| Anything with X11 | Yes |

## KDE Plasma

[[Meta+V]] opens the history right where your mouse is. It keeps 20 copies at first. In its settings you can raise that up to 2,048, and it stays after you sign out.

For most people on KDE this is all they need.

## GNOME

GNOME doesn't come with a clipboard history. An extension can see the clipboard because it runs inside GNOME itself:

- **[Clipboard Indicator](https://github.com/Tudmotu/gnome-shell-extension-clipboard-indicator)** puts a list in the top bar. It has a private mode for when you copy something secret.
- **[GPaste](https://github.com/Keruspe/GPaste)** does more. It has several histories, can encrypt them, and can hide passwords.

Extensions sometimes stop working after a new GNOME version until someone updates them. Check that before you upgrade.

There is one more way. GNOME shares what you copy with apps made for the older X11, so such an app can see it too. OddClipboard does it like that.

## Sway, Hyprland, and others

**[cliphist](https://github.com/sentriz/cliphist)** keeps the history, and you choose the menu that shows it. You set it up in the config file of your desktop, and it needs wl-clipboard.

**[CopyQ](https://github.com/hluk/CopyQ)** has its own window and many settings. It works on X11 and on these desktops. On GNOME with Wayland it needs an extension, and its own page lists what doesn't work.

## Where OddClipboard fits

OddClipboard is our own app, with one window for Windows, Mac, and Linux. {{soon: It's coming, but it's not here yet. }}With Wayland it sees what you copy on KDE Plasma, Sway, and GNOME, there without an extension. We also wrote down [what doesn't work](/features/#systems).

## Pasting is another question

Even when an app sees what you copied, Wayland may not let it press [[Ctrl+V]] for you. Some desktops ask you first, and some don't allow it. If your app only copies, this is why. Press [[Ctrl+V]] yourself.

## Questions

### How do I know if I use Wayland?

Run `echo $XDG_SESSION_TYPE` in a terminal. It says wayland or x11.

### Why does my copy disappear when I close the app?

On Linux the app you copied from hands over the text when you paste. If it is closed, nobody can. A clipboard manager keeps its own copy, so it can still paste it.

## Sources

- [Wayland Explorer: ext-data-control](https://wayland.app/protocols/ext-data-control-v1)
- [KDE: The settings of Klipper](https://docs.kde.org/trunk_kf6/en/plasma-workspace/klipper/preferences.html)
- [KDE: Source code of Klipper](https://github.com/KDE/plasma-workspace/tree/master/klipper)
- [GNOME Discourse: Why GNOME has no clipboard manager](https://discourse.gnome.org/t/how-come-gnome-does-not-have-a-clipboard-manager/37904)
- [CopyQ: Known issues](https://copyq.readthedocs.io/en/latest/known-issues.html)
