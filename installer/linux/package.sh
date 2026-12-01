#!/usr/bin/env bash
# 將 dotnet publish 的輸出打包成 Linux 安裝檔：.deb（Debian/Ubuntu）與 .tar.gz（其他發行版）。
# 用法: installer/linux/package.sh <publish 資料夾> <linux-x64|linux-arm64> <版本> <輸出資料夾>
# 需要: dpkg-deb、tar
set -euo pipefail

if [ "$#" -ne 4 ]; then
  echo "用法: $0 <publish 資料夾> <linux-x64|linux-arm64> <版本> <輸出資料夾>" >&2
  exit 2
fi

PUBLISH_DIR=$(cd "$1" && pwd)
RID=$2
VERSION=$3
mkdir -p "$4"
OUT_DIR=$(cd "$4" && pwd)
REPO_ROOT=$(cd "$(dirname "$0")/../.." && pwd)

case "$RID" in
  linux-x64)   DEB_ARCH=amd64 ;;
  linux-arm64) DEB_ARCH=arm64 ;;
  *) echo "不支援的 RID: $RID" >&2; exit 2 ;;
esac

for f in CidSxout libiec61850.so; do
  [ -f "$PUBLISH_DIR/$f" ] || { echo "publish 輸出缺少 $f" >&2; exit 1; }
done

BASE_NAME="CID-Sxout-$VERSION-$RID"
STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT

# ---------- tar.gz ----------
mkdir -p "$STAGE/tar/CID-Sxout"
cp -a "$PUBLISH_DIR/." "$STAGE/tar/CID-Sxout/"
cp "$REPO_ROOT/branding/icon-256.png" "$STAGE/tar/CID-Sxout/cid-sxout.png"
chmod 755 "$STAGE/tar/CID-Sxout/CidSxout"
tar -C "$STAGE/tar" -czf "$OUT_DIR/$BASE_NAME.tar.gz" CID-Sxout

# ---------- deb ----------
# Debian 版本號的預覽標記要用 ~ 才會排在正式版之前：1.2.0-rc.1 → 1.2.0~rc.1
DEB_VERSION=${VERSION/-/\~}
ROOT="$STAGE/deb"
install -d "$ROOT/DEBIAN" "$ROOT/opt/cid-sxout" "$ROOT/usr/bin" \
  "$ROOT/usr/share/applications" \
  "$ROOT/usr/share/icons/hicolor/256x256/apps" \
  "$ROOT/usr/share/icons/hicolor/scalable/apps"
cp -a "$PUBLISH_DIR/." "$ROOT/opt/cid-sxout/"
chmod 755 "$ROOT/opt/cid-sxout/CidSxout"
ln -s /opt/cid-sxout/CidSxout "$ROOT/usr/bin/cid-sxout"
install -m 644 "$REPO_ROOT/branding/icon-256.png" "$ROOT/usr/share/icons/hicolor/256x256/apps/cid-sxout.png"
install -m 644 "$REPO_ROOT/branding/icon.svg" "$ROOT/usr/share/icons/hicolor/scalable/apps/cid-sxout.svg"

cat > "$ROOT/usr/share/applications/cid-sxout.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=CID Sxout
Comment=IEC 61850 CID point browser and report monitor
Comment[zh_TW]=IEC 61850 CID 點位檢視與 Report 即時監測
Exec=/opt/cid-sxout/CidSxout
Icon=cid-sxout
Terminal=false
Categories=Utility;Engineering;
EOF

INSTALLED_SIZE=$(du -sk "$ROOT/opt" "$ROOT/usr" | awk '{s += $1} END {print s}')

# ICU 套件名稱含主版本號（Ubuntu 24.04 為 libicu74、26.04 更新），各發行版不同。
# 產生 libicu90 | ... | libicu60 的候選清單，涵蓋 Ubuntu 18.04 / Debian 10 以後的版本，
# 不存在的版本號只是不會被選中。
ICU_DEPENDS=$(seq 90 -1 60 | sed 's/^/libicu/' | paste -sd '|' - | sed 's/|/ | /g')
cat > "$ROOT/DEBIAN/control" <<EOF
Package: cid-sxout
Version: $DEB_VERSION
Architecture: $DEB_ARCH
Maintainer: denny90131 <denny90131@users.noreply.github.com>
Installed-Size: $INSTALLED_SIZE
Section: utils
Priority: optional
Depends: libc6, libgcc-s1 | libgcc1, libstdc++6, zlib1g, $ICU_DEPENDS, libx11-6, libice6, libsm6, libfontconfig1
Recommends: fonts-noto-cjk
Homepage: https://github.com/denny90131/CID-Sxout
Description: IEC 61850 CID point browser and report monitor
 Loads CID/SCD files to list report data set points offline, then connects
 to an IED and subscribes BRCB/URCB reports to show live values.
EOF

dpkg-deb --build --root-owner-group "$ROOT" "$OUT_DIR/$BASE_NAME.deb"

echo "已產生:"
ls -l "$OUT_DIR/$BASE_NAME.tar.gz" "$OUT_DIR/$BASE_NAME.deb"
