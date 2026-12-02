using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class HotkeySession : ApplicationContext
{
    internal const string SettingsKey = @"Software\FolderPack";
    private const string InstanceName = @"Local\FolderPack.Hotkeys";
    private const string OpenName = InstanceName + ".Settings";
    private const string StopName = InstanceName + ".Stop";
    private const int PreferredModifiers = 7; // Alt + Ctrl + Shift
    private static readonly Keys[] DefaultKeys = { Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F7 };
    private static readonly Keys[] SupportedKeys = GetSupportedKeys();
    private readonly HotkeyWindow keyboard;
    private readonly System.Windows.Forms.Timer requests;
    private Form settings;
    private string status;

    internal static void Run(bool showSettings)
    {
        using (var open = new EventWaitHandle(false, EventResetMode.AutoReset, OpenName))
        using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopName))
        using (var instance = new Mutex(false, InstanceName))
        {
            if (!Enter(instance, 0))
            {
                if (showSettings)
                    open.Set();
                return;
            }

            try
            {
                using (var session = new HotkeySession(open, stop))
                {
                    if (showSettings || (session.keyboard.Current == 0 && Load() != 0))
                        session.ShowSettings();
                    Application.Run(session);
                }
            }
            finally { instance.ReleaseMutex(); }
        }
    }

    internal static void Stop()
    {
        Mutex instance;
        if (!Mutex.TryOpenExisting(InstanceName, out instance))
            return;
        using (instance)
        {
            if (!Enter(instance, 0))
            {
                using (var stop = EventWaitHandle.OpenExisting(StopName))
                    stop.Set();
                if (!Enter(instance, 5000))
                    throw new InvalidOperationException("快捷键后台程序未能退出，请关闭设置窗口后重试。");
            }
            instance.ReleaseMutex();
        }
    }

    private static bool Enter(Mutex instance, int timeout)
    {
        try { return instance.WaitOne(timeout); }
        catch (AbandonedMutexException) { return true; }
    }

    private HotkeySession(EventWaitHandle open, EventWaitHandle stop)
    {
        keyboard = new HotkeyWindow();
        status = "快捷键已关闭。";
        int preferred = Load();
        if (preferred != 0)
            SelectAvailable(preferred);

        requests = new System.Windows.Forms.Timer { Interval = 200 };
        requests.Tick += (sender, args) =>
        {
            if (stop.WaitOne(0))
                ExitThread();
            else if (open.WaitOne(0))
                ShowSettings();
        };
        requests.Start();
    }

    private static int Load()
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKey))
        {
            int fallback = Encode(PreferredModifiers, DefaultKeys[0]);
            if (key == null)
                return fallback;
            object value = key.GetValue("Hotkey");
            if (!(value is int))
                return fallback;
            int hotkey = (int)value;
            return hotkey == 0 || IsValid(hotkey) ? hotkey : fallback;
        }
    }

    private static int Encode(int modifiers, Keys key) { return (modifiers << 8) | (int)key; }

    private static Keys[] GetSupportedKeys()
    {
        var keys = new List<Keys>();
        foreach (Keys start in new[] { Keys.F1, Keys.A, Keys.D0 })
        {
            Keys end = start == Keys.F1 ? Keys.F11 : start == Keys.A ? Keys.Z : Keys.D9;
            for (Keys key = start; key <= end; key++)
                keys.Add(key);
        }
        return keys.ToArray();
    }

    private static bool IsValid(int hotkey)
    {
        int modifiers = hotkey >> 8;
        return (modifiers == 3 || modifiers == PreferredModifiers)
            && Array.IndexOf(SupportedKeys, (Keys)(hotkey & 255)) >= 0;
    }

    private static string KeyName(Keys key)
    {
        return key >= Keys.D0 && key <= Keys.D9 ? ((int)key - (int)Keys.D0).ToString() : key.ToString();
    }

    private static string Describe(int hotkey)
    {
        if (hotkey == 0)
            return "关闭";
        return (hotkey >> 8 == PreferredModifiers ? "Ctrl + Alt + Shift + " : "Ctrl + Alt + ")
            + KeyName((Keys)(hotkey & 255));
    }

    private void Apply(int hotkey)
    {
        int error = keyboard.Change(hotkey, () => Save(hotkey));
        if (error == 0)
            status = hotkey == 0 ? "快捷键已关闭。" : "已通过 Windows 热键注册并保存。";
        else
            status = Failure(hotkey, error) + "\r\n当前配置已保留。可改选其他组合，或点击「恢复默认」。";
    }

    private void SelectAvailable(int preferred)
    {
        int error = keyboard.Change(preferred, () => Save(preferred));
        if (error == 0)
        {
            status = "已通过 Windows 热键注册并保存。";
            return;
        }

        foreach (Keys key in DefaultKeys)
        {
            int candidate = Encode(PreferredModifiers, key);
            if (candidate == preferred)
                continue;
            if (keyboard.Change(candidate, () => Save(candidate)) == 0)
            {
                status = Failure(preferred, error) + "\r\n已自动改用 " + Describe(candidate) + "。";
                return;
            }
        }
        status = Failure(preferred, error) + "\r\n备用组合均不可用，请选择其他组合。";
    }

    private static string Failure(int hotkey, int error)
    {
        return Describe(hotkey) + (error == 1409
            ? " 已被 Windows 或其他程序占用。"
            : " 无法注册（Windows 错误 " + error + "）。");
    }

    private static void Save(int hotkey)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey))
            key.SetValue("Hotkey", hotkey, RegistryValueKind.DWord);
    }

    private void ShowSettings()
    {
        if (settings != null)
        {
            if (settings.WindowState == FormWindowState.Minimized)
                settings.WindowState = FormWindowState.Normal;
            settings.Activate();
            return;
        }

        var form = new Form
        {
            Text = FolderPack.Title + " · 快捷键设置",
            Font = SystemFonts.MessageBoxFont,
            AutoScaleMode = AutoScaleMode.Font,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen
        };
        settings = form;
        form.FormClosed += (sender, args) => settings = null;
        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(18),
            Dock = DockStyle.Fill,
            ColumnCount = 1
        };
        form.Controls.Add(layout);

        var current = new Label { AutoSize = true, Margin = new Padding(3, 0, 3, 10) };
        layout.Controls.Add(current);
        layout.Controls.Add(new Label
        {
            AutoSize = true, Text = "在资源管理器中选中文件后，按快捷键即可打包到子文件夹。",
            Margin = new Padding(3, 0, 3, 10)
        });
        var enable = new CheckBox { AutoSize = true, Text = "启用快捷键" };
        layout.Controls.Add(enable);

        var selectors = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var modifiers = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, AccessibleName = "修饰键" };
        modifiers.Items.AddRange(new object[] { "Ctrl + Alt", "Ctrl + Alt + Shift" });
        var key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80, AccessibleName = "主键" };
        key.Items.AddRange(Array.ConvertAll(SupportedKeys, KeyName));
        selectors.Controls.AddRange(new Control[] { modifiers, key });
        layout.Controls.Add(selectors);
        enable.CheckedChanged += (sender, args) => selectors.Enabled = enable.Checked;

        var outcome = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(3, 9, 3, 9) };
        layout.Controls.Add(outcome);
        Action refresh = () =>
        {
            current.Text = "当前生效：" + Describe(keyboard.Current);
            outcome.Text = status;
        };
        Action showCurrent = () =>
        {
            int configured = keyboard.Current == 0 ? Load() : keyboard.Current;
            int selection = configured == 0 ? Encode(PreferredModifiers, DefaultKeys[0]) : configured;
            enable.Checked = configured != 0;
            selectors.Enabled = enable.Checked;
            modifiers.SelectedIndex = selection >> 8 == PreferredModifiers ? 1 : 0;
            key.SelectedIndex = Array.IndexOf(SupportedKeys, (Keys)(selection & 255));
            refresh();
        };

        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var save = new Button { Text = "保存并检测", AutoSize = true };
        save.Click += (sender, args) =>
        {
            try
            {
                Keys selected = SupportedKeys[key.SelectedIndex];
                Apply(enable.Checked ? Encode(modifiers.SelectedIndex == 1 ? PreferredModifiers : 3, selected) : 0);
                refresh();
            }
            catch (Exception error) { FolderPack.ShowError(error); }
        };
        var defaults = new Button { Text = "恢复默认", AutoSize = true };
        defaults.Click += (sender, args) =>
        {
            try
            {
                SelectAvailable(Encode(PreferredModifiers, DefaultKeys[0]));
                showCurrent();
            }
            catch (Exception error) { FolderPack.ShowError(error); }
        };
        var close = new Button { Text = "关闭", AutoSize = true, DialogResult = DialogResult.Cancel };
        close.Click += (sender, args) => form.Close();
        buttons.Controls.AddRange(new Control[] { save, defaults, close });
        layout.Controls.Add(buttons);
        form.AcceptButton = save;
        form.CancelButton = close;
        form.Show();
        showCurrent();
        form.Activate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            requests.Dispose();
            if (settings != null)
                settings.Dispose();
            keyboard.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private int id;
    private bool busy;
    internal int Current { get; private set; }

    internal HotkeyWindow()
    {
        CreateHandle(new CreateParams { Caption = "FolderPackHotkeys", Parent = new IntPtr(-3) });
    }

    internal int Change(int hotkey, Action save)
    {
        if (hotkey == Current)
        {
            save();
            return 0;
        }

        int next = id == 1 ? 2 : 1;
        if (hotkey != 0 && !RegisterHotKey(Handle, next, (uint)(hotkey >> 8) | 0x4000u, (uint)(hotkey & 255)))
            return Marshal.GetLastWin32Error();
        try { save(); }
        catch
        {
            if (hotkey != 0)
                UnregisterHotKey(Handle, next);
            throw;
        }

        if (Current != 0)
            UnregisterHotKey(Handle, id);
        id = next;
        Current = hotkey;
        return 0;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg != 0x0312)
        {
            base.WndProc(ref message);
            return;
        }
        int args = message.LParam.ToInt32();
        int fired = ((args & 7) << 8) | ((args >> 16) & 255);
        if (message.WParam.ToInt32() != id || Current == 0 || fired != Current || busy)
            return;

        busy = true;
        try
        {
            string[] paths = ExplorerSelection.Read();
            if (paths != null && paths.Length > 0)
                FolderPack.MoveFiles(paths);
        }
        catch (Exception error) { FolderPack.ShowError(error); }
        finally { busy = false; }
    }

    public void Dispose()
    {
        if (Current != 0)
            UnregisterHotKey(Handle, id);
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
