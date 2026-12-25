#!/usr/bin/env bash
# Starts the packaged OddClipboard as somebody new would, uses it, updates it and takes pictures of what it shows.
# Only for GitHub Actions: it needs the clipboard, the keyboard and the screen.
#
#   scripts/desktop/try.sh <program> <folder with the new version> <folder for the pictures>
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This uses the clipboard and the keyboard. It only runs on GitHub Actions." >&2; exit 2; }

program=$(realpath "$1")
export ODDCLIPBOARD_UPDATES=$(realpath "$2") ODDCLIPBOARD_MEASURE=1
export SHELL=$([ "$(uname)" = Darwin ] && echo /bin/zsh || echo /bin/bash)
mkdir -p "$3"
out=$(realpath "$3")
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)
work=$(mktemp -d)
if [ "$(uname)" = Darwin ]; then
    data="$HOME/Library/Application Support/OddClipboard"
    timeout() { perl -e 'alarm shift; exec @ARGV' "$@"; } # macOS has none
    look() { screencapture -x "$out/$1.png"; }
    copy() { printf %s "$1" | LC_CTYPE=UTF-8 pbcopy; }
    write() { timeout 20 osascript -e "tell application \"System Events\" to keystroke \"$1\""; }
    enter() { timeout 20 osascript -e 'tell application "System Events" to key code 36'; }
    pastes() { timeout 20 osascript -e 'tell application "System Events" to keystroke "v" using command down'; }
    hold() { timeout 20 osascript -e 'tell application "System Events"' -e 'key down {command, shift}' -e 'key code 9' -e 'delay 1' -e 'key code 9' -e 'delay 1' -e 'key up {command, shift}' -e 'end tell'; }
    shortcut() { timeout 20 osascript -e 'tell application "System Events" to keystroke "v" using {command down, shift down}'; }
else
    data=${XDG_DATA_HOME:-$HOME/.local/share}/OddClipboard
    look() { import -window root "$out/$1.png"; }
    copy() { printf %s "$1" | xclip -selection clipboard; }
    write() { xdotool type --delay 60 "$1"; }
    enter() { xdotool key Return; }
    pastes() { xdotool key ctrl+v; }
    hold() { xdotool keydown ctrl keydown alt key v; sleep 1; xdotool key v; sleep 1; look 3-hold; xdotool keyup alt keyup ctrl; }
    shortcut() { xdotool key ctrl+alt+v; }
fi

start() { "$program" "$@" >> "$out/app.log" 2>&1 & }
tell() { timeout 20 "$program" "$@" >> "$out/app.log" 2>&1; }
running() { pgrep -x OddClipboard > /dev/null; }
closed() { ! running; }
logged() { cat "$data"/logs/*.log 2> /dev/null; }
history() { "$program" list 50 2>&1; }
remembers() { history | grep -q "$1"; }
failed=0

# wait_for <what> <seconds> <command...>
wait_for() {
    local what=$1 last=$((SECONDS + $2)) began=$SECONDS
    shift 2
    until "$@"; do
        if [ $SECONDS -ge $last ]; then
            look "failed-$(tr -cs "a-zA-Z0-9\n" - <<< "$what")"
            echo "TRY failed: $what"
            echo "::error::$what"
            logged | tail -12 | sed 's/^/TRY   log: /'
            failed=1
            return 1
        fi
        sleep 0.2
    done
    echo "TRY ok: $what ($((SECONDS - began)) s)"
}

# paste <name> <how the window is opened...>: into a window of another program
paste() {
    local name=$1 file=$work/$1.txt
    shift
    if [ "$(uname)" = Darwin ]; then swift scripts/check/target.swift "$file" & else python3 scripts/check/target.py "$file" & fi
    local window=$!
    wait_for "$name: the other window is there" 60 test -e "$file"
    sleep 2
    "$@"
    sleep 2
    write zoe
    sleep 1
    look "$name"
    enter
    wait_for "$name: pasted" 10 grep -q Zoë "$file"
    kill $window
}

# arrives <name> <words> <what is done...>: while another program is in front, and the words have to be in it afterwards
arrives() {
    local name=$1 words=$2 file=$work/$1.txt
    shift 2
    if [ "$(uname)" = Darwin ]; then swift scripts/check/target.swift "$file" & else python3 scripts/check/target.py "$file" & fi
    local window=$!
    wait_for "$name: the other window is there" 60 test -e "$file"
    sleep 2
    "$@"
    wait_for "$name: arrived" 10 eval "tr '\n' ' ' < '$file' | grep -q '$words'"
    kill $window
}
id_of() { "$program" list 50 --json 2> /dev/null | python3 -c 'import json, sys; print(next(one["id"] for one in map(json.loads, sys.stdin) if sys.argv[1] in (one.get("text") or "")))' "$1"; }
in_turn() { tell paste "$plants" "$link" --in-turn; sleep 2; pastes; sleep 2; look 3-in-turn; pastes; }

start
wait_for "started" 30 running
sleep 8
look 1-first-start
tell quit
wait_for "closed" 20 closed

python3 - "$data/settings.json" <<'SET'
import json, sys
settings = json.load(open(sys.argv[1], encoding="utf-8-sig"))
settings["IsSetUp"] = True
json.dump(settings, open(sys.argv[1], "w"))
SET
start --background
wait_for "running in the background" 30 eval '[ "$(logged | grep -c "Ready after")" = 2 ]'
sleep 1
copy 'Zoë ordered three plants'
sleep 1
copy 'https://example.com/a?utm_source=x'
sleep 1
[ "$(uname)" = Darwin ] && echo "TRY the clipboard has: $(pbpaste | head -c 60)"
wait_for "the copies are in the history" 20 remembers plants
paste 2-command tell open
paste 3-shortcut shortcut
plants=$(id_of plants) link=$(id_of example.com)
arrives 3-in-turn 'Zoë ordered three plants.*https://example.com' in_turn
arrives 3-type 'Zoë ordered three plants' tell paste "$plants" --type
# The link came last and is on top, so the second one is this.
arrives 3-hold 'Zoë ordered three plants' hold
tell open settings
sleep 4
look 4-settings
tell quit
wait_for "closed again" 20 closed

# As a script. The first start made a link, and "on" also adds the line that the shell needs to look there.
before=$(cat ~/.bashrc ~/.zprofile 2> /dev/null)
tell settings terminal on
found() { [ "$( ([ "$(uname)" = Darwin ] && zsh -lic 'command -v oddclipboard' || bash -ic 'command -v oddclipboard') 2> /dev/null)" = "$HOME/.local/bin/oddclipboard" ]; }
wait_for "the command is found in a new terminal" 5 found
PATH="$HOME/.local/bin:$PATH" scripts/check/commands.sh || failed=1
tell settings terminal off
wait_for "the shell's file is as it was, and the link is gone" 5 eval '[ "$(cat ~/.bashrc ~/.zprofile 2> /dev/null)" = "$before" ] && [ ! -L ~/.local/bin/oddclipboard ]'

start --background
sleep 30
echo "TRY memory in the background: $(($(ps -o rss= -p "$(pgrep -x OddClipboard | head -1)") / 1024)) MB with what it shares"
if [ "$(uname)" = Darwin ]; then
    footprint "$(pgrep -x OddClipboard | head -1)" 2> /dev/null | sed -n 's/.*\(Footprint: .*\) (.*/TRY \1 (as in Activity Monitor)/p' | head -1
    # What it is made of: what was written to, and its kind.
    footprint "$(pgrep -x OddClipboard | head -1)" 2> /dev/null | grep -E '^ *[0-9.]+ [KM]B' | sort -k2,2r -k1,1rn | head -8 | sed 's/^/TRY   /' || true
else
    # Pages of its files are read again when needed, so they do not take memory from others.
    awk '/^Private_Dirty/ {own = $2} /^Private_Clean/ {files = $2} END {print "TRY memory that is only its own:", int(own / 1024), "MB, and", int(files / 1024), "MB of its files"}' "/proc/$(pgrep -x OddClipboard | head -1)/smaps_rollup"
    awk '/^[0-9a-f]+-/ {name = $6 == "" ? "(unnamed)" : $6} /^Private_Dirty/ {sum[name] += $2} END {for (name in sum) print sum[name], name}' "/proc/$(pgrep -x OddClipboard | head -1)/smaps" | sort -rn | head -6 | sed 's/^/TRY   KB /'
fi

tell update
wait_for "updated to $version" 90 eval 'logged | grep -q "OddClipboard '"$version"'.*" && logged | grep -q "Installing '"$version"'" && [ "$(logged | grep -c "Ready after")" -ge 4 ]'
wait_for "running after the update" 30 running
wait_for "the history is still there" 20 remembers plants
look 5-updated
newest() { "$program" update --check 2>&1 | grep -q "$version is the newest version"; }
wait_for "it is the newest now" 30 newest
tell quit
wait_for "closed at the end" 20 closed

logged | grep -E 'Ready after|Open after|WARN|ERROR|start:' | sed 's/^/TRY log: /'
cp -R "$data/logs" "$out/logs"
exit $failed
