using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>Un aviso de una pestaña. «level»: 1 = conviene mirarlo, 2 = grave. En el texto, {n} es el nombre del servicio.</summary>
    internal sealed class Alert
    {
        public string id { get; set; } public int level { get; set; } public string text { get; set; } public string name { get; set; } public long since { get; set; }
    }

    /// <summary>Avisos de una pestaña: solo salen si el problema se ve varias veces seguidas, y se envían solo cuando cambian.</summary>
    internal sealed class AlertList
    {
        readonly Monitor monitor; readonly string tab; readonly int need;
        readonly Dictionary<string, int> times = new Dictionary<string, int>(); readonly Dictionary<string, long> since = new Dictionary<string, long>(); string sent = "[]";
        public AlertList(Monitor monitor, string tab, int need) { this.monitor = monitor; this.tab = tab; this.need = need; }
        /// <summary>Hay algo que todavía no se ha visto las veces que hacen falta.</summary>
        public bool Pending { get { return times.Values.Any(n => n < need); } }

        public List<Alert> Set(IEnumerable<Alert> now)
        {
            var all = now.ToList(); var ids = new HashSet<string>(all.Select(a => a.id));
            foreach (var k in times.Keys.Where(k => !ids.Contains(k)).ToArray()) { times.Remove(k); since.Remove(k); }
            long t = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            foreach (var a in all) { int n; times.TryGetValue(a.id, out n); times[a.id] = n + 1; if (n == 0) since[a.id] = t; a.since = since[a.id]; }
            var show = all.Where(a => times[a.id] >= need).ToList(); string s = new JavaScriptSerializer().Serialize(show);
            if (s != sent) { sent = s; if (monitor != null) monitor.Keep("alerts-" + tab, new { type = "alerts", tab, items = show }); }
            return show;
        }
    }

    /// <summary>Mira cada 10 segundos si hay Internet, aunque su pestaña no esté abierta.</summary>
    internal sealed class NetAlert : IDisposable
    {
        internal static volatile string[] Targets = { "1.1.1.1", "8.8.8.8" }; volatile bool on;
        public void SetConfig(Config c) { on = c.alerts && c.Tab("red"); Targets = new[] { c.pingTo, c.pingTo == "8.8.8.8" ? "1.1.1.1" : "8.8.8.8" }; }
        readonly ManualResetEvent stop = new ManualResetEvent(false); readonly AlertList alerts;
        public NetAlert(Monitor monitor, Config cfg) { SetConfig(cfg); alerts = new AlertList(monitor, "red", 4); new Thread(Loop) { IsBackground = true, Name = "Aviso de Internet" }.Start(); }

        void Loop()
        {
            do
            {
                try
                {
                    if (!on || Targets.Any(Answers)) alerts.Set(new Alert[0]);
                    else { string gw = NetWatch.Gateway(); alerts.Set(new[] { Judge(gw, gw != null && Answers(gw)) }); }
                }
                catch (Exception ex) { Log.Write("Aviso de Internet", ex); }
            }
            while (!stop.WaitOne(alerts.Pending ? 3000 : 10000));
        }
        internal static Alert Judge(string gateway, bool near)
        {
            return new Alert { id = "corte", level = 2, text = near ? L.T("No hay Internet, pero el router responde") : gateway == null ? L.T("Este PC no está conectado a la red") : L.T("No hay Internet y el router no responde") };
        }
        static bool Answers(string ip)
        {
            try { using (var p = new Ping()) return p.Send(ip, 1500).Status == IPStatus.Success; } catch (PingException) { return false; }
        }
        public void Dispose() { stop.Set(); }
    }

    /// <summary>Qué va mal en el servidor, según Pulse. Un servicio apagado solo cuenta si ha estado en marcha hace menos de 3 días:
    /// así los que se dejan apagados a propósito no avisan siempre.</summary>
    internal sealed class ServerJudge
    {
        const double Days = 3; readonly Dictionary<string, double> lastOn = new Dictionary<string, double>(); DateTime saved = DateTime.MinValue;
        static string FilePath { get { return Path.Combine(Config.DataDir, "servicios.json"); } }
        public volatile string Pool = "";
        public ServerJudge()
        {
            lastOn = SafeFile.Read<Dictionary<string, double>>(FilePath) ?? lastOn;
        }

        public List<Alert> Judge(List<object> all, DateTime now)
        {
            var l = new List<Alert>(); double t = Math.Floor((now - new DateTime(1970, 1, 1)).TotalSeconds);
            object node = all.FirstOrDefault(r => ServerWatch.Text(r, "type") == "agent");
            if (node != null && ServerWatch.Text(node, "status") != "online") { l.Add(new Alert { id = "nodo", level = 2, text = L.T("El servidor está apagado o sin red") }); return l; }
            bool fresh = false;
            foreach (var g in all.Where(r => ServerWatch.Text(r, "type") == "system-container" || ServerWatch.Text(r, "type") == "vm"))
            {
                string name = ServerWatch.Text(g, "name"); double on; if (name == null) continue;
                if (ServerWatch.Text(g, "status") == "online") { fresh |= !lastOn.ContainsKey(name); lastOn[name] = t; }
                else if (lastOn.TryGetValue(name, out on) && t - on < Days * 86400) l.Add(new Alert { id = "off-" + name, level = 1, text = L.T("{n} está apagado"), name = name });
            }
            foreach (var d in all.Where(r => ServerWatch.Text(r, "type") == "physical_disk"))
            {
                string h = ServerWatch.Text(d, "physicalDisk", "health"), v = ServerWatch.Text(d, "health", "verdict");
                double bad = new[] { "reallocatedSectors", "pendingSectors", "mediaErrors" }.Sum(k => ServerWatch.Num(d, "physicalDisk", "smart", k) ?? 0);
                if (bad > 0 || (h != null && h != "PASSED" && h != "UNKNOWN") || (v != null && v != "ok" && v != "unknown")) l.Add(new Alert { id = "salud-" + ServerWatch.Text(d, "name"), level = 2, text = L.T("Revisa la salud del disco {0}", ServerWatch.Text(d, "name")) });
            }
            foreach (var m in ServerWatch.List(node, "agent", "disks"))
            {
                string at = ServerWatch.Text(m, "mountpoint"); double? used = ServerWatch.Num(m, "used"), total = ServerWatch.Num(m, "total");
                if ((at == "/" || (Pool != "" && at == Pool)) && total > 0 && used / total >= .97) l.Add(new Alert { id = "lleno-" + at, level = 2, text = at == "/" ? L.T("El disco del sistema está casi lleno") : L.T("El almacén está casi lleno") });
            }
            if (!Program.Testing && (fresh || (now - saved).TotalMinutes > 30)) { saved = now; try { SafeFile.Write(FilePath, lastOn); } catch (Exception ex) { Log.Write("No se pudo guardar servicios.json", ex); } }
            return l;
        }
    }
}
