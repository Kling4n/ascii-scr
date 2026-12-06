#!/bin/sh
# Puts the ASCII screen saver first in your own list of XScreenSaver's screen savers
# (~/.xscreensaver), where xscreensaver-settings shows it. XScreenSaver only lists the
# programs that list names, so one that came from elsewhere has to be added there.
set -e
file="$HOME/.xscreensaver"

if [ ! -f "$file" ]; then
    # xscreensaver-settings writes it only when a setting has been changed
    echo "There is no $file yet: change any setting in xscreensaver-settings, close it, and run this again." >&2
    exit 1
fi
if grep -q 'asciiss' "$file"; then
    echo "asciiss is already in $file"
    exit 0
fi
if ! grep -q '^programs:' "$file"; then
    echo "No programs: list in $file; add this line to it yourself:" >&2
    echo '  GL: "ASCII-skärmsläckare" asciiss -root \n\' >&2
    exit 1
fi

cp "$file" "$file.bak"
# the list goes on line after line, each ending in \n\ ; the new one goes first, with the
# name the list shows (otherwise it would be the program's, "Asciiss")
awk '{ print } /^programs:/ { print "  GL: \"ASCII-skärmsläckare\"  asciiss -root                             \\n\\" }' "$file.bak" > "$file"
echo "Added asciiss to $file (the old one is $file.bak)."
echo "If xscreensaver is running, it reads the file again by itself; choose \"ASCII-skärmsläckare\" in xscreensaver-settings."
