using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>El tiempo de la ciudad escrita en Ajustes, de Open-Meteo (gratis y sin cuenta). Solo se le envían el nombre
    /// de la ciudad y sus coordenadas redondeadas. Sin ciudad no se conecta a nada.</summary>
    internal sealed class WeatherWatch : IDisposable
    {
        public sealed class Place { public string Name; public double Lat, Lon; }
        internal static string Find = "https://geocoding-api.open-meteo.com/v1/search?count=100&format=json&language=";
        internal static string Forecast = "https://api.open-meteo.com/v1/forecast?current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day"
            + "&hourly=temperature_2m,precipitation_probability,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&timeformat=unixtime&forecast_days=7";
        static readonly TimeSpan Every = TimeSpan.FromMinutes(15), Retry = TimeSpan.FromMinutes(2);
        readonly Monitor monitor; readonly ManualResetEvent stop = new ManualResetEvent(false); readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile string city;
        /// <summary>El país que tiene puesto Windows: a igual nombre se prefieren sus ciudades.</summary>
        internal static string Here = Region();
        static string Region() { try { return RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { return ""; } }      // Windows con una región sin país

        public WeatherWatch(Monitor monitor, Config cfg)
        {
            this.monitor = monitor; city = cfg.city; new Thread(Loop) { IsBackground = true, Name = "El tiempo" }.Start();
        }
        public void SetConfig(Config c) { if (c.city == city) return; city = c.city; wake.Set(); }

        void Loop()
        {
            string known = null; Place place = null; object data = null; var both = new WaitHandle[] { stop, wake }; TimeSpan wait;
            do
            {
                string want = city, error = null; wait = Every;
                if (want != known) { known = want; place = null; data = null; if (want != "") Tell(want, null, null, null); }
                try
                {
                    if (want == "") wait = Timeout.InfiniteTimeSpan;
                    else
                    {
                        if (place == null) place = Pick(Get(Find + L.Lang + "&name=" + Uri.EscapeDataString(want.Split(',')[0].Trim())), want);
                        if (place == null) { error = "ciudad"; wait = Timeout.InfiniteTimeSpan; }
                        else data = Shape(Get(Forecast + string.Format(CultureInfo.InvariantCulture, "&latitude={0:0.00}&longitude={1:0.00}", place.Lat, place.Lon)));
                    }
                }
                catch (Exception ex) { error = "red"; wait = Retry; if (!(ex is WebException)) Log.Write("El tiempo", ex); }
                if (want == city) Tell(want, place, data, error);
            }
            while (WaitHandle.WaitAny(both, wait) != 0);
        }

        void Tell(string want, Place p, object data, string error) { monitor.Keep("weather", new { type = "weather", city = want, place = p == null ? null : p.Name, error, data }); }

        static Dictionary<string, object> Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "Mozilla/5.0"; r.Timeout = r.ReadWriteTimeout = 12000; r.AutomaticDecompression = DecompressionMethods.GZip;
            using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return new JavaScriptSerializer { MaxJsonLength = 4000000 }.Deserialize<Dictionary<string, object>>(s.ReadToEnd());
        }

        /// <summary>El nombre sin el artículo de delante, o null si no lleva.</summary>
        internal static string Article(string s)
        {
            string t = s.Split(',')[0].Trim(); int i = t.IndexOf(' '); return i > 0 && new[] { "a", "o", "la", "el", "l'", "los", "las" }.Contains(Plain(t.Substring(0, i))) ? t.Substring(i + 1).Trim() : null;
        }

        static string Plain(string s)
        {
            return new string((s ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        }

        /// <summary>«Toledo» es el del país de Windows. Para otro se escribe «Toledo, Ohio» o «Toledo, Estados Unidos».</summary>
        internal static Place Pick(Dictionary<string, object> root, string want)
        {
            object list; if (root == null || !root.TryGetValue("results", out list) || !(list is ArrayList)) return null;
            Func<Dictionary<string, object>, string, string> f = (d, k) => { object v; return d.TryGetValue(k, out v) ? v as string : null; };
            Func<Dictionary<string, object>, double> people = d => { object v; return d.TryGetValue("population", out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0; };
            string[] parts = want.Split(new[] { ',' }, 2); string name = Plain(parts[0]), rest = parts.Length > 1 ? Plain(parts[1]) : "";
            var all = ((ArrayList)list).OfType<Dictionary<string, object>>();
            if (rest != "") all = all.Where(d => new[] { "country", "country_code", "admin1", "admin2", "admin3" }.Any(k => Plain(f(d, k)).Contains(rest)));
            // «Palma», «Santiago» o «A Coruña» (viene como «La Coruña»): antes la ciudad grande del país que lleva ese nombre que un pueblo que se llama justo así
            Func<Dictionary<string, object>, bool> known = d => f(d, "country_code") == Here && people(d) >= 20000 && (" " + Plain(f(d, "name")) + " ").Contains(" " + (Article(name) ?? name) + " ");
            var best = all.OrderByDescending(d => rest == "" && known(d)).ThenByDescending(d => rest == "" && known(d) ? people(d) : 0).ThenByDescending(d => Plain(f(d, "name")) == name).ThenByDescending(d => f(d, "country_code") == Here).ThenByDescending(people).FirstOrDefault();
            if (best == null) return null;
            string zone = f(best, "country_code") == Here ? f(best, "admin2") ?? f(best, "admin1") : f(best, "country"), n = f(best, "name"); if (zone != null) zone = zone.Replace("Provincia de ", "");
            return new Place { Name = zone == null || zone == n ? n : n + ", " + zone, Lat = Convert.ToDouble(best["latitude"], CultureInfo.InvariantCulture), Lon = Convert.ToDouble(best["longitude"], CultureInfo.InvariantCulture) };
        }

        static object[][] Rows(Dictionary<string, object> d, params string[] keys)
        {
            var c = keys.Select(k => (ArrayList)d[k]).ToArray(); return Enumerable.Range(0, c.Min(x => x.Count)).Select(i => c.Select(x => x[i]).ToArray()).ToArray();
        }
        static object Shape(Dictionary<string, object> r)
        {
            var n = (Dictionary<string, object>)r["current"];
            return new
            {
                at = n["time"], t = n["temperature_2m"], feels = n["apparent_temperature"], hum = n["relative_humidity_2m"], wind = n["wind_speed_10m"], code = n["weather_code"], day = n["is_day"], zone = r["timezone"],
                hours = Rows((Dictionary<string, object>)r["hourly"], "time", "temperature_2m", "precipitation_probability", "weather_code", "is_day").Take(72).ToArray(),
                days = Rows((Dictionary<string, object>)r["daily"], "time", "weather_code", "temperature_2m_max", "temperature_2m_min", "precipitation_probability_max")
            };
        }

        public void Dispose() { stop.Set(); }
    }
}
