# 余量观测台

Windows 桌面额度看板。首页显示最近切到的两个 Agent，在这两个窗口之间来回切换时，卡片位置保持稳定。鼠标滚轮可翻到第二页，也可把额度面板缩成桌面悬浮球。Windows 桌面端还有键鼠电量页，显示系统或设备能读出的电量。

## 下载和使用

**[下载 Windows 10 / 11 64 位便携版（ZIP）](https://github.com/rubiofausto/quota-observatory/releases/latest/download/quota-observatory-win-x64.zip)**　·　[查看发布记录](https://github.com/rubiofausto/quota-observatory/releases)

1. 下载 `quota-observatory-win-x64.zip`。如果已经拿到压缩包，直接从第 2 步开始。GitHub 上的 `Source code` 和 `Code → Download ZIP` 只提供源码。
2. 右键压缩包，选择「全部解压缩」。打开解压后的文件夹，双击 **余量观测台.exe**。请把程序、`界面` 文件夹和 DLL 文件放在一起。
3. 在本机登录你使用的 AI 客户端，观测台会读取对应账号的额度。无需安装 Git 或编译工具。

如果电脑提示缺少 WebView2，请安装[微软 WebView2 运行组件](https://developer.microsoft.com/microsoft-edge/webview2/#download)（Evergreen Bootstrapper），再打开观测台。

> **局域网提醒**　观测台启动时会尝试开启手机和平板看板。同一子网内能连到电脑 18080 端口的设备无需密码即可查看额度和网络检测结果。请只在可信网络中使用。

## 连接 Agent

| Agent | 使用方式 |
| --- | --- |
| Codex | 在本机登录 Codex。观测台需要能找到 Codex CLI 的 `codex.exe`，可用 `codex --version` 检查。 |
| Claude | 登录 Claude 桌面客户端。观测台在后台读取桌面端的本地用量缓存。首次同步时，可以在 Claude 里打开「设置 → 用量」。读到当前账号的套餐后，观测台会按账号和工作区保存，直到读到新的套餐信息。能识别的 Claude Code 终端窗口可以参与首页排序。 |
| Antigravity | 打开并登录本机 Antigravity 客户端。 |
| Grok Bot | 登录本机 Grok Bot 桌面客户端。观测台读取 `%AppData%\Grok Bot\desktop-status.json` 的登录状态（`signedIn`），并读取 `%AppData%\Grok Bot\sand-client-persistence\` 下的周用量缓存（`weekly-usage.cache`）。周额度的已用比例和重置时间显示在 Grok 卡上；Grok 没有 5 小时额度，主环按 100% 显示。启动时、每 5 分钟以及缓存文件变化时读取。桌面窗口可以参与首页排序。手机页的 Grok 卡目前仍显示「待接入」。 |

观测台沿用本机 Agent 的登录状态。网络出口检测会访问 `ip.net.coffee` 和 `claude.ai`。网络环境评分来自 IPPure，参考重置预报来自 UsageReset，比赛预告使用 ESPN 和 ollo.gg 的数据。手机和平板可以在同一可信局域网中访问 `http://电脑的局域网IP:18080`，浏览器可看到这台电脑的额度和网络检测结果。

首次同步时，Claude 的用量缓存可能先返回额度，稍后才返回套餐。同时缓存了多个工作区且无法确认当前工作区时，观测台暂不显示 Claude 数据。

## 从源码打包

克隆仓库后，在仓库目录打开 Windows PowerShell，运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1`。生成的便携包位于 `dist/quota-observatory-win-x64.zip`。

便携包内的 `libzstd.dll` 来自 [Zstandard v1.6.0 的 Windows x64 发布包](https://github.com/meta/zstd/releases/tag/v1.6.0)，并随包附上 BSD 许可证。
