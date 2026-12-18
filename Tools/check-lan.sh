#!/bin/bash
set -eu
app=${1:-"$PWD/Unity/Builds/Grimbel.app"}
exe=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$app/Contents/Info.plist")
player="$app/Contents/MacOS/$exe"
output=$(mktemp -d "$(dirname "$app")/lan.XXXXXX")
echo "LAN-Nachweise in $output"
options=(-checkLan -screen-fullscreen 0 -screen-width 1280 -screen-height 720)
"$player" "${options[@]}" -lanHost -logFile "$output/host.log" &
host=$!
"$player" "${options[@]}" -logFile "$output/guest.log" &
guest=$!
result=0
wait "$host" || result=1
wait "$guest" || result=1
for role in host guest; do
    grep "LanCheck passed $role" "$output/$role.log" || result=1
done
exit "$result"
