using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace Wattrunner
{
    /// <summary>Los modos Silencio, Normal y Máximo. Silencio pone un tope al procesador y a la gráfica y baja los Hz; Máximo da prioridad a la potencia. Usa un plan de energía propio y temporal, así que los
    /// del usuario no se tocan. Lo que había se apunta en un archivo: si el PC se apaga de golpe, se recupera al volver a arrancar.</summary>
    internal sealed class EcoMode : IDisposable
    {
        const string Plan = "5a77a440-0000-4000-8000-000000000001", Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        readonly Func<Config> cfg; int hz;      // hz: los que se han puesto, 0 si no se tocan las pantallas. light: con un juego, solo se limita la gráfica. cap: a cuántos vatios
        readonly Monitor monitor; readonly Func<bool> playing, screen; readonly Func<double> idle, load; readonly object gate = new object(); readonly System.Threading.Timer timer; readonly Queue<double> walls = new Queue<double>(), loads = new Queue<double>();
        volatile string mode = "normal"; public string Mode { get { return mode; } } bool on { get { return mode != "normal"; } } bool closed, auto, light; int cap; double was; DateTime since;
        static string StatePath { get { return Path.Combine(Config.DataDir, "ahorro.txt"); } }

        /// <param name="idle">Segundos que lleva el PC sin usarse.</param>
        public EcoMode(Monitor monitor, Func<bool> playing, Func<Config> cfg, Func<double> idle, Func<bool> screen = null, Func<double> load = null)
        {
            this.monitor = monitor; this.playing = playing; this.cfg = cfg; this.idle = idle; this.screen = screen ?? ScreenWanted; this.load = load ?? (() => monitor.LastCpu);
            timer = new System.Threading.Timer(_ => Watch(), null, 0, 1000);
        }

        bool ready;
        void Watch()
        {
            if (!System.Threading.Monitor.TryEnter(gate)) return;
            try
            {
                if (closed) return;
                if (!ready) { ready = true; if (File.Exists(StatePath)) Restore(); Tell(null); }      // se cerró de golpe con el ahorro puesto
                if (mode == "silencio") Game(playing());
                loads.Enqueue(load()); while (loads.Count > 60) loads.Dequeue();
                Alone();
                double w = monitor.LastWall; if (!on && w > 0) { walls.Enqueue(w); while (walls.Count > 30) walls.Dequeue(); }
            }
            catch (Exception ex) { Log.Write("Modo ahorro", ex); }
            finally { System.Threading.Monitor.Exit(gate); }
        }

        /// <summary>En Silencio, al abrir un juego vuelven el procesador y las pantallas y solo queda el tope de la gráfica, si se puede y así está en Ajustes.</summary>
        void Game(bool game)
        {
            if (game == light) return;
            bool stay = !auto && (!game || cfg().quietGame); Restore();
            if (stay) try { Start("silencio", game); } catch (Exception ex) { Log.Write("Modo Silencio", ex); Restore(); }
            Tell(mode == "normal" ? L.T("Silencio quitado al abrir un juego.") : null);
        }

        /// <summary>Se pone solo cuando no hay nadie y se quita al volver. No salta si se está viendo un vídeo o en una llamada, ni con el
        /// procesador trabajando: a un proceso largo que se ha dejado en marcha solo lo haría más lento.</summary>
        void Alone()
        {
            int m = cfg().ecoMin; double away = idle(), busy = loads.Average();
            if (on && auto)
            {
                if (away >= 5 && m > 0 && !(busy > 50 && loads.Count >= 60)) return;
                Restore(); Tell(L.T("Silencio puesto de {0} a {1}, mientras no estabas.", since.ToString("H:mm"), DateTime.Now.ToString("H:mm")));
            }
            else if (!on && DateTime.UtcNow >= again && m > 0 && away >= m * 60 && loads.Count >= 60 && busy < 25 && !playing() && !screen())
            {
                since = DateTime.Now; loads.Clear();
                try { Start("silencio", false); auto = true; Tell(null); } catch (Exception) { again = DateTime.UtcNow.AddMinutes(10); Restore(); throw; }      // que no lo reintente cada segundo
            }
        }
        DateTime again;

        /// <summary>Alguien pide que la pantalla siga encendida: un vídeo a la vista, una llamada…</summary>
        static bool ScreenWanted() { uint s; return CallNtPowerInformation(16, IntPtr.Zero, 0, out s, 4) == 0 && (s & 2) != 0; }

        /// <param name="want">«silencio», «normal» o «maximo».</param>
        public void Set(string want)
        {
            lock (gate)
            {
                auto = false;
                if (want == "1") want = "silencio"; if (want != "silencio" && want != "maximo") want = "normal";
                if (closed || want == mode) { if (!closed) Tell(null); return; }
                try
                {
                    bool game = want == "silencio" && playing(); Restore(); if (want != "normal") Start(want, game);
                    Tell(want != mode ? L.T("Hay un juego abierto y no se puede limitar la gráfica.") : null);
                }
                catch (Exception ex)
                {
                    Log.Write("Modo ahorro", ex);
                    try { Restore(); } catch (Exception again) { Log.Write("Modo ahorro, al deshacer", again); }
                    Tell(L.T("No se ha podido cambiar. Detalles en errores.log."));
                }
            }
        }

        void Start(string kind, bool game)
        {
            string old = Active(); if (old == Plan) Use(Balanced, true);      // quedó puesto sin apuntar: activo no se puede borrar
            if (old == null || old == Plan) old = Balanced;
            var c = cfg(); bool quiet = kind == "silencio"; hz = quiet && !game ? c.ecoHz : 0; var cards = Cards(c, quiet);
            if (game && cards.Count == 0) return;
            var screens = Screen.AllScreens.Select(s => s.DeviceName).ToDictionary(d => d, Hz);
            File.WriteAllLines(StatePath, new[] { old, "hz|" + hz }.Concat(screens.Select(s => s.Key + "|" + s.Value)).Concat(cards.Select(k => "gpu|" + k.Key.Id + "|" + k.Key.Now + "|" + k.Value)).ToArray());
            mode = kind; light = game; was = walls.Count > 0 ? walls.Average() : 0; cap = 0;
            foreach (var k in cards) if (GpuLimit.Write(k.Key.Id, k.Value)) cap = Math.Max(cap, k.Value / 1000);
            if (game) { if (cap == 0) Restore(); return; }
            Drop();      // por si quedó de otra vez
            Run("/duplicatescheme " + old + " " + Plan, true);
            Run("/changename " + Plan + " \"" + Product.Id + " " + kind + "\"", false);
            if (!quiet)
            {
                Value("be337238-0d82-4146-a960-4f3749d470c7", 2, false); Value("0cc5b647-c1df-4637-891a-dec35c318583", 100, false); Value("bc5038f7-23e0-4960-96da-33abaf5935ec", 100, false);      // turbo a fondo y sin núcleos dormidos
                foreach (var n in "345") Value("36687f9e-e3a5-4dbf-b1dc-15eb381c686" + n, 0, false); foreach (var n in "01") Value("75b0ae3f-bce0-45a7-8c89-c9611c25e10" + n, 0, false);
                Use(Plan, true); return;
            }
            if (c.ecoTurbo) Value("be337238-0d82-4146-a960-4f3749d470c7", 0);      // sin turbo
            foreach (var n in "345") Value("36687f9e-e3a5-4dbf-b1dc-15eb381c686" + n, 70, false);      // prefiere gastar menos
            // Windows llama clase 1 a los núcleos rápidos y clase 0 a los eficientes. Si todos son iguales, solo hay clase 0
            bool mixed = Native.Cores().Select(x => x.Value).Distinct().Count() > 1; int slow = mixed ? c.ecoE : c.ecoP;
            if (mixed && c.ecoP > 0) Value("75b0ae3f-bce0-45a7-8c89-c9611c25e101", c.ecoP);
            if (slow > 0) Value("75b0ae3f-bce0-45a7-8c89-c9611c25e100", slow);
            Use(Plan, true);
            if (hz > 0) foreach (var s in screens) if (s.Value > hz) SetHz(s.Key, hz);
        }

        /// <summary>Las gráficas que hay que cambiar y a cuántos milivatios. Un límite que ya hubiera puesto otro programa solo se cambia si va en la misma dirección.</summary>
        static Dictionary<GpuLimit.Card, int> Cards(Config c, bool quiet)
        {
            var r = new Dictionary<GpuLimit.Card, int>(); int pct = quiet ? c.quietGpu : c.maxGpu; if (pct == 100 || !Program.IsAdmin && !Program.Testing) return r;
            foreach (var g in GpuLimit.Read()) { int to = Math.Max(g.Min, Math.Min(g.Max, (int)(g.Default * (long)pct / 100000) * 1000)); if (quiet ? to < g.Now : to > g.Now) r[g] = to; }
            return r;
        }

        /// <summary>Deja todo como estaba. Lo que se haya cambiado a mano mientras tanto se respeta.</summary>
        void Restore()
        {
            if (!File.Exists(StatePath)) { mode = "normal"; light = auto = false; cap = 0; return; }
            var lines = File.ReadAllLines(StatePath); Guid g; string old = lines.Length > 0 && Guid.TryParse(lines[0], out g) ? lines[0] : Balanced;
            if (Active() == Plan && !Use(old, false)) Use(Balanced, true);
            Drop();
            int low = 60, was; foreach (var l in lines) if (l.StartsWith("hz|")) int.TryParse(l.Substring(3), out low);
            if (low > 0) foreach (var l in lines.Skip(1)) { var p = l.Split('|'); if (p.Length == 2 && p[0] != "hz" && int.TryParse(p[1], out was) && was > low && Math.Abs(Hz(p[0]) - low) <= 1) SetHz(p[0], was); }      // al pedir 60, Windows puede contestar 59
            foreach (var l in lines) { var p = l.Split('|'); int before, put; if (p.Length == 4 && p[0] == "gpu" && int.TryParse(p[2], out before) && int.TryParse(p[3], out put) && GpuLimit.Read().Any(x => x.Id == p[1] && x.Now == put)) GpuLimit.Write(p[1], before); }
            File.Delete(StatePath); mode = "normal"; light = auto = false; cap = 0;
        }

        void Tell(string note) { monitor.Keep("eco", new { type = "eco", mode, light, cap, was = Math.Round(was), note }); }

        // Sin powercfg: al apagar el PC, Windows ya no deja abrir programas
        static string Active() { IntPtr p; if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return null; try { return ((Guid)Marshal.PtrToStructure(p, typeof(Guid))).ToString(); } finally { LocalFree(p); } }
        static bool Use(string plan, bool must) { var g = new Guid(plan); uint r = PowerSetActiveScheme(IntPtr.Zero, ref g); if (must && r != 0) throw new InvalidOperationException("El plan de energía " + plan + " no se ha podido activar: " + r); return r == 0; }
        static void Drop() { var g = new Guid(Plan); PowerDeleteScheme(IntPtr.Zero, ref g); }
        /// <summary>Enchufado y con batería: en un portátil son dos valores distintos.</summary>
        static void Value(string id, int v, bool must = true) { foreach (string k in new[] { "ac", "dc" }) Run("/set" + k + "valueindex " + Plan + " SUB_PROCESSOR " + id + " " + v, must && k == "ac"); }
        static bool Run(string args, bool must) { string o; return Run(args, must, out o); }
        static bool Run(string args, bool must, out string output)
        {
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                output = p.StandardOutput.ReadToEnd(); p.WaitForExit();
                if (must && p.ExitCode != 0) throw new InvalidOperationException("powercfg " + args + " ha devuelto " + p.ExitCode);
                return p.ExitCode == 0;
            }
        }

        static int Hz(string d) { var m = new DevMode { size = 220 }; return EnumDisplaySettings(d, -1, ref m) ? m.hz : 0; }
        static void SetHz(string d, int hz)
        {
            var m = new DevMode { size = 220 }; if (!EnumDisplaySettings(d, -1, ref m)) return;
            m.hz = hz; m.fields = 0x400000;      // sin guardarlo en Windows: al reiniciar vuelve solo
            int r = ChangeDisplaySettingsEx(d, ref m, IntPtr.Zero, 2, IntPtr.Zero); if (r == 0) r = ChangeDisplaySettingsEx(d, ref m, IntPtr.Zero, 0, IntPtr.Zero);
            if (r != 0) Log.Write("Modo ahorro", new InvalidOperationException(d + " no admite " + hz + " Hz (" + r + ")"));
        }

        public void Dispose() { timer.Dispose(); lock (gate) { closed = true; try { if (on) Restore(); } catch (Exception ex) { Log.Write("Modo ahorro, al cerrar", ex); } } }

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr plan);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid plan);
        [DllImport("powrprof.dll")] static extern uint PowerDeleteScheme(IntPtr root, ref Guid plan);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        [DllImport("powrprof.dll")] static extern int CallNtPowerInformation(int level, IntPtr i, int n, out uint state, int size);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; public short a, b, size, extra; public int fields, x, y, orientation, fixedOutput; public short c, d, yres, tt, collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form; public short pixels; public int bpp, w, h, flags, hz, i1, i2, i3, i4, i5, i6, i7, i8;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string d, int mode, ref DevMode m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string d, ref DevMode m, IntPtr hwnd, int flags, IntPtr p);
    }
}
