# OddClipboard compared with the apps people use every day

Checked on December 25, 2026. The versions were Ditto 3.25.113, CopyQ 17.0.0, Maccy 2.8.0, Paste 7.2.1, and Raycast 2.18.

How to read this:

- "Built" means it was missing when this was written first, and is there now.
- How often people do something is a judgment. No maker publishes such numbers.
- "+11" is the number of thumbs up on an issue. These numbers are small, so they only show a direction.
- "No" means that the manual, the settings, and the news show no such thing.
- "?" means unverified. The makers' pages say nothing about it, or I found no page.
- Nothing was tried by hand. It all comes from pages, manuals, release notes, issues, and source code.

## The table

The first part is what was missing and nobody had planned. The most missed is first.

| What people do weekly | Ditto | CopyQ | Maccy | Paste | Raycast | OddClipboard now | Verdict |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Keep pinned copies on top, in an own order (daily) | "Sticky" clips at the top or the end. Move up, down, to the top | Pins keep their row. Ctrl+Up and Ctrl+Down move them | Pins on top or at the bottom. Dragging sorts them since 2.8.0 | Drag inside a pinboard | Pins on top | In the order you choose with Alt+Up and Alt+Down, on top when you turn it on | Built |
| Find a copy, then see what was copied around it (weekly) | Asked for since years (+10). "Go to Entry" is in the code, not in a release | ? | ? | Cmd+G, or "Show in" on right click | ? | Ctrl+G | Built |
| Hold the shortcut, tap again for the next copy, let go to take it (daily for some) | ? | Only with extra commands | On by default | No, as far as the manual says | No, as far as the manual says | Hold the shortcut, press V again, let go | Built |
| Give any copy a name (weekly) | Alt+Enter, "Item Title" | Notes, with a plugin | Title of a pin | Cmd+R, or click the title | Cmd+E or Ctrl+E | F2, pictures too | Built |
| Paste the copy before the last one, without a window (weekly) | Shortcuts for places 1 to 10, also global | Extra commands for the 2nd or nth | No | Only through the stack | "Paste Sequentially", each press takes the next older one | An own shortcut pastes the copy before the last | Built |
| Find by day or by device (weekly) | ? | ? | No | "Today", "last week", and the device, together with words | No date filter in the manual | Today, 7 days, or 30 days, with an app and a group. No device | Built without the device, because the shared folder has no need to tell them apart |
| Open the link or the file with a key (weekly) | ? | ? | ? | Cmd+O | Cmd+O for links | Ctrl+O | Built |
| Write a new text into the list (weekly) | Ctrl+N | Ctrl+N | No | Cmd+N | Only as a snippet | Ctrl+N makes a snippet | Built |
| Paste number 1 to 9 as plain text (weekly) | Can be set for places 1 to 10 | ? | Option+Shift+number | Shift+Cmd+number | ? | Ctrl+Shift+number | Built |
| See why a copy was found (daily, but only looked at) | Shows the line with the word, says a release note | ? | Marks the letters, bold by default, or another way | ? | ? | The words are bold, also those found in spite of a typo | Built |
| Keep the window open while filling in a form (weekly for some) | Ctrl+Space | "Always on top" | ? | The stack has its own small window | No | Alt+Enter pastes, and the window comes back | Built. Better than a pin, because the pasted copy never lands in our own window |
| Take the history to a new computer (once, but it decides) | Backup and restore of the database | Export and import, with a password if wanted | No | Through iCloud only | ? | A file with a password, with everything in it | Built |
| Bring the history from the old app (once) | Asked for, not there | ? | No | No | ? | Ditto and Maccy, with groups and pins | Built. Tested with files made after their source code, not with real ones |
| Type the text key by key where pasting is blocked (weekly in IT) | Asked for (+7), and asked again twice | An extra command, only for encrypted texts on Linux | No | No | No | "Paste by typing" in the menu, not on Wayland | Built |
| Paste changed in more ways (weekly) | About 15 ways, also + date, one line, and own scripts | Commands and scripts | Plain only | Plain, and Apple's writing tools | "Paste as..." for each format, and plain | 19 ways | Built. No own scripts, because the terminal commands do that |
| Delete the last minutes (monthly) | ? | ? | No | ? | Last 5, 15, 30 minutes, 1 or 24 hours | The last 10 minutes, hour, or 24 hours | Built |
| Use copies in AI tools (new, unclear) | No | No | No | A local server, off switch, list of tools | AI can search, pin, and delete copies | Commands with JSON, no server | Left out. The commands do it without an open port |
| Read or show a QR code (monthly) | Shows one from a text | Extra command | No | ? | Reads one from a picture | No | Left out. OddSnap reads them right from the screen |
| Turn or edit a picture (monthly) | In an external editor | In an external editor, Ctrl+E | No | Turn it in the preview | No | No | Left out. OddSnap is the one with a picture editor |
| Compare two texts (weekly for programmers) | Ctrl+F2, opens a program such as WinMerge | Extra command | No | No | No | No | Left out. Editors compare better than a small window can |
| Lock a group (monthly) | Asked for (+2) | Password for everything, since 14.0 | No | Touch ID or password, since December 2026 | No | Encrypted on the disk, no lock | Left out. Whoever sits at the open account can paste anyway, so a lock would only pretend |
| Copy into a second clipboard (rare, but loved) | 5 "copy buffers" with own shortcuts | Through commands | No | No | No | No | Left out. A snippet with a shortcut does it, and it stays |
| Copy on the phone (weekly for some) | No | No | No | iPhone and iPad, by iCloud | iPhone, "local" since December 2026 | No | Left out. It is an app for computers, and a phone lets no app watch the clipboard |
| Get a guess of what comes next (new, unclear) | No | No | No | "Suggestions", macOS 26 only | No | No | Left out. It needs to see the screen |

The second part was planned already. The details are further below.

| What people do weekly | Ditto | CopyQ | Maccy | Paste | Raycast | OddClipboard now | Verdict |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Filter by kind and by app | No kind filter found. Groups instead | Tabs, filled by commands | No | Both, and they can be combined | Kind only, Cmd+P or Ctrl+P | Both, and they can be combined | Built |
| Look at the whole copy | F3, then N and P for the next | F7, or F4 with all formats | Ctrl+Space, or by itself after 1.5 seconds | Space | Always there, on the right | Space, then always there on the right. Colors, code, pictures, and files each in their own way | Built |
| Make the window larger | Yes, and it can remember its place | Yes, on by default | Yes, starts at 450 by 800 | Drag the top edge. Small is "Compact Mode" | ? | Drag any edge, and it is remembered | Built |
| Drag a copy into an app | Yes, F4 gives the file a name | Yes | ? | Yes, also out of the stack | ? | Yes. A picture becomes a file, several texts one text | Built |
| Paste several joined | Yes. Own separator, oldest first | Yes, in the order chosen | Asked for (+38). Switched off in the code of 2.8.0 | Yes, with Shift or Cmd | No | A line, an empty line, a comma, a space, a tab, or nothing between them | Built |
| Paste one after the other | No, as far as the wiki says | Extra command | Switched off in the code of 2.8.0 | Paste Stack, Shift+Cmd+C | "Paste Sequentially" | "Paste one after the other". Each Ctrl+V takes the next | Built |
| Texts with blanks and a shortcut | A shortcut for each clip, also global | Extra command, blanks like `${Name}` | A letter for each pin | No shortcut for single items | Many blanks, and a word that expands | Date, time, a date in some days, clipboard, and own questions. A shortcut for each | Built. No words that expand while typing, because that needs to read everything you type |
| Own rules | Regex with an app name, and scripts | Commands with regex, window, and format | Regex, app, or only listed apps | Apps, "transient", and "confidential" | Apps | Text or regex, with an app. Skip, replace, change, or group | Built |
| Save as a file | Text or picture | By dragging or a command | ? | Dragging | ? | "Save as a file" in the menu | Built |
| Share between computers | "Friends" in the same network | A folder for each tab | Asked for (+8) | iCloud | ? | Through any folder that is shared, encrypted, without an account | Built |
| Regular expressions | Yes, a menu switches the way of searching | Yes, in the settings | Exact, fuzzy, regex, or mixed | No | No | Between two slashes, like /inv-\d+/ | Built |

The third part is what OddClipboard does already. Someone who switches would miss nothing here.

| What people do weekly | Ditto | CopyQ | Maccy | Paste | Raycast | OddClipboard now | Verdict |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Paste without formatting | Shift+Enter | Extra command | Option+Shift+Enter | Shift+Enter, or always | An option since June 2026 | Shift+Enter, always, or an own shortcut | Good |
| Paste with a number | Ctrl+1 to Ctrl+0 | In the menu | Option+number | Cmd+number | ? | Ctrl+number, or only the number | Good |
| Find words in pictures | No | Extra command | Yes | Yes | Yes, can be turned on | Yes | Good |
| Keep everything, without a limit | Yes | No (+27) | No (+52) | "Forever" | Pro only, 3 months for free | "No limit" | Good. Say it on the website |
| Encrypt the history | No (4 issues, +18 together) | Since 14.0, must be turned on | No | ? | Yes | Yes | Good. Say it on the website |
| Undo deleting | ? | ? | No | Cmd+Z | ? | Ctrl+Z | Good |
| Get the text back from before an edit | ? | ? | ? | ? | ? | Ctrl+Z, until a minute after the window closes | Good |
| Hide passwords that no password manager marked | ? | Extra command | ? | ? | ? | Strong ones, by how they look. Easy ones stay visible | Good, but it can miss some |
| Bring the history of another app | ? | ? | ? | ? | ? | From Ditto and Maccy. The limits go up, so that nothing is lost | Good. Tried with files made for it, not with a real one |
| Stop for some minutes | On and off only | On and off only | On and off, or only the next copy | Cmd+T, with a time | On and off only | 15 minutes, or until resumed | Good. No key, because the icon next to the clock does it in two clicks |

Win+V keeps 25 copies of up to 4 MB. It has no search, and a restart deletes all but the pins.
It can share texts between computers with one Microsoft account.
Everything in the first part is missing there too. People who only know Win+V will not miss it.

## How the others do it

**Filter by kind and app**

- Paste offers filters while you type. Type "image" and the filter Image appears as a suggestion.
- A chosen filter stays visible in the search field, and more words search inside it.
- Paste calls the filters Type, App, Pinboard, Date, and Device. Cmd+F twice shows all of them.
- Raycast has Text, Images, Files, Links, Emails, and Colors. Emails are the one kind OddClipboard lacks.

**Preview**

- Maccy opens it by itself after 1,500 milliseconds. Both the opening and the time can be changed.
- Maccy lists the app, first copy, last copy, number of copies, and the size of a picture.
- Maccy has a button there that copies the words of a picture. Pins can be edited right there.
- Paste opens links in the preview. Raycast loads the picture and icon of a link, and this can be turned off.
- One complaint about Maccy was that pictures in the preview were too large (+9).

**Window size**

- Maccy also remembers the width of the preview. It can open at the last place, too.
- Ditto can open at the text cursor, at the mouse, or where it was before.

**Several copies**

- Ditto puts a line break between them, and any other text can be set. By default the oldest comes first.
- CopyQ keeps the order in which they were chosen. Ctrl+Shift+R turns it around.
- People on Maccy's issue want Shift+arrows, Cmd+click, and a separator of their own.

**Paste stack**

- In Paste, Shift+Cmd+C opens a small window. The text that is selected right then becomes the first item.
- Everything copied while it is open goes in. Cmd+V pastes the top one, which then leaves.
- The window closes after the last one. Undo brings back a wrong paste.
- The menu has "Reverse Order", "Paste as Plain Text", and "Paste All". Texts are then one on each line.
- Since November 2026 items can be dragged into another order. A double click takes one out of order.
- Raycast needs no window. Each press pastes the next older copy, and starts again after 1 minute.
- Raycast can also wait 30 seconds or 3 minutes. It adds a line break by default.

**Snippets**

- Raycast has `{clipboard}`, `{cursor}`, `{date}`, `{time}`, `{datetime}`, `{day}`, `{uuid}`, and `{argument}`.
- A blank can have a name, a usual value, and choices: `{argument name="tone" options="happy, sad"}`.
- Dates can be moved and formed: `{date format="yyyy-MM-dd" offset="+3d"}`.
- Changes come after a line: `{clipboard | trim | uppercase}`.
- `{cursor}` says where the cursor is afterwards. This is the detail to copy first.
- A typed word such as `!mail` can turn into the text. Raycast advises to start it with a sign.
- In Ditto the shortcut of a clip is only for its window, until "Hotkey available globally" is on.
- Pressing a global group shortcut twice in Ditto puts the selected text into that group.

**Rules**

- Ditto has pairs of a regular expression and an app. An empty app means all apps.
- Maccy can turn the list around: "Ignore all applications except listed".
- Ditto users ask to leave out websites (+5). Company password pages are the reason.
- Useful examples from CopyQ: put pictures into a tab, ignore certain texts, and leave out passwords and tokens.

**Save as a file and drag**

- Ditto asks for the name of the dragged file with F4.
- Raycast had complaints about pictures that came out as TIFF. Always give PNG.

**Sync through a folder**

- CopyQ writes plain `.txt`, `.html`, and `.png` files. People can read and add files themselves.
- Its window once froze while files were removed or missing. That was fixed in 17.0.0.

**Regular expressions**

- Maccy has four ways: Exact, Fuzzy, Regular expressions, and Mixed. Exact is the default.
- Mixed tries more than one way. That saves people from choosing.

## Lessons from complaints

- No message and no sound for each copy. This was Maccy's surprise for many (+16).
- Formatting must stay a choice. Raycast 2 pasted with formatting by default, and one article is only about that.
- Memory and a search that froze are among the most wanted repairs of Maccy (+40, +23).
- Ditto's question about the firewall made one reviewer uninstall it. Never open a port without asking.
- One Ditto review says that an update deleted all clips. Test updates with a full history.

## Changes worth adding to "Change and paste"

OddClipboard has upper case, lower case, each word, trim, one line, clean links, and JSON.
Ditto also has these: sentence case, camelCase, slug, inverted case, only ASCII, slashes for paths, and text plus the time.
Sentence case, and paths with forward slashes, seem the most useful. This is a judgment.

## Sources

**Ditto**

- [Wiki, first page with the keys](https://github.com/sabrogden/Ditto/wiki)
- [Copy buffers](https://github.com/sabrogden/Ditto/wiki/Copy-Buffers) and [shortcuts of groups](https://github.com/sabrogden/Ditto/wiki/Group-HotKeys)
- [Scripts](https://github.com/sabrogden/Ditto/wiki/Scripting) and [leaving out clips](https://github.com/sabrogden/Ditto/wiki/Excluding-clip-from-saving)
- [All actions and their keys, in the code](https://github.com/sabrogden/Ditto/blob/master/src/ActionEnums.cpp) and [the menus and options](https://github.com/sabrogden/Ditto/blob/master/CP_Main.rc)
- [Release 3.25.113](https://github.com/sabrogden/Ditto/releases/tag/3.25.113.0) and [release 3.25.73](https://github.com/sabrogden/Ditto/releases/tag/3.25.73.0)
- Jump to the place: [#38](https://github.com/sabrogden/Ditto/issues/38), [#50](https://github.com/sabrogden/Ditto/issues/50)
- Type key by key: [#100](https://github.com/sabrogden/Ditto/issues/100), [#655](https://github.com/sabrogden/Ditto/issues/655), [#266](https://github.com/sabrogden/Ditto/issues/266)
- Take the history along: [#156](https://github.com/sabrogden/Ditto/issues/156), [#492](https://github.com/sabrogden/Ditto/issues/492), [#570](https://github.com/sabrogden/Ditto/issues/570). Settings: [#715](https://github.com/sabrogden/Ditto/issues/715)
- Encryption: [#986](https://github.com/sabrogden/Ditto/issues/986), [#171](https://github.com/sabrogden/Ditto/issues/171), [#88](https://github.com/sabrogden/Ditto/issues/88), [#374](https://github.com/sabrogden/Ditto/issues/374). Lock: [#325](https://github.com/sabrogden/Ditto/issues/325). Websites: [#442](https://github.com/sabrogden/Ditto/issues/442)
- [Reviews on SourceForge](https://sourceforge.net/projects/ditto-cp/reviews/)

**CopyQ**

- [Keys](https://copyq.readthedocs.io/en/latest/keyboard.html), [first steps](https://copyq.readthedocs.io/en/latest/basic-usage.html), [questions](https://copyq.readthedocs.io/en/latest/faq.html)
- [Pins](https://copyq.readthedocs.io/en/latest/pin-items.html), [tabs](https://copyq.readthedocs.io/en/latest/tabs-and-items.html), [pictures](https://copyq.readthedocs.io/en/latest/images.html)
- [A folder for a tab](https://copyq.readthedocs.io/en/latest/synchronize.html), [password](https://copyq.readthedocs.io/en/latest/password-protection.html), [backup](https://copyq.readthedocs.io/en/latest/backup.html)
- [Extra commands](https://github.com/hluk/copyq-commands/blob/master/README.md)
- [Changes](https://github.com/hluk/CopyQ/blob/master/CHANGES.md), [defaults in the code](https://github.com/hluk/CopyQ/blob/master/src/common/appconfig.h)
- Unlimited history: [#510](https://github.com/hluk/CopyQ/issues/510). Paste the one before: [#971](https://github.com/hluk/CopyQ/issues/971). Go through copies: [#1447](https://github.com/hluk/CopyQ/issues/1447)

**Maccy**

- [Manual](https://github.com/p0deje/Maccy#readme), [2.8.0](https://github.com/p0deje/Maccy/releases/tag/2.8.0), [2.7.0](https://github.com/p0deje/Maccy/releases/tag/2.7.0)
- [Words of the general settings, with the holding of keys](https://github.com/p0deje/Maccy/blob/2.8.0/Maccy/Settings/en.lproj/GeneralSettings.strings)
- [Choosing several is switched off here](https://github.com/p0deje/Maccy/blob/2.8.0/Maccy/Observables/AppState.swift)
- Unlimited: [#310](https://github.com/p0deje/Maccy/issues/310). Memory: [#384](https://github.com/p0deje/Maccy/issues/384). Slow search: [#617](https://github.com/p0deje/Maccy/issues/617)
- Several copies: [#239](https://github.com/p0deje/Maccy/issues/239). Order of pins: [#342](https://github.com/p0deje/Maccy/issues/342). Space for pins: [#307](https://github.com/p0deje/Maccy/issues/307)
- Next press takes the next copy: [#96](https://github.com/p0deje/Maccy/issues/96). Messages for each copy: [#692](https://github.com/p0deje/Maccy/issues/692)
- Large pictures: [#1015](https://github.com/p0deje/Maccy/issues/1015). Sync: [#182](https://github.com/p0deje/Maccy/issues/182)

**Paste**

- [Keys](https://pasteapp.io/help/keyboard-shortcuts), [on the Mac](https://pasteapp.io/help/paste-on-mac), [search and filters](https://pasteapp.io/help/search-and-filters)
- [Paste Stack](https://pasteapp.io/help/using-paste-stack), [pinboards](https://pasteapp.io/help/organize-with-pinboards), [locked pinboards](https://pasteapp.io/help/locked-pinboards)
- [Numbers](https://pasteapp.io/help/quick-paste-with-numbered-shortcuts), [plain text](https://pasteapp.io/help/paste-as-plain-text), [editing and names](https://pasteapp.io/help/edit-items-before-pasting)
- [Leaving out apps](https://pasteapp.io/help/exclude-apps), [how long copies stay](https://pasteapp.io/help/control-history-retention), [a new Mac](https://pasteapp.io/help/where-paste-stores-your-data)
- [AI tools](https://pasteapp.io/help/paste-mcp), [suggestions](https://pasteapp.io/help/intelligent-clipboard)
- [News](https://pasteapp.io/updates), [App Store with versions and reviews](https://apps.apple.com/us/app/paste-clipboard-manager/id967805235)

**Raycast**

- [Manual of the clipboard history](https://manual.raycast.com/clipboard-history), [snippets](https://manual.raycast.com/snippets), [blanks](https://manual.raycast.com/dynamic-placeholders)
- [Page about it](https://www.raycast.com/core-features/clipboard-history). Its keys differ from the manual, so I used the manual.
- [News for Windows](https://www.raycast.com/changelog/windows), [Windows 0.63](https://www.raycast.com/changelog/windows/0-63), [iPhone 1.5.10](https://www.raycast.com/changelog/ios/1-5-10)
- [Review about formatting](https://www.digitaltrends.com/computing/this-one-new-raycast-2-0-feature-is-driving-me-mad/)
- Pictures as TIFF: [#31223](https://github.com/raycast/extensions/issues/31223)

**Win+V**

- [Microsoft's page](https://support.microsoft.com/en-us/windows/using-the-clipboard-30375039-ce71-9fe4-5b30-21b7aab6b13f)

## What I could not check

- Reddit was not found through search, and G2 refused the page. Reviews come from SourceForge and the App Store.
- The App Store page showed only three reviews.
- "Paste Sequentially" is in Raycast's news for Windows. The manual does not say whether it is the same there.
- Ditto's "Go to Entry" is in the code of September 2026. No release has it yet.
- Importing from Ditto and Maccy was tried with files made for it. Nobody has tried it with a real history yet.
- For the rows with "?" the pages of the other apps say nothing, or nobody looked. It doesn't mean that they can't do it.
