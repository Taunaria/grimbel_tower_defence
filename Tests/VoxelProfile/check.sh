#!/bin/sh
# Run from any directory after preparing the pinned #813 / #815 handoff.
set -eu
cd "$(dirname "$0")/../.."
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
tar -xzf Unity/Packages/com.taunaria.voxelnexus.unity-0.2.0-v5.813.gdec16da.2dad438c.tgz -C "$work" package/Runtime/Plugins
dotnet run --project Tests/VoxelProfile -c Release --artifacts-path "$work/build" \
    -p:PluginDir="$work/package/Runtime/Plugins" -- Unity/Assets/StreamingAssets/L5 "$work/map"
