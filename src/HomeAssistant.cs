using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>
    /// Vista «Casa»: plano, luces y cámaras de Home Assistant. La clave se guarda cifrada con la cuenta de
    /// Windows y no sale de aquí: ni la interfaz ni el fondo la reciben. Solo se manejan las luces y se ven las cámaras elegidas en Ajustes.
    /// </summary>
    internal sealed class HomeAssistant : IDisposable
    {
        readonly Monitor monitor;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        volatile string url, token, focus = ""; volatile Config cfg; readonly HashSet<string> running = new HashSet<string>();
        volatile bool rejected, sendPlan;
        long seen = DateTime.MinValue.Ticks;
        Dictionary<string, string> plan;

        public HomeAssistant(Monitor monitor, Config cfg)
        {
            this.monitor = monitor; this.cfg = cfg; url = cfg.UrlOf("casa", cfg.haUrl); token = Remote.LoadSecret("ha.dat");
            new Thread(StateLoop) { IsBackground = true, Name = "Casa" }.Start();
            StartCameras();
        }
        /// <summary>Un hilo por cámara. El de una cámara quitada se acaba solo.</summary>
        void StartCameras() { lock (running) foreach (var c in cfg.cameras) { string id = c.id; if (running.Add(id)) new Thread(() => { try { CameraLoop(id); } finally { lock (running) running.Remove(id); } }) { IsBackground = true, Name = id }.Start(); } }

        // Solo se consulta mientras alguien mira la vista: la interfaz avisa cada pocos segundos.
        bool Watching { get { return (DateTime.UtcNow.Ticks - Interlocked.Read(ref seen)) / TimeSpan.TicksPerSecond < 25; } }
        bool Ready { get { return token != null && !rejected && !string.IsNullOrEmpty(url); } }

        public void SetConfig(Config c)
        {
            string to = c.UrlOf("casa", c.haUrl), pictures = Pictures(cfg); cfg = c; StartCameras();
            if (to != url) rejected = false; else if (pictures == Pictures(c)) { wake.Set(); return; }
            url = to; plan = null; sendPlan = true; wake.Set();
        }

        static string Pictures(Config c) { return c.planImg + "|" + string.Join("|", c.lights.Select(l => l.id + l.img)); }

        public event Action KeyChanged; public bool HasKey { get { return token != null; } }
        public void SetToken(string t)
        {
            string error = Remote.SaveSecret("ha.dat", ref t);
            if (error != null) { Status(error); return; }
            token = t; rejected = false; sendPlan = true; Status(null); wake.Set(); KeyChanged?.Invoke();
        }

        /// <summary>v: «plano» al abrir la vista, el nombre de la cámara ampliada o vacío.</summary>
        public void Watch(string v)
        {
            bool fresh = !Watching;
            Interlocked.Exchange(ref seen, DateTime.UtcNow.Ticks);
            if (v == "plano") { sendPlan = true; fresh = true; }
            focus = cfg.cameras.Any(c => c.id == v) ? v : "";
            if (fresh) { if (!Ready) Status(null); wake.Set(); }
        }

        public void Light(string v)
        {
            string[] ids = cfg.lights.Select(l => l.id).Where(l => v == "todo" || l == v).ToArray();
            if (ids.Length == 0 || !Ready) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string body = new JavaScriptSerializer().Serialize(new { entity_id = ids });
                    Call("POST", "/api/services/homeassistant/" + (v == "todo" ? "turn_off" : "toggle"), body, true);
                }
                catch (Exception ex) { Fail(ex); }
                wake.Set();
            });
        }

        public void Status(string error)
        {
            if (error == null) error = token == null ? "clave" : rejected ? "rechazada" : string.IsNullOrEmpty(url) ? "direccion" : null;
            monitor.Emit(new { type = "haStatus", hasKey = token != null, error });
        }

        void Fail(Exception ex)
        {
            var r = (ex as WebException)?.Response as HttpWebResponse;
            // Con la clave rechazada no se insiste: Home Assistant puede bloquear el PC tras varios intentos.
            if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) { rejected = true; Status(null); return; }
            Status(r != null ? L.T("Home Assistant ha respondido con el error {0}.", (int)r.StatusCode) : L.T("Home Assistant no responde en {0}.", url));
        }

        void StateLoop()
        {
            var both = new WaitHandle[] { stop, wake };
            while (WaitHandle.WaitAny(both, 1500) != 0)
            {
                if (!Watching || !Ready) continue;
                try
                {
                    if (lost && DateTime.UtcNow > retry) { var p = LoadPlan(); if (plan == null || p.Count != plan.Count) { plan = p; sendPlan = true; } }
                    if (sendPlan) { sendPlan = false; if (plan == null) plan = LoadPlan(); monitor.Emit(new { type = "haPlan", images = plan }); }
                    var js = new JavaScriptSerializer();
                    var states = new Dictionary<string, string>();
                    var c = cfg; var ids = c.lights.Select(l => l.id).ToList(); if (c.haTemp != "") ids.Add(c.haTemp);
                    if (ids.Count == 0) Call("GET", "/api/", null, true);      // sin nada elegido, al menos se comprueba la clave
                    foreach (string id in ids)
                    {
                        try { states[id] = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Call("GET", "/api/states/" + id, null, true)))["state"] as string; }
                        catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound) { states[id] = "unavailable"; }      // borrada o renombrada: las demás siguen
                    }
                    string s; double t = 0; bool ok = states.TryGetValue(c.haTemp, out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out t);
                    monitor.Emit(new { type = "haState", lights = c.lights.ToDictionary(l => l.id, l => states[l.id]), temp = ok ? (double?)t : null });
                }
                catch (Exception ex)
                {
                    if (plan == null) sendPlan = true;
                    if (!(ex is WebException)) Log.Write("Lectura de Home Assistant", ex);
                    Fail(ex);
                    if (stop.WaitOne(4000)) return;
                }
            }
        }

        bool lost; DateTime retry;      // falta alguna imagen: se vuelve a buscar cada minuto
        Dictionary<string, string> LoadPlan()
        {
            // Son archivos públicos de Home Assistant (/local): se piden sin la clave.
            var files = new Dictionary<string, string>(); var c = cfg; lost = false; if (c.planImg == "") return files;
            Action<string, string> add = (id, path) =>
            {
                try { files[id] = Picture(path); }
                catch (WebException ex) when (ex.Response is HttpWebResponse) { lost = true; Log.Write("Imagen del plano " + path, ex); }      // las luces y las cámaras siguen sin ella
            };
            add("off", c.planImg); foreach (var l in c.lights) if (l.img != "") add(l.id, l.img);
            retry = DateTime.UtcNow.AddSeconds(60); return files;
        }
        string Picture(string path)
        {
            byte[] b = Call("GET", Uri.EscapeUriString(path), null, false); bool jpg = b.Length > 1 && b[0] == 0xff;
            return "data:image/" + (jpg ? "jpeg" : "png") + ";base64," + Convert.ToBase64String(b);
        }

        /// <summary>Las luces, cámaras y termómetros que tiene Home Assistant, para elegirlos en Ajustes.</summary>
        public void List()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string error = null; var all = new Dictionary<string, object[]>();
                try
                {
                    string at = cfg.haUrl; if (token == null || at == "") throw new InvalidOperationException(L.T("Guarda antes la dirección y la clave."));
                    var states = new JavaScriptSerializer { MaxJsonLength = 12 << 20 }.DeserializeObject(Encoding.UTF8.GetString(Remote.Fetch(at + "/api/states", "GET", null, token))) as object[] ?? new object[0];
                    Func<Func<string, object, bool>, object[]> pick = want => states.Where(s => want(ServerWatch.Text(s, "entity_id") ?? "", s))
                        .Select(s => (object)new { id = ServerWatch.Text(s, "entity_id"), name = ServerWatch.Text(s, "attributes", "friendly_name") ?? "" }).Take(500).ToArray();
                    all["lights"] = pick((id, s) => id.StartsWith("light.") || id.StartsWith("switch.")); all["cameras"] = pick((id, s) => id.StartsWith("camera."));
                    all["temps"] = pick((id, s) => id.StartsWith("sensor.") && ServerWatch.Text(s, "attributes", "device_class") == "temperature");
                }
                catch (InvalidOperationException ex) { error = ex.Message; }
                catch (Exception ex) { error = L.T("Home Assistant no ha dado la lista. Revisa la dirección y la clave."); if (!(ex is WebException)) Log.Write("Lista de Home Assistant", ex); }
                monitor.Emit(new { type = "haList", error, all });
            });
        }

        void CameraLoop(string id)
        {
            int wait = 300;
            while (!stop.WaitOne(wait) && cfg.cameras.Any(c => c.id == id))
            {
                wait = 300;
                if (!Watching || !Ready) continue;
                try
                {
                    byte[] b = Call("GET", "/api/camera_proxy/" + id, null, true);
                    bool png = b.Length > 1 && b[0] == 0x89;
                    monitor.Emit(new { type = "haCam", id, src = "data:image/" + (png ? "png" : "jpeg") + ";base64," + Convert.ToBase64String(b) });
                    wait = focus == id ? 500 : 2000;
                }
                catch (Exception ex)
                {
                    if (!(ex is WebException)) Log.Write("Cámara " + id, ex);
                    monitor.Emit(new { type = "haCam", id, src = (string)null });
                    wait = 5000;
                }
            }
        }

        byte[] Call(string method, string path, string body, bool auth) { return Remote.Fetch(url + path, method, body, auth ? token : null); }

        public void Dispose() { stop.Set(); }
    }
}
