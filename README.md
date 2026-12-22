<p align="center"><b>简体中文</b> | <a href="README.en.md">English</a></p>

# 余量观测台 · Windows 测试版

**帮你盯着 AI 助手还剩多少次数的小窗口。**

现在很多 AI 助手（比如 Claude、Codex）不能无限用，用多了就会被暂停，要等几个小时甚至一周才恢复。可是还剩多少、什么时候恢复，得一个个打开去翻，很麻烦。

余量观测台就像汽车上的油表：打开它，一眼就能看到每个 AI 助手还剩多少、多久以后加满。它也能缩成桌面角落里的一个小圆球，随时瞄一眼。手机、平板连上家里同一个 Wi-Fi，也能看。

它不用你输入任何账号密码，只是读一读你电脑上已经登录好的 AI 软件自己记下的数字。另外还有几个顺手的小功能：看看鼠标、键盘还剩多少电，提醒你关注的球队什么时候比赛。

<p align="center"><img src="docs/zh/desktop.png" width="720" alt="电脑上的主窗口：大表盘是还剩多少，电池是本周还剩多少，下面是多久以后恢复"><br><sub>电脑上的主窗口</sub></p>

<table>
<tr>
<td align="center" valign="top"><img src="docs/orbs.png" width="200" alt="桌面小球，四种颜色对应四个 AI 助手"><br><sub>缩成桌面小球</sub></td>
<td align="center" valign="top"><img src="docs/zh/phone.png" width="170" alt="闲置手机当看板"><br><sub>闲置手机当看板</sub></td>
<td align="center" valign="top"><img src="docs/zh/ipad.png" width="380" alt="iPad 当看板"><br><sub>iPad 当看板</sub></td>
</tr>
</table>

*截图用的是示例数据，账号名和网络地址都是编的。*

**[点这里下载（v0.5.1 测试版）](https://github.com/rubiofausto/quota-observatory/releases/download/v0.5.1/quota-observatory-win-x64.zip)**　·　[以前的版本](https://github.com/rubiofausto/quota-observatory/releases)　·　[遇到问题来这里说](https://github.com/rubiofausto/quota-observatory/issues)

## 怎么用

1. 点上面的“点这里下载”，会下载一个压缩包。电脑需要是 Windows 10 或 Windows 11。
2. 在压缩包上点右键，选「全部解压缩」，解压到一个新文件夹里，比如桌面上新建一个。**里面的文件一个都别删。**
3. 打开文件夹，双击 **余量观测台.exe**，就能看到了。

就这三步。它会自动去找你电脑上已经登录好的 AI 软件，不用另外设置。

## 常见问题

- **打开后一片空白？** 你的电脑可能少了一个微软的小组件。[点这里下载安装](https://developer.microsoft.com/microsoft-edge/webview2/#download)（选 Evergreen Bootstrapper），装好后重新打开就行。
- **某个 AI 显示“等待”？** 先确认你在这台电脑上打开过这个 AI 软件，并且已经登录。
- **数字准不准？** 大部分时候是准的。有时候 AI 软件自己还没更新数字，这里也会慢一点。写着“预计”的时间是估算的，仅供参考。
- **会不会偷我的账号？** 不会。它从来不让你输入密码，只是看一看电脑上已经有的数字。
- **反馈问题时**，截图前请把账号名、网络地址遮住，也不要上传登录文件。

---

## 详细说明

下面的内容写给想了解更多细节的人，普通使用可以不看。

目前支持 Codex、Claude、Antigravity 和 Grok Bot。首页显示最近使用的两个应用，滚轮可以翻页。第三方客户端更新、缓存延迟或网络不可用都可能影响读数，预计重置时间请以对应客户端为准。

### 各应用的读取条件

| 应用 | 读取条件 |
| --- | --- |
| Codex | 本机已登录，并能找到命令行程序 `codex.exe`。可用 `codex --version` 检查。 |
| Claude | 登录 Claude 桌面端，使用本地用量历史和缓存。首次同步可在客户端打开「设置 → 用量」。工作区不明确时可能暂不显示。 |
| Antigravity | 客户端正在运行并已登录。观测台连接本机客户端的服务。 |
| Grok Bot | 登录桌面客户端，读取本地登录状态和周用量缓存。目前只提供周额度。 |

### 多账号与重置时间

- Codex、Claude、Antigravity 和 Grok Bot 各自保存本机已确认账号的额度记录。切换账号时，观测台会校对账号身份。读数暂时不可用但账号已确认时，可回看该账号的上次记录。四个应用暂时连不上时，如果对应应用只有一份已确认的记录，会显示缓存额度和重置时间，隐藏账号名。账号不明确且有多份记录时不猜测。明确退出或切换账号时不沿用旧账号的额度。
- 每款应用最多显示三个最近使用的付费副账号，每 10 秒切换一次。副账号栏显示上次读取时间和当时的额度，不会在后台登录其他账号。未识别套餐、免费和试用账号不进入轮播。当前账号不受套餐筛选限制。
- 名称不可用时显示本机编号。同一账号的不同工作区不当作不同账号展示。Grok Bot 在身份记录冲突、用量早于登录记录或团队不匹配时可能需要等待新数据。
- 有两个周期时，左侧仪表显示短期额度，右侧电池显示周额度。只有周额度时，仪表、电池和悬浮球都显示同一份周额度，倒计时显示周重置时间。Claude 根据桌面端的本地用量记录估算部分重置时间，界面会标明「预计」。已知的 5 小时重置时间到点后先显示预计满额，收到新读数后再校正。

### 调色盘菜单

点击电脑看板上日期左边的调色盘。下面三项默认关闭，可按需勾选，再点「保存并重启」。

- **比赛预告和提醒**　在 Windows「比赛预告 → 管理关注」中选择球队、战队或整项赛事，赛程按北京时间显示。星标控制展示，铃铛控制通知，关注整个赛事不会自动开启全场提醒。可单独开关赛前、开赛、进球、Dota 2 大比分和完场通知。选择保存在本机，iPad 跟随电脑。足球使用 ESPN，Dota 2 使用 OLLO，备用来源为 BBC Sport 和 Hawk Live。名单随版本更新，赛程与比分以来源可提供的数据为准。
- **联网检测和重置预报**　访问 ip.net.coffee、claude.ai、IPPure 和 UsageReset。这些服务会看到访问请求的网络地址。评分和预报仅供参考。
- **iPhone / iPad 看板**　开启前请阅读下方的局域网说明。

默认在主屏幕打开，无需指定显卡。蓝牙电量取决于 Windows 和设备上报情况。USB 接收器目前只适配以下型号：Razer DeathAdder V2 X HyperSpeed、迈从 K99 V2。

### 连接 iPhone 和 iPad

**只在可信网络开启。** 看板使用未加密的 HTTP，同一子网内能连接电脑 18080 端口的设备无需密码即可查看主账号和当前轮播副账号的显示名、额度、设备信息和已开启的网络检测结果。请勿将端口暴露到公网。

1. 电脑和手机或平板连接同一家庭网络。开启看板并重启后，再次点击电脑端的调色盘。
2. 在 Safari 中输入菜单实际显示的完整地址，包括开头的 `http://` 和末尾的 `:18080`。电脑端需要保持运行。
3. 可以从 Safari 分享菜单添加到主屏幕。电脑换网络后看板会在十几秒内自动恢复，地址可能改变，请在电脑端调色盘里重新核对。若无法连接，检查是否处于访客网络、设备隔离或防火墙限制下。

### 更新与本机数据

- 启动时和之后每天会向 GitHub 查询一次有没有新的公开版本，包含测试版，只查询、不下载。有新版时调色盘按钮上会出现小圆点，点「更新到…」才会更新，也可以随时点「检查更新」。确认后下载、核对 SHA-256 校验值，备份变动文件并重启。旧文件在程序旁的 `备份-日期时间-编号` 目录中。写入失败时程序会尝试恢复原文件。
- 需要手动更新时，先右键托盘图标选「退出」，再用新版完整 ZIP 解压覆盖。还原旧版本可重新解压对应的完整 ZIP。
- 点窗口右上角的 × 只会收到托盘，程序继续运行。左键点托盘图标重新打开，右键选「退出」才会关闭程序。
- 功能开关、本机别名、历史缓存和窗口位置等保存在当前 Windows 用户的 `%LOCALAPPDATA%\QuotaPanel`，更新不会将这些文件替换。分享时请只分享发布页提供的 ZIP。

### 从源码构建

在 Windows x64 上，安装 .NET Framework 4.8 和 Node.js（回归测试使用），在项目根目录运行以下 PowerShell 命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\测试\RunQuotaRegression.ps1 -Executable .\dist\余量观测台.exe
```

便携包输出到 `dist\quota-observatory-win-x64.zip`。请完整解压后运行。

## 许可

本项目原创代码采用 [MIT 许可](LICENSE)。WebView2 和 Zstandard 分别附有[微软许可](源码/WebView2-LICENSE.txt)和 [Zstandard 许可](源码/Zstandard-LICENSE.txt)。部分 USB 接收器通信格式参考 [BrimDeck](https://github.com/MoFeng2223/BrimDeck/blob/v1.3.3/src/BrimDeck.Core/DeviceProtocols.cs)。第三方品牌和标识归各自权利人所有。本项目与所支持的 AI 服务商无官方关联。
