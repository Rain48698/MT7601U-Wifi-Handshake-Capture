# MT7601U WiFi Handshake Capture Tool (Windows EXE + WSL2)

[![Adapter](https://img.shields.io/badge/Adapter-MT7601U-ff6600)](#)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20%2B%20WSL2-0078d4)](#)
[![.NET](https://img.shields.io/badge/.NET-8.0-512bd4)](#)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

[简体中文](README.md) | **English**

A Windows GUI tool dedicated to the **MT7601U (MediaTek 802.11n USB Wi-Fi adapter, VID:PID `148f:7601`)**. It packages **WSL2, a custom kernel, USB passthrough, monitor mode, channel scanning, client discovery, targeted deauthentication, EAPOL handshake detection and hashcat `.22000` conversion** into a single executable that can be deployed on another Windows PC with one click.

> 作者：**Rain48698** · GitHub：<https://github.com/Rain48698>
>
> 程序为开源项目，仅供用于研究测试，请勿用于违法行为！
>
> (This is an open-source project for research and testing only. Do not use it for illegal activities.)

## Why this project

- Standard Windows drivers do not support monitor mode or raw 802.11 frame injection, while a Kali VM requires a separate OS and USB passthrough setup.
- The stock WSL2 kernel does **not** ship the `mt7601u` driver, and kernel modules must match exactly (vermagic, modversions, `struct module` size, BTF), so they break on another PC or after a WSL update.
- This project ships a custom WSL2 kernel with `mt7601u`, `mac80211`, `cfg80211` and `USBIP` built in, plus a dedicated minimal rootfs. The workflow is: **copy one folder → run the EXE → scan → capture → get `.pcap` and `.22000`**.

## Features

- **Built for MT7601U**: auto-detects `148f:7601`, passes the adapter through with `usbipd bind/attach`, and switches it to monitor mode inside WSL2.
- **Custom WSL2 kernel**: an 18 MB `bzImage` with `CONFIG_MT7601U=y`, `CONFIG_MAC80211=y`, `CONFIG_CFG80211=y`, `CONFIG_USBIP_CORE=y`, `CONFIG_USBIP_VHCI_HCD=y`, `CONFIG_USB=y`; independent of the host WSL kernel version.
- **Dedicated Ubuntu rootfs**: a 58 MB compressed rootfs containing the Python capture agent, `iw`, `iproute2`, `hcxtools`, `kmod` and the `mt7601u.bin` firmware.
- **2.4 GHz scanning**: polls channels 1–13, parses beacons/probe responses and lists SSID / BSSID / channel / signal; manual target input is also supported.
- **Capture with auto-stop**: locks the target channel, parses EAPOL-Key frames, matches M1/M2/M3/M4, and stops automatically once a valid handshake pair is captured.
- **Targeted deauth**: discovers client MACs automatically and sends targeted deauth frames on a configurable schedule to trigger reconnection, with automatic retries and a manual button.
- **Ready-to-use output**: a Save dialog appears for each capture; saves the raw `.pcap` and automatically converts it to hashcat `.22000` via `hcxpcapngtool`.
- **Self-restoring environment**: on exit, detaches USB passthrough and restores the original `.wslconfig`; also recovers automatically on the next launch after an abnormal exit.
- **Portable across PCs**: Windows 10 22H2+ / Windows 11 x64, with online installation guidance when WSL or usbipd-win is missing.

## Download and usage

1. Go to [Releases](../../releases), download `WifiHandshakeCapture-v1.0.0.zip` and extract it.
2. Plug in the **MT7601U** USB Wi-Fi adapter and run `WifiHandshakeCapture.exe` as Administrator.
3. First run:
   - If WSL is missing: click “一键安装/修复环境” (runs `wsl --install --no-distribution`; a reboot may be required).
   - If usbipd-win is missing: the app uses `winget` or downloads the official MSI.
   - Select the adapter under “USB 设备” and click “绑定并连接网卡到 WSL”. The app imports the dedicated distro, switches to the custom kernel, attaches the USB device and starts the capture agent.
4. Click “扫描 WiFi（约 8 秒）”, select the target, or fill in SSID / BSSID / channel manually.
5. Click “开始抓包”. Wait for clients to appear; targeted deauth is sent automatically and capture stops when a valid handshake is found.
6. Choose a save path in the dialog to get `.pcap` and the matching `.22000`, for example:

```bash
hashcat -m 22000 capture.22000 wordlist.txt
```

> This tool only captures packets and converts formats; it does not include password cracking.

## Verification

Tested end-to-end on **Windows 11 + WSL2** with a real 2.4 GHz WPA2 AP:

- Auto-scanned and locked channel 6 → discovered a client → sent targeted deauth → captured the **M1+M2** handshake → auto-stopped
- Saved a `.pcap` (~55 KB) and successfully generated a hashcat `.22000` (`WPA*02*...`)
- After exit, `.wslconfig` was fully restored, WSL was shut down, and USB passthrough was detached

## How it works

```
┌──────────────────────── Windows 11/10 ────────────────────────┐
│  WifiHandshakeCapture.exe (C# WPF, .NET 8, Administrator)     │
│   ├─ EnvironmentService  detect/install WSL, usbipd-win       │
│   ├─ WslKernelManager    backup .wslconfig → custom bzImage   │
│   ├─ UsbipdService       bind --force + attach --wsl          │
│   └─ WslAgentClient      JSONL ↔ python3 /opt/wifitool/agent.py│
└───────────────────────────────┬───────────────────────────────┘
                                │ usbipd-win (USB/IP)
┌────────────────────────── WSL2 VM ────────────────────────────┐
│  Custom kernel 6.18.33.2-microsoft-standard-WSL2              │
│   └─ built-in: mt7601u · mac80211 · cfg80211 · usbip/vhci-hcd │
│  Ubuntu 24.04 rootfs (WifiHandshakeTool)                      │
│   ├─ agent.py  AF_PACKET monitor RX/TX, scan, deauth, EAPOL   │
│   └─ hcxpcapngtool  pcap → .22000                             │
└───────────────────────────────────────────────────────────────┘
```

- **Capture**: `agent.py` uses Python's `AF_PACKET` on the monitor interface and writes radiotap pcap (linktype 127).
- **Handshake detection**: parses EAPOL-Key frames, classifies M1–M4 via Key ACK/MIC/Install/Secure bits, and matches M1+M2 (same replay), M2+M3 (replay+1) or M3+M4.
- **Deauth**: sends reason 7 deauth frames to a selected unicast client; falls back to the statically compiled `/opt/wifitool/inject` if Python injection fails.
- **Save**: copies the temporary pcap from WSL to `/mnt/<drive>/...`, then runs `hcxpcapngtool -o out.22000 in.pcap`.

## Repository layout

```
.
├─ src/WifiHandshakeCapture/   # C# WPF app source
│  ├─ MainWindow.xaml(.cs)     # UI and workflow
│  ├─ Services/                # WSL/kernel/usbipd/agent client
│  ├─ app.manifest             # requireAdministrator
│  └─ WifiHandshakeCapture.csproj
├─ agent/agent.py              # Linux-side capture agent
├─ kernel/                     # reproducible custom kernel build
│  ├─ config.base              # WSL2 6.18.33.2 base config
│  ├─ config.fragment          # built-in mt7601u/mac80211/USBIP etc.
│  ├─ build_wsl_kernel.sh
│  └─ README.md                # GPL-2.0 source notes
├─ rootfs/                     # minimal Ubuntu rootfs build script
├─ tools/inject.c              # static injector fallback
├─ README.md                   # Simplified Chinese (default)
├─ README.en.md                # English
└─ LICENSE                     # MIT (kernel artifact is GPL-2.0)
```

## Build from source

### 1. Windows EXE

Requires .NET 8 SDK:

```powershell
dotnet publish src\WifiHandshakeCapture\WifiHandshakeCapture.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

### 2. Custom WSL2 kernel

```bash
sudo apt-get install -y git make gcc flex bison bc libssl-dev libelf-dev dwarves
sudo bash kernel/build_wsl_kernel.sh
# outputs: kernel/out/bzImage, modules.builtin, modules.builtin.modinfo
```

See [`kernel/README.md`](kernel/README.md). Upstream source is Microsoft [WSL2-Linux-Kernel](https://github.com/microsoft/WSL2-Linux-Kernel) tag `linux-msft-wsl-6.18.33.2` (GPL-2.0); this repo provides the base config, config fragment and build script to reproduce it.

### 3. rootfs

```bash
sudo apt-get install -y debootstrap gcc libc6-dev kmod linux-firmware
sudo bash rootfs/build_rootfs.sh
# default mirror is http://archive.ubuntu.com/ubuntu; set MIRROR=... if needed
```

Place the generated `kernel/out/bzImage` and `rootfs/rootfs.tar.gz` under `dist/assets/`:

```
dist/
├─ WifiHandshakeCapture.exe
├─ README.md
├─ README.en.md
└─ assets/
   ├─ bzImage
   └─ rootfs.tar.gz
```

## Known limitations

- Supports **MT7601U only** (2.4 GHz, channels 1–13); no 5 GHz or other adapters.
- Windows 10 22H2+ / Windows 11 x64; Administrator privileges (UAC) required.
- First-time WSL installation requires Internet access and may require a reboot; switching the custom kernel restarts the WSL VM and closes other running WSL distros (the original `.wslconfig` is restored on exit).
- Targeted deauth needs observed client activity, or a manually entered client MAC; completely idle clients may not be discoverable.
- `.22000` conversion depends on complete captured EAPOL pairs; if conversion fails, the pcap is kept for Wireshark/hcxtools.
- Scanning and capture target 2.4 GHz channels only; use only on networks you own or are authorized to test.

## Author

- **Rain48698**
- GitHub: <https://github.com/Rain48698>
- Repository: <https://github.com/Rain48698/MT7601U-Wifi-Handshake-Capture>

This is an open-source project for research and testing only. Do not use it for illegal activities. (程序为开源项目，仅供用于研究测试，请勿用于违法行为！)

## License

- Original code in this project (WPF app, agent, build scripts, rootfs scripts, etc.): [MIT](LICENSE)
- `assets/bzImage` and its build inputs derive from the GPL-2.0 Microsoft WSL2 kernel; see [`kernel/README.md`](kernel/README.md)
- Ubuntu packages, `hcxtools` and `mt7601u.bin` firmware in the rootfs follow their respective upstream licenses
