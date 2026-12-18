# rootfs 构建说明

`build_rootfs.sh` 用 `debootstrap` 生成精简 Ubuntu 24.04（noble）rootfs，内置：

- `/opt/wifitool/agent.py`：抓包 / 扫描 / deauth / 保存助手
- `/opt/wifitool/VERSION`：版本标记，EXE 启动时校验
- `/opt/wifitool/inject`：由 `tools/inject.c` 静态编译的注入回退程序
- `/lib/firmware/mt7601u.bin`：MT7601U 固件
- `python3`、`iproute2`、`iw`、`hcxtools`（`hcxpcapngtool`）、`kmod`、`wireless-regdb`
- `/lib/modules/6.18.33.2-microsoft-standard-WSL2/modules.builtin*`：由定制内核构建产物生成，保证 usbipd 的 `modprobe vhci_hcd` 成功

使用（在 Linux 构建机 / WSL Ubuntu 内，root）：

```bash
sudo apt-get install -y debootstrap gcc libc6-dev kmod linux-firmware
sudo bash rootfs/build_rootfs.sh
# 如需使用国内镜像：
sudo MIRROR=http://mirrors.aliyun.com/ubuntu KERNEL_BUILD=/path/to/kernel/out bash rootfs/build_rootfs.sh
```

默认输出 `rootfs/rootfs.tar.gz`，放到 `dist/assets/rootfs.tar.gz` 即可被 EXE 导入。
