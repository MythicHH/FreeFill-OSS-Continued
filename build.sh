#!/usr/bin/env bash
# Build FreeFill and deploy it to the game's Mods folder (Linux / Proton).
# Usage: ./build.sh [path-to-Mods/FreeFill]
# Needs the .NET SDK. Game DLLs are found automatically in the usual Steam
# locations, or copy Cities_Data/Managed/*.dll into ./game/Managed.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"

# Locate Cities_Data/Managed (needs Assembly-CSharp.dll, UnityEngine.dll, ICities.dll, ColossalManaged.dll).
MANAGED="${GAME_MANAGED:-}"
if [ -z "$MANAGED" ] && [ -f "$ROOT/game/Managed/Assembly-CSharp.dll" ]; then
  MANAGED="$ROOT/game/Managed"
fi
if [ -z "$MANAGED" ]; then
  for root in "$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root" "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" /run/media /mnt /media; do
    [ -d "$root" ] || continue
    hit="$(timeout 20 find "$root" -maxdepth 7 -path '*Cities_Skylines/Cities_Data/Managed/Assembly-CSharp.dll' 2>/dev/null | head -n1 || true)"
    if [ -n "$hit" ]; then MANAGED="$(dirname "$hit")"; break; fi
  done
fi
if [ -z "$MANAGED" ] || [ ! -f "$MANAGED/Assembly-CSharp.dll" ] || [ ! -f "$MANAGED/UnityEngine.dll" ]; then
  echo "ERROR: could not find the game's Managed folder." >&2
  echo "Run:  GAME_MANAGED='/path/to/Cities_Skylines/Cities_Data/Managed' ./build.sh" >&2
  echo "(or copy those DLLs into ./game/Managed)" >&2
  exit 1
fi
echo "Using game assemblies: $MANAGED"

dotnet build "$ROOT/src/FreeFill/FreeFill.csproj" -c Debug -v q -p:GameManagedPath="$MANAGED"

DEST="${1:-$HOME/.local/share/Steam/steamapps/compatdata/255710/pfx/drive_c/users/steamuser/AppData/Local/Colossal Order/Cities_Skylines/Addons/Mods/FreeFill}"
mkdir -p "$DEST"
OUT="$ROOT/src/FreeFill/bin/Debug/net35"
cp -f "$OUT/FreeFill.dll" "$DEST/"
cp -f "$OUT/CitiesHarmony.API.dll" "$DEST/"
rm -f "$DEST/System.Xml.Linq.dll"
echo "Deployed to: $DEST"
echo "Size of FreeFill.dll (should be > 1 MB when the IMT bundle is embedded):"
ls -l "$DEST/FreeFill.dll"
