using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>Hilo que lee todo una vez por segundo y entrega el resultado como JSON.</summary>
    internal sealed class Monitor : IDisposable
    {
        volatile Config Cfg;
        /// <summary>Último total calculado, para el icono de la bandeja.</summary>
        double lastCpu; public double LastCpu { get { return Volatile.Read(ref lastCpu); } }      // % de uso
        public double LastWall { get { return Volatile.Read(ref lastWall); } }
        double lastWall;
        ProcessSampler sampler;
        public Dictionary<int, KeyValuePair<string, string>> Owners { get { var p = Volatile.Read(ref sampler); return p == null ? new Dictionary<int, KeyValuePair<string, string>>() : p.Owners; } }

        readonly object reportGate = new object();
        Dictionary<string, object> report; double wallSum, totalEnergy; int wallCount;
        public double TotalEnergy { get { lock (reportGate) return totalEnergy; } }

        /// <summary>Lecturas para Home Assistant, con el consumo medio desde la petición anterior.</summary>
        public Dictionary<string, object> TakeReport()
        {
            lock (reportGate)
            {
                if (report == null || wallCount == 0) return null;
                var r = new Dictionary<string, object>(report); r["consumo"] = Math.Round(wallSum / wallCount, 1);
                wallSum = 0; wallCount = 0;
                return r;
            }
        }

        /// <summary>Recibe cada lectura: programas, vatios del enchufe, temperaturas de CPU y gráfica, y segundos.</summary>
        public volatile Action<List<AppUsage>, double, double?, double?, double> Ticked;

        const int HistoryMax = 3600;
        readonly object gate = new object();
        readonly List<Action<string>> listeners = new List<Action<string>>();
        readonly Dictionary<string, string> icons = new Dictionary<string, string>();
        readonly Queue<double?[]> history = new Queue<double?[]>();
        HardwareReader info;

        readonly EnergyLog energy = new EnergyLog();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 << 20 };
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly HashSet<string> iconsSeen = new HashSet<string>();
        readonly Dictionary<string, double> smooth = new Dictionary<string, double>();
        Thread thread;
        double cpuFloor = 18, gpuFloor = 26;   // consumo en reposo: baja solo si se observa menos

        public double Price { get { var p = Prices; return p == null ? Cfg.price : p.Now; } }
        public volatile PriceWatch Prices;
        public Monitor(Config cfg) { Cfg = cfg; }

        public void Start()
        {
            thread = new Thread(Loop) { IsBackground = true, Name = "Lectura" };
            thread.Start();
        }

        /// <summary>
        /// Añade una pantalla que mirar (ventana o fondo) y la pone al día: equipo, historial e iconos.
        /// Se la llama con el cerrojo puesto, así que no debe esperar a nada.
        /// </summary>
        public void Subscribe(Action<string> listener)
        {
            lock (gate)
            {
                if (info != null)
                {
                    listener(Hello());
                    listener(json.Serialize(new { type = "history", rows = history.ToArray() }));
                    if (icons.Count > 0) listener(json.Serialize(new { type = "icons", icons }));
                }
                foreach (string k in kept.Values) listener(k);
                listeners.Add(listener);
            }
        }
        readonly Dictionary<string, string> kept = new Dictionary<string, string>();
        /// <summary>Envía un mensaje y lo guarda para las pantallas que se conecten después.</summary>
        public void Keep(string key, object message)
        {
            string s = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(message);
            lock (gate) { kept[key] = s; foreach (var l in listeners) l(s); }
        }
        public void Unsubscribe(Action<string> listener) { lock (gate) listeners.Remove(listener); }

        /// <summary>Lo que está conectado de verdad: con esto la pantalla sabe qué pestañas enseñar.</summary>
        public volatile object Ready;
        public void SetReady(object o) { Ready = o; Emit(new { type = "ready", ready = o }); }

        public void SetConfig(Config c)
        {
            bool other = c.gpu != Cfg.gpu || c.gpuShow != Cfg.gpuShow; Cfg = c; Emit(new { type = "config", config = c, lang = L.Lang, ready = Ready });
            if (other) lock (gate) if (info != null) { string hello = Hello(); foreach (var l in listeners) l(hello); }
        }

        string Hello()
        {
            return json.Serialize(new
            {
                type = "hello", laptop = BatteryWatch.Laptop, admin = Program.IsAdmin, config = Cfg, lang = L.Lang, ready = Ready, cpu = info.CpuName, gpu = info.GpuName(Cfg), gpus = info.Gpus.Distinct().ToList(), version = Product.Version, data = Config.DataDir, first = Config.First, board = info.BoardName,
                ram = info.RamText, ramParts = info.RamParts, cores = info.CoreMap, monitors = info.Monitors, monitorsWatts = info.MonitorsWatts
            });
        }

        static double? R(double? v, int d = 1) { return v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? (double?)Math.Round(v.Value, d) : null; }

        /// <summary>Si los sensores fallan, al arrancar o más tarde, se vuelven a abrir: a los 5 segundos y luego cada vez más espaciado, hasta 5 minutos.</summary>
        void Loop()
        {
            int fails = 0;
            try { do { if (Read()) fails = 0; } while (!stop.WaitOne(Math.Min(300, 5 << Math.Min(fails++, 6)) * Retry)); }
            finally { energy.Save(); if (hubs != null) hubs.Dispose(); if (curves != null) curves.Dispose(); if (programs != null) programs.Dispose(); }
        }
        Hubs hubs; Programs programs; FanCurves curves;
        internal static Func<Action<object>, FanCurves> Fans = tell => Program.Testing ? null : new FanCurves(new AsusFans(), new NvidiaFans(), new FanGuard(), tell);
        /// <summary>El modo que está puesto: «silencio», «normal» o «maximo».</summary>
        public volatile Func<string> Mode = () => "normal";
        public void TestFan(string id) { var c = curves; if (c != null) c.Test(id); }
        internal static int Retry = 1000, MaxBad = 30;
        internal static Func<HardwareReader> Open = () => new HardwareReader();

        /// <summary>Lee hasta que se cierra la app o fallan los sensores. Devuelve si ha llegado a leer bien.</summary>
        bool Read()
        {
            HardwareReader hw = null; ProcessSampler procs = null; bool good = false;
            try
            {
                hw = Open(); procs = new ProcessSampler(); Volatile.Write(ref sampler, procs);
                hw.Read(0, Cfg); procs.Sample(0, 0, 0);
                lock (gate) { info = hw; string hello = Hello(); foreach (var l in listeners) l(hello); }
                var clock = Stopwatch.StartNew();
                double last = 0; int bad = 0;
                while (!stop.WaitOne(Math.Max(50, 1000 - (int)(clock.Elapsed.TotalMilliseconds - last * 1000))))
                {
                    double t = clock.Elapsed.TotalSeconds, dt = t - last; last = t;
                    try { Tick(hw, procs, dt); bad = 0; good = true; }
                    catch (Exception ex) { Log.Write("Ciclo de lectura", ex); if (++bad >= MaxBad) throw; }
                }
            }
            catch (Exception ex)
            {
                Log.Write("El motor de lectura se ha detenido", ex);
                Emit(new { type = "fatal", text = ex.Message });
            }
            finally { if (procs != null) procs.Dispose(); try { if (hw != null) hw.Dispose(); } catch (Exception ex) { Log.Write("Cierre de los sensores", ex); } }
            return good;
        }

        /// <summary>El consumo de cada día, cuando se abre el calendario.</summary>
        public void SendDays() { var pw = Prices; Emit(new { type = "energyDays", days = energy.Days(pw == null ? Cfg.price : pw.Mean) }); }

        public void Emit(object o)
        {
            lock (gate)
            {
                if (listeners.Count == 0) return;
                string text = json.Serialize(o);
                foreach (var l in listeners) l(text);
            }
        }

        static double? Top(IEnumerable<double> all) { return all.Select(v => (double?)v).DefaultIfEmpty(null).Max(); }

        void Tick(HardwareReader hw, ProcessSampler procs, double dt)
        {
            Config cfg = Cfg;
            HardwareState s = hw.Read(dt, cfg);
            if (hubs == null) hubs = new Hubs(cfg.hubs); else hubs.Mode = cfg.hubs;
            hubs.Read(s, cfg);
            if (programs == null) programs = new Programs(); programs.On = cfg.programs;
            if (cfg.programs) programs.Merge(s, cfg, hw.RamSticks);
            if (curves == null && (curves = Fans(Emit)) != null) curves.Start();
            List<FanCtl> moves = new List<FanCtl>(); if (curves != null) { curves.Feed(cfg, cfg.programs ? programs.Asus(cfg) : null, Mode()); moves = curves.State(); }
            foreach (var f in s.Fans) f.Ctl = moves.Where(x => x.Id == f.Id || f.Gpu && x.Gpu && moves.Count(y => y.Gpu) == 1 && s.Fans.Count(y => y.Gpu) == 1).Select(x => x.State).FirstOrDefault();
            List<AppUsage> apps = procs.Sample(dt, s.BusyTicks, s.CapacityTicks);

            double monitors = cfg.includeMonitors ? (cfg.monitorWatts > 0 ? cfg.monitorWatts : hw.MonitorsWatts) : 0;
            var unit = s.Psus.Count == 1 ? s.Psus[0] : null;      // con dos fuentes no se sabe qué lleva cada una
            var bat = s.Battery; bool loose = bat != null && bat.OnBattery;
            var p = PowerModel.Compute(new PowerModel.Input
            {
                OnBattery = loose, Charge = bat == null ? 0 : bat.ChargeWatts ?? 0, Out = loose ? bat.Watts : unit == null ? null : unit.Watts, PsuMax = unit == null ? 0 : unit.Max, PsuTier = unit == null ? null : unit.Tier,
                Cpu = s.CpuWatts, Gpu = s.GpuWatts, CpuLoad = s.CpuLoad / 100, RamSticks = hw.RamSticks, Monitors = monitors,
                DiskMBps = s.Disks.Select(d => d.Read + d.Write).ToList(), DiskBusy = s.Disks.Select(d => d.Busy).ToList(),
                Fans = s.Fans.Where(f => !f.Gpu).Select(f => new KeyValuePair<double, bool>(f.Rpm, f.Pump)).ToList()
            }, cfg);
            if (!loose) energy.Add(p.Wall, dt, Price);      // lo que sale de la batería ya se pagó al cargarla
            ShareWatts(apps, p);

            Volatile.Write(ref lastWall, p.Wall); Volatile.Write(ref lastCpu, s.CpuLoad);
            var hot = s.Disks.Where(d => d.Temp.HasValue).Select(d => d.Temp).DefaultIfEmpty(null).Max();
            lock (gate)
            {
                // Mismo orden que HIST en app.js
                history.Enqueue(new[] { R(p.Wall), R(p.Cpu), p.GpuMeasured ? R(p.Gpu) : null, R(s.CpuTemp, 0), R(s.Gpu.Temp, 0), R(hot, 0), R(s.BoardTemp, 0), R(s.CpuLoad), R(s.Gpu.Load), R(100 * s.RamUsedGB / Math.Max(1, s.RamTotalGB)), R(s.NetDown, 3), R(s.NetUp, 3), R(Top(s.RamTemps.Select(t => t.Value)), 0), R(Top(s.Probes.Where(t => t.Liquid).Select(t => t.Value)), 0), R(Top(s.Psus.Where(u => u.Temp.HasValue).Select(u => u.Temp.Value)), 0) });
                while (history.Count > HistoryMax) history.Dequeue();
            }
            SendIcons(apps);
            var seen = Ticked;
            if (seen != null) try { seen(apps, p.Wall, s.CpuTemp, s.Gpu.Temp, dt); } catch (Exception ex) { Log.Write("Diario de juego", ex); }
            var pump = s.Fans.FirstOrDefault(f => f.Pump);
            lock (reportGate)
            {
                wallSum += p.Wall; wallCount++; totalEnergy = Math.Round(energy.Total, 3);
                report = new Dictionary<string, object>
                {
                    { "energia", totalEnergy }, { "temp_cpu", R(s.CpuTemp, 0) }, { "temp_gpu", R(s.Gpu.Temp, 0) }, { "uso_cpu", R(s.CpuLoad, 0) }, { "uso_gpu", R(s.Gpu.Load, 0) },
                    { "uso_ram", R(100 * s.RamUsedGB / Math.Max(1, s.RamTotalGB), 0) }, { "bomba", pump == null ? null : R(pump.Rpm, 0) }, { "encendido", true }
                };
            }

            var pw = Prices; double mean = pw == null ? Cfg.price : pw.Mean;
            Emit(new
            {
                type = "tick",
                power = new
                {
                    wall = R(p.Wall), margin = R(p.Margin, 0), dc = R(p.Dc), eff = R(p.Eff * 100), psu = R(p.PsuLoad * 100),
                    cpu = R(p.Cpu), gpu = R(p.Gpu), ram = R(p.Ram), ssd = R(p.Ssd), board = R(p.Board), loss = R(p.Loss), monitors = R(p.Monitors), charge = R(p.Charge), loose,
                    cpuReal = p.CpuMeasured, gpuReal = p.GpuMeasured, psuReal = p.PsuMeasured, psuMax = R(p.PsuMax, 0), psuTier = p.PsuTier
                },
                energy = new { today = R(energy.Today, 4), month = R(energy.Last30, 4), price = R(Price, 5), todayEur = R(energy.TodayCost(mean), 4), monthEur = R(energy.Last30Cost(mean), 4) },
                cpu = new { load = R(s.CpuLoad), temp = R(s.CpuTemp, 0), mhz = R(s.CpuMHz, 0), mhzE = R(s.CpuMHzE, 0), threads = s.Threads.Select(v => Math.Round(v)).ToArray() },
                gpus = s.Gpus.Select(g => new { id = g.Id, name = g.Name, inside = g.Integrated, w = R(g.Watts), load = R(g.Load), temp = R(g.Temp, 0), hot = R(g.Hot, 0), mhz = R(g.MHz, 0), used = R(g.MemUsed / 1024, 2), total = R(g.MemTotal / 1024, 2), rpm = R(g.Rpm, 0) }).ToArray(),
                ram = new { used = R(s.RamUsedGB), total = R(s.RamTotalGB), sticks = s.RamTemps.Select(t => new { name = t.Name, v = R(t.Value, 0) }).ToArray(), modules = s.RamModules, from = s.RamFrom, timings = s.RamTimings, volts = s.RamVolts, w = R(s.RamWatts, 1) },
                probes = s.Probes.Select(t => new { id = t.Id, name = t.Name, hub = t.Hub, liquid = t.Liquid, v = R(t.Value, 0) }).ToArray(),
                psus = s.Psus.Select(u => new { name = u.Name, w = R(u.Watts, 0), temp = R(u.Temp, 0), rpm = R(u.Rpm, 0), input = R(u.In, 0), eff = R(u.Eff, 0) }).ToArray(),
                programs = s.Programs.Select(x => new { name = x.Name, state = x.State, ram = x.Ram, fans = x.Fans, temps = x.Temps, psus = x.Psus }).ToArray(),
                net = new { down = R(s.NetDown, 3), up = R(s.NetUp, 3) },
                board = R(s.BoardTemp, 0),
                fans = s.Fans.Select(f => new { id = f.Id, name = f.Name, rpm = R(f.Rpm, 0), pct = R(f.Pct, 0), pump = f.Pump, gpu = f.Gpu, hub = f.Hub, from = f.From, ctl = f.Ctl }).ToArray(),
                fanCtl = moves.Select(x => new { id = x.Id, name = x.Name, gpu = x.Gpu, rpm = R(x.Rpm, 0), pct = R(x.Pct, 0), temp = R(x.Temp, 0), state = x.State }).ToArray(),
                hubs = s.Hubs.Select(h => new { name = h.Name, program = h.Program, state = h.State }).ToArray(),
                disks = s.Disks.Select(d => new { letters = d.Letters, model = d.Model, read = R(d.Read, 2), write = R(d.Write, 2), busy = R(d.Busy * 100), temp = R(d.Temp, 0), used = R(d.UsedGB, 0), total = R(d.TotalGB, 0) }).ToArray(),
                battery = bat == null ? null : new { pct = R(bat.Percent, 0), loose, charging = bat.Charging, w = R(loose ? bat.Watts : bat.ChargeWatts), min = R(bat.Minutes, 0), health = R(bat.Health, 0), wh = R(bat.LeftWh, 1) },
                procs = procs.ProcessCount,
                apps = apps.Select(a => new { id = a.Id, name = a.Name, n = a.Count, open = a.Open, cpu = R(a.Cpu), gpu = R(a.Gpu), ram = R(a.RamMB, 0), vram = R(a.VramMB, 0), io = R(a.IoMBps, 2), w = R(a.Watts, 2) }).ToArray()
            });
        }

        /// <summary>
        /// Reparte entre los programas solo el consumo que provocan (lo que sube CPU y GPU sobre el reposo),
        /// ya convertido a vatios de enchufe. El resto es la base del PC encendido.
        /// </summary>
        void ShareWatts(List<AppUsage> apps, PowerModel.Result p)
        {
            if (p.CpuMeasured) cpuFloor = Math.Max(5, Math.Min(cpuFloor, p.Cpu));
            if (p.GpuMeasured) gpuFloor = Math.Max(4, Math.Min(gpuFloor, p.Gpu));
            double cpuDyn = Math.Max(0, p.Cpu - cpuFloor) * 1.10 / p.Eff;
            double gpuDyn = Math.Max(0, p.Gpu - gpuFloor) / p.Eff;
            double cpuSum = Math.Max(1, apps.Sum(a => a.CpuShare)), gpuSum = Math.Max(2, apps.Sum(a => a.Gpu));

            var alive = new HashSet<string>();
            foreach (var a in apps)
            {
                double w = cpuDyn * a.CpuShare / cpuSum + gpuDyn * a.Gpu / gpuSum, old;
                if (smooth.TryGetValue(a.Id, out old)) w = old + (w - old) * 0.35;   // evita que la lista baile
                smooth[a.Id] = a.Watts = w;
                alive.Add(a.Id);
            }
            foreach (var k in smooth.Keys.Where(k => !alive.Contains(k)).ToList()) smooth.Remove(k);
        }

        void SendIcons(List<AppUsage> apps)
        {
            var found = new Dictionary<string, string>();
            foreach (var a in apps.Where(a => a.Path != null && !iconsSeen.Contains(a.Id)).OrderByDescending(a => a.Open).Take(12).ToList())
            {
                iconsSeen.Add(a.Id);
                string d = ProcessSampler.IconData(a.Path);
                if (d != null) found[a.Id] = d;
            }
            if (found.Count == 0) return;
            lock (gate) foreach (var f in found) icons[f.Key] = f.Value;
            Emit(new { type = "icons", icons = found });
        }

        public void Dispose()
        {
            stop.Set();
            var c = curves; if (c != null) c.Dispose();      // lo primero: no pueden quedarse como los tiene puestos
            if (thread != null) thread.Join(3000);
        }
    }
}
