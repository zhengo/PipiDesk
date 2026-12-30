<p align="center"><img src="shared/art/xiaopi.svg" width="128" alt="戴圆眼镜、打领结的桌面小皮"></p>

# PipiDesk｜桌面小皮

**不接 AI，小皮也陪你上班。**

PipiDesk 是一只免费开源的 Windows 桌宠。装好就能用，无需登录。即使断网，小皮也会按你的作息提醒你喝水、起来走走，午休时安静下来，下班就打起盹。

[下载 Windows 版](https://github.com/zhengo/PipiDesk/releases/latest)　·　[安装与卸载](windows/installer/README.md)　·　[连接智能体和费用说明](docs/PARTNERS.md)　·　[隐私](PRIVACY.md)　·　[MIT](LICENSE)

**Windows 10 22H2 / 11 x64 · .NET Framework 4.8 · 0.15.1 · 合璧出品**

## 不接 AI，能做什么？

| 陪你过一天 | 提醒你歇一歇 | 看看这一周 |
| --- | --- | --- |
| <img src="docs/screens/day.png" width="248" alt="设置工作日和午休"> | <img src="docs/screens/water.png" width="248" alt="喝水提醒和延后选项"> | <img src="docs/screens/myweek.png" width="248" alt="按小时查看节奏示例"> |
| 自定工作日、午休和下班时间。临时加班只改当天。空下来可以摸摸头、喂块饼干。 | 喝水、走动、伸展和远眺都能单独设置。忙时延后或跳过，开专注模式就暂停提醒。 | 打开「设置 → 我的」，先看示例。想记录自己的节奏，再开启本机记录。 |

### 「今天都延后 5 次啦。」

<img src="docs/screens/snooze5.png" width="300" alt="第五次延后时的本地关心气泡">

选「+10 分」，小皮先给你留点时间。今天第 3 次起，它会多关心一句。到了第 5 次，小三角开始撒娇，提醒时间仍由你决定。

每天第一条常规提醒会换个问候，中秋还会惦记你有没有空赏月。同样是当天第 5 次延后，连续 365 天整句不同。小皮在本机搭配短句，短语会复用，无需 AI。不开记录时，退出就忘记本次运行里的延后次数。

### 给自己留点休息时间

**健康习惯**是默认视图。绿色越深，点过「完成」的比例越高。比如完成 3 次、跳过 1 次，完成率就是 75%。延后、未操作和临时提醒不计。灰格表示没有可算的回应。喝水、走动、远眺、伸展、下午茶和手腕放松会分开显示完成次数。

**工作强度**用橙色表示估算的累计工作时间。颜色越深，合计时间越长，中间可能休息过。常看到一排深色格子？下次忙到这里，离开屏幕走一走。

| 健康习惯 · 看提醒完成率 | 工作强度 · 看累计时间 |
| --- | --- |
| <img src="docs/screens/week.png" width="390" alt="绿色正方形热力图和六项活动次数"> | <img src="docs/screens/work-week.png" width="390" alt="橙色正方形热力图和估算工时"> |

[周报](docs/screens/myweek.png)每格一小时，[月报](docs/screens/mymonth.png)和[年报](docs/screens/myyear.png)每格一天。老记录缺少小时明细时，健康习惯周报按天显示。两种视图都可导出 PNG。

**节奏记录默认关闭。** 开启后只在本机统计，随时可停记或清除。图片先预览、再自行保存和分享。[计时与隐私](docs/RHYTHM.md) · [设置手腕提醒](docs/screens/reminders.png)

**想聊天，再接 AI。** 聊天是可选的试验功能，需要联网并自行配置授权。连接后按 **Alt + Shift + X** 打开输入框，收到的回复会显示在小皮身边。消息会发给所选平台，第三方可能另行收费。离线时可以收到本地提醒，不能生成 AI 回复。[智能体中心示例](docs/screens/agents.png) · [授权和费用说明](docs/PARTNERS.md)

## 从第一次见面开始

1. 在 [GitHub Releases](https://github.com/zhengo/PipiDesk/releases) 选择文件名以 `-setup.exe` 结尾的安装包。程序未签名，请先比对同页 SHA-256。GitHub 的 Source code 是源码包。
2. 右键小皮 → 设置，给它起名，设置工作日、午休和下班时间。**无需登录就能用陪伴、作息和本地提醒。** 默认不开机启动。
3. 想聊天时，再从「智能体中心」添加自己的连接。各平台的权限、额度和账单独立，请阅读[计费说明](docs/PARTNERS.md)。个人订阅不一定抵扣 API 用量。

<p align="center">
<img src="docs/screens/eyes.png" width="104" alt="睁眼看你">
<img src="docs/screens/stride.png" width="104" alt="走两步">
<img src="docs/screens/dress3.png" width="104" alt="围上红围巾">
<img src="docs/screens/dress5.png" width="104" alt="中秋兔耳">
<img src="docs/screens/small.png" width="104" alt="一起下班">
</p>

以上均为程序在隔离环境中生成的示例图。

| 平台 | 状态 |
| --- | --- |
| Windows x64 桌宠 | 正式版 0.15.1，仅提供安装器，SHA-256 见发布说明 |
| Windows 聊天连接 | 可选试验功能，需自行配置授权。WorkBuddy 尚未接入 |
| macOS | 待开发，[接入清单](macos/README.md) |


## Windows 桌面陪伴与智能体中心

[安装包与卸载说明](windows/installer/README.md) · [分版本功能与实现](docs/PRODUCT.md)

- 右键 → 桌面显示 → 玩偶置顶。默认开启，取消后记住选择。独立于聊天窗置顶与图钉。点击菜单外部或按 Esc 即可收起。
- 右键 → 智能体中心，或点聊天窗的伙伴名称。扣子使用浏览器授权，百炼使用本机保存的专用密钥。添加后点「使用」才切换。每个伙伴独享草稿、最近回复和会话。
- Kimi Code 和 MiniMax M Plan 需对应套餐专用 Key。DeepSeek、豆包模型和百炼模型走独立 API 账单。每条新增连接在首次发送前提示计费方式，可选本机每月发送次数上限。程序不查询余额。
- 设置 → 关于，查看合璧出品标识与实际运行版本。可手动检查 Windows 正式版、访问产品官网或 GitHub。官网和仓库在开放前会提示状态，程序不会自动下载或安装。
- 直接按 Alt + Shift + X 打开或收起输入框。可换组合键或关闭。回复使用独立气泡，支持展开、复制和固定。
- 设置昵称、工作日、午休和晚餐。右键开启今天加班，12/24 小时显示可切换。下班后会睡觉，仍能随时叫醒。
- 喝水、走动、远眺、伸展、放松手腕与下午茶在本机计时，支持完成、延后、跳过和专注。手腕提醒默认关闭，可在「设置 → 提醒」里填间隔分钟数。
- 设置 → 我的，或右键进入[我的节奏](docs/RHYTHM.md)。记录默认关闭，可先试用示例。悬停方格查看该时段的完成情况或累计时长。分享前可预览精简版，手动保存 PNG。
- 鼠标移入时会睁眼，移开后闭眼。右键进入「陪它玩」试试走两步，散步时才伸出小脚。摸摸头、喂饼干和玩球可累积成长点数。元旦、春节、端午、中秋和圣诞自动搭配配饰。可以保持常服，也可开启附近散步。


- 单击玩偶打开聊天，拖动改变位置。图钉可记住固定状态，未固定时失焦收起。× 和 Esc 都保留本次运行的草稿。
- 在设置中调整大小、悬停、置顶、回复弹窗、常驻任务栏和开机启动。后两项默认关闭。支持回车发送、Shift + Enter 换行。
- 连接和重试在聊天窗。断开与忘记授权在设置里，需要再次确认。可选用 Windows 当前用户的 DPAPI 加密保存授权。
- 可以主动查收已绑定私信里的新消息。**Slack 投递成功不保证 Dot 回复。** 已观察到指定成员的新私信能显示在桌面，应用发出的消息仍可能没有回复。跨渠道不保证延续同一条聊天记录。程序不会生成替代回复。

桌面版需 Windows x64 和 .NET Framework 4.8。离线功能无需账号。扣子与百炼可独立使用，配置见[连接指南](docs/PARTNERS.md)。只有原伙伴路线需要自己的 Slack 工作区、应用配置及授权。无需安装 Slack 桌面客户端。先核对 [权限、首次连接与撤销方式](windows/slack-pilot/README.md)。程序只使用指定私信，Slack 授予的用户权限范围更广。不要把配置、私信或令牌贴到 Issue。

从仓库根目录用 Windows PowerShell 构建和测试。测试使用隔离数据与模拟消息。

```powershell
.\windows\slack-pilot\test.ps1 -UI
.\windows\slack-pilot\build.ps1
.\windows\installer\build.ps1 -Test
.\windows\build\slack-pilot\PipiDesk.exe
```

## 验证范围和已知限制

订阅、按量模型、扣子与百炼仅完成模拟收发和本地界面测试，真实授权、计费、回调及会话连续性待实测。Slack 仍需自行配置，昵称手填。自动核对 Dot 名称、真实回复稳定性、首次引导、完整更新流程和新用户实机安装尚待验收。官网可单独演示昵称、节日配饰和作息切换。

[完整方案与验收条件](docs/PRODUCT.md) · [版本和发布流程](docs/RELEASE.md)

## 开发与许可

本项目采用单仓多端结构。当前桌宠程序在 `windows/slack-pilot/`，安装器在 `windows/installer/`。历史链接预览程序 `DotDesk.exe` 只打开用户配置的网址，未随本次正式版分发。[旧入口开发说明](windows/README.md)

源码、文档及项目原创小皮画稿使用 [MIT](LICENSE)。合璧名称与标识的使用范围见[素材声明](NOTICE.md)。[协作规则](AGENTS.md) · [互动网页源码](site/README.md)
