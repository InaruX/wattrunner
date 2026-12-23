using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Wattrunner
{
    /// <summary>
    /// Batería de los mandos de Xbox. Windows (XInput) solo da cuatro niveles, no un porcentaje.
    /// Se mira cada pocos segundos y se avisa a las pantallas únicamente cuando algo cambia.
    /// </summary>
    internal sealed class PadWatch : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Battery { public byte Type, Level; }
        [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int user, byte device, out Battery b);

        /// <summary>Lee un mando: null si no está; si está, tipo de batería y nivel tal como los da Windows.</summary>
        internal delegate byte[] Reader(int slot);

        /// <summary>
        /// Convierte la lectura en lo que se enseña. Recién encendido, el mando dice «vacía» o «desconocida»
        /// hasta que manda su primer dato: durante ese rato no se da por bueno. Con el adaptador inalámbrico el tipo
        /// es siempre «desconocido» (255) pero el nivel es correcto; ahí un cero solo se cree si antes hubo otro nivel.
        /// </summary>
        internal sealed class Tracker
        {
            const double Settle = 20;
            readonly double[] since = { -1, -1, -1, -1 }; readonly bool[] known = new bool[4];
            public string[] Read(Reader read, double now)
            {
                var r = new string[4];
                for (int i = 0; i < 4; i++)
                {
                    byte[] b = read(i);
                    if (b == null || b[0] == 0) { since[i] = -1; known[i] = false; continue; }      // apagado
                    if (since[i] < 0) since[i] = now;
                    bool fresh = now - since[i] < Settle;
                    if (b[0] == 1) r[i] = "cable";
                    else if (b[1] >= 1 && b[1] <= 3) { known[i] = true; r[i] = b[1].ToString(); }
                    else if (b[1] == 0 && (known[i] || (!fresh && b[0] != 255))) r[i] = "0";
                    else r[i] = fresh ? "espera" : "nada";
                }
                return r;
            }
        }

        readonly Monitor monitor; readonly ManualResetEvent stop = new ManualResetEvent(false);

        public PadWatch(Monitor monitor)
        {
            this.monitor = monitor;
            new Thread(Loop) { IsBackground = true, Name = "Mandos" }.Start();
        }

        static byte[] FromWindows(int slot) { Battery b; return XInputGetBatteryInformation(slot, 0, out b) == 0 ? new[] { b.Type, b.Level } : null; }

        void Loop()
        {
            var t = new Tracker(); var clock = System.Diagnostics.Stopwatch.StartNew(); string last = "";
            try
            {
                do
                {
                    string[] now = t.Read(FromWindows, clock.Elapsed.TotalSeconds); string key = string.Join("|", now);
                    if (key == last || (last == "" && now.All(x => x == null))) continue;
                    last = key;
                    monitor.Keep("pads", new { type = "pads", pads = now.Select((s, i) => new { n = i + 1, s }).Where(x => x.s != null).ToArray() });
                } while (!stop.WaitOne(5000));
            }
            catch (Exception ex) { Log.Write("Batería de los mandos", ex); }      // sin XInput no hay indicador, y lo demás sigue
        }

        public void Dispose() { stop.Set(); }
    }
}
