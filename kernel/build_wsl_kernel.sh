#!/usr/bin/env bash
# Build a WSL2 kernel with MT7601U / mac80211 / cfg80211 / USBIP built in.
# Requires a Linux build host with: git make gcc flex bison bc libssl-dev libelf-dev
# (plus dwarves/pahole if CONFIG_DEBUG_INFO_BTF* is enabled in config.base).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
KERNEL_TAG="${KERNEL_TAG:-linux-msft-wsl-6.18.33.2}"
KERNEL_REPO="${KERNEL_REPO:-https://github.com/microsoft/WSL2-Linux-Kernel.git}"
WORK="${WORK:-$ROOT/src}"
OUT="${OUT:-$ROOT/out}"

if [ ! -d "$WORK/.git" ]; then
  echo "==> Cloning $KERNEL_REPO @ $KERNEL_TAG"
  git clone --depth 1 --branch "$KERNEL_TAG" "$KERNEL_REPO" "$WORK"
fi

cd "$WORK"

if [ -f "$ROOT/config.base" ]; then
  echo "==> Using captured stock WSL2 kernel config (config.base)"
  cp "$ROOT/config.base" .config
else
  echo "==> Using upstream Microsoft/config-wsl"
  cp Microsoft/config-wsl .config
fi

echo "==> Applying config.fragment"
while IFS='=' read -r key val; do
  key="$(echo "$key" | tr -d '[:space:]')"
  val="$(echo "$val" | tr -d '[:space:]')"
  [ -z "$key" ] && continue
  case "$key" in \#*) continue ;; esac
  name="${key#CONFIG_}"
  if [ "$val" = "y" ]; then
    ./scripts/config --enable "$name"
  elif [ "$val" = "n" ]; then
    ./scripts/config --disable "$name"
  else
    ./scripts/config --set-val "$name" "$val"
  fi
done < "$ROOT/config.fragment"

make olddefconfig
echo "==> Effective options:"
grep -E '^CONFIG_(USB|USBIP_CORE|USBIP_VHCI_HCD|USBIP_HOST|CFG80211|MAC80211|MT7601U|FW_LOADER)=' .config

echo "==> Building bzImage"
make -j"$(nproc)" bzImage

mkdir -p "$OUT"
cp arch/x86/boot/bzImage "$OUT/bzImage"
cp modules.builtin "$OUT/modules.builtin"
cp modules.builtin.modinfo "$OUT/modules.builtin.modinfo"
sha256sum "$OUT/bzImage"
echo "==> Done: $OUT/bzImage"
