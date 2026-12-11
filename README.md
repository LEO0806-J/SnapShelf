# SnapShelf

一个极简、轻量的 Windows 桌面截图悬浮收纳栏（WPF + .NET 8）。  
**连续在 App A 截多张图 → 切到 App B 直接从右侧毛玻璃栏逐张拖出使用。**

A lightweight, frosted-glass floating screenshot shelf for Windows (WPF + .NET 8).  
Capture multiple screenshots in one app, then drag and drop them directly into any other app.

---

## ✨ 功能特性 / Features

- **毛玻璃侧边栏（自动跟随深色/浅色主题）**：仅背景启用半透明毛玻璃模糊，缩略图、卡片与按钮保持实色清晰，四周留白 + Win11 原生圆角；默认实时跟随 Windows 深色/浅色模式切换，也可在托盘菜单手动指定浅色或深色。
- **双模式采集截图**：
  - **自动监听剪贴板（默认开启）**：无缝兼容系统 `PrtSc`、微信截图、Snipaste 等任意截图工具，截完自动从上到下依次收纳。
  - **内置框选截图**：全局快捷键 `Ctrl + Shift + A`，按显示器各自原生分辨率与 Per-Monitor DPI 逐屏精准抓取，支持混合 DPI 多屏环境。
- **跨应用直接拖拽 & 单击复制**：
  - 按住缩略图直接拖入微信、QQ、Word、PPT、浏览器上传框、Notion、Photoshop 等软件；拖出后默认保留在列表中方便复用。
  - 单击缩略图可一键复制回剪贴板。
- **截图防遮挡（双重保障）**：
  - 启用 Windows 原生 `WDA_EXCLUDEFROMCAPTURE`，截图时不会拍到侧边栏本身。
  - 检测到系统截图工具（`PrtSc`）拉起时自动瞬间隐藏，避免视觉遮挡，截完自动滑出。
- **丝滑水平滑动 & 智能隐藏**：
  - 停靠在主屏右侧，纯水平方向（右 → 左 / 左 → 右）滑动弹出与收纳。
  - 未固定且鼠标离开窗口 5 秒后自动向右滑出隐藏（不留灰色边缘条），鼠标移到主屏最右边缘可再次唤出。
  - 点右上角 `✕` 彻底关闭窗口（鼠标靠右不会误触弹出），下次按 `PrtSc` 完成截图时自动滑出。
- **轻量常驻 & 开机自启**：
  - 单文件发布仅约 200 KB，后台线程异步编码 4K/8K 大图不卡顿，托盘右键菜单支持一键开关 **开机自启**（静默启动到后台）。

---

## 🔒 隐私与本地存储说明 / Privacy

- SnapShelf 完全离线运行，**无任何联网请求或遥测**。
- 为了支持向其他应用拖放文件，暂存的截图会以明文 PNG 形式临时保存在 `%LOCALAPPDATA%\SnapShelf\Shots` 目录中。
- 点击“清空”、单张删除、退出程序或下次启动时都会自动清理这些临时文件；如果你截取了敏感内容，用完后建议随手点击右上角 **清空**。

---

## 🚀 快速开始 / Getting Started

### 直接下载使用
前往本仓库右侧的 **[Releases](https://github.com/LEO0806-J/SnapShelf/releases)** 页面，按需选择任意一个单文件版本下载并双击运行：

- **`SnapShelf-standalone.exe`**（**推荐，一键即用**）：内置 .NET 8 运行时，无需安装任何运行环境，任何 Windows 10/11 电脑下载直接双击运行。
- **`SnapShelf.exe`**（**极简轻量版，~240 KB**）：体积超小，适合已安装 [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) 的电脑。

### 从源码编译 / Build from Source
需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（Windows 10/11）：

```powershell
# 编译运行
dotnet run

# 打包为单文件可执行程序
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish
```

---

## ⌨️ 快捷键与操作 / Shortcuts & Controls

| 操作 | 说明 |
| :--- | :--- |
| `PrtSc`（或任意截图工具） | 截完图自动滑出右侧栏并收入列表 |
| `Ctrl + Shift + A` | 启动内置全屏框选截图（`Esc` 或右键取消） |
| 按住缩略图拖拽 | 直接以 PNG 文件 / 位图形式拖入其他应用 |
| 单击缩略图 | 复制该截图回剪贴板 |
| 右上角 `固定` | 暂停 5 秒无操作自动收纳 |
| 右上角 `✕` | 滑出并隐藏窗口（禁用鼠标靠右弹出，下次截图自动唤醒） |
| 系统托盘右键菜单 | 展开/关闭窗口、框选截图、清空、开机自启、退出程序 |

---

## 📄 License

[MIT](LICENSE) © 2026 [LEO0806-J](https://github.com/LEO0806-J)
