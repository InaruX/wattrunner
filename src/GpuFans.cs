using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Wattrunner
{
    internal sealed class GpuFan { public string Id, Name; public double? Temp, Rpm; public double Pct, Target; public int Min; public bool Manual; }

    internal interface IGpuFans : IDisposable
    {
        List<GpuFan> Read();
        bool Set(string id, int pct);
        /// <summary>Los vuelve a llevar la gráfica.</summary>
        bool Free(string id);
    }

    /// <summary>Los ventiladores de las gráficas NVIDIA, por su propio controlador (NVML), que no deja bajar del mínimo del fabricante.</summary>
    internal sealed class NvidiaFans : IGpuFans
    {
        int told; bool open; double tried = -1e9; static readonly Stopwatch clock = Stopwatch.StartNew(); readonly Dictionary<string, IntPtr> cards = new Dictionary<string, IntPtr>(); readonly Dictionary<string, string> names = new Dictionary<string, string>();

        bool Open()
        {
            if (open) return true; if (clock.Elapsed.TotalSeconds - tried < 60) return false; tried = clock.Elapsed.TotalSeconds;
            try
            {
                if (nvmlInit_v2() != 0) return false; open = true; uint n; if (nvmlDeviceGetCount_v2(out n) != 0) n = 0;
                for (uint i = 0; i < n; i++)
                {
                    IntPtr h; uint fans; var id = new StringBuilder(96); var name = new StringBuilder(96);
                    if (nvmlDeviceGetHandleByIndex_v2(i, out h) != 0 || nvmlDeviceGetUUID(h, id, 96) != 0 || nvmlDeviceGetNumFans(h, out fans) != 0 || fans == 0 || id.Length < 12) continue;
                    string key = "nv-" + id.ToString().Substring(4, 8).ToLowerInvariant(); nvmlDeviceGetName(h, name, 96); cards[key] = h; string s = name.ToString().Replace("NVIDIA ", "").Trim(); names[key] = names.ContainsValue(s) ? s + " (" + (i + 1) + ")" : s;
                }
                return true;
            }
            catch (DllNotFoundException) { tried = 1e12; }      // no hay ninguna NVIDIA
            catch (EntryPointNotFoundException) { tried = 1e12; Dispose(); }      // su controlador es muy antiguo
            return false;
        }

        public List<GpuFan> Read()
        {
            var l = new List<GpuFan>(); if (!Open()) return l;
            try
            {
                foreach (var c in cards)
                {
                    uint t, min, max, n, v; IntPtr h = c.Value; if (nvmlDeviceGetMinMaxFanSpeed(h, out min, out max) != 0 || nvmlDeviceGetNumFans(h, out n) != 0) continue;
                    var g = new GpuFan { Id = c.Key, Name = names[c.Key], Min = (int)Math.Min(100, min), Temp = nvmlDeviceGetTemperature(h, 0, out t) == 0 && t > 0 && t < 127 ? (double?)t : null, Manual = true, Target = -1 };
                    for (uint i = 0; i < n; i++)
                    {
                        if (nvmlDeviceGetFanSpeed_v2(h, i, out v) == 0) g.Pct = Math.Max(g.Pct, v);
                        if (nvmlDeviceGetTargetFanSpeed(h, i, out v) == 0) g.Target = Math.Max(g.Target, v);
                        if (nvmlDeviceGetFanControlPolicy_v2(h, i, out v) == 0 && v == 0) g.Manual = false;
                        var r = new Rpm { Version = 12 | 1 << 24, Fan = i }; if (nvmlDeviceGetFanSpeedRPM(h, ref r) == 0) g.Rpm = Math.Max(g.Rpm ?? 0, r.Speed);
                    }
                    l.Add(g);
                }
                if (l.Count < cards.Count) Dispose();      // el controlador se ha reiniciado: se vuelve a abrir en un minuto
            }
            catch (EntryPointNotFoundException) { l.Clear(); cards.Clear(); }      // sin alguna de estas órdenes no se puede llevar bien
            return l;
        }

        public bool Set(string id, int pct)
        {
            IntPtr h; uint n; if (!Open() || !cards.TryGetValue(id, out h) || nvmlDeviceGetNumFans(h, out n) != 0) return false; int bad = 0;
            for (uint i = 0; i < n; i++) { int r = nvmlDeviceSetFanSpeed_v2(h, i, (uint)Math.Max(0, Math.Min(100, pct))); if (r != 0) bad = r; }
            return Said("Ventiladores de la gráfica", bad);
        }
        public bool Free(string id)
        {
            IntPtr h; uint n; if (!Open()) return false; if (!cards.TryGetValue(id, out h)) return true;      // ya no está puesta en el PC
            if (nvmlDeviceGetNumFans(h, out n) != 0) return false; int bad = 0;
            for (uint i = 0; i < n; i++) { int r = nvmlDeviceSetDefaultFanSpeed_v2(h, i); if (r != 0) bad = r; }
            return Said("Devolver los ventiladores de la gráfica", bad);
        }
        /// <summary>Un fallo repetido se apunta una vez.</summary>
        bool Said(string where, int bad) { if (bad != 0 && bad != told) Log.Write(where, new InvalidOperationException("NVML ha devuelto " + bad)); told = bad; return bad == 0; }
        public void Dispose() { if (open) nvmlShutdown(); open = false; cards.Clear(); names.Clear(); }

        [StructLayout(LayoutKind.Sequential)] struct Rpm { public uint Version, Fan, Speed; }
        const string Dll = "nvml.dll";      // solo la de Windows: el programa va con permisos de administrador
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr h);
        [DllImport(Dll, CharSet = CharSet.Ansi), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUUID(IntPtr h, StringBuilder id, uint n);
        [DllImport(Dll, CharSet = CharSet.Ansi), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetName(IntPtr h, StringBuilder name, uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr h, int sensor, out uint t);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetNumFans(IntPtr h, out uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetMinMaxFanSpeed(IntPtr h, out uint min, out uint max);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr h, uint fan, out uint pct);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTargetFanSpeed(IntPtr h, uint fan, out uint pct);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetFanControlPolicy_v2(IntPtr h, uint fan, out uint policy);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr h, ref Rpm r);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceSetFanSpeed_v2(IntPtr h, uint fan, uint pct);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceSetDefaultFanSpeed_v2(IntPtr h, uint fan);
    }

    internal interface IFanGuard
    {
        /// <summary>"" si vigila; «prepara» mientras arranca; «sinvigia» si no se puede.</summary>
        string Ready();
        void Beat();
        void Rest();
    }

    /// <summary>
    /// Un segundo proceso, muy pequeño, que solo existe mientras Wattrunner mueve los ventiladores de una gráfica. Si Wattrunner se cierra de golpe o se
    /// queda colgado, se los devuelve. Sin esto se quedarían a la última velocidad hasta reiniciar.
    /// </summary>
    internal sealed class FanGuard : IFanGuard
    {
        public const string Arg = "--vigia-ventiladores";
        static string Name(int pid, string what) { return Product.Id + ".Ventiladores." + pid + "." + what; }
        Process child; EventWaitHandle ready, beat, end; DateTime started; int tries;

        public string Ready()
        {
            if (!Program.IsAdmin) return "sinvigia";
            if (child != null && child.HasExited) { child.Dispose(); child = null; }
            if (child == null)
            {
                if (tries >= 3) return "sinvigia"; tries++; started = DateTime.UtcNow; int me = Process.GetCurrentProcess().Id;
                if (ready == null) { bool x; ready = new EventWaitHandle(false, EventResetMode.ManualReset, Name(me, "listo"), out x); beat = new EventWaitHandle(false, EventResetMode.AutoReset, Name(me, "latido"), out x); end = new EventWaitHandle(false, EventResetMode.ManualReset, Name(me, "fin"), out x); }
                ready.Reset(); end.Reset();
                try { child = Process.Start(new ProcessStartInfo(Application.ExecutablePath, Arg + " " + me) { UseShellExecute = false, CreateNoWindow = true }); } catch (System.ComponentModel.Win32Exception ex) { Log.Write("Vigilante de los ventiladores", ex); return "sinvigia"; }
            }
            if (ready.WaitOne(0)) return "";
            if ((DateTime.UtcNow - started).TotalSeconds > 40) { Log.Write("Vigilante de los ventiladores", new TimeoutException("No ha arrancado a tiempo.")); End(); tries = 3; return "sinvigia"; }
            return "prepara";
        }
        public void Beat() { beat.Set(); }
        public void Rest() { tries = 0; if (child != null) End(); }
        void End() { end.Set(); try { if (!child.WaitForExit(2000)) child.Kill(); } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { /* ya había terminado */ } child.Dispose(); child = null; }

        // ---------- El vigilante ----------
        public static int Run(int pid)
        {
            try
            {
                using (var parent = Process.GetProcessById(pid))
                using (var ready = EventWaitHandle.OpenExisting(Name(pid, "listo"))) using (var beat = EventWaitHandle.OpenExisting(Name(pid, "latido"))) using (var end = EventWaitHandle.OpenExisting(Name(pid, "fin")))
                using (var gone = new ManualResetEvent(false) { SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(parent.Handle, false) })
                {
                    ready.Set(); double seen = Awake();
                    while (true)
                    {
                        int w = WaitHandle.WaitAny(new WaitHandle[] { gone, end, beat }, 5000);
                        if (w == 1) return 0; if (w == 0) break; if (w == 2) { seen = Awake(); continue; }
                        if (Awake() - seen > 25) break;      // 25 segundos sin señal y sin contar lo que haya estado suspendido
                    }
                    GiveBack(new NvidiaFans());
                }
                return 0;
            }
            catch (Exception ex) { Log.Write("Vigilante de los ventiladores", ex); return 1; }
        }
        internal static void GiveBack(IGpuFans gpus)
        {
            var b = SafeFile.Read<FanCurves.Book>(FanCurves.FilePath); if (b == null || b.gpus == null || b.gpus.Count == 0) return;
            using (gpus) foreach (string id in b.gpus.ToList()) if (gpus.Free(id)) b.gpus.Remove(id);
            SafeFile.Write(FanCurves.FilePath, b); Log.Write("Vigilante de los ventiladores", new InvalidOperationException("Wattrunner ha dejado de contestar. Los vuelve a llevar la gráfica."));
        }
        [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong t);
        static double Awake() { ulong t; return QueryUnbiasedInterruptTime(out t) ? t / 1e7 : 0; }
    }
}
