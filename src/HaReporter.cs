using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Wattrunner
{
    /// <summary>
    /// Envía los datos del PC a Home Assistant como un aparato más (integración mobile_app). Solo sale información:
    /// no recibe órdenes. No se mandan los programas abiertos.
    /// </summary>
    internal sealed class HaReporter : IDisposable
    {
        sealed class Sensor { public string Id, Name, Class, Unit, State, Icon, Type = "sensor"; }
        static readonly Sensor[] Sensors =
        {
            new Sensor { Id = "consumo", Name = "Consumo", Class = "power", Unit = "W", State = "measurement", Icon = "mdi:flash" },
            new Sensor { Id = "energia", Name = "Energía", Class = "energy", Unit = "kWh", State = "total_increasing", Icon = "mdi:lightning-bolt" },
            new Sensor { Id = "temp_cpu", Name = "Temperatura CPU", Class = "temperature", Unit = "°C", State = "measurement", Icon = "mdi:thermometer" },
            new Sensor { Id = "temp_gpu", Name = "Temperatura gráfica", Class = "temperature", Unit = "°C", State = "measurement", Icon = "mdi:thermometer" },
            new Sensor { Id = "uso_cpu", Name = "Uso CPU", Unit = "%", State = "measurement", Icon = "mdi:cpu-64-bit" },
            new Sensor { Id = "uso_gpu", Name = "Uso gráfica", Unit = "%", State = "measurement", Icon = "mdi:expansion-card" },
            new Sensor { Id = "uso_ram", Name = "Uso RAM", Unit = "%", State = "measurement", Icon = "mdi:memory" },
            new Sensor { Id = "bomba", Name = "Bomba", Unit = "rpm", State = "measurement", Icon = "mdi:pump" },
            new Sensor { Id = "encendido", Name = "Encendido", Class = "power", Icon = "mdi:desktop-tower", Type = "binary_sensor" }
        };
        const string File = "ha-pc.dat";
        const int Every = 30000;

        readonly Monitor monitor;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object gate = new object();
        volatile string url, name; volatile bool on, asleep, ended;
        string hook; bool registered, asked; int mute; volatile bool gone, renew;

        public HaReporter(Monitor monitor, Config cfg)
        {
            this.monitor = monitor; url = cfg.UrlOf("casa", cfg.haUrl); name = cfg.deviceName; on = asked = cfg.haReport; hook = Remote.LoadSecret(File);
            if (Program.Testing) return;
            SystemEvents.SessionEnding += OnEnding; SystemEvents.PowerModeChanged += OnPower;
            new Thread(Loop) { IsBackground = true, Name = "Envío a Home Assistant" }.Start();
        }

        /// <summary>Quitar la casilla y volver a ponerla crea el aparato otra vez, si Home Assistant ya no tiene el de antes.</summary>
        public void SetConfig(Config c)
        {
            if (c.haReport && !asked && gone) renew = true;
            url = c.UrlOf("casa", c.haUrl); name = c.deviceName; on = asked = c.haReport; wake.Set();
        }

        void OnEnding(object s, SessionEndingEventArgs e) { ended = true; Last(e.Reason == SessionEndReasons.SystemShutdown); }
        void OnPower(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) { asleep = true; Last(true); }
            else if (e.Mode == PowerModes.Resume) { asleep = false; wake.Set(); }
        }

        void Loop()
        {
            var both = new WaitHandle[] { stop, wake };
            int wait = 8000;            // deja que haya lecturas antes del primer envío
            while (WaitHandle.WaitAny(both, wait) != 0)
            {
                wait = Every;
                string token = Remote.LoadSecret("ha.dat");
                if (!on || asleep || ended || string.IsNullOrEmpty(url)) continue;
                try
                {
                    var data = monitor.TakeReport();
                    if (data == null) continue;
                    lock (gate)
                    {
                        if (renew) { renew = gone = registered = false; mute = 0; hook = null; }
                        if (hook == null) { if (token == null) continue; SignUp(token); }
                        if (!registered) { foreach (var s in Sensors) Register(s, data[s.Id]); registered = true; }
                        else foreach (string id in Update(data)) Register(Sensors.First(s => s.Id == id), data[id]);
                    }
                }
                catch (Exception ex)
                {
                    var r = (ex as WebException)?.Response as HttpWebResponse;
                    // Borrado en Home Assistant: se respeta y no se vuelve a crear solo.
                    if (r != null && r.StatusCode == HttpStatusCode.Gone) { gone = true; on = false; }
                    if (r != null || !(ex is WebException)) Log.Write("Envío a Home Assistant", ex);
                    wait = 60000;
                }
            }
        }

        void SignUp(string token)
        {
            var js = new JavaScriptSerializer();
            string body = js.Serialize(new
            {
                device_id = Guid.NewGuid().ToString("N"), app_id = "wattrunner", app_name = Product.Name, app_version = Product.Version, device_name = name,
                manufacturer = "Wattrunner", model = "PC", os_name = "Windows", os_version = Environment.OSVersion.Version.ToString(), supports_encryption = false
            });
            var a = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Remote.Fetch(url + "/api/mobile_app/registrations", "POST", body, token)));
            string id = a["webhook_id"] as string, error = Remote.SaveSecret(File, ref id);
            hook = id;
            if (error != null) { on = false; throw new InvalidOperationException(error); }     // sin guardarlo se crearía un aparato nuevo en cada arranque
        }

        string Send(string type, object data, int timeout = 10000)
        {
            string body = new JavaScriptSerializer().Serialize(new { type, data });
            return Encoding.UTF8.GetString(Remote.Fetch(url + "/api/webhook/" + hook, "POST", body, null, timeout));
        }

        void Register(Sensor s, object value)
        {
            var d = new Dictionary<string, object> { { "unique_id", s.Id }, { "name", L.T(s.Name) }, { "type", s.Type }, { "state", value }, { "icon", s.Icon } };
            if (s.Class != null) d["device_class"] = s.Class;
            if (s.Unit != null) d["unit_of_measurement"] = s.Unit;
            if (s.State != null) d["state_class"] = s.State;
            // Mientras Home Assistant arranca responde vacío; si sigue así diez minutos es que no conoce el aparato
            bool empty = Send("register_sensor", d).Length == 0; mute = empty ? mute + 1 : 0; if (mute >= 10) gone = true; if (!empty) gone = false;
            if (empty) throw new WebException("Home Assistant aún no acepta datos");
        }

        /// <summary>Devuelve los sensores que Home Assistant dice no conocer.</summary>
        List<string> Update(Dictionary<string, object> data, int timeout = 10000)
        {
            string a = Send("update_sensor_states", Sensors.Select(s => new { unique_id = s.Id, type = s.Type, icon = s.Icon, state = data[s.Id] }).ToArray(), timeout);
            var r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(a) ?? new Dictionary<string, object>();
            return r.Where(x => { var d = x.Value as Dictionary<string, object>; return d != null && d.ContainsKey("success") && Equals(d["success"], false); }).Select(x => x.Key).Where(k => Sensors.Any(s => s.Id == k)).ToList();
        }

        /// <summary>Último aviso: sin lecturas, para que no se quede el dato viejo. La energía se conserva.</summary>
        void Last(bool off)
        {
            if (!on || hook == null || !registered || !System.Threading.Monitor.TryEnter(gate, 1500)) return;
            try
            {
                var d = Sensors.ToDictionary(s => s.Id, s => (object)null);
                d["energia"] = monitor.TotalEnergy; d["consumo"] = off ? (object)0 : null; d["encendido"] = off ? (object)false : null;
                Update(d, 2500);
            }
            catch (Exception) { /* el PC se está apagando: no hay más que hacer */ }
            finally { System.Threading.Monitor.Exit(gate); }
        }

        public void Dispose()
        {
            if (Program.Testing) return;
            stop.Set(); SystemEvents.SessionEnding -= OnEnding; SystemEvents.PowerModeChanged -= OnPower;
            if (!ended) Last(false);
        }
    }
}
