using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Wattrunner
{
    internal enum Maker { Nvidia, Amd, Intel, Other }

    /// <summary>Lo último que se ha leído de una gráfica. Lo que su controlador no da se queda en null.</summary>
    internal sealed class CardData { public double? Watts, Temp, Hot, Load, MHz, MemUsed, Shared, FanPct; public List<double> Fans = new List<double>(); }

    /// <summary>Una tarjeta gráfica o la integrada del procesador. La memoria va en MB.</summary>
    internal sealed class Card
    {
        public string Name = ""; public Maker Maker; public double MemTotal, SharedTotal; public int Bus = -1; public CardData Now = new CardData();
        internal Func<Card, CardData> Ask;
        internal uint Handle; internal string Luid = "";
        public void Update() { Now = Ask(this); }

        /// <summary>¿Va dentro del procesador? Las de AMD solo se reconocen por el nombre, que no lleva modelo.</summary>
        public bool Integrated
        {
            get
            {
                if (Maker == Maker.Intel) return !Regex.IsMatch(Name, @"Arc(\(TM\)|™)? (Pro )?[AB]\d", RegexOptions.IgnoreCase) && MemTotal < 3000;
                return Maker == Maker.Amd && Regex.IsMatch(Name, @"^(AMD )?(ATI )?Radeon ?(\(TM\)|™)? ?((RX )?Vega ?\d{1,2} |R[2-7] |\d{3}M )?Graphics$", RegexOptions.IgnoreCase);
            }
        }
    }

    /// <summary>
    /// Las gráficas del PC. Cuáles hay, su memoria y su temperatura las sabe Windows, que es lo que enseña el Administrador de tareas. Los vatios y
    /// lo demás se le pide al controlador de cada marca, que ya está instalado: NVML en las NVIDIA y ADL en las AMD. Solo se lee.
    /// </summary>
    internal sealed class Cards : IDisposable
    {
        const string ENGINE = @"\GPU Engine(*)\Utilization Percentage", OWN = @"\GPU Adapter Memory(*)\Dedicated Usage", SHARED = @"\GPU Adapter Memory(*)\Shared Usage";
        public readonly List<Card> All = new List<Card>();
        readonly Dictionary<Card, IntPtr> nvidia = new Dictionary<Card, IntPtr>(); readonly Dictionary<Card, int> amd = new Dictionary<Card, int>();
        IntPtr adl; bool nvml; Pdh pdh; DateTime counted, retried = DateTime.UtcNow; readonly Dictionary<string, double> load = new Dictionary<string, double>(), own = new Dictionary<string, double>(), shared = new Dictionary<string, double>();

        public Cards()
        {
            foreach (var a in Adapters())
            {
                var c = Look(a); if (c == null) { Close(a.Handle); continue; }
                All.Add(c);
            }
            if (All.Any(c => c.Maker == Maker.Nvidia)) OpenNvidia();
            if (All.Any(c => c.Maker == Maker.Amd)) OpenAmd();
        }

        // ---------- Windows ----------
        static List<Adapter> Adapters()
        {
            var l = new List<Adapter>(); var e = new Enum2(); if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return l;
            int size = Marshal.SizeOf(typeof(Adapter)); e.List = Marshal.AllocHGlobal((int)e.Count * size);
            try { if (D3DKMTEnumAdapters2(ref e) == 0) for (int i = 0; i < e.Count; i++) l.Add((Adapter)Marshal.PtrToStructure(e.List + i * size, typeof(Adapter))); }
            finally { Marshal.FreeHGlobal(e.List); }
            return l;
        }
        static void Close(uint handle) { var c = handle; D3DKMTCloseAdapter(ref c); }
        /// <summary>Un dato de Windows sobre una gráfica, o null si no lo da.</summary>
        static byte[] Query(uint handle, int what, int size, int first = 0)
        {
            IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                var r = new byte[size]; BitConverter.GetBytes(first).CopyTo(r, 0); Marshal.Copy(r, 0, b, size);
                var q = new Ask { Handle = handle, What = what, Data = b, Size = size }; if (D3DKMTQueryAdapterInfo(ref q) != 0) return null;
                Marshal.Copy(b, r, 0, size); return r;
            }
            finally { Marshal.FreeHGlobal(b); }
        }
        Card Look(Adapter a)
        {
            var kind = Query(a.Handle, 15, 4); int k = kind == null ? 0 : BitConverter.ToInt32(kind, 0);
            if ((k & 1) == 0 || (k & 4) != 0 || (k & 64) != 0) return null;      // no dibuja, es por programa o es una pantalla virtual
            var names = Query(a.Handle, 8, 260 * 2 * 4); string name = names == null ? "" : Encoding.Unicode.GetString(names, 0, 520); int end = name.IndexOf('\0'); if (end >= 0) name = name.Substring(0, end);
            var ids = Query(a.Handle, 31, 28); int vendor = ids == null ? 0 : BitConverter.ToInt32(ids, 4);
            var mem = Query(a.Handle, 3, 24); var at = Query(a.Handle, 6, 12);
            var c = new Card
            {
                Name = name.Trim(), Handle = a.Handle, Bus = at == null ? -1 : BitConverter.ToInt32(at, 0), Luid = "luid_0x" + a.High.ToString("X8") + "_0x" + a.Low.ToString("X8"), Ask = Read,
                Maker = vendor == 0x10de ? Maker.Nvidia : vendor == 0x1002 || vendor == 0x1022 ? Maker.Amd : vendor == 0x8086 ? Maker.Intel : Maker.Other,
                MemTotal = mem == null ? 0 : BitConverter.ToInt64(mem, 0) / 1048576.0, SharedTotal = mem == null ? 0 : BitConverter.ToInt64(mem, 16) / 1048576.0
            };
            return c.Name == "" || c.Maker == Maker.Other ? null : c;
        }

        CardData Read(Card c)
        {
            var d = new CardData();
            IntPtr dev; int at; bool ok = nvidia.TryGetValue(c, out dev) ? Nvidia(c, dev, d) : amd.TryGetValue(c, out at) && Amd(at, d);
            var p = Query(c.Handle, 62, 64);
            if (p != null)
            {
                double t = BitConverter.ToUInt32(p, 56) / 10.0, rpm = BitConverter.ToUInt32(p, 48);
                if (d.Temp == null && t > 1 && t < 130) d.Temp = t;
                if (d.Fans.Count == 0 && rpm > 0 && rpm < 10000) d.Fans.Add(rpm);
            }
            else if (!ok) Again();
            if (d.MHz == null) { var n = Query(c.Handle, 61, 56); if (n != null) d.MHz = BitConverter.ToInt64(n, 8) / 1e6; }
            if (d.Load == null || d.MemUsed == null)
            {
                Count(); double v;
                if (d.Load == null && load.TryGetValue(c.Luid, out v)) d.Load = Math.Min(100, v);
                if (d.MemUsed == null && own.TryGetValue(c.Luid, out v)) d.MemUsed = v;
                if (shared.TryGetValue(c.Luid, out v)) d.Shared = v;
            }
            return d;
        }
        /// <summary>Al actualizar el controlador, las gráficas cambian de número: se vuelven a buscar, sin insistir.</summary>
        void Again()
        {
            if (Math.Abs((DateTime.UtcNow - retried).TotalSeconds) < 30) return; retried = DateTime.UtcNow;
            foreach (var a in Adapters())
            {
                var n = Look(a); var c = n == null ? null : All.FirstOrDefault(x => x.Bus == n.Bus && x.Name == n.Name);
                if (c == null) { Close(a.Handle); continue; }
                Close(c.Handle); c.Handle = n.Handle; c.Luid = n.Luid;
            }
            CloseMakers(); if (All.Any(c => c.Maker == Maker.Nvidia)) OpenNvidia(); if (All.Any(c => c.Maker == Maker.Amd)) OpenAmd();
        }
        /// <summary>El uso según los contadores de Windows, una vez por pasada aunque haya varias gráficas.</summary>
        void Count()
        {
            if (Math.Abs((DateTime.UtcNow - counted).TotalMilliseconds) < 500) return; counted = DateTime.UtcNow;
            if (pdh == null) pdh = new Pdh(ENGINE, OWN, SHARED);
            pdh.Collect(); load.Clear(); own.Clear(); shared.Clear(); var engines = new Dictionary<string, double>();
            // Cada programa cuenta aparte en cada motor: se suman los programas y vale el motor de 3D más ocupado
            pdh.Each(ENGINE, (i, v) => { int l = i.IndexOf("luid_", StringComparison.Ordinal); if (l < 0 || !i.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase)) return; string k = i.Substring(l); double was; engines.TryGetValue(k, out was); engines[k] = was + v; });
            foreach (var e in engines) { string k = Key(e.Key); double was; load.TryGetValue(k, out was); load[k] = Math.Max(was, e.Value); }
            pdh.Each(OWN, (i, v) => own[Key(i)] = v / 1048576); pdh.Each(SHARED, (i, v) => shared[Key(i)] = v / 1048576);
        }
        static string Key(string instance) { var p = instance.Split('_'); return p.Length > 2 ? "luid_0x" + p[1].Substring(2).ToUpperInvariant() + "_0x" + p[2].Substring(2).ToUpperInvariant() : instance; }

        // ---------- NVIDIA ----------
        void OpenNvidia()
        {
            try
            {
                if (nvmlInit_v2() != 0) return; nvml = true; uint n; if (nvmlDeviceGetCount_v2(out n) != 0) return;
                for (uint i = 0; i < n; i++)
                {
                    IntPtr h; var pci = new byte[68]; if (nvmlDeviceGetHandleByIndex_v2(i, out h) != 0 || nvmlDeviceGetPciInfo_v3(h, pci) != 0) continue;
                    int bus = BitConverter.ToInt32(pci, 20); var c = All.FirstOrDefault(x => x.Maker == Maker.Nvidia && x.Bus == bus && !nvidia.ContainsKey(x)); if (c != null) nvidia[c] = h;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { Log.Write("Controlador de NVIDIA", ex); }
        }
        static bool Nvidia(Card c, IntPtr h, CardData d)
        {
            uint v; Use u; bool ok = false;
            if (nvmlDeviceGetTemperature(h, 0, out v) == 0) { d.Temp = v; ok = true; }
            if (nvmlDeviceGetPowerUsage(h, out v) == 0) d.Watts = v / 1000.0;
            if (nvmlDeviceGetClockInfo(h, 0, out v) == 0) d.MHz = v;
            if (nvmlDeviceGetUtilizationRates(h, out u) == 0) d.Load = u.Gpu;
            var m = new Memory { Version = 40 | 2 << 24 };
            try { if (nvmlDeviceGetMemoryInfo_v2(h, ref m) == 0) { d.MemUsed = m.Used / 1048576.0; c.MemTotal = m.Total / 1048576.0; } } catch (EntryPointNotFoundException) { /* controlador antiguo: lo dice Windows */ }
            if (nvmlDeviceGetNumFans(h, out v) != 0) return ok;
            for (uint i = 0; i < v && i < 8; i++)
            {
                uint pct; if (nvmlDeviceGetFanSpeed_v2(h, i, out pct) == 0) d.FanPct = Math.Max(d.FanPct ?? 0, Math.Min(100, pct));
                var r = new Rpm { Version = 12 | 1 << 24, Fan = i }; try { if (nvmlDeviceGetFanSpeedRPM(h, ref r) == 0) d.Fans.Add(r.Speed); } catch (EntryPointNotFoundException) { /* lo dice Windows */ }
            }
            // Parado también es un dato: sin él la tarjeta parecería no llevar ventilador
            if (d.Fans.Count == 0 && d.FanPct == 0) d.Fans.Add(0);
            return ok;
        }

        // ---------- AMD ----------
        // Los números de cada dato son los de la documentación pública de AMD (ADL)
        const int Edge = 8, FanRpm = 14, FanPct = 15, Activity = 19, Clock = 1, ChipPower = 23, HotSpot = 27, BoardPower = 73, Info = 1572;
        void OpenAmd()
        {
            try
            {
                if (ADL2_Main_Control_Create(alloc, 1, out adl) != 0) { adl = IntPtr.Zero; return; }
                int n; if (ADL2_Adapter_NumberOfAdapters_Get(adl, out n) != 0 || n < 1) return;
                var b = new byte[Info * n]; if (ADL2_Adapter_AdapterInfo_Get(adl, b, b.Length) != 0) return;
                for (int i = 0; i < n; i++)
                {
                    // Cada salida de pantalla cuenta como una: vale la primera de cada tarjeta
                    int bus = BitConverter.ToInt32(b, i * Info + 264), index = BitConverter.ToInt32(b, i * Info + 4); var c = All.FirstOrDefault(x => x.Maker == Maker.Amd && x.Bus == bus && !amd.ContainsKey(x)); if (c != null) amd[c] = index;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { Log.Write("Controlador de AMD", ex); }
        }
        bool Amd(int index, CardData d)
        {
            var b = new byte[4 + 256 * 8];
            try { if (ADL2_New_QueryPMLogData_Get(adl, index, b) == 0) return AmdRead(b, d); } catch (EntryPointNotFoundException) { }
            // Las de antes de 2017 solo dan así los vatios
            int w; try { if (ADL2_Overdrive6_CurrentPower_Get(adl, index, 0, out w) == 0 && w > 0) { d.Watts = w / 256.0; return true; } } catch (EntryPointNotFoundException) { }
            return false;
        }
        internal static bool AmdRead(byte[] b, CardData d)
        {
            Func<int, double?> at = i => BitConverter.ToInt32(b, 4 + i * 8) != 0 ? BitConverter.ToInt32(b, 8 + i * 8) : (double?)null;
            d.Temp = at(Edge); d.Hot = at(HotSpot); d.Load = at(Activity); d.MHz = at(Clock); d.Watts = at(BoardPower) > 0 ? at(BoardPower) : at(ChipPower); d.FanPct = at(FanPct); var rpm = at(FanRpm); if (rpm != null) d.Fans.Add(rpm.Value);
            return d.Temp != null || d.Watts != null;
        }

        void CloseMakers()
        {
            nvidia.Clear(); amd.Clear();
            if (nvml) { nvml = false; nvmlShutdown(); }
            if (adl != IntPtr.Zero) { ADL2_Main_Control_Destroy(adl); adl = IntPtr.Zero; }
        }
        public void Dispose() { CloseMakers(); foreach (var c in All) Close(c.Handle); All.Clear(); if (pdh != null) pdh.Dispose(); }

        [StructLayout(LayoutKind.Sequential)] struct Adapter { public uint Handle, Low; public int High; public uint Sources; public int Precise; }
        [StructLayout(LayoutKind.Sequential)] struct Enum2 { public uint Count; public IntPtr List; }
        [StructLayout(LayoutKind.Sequential)] struct Ask { public uint Handle; public int What; public IntPtr Data; public int Size; }
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref Enum2 e);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Ask q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint handle);

        const string Dll = "nvml.dll", Ati = "atiadlxx.dll";      // solo las de Windows: el programa va con permisos de administrador
        [StructLayout(LayoutKind.Sequential)] struct Use { public uint Gpu, Mem; }
        [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Version; public ulong Total, Reserved, Free, Used; }
        [StructLayout(LayoutKind.Sequential)] struct Rpm { public uint Version, Fan, Speed; }
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlShutdown();
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr h);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPciInfo_v3(IntPtr h, byte[] info);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetPowerUsage(IntPtr h, out uint mw);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr h, int sensor, out uint t);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetClockInfo(IntPtr h, int clock, out uint mhz);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr h, out Use u);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetMemoryInfo_v2(IntPtr h, ref Memory m);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetNumFans(IntPtr h, out uint n);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr h, uint fan, out uint pct);
        [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr h, ref Rpm r);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Alloc(int size); static readonly Alloc alloc = n => Marshal.AllocCoTaskMem(n);
        [DllImport(Ati), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Main_Control_Create(Alloc a, int connected, out IntPtr context);
        [DllImport(Ati), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Main_Control_Destroy(IntPtr context);
        [DllImport(Ati), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int n);
        [DllImport(Ati), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, [In, Out] byte[] info, int size);
        [DllImport(Ati), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapter, [In, Out] byte[] data);
        [DllImport(Ati), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Overdrive6_CurrentPower_Get(IntPtr context, int adapter, int kind, out int power);
    }
}
