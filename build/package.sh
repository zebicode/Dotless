#!/usr/bin/env bash
# Builds the release files into artifacts/:
#   Dotless-<version>.zip           both DLLs + LICENSE + README, for any .NET project
#   Dotless-<version>.unitypackage  the analyzer, already labelled RoslynAnalyzer, for Unity
#
# Usage: build/package.sh 0.1.0
set -euo pipefail

VERSION="${1:?usage: build/package.sh <version>}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/artifacts"

# Fixed GUIDs: keeping them the same in every release lets Unity upgrade the
# existing files in place instead of importing a second copy.
DIR_GUID="82310ac3539e40dbba56c158860ae149"   # Assets/Plugins/Dotless
DLL_GUID="89a508fd57e249f58b63ae1351f4a551"   # Assets/Plugins/Dotless/Dotless.Analyzers.dll

cd "$ROOT"
dotnet build -c Release -p:Version="$VERSION" --nologo -v quiet
dotnet test -c Release --no-build --nologo -v quiet

ANALYZER="src/Dotless.Analyzers/bin/Release/netstandard2.0/Dotless.Analyzers.dll"
CODEFIX="src/Dotless.CodeFixes/bin/Release/netstandard2.0/Dotless.CodeFixes.dll"

rm -rf "$OUT" && mkdir -p "$OUT"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

# ---------- .zip ----------
mkdir -p "$STAGE/zip/Dotless-$VERSION"
cp "$ANALYZER" "$CODEFIX" LICENSE README.md "$STAGE/zip/Dotless-$VERSION/"
(cd "$STAGE/zip" && zip -qr "$OUT/Dotless-$VERSION.zip" "Dotless-$VERSION")

# ---------- .unitypackage ----------
# A .unitypackage is a gzipped tar. Each asset is a folder named after its GUID,
# holding the file itself ("asset"), its import settings ("asset.meta") and its
# path inside the project ("pathname").
PKG="$STAGE/pkg"

mkdir -p "$PKG/$DIR_GUID"
printf 'Assets/Plugins/Dotless' > "$PKG/$DIR_GUID/pathname"
cat > "$PKG/$DIR_GUID/asset.meta" <<EOF
fileFormatVersion: 2
guid: $DIR_GUID
folderAsset: yes
DefaultImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
EOF

mkdir -p "$PKG/$DLL_GUID"
printf 'Assets/Plugins/Dotless/Dotless.Analyzers.dll' > "$PKG/$DLL_GUID/pathname"
cp "$ANALYZER" "$PKG/$DLL_GUID/asset"
# The RoslynAnalyzer label and "no platforms" are what turn a DLL into a compiler plugin.
cat > "$PKG/$DLL_GUID/asset.meta" <<EOF
fileFormatVersion: 2
guid: $DLL_GUID
labels:
- RoslynAnalyzer
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 0
      settings: {}
  - first:
      Editor: Editor
    second:
      enabled: 0
      settings:
        DefaultValueInitialized: true
  userData:
  assetBundleName:
  assetBundleVariant:
EOF

(cd "$PKG" && COPYFILE_DISABLE=1 tar -czf "$OUT/Dotless-$VERSION.unitypackage" "$DIR_GUID" "$DLL_GUID")

echo "Built:"
ls -lh "$OUT"
