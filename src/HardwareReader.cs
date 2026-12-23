using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Wattrunner
{
    internal sealed class FanReading { public string Id, Name; public double Rpm; public double? Pct; public bool Pump, Gpu; public string Hub, From, Program, Old, Raw, Ctl; }
    internal sealed class GpuReading { public string Id, Name; public double? Watts, Temp, Hot, Load, MHz, MemUsed, MemTotal, Rpm; public bool Integrated; }
    internal sealed class TempReading { public string Id, Name, Hub, Program, Kind; public double Value; public bool Liquid; }
    internal sealed class PsuReading { public string Name, Tier; public double? Watts, Temp, Rpm, In, Eff; public int Max; }
    internal sealed class DiskReading { public string Letters, Model; public int Index; public double Read, Write, Busy; public double? Temp; public double UsedGB, TotalGB; }

    /// <summary>Todo lo que se lee del hardware en una pasada.</summary>
    internal sealed class HardwareState
    {
        public double CpuLoad, BusyTicks, CapacityTicks;
        public double[] Threads = new double[0];
        public double? CpuWatts, CpuTemp, CpuMHz, CpuMHzE;
        public double? BoardTemp;
        /// <summary>Las gráficas que se enseñan, con la principal delante.</summary>
        public List<GpuReading> Gpus = new List<GpuReading>();
        public GpuReading Gpu { get { return Gpus.Count > 0 ? Gpus[0] : None; } }
        static readonly GpuReading None = new GpuReading();
        /// <summary>Lo que gastan todas. La que va dentro del procesador ya está contada en él.</summary>
        public double? GpuWatts { get { return Gpus.Where(g => !g.Integrated || CpuWatts == null).Select(g => g.Watts).Aggregate((double?)null, (a, w) => w.HasValue ? (a ?? 0) + w : a); } }
        public List<Hubs.Status> Hubs = new List<Hubs.Status>();
        public double RamUsedGB, RamTotalGB, NetDown, NetUp;
        public List<FanReading> Fans = new List<FanReading>();
        public List<DiskReading> Disks = new List<DiskReading>();
        /// <summary>El líquido de la refrigeración y las sondas que haya puesto cada uno.</summary>
        public List<TempReading> Probes = new List<TempReading>();
        /// <summary>Una por módulo de memoria, si lleva sensor.</summary>
        public List<TempReading> RamTemps = new List<TempReading>();
        public int RamModules;
        /// <summary>De qué programa sale, si no se lee directamente, y lo que él sepa de los módulos.</summary>
        public string RamFrom, RamTimings, RamVolts; public double? RamWatts;
        public List<Programs.Status> Programs = new List<Programs.Status>();
        public List<PsuReading> Psus = new List<PsuReading>();
        /// <summary>Solo en un portátil.</summary>
        public BatteryReading Battery;
    }

    internal sealed class HardwareReader : IDisposable
    {
        const string RAPL = @"\Energy Meter(*)\Power";
        const string PERF = @"\Processor Information(*)\% Processor Performance";
        const string FREQ = @"\Processor Information(*)\Processor Frequency";
        const string DREAD = @"\PhysicalDisk(*)\Disk Read Bytes/sec";
        const string DWRITE = @"\PhysicalDisk(*)\Disk Write Bytes/sec";
        const string DIDLE = @"\PhysicalDisk(*)\% Idle Time";

        readonly Pdh pdh = new Pdh(RAPL, PERF, FREQ, DREAD, DWRITE, DIDLE);
        readonly Cards cards = new Cards();
        readonly Dictionary<int, string> models = new Dictionary<int, string>();
        long[] lastIdle = new long[0], lastTotal = new long[0];
        DateTime lastStorage = DateTime.MinValue, lastNics = DateTime.MinValue;
        NetworkInterface[] nics = new NetworkInterface[0];
        readonly Dictionary<string, long[]> netLast = new Dictionary<string, long[]>();

        public string CpuName = "CPU", BoardName = "", RamText = "", RamParts = "";
        public int RamSticks = 2, BaseMHz = 3500;
        public double MonitorsWatts;
        public List<string> Monitors = new List<string>();
        /// <summary>Un elemento por núcleo: índices de sus hilos y si es de alto rendimiento.</summary>
        public List<object> CoreMap = new List<object>();
        readonly HashSet<int> slow = new HashSet<int>();

        /// <summary>Para las pruebas: gráficas que no están en este PC.</summary>
        internal static Func<List<Card>, List<Card>> Swap = null;
        readonly List<Card> gpus;

        public HardwareReader()
        {
            CpuName = Wattrunner.Names.Cpu(); BoardName = Wattrunner.Names.Board();
            gpus = cards.All.ToList(); if (Swap != null) gpus = Swap(gpus);
            Identify();
            BuildCoreMap();
        }

        /// <summary>El nombre de cada una. Dos iguales se numeran, para poder distinguirlas.</summary>
        static string NameIn(List<Card> all, Card h) { int n = all.Where(x => x.Name == h.Name).ToList().IndexOf(h); return n > 0 ? h.Name + " #" + (n + 1) : h.Name; }
        public List<string> Gpus { get { return gpus.Select(h => NameIn(gpus, h)).ToList(); } }

        /// <summary>Las que se enseñan, con la principal delante: la elegida en Ajustes o, si no, la que parece más potente (antes las tarjetas
        /// que las integradas; NVIDIA, AMD e Intel por ese orden, y entre dos de la misma marca la de más memoria). La integrada solo sale por su
        /// cuenta si tiene una pantalla conectada, como en los portátiles: en un PC de mesa con tarjeta suele estar sin usar.</summary>
        internal static List<Card> Pick(List<Card> all, Config cfg, Func<string, bool> screen)
        {
            var main = all.FirstOrDefault(h => NameIn(all, h) == cfg.gpu) ?? all.OrderBy(h => h.Integrated ? 1 : 0).ThenBy(h => (int)h.Maker)
                .ThenByDescending(h => h.MemTotal).FirstOrDefault();
            return all.Where(h => h == main || cfg.gpuShow == "todas" || cfg.gpuShow == "auto" && (!h.Integrated || screen(h.Name))).OrderBy(h => h == main ? 0 : 1).ToList();
        }
        List<Card> Shown(Config cfg)
        {
            if (gpus.Count > 1 && Math.Abs((DateTime.UtcNow - screensAt).TotalSeconds) > 20) { screens = Native.CardsWithScreen(); screensAt = DateTime.UtcNow; }
            return Pick(gpus, cfg, n => screens.Contains(n.Trim()));
        }
        HashSet<string> screens = new HashSet<string>(); DateTime screensAt = DateTime.MinValue;
        public string GpuName(Config cfg) { return string.Join(" + ", Shown(cfg).Select(h => NameIn(gpus, h))); }

        static IEnumerable<ManagementObject> Wmi(string scope, string query)
        {
            using (var s = new ManagementObjectSearcher(scope, query))
                foreach (ManagementObject o in s.Get()) yield return o;
        }

        void Identify()
        {
            try
            {
                var parts = new List<string>(); double gb = 0; int n = 0, mhz = 0, type = 0;
                foreach (var m in Wmi(@"root\cimv2", "SELECT Capacity,ConfiguredClockSpeed,SMBIOSMemoryType,PartNumber FROM Win32_PhysicalMemory"))
                {
                    string part = (m["PartNumber"] as string ?? "").Trim(); if (part.Length > 2) parts.Add(part);
                    n++; gb += Convert.ToDouble(m["Capacity"]) / 1073741824.0;
                    mhz = Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0); type = Convert.ToInt32(m["SMBIOSMemoryType"] ?? 0);
                }
                if (n > 0) RamSticks = n; RamParts = string.Join(", ", parts.Distinct());
                // Hay PC que no dicen nada de sus módulos: entonces, la memoria que ve Windows, y sin velocidad
                if (gb < 0.5) foreach (var c in Wmi(@"root\cimv2", "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem")) gb = Math.Ceiling(Convert.ToDouble(c["TotalPhysicalMemory"] ?? 0) / 1073741824.0);
                RamText = gb < 0.5 ? "" : string.Format("{0:0} GB {1}", gb, type == 34 ? "DDR5" : type == 26 ? "DDR4" : "RAM") + (mhz > 0 ? "-" + mhz : "");
                foreach (var c in Wmi(@"root\cimv2", "SELECT MaxClockSpeed FROM Win32_Processor")) BaseMHz = Convert.ToInt32(c["MaxClockSpeed"]);
            }
            catch (Exception ex) { Log.Write("WMI: memoria y CPU", ex); }
            try
            {
                foreach (var m in Wmi(@"root\wmi", "SELECT UserFriendlyName FROM WmiMonitorID"))
                {
                    var raw = m["UserFriendlyName"] as ushort[];
                    string name = raw == null ? "Monitor" : new string(raw.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                    Monitors.Add(name);
                    MonitorsWatts += 28;      // lo normal en uno de 24 a 27 pulgadas; el valor real se pone en Ajustes
                }
            }
            catch (Exception ex) { Log.Write("WMI: monitores", ex); }
        }

        void BuildCoreMap()
        {
            var cores = Native.Cores();
            int best = cores.Count == 0 ? 0 : cores.Max(c => c.Value);
            foreach (var c in cores)
            {
                var idx = new List<int>();
                for (int i = 0; i < 64; i++) if ((c.Key >> i & 1) != 0) idx.Add(i);
                CoreMap.Add(new { t = idx, p = c.Value == best }); if (c.Value != best) slow.UnionWith(idx);
            }
        }

        static double? Pos(double? v) { return v.HasValue && v.Value > 0 ? v : null; }

        public HardwareState Read(double seconds, Config cfg)
        {
            var st = new HardwareState();
            ReadCpuLoad(st);
            ReadCounters(st);
            ReadMemory(st);
            ReadNetwork(st, seconds);

            bool storage = (DateTime.UtcNow - lastStorage).TotalSeconds > 10;
            if (storage) lastStorage = DateTime.UtcNow;
            // Cambia despacio y preguntar a un disco le cuesta: cada 10 segundos
            if (storage) { heat.Clear(); foreach (var d in st.Disks) try { heat[d.Index] = DiskTemp(d.Index); } catch (Exception ex) { Log.Write("Temperatura de un disco", ex); } }
            foreach (var d in st.Disks) { double? t; if (heat.TryGetValue(d.Index, out t)) d.Temp = t; }
            if (BatteryWatch.Laptop) try { st.Battery = battery.Read(BatteryWatch.Cells()); } catch (Exception ex) { Log.Write("Batería", ex); }
            foreach (var h in Shown(cfg)) try { h.Update(); ReadGpu(h, st, cfg); } catch (Exception ex) { Log.Write("Lectura de " + h.Name, ex); }      // la que no se mira no se lee
            return st;
        }
        readonly BatteryWatch battery = new BatteryWatch(); readonly Dictionary<int, double?> heat = new Dictionary<int, double?>();
        internal static Func<int, double?> DiskTemp = Drives.Temp;

        void ReadGpu(Card h, HardwareState st, Config cfg)
        {
            string id = st.Gpus.Count == 0 ? "gpu" : "gpu" + (st.Gpus.Count + 1); var d = h.Now;
            var g = new GpuReading { Id = id, Name = NameIn(gpus, h), Integrated = h.Integrated, Watts = Pos(d.Watts), Temp = Pos(d.Temp), Hot = Pos(d.Hot), Load = d.Load, MHz = Pos(d.MHz), MemUsed = d.MemUsed, MemTotal = Pos(h.MemTotal) };
            // La integrada usa la memoria del PC
            if (g.Integrated && d.Shared != null) { g.MemUsed = d.Shared; g.MemTotal = Pos(h.SharedTotal); }
            st.Gpus.Add(g);
            // Los ventiladores de la tarjeta van casi a la par: una sola fila, con el más rápido.
            if (d.Fans.Count == 0 || g.Integrated) return;
            g.Rpm = d.Fans.Max();
            st.Fans.Add(new FanReading { Id = id, Gpu = true, Rpm = g.Rpm.Value, Name = NameOf(cfg, id, L.T("Gráfica")), Pct = d.FanPct });
        }

        static string NameOf(Config cfg, string id, string fallback)
        {
            string n; return cfg.fanNames.TryGetValue(id, out n) ? n : fallback;
        }

        void ReadCpuLoad(HardwareState st)
        {
            int n = Environment.ProcessorCount, needed;
            IntPtr buf = Marshal.AllocHGlobal(48 * n);
            try
            {
                if (Native.NtQuerySystemInformation(8, buf, 48 * n, out needed) != 0) return;
                if (lastIdle.Length != n) { lastIdle = new long[n]; lastTotal = new long[n]; }
                st.Threads = new double[n];
                double idleSum = 0, totalSum = 0;
                for (int i = 0; i < n; i++)
                {
                    long idle = Marshal.ReadInt64(buf, i * 48);
                    long total = Marshal.ReadInt64(buf, i * 48 + 8) + Marshal.ReadInt64(buf, i * 48 + 16);
                    double di = idle - lastIdle[i], dt = total - lastTotal[i];
                    lastIdle[i] = idle; lastTotal[i] = total;
                    st.Threads[i] = dt > 0 ? Math.Max(0, Math.Min(100, 100 * (1 - di / dt))) : 0;
                    idleSum += di; totalSum += dt;
                }
                st.CapacityTicks = totalSum;
                st.BusyTicks = Math.Max(0, totalSum - idleSum);
                st.CpuLoad = totalSum > 0 ? 100 * st.BusyTicks / totalSum : 0;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        void ReadCounters(HardwareState st)
        {
            pdh.Collect();
            pdh.Each(RAPL, (inst, v) => { if (inst.EndsWith("_PKG") && v > 0) st.CpuWatts = (st.CpuWatts ?? 0) + v / 1000; });
            // La velocidad de un procesador es la de su núcleo más rápido, y la de los eficientes va aparte. Cada hilo: su velocidad base por cuánto la sube
            var pace = new Dictionary<string, double>(); pdh.Each(PERF, (inst, v) => { pace[inst] = v; if (inst == "_Total" && v > 0) st.CpuMHz = BaseMHz * v / 100; }); double fast = 0, eco = 0;
            pdh.Each(FREQ, (inst, v) => { double k; int n; if (!inst.StartsWith("0,") || !int.TryParse(inst.Substring(2), out n) || !pace.TryGetValue(inst, out k)) return; if (slow.Contains(n)) eco = Math.Max(eco, v * k / 100); else fast = Math.Max(fast, v * k / 100); });
            if (fast > 0) st.CpuMHz = fast; if (eco > 0) st.CpuMHzE = eco;

            var disks = new SortedDictionary<int, DiskReading>();
            Func<string, DiskReading> at = inst =>
            {
                int sp = inst.IndexOf(' '), idx;
                if (!int.TryParse(sp < 0 ? inst : inst.Substring(0, sp), out idx)) return null;
                DiskReading d;
                if (!disks.TryGetValue(idx, out d))
                {
                    string model;
                    if (!models.TryGetValue(idx, out model)) models[idx] = model = Native.DiskModel(idx);
                    disks[idx] = d = new DiskReading { Index = idx, Model = model, Letters = sp < 0 ? "" : inst.Substring(sp + 1) };
                    foreach (string l in d.Letters.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        try { var di = new DriveInfo(l); d.TotalGB += di.TotalSize / 1073741824.0; d.UsedGB += (di.TotalSize - di.TotalFreeSpace) / 1073741824.0; }
                        catch (Exception) { /* unidad sin formato o bloqueada: se muestra sin ocupación */ }
                    }
                }
                return d;
            };
            pdh.Each(DREAD, (i, v) => { var d = at(i); if (d != null) d.Read = v / 1048576; });
            pdh.Each(DWRITE, (i, v) => { var d = at(i); if (d != null) d.Write = v / 1048576; });
            pdh.Each(DIDLE, (i, v) => { var d = at(i); if (d != null) d.Busy = Math.Max(0, Math.Min(1, 1 - v / 100)); });
            foreach (int gone in models.Keys.Where(k => !disks.ContainsKey(k)).ToList()) models.Remove(gone);      // en su sitio puede ponerse otro
            st.Disks.AddRange(disks.Values);
        }

        static void ReadMemory(HardwareState st)
        {
            var m = new Native.MEMORYSTATUSEX(); m.dwLength = (uint)Marshal.SizeOf(m);
            if (!Native.GlobalMemoryStatusEx(ref m)) return;
            st.RamTotalGB = m.ullTotalPhys / 1073741824.0;
            st.RamUsedGB = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
        }

        static readonly string[] VirtualNics = { "virtual", "vethernet", "hyper-v", "tap", "wireguard", "wintun", "vpn", "loopback", "miniport", "bluetooth", "npcap", "tunnel" };

        void ReadNetwork(HardwareState st, double seconds)
        {
            try
            {
                if ((DateTime.UtcNow - lastNics).TotalSeconds > 30)
                {
                    lastNics = DateTime.UtcNow;
                    // Solo tarjetas físicas: con una VPN activa el tráfico se contaría dos veces.
                    nics = NetworkInterface.GetAllNetworkInterfaces().Where(i =>
                        i.NetworkInterfaceType != NetworkInterfaceType.Loopback && i.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                        !VirtualNics.Any(v => (i.Description + " " + i.Name).ToLowerInvariant().Contains(v))).ToArray();
                }
                foreach (var i in nics)
                {
                    var s = i.GetIPStatistics();
                    long[] now = { s.BytesReceived, s.BytesSent }, old;
                    if (netLast.TryGetValue(i.Id, out old) && seconds > 0)
                    {
                        st.NetDown += Math.Max(0, now[0] - old[0]) / seconds / 1048576;
                        st.NetUp += Math.Max(0, now[1] - old[1]) / seconds / 1048576;
                    }
                    netLast[i.Id] = now;
                }
            }
            catch (NetworkInformationException) { lastNics = DateTime.MinValue; }  // adaptador desconectado: se vuelve a listar
        }

        public void Dispose() { pdh.Dispose(); cards.Dispose(); }
    }
}
