using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>Vista «Internet»: respuesta del router y de Internet, programas que usan la red y resumen de AdGuard Home.</summary>
    internal sealed class NetWatch : IDisposable
    {
        sealed class App { public string Id, Name; public readonly double[] Rate = new double[4], Total = new double[4]; }
        const string File = "adguard.dat"; volatile string outside;

        readonly SpeedTest speed;
        readonly Monitor monitor;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly AutoResetEvent wake = new AutoResetEvent(false), wakeDns = new AutoResetEvent(false);
        readonly Dictionary<string, App> apps = new Dictionary<string, App>();
        readonly Dictionary<int, KeyValuePair<string, string>> known = new Dictionary<int, KeyValuePair<string, string>>();
        readonly Thread thread;
        volatile string url, login;
        volatile bool rejected;
        long seen = DateTime.MinValue.Ticks;
        NetTrace trace; string traceError; DateTime traceAgain;
        string router; DateTime routerAt;

        public NetWatch(Monitor monitor, Config cfg)
        {
            speed = new SpeedTest(monitor); speed.SetConfig(cfg); outside = cfg.pingTo; this.monitor = monitor; url = cfg.adguardUrl; login = Remote.LoadSecret(File);
            thread = new Thread(Loop) { IsBackground = true, Name = "Internet" }; thread.Start();
            new Thread(DnsLoop) { IsBackground = true, Name = "AdGuard" }.Start();
        }

        bool Watching { get { return (DateTime.UtcNow.Ticks - Interlocked.Read(ref seen)) / TimeSpan.TicksPerSecond < 25; } }

        public void SetConfig(Config c) { speed.SetConfig(c); outside = c.pingTo; if (c.adguardUrl == url) return; url = c.adguardUrl; rejected = false; wakeDns.Set(); }

        public event Action KeyChanged; public bool HasKey { get { return login != null; } }
        public void SetLogin(string user, string pass)
        {
            string both = Convert.ToBase64String(Encoding.UTF8.GetBytes((user ?? "").Trim() + ":" + pass)), error = Remote.SaveSecret(File, ref both);
            if (error != null) { Status(error); return; }
            login = both; rejected = false; Status(null); wakeDns.Set(); KeyChanged?.Invoke();
        }

        public void Watch(string v)
        {
            if (v == "medir") { speed.Start(); return; }
            bool fresh = !Watching || v == "abrir";
            Interlocked.Exchange(ref seen, DateTime.UtcNow.Ticks);
            if (fresh) { Status(null); wake.Set(); wakeDns.Set(); }
        }

        public void Status(string error)
        {
            if (error == null) error = login == null ? "clave" : rejected ? "rechazada" : string.IsNullOrEmpty(url) ? "direccion" : null;
            monitor.Emit(new { type = "netDnsStatus", hasKey = login != null, error });
        }

        /* ---------- Conexión y programas, una vez por segundo ---------- */
        void Loop()
        {
            var both = new WaitHandle[] { stop, wake };
            var clock = Stopwatch.StartNew(); double last = 0;
            try
            {
                while (WaitHandle.WaitAny(both, trace == null && !Watching ? 2000 : Math.Max(20, 1000 - (int)(clock.Elapsed.TotalMilliseconds - last * 1000))) != 0)
                {
                    double t = clock.Elapsed.TotalSeconds, dt = t - last;
                    if (!Watching) { last = t; EndTrace(); continue; }
                    if (dt < .5) continue;                      // al reabrir la vista no se adelanta la lectura
                    last = t;
                    try
                    {
                        BeginTrace();
                        string gw = Router();
                        Task<int?> a = Ask(gw), b = Ask(outside);
                        Task.WaitAll(a, b);
                        monitor.Emit(new { type = "netState", router = gw, near = a.Result, far = b.Result, trace = traceError, apps = Read(dt) });
                    }
                    catch (Exception ex) { Log.Write("Vista Internet", ex); }
                }
            }
            finally { EndTrace(); }
        }

        void BeginTrace()
        {
            if (trace != null && !trace.Alive) EndTrace();
            if (trace != null || (traceError == "error" && DateTime.UtcNow < traceAgain)) return;
            if (!Program.IsAdmin || Program.Testing) { traceError = "admin"; return; }
            try { trace = new NetTrace(); traceError = null; apps.Clear(); known.Clear(); }
            catch (Exception ex) { traceError = "error"; traceAgain = DateTime.UtcNow.AddMinutes(5); Log.Write("No se puede contar la red por programa", ex); }
        }
        void EndTrace() { if (trace != null) { trace.Dispose(); trace = null; } }

        /// <summary>Milisegundos de ida y vuelta, o null si no contesta.</summary>
        static async Task<int?> Ask(string ip)
        {
            if (ip == null) return null;
            try { using (var p = new Ping()) { var r = await p.SendPingAsync(ip, 900).ConfigureAwait(false); return r.Status == IPStatus.Success ? (int?)r.RoundtripTime : null; } }
            catch (PingException) { return null; }
        }

        string Router()
        {
            if (router != null && (DateTime.UtcNow - routerAt).TotalSeconds < 30) return router;
            routerAt = DateTime.UtcNow;
            return router = Gateway();
        }
        internal static string Gateway()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)).Select(a => a.ToString()).FirstOrDefault();
        }

        object[] Read(double dt)
        {
            if (trace == null) return new object[0];
            foreach (var o in monitor.Owners) known[o.Key] = o.Value;
            var now = new Dictionary<string, double[]>();
            foreach (var p in trace.Take())
            {
                KeyValuePair<string, string> who;
                if (!known.TryGetValue(p.Key, out who)) who = new KeyValuePair<string, string>("?", L.T("Otros procesos"));   // ya se había cerrado
                App a; if (!apps.TryGetValue(who.Key, out a)) apps[who.Key] = a = new App { Id = who.Key, Name = who.Value };
                double[] n; if (!now.TryGetValue(who.Key, out n)) now[who.Key] = n = new double[4];
                for (int i = 0; i < 4; i++) { n[i] += p.Value[i]; a.Total[i] += p.Value[i]; }
            }
            foreach (var a in apps.Values)
            {
                double[] n; now.TryGetValue(a.Id, out n);
                for (int i = 0; i < 4; i++) { a.Rate[i] += ((n == null ? 0 : n[i] / dt) - a.Rate[i]) * .45; if (a.Rate[i] < 40) a.Rate[i] = 0; }   // suaviza para que la lista no baile
            }
            return apps.Values.Select(a => (object)new { id = a.Id, name = a.Name, rate = a.Rate.Select(v => Math.Round(v)).ToArray(), total = a.Total.ToArray() }).ToArray();
        }

        /* ---------- AdGuard Home ---------- */
        void DnsLoop()
        {
            var both = new WaitHandle[] { stop, wakeDns };
            while (WaitHandle.WaitAny(both, 15000) != 0)
            {
                string key = login, at = url;
                if (!Watching || key == null || rejected || string.IsNullOrEmpty(at)) continue;
                try
                {
                    var s = Ask(at, "/control/status", key); var d = Ask(at, "/control/stats", key);
                    var hours = d["dns_queries"] as System.Collections.ICollection;
                    int span = hours == null ? 0 : hours.Count; bool days = d.ContainsKey("time_units") && (d["time_units"] as string) == "days";
                    monitor.Emit(new
                    {
                        type = "netDns", on = s.ContainsKey("protection_enabled") && Equals(s["protection_enabled"], true),
                        total = Count(d, "num_dns_queries"), blocked = Count(d, "num_blocked_filtering") + Count(d, "num_replaced_safebrowsing") + Count(d, "num_replaced_parental"),
                        ms = Math.Round(Count(d, "avg_processing_time") * 1000, 1), span, days, top = Top(d, "top_blocked_domains")
                    });
                }
                catch (Exception ex)
                {
                    var r = (ex as WebException)?.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode;
                    // AdGuard bloquea a quien falla varias veces: con un error de acceso no se insiste.
                    if (code == 401 || code == 403 || code == 429) { if (key == login) { rejected = true; Status(null); } continue; }
                    if (!(ex is WebException)) Log.Write("Lectura de AdGuard Home", ex);
                    Status(r != null ? L.T("AdGuard ha respondido con el error {0}.", code) : ex is WebException ? L.T("AdGuard no responde en {0}.", at) : L.T("AdGuard ha enviado datos que no entiendo."));
                }
            }
        }

        static Dictionary<string, object> Ask(string at, string path, string key)
        {
            return new JavaScriptSerializer { MaxJsonLength = 12 << 20 }.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Remote.Fetch(at + path, "GET", null, "Basic " + key)));
        }
        static double Count(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v) : 0; }
        static object[] Top(Dictionary<string, object> d, string k)
        {
            object v; var l = d.TryGetValue(k, out v) ? v as System.Collections.IEnumerable : null;
            return l == null ? new object[0] : l.OfType<Dictionary<string, object>>().SelectMany(x => x).Take(6).Select(x => (object)new { name = x.Key, n = Convert.ToDouble(x.Value) }).ToArray();
        }

        public void Dispose() { speed.Dispose(); stop.Set(); thread.Join(3500); }        // cierra la sesión de Windows antes de salir
    }
}
