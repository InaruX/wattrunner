using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Wattrunner
{
    /// <summary>Un modelo de concentrador: cómo se llama, qué programa lo lleva y cómo contesta.</summary>
    internal sealed class HubType
    {
        public string Name, Program, Kind; public int Vid, Fans; public int[] Pids; public bool Pump;
        /// <summary>El primer número de cada pareja, en los Uni Fan.</summary>
        public int Offset = 1;
        /// <summary>Solo en las fuentes: su potencia y su certificación.</summary>
        public int Watts; public string Tier;
        /// <summary>Repite en la respuesta lo que se le ha preguntado: basta con escuchar, y preguntarle no confunde a su programa.</summary>
        public bool Echo { get { return Kind == "psu" || Kind == "tt" || Kind == "ryujin" || Kind == "aorus" || Kind == "tl" || Kind == "ga" || Kind == "kraken2" || Kind == "kraken3"; } }
    }

    /// <summary>La conexión con un aparato. Aparte, para poder probarlo sin tenerlo.</summary>
    internal interface IHubPort : IDisposable
    {
        /// <summary>El siguiente mensaje que mande el aparato, o null si no llega ninguno a tiempo.</summary>
        byte[] Read(int ms);
        void Write(byte[] data);
        /// <summary>Recoge el informe que el aparato tiene preparado. Con ask se le pide antes que lo prepare.</summary>
        byte[] Pull(byte[] ask, byte id, int length);
    }

    /// <summary>
    /// Lo que no pasa por la placa: concentradores de ventiladores, refrigeraciones líquidas y fuentes con USB. Lo que sus programas dan
    /// a otros se les pide en Programas.cs; aquí se lee del propio aparato, con una norma: nunca se le cambia nada, y con su programa abierto no se le manda nada.
    /// Entonces solo se escucha: Windows entrega cada respuesta del aparato a todos los que lo tienen abierto.
    /// </summary>
    internal sealed class Hubs : IDisposable
    {
        internal sealed class Found { public HubType Type; public string Id, Path; public Func<IHubPort> Open; }
        internal sealed class Status { public string Name, Program, State; }

        const string Corsair = "iCUE", LianLi = "L-Connect", Cam = "NZXT CAM", Tt = "TT RGB Plus", Asus = "Armoury Crate", Giga = "Gigabyte Control Center";
        static HubType Psu(int pid, string model, int watts, string tier) { return new HubType { Vid = 0x1b1c, Pids = new[] { pid }, Name = "Corsair " + model, Program = Corsair, Kind = "psu", Watts = watts, Tier = tier }; }
        static HubType Seasonic(int pid, string model, int watts) { return new HubType { Vid = 0x7793, Pids = new[] { pid }, Name = "NZXT " + model, Program = Cam, Kind = "npsu", Watts = watts, Tier = "gold" }; }
        internal static readonly HubType[] Types =
        {
            Psu(0x1c03, "HX550i", 550, "platinum"), Psu(0x1c04, "HX650i", 650, "platinum"), Psu(0x1c05, "HX750i", 750, "platinum"), Psu(0x1c06, "HX850i", 850, "platinum"),
            Psu(0x1c07, "HX1000i", 1000, "platinum"), Psu(0x1c1e, "HX1000i", 1000, "platinum"), Psu(0x1c08, "HX1200i", 1200, "platinum"), Psu(0x1c23, "HX1200i", 1200, "platinum"),
            Psu(0x1c27, "HX1200i", 1200, "platinum"), Psu(0x1c1f, "HX1500i", 1500, "platinum"),
            Psu(0x1c09, "RM550i", 550, "gold"), Psu(0x1c0a, "RM650i", 650, "gold"), Psu(0x1c0b, "RM750i", 750, "gold"), Psu(0x1c0c, "RM850i", 850, "gold"), Psu(0x1c0d, "RM1000i", 1000, "gold"),
            new HubType { Vid = 0x1e71, Pids = new[] { 0x170e }, Name = "NZXT Kraken X", Program = Cam, Kind = "kraken2" },
            new HubType { Vid = 0x1e71, Pids = new[] { 0x2007, 0x2014 }, Name = "NZXT Kraken X", Program = Cam, Kind = "kraken3" },
            new HubType { Vid = 0x1e71, Pids = new[] { 0x3008 }, Name = "NZXT Kraken Z", Program = Cam, Kind = "kraken3", Fans = 1 },
            new HubType { Vid = 0x1e71, Pids = new[] { 0x300c, 0x300e, 0x3012 }, Name = "NZXT Kraken", Program = Cam, Kind = "kraken3", Fans = 1 },
            Seasonic(0x5911, "E500", 500), Seasonic(0x5912, "E650", 650), Seasonic(0x2500, "E850", 850),
            new HubType { Vid = 0x264a, Pids = new[] { 0x1f41, 0x1fa5, 0x2135, 0x2260, 0x232b }.SelectMany(p => Enumerable.Range(p, 16)).ToArray(), Name = "Thermaltake Riing", Program = Tt, Kind = "tt" },
            new HubType { Vid = 0x0b05, Pids = new[] { 0x1988 }, Name = "ASUS Ryujin II", Program = Asus, Kind = "ryujin", Offset = 3, Fans = 4 },
            new HubType { Vid = 0x0b05, Pids = new[] { 0x1bcb, 0x1aa2, 0x1ade, 0x1ada }, Name = "ASUS Ryujin III", Program = Asus, Kind = "ryujin", Offset = 5 },
            new HubType { Vid = 0x1044, Pids = new[] { 0x7a4d }, Name = "Gigabyte Aorus Waterforce", Program = Giga, Kind = "aorus" },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c10, 0x1d00 }, Name = "Commander Pro", Program = Corsair, Kind = "pro" },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c2a }, Name = "Commander Core XT", Program = Corsair, Kind = "core" },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c56 }, Name = "Commander Duo", Program = Corsair, Kind = "core" },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c1c, 0x0c32 }, Name = "Commander Core", Program = Corsair, Kind = "core", Pump = true },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c3f }, Name = "iCUE LINK", Program = Corsair, Kind = "link" },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c17, 0x0c18, 0x0c19, 0x0c20, 0x0c21, 0x0c29, 0x0c2d, 0x0c2e, 0x0c30, 0x0c34, 0x0c35, 0x0c36, 0x0c40 }, Name = "Corsair Hydro", Program = Corsair, Kind = "hydro", Fans = 2 },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c22, 0x0c2f, 0x0c37, 0x0c41 }, Name = "Corsair Hydro", Program = Corsair, Kind = "hydro", Fans = 3 },
            new HubType { Vid = 0x0cf2, Pids = new[] { 0xa100, 0xa101, 0xa102, 0x5254, 0xa106 }, Name = "Lian Li Uni Fan", Program = LianLi, Kind = "uni", Offset = 1 },
            new HubType { Vid = 0x0cf2, Pids = new[] { 0xa103, 0xa104, 0xa105 }, Name = "Lian Li Uni Fan V2", Program = LianLi, Kind = "uni", Offset = 2 },
            new HubType { Vid = 0x0416, Pids = new[] { 0x7372 }, Name = "Lian Li Uni Fan TL", Program = LianLi, Kind = "tl" },
            new HubType { Vid = 0x0416, Pids = new[] { 0x7371, 0x7373, 0x7391, 0x7395 }, Name = "Lian Li Galahad II", Program = LianLi, Kind = "ga" },
            new HubType { Vid = 0x0416, Pids = new[] { 0x7398, 0x7399, 0x739a }, Name = "Lian Li HydroShift", Program = LianLi, Kind = "ga" },
        };
        /// <summary>Los que se reconocen pero no se pueden leer: su programa los abre para él solo o no se conoce cómo contestan.</summary>
        static readonly HubType[] Closed =
        {
            new HubType { Vid = 0x1e71, Pids = new[] { 0x1711 }, Name = "NZXT Grid+ V3", Program = Cam },
            new HubType { Vid = 0x0c70, Pids = new[] { 0xf00e, 0xf0b6, 0xf003, 0xf00d, 0xf00b, 0xf011, 0xf00a, 0xf010, 0xf012 }, Name = "Aqua Computer", Program = "aquasuite" },
            new HubType { Vid = 0x0db0, Pids = new[] { 0x6a04, 0x6a05, 0x6a11, 0x6a10, 0x6a15, 0x6a16, 0x56d4 }, Name = "MSI", Program = "MSI Center" },
            new HubType { Vid = 0x1462, Pids = new[] { 0x6a05 }, Name = "MSI", Program = "MSI Center" },
            new HubType { Vid = 0x0416, Pids = new[] { 0x8040 }, Name = "Lian Li L-Wireless", Program = LianLi },
            new HubType { Vid = 0x1a86, Pids = new[] { 0xe304 }, Name = "Lian Li L-Wireless", Program = LianLi },
            new HubType { Vid = 0x43a8, Pids = new[] { 0x0101, 0x0102, 0x0104, 0x0105 }, Name = "Lian Li Uni Fan Flex", Program = LianLi },
            new HubType { Vid = 0x0cf2, Pids = new[] { 0x7750 }, Name = "Lian Li Uni Hub", Program = LianLi },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x0c02, 0x0c03, 0x0c04, 0x0c07, 0x0c08, 0x0c09, 0x0c0a, 0x0c12, 0x0c13, 0x0c15, 0x0c16 }, Name = "Corsair Hydro", Program = Corsair },
            new HubType { Vid = 0x1b1c, Pids = new[] { 0x1c00, 0x1c02, 0x1c0e, 0x1c0f, 0x1c10, 0x1c11 }, Name = "Corsair AXi", Program = Corsair },
        };
        /// <summary>Qué hay conectado a cada iCUE LINK. iCUE solo lo pregunta al arrancar, así que se recuerda.</summary>
        internal static Func<Dictionary<string, Dictionary<string, int>>> Load = () => SafeFile.Read<Dictionary<string, Dictionary<string, int>>>(LinkFile);
        internal static Action<Dictionary<string, Dictionary<string, int>>> Save = d => { if (!Program.Testing) SafeFile.Write(LinkFile, d); };
        static string LinkFile { get { return Path.Combine(Config.DataDir, "concentradores.json"); } }
        Dictionary<string, Dictionary<string, int>> links;
        Dictionary<int, int> Recall(string id) { lock (linkGate) { if (links == null) links = Load() ?? new Dictionary<string, Dictionary<string, int>>(); Dictionary<string, int> l; int n; return links.TryGetValue(id, out l) && l != null ? l.Where(k => int.TryParse(k.Key, out n)).ToDictionary(k => int.Parse(k.Key), k => k.Value) : new Dictionary<int, int>(); } }
        void Remember(string id, Dictionary<int, int> models) { lock (linkGate) { links[id] = models.ToDictionary(k => k.Key.ToString(), k => k.Value); Save(links); } }
        readonly object linkGate = new object();

        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly object gate = new object();
        readonly Dictionary<string, Hub> hubs = new Dictionary<string, Hub>();
        List<Status> closed = new List<Status>();
        readonly Thread thread;
        volatile string mode;

        public Hubs(string how) { mode = how; thread = new Thread(Loop) { IsBackground = true, Name = "Concentradores" }; thread.Start(); }
        /// <summary>«auto», «siempre» (pregunta aunque su programa esté abierto) o «no».</summary>
        public string Mode { get { return mode; } set { mode = value; } }

        internal static Func<List<Found>> Find = FindReal;
        internal static Func<List<string>> Plugged = PluggedReal;
        internal static int Pace = 1000;

        static List<Found> FindReal()
        {
            var l = new List<Found>();
            foreach (var g in HidInfo.All().Where(d => TypeOf(d.Vid, d.Pid) != null).GroupBy(d => d.Vid << 16 | d.Pid))
            {
                int n = 0;
                foreach (var d in g.OrderBy(d => d.Path, StringComparer.OrdinalIgnoreCase))
                {
                    var t = TypeOf(d.Vid, d.Pid); var dev = d;
                    if (d.Out == 0 && d.Feature == 0 || d.In < 16) continue;      // las teclas y demás del mismo aparato
                    l.Add(new Found { Type = t, Path = d.Path, Id = "h" + d.Pid.ToString("x4") + "-" + n++, Open = () => new HidPort(dev) });
                }
            }
            return l;
        }
        internal static bool IsPsu(string name) { return Types.Any(t => t.Name == name && t.Watts > 0) || name == "Corsair AXi"; }
        internal static HubType TypeOf(int vid, int pid) { return Types.FirstOrDefault(t => t.Vid == vid && t.Pids.Contains(pid)); }

        static List<string> PluggedReal()
        {
            var l = new List<string>();
            using (var s = new ManagementObjectSearcher(@"root\cimv2", @"SELECT DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE 'USB%'"))
                foreach (ManagementObject o in s.Get()) using (o) l.Add(Convert.ToString(o["DeviceID"]));
            return l;
        }
        internal static List<Status> CantRead(List<string> plugged)
        {
            return Closed.Where(t => t.Pids.Any(p => plugged.Any(x => x.IndexOf("VID_" + t.Vid.ToString("X4") + "&PID_" + p.ToString("X4"), StringComparison.OrdinalIgnoreCase) >= 0)))
                .Select(t => new Status { Name = t.Name, Program = t.Program, State = "no" }).GroupBy(s => s.Name).Select(g => g.First()).ToList();
        }

        void Loop()
        {
            int turn = 0;
            do
            {
                try
                {
                    if (mode == "no") { Clear(); turn = 0; continue; }
                    var now = Find(); var gone = new List<Hub>();
                    lock (gate)
                    {
                        foreach (var k in hubs.Keys.Where(k => !now.Any(f => f.Path == k)).ToList()) { gone.Add(hubs[k]); hubs.Remove(k); }
                        foreach (var f in now) if (!hubs.ContainsKey(f.Path)) hubs[f.Path] = new Hub(f, this);
                    }
                    foreach (var h in gone) h.Dispose();
                    if (turn++ % 30 == 0) { var l = CantRead(Plugged()); lock (gate) closed = l; }
                }
                catch (Exception ex) { Log.Write("Concentradores de ventiladores", ex); }
            } while (!stop.WaitOne(10 * Pace));
            Clear();
        }
        void Clear() { List<Hub> all; lock (gate) { all = hubs.Values.ToList(); hubs.Clear(); closed = new List<Status>(); } foreach (var h in all) h.Dispose(); }

        /// <summary>Lo último que se sabe de cada ventilador y de los concentradores que no dan nada.</summary>
        public void Read(HardwareState st, Config cfg)
        {
            lock (gate)
            {
                foreach (var g in hubs.Values.GroupBy(h => h.What.Type.Name))
                {
                    int n = 0, probes = 0, devices = 0; bool any = false, part = false; var t = g.First().What.Type;
                    foreach (var h in g.OrderBy(h => h.What.Id))
                    {
                        part |= h.Nameless;
                        var p = h.Psu(); if (p != null) { any = true; st.Psus.Add(new PsuReading { Name = t.Kind == "link" ? "Corsair HXi SHIFT" : t.Name, Watts = p.Watts, Temp = p.Temp, Rpm = p.Rpm, Max = t.Watts, Tier = t.Tier }); }
                        foreach (var x in h.Temps())
                        {
                            any = true; string id = h.What.Id + "-t" + x.Channel, name; if (!x.Liquid) probes++;
                            st.Probes.Add(new TempReading { Id = id, Value = x.Value, Liquid = x.Liquid, Hub = t.Name, Program = t.Program, Name = cfg.fanNames.TryGetValue(id, out name) ? name : x.Liquid ? L.T("Líquido") : L.T("Sonda") + " " + probes });
                        }
                        var fans = h.Fans(); if (fans.Count > 0) devices++;
                        foreach (var f in fans)
                        {
                            any = true; string id = h.What.Id + "-" + f.Channel; bool pump = cfg.pumpFan == "" ? f.Pump : cfg.pumpFan == id;
                            if (!f.Pump) n++;
                            string name, own = f.Name ?? (f.Pump ? L.T("Bomba") : PortName(t, f.Channel) ?? L.T("Ventilador") + " " + n);
                            st.Fans.Add(new FanReading { Id = id, Rpm = f.Rpm, Pump = pump, Program = t.Program, Hub = t.Name + (devices > 1 ? " " + devices : ""), Name = cfg.fanNames.TryGetValue(id, out name) ? name : own });
                        }
                    }
                    // Un aparato puede tener varias conexiones y contestar solo por una
                    st.Hubs.Add(new Status { Name = t.Name, Program = t.Program, State = any ? part ? "a medias" : "" : g.Select(h => h.State).FirstOrDefault(s => s != "callado") ?? "callado" });
                }
                foreach (var c in closed) if (!st.Hubs.Any(h => h.Name == c.Name)) st.Hubs.Add(new Status { Name = c.Name, Program = c.Program, State = c.State });
            }
        }

        // ---------- ¿Está abierto su programa? ----------
        static readonly object progGate = new object(); static DateTime progAt; static string[] running = new string[0];
        /// <summary>El número del conector, que es el que enseña su programa aunque haya huecos libres en medio.</summary>
        internal static string PortName(HubType t, int channel)
        {
            if (t.Kind == "pro" || t.Kind == "core") return L.T("Ventilador") + " " + (t.Pump ? channel : channel + 1);
            if (t.Kind == "uni") return L.T("Puerto") + " " + (channel + 1);
            return t.Kind == "tl" ? L.T("Puerto") + " " + (channel / 16 + 1) + ", " + (channel % 16 + 1) : null;
        }
        internal static Func<string[]> Names = () => { var all = Process.GetProcesses(); try { return all.Select(p => { try { return p.ProcessName; } catch (InvalidOperationException) { return ""; } }).ToArray(); } finally { foreach (var p in all) p.Dispose(); } };
        static readonly Dictionary<string, string[]> Apps = new Dictionary<string, string[]>
        {
            { LianLi, new[] { "L-Connect", "LConnect" } }, { Cam, new[] { "NZXT CAM" } }, { Tt, new[] { "TT RGB", "TTRGB", "Thermaltake" } }, { Asus, new[] { "ArmouryCrate", "ArmourySocket" } }, { Giga, new[] { "GigabyteControl" } },
        };
        /// <summary>FanControl y SignalRGB también los manejan: con ellos abiertos tampoco se manda nada.</summary>
        internal static bool Running(string program)
        {
            lock (progGate)
            {
                if (Math.Abs((DateTime.UtcNow - progAt).TotalMilliseconds) > 4 * Pace) { running = Names(); progAt = DateTime.UtcNow; }
                return running.Any(n => (program == Corsair || program == Giga && n.Length == 3 ? n.Equals(program == Giga ? "GCC" : "iCUE", StringComparison.OrdinalIgnoreCase) : Apps.ContainsKey(program) && Apps[program].Any(a => n.StartsWith(a, StringComparison.OrdinalIgnoreCase)))
                    || n.Equals("FanControl", StringComparison.OrdinalIgnoreCase) || n.StartsWith("SignalRgb", StringComparison.OrdinalIgnoreCase));
            }
        }

        public void Dispose() { stop.Set(); if (!thread.Join(4000)) return; stop.Dispose(); }

        // ---------- Un aparato ----------
        internal sealed class Hub : IDisposable
        {
            public readonly Found What; readonly Hubs owner; readonly Thread thread; readonly ManualResetEvent stop = new ManualResetEvent(false);
            readonly HubDecoder decoder; DateTime heard = DateTime.MinValue; readonly DateTime born = DateTime.UtcNow; volatile string state = "espera"; volatile bool quiet; bool told;
            public Hub(Found f, Hubs o) { What = f; owner = o; decoder = new HubDecoder(f.Type); if (f.Type.Kind == "link") decoder.Learn(o.Recall(f.Id)); thread = new Thread(Loop) { IsBackground = true, Name = f.Type.Name }; thread.Start(); }

            /// <summary>«espera», «cerrado» (hace falta su programa), «ocupado» (su programa está abierto y no se le puede preguntar) o «callado».</summary>
            public string State { get { return state != "" ? state : (DateTime.UtcNow - Max(heard, born)).TotalMilliseconds < 15 * Pace ? "espera" : quiet ? "ocupado" : "callado"; } }
            static DateTime Max(DateTime a, DateTime b) { return a > b ? a : b; }
            bool Fresh { get { return (DateTime.UtcNow - heard).TotalMilliseconds < 15 * Pace; } }
            public List<HubFan> Fans() { lock (decoder) return Fresh ? decoder.Fans() : new List<HubFan>(); }
            public List<HubTemp> Temps() { lock (decoder) return Fresh ? decoder.Temps() : new List<HubTemp>(); }
            public HubPsu Psu() { lock (decoder) return Fresh ? decoder.Psu() : null; }
            /// <summary>Un iCUE LINK que manda temperaturas sin que se sepa todavía de qué son.</summary>
            public bool Nameless { get { lock (decoder) return Fresh && decoder.Nameless; } }

            bool Heard(byte[] r)
            {
                if (r == null) return false; bool ok; Dictionary<int, int> learned;
                lock (decoder) { ok = decoder.Take(r); if (ok) heard = DateTime.UtcNow; learned = decoder.Learned(); }
                if (learned != null) try { owner.Remember(What.Id, learned); } catch (Exception ex) { Log.Write("Guardar lo conectado al concentrador", ex); }
                return ok;
            }

            void Loop()
            {
                IHubPort port = null;
                while (!stop.WaitOne(0))
                {
                    try
                    {
                        bool open = Running(What.Type.Program); string k = What.Type.Kind;
                        bool mustListen = k == "core" || k == "link" || k == "hydro";      // sin su programa habría que ponerlos en otro modo
                        bool ask = !open || owner.Mode == "siempre";
                        string s = mustListen && !open ? "cerrado" : (k == "pro" || k == "npsu") && !ask ? "ocupado" : "";
                        quiet = What.Type.Echo && !ask; state = s;
                        if (s != "") { if (port != null) { port.Dispose(); port = null; } if (stop.WaitOne(2 * Pace)) break; continue; }
                        if (port == null) port = What.Open();
                        if (mustListen) Heard(port.Read(Pace));
                        else if (k == "uni") { Heard(port.Pull(open ? null : HubDecoder.UniAsk, 224, 65)); stop.WaitOne(2 * Pace); }
                        else if (k == "pro") { Turn(() => AskPro(port)); stop.WaitOne(2 * Pace); }
                        else if (k == "npsu") { AskNzxt(port); stop.WaitOne(2 * Pace); }
                        else if (ask && !(k == "kraken2" || k == "kraken3" && What.Type.Fans == 0)) { Action all = () => { foreach (var q in HubDecoder.Questions(What.Type, !open)) AskEcho(port, q); }; if (k == "psu") Turn(all); else all(); stop.WaitOne(2 * Pace); }
                        else for (int i = 0; i < 32; i++) { var r = port.Read(Pace); if (r == null || Heard(r)) break; }
                        told = false;
                    }
                    catch (Exception ex)
                    {
                        if (!told) { told = true; Log.Write("Ventiladores de " + What.Type.Name, ex); }      // una vez por avería, no una por intento
                        if (port != null) { try { port.Dispose(); } catch (Exception) { /* ya estaba cerrado */ } port = null; }
                        stop.WaitOne(10 * Pace);
                    }
                }
                if (port != null) try { port.Dispose(); } catch (Exception) { /* ya estaba cerrado */ }
            }

            /// <summary>Pregunta y espera a la respuesta que la repite. Lo que llegue entre medias también vale.</summary>
            void AskEcho(IHubPort port, byte[] q)
            {
                port.Write((byte[])q.Clone());
                for (int i = 0; i < 32; i++) { var r = port.Read(500); if (r == null) return; bool mine = HubDecoder.Answers(What.Type, q, r); Heard(r); if (mine) return; }
            }

            /// <summary>Las fuentes de NZXT contestan sin decir a qué, como el Commander Pro. La potencia va repartida en cinco salidas.</summary>
            void AskNzxt(IHubPort port)
            {
                while (port.Read(1) != null) { }
                double? temp = AskNzxt(port, 0x8e, -1), rpm = AskNzxt(port, 0x90, -1), watts = 0; if (temp == null && rpm == null) return;
                for (int i = 0; i < 5 && watts != null; i++) watts += AskNzxt(port, 0x96, i);
                lock (decoder) if (decoder.TakePsu(watts, temp, rpm)) heard = DateTime.UtcNow;
            }
            static double? AskNzxt(IHubPort port, byte cmd, int page)
            {
                for (int n = 0; n < 3; n++)
                {
                    Thread.Sleep(3); port.Write(page < 0 ? new byte[] { 0, 0xad, 0, 3, 1, 0x60, cmd } : new byte[] { 0, 0xad, 0, 4, 4, 0x60, 6, 2, (byte)page, cmd });
                    var r = port.Read(500); int at = page < 0 ? 3 : 4;
                    if (r != null && r.Length > 6 && r[1] == 0xaa && r[2] == at && (page < 0 || r[3] == 2)) return HubDecoder.Linear(r[at] | r[at + 1] << 8);
                }
                return null;
            }

            /// <summary>El turno que usan los demás programas para hablar con los aparatos de Corsair.</summary>
            static void Turn(Action talk)
            {
                bool created, mine = false; var all = new MutexSecurity(); all.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), MutexRights.FullControl, AccessControlType.Allow));
                using (var turn = new Mutex(false, @"Global\CorsairLinkReadWriteGuardMutex", out created, all))
                    try
                    {
                        try { mine = turn.WaitOne(1000); } catch (AbandonedMutexException) { mine = true; }
                        if (mine) talk();
                    }
                    finally { if (mine) turn.ReleaseMutex(); }
            }

            /// <summary>El Commander Pro contesta sin decir a qué: hay que preguntar y esperar.</summary>
            void AskPro(IHubPort port)
            {
                while (port.Read(1) != null) { }
                var has = Ask(port, 0x20, 0); if (has == null) return;
                var rpm = new double?[6];
                for (int i = 0; i < 6; i++) if (has[2 + i] == 1 || has[2 + i] == 2) { var r = Ask(port, 0x21, (byte)i); if (r != null) rpm[i] = r[2] << 8 | r[3]; }
                lock (decoder) if (decoder.TakeRpm(rpm, false)) heard = DateTime.UtcNow;
                has = Ask(port, 0x10, 0); if (has == null) return;
                var temp = new double?[4];
                for (int i = 0; i < 4; i++) if (has[2 + i] == 1) { var r = Ask(port, 0x11, (byte)i); if (r != null) temp[i] = (r[2] << 8 | r[3]) / 100.0; }
                lock (decoder) if (decoder.TakeTemps(temp)) heard = DateTime.UtcNow;
            }
            static byte[] Ask(IHubPort port, byte cmd, byte channel) { var b = new byte[64]; b[1] = cmd; b[2] = channel; port.Write(b); var r = port.Read(500); return r != null && r.Length >= 8 && r[1] == 0 ? r : null; }

            public void Dispose() { stop.Set(); thread.Join(3000); }
        }

        // ---------- La conexión de verdad ----------
        sealed class HidPort : IHubPort
        {
            readonly HidInfo device; HidPipe stream; SafeFileHandle pull;
            public HidPort(HidInfo d) { device = d; }
            HidPipe Stream { get { return stream ?? (stream = new HidPipe(device)); } }
            public byte[] Read(int ms) { return Stream.Read(ms); }
            static byte[] Fit(byte[] b, int n) { if (n > b.Length) Array.Resize(ref b, n); return b; }
            public void Write(byte[] b) { Stream.Write(Fit(b, device.Out)); }
            public byte[] Pull(byte[] ask, byte id, int length)
            {
                if (pull == null || pull.IsInvalid) pull = CreateFileW(device.Path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (pull.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                if (ask != null) { var a = Fit((byte[])ask.Clone(), device.Feature); if (!HidD_SetFeature(pull, a, a.Length)) throw new Win32Exception(Marshal.GetLastWin32Error()); Thread.Sleep(20); }
                var r = new byte[Math.Max(length, device.In)]; r[0] = id;
                if (!HidD_GetInputReport(pull, r, r.Length)) throw new Win32Exception(Marshal.GetLastWin32Error());
                return r;
            }
            public void Dispose() { if (stream != null) stream.Dispose(); if (pull != null) pull.Dispose(); }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
            [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
            [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] b, int n);
        }
    }

    internal sealed class HubFan { public int Channel; public double Rpm; public bool Pump; public string Name; }
    internal sealed class HubTemp { public int Channel; public double Value; public bool Liquid; }
    internal sealed class HubPsu { public double? Watts, Temp, Rpm; }

    /// <summary>
    /// Entiende lo que contesta cada aparato. Los datos del protocolo salen de proyectos libres que los han averiguado (FanControl.LianLi,
    /// FanControl.CorsairLink, FanControlThermaltake, liquidctl y los controladores de Linux); no se usa su código. El primer byte de cada mensaje es siempre su número de informe.
    /// </summary>
    internal sealed class HubDecoder
    {
        internal static readonly byte[] UniAsk = { 224, 80, 0 };
        const int MaxRpm = 8000;
        readonly HubType type; int good;
        readonly SortedDictionary<int, HubFan> fans = new SortedDictionary<int, HubFan>();
        readonly Dictionary<int, KeyValuePair<string, bool>> named = new Dictionary<int, KeyValuePair<string, bool>>();
        HashSet<int> present; bool learned, temperatures;
        sealed class Value { public double V; public DateTime At; public bool Fresh { get { return (DateTime.UtcNow - At).TotalMilliseconds < 15 * Hubs.Pace; } } }
        readonly SortedDictionary<int, Value> temps = new SortedDictionary<int, Value>();
        /// <summary>Lo de la fuente: potencia, temperatura, temperatura de su circuito y ventilador. Cada dato llega por su cuenta y caduca por su cuenta.</summary>
        readonly Value[] psu = new Value[4];
        /// <summary>Qué modelo hay en cada puesto de un iCUE LINK.</summary>
        SortedDictionary<int, int> models = new SortedDictionary<int, int>();
        public HubDecoder(HubType t) { type = t; }

        /// <summary>Hasta la segunda lectura buena no se enseña nada: así no cuela un mensaje que se parezca por casualidad.</summary>
        public List<HubFan> Fans() { return good < 2 ? new List<HubFan>() : fans.Values.Where(f => Model(f.Channel) != LinkPsu).Select(f => { KeyValuePair<string, bool> n; bool has = named.TryGetValue(f.Channel, out n); return new HubFan { Channel = f.Channel, Rpm = f.Rpm, Pump = f.Pump || has && n.Value, Name = has ? n.Key : f.Name }; }).ToList(); }

        internal static byte[] Packet(byte command) { var b = new byte[64]; b[0] = 1; b[1] = command; return b; }

        /// <summary>Devuelve si el mensaje traía velocidades. Los demás (luces, órdenes) se dejan pasar.</summary>
        public bool Take(byte[] r)
        {
            switch (type.Kind)
            {
                case "core": return Core(r);
                case "link": return Link(r);
                case "hydro": return Hydro(r);
                case "uni": return Uni(r);
                case "tl": return Tl(r);
                case "ga":
                    if (r.Length < 10 || r[0] != 1 || r[1] != 0x81 || r[5] < 4 || !TakeRpm(new double?[] { r[6] << 8 | r[7], r[8] << 8 | r[9] }, true, 1)) return false;
                    if (r[5] >= 7 && r.Length > 12 && r[12] < 10) TakeTemps(new double?[] { r[11] + r[12] / 10.0 });
                    return true;
                case "kraken2":      // líquido, ventilador y bomba
                    if (r.Length < 7 || r[0] != 4 || r[2] > 9 || !TakeRpm(new double?[] { r[5] << 8 | r[6], r[3] << 8 | r[4] }, true, 0)) return false;
                    TakeTemps(new double?[] { r[1] + r[2] / 10.0 }); return true;
                case "kraken3":
                    if (r.Length < 26 || r[0] != 0x75 || r[1] != 1 && r[1] != 2 || r[16] > 9 || r[15] == 0xff || !TakeRpm(new double?[] { r[17] | r[18] << 8, type.Fans > 0 ? r[23] | r[24] << 8 : (double?)null }, true, 0)) return false;
                    TakeTemps(new double?[] { r[15] + r[16] / 10.0 }); return true;
                case "psu": return Corsair(r);
                case "tt": return r.Length > 7 && r[1] == 0x33 && r[2] == 0x51 && r[3] >= 1 && r[3] <= 5 && One(r[3] - 1, r[6] | r[7] << 8);
                case "ryujin": return Ryujin(r);
                case "aorus":
                    if (r.Length < 15 || r[0] != 0x99 || r[1] != 0xda || !TakeRpm(new double?[] { r[5] | r[6] << 8, r[2] | r[3] << 8 }, true, 0)) return false;
                    TakeTemps(new double?[] { r[13] + (r[14] < 10 ? r[14] / 10.0 : 0) }); return true;
                default: return false;
            }
        }

        /// <summary>null = ese hueco está vacío. Con seen, un hueco a cero no sale hasta que se le ha visto girar: no se distingue de uno vacío.</summary>
        public bool TakeRpm(double?[] rpm, bool seen, int pump = -1)
        {
            if (rpm.Any(v => v > MaxRpm || v < 0) || rpm.All(v => v == null)) return false;
            for (int i = 0; i < rpm.Length; i++)
            {
                if (rpm[i] == null) { fans.Remove(i); continue; }
                HubFan f; if (!fans.TryGetValue(i, out f)) { if (seen && rpm[i] == 0) continue; fans[i] = f = new HubFan { Channel = i, Pump = i == pump }; }
                f.Rpm = rpm[i].Value;
            }
            if (good < 2) good++;
            return true;
        }

        /// <summary>Un ventilador que llega suelto, sin los demás.</summary>
        readonly double?[] single = new double?[8];
        bool One(int i, int rpm) { var was = single[i]; single[i] = rpm; if (TakeRpm(single, true)) return true; single[i] = was; return false; }

        /// <summary>null = sin sonda. Un valor imposible invalida el mensaje entero.</summary>
        public bool TakeTemps(double?[] t)
        {
            if (t.All(v => v == null) || t.Any(v => v < 0 || v > 115)) return false;
            for (int i = 0; i < t.Length; i++) if (t[i] > 1) temps[i] = new Value { V = t[i].Value, At = DateTime.UtcNow }; else temps.Remove(i);
            temperatures = true; if (good < 2) good++;
            return true;
        }
        /// <summary>El líquido y las sondas. En un iCUE LINK cada ventilador trae también la suya: esas no se enseñan.</summary>
        public List<HubTemp> Temps()
        {
            var l = new List<HubTemp>(); if (good < 2) return l;
            foreach (var t in temps.Where(t => t.Value.Fresh))
            {
                int m = Model(t.Key); if (type.Kind == "link" && !LinkPumps.Contains(m) && m != 0x09 && m != 0x0a && m != 0x1b) continue;
                l.Add(new HubTemp { Channel = t.Key, Value = t.Value.V, Liquid = type.Kind == "link" ? m != 0x1b : type.Kind == "core" ? type.Pump && t.Key == 0 : type.Kind != "pro" });
            }
            return l;
        }

        public bool TakePsu(double? watts, double? temp, double? rpm, double? inner = null)
        {
            var v = new[] { watts, temp, inner, rpm }; if (v.All(x => x == null) || watts < 0 || watts > 2600 || temp < 1 || temp > 120 || inner < 1 || inner > 150 || rpm < 0 || rpm > MaxRpm) return false;
            for (int i = 0; i < 4; i++) if (v[i] != null) psu[i] = new Value { V = v[i].Value, At = DateTime.UtcNow };
            if (good < 2) good++;
            return true;
        }
        public HubPsu Psu()
        {
            if (good < 2) return null; Func<int, double?> at = i => psu[i] != null && psu[i].Fresh ? psu[i].V : (double?)null;
            if (type.Kind == "link")
            {
                foreach (var m in models.Where(m => m.Value == LinkPsu)) { Value t; HubFan f; return new HubPsu { Temp = temps.TryGetValue(m.Key, out t) && t.Fresh ? t.V : (double?)null, Rpm = fans.TryGetValue(m.Key, out f) ? f.Rpm : (double?)null }; }
                return null;
            }
            return psu.Any(x => x != null && x.Fresh) ? new HubPsu { Watts = at(0), Temp = at(1) ?? at(2), Rpm = at(3) } : null;
        }

        /// <summary>Número de la norma de las fuentes: 5 bits de exponente y 11 de valor, los dos con signo.</summary>
        internal static double Linear(int w) { return ((short)(w << 5) >> 5) * Math.Pow(2, (short)w >> 11); }
        bool Corsair(byte[] r)
        {
            if (r.Length < 5 || r[0] != 0 || r[1] != 3) return false; double v = Linear(r[3] | r[4] << 8);
            switch (r[2]) { case 0xee: return TakePsu(v, null, null); case 0x8e: return TakePsu(null, v, null); case 0x8d: return TakePsu(null, null, null, v); case 0x90: return TakePsu(null, null, v); default: return false; }
        }
        bool Ryujin(byte[] r)
        {
            if (r.Length < 13 || r[0] != 0xec) return false; int o = type.Offset, pump = o + 2, own = type.Fans > 0 ? 7 : 10;
            Func<int, int> at = i => r[i] | r[i + 1] << 8;
            if (r[1] == 0x20 && type.Fans > 0) { bool ok = false; int n = 2; foreach (int i in new[] { 5, 7, 9, 3 }) ok |= One(n++, at(i)); return ok; }
            if (r[1] != 0x19 || r[o + 1] > 9 || !One(0, at(pump))) return false;
            HubFan p; if (fans.TryGetValue(0, out p)) p.Pump = true;
            One(1, at(own)); TakeTemps(new double?[] { r[o] + r[o + 1] / 10.0 }); return true;
        }

        /// <summary>Lo que se pregunta a un aparato que repite la pregunta en la respuesta. Son solo lecturas.</summary>
        internal static IEnumerable<byte[]> Questions(HubType t, bool alone)
        {
            switch (t.Kind)
            {
                case "tl": return new[] { Packet(0xa1) };
                case "ga": return new[] { Packet(0x81) };
                case "tt": return Enumerable.Range(1, 5).Select(i => new byte[] { 0, 0x33, 0x51, (byte)i });
                case "ryujin": return t.Fans > 0 ? new[] { new byte[] { 0xec, 0x99 }, new byte[] { 0xec, 0xa0 } } : new[] { new byte[] { 0xec, 0x99 } };
                case "aorus": return new[] { new byte[] { 0x99, 0xda } };
                case "kraken3": return t.Fans > 0 ? new[] { new byte[] { 0x74, 1 } } : new byte[0][];
                // Recién encendida, la fuente contesta con ceros hasta que se le pregunta el nombre. Con iCUE abierto ya lo ha hecho él
                case "psu": return (alone ? new[] { new byte[] { 0, 0xfe, 3, 0 } } : new byte[0][]).Concat(new byte[] { 0x8e, 0x8d, 0x90, 0xee }.Select(c => new byte[] { 0, 3, c, 0 }));
                default: return new byte[0][];
            }
        }
        internal static bool Answers(HubType t, byte[] q, byte[] r)
        {
            if (r.Length < 5) return false;
            return t.Kind == "psu" ? r[1] == q[1] && r[2] == q[2] : t.Kind == "tt" ? r[1] == q[1] && r[3] == q[3] : t.Kind == "ryujin" ? r[1] == (q[1] & 0x7f) : r[1] == q[1];
        }

        bool Core(byte[] r)
        {
            if (r.Length < 24 || r[0] != 0 || r[1] != 0 || r[2] != 8 || r[3] != 0 || r[5] != 0) return false;
            int n = r[6]; if (n < 1 || n > 8) return false;
            if (r[4] == 9) { present = new HashSet<int>(Enumerable.Range(0, n).Where(i => r[7 + i] == 7 || r[7 + i] == 3)); return false; }
            if (r[4] == 0x10) return CoreTemps(r, 7, n);
            if (r[4] != 6) return false;
            return TakeRpm(Enumerable.Range(0, n).Select(i => present != null && !present.Contains(i) ? (double?)null : r[7 + 2 * i] | r[8 + 2 * i] << 8).ToArray(), present == null, type.Pump ? 0 : -1);
        }

        bool CoreTemps(byte[] r, int from, int n)
        {
            var t = new double?[n]; if (from + 3 * n > r.Length) return false;
            for (int i = 0; i < n; i++) { int s = r[from + 3 * i]; if (s > 1) return false; if (s == 0) t[i] = (short)(r[from + 1 + 3 * i] | r[from + 2 + 3 * i] << 8) / 10.0; }
            return TakeTemps(t);
        }

        const int LinkPsu = 0x0b;
        int Model(int channel) { int m; return models.TryGetValue(channel, out m) ? m : -1; }
        public bool Nameless { get { return type.Kind == "link" && temperatures && models.Count == 0; } }
        /// <summary>Lo aprendido desde la última vez que se preguntó, o null si no hay nada nuevo.</summary>
        public Dictionary<int, int> Learned() { if (!learned) return null; learned = false; return models.ToDictionary(k => k.Key, k => k.Value); }
        public void Learn(Dictionary<int, int> known)
        {
            models = new SortedDictionary<int, int>(known); named.Clear(); int n = 0; string s;
            foreach (var m in models)
                if (LinkPumps.Contains(m.Value)) named[m.Key] = new KeyValuePair<string, bool>(L.T("Bomba"), true);
                else if (LinkFans.TryGetValue(m.Value, out s)) named[m.Key] = new KeyValuePair<string, bool>(L.T("Ventilador") + " " + s + " " + ++n, false);
        }
        static readonly Dictionary<int, string> LinkFans = new Dictionary<int, string> { { 1, "QX" }, { 2, "LX" }, { 3, "RX MAX RGB" }, { 4, "RX MAX" }, { 0x0a, "XG3" }, { 0x0f, "RX RGB" }, { 0x10, "VRM" }, { 0x13, "RX" } };
        static readonly HashSet<int> LinkPumps = new HashSet<int> { 0x07, 0x0c, 0x11, 0x19 };
        bool Link(byte[] r)
        {
            if (r.Length < 32 || r[0] != 0 || r[4] != 0 || r[6] != 0) return false;
            int n = r[7];
            if (r[5] == 0x21) { LinkNames(r, n); return false; }      // qué hay conectado; iCUE lo pregunta al arrancar
            if (r[5] == 0x10) return n >= 1 && n <= 32 && CoreTemps(r, 8, n);
            if (r[5] != 0x25 || n < 1 || n > 32 || 8 + 3 * n > r.Length) return false;
            var rpm = new double?[n];
            for (int i = 0; i < n; i++) { int s = r[8 + 3 * i]; if (s > 1) return false; if (s == 0) rpm[i] = r[9 + 3 * i] | r[10 + 3 * i] << 8; }
            return TakeRpm(rpm, false);
        }
        void LinkNames(byte[] r, int last)
        {
            // Si no cabe todo en un mensaje, de lo que falta se queda lo que se sabía
            var now = models.ToDictionary(k => k.Key, k => k.Value); if (last > 32) return;
            for (int ch = 1, i = 8; ch <= last && i + 8 <= r.Length; ch++) { int len = r[i + 7], model = r[i + 2]; i += 8 + len; if (len == 0) now.Remove(ch); else now[ch] = model; }
            if (now.Count == models.Count && now.All(k => Model(k.Key) == k.Value)) return;
            Learn(now); learned = true;
        }

        internal static byte Crc(byte[] b, int from, int count) { int c = 0; for (int i = from; i < from + count; i++) { c ^= b[i]; for (int k = 0; k < 8; k++) c = (c & 0x80) != 0 ? c << 1 ^ 7 : c << 1; c &= 0xff; } return (byte)c; }
        bool Hydro(byte[] r)
        {
            if (r.Length < 65 || r[0] != 0 || r[3] == 0 || Crc(r, 2, 62) != r[64]) return false;
            Func<int, double?> at = i => r[1 + i] | r[2 + i] << 8;
            if (!TakeRpm(new[] { at(29), at(15), at(22) }.Concat(type.Fans > 2 ? new[] { at(43) } : new double?[0]).ToArray(), true, 0)) return false;
            TakeTemps(new[] { at(7) / 256 }); return true;
        }

        bool Uni(byte[] r)
        {
            if (r.Length < 12 || r[0] != 224) return false;
            return TakeRpm(Enumerable.Range(0, 4).Select(i => (double?)(r[type.Offset + 2 * i] << 8 | r[type.Offset + 1 + 2 * i])).ToArray(), true);
        }

        bool Tl(byte[] r)
        {
            if (r.Length < 9 || r[0] != 1 || r[1] != 0xa1) return false;
            var rpm = new double?[64];
            for (int i = 6; i + 2 < r.Length && i + 2 < 6 + Math.Min((int)r[5], 58); i += 3) if ((r[i] & 0x80) != 0) rpm[(r[i] >> 4 & 3) * 16 + (r[i] & 15)] = r[i + 1] << 8 | r[i + 2];
            return TakeRpm(rpm, false);
        }
    }
}
