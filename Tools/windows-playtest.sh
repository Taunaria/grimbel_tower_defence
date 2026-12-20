#!/bin/bash
set -euo pipefail

cd "$(dirname "$0")/.."
version=6000.3.21f1
editor=${UNITY:-/Volumes/Development/apps/UnityHub/Editors/$version/Unity.app/Contents/MacOS/Unity}
if [[ ! -x "$editor" ]]; then
    echo "Unity $version fehlt. UNITY auf die ausführbare Datei setzen: $editor" >&2
    exit 1
fi

# Hub installs extra target modules next to Unity.app on macOS.
contents=$(cd "$(dirname "$editor")/.." && pwd)
if [[ $(/usr/libexec/PlistBuddy -c 'Print :CFBundleVersion' "$contents/Info.plist") != "$version" ]]; then
    echo "Für den Windows-Spieltest ist Unity $version erforderlich: $editor" >&2
    exit 1
fi
has_windows_mono() {
    local player="$1/PlaybackEngines/WindowsStandaloneSupport/Variations/win64_player_nondevelopment_mono"
    [[ -s "$player/WindowsPlayer.exe" && -s "$player/UnityPlayer.dll" &&
       -s "$player/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" ]]
}
if ! has_windows_mono "$contents/../.." && ! has_windows_mono "$contents"; then
    echo "Unity Hub → Installs → $version → Zahnrad → Add modules → Windows Build Support (Mono) → Install" >&2
    exit 2
fi

# The source archive deliberately excludes private V5/L5 binaries.
if [[ -f Unity/Assets/VoxelLab.Content.dll ]]; then
    python3 Tools/prepare_ground.py --check
else
    python3 Tools/prepare_ground.py
fi

# Keep both target switches and all importer changes in a fresh project.
mkdir -p artifacts
project=$(mktemp -d "$PWD/artifacts/Windows-x64-XXXXXX")
echo "Testprojekt: $project"
printf '*\n' > "$project/.gitignore"
cp -R Unity/Assets Unity/Packages Unity/ProjectSettings "$project/"

"$editor" -batchmode -quit -projectPath "$project" -buildTarget win64 \
    -standaloneBuildSubtarget Player -executeMethod PlaytestBuild.Windows -logFile "$project/windows.log"
grep -F 'Windows playtest built' "$project/windows.log"

"$editor" -batchmode -quit -projectPath "$project" -buildTarget osxuniversal \
    -standaloneBuildSubtarget Player -executeMethod MacPlaytest.Run -logFile "$project/mac.log"
grep -F 'MacPlaytest built' "$project/mac.log"
