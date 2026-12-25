---
title: How to see your clipboard history on Windows 11
description: Press Win+V and turn it on. What it keeps, what it forgets when you restart, and what to do when 25 copies are not enough.
date: 2026-12-24
order: 1
group: Guides
picture: newest
---
Press [[Win+V]]. The first time, Windows asks you to turn on the clipboard history. Choose **Turn on**, and from then on [[Win+V]] shows what you copied. Click something in the list to paste it.

You can't get back what you copied before you turned it on, so do it now, even if you don't need it today.

## Turn it on in settings

If the window doesn't offer it, open **Settings**, then **System**, then **Clipboard**, and turn on **Clipboard history**. This works on Windows 10 too.

## What it keeps

Windows has a few firm limits:

- **25 copies.** When there are more, the oldest ones go.
- **4 MB for each one.** A large picture may not make it into the list.
- **Text, HTML, and bitmaps.** Files you copy in File Explorer are not in it.
- **Until you restart.** Then the list is empty, except for what you pinned.

## Keep something for good

Open the list with [[Win+V]] and choose the pin next to a copy. It stays after a restart, and also when you choose **Clear all**.

This is good for an address or a reply you often use.

## See it on another PC

In the same place in settings you can turn on syncing between devices. You need to be signed in with a Microsoft account or a work account, and the copies then go through Microsoft's servers. Leave it off if you copy things that should stay on your PC.

## Delete what is in it

- One copy: open [[Win+V]], choose the three dots next to it, then **Delete**.
- All of them: choose **Clear all** in the same window. Pinned ones stay.

## When that isn't enough

If you want your copies back after a restart, or want to search in them, you need another app. [Ditto](https://github.com/sabrogden/Ditto) is a free one that has been around for a long time, and [CopyQ](https://github.com/hluk/CopyQ) is another.

OddClipboard is our own. It uses [[Win+V]] too, keeps 1,000 copies for 90 days, and finds them even with typos. {{soon: It's coming, but it's not here yet. }}The [comparison](/compare/) shows how they differ, and which one fits you.

## Questions

### Why is my clipboard history empty?

You restarted the PC, or the history was off. Windows only keeps copies from after you turned it on, and forgets all but the pinned ones when it restarts.

### Does Windows keep passwords in it?

A password manager can tell Windows to leave a copy out of the history, and many do. A password you copy from a normal page or file is kept like any other text. [What clipboard apps do with passwords](/blog/passwords-and-clipboard-history/) has more about that.

## Sources

- [Microsoft: Using the clipboard](https://support.microsoft.com/en-us/windows/using-the-clipboard-30375039-ce71-9fe4-5b30-21b7aab6b13f)
- [Microsoft: Clipboard formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats)
