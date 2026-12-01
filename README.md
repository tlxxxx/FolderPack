# 文件归拢（FolderPack）

在 Windows 资源管理器中选中文件，通过右键菜单将它们一起移到当前目录下的新文件夹。

## 安装与使用

1. 从 [Releases](../../releases/latest) 下载并运行 **FolderPackSetup.exe**，按提示为当前用户安装。
2. 在资源管理器中选中同一目录下的一个或多个文件。
3. 按 **Shift + F10** 打开右键菜单，选择 **发送到 → 打包到子文件夹**。

工具会创建 **打包文件** 并移动所选文件。同名路径已存在时，会依次使用 **打包文件 (2)**、**打包文件 (3)** 等名称。

在 Windows 设置的 **应用 → 已安装的应用** 中找到 **文件归拢**，即可卸载。

## 从源码构建

在装有 .NET Framework 4.x 的 64 位 Windows 上，打开 PowerShell 并在仓库目录运行以下命令。

    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:FolderPackSetup.exe /reference:System.Windows.Forms.dll /reference:Microsoft.CSharp.dll /codepage:65001 FolderPack.cs

构建完成后，仓库目录会生成 **FolderPackSetup.exe**。
