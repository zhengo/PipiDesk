# Windows 开发与验收

面向 Windows 10 22H2 / Windows 11 x64，要求 .NET Framework 4.8 或更新的 4.x 运行时。当前仅在 Windows 11 x64 做过本机验证。程序使用 WPF、Windows Forms 通知区域、Win32 与 DPAPI。无需管理员安装、WebView、Node、Python、额外 NuGet 包或现代 .NET SDK。自带的系统字体仅在运行时使用。

## 从仓库根目录构建

在本机 PowerShell 执行以下命令。脚本读取系统 Framework64 编译器，编译图标生成器，再将 SVG、设置界面和图标嵌入 x64 图形程序。请在信任源代码并允许脚本运行的环境执行。

```powershell
.\windows\build.ps1 -Test
.\windows\build\DotDesk.exe
```

省略 `-Test` 只构建程序。默认目录为 `windows/build/`，可使用 `-OutDir` 指定全新目录。打开应用前先核对自己的窗口和配置，实际使用步骤见 [首页](../README.md)。

- `src/Conversation.cs` 校验网址，负责当前用户的加密文件、坐标和系统打开请求。生产调用仅在 `src/Program.cs` 执行，测试从构造器注入观察器，不依赖测试后门、参数或环境变量。
- `src/Pet.cs`、`Desktop.cs` 管理透明窗口、任务栏通知区域、鼠标捕获、工作区和 DPI。位置以物理像素存储。拖动阈值约 5 个设备无关像素，双击去重采用系统间隔。
- `src/Character.cs` 和 `tools/Icon.cs` 只渲染仓库内嵌的原画。修改 SVG 需核对运行窗口、图标与文档图。
- `src/Settings.xaml`、`Settings.cs` 是本地配置界面。已保存链接不回显。任何设置失败都不触发导航。

## 离线验收

`-Test` 会短暂显示测试窗口并在本次构建目录创建一个独立的随机测试子目录。仅向本进程模拟窗口消息，不移动真实鼠标。校验共享向量、控件交互、损坏文件、DPAPI、坐标、拖动、恢复、气泡、浏览器失败和退出。图像为程序自身的控件渲染，不读取桌面。运行时请不要操作临时测试窗。

解压运行包后可在**未配置过 DotDesk 且没有该进程**的 Windows 测试账户下，对解压出的 EXE 做第二层启动检查。构建 `-Test` 会生成探针。将下方示例路径换为解压位置。

```powershell
.\windows\build\Launch.exe .\unpacked\DotDesk.exe
```

探针通过实际 EXE 检查无焦点启动、透明边角、单实例、首次点击、关闭设置、退出和无配置写入。有现成数据时会拒绝运行，保留原文件。登录与会话归属只由用户自行验收。

人工放行前还需在目标系统检查多显示器跨 DPI 拖动、拔插显示器、任务栏位置、托盘菜单和快捷恢复、鼠标捕获丢失、开机无自启、默认浏览器交接和企业安全策略。记录操作系统、运行时版本、架构、签名与未验项。模拟坐标不等于多屏硬件验证。

## 生成本地预览包

```powershell
.\windows\package.ps1
```

在独立的新目录生成 Windows 免安装 ZIP、源码 ZIP 和校验清单。打包器限定文件清单，拒绝覆盖现有输出，默认执行窗口测试。未签名预览仅供本地验收，详见 [发布流程](../docs/RELEASE.md)。
