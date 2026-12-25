# OddClipboard in the terminal

Made from the commands themselves. Don't edit it by hand. [FEATURES.md](FEATURES.md) has every feature of the window with its command.

| Command | |
|---|---|
| [`list`](#list) | Lists the newest copies, 20 if you don't say. |
| [`search`](#search) | Finds copies, also with typing mistakes and by the words in pictures. |
| [`get`](#get) | Writes a copy to the output or into a file. |
| [`copy`](#copy) | Puts a copy on the clipboard, or several put together. |
| [`paste`](#paste) | Pastes copies into the window in front. |
| [`paste-plain`](#paste-plain) | Pastes your last copy as plain text into the window in front. |
| [`paste-previous`](#paste-previous) | Pastes the copy before the last, and an older one each time within a minute. |
| [`add`](#add) | Keeps a text, a picture, or files, also from a pipe. Your rules are only for what you copy. |
| [`edit`](#edit) | Changes the text of a copy or a snippet. |
| [`pin`](#pin) | Pins copies, so that they stay. |
| [`unpin`](#unpin) | Unpins copies. |
| [`group`](#group) | Puts copies in a group, and pins them. |
| [`ungroup`](#ungroup) | Takes copies out of their group. |
| [`groups`](#groups) | Lists the groups. |
| [`snippets`](#snippets) | Lists your snippets. |
| [`snippet`](#snippet) | Makes a snippet, or changes the one with this name. |
| [`delete`](#delete) | Deletes copies or snippets for good. |
| [`forget`](#forget) | Deletes what was copied last. |
| [`clear`](#clear) | Deletes the history. Pinned copies and snippets stay. |
| [`open-link`](#open-link) | Opens a link in the browser. |
| [`open-folder`](#open-folder) | Opens the folder of a file. |
| [`change`](#change) | Changes a text, and keeps nothing. |
| [`check`](#check) | Says whether a text looks like a password, a key, or a card number. |
| [`pause`](#pause) | Stops keeping what you copy. |
| [`resume`](#resume) | Keeps what you copy again. |
| [`leave-out`](#leave-out) | Never keeps copies from these apps, or lists them. |
| [`rules`](#rules) | Lists your rules for new copies, or adds, tries, turns off, or removes one. |
| [`sync`](#sync) | Shares copies with your other computers through a folder, or says how it goes. |
| [`export`](#export) | Writes the whole history into a file, encrypted with a password. |
| [`import`](#import) | Adds the copies from such a file, or from the database of Ditto or Maccy. |
| [`settings`](#settings) | Shows all settings, shows one, or changes one. |
| [`status`](#status) | Says whether OddClipboard runs, and how much is kept. |
| [`open`](#open) | Opens the window with your copies, or the settings. |
| [`start`](#start) | Starts OddClipboard in the background. |
| [`quit`](#quit) | Closes OddClipboard. |
| [`update`](#update) | Gets the newest version. |
| [`news`](#news) | Says what's new in this version. |
| [`log`](#log) | Says where the log is. |
| [`completions`](#completions) | Writes completions for powershell, bash, zsh, or fish. |
| [`help`](#help) | Shows all commands, or one with its options and examples. |

A COPY is a number from the list, `newest`, or the name of a snippet. A text can come through a pipe, also with `-` in its place.

Ends with 0 when it is done, 1 when something did not work or was not found, 2 when the command is wrong, 3 when nobody said yes, and 130 when it was stopped.

What looks like a password, a key, or a card number is shown as `[hidden]`, and its number starts with a minus. `--secrets` shows the text.

## JSON

`--json` writes one object on each line. A field may be added later, but none is renamed or removed.

`list`, `search`, `snippets`, and `get` write one line for each copy:

| Field | |
|---|---|
| `id` | The number of the copy |
| `kind` | `text`, `link`, `color`, `picture`, or `file` |
| `title` | The name of a snippet, or null |
| `text` | The text, or the files, one on each line. In a list at most 8192 letters, and null for a picture or a hidden copy |
| `app` | The app it comes from, or null |
| `page` | What a link was called where it was copied, or null |
| `keys` | The shortcut of a snippet, or null |
| `copied` | When it was copied, such as `2026-01-31T18:04:05Z` |
| `pinned`, `snippet`, `formatted` | `true` or `false` |
| `secret` | `true` when it looks like a password, a key, or a card number |
| `group` | The name of its group, or null |
| `bytes` | Its size |
| `width`, `height`, `words` | Only for a picture: its size in pixels, and the words in it |

Commands that change copies write `{"id":42}` for each of them. `groups` writes `name` and `copies`, `settings` writes `name` and `value`, `leave-out` writes `app`, `change` writes `text`, `check` writes `secret` and `kind`, `update` writes `version`, `newest`, and `update`. `rules` writes `number`, `on`, `find`, `pattern`, `app`, `does`, and `with`, `rules try` writes `kept`, `text`, and `group`, `export` writes `file` and `copies`, and `sync` writes `on`, `folder`, `done`, and `problem`. `status` writes `version`, `running`, `paused`, `pausedUntil`, `copies`, `pinned`, `snippets`, `bytes`, `encrypted`, `folder`, and `problem`. `news` writes `text`, and `log` writes `folder`.

## list

Lists the newest copies, 20 if you don't say.

```
oddclipboard list [NUMBER]
```

| Option | |
|---|---|
| `--kind KIND` | only text, link, color, picture, file, pinned, or snippet |
| `--group NAME` | only this group |
| `--app NAME` | only from this app |
| `--days NUMBER` | only from the last days, 1 is today |
| `--limit NUMBER` | at most this many |
| `--secrets` | also show what looks like a password, a key, or a card number |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard list
oddclipboard list 5 --kind link
oddclipboard list --days 7 --app chrome
oddclipboard list --json
```

## search

Finds copies, also with typing mistakes and by the words in pictures.

```
oddclipboard search WORDS...
```

| Option | |
|---|---|
| `--kind KIND` | only text, link, color, picture, file, pinned, or snippet |
| `--group NAME` | only this group |
| `--app NAME` | only from this app |
| `--days NUMBER` | only from the last days, 1 is today |
| `--pattern` | the words are a regular expression |
| `--limit NUMBER` | at most this many |
| `--secrets` | also show what looks like a password, a key, or a card number |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard search invoice
oddclipboard search berlin adress --limit 3
oddclipboard search --pattern "INV-\d+"
```

## get

Writes a copy to the output or into a file.

```
oddclipboard get COPY...
```

| Option | |
|---|---|
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--plain` | only the words. That is how it is without --html |
| `--change HOW` | change the text on its way, such as upper |
| `--words` | the words in a picture |
| `--html` | the formatted text as HTML |
| `--secrets` | also show what looks like a password, a key, or a card number |
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard get newest
oddclipboard get 42 -o picture.png
oddclipboard get 41 42 --change trim
```

## copy

Puts a copy on the clipboard, or several put together.

```
oddclipboard copy COPY...
```

| Option | |
|---|---|
| `--plain` | without fonts and colors |
| `--change HOW` | change the text on its way, such as upper |
| `--join HOW` | what is between them: line, empty-line, space, comma, tab, or nothing |
| `--fill NAME=TEXT` | what goes into a blank of a snippet. Say it once for each |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard copy 42
oddclipboard copy 41 42 --plain
oddclipboard copy Address
```

## paste

Pastes copies into the window in front.

```
oddclipboard paste COPY...
```

| Option | |
|---|---|
| `--plain` | without fonts and colors |
| `--change HOW` | change the text on its way, such as upper |
| `--join HOW` | what is between them: line, empty-line, space, comma, tab, or nothing |
| `--in-turn` | one with each Ctrl+V, in this order |
| `--type` | type it letter by letter, for places that refuse to be pasted into |
| `--fill NAME=TEXT` | what goes into a blank of a snippet. Say it once for each |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard paste newest
oddclipboard paste 41 42 --join comma
oddclipboard paste 41 42 43 --in-turn
oddclipboard paste Reply --fill Name=Anna
```

## paste-plain

Pastes your last copy as plain text into the window in front.

```
oddclipboard paste-plain
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard paste-plain
```

## paste-previous

Pastes the copy before the last, and an older one each time within a minute.

```
oddclipboard paste-previous
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard paste-previous
```

## add

Keeps a text, a picture, or files, also from a pipe. Your rules are only for what you copy.

```
oddclipboard add [TEXT...]
```

| Option | |
|---|---|
| `--files` | the names are files |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--picture FILE` | keep this PNG picture |
| `--copy` | also put it on the clipboard |
| `--pin` | pin it, so that it stays |
| `--group NAME` | put it in this group |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard add "See you at eight"
git log -1 | oddclipboard add --copy
oddclipboard add --files report.pdf *.png
```

## edit

Changes the text of a copy or a snippet.

```
oddclipboard edit COPY [TEXT...]
```

| Option | |
|---|---|
| `--name NAME` | give it a name, or another one |
| `--keys KEYS` | the shortcut that pastes it, like Ctrl+Alt+A, or none |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard edit 42 "The new text"
sort list.txt | oddclipboard edit 42 -
oddclipboard edit Address --name "Home address"
```

## pin

Pins copies, so that they stay.

```
oddclipboard pin COPY...
```

| Option | |
|---|---|
| `--first` | above all other pinned copies |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard pin 42
oddclipboard pin newest
oddclipboard pin 42 --first
```

## unpin

Unpins copies.

```
oddclipboard unpin COPY...
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard unpin 42
```

## group

Puts copies in a group, and pins them.

```
oddclipboard group NAME COPY...
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard group Work 41 42
```

## ungroup

Takes copies out of their group.

```
oddclipboard ungroup COPY...
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard ungroup 42
```

## groups

Lists the groups.

```
oddclipboard groups
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard groups
```

## snippets

Lists your snippets.

```
oddclipboard snippets
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard snippets
oddclipboard snippets --json
```

## snippet

Makes a snippet, or changes the one with this name.

```
oddclipboard snippet NAME [TEXT...]
```

| Option | |
|---|---|
| `--group NAME` | put it in this group |
| `--keys KEYS` | the shortcut that pastes it, like Ctrl+Alt+A, or none |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard snippet Address "12 Hill Street"
get 42 | oddclipboard snippet Reply --group Support
oddclipboard snippet Reply "Dear {ask:Name}" --keys Ctrl+Alt+R
```

## delete

Deletes copies or snippets for good.

```
oddclipboard delete COPY...
```

| Option | |
|---|---|
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard delete 41 42 --yes
oddclipboard delete newest --dry-run
```

## forget

Deletes what was copied last.

```
oddclipboard forget
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard forget
```

## clear

Deletes the history. Pinned copies and snippets stay.

```
oddclipboard clear
```

| Option | |
|---|---|
| `--last MINUTES` | only what was copied in the last minutes |
| `--pinned` | also what you pinned |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard clear --yes
oddclipboard clear --last 15
oddclipboard clear --dry-run
```

## open-link

Opens a link in the browser.

```
oddclipboard open-link COPY
```

| Option | |
|---|---|
| `--page` | the page it was copied from |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard open-link newest
oddclipboard open-link 42 --page
```

## open-folder

Opens the folder of a file.

```
oddclipboard open-folder COPY
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard open-folder 42
```

## change

Changes a text, and keeps nothing.

```
oddclipboard change HOW [TEXT...]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

| Changes | |
|---|---|
| `upper` | UPPERCASE |
| `lower` | lowercase |
| `title` | Capitalize Each Word |
| `sentence` | Capitalize sentences |
| `camel` | camelCase |
| `snake` | snake_case |
| `dashes` | with-dashes |
| `trim` | Trim spaces |
| `oneline` | Join into one line |
| `sort` | Sort lines |
| `unique` | Remove double lines |
| `noempty` | Remove empty lines |
| `cleanlinks` | Remove tracking from links |
| `decode` | Decode a link |
| `slashes` | Turn slashes around |
| `json` | Tidy JSON |
| `hex` | Color as HEX |
| `rgb` | Color as RGB |
| `hsl` | Color as HSL |

```
oddclipboard change upper hello
curl -s example.com/data | oddclipboard change json
```

## check

Says whether a text looks like a password, a key, or a card number.

```
oddclipboard check [TEXT...]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard check "4111 1111 1111 1111"
```

## pause

Stops keeping what you copy.

```
oddclipboard pause [MINUTES]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard pause
oddclipboard pause 15
```

## resume

Keeps what you copy again.

```
oddclipboard resume
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard resume
```

## leave-out

Never keeps copies from these apps, or lists them.

```
oddclipboard leave-out [APP...]
```

| Option | |
|---|---|
| `--remove` | keep copies from them again |
| `--delete-copies` | also delete the copies that are there |
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard leave-out
oddclipboard leave-out keepass.exe
oddclipboard leave-out keepass.exe --remove
```

## rules

Lists your rules for new copies, or adds, tries, turns off, or removes one.

```
oddclipboard rules [WORD] [TEXT...]
```

| Option | |
|---|---|
| `--app NAME` | only copies from this app |
| `--pattern` | the text is a regular expression |
| `--skip` | don't keep the copy |
| `--replace TEXT` | put this in the place of what was found |
| `--change HOW` | change the copy, such as trim, or plain for no fonts and colors |
| `--group NAME` | put the copy in this group |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard rules
oddclipboard rules add confidential --app word --skip
oddclipboard rules add "order (\d+)" --pattern --replace "https://shop.example/$1"
oddclipboard rules add --app excel --change plain
oddclipboard rules add invoice --group Bills
oddclipboard rules try "order 42"
oddclipboard rules off 1
oddclipboard rules remove 1
```

## sync

Shares copies with your other computers through a folder, or says how it goes.

```
oddclipboard sync [WORD] [FOLDER]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard sync
echo my-password | oddclipboard sync on ~/Dropbox
oddclipboard sync now
oddclipboard sync off
```

## export

Writes the whole history into a file, encrypted with a password.

```
oddclipboard export FILE
```

| Option | |
|---|---|
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
echo my-password | oddclipboard export history.oddclipboard
```

## import

Adds the copies from such a file, or from the database of Ditto or Maccy.

```
oddclipboard import FILE
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
echo my-password | oddclipboard import history.oddclipboard
oddclipboard import Ditto.db
```

## settings

Shows all settings, shows one, or changes one.

```
oddclipboard settings [NAME] [VALUE]
```

| Option | |
|---|---|
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

| Settings | |
|---|---|
| `start-with-system` | Start when you sign in: on, off |
| `terminal` | Use in the terminal: on, off |
| `language` | The language, or auto for that of the system: auto, en |
| `size` | Size of the text and everything else, in percent: 80 to 140 |
| `animations` | Movement and fades: on, off |
| `open-shortcut` | Opens the clipboard: like Ctrl+Shift+V, or none |
| `plain-shortcut` | Pastes your last copy as plain text: like Ctrl+Shift+V, or none |
| `previous-shortcut` | Pastes the copy before the last, and an older one each time: like Ctrl+Shift+V, or none |
| `opens-at` | Where the window opens: text, pointer, center |
| `enter` | What Enter does with the copy you choose: paste, paste-plain, copy |
| `numbers-paste` | 1 to 9 paste the newest copies while the search box is empty: on, off |
| `move-pasted-up` | Move what you paste to the top: on, off |
| `clean-links` | Clean links when you copy them: on, off |
| `join-with` | What is between copies that are pasted together: line, empty-line, space, comma, tab, nothing |
| `pinned-first` | Show pinned copies above the others: on, off |
| `preview` | Preview: show the chosen copy large beside the list: on, off |
| `window-width` | Width of the window, 0 for the usual one: 0, or 200 to 4000 |
| `window-height` | Height of the window, 0 for the usual one: 0, or 200 to 4000 |
| `sync-what` | What the shared folder gets from this computer: everything, pinned |
| `keep-items` | Number of copies, 0 for no limit: 0 to 100000 |
| `keep-days` | Days until a copy is deleted, 0 for no limit: 0 to 36500 |
| `keep-megabytes` | Space on the disk in MB, 0 for no limit: 0 to 1000000 |
| `largest-megabytes` | Largest copy in MB: 1 to 512 |
| `keep-pictures` | Keep pictures: on, off |
| `read-pictures` | Find words in pictures: on, off |
| `keep-files` | Keep files: on, off |
| `find-secrets` | Look for passwords, keys, and card numbers, and hide them: on, off |
| `skip-secrets` | Don't keep passwords, keys, and card numbers at all: on, off |
| `secret-minutes` | Minutes until passwords, keys, and card numbers are forgotten: 1 to 1440 |
| `clear-on-exit` | Delete the history when OddClipboard closes: on, off |
| `look-for-updates` | Look for updates once a day: on, off |
| `show-news` | Show what's new after an update: on, off |

```
oddclipboard settings
oddclipboard settings keep-days 30
oddclipboard settings export settings.json
oddclipboard settings import settings.json
oddclipboard settings reset --yes
```

## status

Says whether OddClipboard runs, and how much is kept.

```
oddclipboard status
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard status
oddclipboard status --json
```

## open

Opens the window with your copies, or the settings.

```
oddclipboard open [WINDOW]
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard open
oddclipboard open settings
oddclipboard open snippets
```

## start

Starts OddClipboard in the background.

```
oddclipboard start
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard start
```

## quit

Closes OddClipboard.

```
oddclipboard quit
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard quit
```

## update

Gets the newest version.

```
oddclipboard update
```

| Option | |
|---|---|
| `--check` | only say if there is one |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard update --check
oddclipboard update
```

## news

Says what's new in this version.

```
oddclipboard news
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard news
```

## log

Says where the log is.

```
oddclipboard log
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddclipboard log
```

## completions

Writes completions for powershell, bash, zsh, or fish.

```
oddclipboard completions SHELL
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
oddclipboard completions powershell >> $PROFILE
oddclipboard completions bash >> ~/.bashrc
oddclipboard completions zsh >> ~/.zshrc
oddclipboard completions fish > ~/.config/fish/completions/oddclipboard.fish
```

## help

Shows all commands, or one with its options and examples.

```
oddclipboard help [COMMAND]
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
oddclipboard help add
```
