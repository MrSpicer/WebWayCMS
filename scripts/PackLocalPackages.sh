#!/usr/bin/env bash

# Packs the WebWayCMS class libraries into the local NuGet feed (./local-nuget)
# so the host (MySite) can restore them. Run this once after cloning
# (and again after changing CMS source) before building/running the host.
#
# Note: NuGet caches a restored package by version. After re-packing the SAME
# version, clear the cached copy so the host picks up your changes:
#   dotnet nuget locals global-packages --clear   # or: rm -rf ~/.nuget/packages/webwaycms
set -euo pipefail
cd "$(dirname "$0")/.."

CONFIG="${1:-Release}"
mkdir -p ./local-nuget

# Every library: the kernel's, each module and the metapackages. The TestHost's project is not named WebWayCMS*.
for project in WebWayCMS*/WebWayCMS*.csproj; do
  echo "Packing $(basename "$project" .csproj) ..."
  dotnet pack "$project" -c "$CONFIG" -o ./local-nuget
done

echo "Packed WebWayCMS packages into ./local-nuget"
