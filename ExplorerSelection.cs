using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class ExplorerSelection
{
    private static readonly Guid TopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");

    internal static string[] Read()
    {
        IntPtr foreground = GetForegroundWindow();
        string[] paths = Read(foreground);
        return GetForegroundWindow() == foreground ? paths : null;
    }

    internal static string[] Read(IntPtr foreground)
    {
        var windowClass = new StringBuilder(32);
        GetClassName(foreground, windowClass, windowClass.Capacity);
        if (windowClass.ToString() != "CabinetWClass" && windowClass.ToString() != "ExploreWClass")
            return null;

        // Explorer keeps hidden tabs in ShellWindows. The active tab is first in the child Z order.
        IntPtr tab = FindWindowEx(foreground, IntPtr.Zero, "ShellTabWindowClass", null);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        dynamic windows = null;
        try
        {
            windows = shell.Windows();
            string[] selection = null;
            for (int index = 0; index < (int)windows.Count; index++)
            {
                dynamic window = windows.Item(index);
                if (window == null)
                    continue;
                try
                {
                    if (new IntPtr((long)window.HWND) != foreground || !IsActiveView((object)window, foreground, tab))
                        continue;

                    // Treat ambiguous views as unavailable to avoid moving files from a different tab.
                    if (selection != null)
                        return null;
                    selection = ReadItems(window);
                }
                finally { Marshal.ReleaseComObject(window); }
            }
            return FindWindowEx(foreground, IntPtr.Zero, "ShellTabWindowClass", null) == tab ? selection : null;
        }
        finally
        {
            if (windows != null)
                Marshal.ReleaseComObject(windows);
            Marshal.ReleaseComObject(shell);
        }
    }

    private static bool IsActiveView(object window, IntPtr foreground, IntPtr tab)
    {
        var provider = window as IServiceProvider;
        if (provider == null)
            return false;

        Guid iid = typeof(IShellBrowser).GUID;
        Guid service = tab == IntPtr.Zero ? TopLevelBrowser : iid;
        IShellBrowser browser;
        if (provider.QueryService(ref service, ref iid, out browser) < 0 || browser == null)
            return false;
        try
        {
            IntPtr view;
            if (browser.GetWindow(out view) < 0 || view == IntPtr.Zero)
                return false;
            if (tab != IntPtr.Zero)
                return view == tab;
            return GetAncestor(view, 2) == foreground && IsWindowVisible(view);
        }
        finally { Marshal.ReleaseComObject(browser); }
    }

    private static string[] ReadItems(dynamic window)
    {
        dynamic document = window.Document;
        dynamic selected = null;
        try
        {
            selected = document.SelectedItems();
            int count = selected.Count;
            var paths = new string[count];
            for (int index = 0; index < count; index++)
            {
                dynamic item = selected.Item(index);
                try
                {
                    if (!(bool)item.IsFileSystem)
                        throw new IOException("请在资源管理器中选中磁盘上的文件。");
                    paths[index] = FolderPack.ExtendedPath((string)item.Path);
                }
                finally { Marshal.ReleaseComObject(item); }
            }
            return paths;
        }
        finally
        {
            if (selected != null)
                Marshal.ReleaseComObject(selected);
            Marshal.ReleaseComObject(document);
        }
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellBrowser browser);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        // GetWindow is the first method inherited from IOleWindow.
        [PreserveSig] int GetWindow(out IntPtr window);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
}
