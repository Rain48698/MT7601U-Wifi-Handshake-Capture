#!/usr/bin/env bash
# Build the minimal Ubuntu rootfs used by WifiHandshakeCapture.
# Run as root on Ubuntu/Debian (amd64). Needs: debootstrap, gcc, libc6-dev, depmod (kmod),
# mt7601u.bin firmware, and a built kernel tree (for modules.builtin / modules.builtin.modinfo).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$ROOT/.." && pwd)"
OUT="${OUT:-$ROOT/rootfs}"
TARBALL="${TARBALL:-$ROOT/rootfs.tar.gz}"
KERNEL_BUILD="${KERNEL_BUILD:-$REPO/kernel/out}"
KREL="${KREL:-6.18.33.2-microsoft-standard-WSL2}"
SUITE="${SUITE:-noble}"
MIRROR="${MIRROR:-http://archive.ubuntu.com/ubuntu}"
VERSION="${VERSION:-1.0.0}"
FIRMWARE_BIN="${FIRMWARE_BIN:-/lib/firmware/mt7601u.bin}"

if [ "$(id -u)" -ne 0 ]; then
  echo "请用 root 运行" >&2
  exit 1
fi
for f in "$KERNEL_BUILD/modules.builtin" "$KERNEL_BUILD/modules.builtin.modinfo"; do
  if [ ! -f "$f" ]; then
    echo "缺少 $f，请先运行 kernel/build_wsl_kernel.sh 或设置 KERNEL_BUILD" >&2
    exit 1
  fi
done
if [ ! -f "$FIRMWARE_BIN" ]; then
  echo "缺少固件 $FIRMWARE_BIN（可从 linux-firmware 包获取 mt7601u.bin，或设置 FIRMWARE_BIN）" >&2
  exit 1
fi

rm -rf "$OUT"
mkdir -p "$OUT"
echo "==> debootstrap $SUITE -> $OUT"
debootstrap --variant=minbase --arch=amd64 --components=main,universe \
  --include=python3,iproute2,iw,hcxtools,wireless-regdb,libnl-3-200,libnl-genl-3-200,util-linux,kmod,ca-certificates \
  "$SUITE" "$OUT" "$MIRROR"

echo "==> overlay /opt/wifitool"
mkdir -p "$OUT/opt/wifitool" "$OUT/usr/lib/firmware" "$OUT/usr/lib/modules/$KREL"
install -m 755 "$REPO/agent/agent.py" "$OUT/opt/wifitool/agent.py"
printf '%s\n' "$VERSION" > "$OUT/opt/wifitool/VERSION"
gcc -O2 -static -o "$OUT/opt/wifitool/inject" "$REPO/tools/inject.c"
chmod 755 "$OUT/opt/wifitool/inject"
cp "$FIRMWARE_BIN" "$OUT/usr/lib/firmware/mt7601u.bin"

echo "==> index built-in kernel modules for modprobe/usbipd"
cp "$KERNEL_BUILD/modules.builtin" "$OUT/usr/lib/modules/$KREL/modules.builtin"
cp "$KERNEL_BUILD/modules.builtin.modinfo" "$OUT/usr/lib/modules/$KREL/modules.builtin.modinfo"
touch "$OUT/usr/lib/modules/$KREL/modules.order"
depmod -a -b "$OUT" "$KREL"
chroot "$OUT" /usr/sbin/modprobe -n -v vhci_hcd
chroot "$OUT" /usr/sbin/modprobe -n -v mt7601u

echo "==> prune and package"
rm -rf "$OUT"/var/cache/apt/archives/*.deb "$OUT"/var/cache/apt/archives/partial/* \
       "$OUT"/var/lib/apt/lists/* "$OUT"/tmp/* "$OUT"/var/tmp/*
for m in proc sys dev/pts dev; do umount "$OUT/$m" 2>/dev/null || true; done
tar --numeric-owner -czf "$TARBALL" -C "$OUT" .
ls -lh "$TARBALL"
