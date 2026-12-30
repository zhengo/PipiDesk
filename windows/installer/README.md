# Windows 安装与卸载

Windows 10/11 x64，.NET Framework 4.8。本版未签名，Windows 可能提示来源未知。请仅从 [GitHub Releases](https://github.com/zhengo/PipiDesk/releases) 获取程序。请先退出其他版本，核对 SHA-256，运行 `PipiDesk-0.15.1-windows-x64-setup.exe`，确认后安装并启动。使用当前用户权限，程序位于 `%LOCALAPPDATA%\Programs\PipiDesk\0.15.1`，在开始菜单搜索 PipiDesk。程序目录随附 MIT 许可文件 `LICENSE.txt`。默认不开机启动。沿用同一用户此前的设置与授权，使用前请核对。

- 右键玩偶进入「设置」。常规页可以改昵称、快捷键、发送方式和显示大小。作息页编辑工作日和时间，右键指定「今天加班」。提醒页填 0 可关闭单项间隔，下午茶留空可关闭。陪伴页设置装扮或散步。「我的」页可选开启[工作节奏记录](../../docs/RHYTHM.md)，默认关闭。
- 右键进入[智能体中心](../../docs/PARTNERS.md)，可添加订阅、扣子、阿里百炼或按量模型。核对费用后再发送。移除本机连接后，需在对应平台撤销授权或密钥。
- [Slack 联调](../slack-pilot/README.md)需单独配置。无需安装 Slack 客户端。投递和对方回复是独立事件。Slack 试验功能只在手动发信或查收后限时检查回复。
- 退出小皮，再运行同一安装包，选「否」并确认卸载。只移除与内嵌版本匹配的程序和对应快捷方式。保留用户数据。要清除授权请先从设置断开，完整撤权请到 Slack 管理应用。退出所有版本后可自行移除 `%LOCALAPPDATA%\DotDeskSlack` 中的本地数据。回退请退出当前版本，重新运行保留的旧版并检查自启指向。
- 仓库根运行 `.\windows\installer\build.ps1 -Test`，输出到 `windows/build/installer`。安装器内嵌同版免安装程序。测试在临时目录验证安装、重装、卸载、启动快捷方式处理及同名文件保护。实机升级、干净账户和实际授权仍需单独验收。
