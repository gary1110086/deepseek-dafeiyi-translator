using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DaFeiYi.Platform;

public sealed record SystemIntegrationState(bool AutoStart, bool DesktopShortcut, bool StartMenuShortcut);

public sealed class WindowsIntegration
{
    public const string DefaultRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValueName = "DaFeiYi";
    public const string ShortcutFileName = "大肥译.lnk";

    private readonly string _runKeyPath;
    private readonly string _desktopDir;
    private readonly string _startMenuDir;
    private readonly string _legacyStartupDir;
    private readonly Func<string> _exeResolver;

    public static WindowsIntegration Default { get; } = new();

    public WindowsIntegration(
        string? runKeyPath = null,
        string? desktopDir = null,
        string? startMenuDir = null,
        string? legacyStartupDir = null,
        Func<string>? exeResolver = null)
    {
        _runKeyPath = string.IsNullOrWhiteSpace(runKeyPath) ? DefaultRunKeyPath : runKeyPath;
        _desktopDir = desktopDir ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        _startMenuDir = startMenuDir ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        _legacyStartupDir = legacyStartupDir ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        _exeResolver = exeResolver ?? ResolveCurrentExecutable;
    }

    public string DesktopShortcutPath => Path.Combine(_desktopDir, ShortcutFileName);
    public string StartMenuShortcutPath => Path.Combine(_startMenuDir, ShortcutFileName);
    public string LegacyStartupShortcutPath => Path.Combine(_legacyStartupDir, ShortcutFileName);

    public SystemIntegrationState ReadState() => new(
        IsAutoStartEnabled(),
        File.Exists(DesktopShortcutPath),
        File.Exists(StartMenuShortcutPath));

    public bool IsAutoStartEnabled()
    {
        if (File.Exists(LegacyStartupShortcutPath)) return true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_runKeyPath, false);
            return key?.GetValue(RunValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch { return false; }
    }

    public void SetAutoStart(bool enabled)
    {
        // Clean legacy Startup-folder shortcut to prevent duplicate launches
        TryDeleteFile(LegacyStartupShortcutPath);

        using var key = Registry.CurrentUser.CreateSubKey(_runKeyPath, true)
            ?? throw new InvalidOperationException("无法访问当前用户的开机启动注册表项。");
        if (enabled)
        {
            string exe = _exeResolver();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                throw new FileNotFoundException("未找到主程序可执行文件，无法设置开机启动。", exe);
            key.SetValue(RunValueName, $"\"{exe}\"", RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
    }

    public void SetDesktopShortcut(bool enabled) => SetShortcut(DesktopShortcutPath, enabled);
    public void SetStartMenuShortcut(bool enabled) => SetShortcut(StartMenuShortcutPath, enabled);

    private void SetShortcut(string linkPath, bool enabled)
    {
        if (!enabled)
        {
            TryDeleteFile(linkPath);
            return;
        }

        string exe = _exeResolver();
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            throw new FileNotFoundException("未找到主程序可执行文件，无法创建快捷方式。", exe);

        string? dir = Path.GetDirectoryName(linkPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        CreateWindowsShortcut(linkPath, exe, "大肥译 · 学术精读与双语写作插件");
    }

    private static string ResolveCurrentExecutable()
    {
        string? proc = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(proc) && proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(proc))
            return proc;
        return Path.Combine(AppContext.BaseDirectory, "大肥译.exe");
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }

    public static void CreateWindowsShortcut(string linkPath, string targetExe, string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("系统缺少 WScript.Shell 组件，无法创建快捷方式。");
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)!;
            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [linkPath])!;
            var scType = shortcut.GetType();
            void SetProp(string name, string value) => scType.InvokeMember(name, BindingFlags.SetProperty, null, shortcut, [value]);

            SetProp("TargetPath", targetExe);
            SetProp("WorkingDirectory", Path.GetDirectoryName(targetExe) ?? "");
            SetProp("IconLocation", targetExe + ",0");
            SetProp("Description", description);
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
}
