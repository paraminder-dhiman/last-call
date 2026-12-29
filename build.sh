#!/bin/bash
# Builds the plugin into dist/ with the .NET SDK image, so nothing gets installed on the server.
set -euo pipefail
cd "$(dirname "$0")"

docker run --rm \
  --user "$(stat -c '%u:%g' .)" \
  -e HOME=/tmp \
  -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  -v "$PWD":/src -w /src \
  mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet publish Jellyfin.Plugin.LastCall -c Release -o dist

echo "Done. The plugin is in $PWD/dist"
