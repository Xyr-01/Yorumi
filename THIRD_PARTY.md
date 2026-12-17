# 内置版第三方组件

Yorumi 通过独立进程调用下列未修改的 Windows x64 程序。原作者保留版权。相关组件不提供担保。随附组件各自适用上游许可证。再次分发前应核实所用构建的全部对应源码以及所链接依赖的许可。

## mpv

- [Windows 构建 20261210](https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261210) 采用 [mpv 源码 afd386480c](https://github.com/mpv-player/mpv/tree/afd386480c)、[源码压缩包](https://github.com/mpv-player/mpv/archive/afd386480c.tar.gz)、[构建脚本与依赖清单](https://github.com/shinchiro/mpv-winbuild-cmake/tree/75033c1e5b207aee88d0c44a5839331ba64dfb5d)、[构建记录](https://github.com/shinchiro/mpv-winbuild-cmake/actions/runs/48435676886) 和 [FFmpeg 源码](https://github.com/FFmpeg/FFmpeg/tree/a08586ab6)。
- mpv 默认许可为 GPL 2 或更高版本。具体版权与例外见随附的 `mpv-Copyright.txt` 和 `mpv-LICENSE.GPL.txt`。包内保留原版 `mpv.exe` 和 `mpv/fonts.conf`。

## qBittorrent

- [上游 5.3.1 发行页](https://github.com/qbittorrent/qBittorrent/releases/tag/release-5.3.1) · [对应源码压缩包](https://github.com/qbittorrent/qBittorrent/releases/download/release-5.3.1/qbittorrent-5.3.1.tar.xz) · [构建文件与依赖说明](https://github.com/qbittorrent/qBittorrent/tree/release-5.3.1)。
- 二进制发行物采用 GPL 3 或更高版本，含 OpenSSL 例外。详见 `qBittorrent-COPYING.txt`、`qBittorrent-AUTHORS.txt` 和 `GPL-3.0.txt`。包内保留原版 `qbittorrent.exe` 和 `qt.conf`。

两者的官方下载地址、归档及文件的 SHA-256 均在源码的 [PrepareTools.ps1](https://github.com/Xyr-01/Yorumi/blob/v4.4.1/PrepareTools.ps1) 中。7-Zip 仅在构建时用于提取文件。

内置版采用 [thumbfast](https://github.com/po5/thumbfast) 实现进度预览。随附脚本保留 MPL 2.0 声明，可查阅[对应源码](https://github.com/Xyr-01/Yorumi/blob/v4.4.1/src/profile/thumbfast.lua)。
