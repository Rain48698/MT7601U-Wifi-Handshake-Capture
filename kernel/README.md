# 定制 WSL2 内核（MT7601U + monitor/注入 + USBIP）

`dist/assets/bzImage` 的构建来源：

- 上游源码：Microsoft **WSL2-Linux-Kernel**，tag `linux-msft-wsl-6.18.33.2`
  （GitHub: <https://github.com/microsoft/WSL2-Linux-Kernel>，GPL-2.0）
- 基础配置：`config.base`（从运行中的 WSL2 默认内核 `/proc/config.gz` 导出的 6.18.33.2 配置，约 8757 行）
- 增量配置：`config.fragment`，把下面这些选项从 `=m` 改为内建 `=y`：

```
CONFIG_USB=y
CONFIG_USBIP_CORE=y
CONFIG_USBIP_VHCI_HCD=y
CONFIG_USBIP_HOST=y
CONFIG_CFG80211=y
CONFIG_MAC80211=y
CONFIG_MT7601U=y
CONFIG_FW_LOADER=y
```

这样做的原因：WSL2 默认内核把 `mt7601u`/`mac80211`/`cfg80211`/`vhci-hcd` 编译为模块，普通 `.wslconfig` 发行版没有对应 `/lib/modules`，换电脑或 WSL 升级后极易加载失败；把这些驱动直接内建后，专用发行版只需要内核 + 固件即可在 monitor 模式下工作，也不依赖宿主 WSL 内核版本。

## 复现构建

```bash
sudo apt-get install -y git make gcc flex bison bc libssl-dev libelf-dev dwarves
sudo bash kernel/build_wsl_kernel.sh
# 产物：kernel/out/bzImage、modules.builtin、modules.builtin.modinfo
```

脚本默认浅克隆微软上游对应 tag，把 `config.base` 复制为 `.config`，用 `scripts/config` 应用 `config.fragment`，`make olddefconfig && make -j$(nproc) bzImage`。

产物 `bzImage` 与 `modules.builtin*` 的 SHA256：

- 本仓库 Release `v1.0.0` 附件里的 `WifiHandshakeCapture-v1.0.0.zip` 包含按上述配置构建的 `assets/bzImage`（18,743,808 字节）。
- 内核版本字符串：`6.18.33.2-microsoft-standard-WSL2`。

## 许可证说明

`bzImage` 是 GPL-2.0 内核的二进制衍生作品，其完整对应源码可通过上述上游 tag + `config.base` + `config.fragment` + `build_wsl_kernel.sh` 复现获得。本仓库的构建脚本与配置文件采用 MIT；内核源码及生成的 `bzImage` 遵循 GPL-2.0。
