using System;
using System.Threading;

namespace FluxPrototype
{
    /// A few helper threads that build the frame's meshes side by side; Run returns when all jobs are done.
    sealed class Crew : IDisposable
    {
        readonly Thread[] _t; readonly AutoResetEvent[] _go; Action[] _jobs = new Action[0]; int _next = int.MaxValue / 2, _left; volatile bool _quit; string _error;

        public Crew()
        {
            int n = Environment.ProcessorCount >= 6 ? 3 : 0; _t = new Thread[n]; _go = new AutoResetEvent[n];
            for (int i = 0; i < n; i++) { int k = i; _go[i] = new AutoResetEvent(false); _t[i] = new Thread(() => { while (true) { _go[k].WaitOne(); if (_quit) return; Work(); } }) { IsBackground = true, Name = "Flux mesh " + i }; _t[i].Start(); }
        }
        public void Run(Action[] jobs)
        {
            Volatile.Write(ref _jobs, jobs); Volatile.Write(ref _left, jobs.Length); Volatile.Write(ref _next, 0);
            foreach (var g in _go) g.Set();
            Work(); while (Volatile.Read(ref _left) > 0) Thread.SpinWait(40);
            Volatile.Write(ref _next, int.MaxValue / 2);
            if (_error != null) { Plugin.Log.Error("mesh job: " + _error); _error = null; }
        }
        void Work()
        {
            while (true)
            {
                int i = Interlocked.Increment(ref _next) - 1; var j = Volatile.Read(ref _jobs); if (i < 0 || i >= j.Length) return;
                try { j[i](); } catch (Exception e) { _error = e.ToString(); } finally { Interlocked.Decrement(ref _left); }
            }
        }
        public void Dispose() { _quit = true; foreach (var g in _go) g.Set(); foreach (var t in _t) t.Join(200); foreach (var g in _go) g.Dispose(); }
    }
}
