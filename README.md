# 文件归拢（FolderPack）

在 Windows 资源管理器中选中文件，通过右键菜单将它们一起移到当前目录下的新文件夹。

## 安装与使用

1. 从 [Releases](../../releases/latest) 下载并运行 **FolderPackSetup.exe**，按提示为当前用户安装。
2. 在资源管理器中选中同一目录下的一个或多个文件。
3. 按 **Shift + F10** 打开右键菜单，选择 **发送到 → 打包到子文件夹**。

工具会创建 **打包文件** 并移动所选文件。同名路径已存在时，会依次使用 **打包文件 (2)**、**打包文件 (3)** 等名称。

在 Windows 设置的 **应用 → 已安装的应用** 中找到 **文件归拢**，即可卸载。

## 快捷键

- 默认使用 **Ctrl + Alt + Shift + F8**。安装后立即生效，登录 Windows 时自动启用。
- 在资源管理器的当前标签页选中文件，按快捷键即可打包。右键菜单也可继续使用。
- 从开始菜单打开 **文件归拢快捷键设置**，可以更换组合、检查冲突或停用快捷键。
- 如果启动时发现已配置的组合被占用，程序会尝试默认组合和备用键 **F9、F10、F11、F7**，并保存第一个可用组合。手动保存遇到冲突时会保留当前快捷键。

检测以 Windows 的全局热键注册结果为准。其他应用内部使用且没有注册为全局热键的组合，Windows 不会报告为冲突。

## 从源码构建

在装有 .NET Framework 4.x 的 64 位 Windows 上，打开 PowerShell 并在仓库目录运行以下命令。

    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:FolderPackSetup.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll /codepage:65001 FolderPack.cs HotkeySession.cs ExplorerSelection.cs

构建完成后，仓库目录会生成 **FolderPackSetup.exe**。
