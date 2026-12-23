using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>Vista «Servidor»: lee Pulse con una clave de solo lectura. No puede cambiar nada en el servidor.</summary>
    internal sealed class ServerWatch : IDisposable
    {
        volatile Config cfg;
        /// <summary>Web de cada servicio, de Ajustes. La interfaz solo manda el nombre: no puede abrir otra dirección.</summary>
        string WebOf(string name) { var c = cfg; return name == "servidor" ? c.serverUrl : c.services.Where(s => s.id == name).Select(s => s.url).FirstOrDefault() ?? ""; }
        string pool = "";
        const string File = "pulse.dat";

        readonly Monitor monitor; readonly AlertList alerts; readonly ServerJudge judge = new ServerJudge();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        volatile string url, token;
        volatile bool rejected;
        long seen = DateTime.MinValue.Ticks;

        public ServerWatch(Monitor monitor, Config cfg)
        {
            alerts = new AlertList(monitor, "servidor", 3); this.monitor = monitor; this.cfg = cfg; url = cfg.UrlOf("servidor", cfg.pulseUrl); pool = judge.Pool = cfg.serverPool; Logos(); token = Remote.LoadSecret(File);
            new Thread(Loop) { IsBackground = true, Name = "Servidor" }.Start();
        }

        bool Watching { get { return (DateTime.UtcNow.Ticks - Interlocked.Read(ref seen)) / TimeSpan.TicksPerSecond < 25; } }
        bool Ready { get { return token != null && !rejected && !string.IsNullOrEmpty(url); } }

        public void SetConfig(Config c) { cfg = c; pool = judge.Pool = c.serverPool; Logos(); string to = c.UrlOf("servidor", c.pulseUrl); if (to != url) { url = to; rejected = false; } wake.Set(); }

        /// <summary>Los iconos de los servicios los pone cada uno: archivos PNG con el nombre del servicio en la carpeta «logos» de los datos.</summary>
        void Logos()
        {
            try
            {
                string dir = System.IO.Path.Combine(Config.DataDir, "logos"); if (!System.IO.Directory.Exists(dir)) return;
                var l = new System.IO.DirectoryInfo(dir).GetFiles("*.png").Where(f => f.Length <= 200000).Take(60).ToDictionary(f => System.IO.Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant(), f => "data:image/png;base64," + Convert.ToBase64String(System.IO.File.ReadAllBytes(f.FullName)));
                monitor.Keep("srvLogos", new { type = "srvLogos", images = l });
            }
            catch (Exception ex) { Log.Write("Iconos de los servicios", ex); }
        }

        public event Action KeyChanged; public bool HasKey { get { return token != null; } }
        public void SetToken(string t)
        {
            string error = Remote.SaveSecret(File, ref t);
            if (error != null) { Status(error); return; }
            token = t; rejected = false; Status(null); wake.Set(); KeyChanged?.Invoke();
        }

        public void Watch(string v)
        {
            bool fresh = !Watching || v == "abrir";
            Interlocked.Exchange(ref seen, DateTime.UtcNow.Ticks);
            if (fresh) { if (!Ready) Status(null); wake.Set(); }
        }

        /// <summary>Lo abre el Explorador, para que el navegador no herede los permisos de administrador.</summary>
        public void OpenWeb(string name)
        {
            string web = WebOf(name); if (web == "") return;
            var t = new Thread(() => { try { Launcher.ShellOpen(web); } catch (Exception ex) { Log.Write("No se pudo abrir la web de " + name, ex); } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        public void Status(string error)
        {
            if (error == null) error = token == null ? "clave" : rejected ? "rechazada" : string.IsNullOrEmpty(url) ? "direccion" : null;
            monitor.Emit(new { type = "srvStatus", hasKey = token != null, error });
        }

        void Loop()
        {
            var both = new WaitHandle[] { stop, wake };
            var clock = Stopwatch.StartNew(); double next = 5, judged = -60, again = 0; int strikes = 0;      // con la pestaña cerrada se pregunta una vez por minuto, y más a menudo si algo parece ir mal
            while (WaitHandle.WaitAny(both, 6000) != 0)
            {
                if (token == null || string.IsNullOrEmpty(url)) { alerts.Set(new Alert[0]); continue; }
                bool shown = Watching; double t = clock.Elapsed.TotalSeconds; if (!rejected) strikes = 0; else if (t < again) continue;
                if (!shown && t < next) continue;
                next = t + 60; bool count = t - judged >= 18;      // las lecturas seguidas de la pestaña abierta no cuentan como varias veces
                try
                {
                    var js = new JavaScriptSerializer { MaxJsonLength = 12 << 20 };
                    var all = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Remote.Fetch(url + "/api/resources?limit=100", "GET", null, token)));
                    var data = List(all, "data"); rejected = false; if (shown) monitor.Emit(Read(data));
                    if (count) { judged = t; alerts.Set(judge.Judge(data, DateTime.UtcNow)); if (alerts.Pending) next = t + 20; }
                }
                catch (Exception ex)
                {
                    var r = (ex as WebException)?.Response as HttpWebResponse;
                    if (r != null && (r.StatusCode == HttpStatusCode.Unauthorized || r.StatusCode == HttpStatusCode.Forbidden)) 
                    {
                        // Puede ser algo pasajero: se repite dos veces y luego cada 10 minutos, para que Pulse no lo tome por un ataque
                        rejected = true; again = t + (++strikes < 3 ? 20 : 600); judged = t; Status(null);
                        alerts.Set(new[] { new Alert { id = "clave", level = 1, text = L.T("Pulse no acepta la clave: el servidor no se está vigilando") } }); continue;
                    }
                    rejected = false;
                    if (count) { judged = t; alerts.Set(new[] { new Alert { id = "pulse", level = 2, text = L.T("El servidor no responde") } }); if (alerts.Pending) next = t + 20; }
                    if (!(ex is WebException)) Log.Write("Lectura de Pulse", ex);
                    if (shown) Status(r != null ? L.T("Pulse ha respondido con el error {0}.", (int)r.StatusCode) : ex is WebException ? L.T("Pulse no responde en {0}.", url) : L.T("Pulse ha enviado datos que no entiendo."));
                }
            }
        }

        internal static object Get(object o, params string[] path)
        {
            foreach (string k in path) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(k, out o)) return null; }
            return o;
        }
        internal static string Text(object o, params string[] path) { return Get(o, path) as string; }
        internal static double? Num(object o, params string[] path)
        {
            object v = Get(o, path);
            return v is int || v is long || v is decimal || v is double ? (double?)Math.Round(Convert.ToDouble(v), 2) : null;
        }
        internal static List<object> List(object o, params string[] path) { var l = Get(o, path) as IEnumerable; return l == null || l is string ? new List<object>() : l.Cast<object>().ToList(); }

        object Read(List<object> all)
        {
            object node = all.FirstOrDefault(r => Text(r, "type") == "agent");
            double cores = Num(node, "agent", "cpuCount") ?? 1;
            var mounts = List(node, "agent", "disks");
            return new
            {
                type = "srvState",
                node = node == null ? null : new
                {
                    on = Text(node, "status") == "online", model = Text(node, "proxmox", "cpuInfo", "model"), cpu = Num(node, "metrics", "cpu", "percent"),
                    used = Num(node, "metrics", "memory", "used"), total = Num(node, "metrics", "memory", "total"), temp = Num(node, "temperature"),
                    gpu = List(node, "agent", "sensors", "gpu").Select(g => Num(g, "temperatureCelsius")).FirstOrDefault(), watts = Num(node, "agent", "sensors", "powerWatts", "cpu_package"),
                    uptime = Num(node, "uptime"), updates = Num(node, "proxmox", "pendingUpdates"), down = Num(node, "metrics", "netIn", "value"), up = Num(node, "metrics", "netOut", "value")
                },
                pool = mounts.Where(m => Text(m, "mountpoint") == pool && pool != "").Select(m => new { used = Num(m, "used"), total = Num(m, "total") }).FirstOrDefault(),
                disks = all.Where(r => Text(r, "type") == "physical_disk").Select(r =>
                {
                    string dev = Text(r, "physicalDisk", "devPath") ?? "?"; bool nvme = Text(r, "physicalDisk", "diskType") == "nvme";
                    object m = mounts.FirstOrDefault(x => nvme ? Text(x, "mountpoint") == "/" : (Text(x, "device") ?? "").StartsWith("/dev/" + dev, StringComparison.Ordinal));
                    return new
                    {
                        name = Text(r, "name"), mount = Text(m, "mountpoint"), used = Num(m, "used"), total = Num(m, "total"), temp = Num(r, "physicalDisk", "temperature"),
                        health = Text(r, "physicalDisk", "health"), ok = Text(r, "health", "verdict") == "ok",
                        bad = (Num(r, "physicalDisk", "smart", "reallocatedSectors") ?? 0) + (Num(r, "physicalDisk", "smart", "pendingSectors") ?? 0) + (Num(r, "physicalDisk", "smart", "mediaErrors") ?? 0)
                    };
                }).OrderBy(d => d.mount ?? "~").ToArray(),
                guests = all.Where(r => Text(r, "type") == "system-container" || Text(r, "type") == "vm").Select(r => new
                {
                    name = Text(r, "name"), vm = Text(r, "type") == "vm", on = Text(r, "status") == "online", verdict = Text(r, "health", "verdict"), why = List(r, "health", "reasons").Select(x => Text(x, "detail")).FirstOrDefault(),
                    cpu = Num(r, "metrics", "cpu", "percent") * (Num(r, "proxmox", "cpus") ?? 1) / cores,      // sobre todo el servidor, para poder comparar
                    mem = Num(r, "metrics", "memory", "used"), memPct = Num(r, "metrics", "memory", "percent"), disk = Num(r, "metrics", "disk", "percent"), web = WebOf(Text(r, "name") ?? "") != ""
                }).ToArray()
            };
        }

        public void Dispose() { stop.Set(); }
    }
}
