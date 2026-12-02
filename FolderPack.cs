using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("文件归拢")]
[assembly: AssemblyProduct("文件归拢")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

internal static class FolderPack
{
    internal const string Title = "文件归拢";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FolderPack";
    private static readonly string InstallDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FolderPack");
    private static readonly string ShortcutPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "打包到子文件夹.lnk");
    private static readonly string SettingsShortcut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "文件归拢快捷键设置.lnk");
    private static readonly string StartupShortcut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "文件归拢.lnk");
    private static readonly string InstalledExe = Path.Combine(InstallDirectory, "FolderPack.exe");

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool quiet = args.Length > 0 && args[0] == "--install";
        try
        {
            if (args.Length > 0 && args[0] == "--pack")
            {
                var paths = new string[args.Length - 1];
                for (int index = 0; index < paths.Length; index++)
                    paths[index] = ExtendedPath(args[index + 1]);
                MoveFiles(paths);
            }
            else if (args.Length == 1 && args[0] == "--uninstall")
            {
                Uninstall();
            }
            else if (args.Length == 1 && (args[0] == "--hotkeys" || args[0] == "--settings"))
            {
                HotkeySession.Run(args[0] == "--settings");
            }
            else if (quiet || MessageBox.Show(
                "为当前用户安装「打包到子文件夹」右键命令和快捷键？",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
            {
                Install(quiet);
            }

            return 0;
        }
        catch (Exception error)
        {
            if (quiet)
                Console.Error.WriteLine(error);
            else
                ShowError(error);
            return 1;
        }
    }

    private static void Install(bool quiet)
    {
        HotkeySession.Stop();
        Directory.CreateDirectory(InstallDirectory);
        string source = Application.ExecutablePath;
        if (!string.Equals(source, InstalledExe, StringComparison.OrdinalIgnoreCase))
        {
            string staged = Path.Combine(InstallDirectory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(source, staged);
                ReplaceInstalledFile(staged);
            }
            finally { File.Delete(staged); }
        }

        using (RegistryKey uninstall = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            uninstall.SetValue("DisplayName", Title);
            uninstall.SetValue("DisplayVersion", "1.1.0");
            uninstall.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
            uninstall.SetValue("NoModify", 1);
            uninstall.SetValue("NoRepair", 1);
        }

        CreateShortcut(ShortcutPath, "--pack", "将所选文件移入当前目录下的新文件夹");
        CreateShortcut(SettingsShortcut, "--settings", "设置文件归拢的全局快捷键");
        CreateShortcut(StartupShortcut, "--hotkeys", "在登录时启用文件归拢快捷键");
        Process.Start(new ProcessStartInfo(InstalledExe, quiet ? "--hotkeys" : "--settings")
        {
            WorkingDirectory = InstallDirectory,
            UseShellExecute = false,
            CreateNoWindow = quiet
        });
    }

    private static void ReplaceInstalledFile(string staged)
    {
        // The previous listener releases its registration just before its process exits.
        for (int attempt = 0; ; attempt++)
        {
            if (Native.MoveFileEx(staged, InstalledExe, 1))
                return;
            int error = Marshal.GetLastWin32Error();
            if (attempt == 20 || (error != 5 && error != 32))
                throw FileError(InstalledExe, error);
            Thread.Sleep(100);
        }
    }

    private static void CreateShortcut(string path, string arguments, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            try
            {
                shortcut.TargetPath = InstalledExe;
                shortcut.Arguments = arguments;
                shortcut.WorkingDirectory = InstallDirectory;
                shortcut.IconLocation = Path.Combine(Environment.SystemDirectory, "shell32.dll") + ",3";
                shortcut.Description = description;
                shortcut.Save();
            }
            finally { Marshal.ReleaseComObject(shortcut); }
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    private static void Uninstall()
    {
        HotkeySession.Stop();
        File.Delete(ShortcutPath);
        File.Delete(SettingsShortcut);
        File.Delete(StartupShortcut);
        Registry.CurrentUser.DeleteSubKeyTree(HotkeySession.SettingsKey, false);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        if (!Directory.Exists(InstallDirectory))
            return;

        if (!string.Equals(Application.ExecutablePath, InstalledExe, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(InstalledExe);
            Directory.Delete(InstallDirectory);
            return;
        }

        // The uninstaller must exit before Windows can delete its executable.
        string script = Path.Combine(InstallDirectory, "Cleanup.cmd");
        File.WriteAllLines(script, new[]
        {
            "@echo off",
            "setlocal",
            "for /l %%I in (1,1,8) do (",
            "  del /q FolderPack.exe 2>nul",
            "  if not exist FolderPack.exe goto done",
            @"  %SystemRoot%\System32\ping.exe 127.0.0.1 -n 2 >nul",
            ")",
            ":done",
            "del /q \"%~f0\" & cd /d .. & rd \"%~dp0\""
        });
        Process.Start(new ProcessStartInfo
        {
            FileName = script,
            WorkingDirectory = InstallDirectory,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }

    internal static void MoveFiles(string[] paths)
    {
        if (paths.Length == 0)
            throw new IOException("请先选中要打包的文件。");

        string parent = ParentOf(paths[0]);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new List<string>();
        foreach (string path in paths)
        {
            if (!string.Equals(ParentOf(path), parent, StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选中同一文件夹里的文件。");
            uint attributes = Native.GetFileAttributes(path);
            if (attributes == uint.MaxValue)
                throw FileError(path, Marshal.GetLastWin32Error());
            if ((attributes & 16) != 0)
                throw new IOException("选择中包含文件夹。请选择要打包的文件。");
            if (!names.Add(NameOf(path)))
                throw new IOException("所选文件含有重复的文件名。");
            sources.Add(path);
        }

        string destination;
        for (int number = 1; ; number++)
        {
            string name = number == 1 ? "打包文件" : "打包文件 (" + number + ")";
            destination = parent + "\\" + name;
            if (Native.CreateDirectory(destination, IntPtr.Zero))
                break;
            int code = Marshal.GetLastWin32Error();
            if (code != 183 && code != 80)
                throw FileError(destination, code);
        }

        int moved = 0;
        try
        {
            foreach (string source in sources)
            {
                Move(source, destination + "\\" + NameOf(source));
                moved++;
            }
        }
        catch (Exception error)
        {
            var remaining = new List<string>();
            for (int index = moved - 1; index >= 0; index--)
            {
                string source = sources[index];
                string name = NameOf(source);
                if (!Native.MoveFileEx(destination + "\\" + name, source, 0))
                    remaining.Add(name);
            }

            if (remaining.Count > 0)
                throw new IOException(error.Message + "\r\n\r\n以下文件仍在 " + DisplayPath(destination)
                    + "\r\n" + string.Join("\r\n", remaining.ToArray()), error);
            Native.RemoveDirectory(destination);
            throw new IOException(error.Message + "\r\n已移回先前移动的文件。", error);
        }
    }

    private static string ParentOf(string path)
    {
        int separator = path.LastIndexOf('\\');
        if (separator < 4 || separator == path.Length - 1)
            throw new IOException("所选项目没有可用的文件路径。");
        return path.Substring(0, separator);
    }

    private static string NameOf(string path)
    {
        return path.Substring(path.LastIndexOf('\\') + 1);
    }

    private static void Move(string source, string destination)
    {
        if (!Native.MoveFileEx(source, destination, 0))
            throw FileError(source, Marshal.GetLastWin32Error());
    }

    private static IOException FileError(string path, int code)
    {
        return new IOException(DisplayPath(path) + "\r\n" + new Win32Exception(code).Message);
    }

    private static string DisplayPath(string path)
    {
        return path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path.Substring(8)
            : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path.Substring(4) : path;
    }

    internal static string ExtendedPath(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path;
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
            return @"\\?\UNC\" + path.Substring(2);
        return @"\\?\" + path;
    }

    internal static void ShowError(Exception error)
    {
        MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}

internal static class Native
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool CreateDirectory(string path, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool RemoveDirectory(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint GetFileAttributes(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool MoveFileEx(string source, string destination, uint flags);
}
