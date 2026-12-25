#!/usr/bin/env bash
# Runs a program inside a Wayland desktop that is only in memory. For GitHub Actions.
#
#   scripts/check/wayland.sh sway|kwin|gnome <program> [arguments]
set -uo pipefail
desktop=$1
shift

if [ -z "${INSIDE:-}" ]; then
    export INSIDE=1 XDG_RUNTIME_DIR=${RUNNER_TEMP:-/tmp}/runtime XDG_SESSION_TYPE=wayland LIBGL_ALWAYS_SOFTWARE=1
    mkdir -p "$XDG_RUNTIME_DIR"
    chmod 700 "$XDG_RUNTIME_DIR"
    exec dbus-run-session -- "$0" "$desktop" "$@"
fi

mkdir -p ~/.local/share/keyrings
echo | gnome-keyring-daemon --unlock --components=secrets > /dev/null
case $desktop in
    sway)
        export XDG_CURRENT_DESKTOP=sway WLR_BACKENDS=headless WLR_RENDERER=pixman WLR_LIBINPUT_NO_DEVICES=1
        echo "output HEADLESS-1 resolution 1600x1000" > "$XDG_RUNTIME_DIR/sway.conf"
        sway -c "$XDG_RUNTIME_DIR/sway.conf" > "$XDG_RUNTIME_DIR/desktop.log" 2>&1 &
        ;;
    kwin)
        export XDG_CURRENT_DESKTOP=KDE KWIN_COMPOSE=Q QT_QUICK_BACKEND=software
        kwin_wayland --virtual --width 1600 --height 1000 --xwayland --no-lockscreen > "$XDG_RUNTIME_DIR/desktop.log" 2>&1 &
        ;;
    gnome)
        export XDG_CURRENT_DESKTOP=GNOME
        # keyboard.py answers when a program asks for permission to press keys.
        mkdir -p ~/.config/xdg-desktop-portal
        printf '[preferred]\ndefault=none\norg.freedesktop.impl.portal.RemoteDesktop=check\n' | tee ~/.config/xdg-desktop-portal/{,gnome-}portals.conf > /dev/null
        gnome-shell --headless --virtual-monitor 1600x1000 > "$XDG_RUNTIME_DIR/desktop.log" 2>&1 &
        ;;
esac
session=$!

for _ in $(seq 60); do
    socket=$(find "$XDG_RUNTIME_DIR" -maxdepth 1 -name 'wayland-*' ! -name '*.lock' -printf '%f\n' | sort | head -1)
    [ -n "$socket" ] && break
    sleep 0.5
done
[ -n "$socket" ] || { echo "No desktop:"; cat "$XDG_RUNTIME_DIR/desktop.log"; exit 1; }
sleep 4
export WAYLAND_DISPLAY=$socket
# The X server for older programs. Without its cookie file it lets nobody in.
if [ -z "${DISPLAY:-}" ]; then
    display=$(find /tmp/.X11-unix -name 'X*' -printf '%f\n' 2>/dev/null | sort | tail -1)
    export DISPLAY=:${display#X}
fi
cookie=$(find "$XDG_RUNTIME_DIR" -maxdepth 1 -name '.mutter-Xwaylandauth*' -o -maxdepth 1 -name 'xauth_*' | head -1)
[ -n "$cookie" ] && export XAUTHORITY=$cookie
if [ "$desktop" = gnome ]; then
    python3 scripts/check/keyboard.py &
    keyboard=$!
    sleep 2
fi
echo "Desktop: $desktop, Wayland $WAYLAND_DISPLAY, X $DISPLAY"
kill -0 $session || echo "It is not running anymore."
"$@" &
check=$!
for _ in $(seq 110); do
    kill -0 $check 2> /dev/null || break
    sleep 1
done
if kill -0 $check 2> /dev/null; then
    echo "::error::It hung. This is where:"
    timeout 20 "$HOME/.dotnet/tools/dotnet-stack" report -p $check | tail -60
    kill -9 $check
    result=1
else
    wait $check
    result=$?
fi
echo "--- the last words of $desktop"
tail -25 "$XDG_RUNTIME_DIR/desktop.log"
kill -9 $session ${keyboard:-}
exit $result
