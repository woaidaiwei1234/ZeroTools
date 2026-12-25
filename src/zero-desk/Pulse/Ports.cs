using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;

namespace Zero
{
    internal sealed class PortRow
    {
        public string Protocol { get; set; }
        public string Address { get; set; }
        public int Port { get; set; }
        public int Pid { get; set; }
        public string ProcessName { get; set; }
        public string Endpoint { get { return Address + ":" + Port; } }
        public string PortText { get { return Port.ToString(); } }
        public string PidText { get { return Pid > 0 ? Pid.ToString() : "—"; } }
        public string Tone { get { return Protocol.StartsWith("TCP", StringComparison.Ordinal) ? "#3F62BB" : "#117762"; } }
    }

    // Native listening port reader via iphlpapi.dll (no netstat child process).
    internal static class Ports
    {
        const int AfInet = 2;
        const int AfInet6 = 23;
        const int TcpTableOwnerPidListener = 3;
        const int UdpTableOwnerPid = 1;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int ipVersion, int tableClass, uint reserved);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int ipVersion, int tableClass, uint reserved);

        [StructLayout(LayoutKind.Sequential)]
        struct Tcp4Row
        {
            public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort, Pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Tcp6Row
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] LocalAddr;
            public uint LocalScopeId, LocalPort;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] RemoteAddr;
            public uint RemoteScopeId, RemotePort, State, Pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Udp4Row
        {
            public uint LocalAddr, LocalPort, Pid;
        }

        internal static int HostPort(uint raw)
        {
            return (int)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));
        }

        static Dictionary<int, string> ProcessNames()
        {
            var map = new Dictionary<int, string>();
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    try { map[p.Id] = p.ProcessName; }
                    catch { }
                }
            }
            return map;
        }

        static string Lookup(Dictionary<int, string> names, int pid)
        {
            string name;
            return names.TryGetValue(pid, out name) ? name : (pid == 4 ? "System" : "PID " + pid);
        }

        public static List<PortRow> Read()
        {
            var names = ProcessNames();
            var list = new List<PortRow>();
            ReadTcp4(names, list);
            ReadTcp6(names, list);
            ReadUdp4(names, list);
            return list.OrderBy(r => r.Port).ThenBy(r => r.Protocol, StringComparer.Ordinal).ThenBy(r => r.Pid).ToList();
        }

        static void ReadTcp4(Dictionary<int, string> names, List<PortRow> list)
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, true, AfInet, TcpTableOwnerPidListener, 0);
            if (size <= 0) return;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buf, ref size, true, AfInet, TcpTableOwnerPidListener, 0) != 0) return;
                int count = Marshal.ReadInt32(buf);
                IntPtr ptr = IntPtr.Add(buf, 4);
                int step = Marshal.SizeOf(typeof(Tcp4Row));
                for (int i = 0; i < count; i++)
                {
                    var row = (Tcp4Row)Marshal.PtrToStructure(ptr, typeof(Tcp4Row));
                    int pid = unchecked((int)row.Pid);
                    list.Add(new PortRow {
                        Protocol = "TCP",
                        Address = new IPAddress(row.LocalAddr).ToString(),
                        Port = HostPort(row.LocalPort),
                        Pid = pid,
                        ProcessName = Lookup(names, pid)
                    });
                    ptr = IntPtr.Add(ptr, step);
                }
            }
            catch { }
            finally { Marshal.FreeHGlobal(buf); }
        }

        static void ReadTcp6(Dictionary<int, string> names, List<PortRow> list)
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, true, AfInet6, TcpTableOwnerPidListener, 0);
            if (size <= 0) return;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buf, ref size, true, AfInet6, TcpTableOwnerPidListener, 0) != 0) return;
                int count = Marshal.ReadInt32(buf);
                IntPtr ptr = IntPtr.Add(buf, 4);
                int step = Marshal.SizeOf(typeof(Tcp6Row));
                for (int i = 0; i < count; i++)
                {
                    var row = (Tcp6Row)Marshal.PtrToStructure(ptr, typeof(Tcp6Row));
                    int pid = unchecked((int)row.Pid);
                    list.Add(new PortRow {
                        Protocol = "TCP6",
                        Address = "[" + new IPAddress(row.LocalAddr).ToString() + "]",
                        Port = HostPort(row.LocalPort),
                        Pid = pid,
                        ProcessName = Lookup(names, pid)
                    });
                    ptr = IntPtr.Add(ptr, step);
                }
            }
            catch { }
            finally { Marshal.FreeHGlobal(buf); }
        }

        static void ReadUdp4(Dictionary<int, string> names, List<PortRow> list)
        {
            int size = 0;
            GetExtendedUdpTable(IntPtr.Zero, ref size, true, AfInet, UdpTableOwnerPid, 0);
            if (size <= 0) return;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedUdpTable(buf, ref size, true, AfInet, UdpTableOwnerPid, 0) != 0) return;
                int count = Marshal.ReadInt32(buf);
                IntPtr ptr = IntPtr.Add(buf, 4);
                int step = Marshal.SizeOf(typeof(Udp4Row));
                for (int i = 0; i < count; i++)
                {
                    var row = (Udp4Row)Marshal.PtrToStructure(ptr, typeof(Udp4Row));
                    int pid = unchecked((int)row.Pid);
                    list.Add(new PortRow {
                        Protocol = "UDP",
                        Address = new IPAddress(row.LocalAddr).ToString(),
                        Port = HostPort(row.LocalPort),
                        Pid = pid,
                        ProcessName = Lookup(names, pid)
                    });
                    ptr = IntPtr.Add(ptr, step);
                }
            }
            catch { }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }
}
