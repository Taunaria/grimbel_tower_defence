#!/bin/bash
set -eu
app=${1:-"$PWD/Unity/Builds/Grimbel.app"}
exe=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$app/Contents/Info.plist")
player="$app/Contents/MacOS/$exe"
output=$(mktemp -d "$(dirname "$app")/lan.XXXXXX")
echo "LAN-Nachweise in $output"
options=(-checkLan -screen-fullscreen 0 -screen-width 1280 -screen-height 720)
run_pair() {
    local prefix=$1
    shift
    "$player" "${options[@]}" "$@" -lanHost -logFile "$output/${prefix}host.log" &
    local host=$!
    "$player" "${options[@]}" "$@" -english -logFile "$output/${prefix}guest.log" &
    local guest=$!
    local result=0
    wait "$host" || result=1
    wait "$guest" || result=1
    for role in host guest; do
        grep "LanCheck passed $role" "$output/${prefix}$role.log" || result=1
    done
    return "$result"
}

if [[ ${2:-} == --earth ]]; then
    run_pair shared- -checkLanEarth
    cmp "$output/host-shared.txt" "$output/guest-shared.txt"
    run_pair separate- -checkLanEarth -splitVillages
    cmp "$output/host-separate.txt" "$output/guest-separate.txt"
    echo "LAN earth passed"
elif [[ ${2:-} == --continue || ${2:-} == --saves || ${2:-} == --profiles ]]; then
    run_pair reference- -checkLanSave
    if [[ ${2:-} == --continue ]]; then
        manual=$(find "$output/Lan" -name '*.gtd' ! -name 'auto-*')
        shasum -a 256 "$manual" > "$output/manual.sha256"
        run_pair resume- -checkLanSave -resumeSave -continueLan
        shasum -a 256 -c "$output/manual.sha256"
    else
        run_pair resume- -checkLanSave -resumeSave
    fi
    modes=(reference resume)
    if [[ ${2:-} == --profiles ]]; then
        run_pair replace- -checkLanSave -resumeSave -replaceProfile
        run_pair rebound- -checkLanSave -resumeSave -replaceProfile -rebound
        modes+=(replace rebound)
    fi
    for role in host guest; do
        for mode in "${modes[@]}"; do
            cmp "$output/host-reference.txt" "$output/$role-$mode.txt"
        done
    done
    echo "LAN restart passed"
else
    run_pair ""
fi
