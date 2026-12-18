#!/bin/bash
# Two independent macOS players. Keep the two logs together in a fresh directory.
set -eu
app=${1:-"$PWD/Unity/Builds/Grimbel.app"}
exe=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$app/Contents/Info.plist")
player="$app/Contents/MacOS/$exe"
output=$(mktemp -d "$(dirname "$app")/coop.XXXXXX")
echo "Koop-Protokolle in $output"
options=(-screen-fullscreen 0 -screen-width 1280 -screen-height 760)
case ${2:-} in
    --check) options+=(-checkCoop) ;;
    --visit) options+=(-visit) ;;
    --check-visit) options+=(-visit -checkCoop) ;;
    --weather) options+=(-weather) ;;
    --check-weather) options+=(-weather -checkCoop) ;;
    --check-weather-enemy) options+=(-weather -lateThaw -checkCoop) ;;
    "") ;;
    *) echo "Unknown mode: $2" >&2; exit 2 ;;
esac
"$player" -coopHost "${options[@]}" -logFile "$output/host.log" &
host=$!
"$player" -coopGuest "${options[@]}" -logFile "$output/guest.log" &
guest=$!
result=0
wait "$host" || result=1
wait "$guest" || result=1
if [[ ${2:-} == --check* ]]; then
    grep 'CoopCheck passed host' "$output/host.log" || result=1
    grep 'CoopCheck passed guest' "$output/guest.log" || result=1
fi
exit "$result"
