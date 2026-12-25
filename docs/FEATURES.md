# Every feature and its command

Everything in the window works in a terminal too. A test compares this page with the window and with the commands, so nothing is missing. [COMMANDS.md](COMMANDS.md) has all commands with their options.

| In the window | In the terminal |
| --- | --- |
| Open clipboard | `oddclipboard open`, or `oddclipboard list` in the terminal |
| Search | `oddclipboard search invoice` |
| More | Each of what is under it has its own line here |
| More apps | `oddclipboard list --app chrome` |
| Show among the others | `oddclipboard list`, which has them in the order you copied them |
| Show only | `oddclipboard search invoice --kind link --app chrome`, `oddclipboard list --days 7` |
| Search with a regular expression | `oddclipboard search --pattern "INV-\d+"`, or `/INV-\d+/` in the window |
| Look at a copy | `oddclipboard get 42` |
| Show the chosen copy large | `oddclipboard settings preview on` |
| Size of the window | `oddclipboard settings window-width 800`, `oddclipboard settings window-height 540` |
| Paste | `oddclipboard paste 42` |
| Paste several in a row | `oddclipboard paste 41 42` |
| Paste one after the other | `oddclipboard paste 41 42 --in-turn` |
| Paste and stay open | `oddclipboard paste 42`, as often as you like |
| Put together with | `oddclipboard paste 41 42 --join comma` |
| Several copies together | `oddclipboard settings join-with comma` |
| Paste the copy before the last | `oddclipboard paste-previous`, `oddclipboard settings previous-shortcut Ctrl+Alt+B` |
| Type it out | `oddclipboard paste 42 --type` |
| Paste as plain text | `oddclipboard paste-plain`, `oddclipboard paste 42 --plain`, `oddclipboard settings plain-shortcut Ctrl+Alt+P` |
| Paste the text in it | `oddclipboard get 42 --words` |
| Paste changed | `oddclipboard paste 42 --change upper`, `oddclipboard change upper hello` |
| Copy | `oddclipboard copy 42` |
| Copy as a terminal command | In the terminal you have it already |
| Paste the path | `oddclipboard paste 42 --plain` |
| Keep a text, picture, or file | `oddclipboard add hello`, `oddclipboard add --files report.pdf` |
| Save as a file... | `oddclipboard get 42 -o photo.png` |
| Open the link | `oddclipboard open-link 42` |
| Open the page it is from | `oddclipboard open-link 42 --page` |
| Open the folder | `oddclipboard open-folder 42` |
| Edit | `oddclipboard edit 42 hello`, `oddclipboard edit Address --name Home` |
| Give it a name | `oddclipboard edit 42 --name "Floor plan"` |
| Save as snippet | `oddclipboard get 42`, piped into `oddclipboard snippet Address` |
| New snippet | `oddclipboard snippet Address` |
| Shortcut | `oddclipboard edit Address --keys Ctrl+Alt+A` |
| Fill in | `oddclipboard paste Reply --fill Name=Anna` |
| Snippets | `oddclipboard snippets`, `oddclipboard open snippets` |
| Pin | `oddclipboard pin 42`, `oddclipboard unpin 42` |
| Show what is hidden | `oddclipboard get 42` |
| Move up | `oddclipboard pin 42 --first` |
| Move down | `oddclipboard pin 42 --first`, for those that should be above it |
| Pinned copies on top | `oddclipboard settings pinned-first on` |
| Group | `oddclipboard group Work 42`, `oddclipboard groups` |
| New group... | `oddclipboard group Work 42` |
| Take out of the group | `oddclipboard ungroup 42` |
| Delete | `oddclipboard delete 42` |
| Bring back what was deleted | Only in the window, right after deleting. Use `oddclipboard delete 42 --dry-run` to look first |
| Forget the last copy | `oddclipboard forget` |
| Delete the history | `oddclipboard clear` |
| Delete the last minutes | `oddclipboard clear --last 15` |
| Pause | `oddclipboard pause` |
| Pause for 15 minutes | `oddclipboard pause 15` |
| Resume | `oddclipboard resume` |
| Settings | `oddclipboard settings`, `oddclipboard open settings` |
| Quit | `oddclipboard quit` |
| Start | `oddclipboard start` |
| Start when you sign in | `oddclipboard settings start-with-system on` |
| Use in the terminal | `oddclipboard settings terminal on` |
| Language | `oddclipboard settings language auto` |
| Size | `oddclipboard settings size 110` |
| Disable animations | `oddclipboard settings animations off` |
| The shortcut | `oddclipboard settings open-shortcut Ctrl+Shift+V` |
| Where it opens | `oddclipboard settings opens-at pointer` |
| Your desktop decides about shortcuts | Only in the settings of your desktop. It can run `oddclipboard open` |
| OddClipboard may not paste yet | Only in the window, because the system asks you there |
| Enter | `oddclipboard settings enter paste-plain` |
| Paste with 1 to 9 | `oddclipboard settings numbers-paste on` |
| Move what you paste to the top | `oddclipboard settings move-pasted-up on` |
| Clean links when you copy them | `oddclipboard settings clean-links on` |
| Back up settings | `oddclipboard settings export settings.json`, `oddclipboard settings import settings.json` |
| Reset settings | `oddclipboard settings reset` |
| Save the history in a file | `oddclipboard export history.oddclipboard` |
| Add copies from a file | `oddclipboard import history.oddclipboard`, `oddclipboard import Ditto.db` |
| Number of copies | `oddclipboard settings keep-items 1000` |
| Age | `oddclipboard settings keep-days 90` |
| Space on the disk | `oddclipboard settings keep-megabytes 512` |
| Largest copy | `oddclipboard settings largest-megabytes 64` |
| Pictures | `oddclipboard settings keep-pictures on` |
| Find words in pictures | `oddclipboard settings read-pictures on` |
| Files | `oddclipboard settings keep-files on` |
| On this computer | `oddclipboard status` |
| Passwords from password managers | Never kept, there is nothing to set |
| Look for keys and card numbers | `oddclipboard settings find-secrets on`, `oddclipboard check hello` |
| What to do with them | `oddclipboard settings skip-secrets on`, `oddclipboard settings secret-minutes 10` |
| Delete the history when OddClipboard closes | `oddclipboard settings clear-on-exit on` |
| Leave out an app | `oddclipboard leave-out keepass.exe` |
| New rule | `oddclipboard rules`, `oddclipboard rules add confidential --skip` |
| Share your copies | `oddclipboard sync on ~/Dropbox`, `oddclipboard sync now`, `oddclipboard sync off` |
| Shared through a folder | `oddclipboard sync` |
| What is shared | `oddclipboard settings sync-what pinned` |
| Open now | `oddclipboard leave-out keepass.exe` |
| Find its file... | `oddclipboard leave-out keepass.exe` |
| Type its name... | `oddclipboard leave-out keepass.exe` |
| This doesn't work on your desktop | `oddclipboard status` says it too |
| OddClipboard v | `oddclipboard status`, `oddclipboard update` |
| Look for updates | `oddclipboard settings look-for-updates on`, `oddclipboard update --check` |
| Show what's new | `oddclipboard settings show-news on`, `oddclipboard news` |
| Open the log | `oddclipboard log` |
| Website | Only a link: jasperdevs.github.io/odd-clipboard |
| Report a bug | Only a link: github.com/jasperdevs/odd-clipboard/issues |
| GitHub | Only a link: github.com/jasperdevs/odd-clipboard |
| Discord | Only a link: discord.gg/SbqR2C2wBC |
| OddSnap | Only a link: getoddsnap.com |
| Donate | Only a link, in the window |
| Uninstall OddClipboard | Only in the settings of Windows, or by deleting the app on Mac and Linux |
| Help | `oddclipboard help` |
| Completions | `oddclipboard completions bash` |
