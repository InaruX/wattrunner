using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Wattrunner
{
    /// <summary>Avisa una vez cuando se bloquea el PC o pasa un rato sin ratón, teclado ni mando. Sirve para tapar los chats.</summary>
    internal sealed class AwayWatch : IDisposable
    {
        readonly Func<int> minutes; readonly Func<double> idle; readonly Action away; readonly Timer timer = new Timer { Interval = 1000 }; bool told; double last;

        /// <summary>Segundos sin ratón, teclado ni mando.</summary>
        public double Seconds { get { return System.Threading.Volatile.Read(ref last); } }

        /// <param name="minutes">Minutos de espera; 0 = solo al bloquear; -1 = nunca.</param>
        public AwayWatch(Func<int> minutes, Action away, Func<double> idle = null)
        {
            this.minutes = minutes; this.away = away; this.idle = idle ?? Idle;
            timer.Tick += (o, e) => Check(); timer.Start(); SystemEvents.SessionSwitch += Switched;
        }

        internal void Check()
        {
            double s = idle(); System.Threading.Volatile.Write(ref last, s);
            int m = minutes(); bool gone = m > 0 && s >= m * 60;
            if (gone && !told) away();
            told = gone;
        }
        internal void Switched(object o, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionLock && minutes() >= 0) away(); }

        // Jugando con mando no se toca el ratón, pero se está delante
        readonly uint[] packets = new uint[4]; int padAt = Environment.TickCount, slow; bool noPad;
        double Idle()
        {
            var i = new LastInput { size = 8 }; if (!GetLastInputInfo(ref i)) return 0;
            int now = Environment.TickCount;
            if (!noPad) try
            {
                slow++;
                for (int n = 0; n < 4; n++) { if (packets[n] == 0 && slow % 5 != 0) continue; Pad p; if (XInputGetState(n, out p) != 0) packets[n] = 0; else if (p.packet != packets[n]) { packets[n] = p.packet; padAt = now; } }
            }
            catch (DllNotFoundException) { noPad = true; }
            return Math.Min(unchecked((uint)(now - (int)i.time)), unchecked((uint)(now - padAt))) / 1000.0;
        }

        public void Dispose() { SystemEvents.SessionSwitch -= Switched; timer.Dispose(); }

        [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint size, time; }
        [StructLayout(LayoutKind.Sequential)] struct Pad { public uint packet; public ushort buttons; public byte left, right; public short lx, ly, rx, ry; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int user, out Pad p);
    }
}
