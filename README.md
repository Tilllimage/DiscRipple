# 碟漾 DiscRipple

> 为 PC 光驱聆听而作的本地音乐播放器。把光盘放进来，让旧时光重新泛起涟漪。

碟漾（DiscRipple）是一款面向 Windows 的本地光盘音乐播放器。它直接读取 CD/DVD 光驱中的音频，在本机完成播放、歌词与封面展示，不上传任何数据。

当前版本：**1.1.0**

> 本项目采用 **PolyForm Noncommercial License 1.0.0**，禁止商业使用。详见 [许可证](#许可证)。

---

## 功能特性

- **CD-DA 直通播放**：直接读取音频 CD 的音轨，支持任意拖动进度。
- **数据光盘音频**：支持 `.mp3`、`.flac`、`.wav`、`.m4a`、`.aac`、`.ogg`、`.opus`、`.oga`。
- **三种读取模式**
  - 标准：按光驱标准速度读取，即插即听；
  - 低速静音：使用最低转速，读取跟不上时自动适度提速；
  - 预存：先把音频缓存到本地，之后光驱完全停转。
- **歌词与封面**：自动匹配同名 `.lrc` 歌词与封面图片；歌词匹配忽略符号与“歌词”等关键字。
- **Windows 自动播放**：可注册为 CD / DVD 音频 / 数据光盘的自动播放程序。
- **界面自定义**：深色 / 浅色主题、5 套配色、自定义双色渐变与浓度、歌词字号、动态背景开关。
- **中英双语**：界面、提示与首次启动向导均支持中文 / English，可随时切换。
- **首次启动向导**：欢迎 → 语言 → 风格 → 自动播放 → 读取模式 → 高性能功能 → 完成。
- **实验性功能**：进度条拖动时歌词实时预览、更华丽的过渡动画。
- **本地优先**：音频、封面、歌词与设置均保存在本机，不联网、不上传。

## 系统要求

- Windows 10 或 Windows 11（x64）
- Microsoft Edge WebView2 Runtime（Windows 11 通常已内置；Windows 10 如未安装，请从 Microsoft 官网安装）
- 用于实际播放的 CD/DVD 光驱（无光驱时仍可打开界面）
- 发布包为自包含版本，**无需单独安装 .NET**

## 下载与运行

推荐使用安装包（当前用户安装，无需管理员权限）：

1. 下载 `DiscRipple-1.1.0-x64.msi`；
2. 双击安装，完成后从开始菜单启动「碟漾 DiscRipple」；
3. 首次启动会显示欢迎向导，按提示完成语言、风格、自动播放与读取模式设置。

也可以使用免安装版：

1. 下载并解压 `DiscRipple-1.1.0-win64.zip`；
2. 运行解压目录中的 `ShiGuang.exe`。

> 安装包会安装到 `%LOCALAPPDATA%\Programs\DiscRipple`，可在 Windows「应用和功能」中卸载。
> 可执行文件名保留为 `ShiGuang.exe`，用于兼容已有的自动播放注册与升级路径；程序显示名称为「碟漾 DiscRipple」。

## 使用说明

- 插入光盘后，碟漾会自动识别音频 CD 或数据光盘，并在曲目列表中列出内容。
- 点击右上角「曲目」查看音轨列表；点击「设置」进入完整设置页。
- 读取模式可在播放页的模式按钮或设置中随时切换。
- 歌词：将同名 `.lrc` 文件放在音频文件旁，或命名为「歌曲名-歌词.lrc」；匹配时会忽略符号与“歌词”关键字。
- 自动播放：在「设置 › 系统与诊断」中开启，或在空状态页点击「启用插入自动播放」。

### 快捷键

| 按键 | 功能 |
| --- | --- |
| `Space` | 播放 / 暂停 |
| `←` / `→` | 后退 / 前进 5 秒 |
| `↑` / `↓` | 音量加 / 减 |
| `Q` | 显示 / 隐藏曲目列表 |
| `F11` | 进入 / 退出全屏 |
| `Esc` | 退出全屏或关闭当前面板 |

## 数据与隐私

所有数据均保存在当前用户目录，不会上传：

| 内容 | 路径 |
| --- | --- |
| 设置 | `%LOCALAPPDATA%\ShiGuang\settings.json` |
| 预存缓存 | `%LOCALAPPDATA%\ShiGuang\cache` |
| 诊断日志 | `%LOCALAPPDATA%\ShiGuang\logs\app.log` |
| WebView2 数据 | `%LOCALAPPDATA%\ShiGuang\WebView2` |

遇到播放或自动播放问题时，可在「设置 › 系统与诊断」中打开日志目录，将日志提供给开发者定位。

## 从源码构建

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
# 编译
dotnet build src\ShiGuang\ShiGuang.csproj -c Release

# 发布为 Windows x64 自包含版本
dotnet publish src\ShiGuang\ShiGuang.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=false -p:DebugType=none `
  -o dist\ShiGuang

# 打包
Compress-Archive -Path dist\ShiGuang\* -DestinationPath dist\DiscRipple-1.1.0-win64.zip
```

### 本地预览（无窗口）

```powershell
dotnet src\ShiGuang\bin\Release\net8.0-windows\ShiGuang.dll --server-only
```

随后读取 `%TEMP%\shiguang-port.txt` 中的端口，在浏览器打开：

- `http://127.0.0.1:<端口>/`：正常界面
- `http://127.0.0.1:<端口>/?mock=1`：演示数据（无需光驱）
- `http://127.0.0.1:<端口>/?mock=1&oobe=1`：强制显示首次启动向导

## 项目结构

```text
src/ShiGuang/
├─ App.xaml.cs              # 应用启动、单实例与自动播放自检
├─ MainWindow.xaml(.cs)     # WPF 窗口、WebView2 宿主与窗口控制
├─ Services/
│  ├─ SettingsService.cs    # 设置持久化
│  ├─ OpticalDriveService.cs# 光驱与光盘识别
│  ├─ AutoPlayService.cs    # Windows 自动播放注册
│  ├─ DiscCacheService.cs   # 预存缓存
│  └─ DataDiscService.cs    # 数据光盘文件扫描
├─ Server/                  # 本地 HTTP 服务与 API
└─ web/                     # 原生前端
   ├─ index.html
   ├─ styles.css
   └─ app.js
```

前端不依赖任何第三方 JavaScript / CSS 框架。

## 许可证

本项目原创代码采用 **PolyForm Noncommercial License 1.0.0**。

- 允许：个人学习、研究、实验、私人娱乐、爱好项目，以及慈善组织、教育机构、公共研究机构、公共安全与卫生组织、环保组织、政府机构的非商业使用。
- 禁止：任何商业用途，包括但不限于销售、付费分发、商业产品集成、以盈利为目的的托管或服务。
- 这不是 OSI 认可的开源许可证，而是 **源码可见（source-available）** 许可证。转载或分发时请保留 [LICENSE](LICENSE) 与 `Required Notice`。

本项目不提供商业使用授权。

第三方组件仍按各自许可证授权，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 致谢

- 原始项目作者：[Tilllimage](https://github.com/Tilllimage)
- [.NET](https://github.com/dotnet/runtime) 与 [WPF](https://github.com/dotnet/wpf)（MIT）
- [Microsoft Edge WebView2](https://aka.ms/webview)（SDK 为 BSD-3-Clause）

---

## English Summary

**DiscRipple (碟漾)** is a local music player for Windows optical drives. It plays audio CDs and audio files on data discs, shows `.lrc` lyrics and cover art, offers standard / quiet low-speed / preloaded read modes, registers with Windows AutoPlay, and includes dark & light themes, custom gradients, a bilingual UI (Chinese / English) and a first-run setup wizard. All media, lyrics and settings stay on the local machine.

**License:** PolyForm Noncommercial License 1.0.0 — **commercial use is prohibited**. This is a source-available license, not an OSI-approved open-source license. See [LICENSE](LICENSE). Third-party notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
