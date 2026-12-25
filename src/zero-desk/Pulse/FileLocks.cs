using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Zero
{
    internal sealed class LockHolder
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public string AppTitle { get; set; }
        public string Executable { get; set; }
        public string PidText { get { return Pid.ToString(); } }
        public string PathText { get { return String.IsNullOrEmpty(Executable) ? "权限受限或系统进程" : Executable; } }
    }

    // Native Windows Restart Manager API (rstrtmgr.dll) — same mechanism as PowerToys File Locksmith.
    internal static class FileLocks
    {
        const int ErrorMoreData = 234;
        const int MaxAppName = 255;
        const int MaxSvcName = 63;

        [StructLayout(LayoutKind.Sequential)]
        struct RmUniqueProcess
        {
            public int ProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME StartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RmProcessInfo
        {
            public RmUniqueProcess Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxAppName + 1)] public string AppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxSvcName + 1)] public string ServiceShortName;
            public int AppType;
            public uint AppStatus;
            public uint SessionId;
            [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmStartSession(out uint handle, int flags, string sessionKey);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmRegisterResources(uint handle, uint fileCount, string[] files,
            uint appCount, RmUniqueProcess[] apps, uint serviceCount, string[] services);

        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint handle, out uint needed, ref uint count, [In, Out] RmProcessInfo[] infos, ref uint reasons);

        [DllImport("rstrtmgr.dll")]
        static extern int RmEndSession(uint handle);

        public static List<LockHolder> WhoLocks(string rawPath)
        {
            string full = LocalFiles.LocalPath(rawPath);
            if (!File.Exists(full)) throw new FileNotFoundException("找不到指定文件。", full);

            uint session;
            string key = Guid.NewGuid().ToString("N");
            int rc = RmStartSession(out session, 0, key);
            if (rc != 0) throw new IOException("无法启动 Windows Restart Manager 会话（错误 " + rc + "）。");

            var holders = new List<LockHolder>();
            try
            {
                rc = RmRegisterResources(session, 1, new[] { full }, 0, null, 0, null);
                if (rc != 0) throw new IOException("无法登记文件进行占用查询（错误 " + rc + "）。");

                uint needed = 0, count = 0, reasons = 0;
                rc = RmGetList(session, out needed, ref count, null, ref reasons);
                if (rc == ErrorMoreData && needed > 0)
                {
                    var infos = new RmProcessInfo[needed];
                    count = needed;
                    rc = RmGetList(session, out needed, ref count, infos, ref reasons);
                    if (rc != 0) throw new IOException("读取占用进程列表失败（错误 " + rc + "）。");
                    var seen = new HashSet<int>();
                    for (int i = 0; i < count; i++)
                    {
                        int pid = infos[i].Process.ProcessId;
                        if (!seen.Add(pid)) continue;
                        string procName = infos[i].AppName ?? "";
                        string exePath = "";
                        try
                        {
                            using (var p = Process.GetProcessById(pid))
                            {
                                procName = p.ProcessName;
                                try { exePath = p.MainModule.FileName; } catch { }
                            }
                        }
                        catch { }
                        holders.Add(new LockHolder {
                            Pid = pid,
                            Name = String.IsNullOrEmpty(procName) ? ("PID " + pid) : procName,
                            AppTitle = String.IsNullOrEmpty(infos[i].AppName) ? procName : infos[i].AppName,
                            Executable = exePath
                        });
                    }
                }
                else if (rc != 0)
                {
                    throw new IOException("查询文件占用状态失败（错误 " + rc + "）。");
                }
            }
            finally { RmEndSession(session); }
            return holders;
        }
    }
}
