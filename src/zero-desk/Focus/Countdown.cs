using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Zero
{
    internal enum Phase { Ready, Running, Paused, Finished }
    internal enum Hold { None, Computer, Screen }

    internal sealed class Countdown : IDisposable
    {
        internal const uint Continuous = 0x80000000, StayAwake = 0x1, KeepScreen = 0x2;
        [DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);
        readonly Func<long> milliseconds;
        readonly Func<uint,uint> request;
        long started, remaining;
        public Phase State { get; private set; }
        public long Total { get; private set; }
        public int Completed { get; private set; }
        public long CompletedMinutes { get; private set; }
        public Hold Desired { get; private set; }
        public Hold Applied { get; private set; }
        public bool RequestFailed { get; private set; }
        public bool IsRunning { get { return State == Phase.Running; } }
        public long Left
        {
            get { return IsRunning ? Math.Max(0, remaining - Math.Max(0,milliseconds()-started)) : remaining; }
        }
        public int Seconds { get { return (int)((Left+999)/1000); } }
        public string Display
        {
            get
            {
                int n = Seconds;
                return n >= 3600 ? String.Format("{0}:{1:00}:{2:00}",n/3600,n/60%60,n%60)
                    : String.Format("{0:00}:{1:00}",n/60,n%60);
            }
        }
        public Countdown(Func<long> time, Func<uint,uint> hold)
        {
            milliseconds = time; request = hold;
            Reset(25);
        }
        public static Countdown Live()
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            return new Countdown(() => elapsed.ElapsedMilliseconds,SetThreadExecutionState);
        }

        // All methods stay on the caller's WPF dispatcher thread. The Windows
        // request belongs to that thread; never issue or clear it in a worker.
        void Reconcile()
        {
            Hold want = IsRunning ? Desired : Hold.None;
            if (want == Applied) { RequestFailed=false; return; }
            uint flags = Continuous;
            if (want != Hold.None) flags |= StayAwake;
            if (want == Hold.Screen) flags |= KeepScreen;
            if (request(flags) != 0) { Applied=want; RequestFailed=false; }
            else RequestFailed=true;
        }
        public void Choose(Hold hold)
        {
            Desired = hold;
            Reconcile();
        }
        public void Reset(int minutes)
        {
            if (minutes < 1 || minutes > 720) throw new ArgumentOutOfRangeException("minutes");
            State = Phase.Ready;
            remaining = Total = minutes * 60000L;
            Reconcile();
        }
        public void Start()
        {
            if (IsRunning) return;
            if (State == Phase.Finished) remaining = Total;
            started = milliseconds();
            State = Phase.Running;
            Reconcile();
        }
        public void Pause()
        {
            long rest = Left;
            if (!IsRunning || rest == 0) return;
            remaining = rest;
            State = Phase.Paused;
            Reconcile();
        }
        public bool AddFive()
        {
            if (State == Phase.Finished || Left <= 0 || Total > 715*60000L) return false;
            Total += 300000;
            remaining += 300000;
            return true;
        }
        public bool Tick()
        {
            // Timer callbacks merely refresh the screen, never count elapsed time.
            bool finished = IsRunning && Left <= 0;
            if (finished)
            {
                remaining = 0;
                State = Phase.Finished;
                Completed++;
                CompletedMinutes += Total/60000;
                Reconcile();
            }
            else if (RequestFailed && Applied > (IsRunning ? Desired : Hold.None)) Reconcile();
            return finished;
        }
        public void Dispose()
        {
            if (State == Phase.Running) State = Phase.Paused;
            Desired = Hold.None;
            Reconcile();
        }
    }
}
