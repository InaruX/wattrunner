using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace Wattrunner
{
    /// <summary>Lo que ha dado un programa en una pasada.</summary>
    internal sealed class Given
    {
        public List<TempReading> Ram = new List<TempReading>(), Probes = new List<TempReading>();
        public List<FanReading> Fans = new List<FanReading>(), BoardFans = new List<FanReading>();
        public List<PsuReading> Psus = new List<PsuReading>();
        public double? Board, CpuTemp, CpuWatts, RamWatts; public int CpuRank; public string RamTimings, RamVolts;
        /// <summary>Todos sus sensores, sin identificadores: para saber qué da un programa en un PC ajeno.</summary>
        public List<string> All = new List<string>();
        public bool Empty { get { return Ram.Count + Probes.Count + Fans.Count + BoardFans.Count + Psus.Count == 0 && Board == null && CpuTemp == null; } }
    }

    /// <summary>Un programa al que se le pueden pedir datos. Read devuelve null si no está abierto.</summary>
    internal interface IGiver : IDisposable { string Name { get; } Given Read(); }

    /// <summary>
    /// Los datos que ya tienen los programas de cada marca: iCUE, L-Connect, Armoury Crate, HWiNFO y AIDA64. Solo se les pregunta; nunca se les
    /// manda cambiar nada. Cada uno va en su hilo, para que uno que no conteste no pare a los demás.
    /// </summary>
    internal sealed class Programs : IDisposable
    {
        internal static int Pace = 1000;
        internal static Func<IGiver[]> Make = () => new IGiver[] { new CueGiver(), new LConnectGiver(), new AsusGiver(), new HwInfoGiver(), new AidaGiver() };
        internal sealed class Status { public string Name, State; public int Ram, Fans, Temps, Psus; }

        sealed class Worker { public IGiver Who; public Thread Thread; public Given Last; public DateTime At = DateTime.MinValue; public string State = "cerrado", Told, Listed; }
        readonly ManualResetEvent stop = new ManualResetEvent(false); readonly List<Worker> all = new List<Worker>(); readonly object gate = new object();
        /// <summary>Los que ya han dado más ventiladores que la lectura directa: se sigue con ellos, para que la lista no baile.</summary>
        readonly HashSet<string> chosen = new HashSet<string>();
        public volatile bool On = true;

        public Programs()
        {
            foreach (var g in Make()) { var w = new Worker { Who = g }; w.Thread = new Thread(() => Loop(w)) { IsBackground = true, Name = "Datos de " + g.Name }; all.Add(w); w.Thread.Start(); }
        }

        void Loop(Worker w)
        {
            int wait = 0;
            while (!stop.WaitOne(wait))
            {
                Given g = null; string state = "cerrado";
                try { if (On) { g = w.Who.Read(); if (g != null) { state = g.Empty ? "nada" : ""; w.Told = null; } } }
                catch (Exception ex)
                {
                    state = "falla"; string m = ex.GetType().Name + ex.Message;
                    if (w.Told != m) { w.Told = m; Log.Write("Datos de " + w.Who.Name, ex); }      // una vez por avería
                }
                lock (gate) { w.State = state; if (g != null) { w.Last = g; w.At = DateTime.UtcNow; } else if (state == "cerrado") w.Last = null; }
                if (g != null) List(w, g);
                wait = (state == "" ? 2 : state == "falla" ? 15 : 8) * Pace;
            }
            try { w.Who.Dispose(); } catch (Exception ex) { Log.Write("Cierre de " + w.Who.Name, ex); }
        }

        /// <summary>Deja en programas.txt la lista de sensores que da cada programa, sin números de serie ni identificadores.</summary>
        void List(Worker w, Given g)
        {
            string now = string.Join("\r\n", g.All); if (now == "" || now == w.Listed || Program.Testing) return; w.Listed = now;
            lock (gate)
                try { File.WriteAllText(Path.Combine(Config.DataDir, "programas.txt"), string.Join("\r\n\r\n", all.Where(x => x.Listed != null).Select(x => "[" + x.Who.Name + "]\r\n" + x.Listed)), new UTF8Encoding(true)); }
                catch (Exception ex) { Log.Write("Lista de sensores de los programas", ex); }
        }

        internal List<Status> States() { lock (gate) return all.Select(w => new Status { Name = w.Who.Name, State = w.State, Ram = w.Last == null ? 0 : w.Last.Ram.Count, Fans = w.Last == null ? 0 : w.Last.Fans.Count + w.Last.BoardFans.Count, Temps = w.Last == null ? 0 : w.Last.Probes.Count + (w.Last.Board.HasValue ? 1 : 0) + (w.Last.CpuTemp.HasValue ? 1 : 0), Psus = w.Last == null ? 0 : w.Last.Psus.Count }).ToList(); }

        /// <summary>Añade lo que no se puede leer directamente: la temperatura del procesador, la placa, la memoria y los ventiladores. Lo que ya se lee no se repite.</summary>
        public void Merge(HardwareState st, Config cfg, int sticks)
        {
            List<KeyValuePair<string, Given>> now;
            lock (gate) now = all.Where(w => w.Last != null && (DateTime.UtcNow - w.At).TotalMilliseconds < 20 * Pace).Select(w => new KeyValuePair<string, Given>(w.Who.Name, w.Last)).ToList();
            foreach (var n in chosen.Where(c => !now.Any(k => k.Key == c)).ToList()) chosen.Remove(n);
            foreach (var k in now)
            {
                string p = k.Key; var g = k.Value;
                // Memoria: si no se puede leer directamente, o el programa ve más módulos
                if (cfg.ramTemp && g.Ram.Count > st.RamTemps.Count)
                {
                    st.RamTemps = g.Ram.Take(Math.Max(1, sticks)).Select((t, i) => new TempReading { Id = "ram" + i, Name = t.Name, Value = t.Value }).ToList();
                    st.RamFrom = p; st.RamModules = Math.Max(sticks, st.RamTemps.Count);
                }
                if (cfg.ramTemp) { st.RamTimings = st.RamTimings ?? g.RamTimings; st.RamVolts = st.RamVolts ?? g.RamVolts; st.RamWatts = st.RamWatts ?? g.RamWatts; }

                // Ventiladores: los de una marca salen de un solo sitio, del que dé más
                var own = st.Fans.Where(f => f.Program == p).ToList();
                if (g.Fans.Count > 0 && (g.Fans.Count > own.Count || chosen.Contains(p)))
                {
                    chosen.Add(p); foreach (var f in own) st.Fans.Remove(f);
                    foreach (var f in g.Fans) st.Fans.Add(Named(f, cfg, p));
                }
                if (g.BoardFans.Count > 0 && !st.Fans.Any(f => !f.Gpu && f.Hub == null)) st.Fans.InsertRange(st.Fans.Count(f => f.Gpu), g.BoardFans.Select(f => Named(f, cfg, p)));

                // Temperaturas: el líquido, igual que los ventiladores; las demás, si no hay ya una con ese nombre
                var wet = st.Probes.Where(t => t.Liquid && t.Program == p).ToList();
                foreach (var t in g.Probes)
                {
                    if (t.Liquid && wet.Count > 0) continue;
                    string name, n = cfg.fanNames.TryGetValue(t.Id, out name) ? name : t.Name;
                    if (!st.Probes.Any(x => x.Kind != null && x.Kind == t.Kind)) st.Probes.Add(new TempReading { Id = t.Id, Name = n, Hub = t.Hub ?? p, Program = p, Kind = t.Kind, Liquid = t.Liquid, Value = t.Value });
                }
                if (st.BoardTemp == null && cfg.boardSensor != "no") st.BoardTemp = g.Board;
                if (st.CpuTemp == null) st.CpuTemp = g.CpuTemp;
                if (st.CpuWatts == null) st.CpuWatts = g.CpuWatts;

                foreach (var u in g.Psus)
                {
                    var has = st.Psus.FirstOrDefault(x => x.Name.StartsWith("Corsair", StringComparison.OrdinalIgnoreCase));
                    if (has == null) { st.Psus.Add(new PsuReading { Name = u.Name, Watts = u.Watts, Temp = u.Temp, Rpm = u.Rpm, In = u.In, Eff = u.Eff, Max = u.Max, Tier = u.Tier }); continue; }
                    has.Watts = has.Watts ?? u.Watts; has.Temp = has.Temp ?? u.Temp; has.Rpm = has.Rpm ?? u.Rpm; has.In = has.In ?? u.In; has.Eff = has.Eff ?? u.Eff;
                }
                // Si el programa ya lo da, no hace falta avisar de que el aparato no se puede leer
                foreach (var h in st.Hubs.Where(h => h.Program == p && h.State != "")) if (Hubs.IsPsu(h.Name) ? g.Psus.Count > 0 : g.Fans.Count > 0) h.State = "";
            }
            st.Programs = States();
        }
        /// <summary>Los de la placa según Armoury Crate, aunque en el panel salgan de otro programa. Null si ahora no los da.</summary>
        internal List<FanReading> Asus(Config cfg)
        {
            Given g; lock (gate) g = all.Where(w => w.Who is AsusGiver && w.Last != null && (DateTime.UtcNow - w.At).TotalMilliseconds < 20 * Pace).Select(w => w.Last).FirstOrDefault();
            return g == null ? null : g.BoardFans.Select(f => Named(f, cfg, "Armoury Crate")).ToList();
        }
        static FanReading Named(FanReading f, Config cfg, string program)
        {
            string name; bool mine = cfg.fanNames.TryGetValue(f.Id, out name) || f.Old != null && cfg.fanNames.TryGetValue(f.Old, out name);
            return new FanReading { Id = f.Id, Rpm = f.Rpm, Pct = f.Pct, Hub = f.Hub, Program = program, Raw = f.Name, Name = mine ? name : f.Name, From = mine ? null : program, Pump = cfg.pumpFan == "" ? f.Pump : cfg.pumpFan == f.Id };
        }

        public void Dispose() { stop.Set(); bool ok = true; foreach (var w in all) ok &= w.Thread.Join(3000); if (ok) stop.Dispose(); }

        // ---------- Para todos ----------
        internal static bool Has(string s, string pattern) { return s != null && Regex.IsMatch(s, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        internal static double? Number(object o)
        {
            if (o == null || o is bool) return null; double v;
            return double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : (double?)null;
        }
        internal static bool Warm(double? v) { return v > 5 && v < 120; }
        /// <summary>Un identificador corto y estable, que no dice nada del aparato.</summary>
        internal static string Short(string s) { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return h.ToString("x8"); }
        /// <summary>Cómo de fiable es como temperatura del procesador: la del conjunto, la de sus núcleos o la que ve la placa. 0 si es otra cosa.</summary>
        internal static int CpuRank(string name) { return Has(name, @"^CPU Package$|^CPU \(Tctl/Tdie\)$|^CPU \(Tctl\)$|^CPU \(Tdie\)$") ? 3 : Has(name, @"^CPU Die \(average\)$|^Core Max$|^CPU Diode$") ? 2 : Has(name, "^CPU$") ? 1 : 0; }
        internal static void Cpu(Given g, int rank, double? v) { if (rank > g.CpuRank && Warm(v)) { g.CpuRank = rank; g.CpuTemp = v; } }
        internal const string CpuName = @"\bRyzen\b|\bThreadripper\b|\bEPYC\b|\bAthlon\b|\bIntel\b.*\b(Core|Xeon|Pentium|Celeron|Processor)\b|\bCore i[3579]\b", GpuName = @"NVIDIA|GeForce|\bRTX\b|\bGTX\b|Radeon|\bArc\b|\bGPU\b";
        internal static bool Board(string name) { return Has(name, "^(Motherboard|Mainboard|System)$"); }
        internal static string Numbered(string name, string word) { var m = Regex.Match(name ?? "", @"(\d+)\D*$"); return m.Success ? word + " " + m.Groups[1].Value : word; }
        /// <summary>Las temperaturas de la placa que dan varios programas, con el mismo nombre en todos.</summary>
        internal static TempReading Part(string id, string name, double v)
        {
            if (Has(name, @"\bVRM\b|\bMOS\b|MOSFET")) return new TempReading { Id = id, Kind = "vrm", Name = "VRM", Value = v };
            if (Has(name, @"chipset|\bPCH\b")) return new TempReading { Id = id, Kind = "chipset", Name = "Chipset", Value = v };
            if (Has(name, @"water|coolant|liquid")) return new TempReading { Id = id, Kind = "agua " + name, Name = L.T("Líquido"), Value = v, Liquid = true };
            if (Has(name, @"\bT[ _]?Sensor")) return new TempReading { Id = id, Kind = "sonda " + name, Name = Numbered(name, L.T("Sonda")), Value = v };
            return null;
        }
    }

    // ---------- iCUE ----------

    /// <summary>Lo que iCUE dice de un sensor.</summary>
    internal sealed class CueSensor { public string Id, Device, Type, Kind, Name, Unit; }

    /// <summary>
    /// iCUE reparte sus lecturas a sus propios complementos por una conexión local, con Qt Remote Objects. Aquí solo se usan sus preguntas.
    /// Si una actualización cambia lo que ofrece, no se le pregunta nada: el número de cada pregunta depende de su orden.
    /// </summary>
    internal sealed class CueGiver : IGiver
    {
        public string Name { get { return "iCUE"; } }
        internal static string PipePrefix = "Corsair_WB_Plugin_Sensors"; const string Obj = "SensorProvider", Proto = "QtRO 2.0";
        const ushort Handshake = 1, InitDynamic = 3, AddObject = 4, Invoke = 6, Reply = 7;
        const string Value = "getSensorValue(QString)", Unit = "getSensorUnits(QString)", Title = "getSensorName(QString)", Device = "getSensorDeviceName(QString)",
            Type = "getSensorType(QString)", Kind = "getSensorKind(QString)", Alive = "sensorIsConnected(QString)", List = "getAllSensorIds()";
        static readonly string[] Needed = { Value, Unit, Title, Device, Type, Kind, Alive, List };

        NamedPipeClientStream pipe; Dictionary<string, int> calls; int serial;
        readonly Dictionary<string, CueSensor> known = new Dictionary<string, CueSensor>();
        readonly Dictionary<string, KeyValuePair<DateTime, double>> last = new Dictionary<string, KeyValuePair<DateTime, double>>();
        readonly Dictionary<string, DateTime> seen = new Dictionary<string, DateTime>();

        static string FindPipe() { try { return Directory.GetFiles(@"\\.\pipe\", PipePrefix + "*").Select(Path.GetFileName).FirstOrDefault(); } catch (Exception) { return null; /* otra conexión tiene un nombre que Windows no deja listar */ } }

        public Given Read()
        {
            if (pipe == null) { string n = FindPipe(); if (n == null) return null; try { Open(n); } catch { Close(); throw; } }
            try { return Sample(); } catch { Close(); throw; }
        }

        void Open(string name)
        {
            // Identification: quien esté al otro lado no puede hacer nada con los permisos de Wattrunner
            pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification); pipe.Connect(1000);
            Send(new Pack(Handshake).Text(Proto), new Pack(AddObject).Text(Obj).Bool(true));
            var until = DateTime.UtcNow.AddSeconds(3); calls = null;
            while (calls == null)
            {
                var r = new Unpack(Receive(until)); ushort kind = r.U16();
                if (kind == Handshake && r.Text() != Proto) throw new InvalidDataException("iCUE usa otra versión de la conexión");
                if (kind == InitDynamic && r.Text() == Obj) calls = Methods(r.All);
            }
            known.Clear();
        }

        /// <summary>El número de cada pregunta es su puesto en la lista, que empieza por cuántas hay.</summary>
        internal static Dictionary<string, int> Methods(byte[] raw)
        {
            string flat = Encoding.GetEncoding(28591).GetString(raw); var found = new List<Dictionary<string, int>>();
            for (Match m = Regex.Match(flat, @"[A-Za-z_]\w*\([^()\0]*\)"); m.Success; m = m.NextMatch())
            {
                int at = m.Index - 8; if (at < 0 || BitConverter.ToInt32(raw, at + 4) != m.Length) continue;
                int count = BitConverter.ToInt32(raw, at); if (count < Needed.Length || count > 200) continue;
                var r = new Unpack(raw, at + 4); var d = new Dictionary<string, int>();
                try { for (int i = 0; i < count; i++) { d[r.Bytes()] = i; r.Bytes(); int names = r.I32(); if (names < 0 || names > 50) throw new InvalidDataException(); while (names-- > 0) r.Bytes(); } }
                catch (InvalidDataException) { continue; }
                if (Needed.All(d.ContainsKey)) found.Add(d);
            }
            if (found.Count != 1) throw new InvalidDataException("iCUE ha cambiado lo que ofrece a otros programas");
            return found[0];
        }

        Given Sample()
        {
            var now = DateTime.UtcNow;
            Discover(now);
            var ids = known.Keys.ToList(); var ans = Ask(ids.SelectMany(i => new[] { new[] { Alive, i }, new[] { Value, i } }).ToList());
            for (int i = 0; i < ids.Count; i++)
            {
                object on = ans[2 * i]; double? v = Programs.Number(ans[2 * i + 1]); if (!(on is bool) || !(bool)on || v == null) continue;
                string u = known[ids[i]].Unit; if (u != null && u.Trim().EndsWith("F")) v = (v - 32) * 5 / 9;
                last[ids[i]] = new KeyValuePair<DateTime, double>(now, v.Value);
            }
            return Sort(known.Values.ToList(), id => { KeyValuePair<DateTime, double> k; return last.TryGetValue(id, out k) && (now - k.Key).TotalSeconds < 60 ? k.Value : (double?)null; });
        }

        /// <summary>iCUE enseña los módulos de memoria por turnos: uno que falta de la lista se conserva un rato y se le sigue preguntando.</summary>
        void Discover(DateTime now)
        {
            var got = Ask(new List<string[]> { new[] { List } })[0]; var ids = (got as IEnumerable<object> ?? new object[0]).Select(o => o as string).Where(s => !string.IsNullOrEmpty(s)).Distinct().Take(1000).ToList();
            foreach (string id in ids) seen[id] = now;
            foreach (string id in known.Keys.Where(k => (now - seen[k]).TotalMinutes > 5).ToList()) { known.Remove(id); last.Remove(id); seen.Remove(id); }
            var fresh = ids.Where(i => !known.ContainsKey(i)).ToList(); var ans = Ask(fresh.SelectMany(i => new[] { Device, Type, Kind, Title, Unit }.Select(m => new[] { m, i })).ToList());
            for (int i = 0; i < fresh.Count; i++) { Func<int, string> s = n => ans[5 * i + n] as string ?? ""; if (s(0) != "") known[fresh[i]] = new CueSensor { Id = fresh[i], Device = s(0), Type = s(1), Kind = s(2), Name = s(3), Unit = s(4) }; }
        }

        const string RamName = @"VENGEANCE|DOMINATOR|\bDDR[345]\b|\bDIMM\b|^CM[A-Z]\w?\d+GX", RamKind = "^(voltage-vdd|voltage-vddq|voltage-vpp|total-power-draw)$";
        const string Cooling = @"^(iCUE )?H\d{2,3}|HYDRO|NAUTILUS|TITAN|ELITE.*(LCD|CAPELLIX)|iCUE LINK|COMMANDER|LIGHTING NODE|\b(QX|RX|LX|SP|AF|LL|ML)\d{3}|\bX[DC]\d";

        /// <summary>De quién es cada sensor. Los de la gráfica ya se leen.</summary>
        internal static Given Sort(List<CueSensor> all, Func<string, double?> value)
        {
            var g = new Given(); var cool = CultureInfo.InvariantCulture; Func<string, double> order = s => Programs.Number(Regex.Match(s ?? "", @"\d+$").Value) ?? 0;
            foreach (var dev in all.GroupBy(s => s.Device).OrderBy(d => Regex.IsMatch(d.Key, "^CM[A-Z]", RegexOptions.IgnoreCase) ? 1 : 0).ThenBy(d => d.Key, StringComparer.Ordinal))
            {
                string name = dev.Key; Func<string, double?> kind = k => dev.Where(s => s.Kind == k).Select(s => value(s.Id)).FirstOrDefault(v => v.HasValue), type = k => dev.Where(s => s.Type == k).Select(s => value(s.Id)).FirstOrDefault(v => v.HasValue);
                var temps = dev.Where(s => s.Type == "temperature").OrderBy(s => order(s.Name)).ThenBy(s => s.Id, StringComparer.Ordinal).Select(s => new { s, v = value(s.Id) }).Where(x => Programs.Warm(x.v)).ToList();
                g.All.AddRange(dev.Select(s => name + " | " + s.Type + " | " + s.Kind + " | " + s.Name + " | " + s.Unit).OrderBy(s => s, StringComparer.Ordinal));
                if (dev.Any(s => s.Kind == "power-out" || s.Kind == "power-in" || s.Type == "efficiency"))
                {
                    double? o = kind("power-out"), i = kind("power-in"), eff = type("efficiency"); var t = Hubs.Types.FirstOrDefault(x => x.Kind == "psu" && Programs.Has(name, x.Name.Substring(8)));
                    if (o == null) { var rails = new[] { "power-12", "power-5", "power-3-3" }.Select(kind).ToList(); if (rails[0] > 0) o = rails.Sum(r => r ?? 0); }
                    if (o > 0 || temps.Count > 0) g.Psus.Add(new PsuReading { Name = t == null ? "Corsair " + name : t.Name, Max = t == null ? 0 : t.Watts, Tier = t == null ? null : t.Tier, Watts = o > 0 ? o : null, In = i > 0 ? i : null, Eff = eff > 30 && eff <= 100 ? eff : null, Temp = temps.Count > 0 ? temps[0].v : null, Rpm = type("fan") });
                }
                else if (Programs.Has(name, RamName) || dev.Any(s => Programs.Has(s.Kind, RamKind)))
                {
                    foreach (var x in temps) g.Ram.Add(new TempReading { Id = x.s.Id, Name = name + " (#" + g.Ram.Count + ")", Value = x.v.Value });
                    double? hz = type("dram-frequency"); var t = new[] { "cas-latency", "ras-to-cas-delay", "ras-precharge", "cycle-time" }.Select(type).ToList();
                    string s1 = hz > 100 ? Math.Round(hz.Value).ToString(cool) + " MHz" : "", s2 = t.All(v => v > 0) ? string.Join("-", t.Select(v => Math.Round(v.Value).ToString(cool))) : "";
                    if (g.RamTimings == null && s1 + s2 != "") g.RamTimings = (s1 + (s1 != "" && s2 != "" ? ", " : "") + s2);
                    var volts = new[] { "voltage-vdd", "voltage-vddq", "voltage-vpp" }.Select(kind).ToList(); if (g.RamVolts == null && volts[0] > 0) g.RamVolts = string.Join(" / ", volts.Where(v => v > 0).Select(v => v.Value.ToString("0.00", cool)));
                    foreach (var w in dev.Where(s => s.Kind == "total-power-draw").Select(s => value(s.Id)).Where(v => v > 0 && v < 60)) g.RamWatts = (g.RamWatts ?? 0) + w;
                }
                else if (Programs.Has(name, Cooling))
                {
                    int n = 0;
                    foreach (var f in dev.Where(s => s.Type == "fan" || s.Type == "pump").OrderBy(s => order(s.Name)))
                    {
                        double? rpm = value(f.Id); if (!(rpm >= 0 && rpm < 10000)) continue; bool pump = f.Type == "pump" || Programs.Has(f.Name, "pump|bomba") || Programs.Has(f.Kind, "pump"); if (!pump) n++;
                        g.Fans.Add(new FanReading { Id = "icue-" + Programs.Short(f.Id), Rpm = rpm.Value, Pump = pump, Hub = name, Name = pump ? L.T("Bomba") : Regex.IsMatch(f.Name, @"^(fan|ventilador)?\s*#?\d*$", RegexOptions.IgnoreCase) ? L.T("Ventilador") + " " + (order(f.Name) > 0 ? order(f.Name) : n) : f.Name });
                    }
                    bool wet = Programs.Has(name, @"^(iCUE )?H\d{2,3}|HYDRO|NAUTILUS|TITAN|ELITE.*(LCD|CAPELLIX)|\bX[DC]\d");
                    int p = 0; foreach (var x in temps) { bool liquid = Programs.Has(x.s.Name, "coolant|liquid|water|refrigerante|líquido") || wet && (temps.Count == 1 || x.s.Kind == "default"); if (!liquid) p++; g.Probes.Add(new TempReading { Id = "icue-" + Programs.Short(x.s.Id), Hub = name, Kind = "icue " + x.s.Id, Liquid = liquid, Name = liquid ? L.T("Líquido") : L.T("Sonda") + " " + p, Value = x.v.Value }); }
                }
                else if (Programs.Has(name, Programs.GpuName)) continue;
                else if (Programs.Has(name, Programs.CpuName)) { var whole = temps.FirstOrDefault(x => Programs.Has(x.s.Name + " " + x.s.Kind, "package|paquete|tctl|tdie")); Programs.Cpu(g, whole != null ? 3 : 2, whole != null ? whole.v : temps.Max(x => x.v)); }
                else
                {
                    // Lo que queda es la placa. Un disco también da temperatura, pero no ventiladores
                    var spin = dev.Where(s => s.Type == "fan" || s.Type == "pump").OrderBy(s => order(s.Name)).Select(s => new { s, v = value(s.Id) }).Where(x => x.v > 0 && x.v < 10000).ToList(); if (spin.Count == 0) continue;
                    foreach (var x in spin) g.BoardFans.Add(new FanReading { Id = "icue-" + Programs.Short(x.s.Id), Name = x.s.Name ?? L.T("Ventilador"), Rpm = x.v.Value, Pump = x.s.Type == "pump" || Programs.Has(x.s.Name, "pump|bomba|AIO") });
                    foreach (var x in temps) { if (Programs.Board(x.s.Name)) g.Board = x.v; else Programs.Cpu(g, Programs.CpuRank(x.s.Name), x.v); }
                }
            }
            return g;
        }

        // ---------- La conexión ----------
        List<object> Ask(List<string[]> all)
        {
            var res = new List<object>();
            for (int from = 0; from < all.Count; from += 32)      // por tandas, para no llenar la conexión en los dos sentidos
            {
                var part = all.Skip(from).Take(32).ToList(); var got = new object[part.Count]; var wait = new Dictionary<int, int>(); var packs = new List<Pack>();
                for (int i = 0; i < part.Count; i++)
                {
                    serial = serial % 2000000000 + 1; wait[serial] = i;
                    var p = new Pack(Invoke).Text(Obj).I32(0).I32(calls[part[i][0]]).I32(part[i].Length - 1); for (int n = 1; n < part[i].Length; n++) p.I32(10).Bool(false).Text(part[i][n]); packs.Add(p.I32(serial).I32(-1));
                }
                Send(packs.ToArray()); var until = DateTime.UtcNow.AddSeconds(3);
                while (wait.Count > 0)
                {
                    var r = new Unpack(Receive(until)); if (r.U16() != Reply || r.Text() != Obj) continue; int id = r.I32(), at;
                    if (wait.TryGetValue(id, out at)) { wait.Remove(id); got[at] = r.Variant(); }
                }
                res.AddRange(got);
            }
            return res;
        }
        /// <summary>No espera a que lo recoja: iCUE puede estar escribiendo a la vez, y los dos se quedarían esperando.</summary>
        void Send(params Pack[] p)
        {
            var b = p.SelectMany(x => x.Done()).ToArray();
            try { if (sending != null && !sending.Wait(2000)) throw new TimeoutException("iCUE no atiende"); } catch (AggregateException ex) { throw new IOException("iCUE ha cerrado la conexión", ex.InnerException); }
            sending = pipe.WriteAsync(b, 0, b.Length);
        }
        System.Threading.Tasks.Task sending;
        byte[] Receive(DateTime until) { int n = BitConverter.ToInt32(Take(4, until), 0); if (n < 2 || n > 4000000) throw new InvalidDataException("Mensaje de iCUE sin sentido"); return Take(n, until); }
        byte[] Take(int n, DateTime until)
        {
            var b = new byte[n]; int at = 0;
            while (at < n)
            {
                int left = (int)(until - DateTime.UtcNow).TotalMilliseconds; var t = pipe.ReadAsync(b, at, n - at);
                try { if (left <= 0 && !t.IsCompleted || !t.Wait(Math.Max(1, left))) throw new TimeoutException("iCUE no contesta"); } catch (AggregateException ex) { throw new IOException("iCUE ha cerrado la conexión", ex.InnerException); }
                if (t.Result == 0) throw new IOException("iCUE ha cerrado la conexión"); at += t.Result;
            }
            return b;
        }
        void Close() { if (pipe != null) try { pipe.Dispose(); } catch (Exception) { /* ya estaba cerrada */ } pipe = null; sending = null; }
        public void Dispose() { Close(); }

        /// <summary>Un mensaje que se manda, con el formato de Qt.</summary>
        internal sealed class Pack
        {
            readonly List<byte> b = new List<byte>(); public Pack(ushort kind) { b.AddRange(BitConverter.GetBytes(kind)); }
            public Pack I32(int v) { b.AddRange(BitConverter.GetBytes(v)); return this; }
            public Pack Bool(bool v) { b.Add((byte)(v ? 1 : 0)); return this; }
            public Pack Text(string s) { var t = Encoding.Unicode.GetBytes(s); I32(t.Length); b.AddRange(t); return this; }
            public Pack Raw(byte[] r) { b.AddRange(r); return this; }
            public byte[] Done() { return BitConverter.GetBytes(b.Count).Concat(b).ToArray(); }
        }
        /// <summary>Un mensaje que llega.</summary>
        internal sealed class Unpack
        {
            public readonly byte[] All; int at; public Unpack(byte[] b, int from = 0) { All = b; at = from; }
            int Skip(int n) { if (n < 0 || n > All.Length - at) throw new InvalidDataException("Mensaje de iCUE cortado"); int a = at; at += n; return a; }
            public ushort U16() { return BitConverter.ToUInt16(All, Skip(2)); }
            public int I32() { return BitConverter.ToInt32(All, Skip(4)); }
            public string Text() { int n = I32(); return n == -1 ? null : Encoding.Unicode.GetString(All, Skip(n), n); }
            public string Bytes() { int n = I32(); return n == -1 ? "" : Encoding.UTF8.GetString(All, Skip(n), n); }
            public object Variant(int deep = 0)
            {
                if (deep > 16) throw new InvalidDataException("Mensaje de iCUE con demasiados niveles");
                int type = I32(); bool none = All[Skip(1)] != 0; if (type >= 65536) Bytes();
                switch (type)
                {
                    case 1: return All[Skip(1)] != 0; case 2: return I32(); case 3: return (uint)I32(); case 4: case 5: return BitConverter.ToInt64(All, Skip(8)); case 6: case 38: return BitConverter.ToDouble(All, Skip(8));
                    case 10: { string s = Text(); return none ? null : s; }
                    case 11: { int n = I32(); var l = new List<object>(); while (n-- > 0) l.Add(Text()); return l; }
                    case 9: { int n = I32(); var l = new List<object>(); while (n-- > 0) l.Add(Variant(deep + 1)); return l; }
                    case 12: return Bytes(); default: return null;
                }
            }
        }
    }

    // ---------- L-Connect ----------

    /// <summary>L-Connect 3 atiende a su propia ventana por una web local. Aquí solo se usan sus consultas.</summary>
    internal sealed class LConnectGiver : IGiver
    {
        public string Name { get { return "L-Connect"; } }
        internal static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Lian-Li", "L-Connect 3");
        internal static Func<List<KeyValuePair<int, string>>> Devices = () => HidInfo.All().Where(d => d.Vid == 0x0416 || d.Vid == 0x0cf2).Select(d => new KeyValuePair<int, string>(d.Pid, d.Path)).OrderBy(d => d.Value, StringComparer.OrdinalIgnoreCase).ToList();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 2000000 };
        int port = 11021; DateTime looked = DateTime.MinValue; List<KeyValuePair<int, string>> hubs = new List<KeyValuePair<int, string>>(); readonly HashSet<string> mute = new HashSet<string>(); HashSet<string> package = new HashSet<string>();

        Dictionary<string, object> Get(string query)
        {
            var r = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/?" + query); r.Host = "localhost:" + port; r.Method = "POST"; r.ContentType = "application/json;charset=UTF-8"; r.ContentLength = 0; r.Proxy = null; r.AllowAutoRedirect = false; r.Timeout = r.ReadWriteTimeout = 1500; r.KeepAlive = false;
            using (var a = (HttpWebResponse)r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8))
            {
                var b = new char[2000000]; int n = s.ReadBlock(b, 0, b.Length);
                try { return json.DeserializeObject(new string(b, 0, n)) as Dictionary<string, object>; } catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException) { return null; }
            }
        }
        static object At(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o : null; }

        public Given Read()
        {
            if (!Directory.Exists(Dir)) return null;
            if ((DateTime.UtcNow - looked).TotalSeconds > 60)
            {
                port = 11021; string f = Path.Combine(Dir, "settings", "common");
                try { if (File.Exists(f)) { var p = Programs.Number(At(json.DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>, "ServicePort")); if (p > 0 && p < 65536) port = (int)p; } } catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is InvalidOperationException || ex is UnauthorizedAccessException) { /* se queda el de siempre */ }
            }
            Dictionary<string, object> res;
            try { res = Get("action=SystemResource"); } catch (WebException) { return null; }      // está instalado, pero cerrado
            if ((DateTime.UtcNow - looked).TotalSeconds > 60) { looked = DateTime.UtcNow; hubs = Devices(); mute.Clear(); package = Selected(); }
            var g = new Given(); double? v;
            if (res != null) foreach (var k in res) if (Programs.Number(k.Value).HasValue) g.All.Add(k.Key);
            v = Programs.Number(At(res, "CPUTemperature")); if (package.Contains("CPUTemperature") && Programs.Warm(v)) g.CpuTemp = v;
            v = Programs.Number(At(res, "CPUPower")); if (package.Contains("CPUPower") && v > 0 && v < 1000) g.CpuWatts = v;
            var board = At(res, "FanSpeeds") as Dictionary<string, object>;
            if (board != null) foreach (var k in board) { v = Programs.Number(k.Value); g.All.Add("FanSpeeds | " + k.Key); if (v > 0 && v < 10000) g.BoardFans.Add(new FanReading { Id = "lcb-" + Programs.Short(k.Key), Name = k.Key, Rpm = v.Value }); }
            var count = new Dictionary<int, int>();
            foreach (var h in hubs)
            {
                if (mute.Contains(h.Value)) continue; Dictionary<string, object> d = null;
                try { d = Get("action=Device&type=FanGroupStatus&devicePath=" + Uri.EscapeDataString(Convert.ToBase64String(Encoding.ASCII.GetBytes(h.Value.ToLowerInvariant())))); } catch (WebException) { /* no es de esos */ }
                var fans = Groups(h.Key, d); if (fans == null) { mute.Add(h.Value); continue; }      // se vuelve a probar al minuto
                int n; count.TryGetValue(h.Key, out n); count[h.Key] = n + 1; var t = Hubs.Types.FirstOrDefault(x => x.Program == "L-Connect" && x.Pids.Contains(h.Key));
                foreach (var f in fans) { f.Id = "h" + h.Key.ToString("x4") + "-" + n + "-" + f.Id; f.Hub = (t == null ? "Lian Li" : t.Name) + (n > 0 ? " " + (n + 1) : ""); g.All.Add(f.Hub + " | " + f.Name); g.Fans.Add(f); }
            }
            return g;
        }

        /// <summary>De las que se pueden elegir en L-Connect, las que son de todo el procesador.</summary>
        HashSet<string> Selected()
        {
            var ok = new HashSet<string>(); Dictionary<string, object> s = null; try { s = Get("action=GetSensorSettingInfo"); } catch (WebException) { /* no lo dice */ }
            foreach (string k in new[] { "CPUPower", "CPUTemperature" }) { var one = At(s, k) as Dictionary<string, object>; var names = At(one, "Sensors") as Dictionary<string, object>; string id = Convert.ToString(At(one, "SelectedId")); if (names != null && Programs.Has(At(names, id) as string, "^CPU Package")) ok.Add(k); }
            return ok;
        }

        /// <summary>Una lista de vueltas por conector, y cuántos ventiladores hay en cada uno. El mismo número que en la lectura directa, para no perder los nombres.</summary>
        internal static List<FanReading> Groups(int pid, Dictionary<string, object> d)
        {
            var speeds = At(d, "FanSpeeds") as object[]; var counts = At(d, "ActualTotalQuantities") as object[]; if (speeds == null || counts == null) return null;
            var l = new List<FanReading>();
            for (int p = 0; p < speeds.Length && p < counts.Length && p < 16; p++)
            {
                var row = speeds[p] as object[]; double? n = Programs.Number(counts[p]); if (row == null || n == null) continue;
                for (int i = 0; i < row.Length && i < n && i < 16; i++) { double? v = Programs.Number(row[i]); if (v >= 0 && v < 10000) l.Add(new FanReading { Id = (p * 16 + i).ToString(), Rpm = v.Value, Name = L.T("Puerto") + " " + (p + 1) + ", " + (i + 1) }); }
            }
            return l;
        }
        public void Dispose() { }
    }

    // ---------- Armoury Crate ----------

    /// <summary>El servicio de sensores que instala Armoury Crate. Da lo que mide la placa, también lo que no pasa por su chip de siempre: VRM, chipset y RAM.</summary>
    internal sealed class AsusGiver : IGiver
    {
        public string Name { get { return "Armoury Crate"; } }
        static readonly Guid Monitor = new Guid("2627F8BE-4482-4081-BC62-8A12CA24BDF8");
        object root; internal static Func<bool> Ready = () => Program.IsAdmin && Process.GetProcessesByName("atkexComSvc").Select(p => { p.Dispose(); return true; }).Any();
        internal static Func<object> Create = () => Activator.CreateInstance(System.Type.GetTypeFromCLSID(Monitor, true));
        internal static object Do(object o, string name, BindingFlags how, params object[] a) { try { return o.GetType().InvokeMember(name, how, null, o, a, CultureInfo.InvariantCulture); } catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; } }
        internal static object Get(object o, string name, params object[] a) { return Do(o, name, BindingFlags.GetProperty | BindingFlags.InvokeMethod, a); }
        internal static void Free(object o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }

        public Given Read()
        {
            if (!Ready()) { Dispose(); return null; }
            object list = null;
            try
            {
                if (root == null) root = Create();
                if (Convert.ToInt32(Do(root, "Refresh", BindingFlags.InvokeMethod)) != 0) throw new InvalidOperationException("El servicio de ASUS no da las lecturas");
                list = Get(root, "Sensors"); int n = Math.Min(200, Convert.ToInt32(Get(list, "Count"))); var all = new List<KeyValuePair<uint, KeyValuePair<string, double>>>();
                for (int i = 0; i < n; i++) { object s = Get(list, "Item", i); try { all.Add(new KeyValuePair<uint, KeyValuePair<string, double>>(Convert.ToUInt32(Get(s, "id")), new KeyValuePair<string, double>(Convert.ToString(Get(s, "name")), Convert.ToDouble(Get(s, "current"))))); } finally { Free(s); } }
                return Sort(all);
            }
            catch { Dispose(); throw; }
            finally { Free(list); }
        }

        /// <summary>El principio del número dice qué mide: 0x0603, décimas de grado; 0x0604, vueltas. Un conector vacío da un número disparatado.</summary>
        internal static Given Sort(List<KeyValuePair<uint, KeyValuePair<string, double>>> all)
        {
            var g = new Given();
            foreach (var k in all)
            {
                string name = k.Value.Key; double v = k.Value.Value; string id = "asus-" + k.Key.ToString("x8"); g.All.Add("0x" + k.Key.ToString("x8") + " | " + name);
                if (k.Key >> 16 == 0x0603)
                {
                    v /= 10; if (!Programs.Warm(v)) continue;
                    if (Programs.Has(name, "DRAM|DIMM")) g.Ram.Add(new TempReading { Id = id, Name = "", Value = v });
                    else if (name == "Motherboard") g.Board = v; else if (name == "CPU Package") g.CpuTemp = v;
                    else { var p = Programs.Part(id, name, v); if (p != null) g.Probes.Add(p); }
                }
                else if (k.Key >> 16 == 0x0604 && v > 0 && v < 10000) g.BoardFans.Add(new FanReading { Id = id, Old = FanNames.Old(name), Name = name, Rpm = v, Pump = Programs.Has(name, "pump") });
            }
            return g;
        }
        public void Dispose() { Free(root); root = null; }
    }

    // ---------- HWiNFO y AIDA64 ----------

    /// <summary>Un programa que deja sus lecturas en una memoria compartida, si se activa en sus ajustes.</summary>
    internal static class Shared
    {
        internal static byte[] Read(string name, int max)
        {
            try { using (var m = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read)) using (var s = m.CreateViewStream(0, 0, MemoryMappedFileAccess.Read)) { var b = new byte[(int)Math.Min(max, s.Length)]; int at = 0, n; while (at < b.Length && (n = s.Read(b, at, b.Length - at)) > 0) at += n; return b; } }
            catch (FileNotFoundException) { return null; }
        }
        internal static void Sort(Given g, string prefix, string group, string name, double v)
        {
            if (!Programs.Warm(v)) return; string id = prefix + Programs.Short(group + "|" + name);
            Programs.Cpu(g, Programs.CpuRank(name), v); if (g.Board == null && Programs.Board(name)) g.Board = v;
            if (Programs.Has(group + " " + name, @"\bDIMM|SPD Hub|DDR[45]")) g.Ram.Add(new TempReading { Id = id, Name = group != "" ? group : name, Value = v });
            else { var p = Programs.Part(id, name, v); if (p != null) g.Probes.Add(p); }
        }
    }

    internal sealed class HwInfoGiver : IGiver
    {
        public string Name { get { return "HWiNFO"; } }
        internal static string Map = @"Global\HWiNFO_SENS_SM2";
        long stamp; DateTime moved;
        public Given Read()
        {
            var b = Shared.Read(Map, 8000000); if (b == null || b.Length < 44 || BitConverter.ToUInt32(b, 0) != 0x53695748) return null;      // «HWiS»; al cerrarse pone «DEAD»
            long t = BitConverter.ToInt64(b, 12); if (t != stamp) { stamp = t; moved = DateTime.UtcNow; } else if ((DateTime.UtcNow - moved).TotalSeconds > 60) return null;      // la versión gratuita la para a las 12 horas
            return Sort(b);
        }
        internal static Given Sort(byte[] b)
        {
            var g = new Given(); Func<int, long> u = at => BitConverter.ToUInt32(b, at); long s0 = u(20), sn = u(24), sc = u(28), r0 = u(32), rn = u(36), rc = u(40); var latin = Encoding.GetEncoding(1252);
            Func<long, string> text = at => { int n = 0; while (n < 128 && b[at + n] != 0) n++; return latin.GetString(b, (int)at, n); };
            if (sn < 264 || rn < 316 || sc > 2000 || rc > 20000 || s0 + sn * sc > b.Length || r0 + rn * rc > b.Length) throw new InvalidDataException("HWiNFO usa otro formato");
            for (long i = 0; i < rc; i++)
            {
                long at = r0 + rn * i; long type = u((int)at), of = u((int)at + 4); string group = of < sc ? text(s0 + sn * of + 8) : "", name = text(at + 12), unit = latin.GetString(b, (int)at + 268, 16).Split('\0')[0]; double v = BitConverter.ToDouble(b, (int)at + 284);
                // Los ventiladores, solo los del chip de la placa: los de la gráfica y los de un concentrador ya se leen
                if (type == 3 && v > 0 && v < 10000 && Programs.Has(group, @"\((Nuvoton|ITE|Fintek|Winbond|[\w ]*\bEC\b)")) { g.All.Add(group + " | " + name); g.BoardFans.Add(new FanReading { Id = "hwi-" + Programs.Short(group + "|" + name), Name = name, Rpm = v, Pump = Programs.Has(name, "pump|AIO") }); }
                if (type == 5 && name == "CPU Package Power" && v > 0 && v < 1000) g.CpuWatts = v;
                if (type != 1) continue; g.All.Add((Programs.Has(group, @"^(S\.M\.A\.R\.T\.|Drive)\s*:") ? Regex.Replace(group, @"\s*\([^()]*\)?\s*$", "") : group) + " | " + name);      // en los discos, el paréntesis final es su número de serie
                if (unit.EndsWith("F")) v = (v - 32) * 5 / 9; Shared.Sort(g, "hwi-", Regex.Replace(group, @"^.*?: ", ""), name, v);
            }
            // Cada módulo puede dar varias: la medida es la primera; las demás, límites o la de su alimentación
            g.Ram = g.Ram.GroupBy(t => t.Name).Select(x => x.First()).ToList(); return g;
        }
        public void Dispose() { }
    }

    internal sealed class AidaGiver : IGiver
    {
        public string Name { get { return "AIDA64"; } }
        internal static string Map = "AIDA64_SensorValues";
        public Given Read() { var b = Shared.Read(Map, 1000000); if (b == null || b.Length == 0 || b[0] == 0) return null; int n = Array.IndexOf(b, (byte)0); return Sort(Encoding.GetEncoding(1252).GetString(b, 0, n < 0 ? b.Length : n)); }
        internal static Given Sort(string xml)
        {
            var g = new Given(); var all = XElement.Parse("<a>" + Regex.Replace(xml, @"&(?!(amp|lt|gt|quot|apos|#\d+);)", "&amp;") + "</a>");
            foreach (var e in all.Elements("fan"))
            {
                string id = (string)e.Element("id") ?? "", name = (string)e.Element("label") ?? id; double? v = Programs.Number((string)e.Element("value")); g.All.Add(id + " | " + name);
                if (v > 0 && v < 10000 && !Programs.Has(id, "^F(GPU|PSU)")) g.BoardFans.Add(new FanReading { Id = "aida-" + Programs.Short(id), Name = name, Rpm = v.Value, Pump = Programs.Has(id + " " + name, "pump|AIO") });
            }
            foreach (var e in all.Elements("temp"))
            {
                string id = (string)e.Element("id") ?? "", name = (string)e.Element("label") ?? id; double? v = Programs.Number((string)e.Element("value")); g.All.Add(id + " | " + name);
                Programs.Cpu(g, id == "TCPUPKG" ? 3 : id == "TCPUDIO" ? 2 : id == "TCPU" ? 1 : 0, v); if (id == "TMOBO" && Programs.Warm(v)) g.Board = v;      // el nombre va en el idioma de AIDA64
                if (v.HasValue) Shared.Sort(g, "aida-", "", Regex.IsMatch(id, @"^TDIMM") ? "DIMM " + name : name, v.Value);
            }
            return g;
        }
        public void Dispose() { }
    }
}
