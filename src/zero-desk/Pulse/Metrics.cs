using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32.SafeHandles;
using System.Linq;
using System.Runtime.InteropServices;

namespace Zero
{
    internal sealed class SampleProcess
    {
        public int Id;
        public string Name;
        public long Started, Ticks, Resident;
    }

    internal sealed class Sample
    {
        public long Idle, Kernel, User, Ram, Available;
        public bool HasClock;
        public int Skipped;
        public readonly List<SampleProcess> Processes = new List<SampleProcess>();
        public readonly List<DriveSpace> Drives = new List<DriveSpace>();
    }

    internal sealed class DriveSpace
    {
        public string Name;
        public long Capacity, Free;
        public double UsedPercent { get { return Capacity > 0 ? 100.0 * (Capacity - Free) / Capacity : 0; } }
    }

    internal sealed class ProcessRow
    {
        public string Name { get; set; }
        public int Count { get; set; }
        public double Cpu { get; set; }
        public long Resident { get; set; }
        public int CpuSamples { get; set; }
        public string Processor { get { return CpuSamples == 0 ? "—" : Ui.Pct(Cpu) + (CpuSamples < Count ? " *" : ""); } }
        public string Ram { get { return Ui.Bytes(Resident); } }
        public long Physical { get; set; }
        public long? Delta { get; set; }
        public string Change { get { return !Delta.HasValue ? "新出现" :
            (Delta>0 ? "+" : Delta<0 ? "−" : "")+Ui.Bytes(Math.Abs(Delta.Value)); } }
        public string ChangeTone { get { return Delta>0 ? "#975416" : Delta<0 ? "#117762" : "#6A718D"; } }
        public double MemoryShare { get { return Physical>0 ? 100.0*Resident/Physical : 0; } }
        public string MemoryInfo { get { return Physical>0 ? "工作集合计相当于物理内存的 "+Ui.Pct(MemoryShare)+"，可能重复计算共享页" : "物理内存总量未知"; } }
    }

    internal sealed class Metrics
    {
        public double Usage = -1, Memory = -1;
        public long Ram, Available;
        public int Skipped, Count;
        public List<DriveSpace> Drives;
        public List<ProcessRow> Rows;

        public static Metrics Compare(Sample baseline, Sample now)
        {
            var result = new Metrics { Ram = now.Ram, Available = now.Available,
                Count = now.Processes.Count, Skipped = now.Skipped, Drives = now.Drives };
            if (now.Ram > 0) result.Memory = (1.0 - (double)now.Available / now.Ram) * 100;
            var prior = new Dictionary<int, SampleProcess>();
            long elapsed = 0;
            if (baseline != null && baseline.HasClock && now.HasClock)
            {
                // Windows already includes idle ticks in kernel time.
                long delta = now.Kernel - baseline.Kernel + now.User - baseline.User;
                long idle = now.Idle - baseline.Idle;
                if (delta > 0 && idle >= 0 && idle <= delta)
                {
                    elapsed = delta;
                    result.Usage = 100.0 * (delta - idle) / delta;
                    foreach (var previous in baseline.Processes) prior[previous.Id] = previous;
                }
            }
            var groups = new Dictionary<string, ProcessRow>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in now.Processes)
            {
                ProcessRow group;
                if (!groups.TryGetValue(item.Name, out group))
                {
                    group = new ProcessRow { Name = item.Name, Physical=now.Ram };
                    groups.Add(item.Name, group);
                }
                group.Count++;
                group.Resident += item.Resident;
                SampleProcess previous;
                if (elapsed <= 0 || item.Ticks < 0 || !prior.TryGetValue(item.Id, out previous) ||
                    previous.Started != item.Started || previous.Ticks < 0 || previous.Ticks > item.Ticks ||
                    !String.Equals(previous.Name, item.Name, StringComparison.OrdinalIgnoreCase)) continue;
                group.Cpu += 100.0 * (item.Ticks - previous.Ticks) / elapsed;
                group.Cpu = Math.Min(100.0, group.Cpu);
                group.CpuSamples++;
            }
            result.Rows = groups.Values.ToList();
            return result;
        }
    }

    internal static class Sensor
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryInfo
        {
            public uint Length, Load;
            public long TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);

        [DllImport("kernel32.dll")]
        static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll")]
        static extern bool GetProcessTimes(SafeProcessHandle process, out long started, out long ended, out long kernel, out long user);

        static bool TryTimes(SampleProcess item)
        {
            // Request only PROCESS_QUERY_LIMITED_INFORMATION. Protected and exited
            // processes are expected and should not throw per-process exceptions.
            using (var handle = OpenProcess(0x1000, false, item.Id))
            {
                long exit, kernel, user;
                if (handle.IsInvalid || !GetProcessTimes(handle, out item.Started, out exit, out kernel, out user)) return false;
                item.Ticks = kernel + user;
                return true;
            }
        }

        public static Sample Read()
        {
            var result = new Sample();
            result.HasClock = GetSystemTimes(out result.Idle, out result.Kernel, out result.User);
            var memory = new MemoryInfo { Length = (uint)Marshal.SizeOf(typeof(MemoryInfo)) };
            if (GlobalMemoryStatusEx(ref memory)) { result.Ram = memory.TotalPhys; result.Available = memory.AvailPhys; }
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (p.Id == 0) continue;
                        var item = new SampleProcess { Id = p.Id, Name = p.ProcessName, Resident = p.WorkingSet64, Ticks = -1 };
                        result.Processes.Add(item);
                        if (!TryTimes(item)) result.Skipped++;
                    }
                    catch (Exception ex)
                    {
                        if (!Ui.FileError(ex) && !(ex is InvalidOperationException)) throw;
                        result.Skipped++;
                    }
                }
            }
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType == DriveType.Fixed && d.IsReady)
                        result.Drives.Add(new DriveSpace { Name = d.Name.Substring(0,2), Capacity = d.TotalSize, Free = d.AvailableFreeSpace });
                }
                catch (Exception ex) { if (!Ui.FileError(ex)) throw; }
            }
            return result;
        }
    }
}
