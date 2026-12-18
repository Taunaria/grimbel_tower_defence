#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
kit=$(cd "${1:?pass the absolute path to the #813 kit}" && pwd)
(
    cd "$kit"
    echo 'b12781255dadbf570c95ed38e4c4901712507613741a589ea01fb64070500e89  SHA256SUMS' | shasum -a 256 -c -
    shasum -a 256 -c SHA256SUMS
    cmp samples/reference-1717.txt samples/net10/V5.txt
)
dotnet restore --configfile Offline.config --source "$kit/nuget" --locked-mode -p:NuGetAudit=false
dotnet build -c Release --no-restore
if [[ $(uname -s) == Darwin ]]; then
    /usr/bin/time -l dotnet bin/Release/net10.0/Grimbel.Terrain.dll "$kit/samples/net10"
else
    dotnet bin/Release/net10.0/Grimbel.Terrain.dll "$kit/samples/net10"
fi
