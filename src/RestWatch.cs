using System;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>Le dice al fondo cuándo ponerse en reposo y cuándo volver, según lo que lleve el PC sin usarse.</summary>
    internal sealed class RestWatch : IDisposable
    {
        readonly Func<int> minutes; readonly Func<double> idle; readonly Action<bool> tell; readonly Timer timer = new Timer { Interval = 500 }; bool on;

        public RestWatch(Func<int> minutes, Func<double> idle, Action<bool> tell) { this.minutes = minutes; this.idle = idle; this.tell = tell; timer.Tick += (o, e) => Check(); timer.Start(); }
        internal void Check() { int m = minutes(); bool now = m > 0 && idle() >= m * 60; if (now == on) return; on = now; tell(now); }
        public void Dispose() { timer.Dispose(); }
    }
}
