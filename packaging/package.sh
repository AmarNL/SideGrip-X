#!/bin/sh
# Builds the downloads: packaging/package.sh <version>. Needs the .NET 10 SDK.
set -e
cd "$(dirname "$0")/.."
version=${1:-3.0.1}
rm -rf releases && mkdir -p releases
for rid in win-x64 win-arm64 linux-x64 linux-arm64; do
  out=releases/build/$rid/SideGrip-X
  dotnet publish src/App -c Release -r "$rid" --self-contained -o "$out" \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:EnableCompressionInSingleFile=true -p:Version="$version"
  rm -f "$out"/*.pdb
  case $rid in
    win-*)
      (cd "releases/build/$rid" && zip -qr "../../SideGrip-X-$version-$rid.zip" SideGrip-X) ;;
    linux-*)
      cp packaging/linux/install.sh packaging/linux/uninstall.sh packaging/linux/70-sidegrip-x.rules \
         packaging/linux/sidegrip-x.desktop packaging/linux/sidegrip-x.png "$out/"
      tar -czf "releases/SideGrip-X-$version-$rid.tar.gz" -C "releases/build/$rid" SideGrip-X ;;
  esac
done
rm -rf releases/build
(cd releases && shasum -a 256 SideGrip-X-* > SHA256SUMS.txt 2>/dev/null || sha256sum SideGrip-X-* > SHA256SUMS.txt)
ls -la releases
