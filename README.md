# MT7601U WiFi 握手包抓取工具（Windows EXE + WSL2）

[![Adapter](https://img.shields.io/badge/Adapter-MT7601U-ff6600)](#)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20%2B%20WSL2-0078d4)](#)
[![.NET](https://img.shields.io/badge/.NET-8.0-512bd4)](#)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

**简体中文** | [English](README.en.md)

这是一款专门面向 **MT7601U（MediaTek 802.11n USB 无线网卡，VID:PID `148f:7601`）** 的 Windows 图形化 WiFi 握手包抓取工具。它把 **WSL2、定制内核、USB 直通、monitor 模式、信道扫描、客户端发现、定向 deauth、EAPOL 握手识别和 hashcat `.22000` 转换** 全部封装进一个可执行文件里，换一台 Windows 电脑也能一键部署使用。

> English summary: A Windows WPF + WSL2 toolkit dedicated to the **MT7601U** USB Wi-Fi adapter. It deploys a custom WSL2 kernel with built-in `mt7601u`/`mac80211`/`cfg80211`/USBIP drivers, passes the USB adapter through, scans 2.4 GHz APs, captures WPA/WPA2 4-way handshakes with targeted deauthentication, and outputs `.pcap` + hashcat `.22000`.

> 作者：**Rain48698** · GitHub：<https://github.com/Rain48698>
>
> 程序为开源项目，仅供用于研究测试，请勿用于违法行为！

## 为什么做这个

- 普通 Windows 驱动不支持 monitor 模式和 802.11 帧注入；Kali 虚拟机又要单独装系统、配 USB 直通。
- WSL2 默认内核**不带** `mt7601u` 驱动，且模块版本必须严格匹配（vermagic/modversions/`struct module` 大小/BTF），换电脑或 WSL 一升级就失效。
- 本项目直接内置一个把 `mt7601u`、`mac80211`、`cfg80211`、`USBIP` 全部编译为**内建**的 WSL2 内核，配合专用精简 rootfs，做到：**拷贝一个目录 → 运行 EXE → 扫描 → 抓包 → 得到 `.pcap` 和 `.22000`**。

## 特性

- **只针对 MT7601U 做稳**：自动识别 `148f:7601`，`usbipd bind/attach` 直通到 WSL2，自动进入 monitor 模式。
- **自带定制 WSL2 内核**：18 MB `bzImage`，内置 `CONFIG_MT7601U=y`、`CONFIG_MAC80211=y`、`CONFIG_CFG80211=y`、`CONFIG_USBIP_CORE=y`、`CONFIG_USBIP_VHCI_HCD=y`、`CONFIG_USB=y`，不依赖宿主 WSL 内核版本。
- **专用 Ubuntu rootfs**：58 MB 压缩包，内置 Python 抓包助手、`iw`、`iproute2`、`hcxtools`、`kmod`、`mt7601u.bin` 固件。
- **2.4GHz 扫描**：13 个信道轮询，解析 beacon/probe response，列出 SSID / BSSID / 信道 / 信号强度，也支持手动填写目标。
- **抓包与自动停**：锁定目标信道抓包，自动解析 EAPOL-Key 并匹配 M1/M2/M3/M4；抓到有效握手对自动停止。
- **定向 Deauth**：自动发现客户端 MAC，选中后自动按设定轮数发送定向 deauth 触发重连（可自动重试），也支持手动按钮和参数调整。
- **输出开箱即用**：每次保存弹窗选择位置，同时保存原始 `.pcap` 并自动调用 `hcxpcapngtool` 生成 hashcat `.22000`。
- **环境自恢复**：退出时自动断开 USB 直通并恢复原 `.wslconfig`，不影响你原来的 WSL 发行版；异常退出后下次启动也会自动恢复。
- **面向异机**：Win10 22H2+ / Win11 x64，缺 WSL 或 usbipd-win 时提供在线安装引导。

## 下载与使用

1. 前往 [Releases](../../releases) 下载 `WifiHandshakeCapture-v1.0.0.zip` 并解压。
2. 插入 **MT7601U** USB 无线网卡，右键 `WifiHandshakeCapture.exe` 以管理员身份运行。
3. 首次使用：
   - 没有 WSL：点击“一键安装/修复环境”（会执行 `wsl --install --no-distribution`，可能需要重启）。
   - 没有 usbipd-win：程序会调用 `winget` 或下载官方 MSI 安装。
   - 在“USB 设备”中选中网卡 → 点击“绑定并连接网卡到 WSL”。程序会自动导入专用发行版、切换定制内核、attach USB 并启动抓包助手。
4. 点击“扫描 WiFi（约 8 秒）”，选中目标，或手动填入 SSID / BSSID / 信道。
5. 点击“开始抓包”，等待客户端出现并自动发送定向 deauth；抓到有效握手后自动停止。
6. 弹窗选择保存路径，得到 `.pcap` 和同名 `.22000`，例如：

```bash
hashcat -m 22000 capture.22000 wordlist.txt
```

> 程序只负责抓包与格式转换，不包含密码破解功能。

## 实测

已在本机 **Windows 11 + WSL2** 环境用真实 2.4GHz WPA2 AP 完成端到端实测：

- 自动扫描发现目标并锁定信道（6）→ 自动发现客户端 → 定向 deauth → 捕获 **M1+M2** 握手 → 自动停止
- 保存 `.pcap`（约 55 KB）并成功转换出 hashcat `.22000`（`WPA*02*...`）
- 退出后 `.wslconfig` 完整恢复、WSL 关闭、USB 直通断开

## 工作原理

```
┌──────────────────────── Windows 11/10 ────────────────────────┐
│  WifiHandshakeCapture.exe (C# WPF, .NET 8, 管理员权限)        │
│   ├─ EnvironmentService  检测/安装 WSL、usbipd-win，导入发行版 │
│   ├─ WslKernelManager    备份 .wslconfig → 指向定制 bzImage    │
│   ├─ UsbipdService       bind --force + attach --wsl           │
│   └─ WslAgentClient      JSONL ↔ python3 /opt/wifitool/agent.py│
└───────────────────────────────┬───────────────────────────────┘
                                │ usbipd-win (USB/IP)
┌────────────────────────── WSL2 虚拟机 ────────────────────────┐
│  定制内核 6.18.33.2-microsoft-standard-WSL2                    │
│   └─ built-in: mt7601u · mac80211 · cfg80211 · usbip/vhci-hcd │
│  Ubuntu 24.04 rootfs (WifiHandshakeTool)                      │
│   ├─ agent.py  AF_PACKET monitor 收发、扫描、deauth、EAPOL 识别│
│   └─ hcxpcapngtool  pcap → .22000                             │
└───────────────────────────────────────────────────────────────┘
```

- **抓包**：`agent.py` 用 Python 标准库 `AF_PACKET` 在 monitor 接口上收包，自行写 radiotap pcap（linktype 127）。
- **握手识别**：解析 EAPOL-Key，按 Key ACK/MIC/Install/Secure 位分类 M1–M4，匹配 M1+M2（同 replay）、M2+M3（replay+1）或 M3+M4。
- **Deauth**：向选定单播客户端发送 reason 7 的 deauth 帧；Python 注入失败时回退到静态编译的 `/opt/wifitool/inject`。
- **保存**：把 WSL 内临时 pcap 复制到 `/mnt/<drive>/...`，再执行 `hcxpcapngtool -o out.22000 in.pcap`。

## 仓库结构

```
.
├─ src/WifiHandshakeCapture/   # C# WPF 应用源码
│  ├─ MainWindow.xaml(.cs)     # 界面与流程控制
│  ├─ Services/                # WSL/内核/usbipd/agent 客户端
│  ├─ app.manifest             # requireAdministrator
│  └─ WifiHandshakeCapture.csproj
├─ agent/agent.py              # Linux 侧抓包助手
├─ kernel/                     # 定制内核可复现构建
│  ├─ config.base              # WSL2 6.18.33.2 基础配置
│  ├─ config.fragment          # 内建 mt7601u/mac80211/USBIP 等
│  ├─ build_wsl_kernel.sh
│  └─ README.md                # GPL-2.0 源码说明
├─ rootfs/                     # 精简 Ubuntu rootfs 构建脚本
├─ tools/inject.c              # 静态注入回退程序
├─ README.md                   # 简体中文（默认）
├─ README.en.md                # English
└─ LICENSE                     # MIT（内核产物为 GPL-2.0）
```

## 从源码构建

### 1. Windows EXE

需要 .NET 8 SDK：

```powershell
dotnet publish src\WifiHandshakeCapture\WifiHandshakeCapture.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist
```

### 2. 定制 WSL2 内核

```bash
sudo apt-get install -y git make gcc flex bison bc libssl-dev libelf-dev dwarves
sudo bash kernel/build_wsl_kernel.sh
# 产物：kernel/out/bzImage、modules.builtin、modules.builtin.modinfo
```

详见 [`kernel/README.md`](kernel/README.md)。上游为 Microsoft [WSL2-Linux-Kernel](https://github.com/microsoft/WSL2-Linux-Kernel) tag `linux-msft-wsl-6.18.33.2`（GPL-2.0），本仓库提供基础配置、增量配置和构建脚本用于复现。

### 3. rootfs

```bash
sudo apt-get install -y debootstrap gcc libc6-dev kmod linux-firmware
sudo bash rootfs/build_rootfs.sh
# 默认使用 http://archive.ubuntu.com/ubuntu；国内可加 MIRROR=http://mirrors.aliyun.com/ubuntu
```

把生成的 `kernel/out/bzImage` 和 `rootfs/rootfs.tar.gz` 放到 `dist/assets/`：

```
dist/
├─ WifiHandshakeCapture.exe
├─ README.md
├─ README.en.md
└─ assets/
   ├─ bzImage
   └─ rootfs.tar.gz
```

## 已知限制

- 仅支持 **MT7601U**（2.4 GHz，信道 1–13）；不支持 5 GHz 或其它网卡。
- Windows 10 22H2+ / Windows 11 x64；需要管理员权限（UAC）。
- 首次安装 WSL 需要联网，部分系统需要重启；切换定制内核会重启 WSL 虚拟机并关闭其它正在运行的 WSL 发行版（退出时恢复原 `.wslconfig`）。
- 定向 deauth 需要先观察到客户端活动，或手动填写客户端 MAC；完全静默的客户端可能暂时无法发现。
- `.22000` 转换依赖抓到的 EAPOL 对完整性；失败时 pcap 仍会保留，可用 Wireshark / hcxtools 进一步处理。
- 扫描和抓包仅针对 2.4GHz 信道；请仅在你拥有或获授权的网络中使用。

## 作者

- **Rain48698**
- GitHub：<https://github.com/Rain48698>
- 项目仓库：<https://github.com/Rain48698/MT7601U-Wifi-Handshake-Capture>

程序为开源项目，仅供用于研究测试，请勿用于违法行为！

## License

- 本项目原创代码（WPF 应用、agent、构建脚本、rootfs 脚本等）：[MIT](LICENSE)
- `assets/bzImage` 及其构建输入来自 GPL-2.0 的 Microsoft WSL2 内核，详见 [`kernel/README.md`](kernel/README.md)
- rootfs 中的 Ubuntu 软件包、`hcxtools`、`mt7601u.bin` 固件遵循各自上游许可证
