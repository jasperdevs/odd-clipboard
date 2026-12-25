#!/usr/bin/env bash
# Uses the installed command as a script and as a person would: with the app closed, then open. Pipes, files, exit codes,
# JSON, several at once, and the completions in every shell that is there. Only for GitHub Actions: it uses the clipboard.
#
#   scripts/check/commands.sh      while "oddclipboard" is on the path and OddClipboard is closed
set -uo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This uses the clipboard. It only runs on GitHub Actions." >&2; exit 2; }
work=$(mktemp -d)
cd "$work"
failed=0
c() { oddclipboard "$@"; }
now() { python3 -c 'import time; print(int(time.time() * 1000))' 2> /dev/null || python -c 'import time; print(int(time.time() * 1000))'; }

# is <what> <expected> <real>
is() {
    if [ "$2" = "$3" ]; then echo "TRY ok: command: $1"; else
        echo "TRY failed: command: $1: expected \"$2\", got \"$3\""
        echo "::error::command: $1"
        failed=1
        return 1
    fi
}

# ends <code> <words...>
ends() {
    local code=$1
    shift
    c "$@" > out.txt 2> err.txt < /dev/null
    is "$* ends with $code" "$code" "$?" || cat err.txt
}

everything() {
    echo "TRY command, app $1"
    local id
    rm -f "with space.txt"
    id=$(c add "Zoë bought 3 € of 茶")
    is "$1: what was added comes back" "Zoë bought 3 € of 茶" "$(c get "$id")"
    id=$(printf 'line one\nline two\n' | c add)
    is "$1: a pipe goes in and out" "2" "$(c get newest | grep -c line)"
    is "$1: only the wanted lines of a pipe" "1" "$(c list | head -n 1 | wc -l | tr -d ' ')"
    c get "$id" -o "with space.txt" < /dev/null > path.txt
    is "$1: a file is written" "line two" "$(tail -n 1 "with space.txt")"
    is "$1: its whole path is the result" "with space.txt" "$(basename "$(tr '\\' / < path.txt)")"
    ends 3 get "$id" -o "with space.txt"
    ends 0 get "$id" -o "with space.txt" --yes
    ends 0 pin "$id"
    ends 0 group Work "$id"
    is "$1: groups" "Work" "$(c groups | awk '{print $2}')"
    is "$1: JSON has the text" "true" "$(c get "$id" --json | (python3 -I -c 'import json,sys; print(str(json.loads(sys.stdin.readline())["text"] == "line one\nline two").lower())' 2> /dev/null || python -I -c 'import json,sys; print(str(json.loads(sys.stdin.readline())["text"] == "line one\nline two").lower())'))"
    ends 0 search lien two
    ends 1 search nothinglikethisatall
    ends 2 serch x
    ends 1 get 99999
    ends 3 delete "$id"
    ends 0 delete "$id" --yes
    ends 1 get "$id"
    is "$1: a snippet has a name" "12 Hill Street" "$(c snippet Address "12 Hill Street" > /dev/null; c get address)"
    ends 0 delete Address --yes
    ends 0 settings keep-days 30
    is "$1: a setting is kept" "30" "$(c settings keep-days)"
    ends 0 settings keep-days 90
    touch "a 1.txt" "a 2.txt"
    is "$1: files with a star" "2" "$(c get "$(c add --files 'a *.txt')" | grep -c 'a [12].txt')"
    is "$1: a text is changed" "HELLO" "$(echo hello | c change upper)"
    head -c 5000000 /dev/zero | tr '\0' x | c add > id.txt
    is "$1: 5 MB through a pipe" "5000000" "$(c get "$(cat id.txt)" | wc -c | tr -d ' ')"
    ends 0 delete "$(cat id.txt)" --yes
    ends 0 status --json
    ends 0 news
    local began
    c list > /dev/null
    began=$(now)
    for _ in 1 2 3 4 5 6 7 8 9 10; do c list > /dev/null; done
    echo "TRY command: list takes $((($(now) - began) / 10)) ms, app $1"
}

everything closed
ends 0 --version
is "nothing runs afterwards" "closed" "$(c status | sed -n '1s/.*, //p')"
ends 0 start
is "it runs" "running" "$(c status | sed -n '1s/.*, //p')"
ends 0 start
everything open
for i in $(seq 12); do c add "at once $i" > "at-once-$i.txt" & done
wait
is "twelve at once, each with a number of its own" "12" "$(cat at-once-*.txt | sort -u | wc -l | tr -d ' ')"
ends 0 pause 15
is "it is paused" "paused" "$(c status | sed -n '1s/.*, \(paused\).*/\1/p')"
ends 0 resume
ends 0 copy newest
ends 0 quit
is "it is closed" "closed" "$(c status | sed -n '1s/.*, //p')"

c completions bash > completions.bash
is "completions in bash" "settings" "$(bash -c 'source ./completions.bash; COMP_WORDS=(oddclipboard sett); COMP_CWORD=1; _oddclipboard; echo "${COMPREPLY[@]}"')"
if command -v zsh > /dev/null; then
    c completions zsh > completions.zsh
    is "completions load in zsh" "function" "$(zsh -fc 'autoload -Uz compinit && compinit -u -d ./dump; source ./completions.zsh; whence -w _oddclipboard' | sed 's/.*: //')"
fi
if command -v fish > /dev/null; then
    c completions fish > completions.fish
    is "completions in fish" "settings" "$(fish -c 'source ./completions.fish; complete -C "oddclipboard sett"' | cut -f 1)"
fi
if command -v pwsh > /dev/null; then
    c completions powershell > completions.ps1
    is "completions in PowerShell" "settings" "$(pwsh -NoProfile -c '. ./completions.ps1; (TabExpansion2 "oddclipboard sett" 17).CompletionMatches.CompletionText' | tr -d '\r')"
fi
cd / && rm -rf "$work"
exit $failed
