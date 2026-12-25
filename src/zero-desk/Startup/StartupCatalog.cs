using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Zero
{
    internal sealed class StartupEntry
    {
        public string Name { get; set; }
        public string Command { get; set; }
        public string TargetPath { get; set; }
        public string Scope { get; set; }
        public string ApprovedHive { get; set; }
        public string ApprovedSubKey { get; set; }
        public string ApprovedValueName { get; set; }
        public bool Enabled { get; set; }
        public bool IsExample { get; set; }
        public bool MissingTarget { get; set; }

        public string StateText { get { return MissingTarget ? "文件缺失" : Enabled ? "已启用" : "已禁用"; } }
        public string Tone { get { return MissingTarget ? "#AB394E" : Enabled ? "#117762" : "#6A718D"; } }
        public string CommandHint { get { return String.IsNullOrEmpty(Command) ? TargetPath : Command; } }
    }

    // Reads HKCU/HKLM Run keys and Startup folders, and toggles Windows' native
    // StartupApproved binary flags so changes stay in sync with Task Manager.
    internal static class StartupCatalog
    {
        const string RunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedRun = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string ApprovedRun32 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        const string ApprovedFolder = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        public static List<StartupEntry> Examples()
        {
            return new List<StartupEntry> {
                new StartupEntry { Name = "CloudSync Drive", Scope = "当前用户 (Run)", Enabled = true, IsExample = true,
                    Command = "\"C:\\Users\\Demo\\AppData\\Local\\CloudSync\\sync.exe\" --minimized", TargetPath = @"C:\Users\Demo\AppData\Local\CloudSync\sync.exe" },
                new StartupEntry { Name = "Audio Control Panel", Scope = "系统 64 位 (Run)", Enabled = true, IsExample = true,
                    Command = "\"C:\\Program Files\\AudioLab\\panel.exe\" /tray", TargetPath = @"C:\Program Files\AudioLab\panel.exe" },
                new StartupEntry { Name = "Promo Update Helper", Scope = "当前用户 (Run)", Enabled = false, IsExample = true,
                    Command = "\"C:\\Users\\Demo\\AppData\\Local\\Updater\\helper.exe\"", TargetPath = @"C:\Users\Demo\AppData\Local\Updater\helper.exe" },
                new StartupEntry { Name = "QuickNote.lnk", Scope = "用户启动文件夹", Enabled = true, IsExample = true,
                    Command = @"C:\Users\Demo\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\QuickNote.lnk",
                    TargetPath = @"C:\Users\Demo\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\QuickNote.lnk" }
            };
        }

        internal static bool DecodeApproved(byte[] data)
        {
            if (data == null || data.Length == 0) return true;
            // Windows Task Manager convention: odd first byte (e.g. 0x03) = disabled, even (0x02) = enabled.
            return (data[0] & 1) == 0;
        }

        internal static byte[] EncodeApproved(bool enable)
        {
            byte[] buf = new byte[12];
            buf[0] = (byte)(enable ? 2 : 3);
            if (!enable)
            {
                long ft = DateTime.UtcNow.ToFileTimeUtc();
                Buffer.BlockCopy(BitConverter.GetBytes(ft), 0, buf, 4, 8);
            }
            return buf;
        }

        static bool ReadApprovedFlag(RegistryHive hive, RegistryView view, string approvedSubKey, string valueName)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(approvedSubKey))
                {
                    if (key == null) return true;
                    return DecodeApproved(key.GetValue(valueName) as byte[]);
                }
            }
            catch { return true; }
        }

        static string ExtractExecutable(string command)
        {
            if (String.IsNullOrWhiteSpace(command)) return "";
            string trimmed = Environment.ExpandEnvironmentVariables(command.Trim());
            if (trimmed[0] == '"')
            {
                int close = trimmed.IndexOf('"', 1);
                if (close > 1) return trimmed.Substring(1, close - 1).Trim();
            }
            int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                int end = exeIdx + 4;
                if (end == trimmed.Length || Char.IsWhiteSpace(trimmed[end]))
                    return trimmed.Substring(0, end).Trim().Trim('"');
            }
            int space = trimmed.IndexOf(' ');
            return space > 0 ? trimmed.Substring(0, space).Trim() : trimmed;
        }

        static void ReadRunKey(RegistryHive hive, RegistryView view, string hiveLabel, string scopeLabel, string approvedPath, List<StartupEntry> list, CancellationToken token)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var key = root.OpenSubKey(RunPath))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        token.ThrowIfCancellationRequested();
                        if (String.IsNullOrWhiteSpace(name)) continue;
                        string cmd = (key.GetValue(name) as string ?? "").Trim();
                        if (cmd.Length == 0) continue;
                        string target = ExtractExecutable(cmd);
                        bool missing = Path.IsPathRooted(target) && !File.Exists(target);
                        list.Add(new StartupEntry {
                            Name = name,
                            Command = cmd,
                            TargetPath = target,
                            Scope = scopeLabel,
                            ApprovedHive = hiveLabel,
                            ApprovedSubKey = approvedPath,
                            ApprovedValueName = name,
                            Enabled = ReadApprovedFlag(hive, view == RegistryView.Registry32 ? RegistryView.Registry64 : view, approvedPath, name),
                            MissingTarget = missing
                        });
                    }
                }
            }
            catch { }
        }

        static void ReadStartupFolder(string folder, RegistryHive hive, string hiveLabel, string scopeLabel, List<StartupEntry> list, CancellationToken token)
        {
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder))
                {
                    token.ThrowIfCancellationRequested();
                    string name = Path.GetFileName(file);
                    if (String.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new StartupEntry {
                        Name = name,
                        Command = file,
                        TargetPath = file,
                        Scope = scopeLabel,
                        ApprovedHive = hiveLabel,
                        ApprovedSubKey = ApprovedFolder,
                        ApprovedValueName = name,
                        Enabled = ReadApprovedFlag(hive, RegistryView.Registry64, ApprovedFolder, name)
                    });
                }
            }
            catch { }
        }

        public static List<StartupEntry> LoadAll(CancellationToken token)
        {
            var list = new List<StartupEntry>();
            ReadRunKey(RegistryHive.CurrentUser, RegistryView.Default, "HKCU", "当前用户 (Run)", ApprovedRun, list, token);
            ReadRunKey(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM", "系统 64 位 (Run)", ApprovedRun, list, token);
            ReadRunKey(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM", "系统 32 位 (Run)", ApprovedRun32, list, token);
            ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "HKCU", "用户启动文件夹", list, token);
            ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "HKLM", "公共启动文件夹", list, token);
            return list.OrderByDescending(i => i.Enabled).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static void SetEnabled(StartupEntry entry, bool enable)
        {
            if (entry == null || entry.IsExample) throw new InvalidOperationException("当前为示例模式，请先读取本机启动项。");
            RegistryHive hive = entry.ApprovedHive == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = root.CreateSubKey(entry.ApprovedSubKey))
                {
                    if (key == null) throw new UnauthorizedAccessException("无法打开 StartupApproved 注册表键。");
                    key.SetValue(entry.ApprovedValueName, EncodeApproved(enable), RegistryValueKind.Binary);
                }
                entry.Enabled = enable;
            }
            catch (UnauthorizedAccessException)
            {
                throw new UnauthorizedAccessException("系统级启动项需要以管理员身份运行 ZeroTools 后再修改。");
            }
        }
    }
}
