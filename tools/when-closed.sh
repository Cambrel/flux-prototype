#!/usr/bin/env bash
# Waits until the user has closed Beat Saber (closed for 8 s in a row), then runs the given command.
closed=0; while (( closed < 4 )); do if pgrep -f 'Beat Saber\.exe' >/dev/null; then closed=0; else closed=$((closed+1)); fi; sleep 2; done
echo "game closed at $(date +%T)"; exec "$@"
