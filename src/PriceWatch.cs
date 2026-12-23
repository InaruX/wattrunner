using System;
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
    /// <summary>Lo que cuesta un kWh ahora, hoy y mañana, según la tarifa de Ajustes: un precio fijo, tramos horarios propios, la regulada de España
    /// (PVPC, de Red Eléctrica; la de mañana sale sobre las 20:30) o la del mercado europeo de cada zona (Energy-Charts; sale a mediodía).
    /// A las dos últimas se les suman los impuestos aquí. No se envía ningún dato del usuario.</summary>
    internal sealed class PriceWatch : IDisposable
    {
        /// <summary>Un trozo del día con su precio final. «Name» es el del tramo, si lo hay.</summary>
        internal struct Slot { public long T; public double V; public string Name; }

        public const double ElectricityTax = 5.11269632;
        const string Spain = "https://apidatos.ree.es/es/datos/mercados/precios-mercados-tiempo-real?start_date={0}T00:00&end_date={0}T23:59&time_trunc=hour";
        const string Europe = "https://api.energy-charts.info/price?bzn={0}&start={1}&end={2}";
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        readonly Monitor monitor; readonly ManualResetEvent stop = new ManualResetEvent(false); readonly AutoResetEvent wake = new AutoResetEvent(false); readonly object gate = new object();
        readonly SortedDictionary<long, double> hours = new SortedDictionary<long, double>();      // inicio de la hora (UTC) → €/kWh sin impuestos
        readonly Dictionary<DateTime, DateTime> again = new Dictionary<DateTime, DateTime>();
        volatile Config cfg; string sent, source = ""; bool failed;

        public PriceWatch(Monitor monitor, Config cfg)
        {
            this.monitor = monitor; this.cfg = cfg; Open(); Tell(); new Thread(Loop) { IsBackground = true, Name = "Precio de la luz" }.Start();
        }

        public void SetConfig(Config c) { cfg = c; if (Source(c) != source) Open(); Tell(); wake.Set(); }

        /// <summary>De dónde salen los precios por horas; vacío si los pone el usuario.</summary>
        static string Source(Config c) { return c.priceMode == "pvpc" ? "pvpc" : c.priceMode == "mercado" ? c.zone : ""; }
        static string FileOf(string source) { return Path.Combine(Config.DataDir, source == "pvpc" ? "precios.json" : "precios-" + source + ".json"); }

        void Open()
        {
            lock (gate)
            {
                source = Source(cfg); hours.Clear(); again.Clear(); failed = false; if (source == "") return;
                try { foreach (var h in SafeFile.Read<Dictionary<string, double>>(FileOf(source)) ?? new Dictionary<string, double>()) hours[long.Parse(h.Key, CultureInfo.InvariantCulture)] = h.Value; }
                catch (Exception ex) { Log.Write("No se pudieron leer los precios guardados", ex); }
            }
        }

        static long Hour(DateTime utc) { return (long)Math.Floor((utc - Epoch).TotalHours) * 3600; }

        /// <summary>Del precio que se publica o se escribe al que se paga.</summary>
        internal static double Final(Config c, double v)
        {
            return c.priceMode == "pvpc" ? Math.Max(0, v * (1 + ElectricityTax / 100) * (1 + c.vat / 100)) : (c.priceMode == "mercado" ? v * c.fx + c.extra : v) * (1 + c.tax / 100);
        }

        static int Minutes(string hhmm) { return int.Parse(hhmm.Substring(0, 2), CultureInfo.InvariantCulture) * 60 + int.Parse(hhmm.Substring(3, 2), CultureInfo.InvariantCulture); }

        /// <summary>El tramo de una hora local: el primero de la lista que encaje, o null para el resto del tiempo.
        /// Uno que pasa de medianoche sigue siendo del día en que empieza: «viernes de 22 a 6» llega hasta el sábado a las 6.</summary>
        internal static Config.Period At(Config c, DateTime t)
        {
            foreach (var p in c.periods)
            {
                int a = Minutes(p.from), b = Minutes(p.to), m = t.Hour * 60 + t.Minute; bool late = a > b && m < b;
                if (a != b && !(a < b ? m >= a && m < b : m >= a || m < b)) continue;
                DateTime d = late ? t.Date.AddDays(-1) : t.Date; int month = d.Month;
                if (!(p.m1 <= p.m2 ? month >= p.m1 && month <= p.m2 : month >= p.m1 || month <= p.m2)) continue;
                bool off = Holiday(c.holidays, d), sat = d.DayOfWeek == DayOfWeek.Saturday, sun = d.DayOfWeek == DayOfWeek.Sunday || off;
                if (p.days == "all" || (p.days == "work" && !sat && !sun) || (p.days == "weekend" && (sat || sun)) || (p.days == "sat" && sat && !off) || (p.days == "sun" && sun)) return p;
            }
            return null;
        }
        /// <summary>«12-25» vale para todos los años y «2027-03-26», solo para ese.</summary>
        static bool Holiday(string list, DateTime d)
        {
            if (string.IsNullOrEmpty(list)) return false; var ci = CultureInfo.InvariantCulture;
            return list.Split(',').Select(x => x.Trim()).Any(x => x == d.ToString("MM-dd", ci) || x == d.ToString("yyyy-MM-dd", ci));
        }

        /// <summary>€/kWh de este momento con impuestos. Sin dato, la media del día más cercano que se conozca y, si no hay ninguno, el precio fijo.</summary>
        public double Now
        {
            get
            {
                var c = cfg; if (c.priceMode == "tramos") { var p = At(c, DateTime.Now); return Final(c, p == null ? c.price : p.price); }
                if (Source(c) == "") return Final(c, c.price);
                double v; lock (gate) return hours.TryGetValue(Hour(DateTime.UtcNow), out v) ? Final(c, v) : Mean;
            }
        }
        /// <summary>Precio medio, para el consumo del que no se sabe la hora.</summary>
        public double Mean
        {
            get
            {
                var c = cfg; var d = Day(c, DateTime.Today); if (d.Count > 0) return d.Average(x => x.V);
                lock (gate) return hours.Count == 0 ? c.priceMode == "tramos" || c.priceMode == "fijo" ? Final(c, c.price) : c.price : hours.Skip(Math.Max(0, hours.Count - 24)).Average(h => Final(c, h.Value));
            }
        }

        /// <summary>Los precios de un día, en orden. El del cambio de hora tiene 23 o 25 horas.</summary>
        internal List<Slot> Day(Config c, DateTime local)
        {
            var l = new List<Slot>(); DateTime a = local.Date.ToUniversalTime(), b = local.Date.AddDays(1).ToUniversalTime();
            if (c.priceMode == "tramos")
            {
                int step = Step(c);
                for (var t = a; t < b; t = t.AddSeconds(step)) { var p = At(c, t.ToLocalTime()); l.Add(new Slot { T = (long)(t - Epoch).TotalSeconds, V = Final(c, p == null ? c.price : p.price), Name = p == null ? "" : p.name }); }
                return l;
            }
            if (Source(c) == "") return l;
            long from = (long)(a - Epoch).TotalSeconds, to = (long)(b - Epoch).TotalSeconds;
            lock (gate) foreach (var h in hours) if (h.Key >= from && h.Key < to) l.Add(new Slot { T = h.Key, V = Final(c, h.Value), Name = "" });
            return l;
        }
        /// <summary>De hora en hora, o de media en media si algún tramo empieza a y media.</summary>
        static int Step(Config c) { return c.priceMode == "tramos" && c.periods.Any(p => p.from.EndsWith("30", StringComparison.Ordinal) || p.to.EndsWith("30", StringComparison.Ordinal)) ? 1800 : 3600; }

        void Loop()
        {
            var both = new WaitHandle[] { stop, wake };
            do
            {
                var c = cfg; string from = Source(c);
                try
                {
                    if (from != "")
                    {
                        DateTime now = DateTime.Now, t; var want = new List<DateTime> { now.Date }; if (now.TimeOfDay.TotalMinutes >= (from == "pvpc" ? 20 * 60 + 20 : 13 * 60)) want.Add(now.Date.AddDays(1));
                        foreach (var d in want)
                        {
                            lock (gate)
                            {
                                if (Day(c, d).Count >= 23 || (again.TryGetValue(d, out t) && now < t && now > t.AddMinutes(-20))) continue;
                                again[d] = now.AddMinutes(10);
                            }
                            Load(from, d);
                        }
                    }
                }
                catch (Exception ex) { failed = Day(c, DateTime.Today).Count == 0; lock (gate) foreach (var k in again.Keys.ToArray()) again[k] = DateTime.Now.AddMinutes(2); if ((ex as WebException)?.Response != null || !(ex is WebException)) Log.Write("Precio de la luz", ex); }
                Tell();
            }
            while (WaitHandle.WaitAny(both, 20000) != 0);
        }

        void Load(string from, DateTime day)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Func<DateTime, string> iso = d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            // La zona puede ir en otro huso que este PC: se piden también los días de al lado
            var r = (HttpWebRequest)WebRequest.Create(from == "pvpc" ? string.Format(Spain, iso(day)) : string.Format(Europe, from, iso(day.AddDays(-1)), iso(day.AddDays(1))));
            r.Accept = "application/json"; r.UserAgent = "Mozilla/5.0"; r.Timeout = r.ReadWriteTimeout = 15000; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            string text; using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) text = s.ReadToEnd();
            var got = from == "pvpc" ? Parse(text) : ParseEurope(text); if (got.Count == 0) { if (day <= DateTime.Today) failed = Day(cfg, day).Count == 0; return; }      // el de mañana aún no ha salido
            lock (gate)
            {
                if (from != source) return;      // se ha cambiado de tarifa mientras tanto
                foreach (var h in got) hours[h.Key] = h.Value;
                foreach (long old in hours.Keys.Where(k => k < Hour(DateTime.UtcNow.AddDays(-3))).ToArray()) hours.Remove(old);
                failed = false;
                if (!Program.Testing) SafeFile.Write(FileOf(from), hours.ToDictionary(h => h.Key.ToString(CultureInfo.InvariantCulture), h => h.Value));
            }
        }

        static Dictionary<long, double> ByHour(IEnumerable<KeyValuePair<DateTime, double>> all)
        {
            return all.Where(x => x.Value >= -5 && x.Value <= 20).GroupBy(x => Hour(x.Key)).ToDictionary(g => g.Key, g => g.Average(x => x.Value));
        }

        /// <summary>Si algún día se publica por cuartos de hora, se queda con la media de cada hora.</summary>
        internal static Dictionary<long, double> Parse(string json)
        {
            var root = new JavaScriptSerializer { MaxJsonLength = 4000000 }.Deserialize<Dictionary<string, object>>(json); object inc; var all = new List<KeyValuePair<DateTime, double>>();
            if (root != null && root.TryGetValue("included", out inc) && inc is System.Collections.ArrayList)
                foreach (Dictionary<string, object> i in (System.Collections.ArrayList)inc)
                {
                    if ((i["id"] as string) != "1001") continue;
                    foreach (Dictionary<string, object> v in (System.Collections.ArrayList)((Dictionary<string, object>)i["attributes"])["values"])
                        all.Add(new KeyValuePair<DateTime, double>(DateTimeOffset.Parse((string)v["datetime"], CultureInfo.InvariantCulture).UtcDateTime, Convert.ToDouble(v["value"], CultureInfo.InvariantCulture) / 1000));
                }
            return ByHour(all);
        }

        /// <summary>Energy-Charts da €/MWh por cuartos de hora.</summary>
        internal static Dictionary<long, double> ParseEurope(string json)
        {
            var root = new JavaScriptSerializer { MaxJsonLength = 4000000 }.Deserialize<Dictionary<string, object>>(json); object t, p; var all = new List<KeyValuePair<DateTime, double>>();
            if (root == null || !root.TryGetValue("unix_seconds", out t) || !root.TryGetValue("price", out p)) return ByHour(all);
            var at = (System.Collections.ArrayList)t; var v = (System.Collections.ArrayList)p;
            for (int i = 0; i < Math.Min(at.Count, v.Count); i++) if (v[i] != null) all.Add(new KeyValuePair<DateTime, double>(Epoch.AddSeconds(Convert.ToInt64(at[i])), Convert.ToDouble(v[i], CultureInfo.InvariantCulture) / 1000));
            return ByHour(all);
        }

        void Tell()
        {
            var c = cfg; Func<DateTime, object> f = d => Day(c, d).Select(h => new object[] { h.T, Math.Round(h.V, 5), h.Name }).ToArray();
            var o = new { type = "price", mode = c.priceMode, hourly = c.priceMode != "fijo", failed, step = Step(c), today = f(DateTime.Today), tomorrow = f(DateTime.Today.AddDays(1)) };
            string s = new JavaScriptSerializer().Serialize(o); lock (gate) { if (s == sent) return; sent = s; } monitor.Keep("price", o);
        }

        public void Dispose() { stop.Set(); }
    }
}
