using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>
    /// Pestaña «Cine»: lo último añadido a Jellyfin y lo que está a medias. Se conecta con la Conexión rápida
    /// de Jellyfin: el usuario aprueba un código y no se escribe ninguna contraseña. Solo lee.
    /// </summary>
    internal sealed class CinemaWatch : IDisposable
    {
        const string File = "jellyfin.dat";
        /// <summary>Cómo se presenta ante Jellyfin. Las conexiones hechas antes de la 0.2 no guardaban su nombre de aparato, que era este.</summary>
        const string OldDevice = "wattrunner-pc";
        static readonly string ThisDevice = Product.Id.ToLowerInvariant() + "-" + Launcher.ShortId(Environment.MachineName).Substring(0, 8);
        static string WhoIs(string device) { return "MediaBrowser Client=\"Wattrunner\", Device=\"PC\", DeviceId=\"" + device + "\", Version=\"" + Product.Version + "\""; }
        const int MaxShown = 60;

        readonly Monitor monitor;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Dictionary<string, string> art = new Dictionary<string, string>();      // «id etiqueta» -> imagen; solo la usa el hilo
        volatile HashSet<string> known = new HashSet<string>();
        volatile string url, login, server, pending;      // pending: código a la espera de que lo aprueben
        // login = «clave|usuario|aparato»
        volatile bool rejected, full, asking;
        long seen = DateTime.MinValue.Ticks;

        public CinemaWatch(Monitor monitor, Config cfg)
        {
            this.monitor = monitor; url = cfg.UrlOf("cine", cfg.jellyfinUrl); login = Remote.LoadSecret(File);
            if (login != null && login.IndexOf('|') < 1) login = null;
            new Thread(Loop) { IsBackground = true, Name = "Cine" }.Start();
        }

        bool Watching { get { return (DateTime.UtcNow.Ticks - Interlocked.Read(ref seen)) / TimeSpan.TicksPerSecond < 25; } }

        public void SetConfig(Config c) { string to = c.UrlOf("cine", c.jellyfinUrl); if (to == url) return; url = to; rejected = false; server = null; full = true; wake.Set(); }

        /// <summary>«abrir» pide todo de nuevo, «conectar» empieza la conexión rápida, «salir» la olvida y vacío renueva la vigilancia.</summary>
        public void Command(string v)
        {
            Interlocked.Exchange(ref seen, DateTime.UtcNow.Ticks);
            if (v == "abrir") { full = true; Status(null); wake.Set(); }
            else if (v == "conectar") { if (asking) { Status(null); return; } asking = true; ThreadPool.QueueUserWorkItem(_ => { try { Connect(); } finally { pending = null; asking = false; } }); }
            else if (v == "salir") ThreadPool.QueueUserWorkItem(_ => Forget());
            else if (v == "web") Open(url + "/web/");
            else if (v == "codigo") Open(url + "/web/#/quickconnect");
            else if (v != null && known.Contains(v)) Open(url + "/web/#/details?id=" + v + (server == null ? "" : "&serverId=" + server));
        }

        void Open(string address)
        {
            if (string.IsNullOrEmpty(url)) return;
            var t = new Thread(() => { try { Launcher.ShellOpen(address); } catch (Exception ex) { Log.Write("No se pudo abrir Jellyfin", ex); } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        public void Status(string error)
        {
            if (error == null && pending != null) { monitor.Emit(new { type = "cineCode", code = pending }); return; }
            if (error == null) error = string.IsNullOrEmpty(url) ? "direccion" : login == null ? "conectar" : rejected ? "rechazada" : null;
            monitor.Emit(new { type = "cineStatus", linked = login != null, error });
        }

        // ---- Conexión rápida ----

        object Ask(string path, string method = "GET", string body = null, string auth = null)
        {
            return new JavaScriptSerializer { MaxJsonLength = 12 << 20 }.DeserializeObject(Encoding.UTF8.GetString(Remote.Fetch(url + path, method, body, auth ?? WhoIs(ThisDevice))));
        }

        void Connect()
        {
            try
            {
                object start = Ask("/QuickConnect/Initiate", "POST", "");
                string code = ServerWatch.Text(start, "Code"), secret = ServerWatch.Text(start, "Secret");
                if (code == null || secret == null) throw new InvalidDataException("Sin código");
                pending = code; Status(null);
                string check = "/QuickConnect/Connect?secret=" + Uri.EscapeDataString(secret);
                for (int i = 0; i < 100; i++)       // cinco minutos
                {
                    if (stop.WaitOne(3000)) return;
                    if (!(ServerWatch.Get(Ask(check), "Authenticated") is bool ok) || !ok) continue;
                    object user = Ask("/Users/AuthenticateWithQuickConnect", "POST", new JavaScriptSerializer().Serialize(new { Secret = secret }));
                    string t = ServerWatch.Text(user, "AccessToken") + "|" + ServerWatch.Text(user, "User", "Id");
                    if (t.StartsWith("|") || t.EndsWith("|")) throw new InvalidDataException("Sin clave"); t += "|" + ThisDevice;
                    string error = Remote.SaveSecret(File, ref t);
                    if (error != null) { Status(error); return; }
                    login = t; rejected = false; full = true; pending = null; Status(null); wake.Set(); KeyChanged?.Invoke(); return;
                }
                pending = null; Status(L.T("El código ha caducado."));
            }
            catch (Exception ex)
            {
                var r = (ex as WebException)?.Response as HttpWebResponse;
                if (!(ex is WebException)) Log.Write("Conexión rápida de Jellyfin", ex);
                Status(r != null && r.StatusCode == HttpStatusCode.NotFound ? L.T("El código ha caducado.") : r != null && r.StatusCode == HttpStatusCode.Unauthorized ? L.T("La Conexión rápida está desactivada en Jellyfin.") : L.T("No se ha podido conectar con Jellyfin en {0}.", url));
            }
        }

        void Forget()
        {
            string old = login; login = null; rejected = false; known = new HashSet<string>();
            try { System.IO.File.Delete(Path.Combine(Config.DataDir, File)); } catch (Exception ex) { Log.Write("No se pudo borrar " + File, ex); }
            if (old != null) try { Remote.Fetch(url + "/Sessions/Logout", "POST", "", Auth(old), 5000); } catch (Exception) { /* responde vacío, o Jellyfin está apagado */ }
            Status(null); KeyChanged?.Invoke();
        }

        public event Action KeyChanged; public bool HasKey { get { return login != null; } }
        static string Auth(string l) { var p = l.Split('|'); return WhoIs(p.Length > 2 ? p[2] : OldDevice) + ", Token=\"" + p[0] + "\""; }

        /// <summary>Lo guardado es «clave|usuario|aparato»; antes de la 0.2.0, sin el aparato.</summary>
        internal static string UserOf(string l) { var p = l.Split('|'); return p.Length > 1 ? p[1] : ""; }

        // ---- Lectura ----

        void Loop()
        {
            var both = new WaitHandle[] { stop, wake }; DateTime next = DateTime.MinValue; bool owed = false;      // lo pedido entero que falló
            while (WaitHandle.WaitAny(both, 3000) != 0)
            {
                if (!Watching || login == null || rejected || string.IsNullOrEmpty(url)) continue;
                if (!full && DateTime.UtcNow < next) continue;
                bool all = full || owed; full = false; next = DateTime.UtcNow.AddSeconds(60);
                try { Read(all); owed = false; }
                catch (Exception ex)
                {
                    next = DateTime.UtcNow.AddSeconds(10); owed = all;
                    var r = (ex as WebException)?.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) { rejected = true; Status(null); continue; }
                    if (!(ex is WebException)) Log.Write("Lectura de Jellyfin", ex);
                    Status(r != null ? L.T("Jellyfin ha respondido con el error {0}.", (int)r.StatusCode) : ex is WebException ? L.T("Jellyfin no responde en {0}.", url) : L.T("Jellyfin ha enviado datos que no entiendo."));
                }
            }
        }

        static bool IsId(string s) { return s != null && Regex.IsMatch(s, "^[0-9a-f]{32}$"); }
        static DateTime Date(object o)
        {
            DateTime d; return DateTime.TryParse(ServerWatch.Text(o, "DateCreated"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d : DateTime.MinValue;
        }
        static string Episode(object e)
        {
            double? s = ServerWatch.Num(e, "ParentIndexNumber"), n = ServerWatch.Num(e, "IndexNumber");
            return n == null ? null : (s == null ? "" : L.T("T{0}", s) + " ") + "E" + n;
        }

        void Read(bool all)
        {
            string l = login; if (l == null) return;
            string auth = Auth(l), user = "userId=" + UserOf(l);
            Func<string, List<object>> items = p => ServerWatch.List(Ask(p, "GET", null, auth), "Items");
            if (server == null) server = ServerWatch.Text(Ask("/System/Info/Public"), "Id");

            const string recent = "&recursive=true&sortBy=DateCreated&sortOrder=Descending&isMissing=false&enableTotalRecordCount=false";
            const string more = "&fields=DateCreated,Overview,Genres";
            var movies = items("/Items?" + user + recent + more + "&includeItemTypes=Movie&limit=40");
            var episodes = items("/Items?" + user + recent + "&fields=DateCreated&includeItemTypes=Episode&limit=400").Where(e => IsId(ServerWatch.Text(e, "SeriesId")))
                .GroupBy(e => ServerWatch.Text(e, "SeriesId")).Take(40).ToList();
            var series = new Dictionary<string, object>();
            if (episodes.Count > 0) foreach (object s in items("/Items?" + user + more + "&ids=" + string.Join(",", episodes.Select(g => g.Key)))) series[ServerWatch.Text(s, "Id") ?? ""] = s;
            var resume = items("/UserItems/Resume?" + user + "&mediaTypes=Video&limit=10&enableTotalRecordCount=false");
            var nextUp = items("/Shows/NextUp?" + user + "&limit=10&enableResumable=false&enableTotalRecordCount=false");

            var pictures = new Dictionary<string, string>();       // id de la imagen -> etiqueta
            Func<string, string, string> picture = (id, tag) => { if (!IsId(id) || tag == null || !Regex.IsMatch(tag, "^[0-9a-zA-Z]+$")) return null; pictures[id] = tag; return id; };

            var latest = movies.Where(m => IsId(ServerWatch.Text(m, "Id"))).Select(m => Card(m, "movie", Date(m), null, 0, picture))
                .Concat(episodes.Where(g => series.ContainsKey(g.Key)).Select(g =>
                {
                    DateTime last = g.Max(e => Date(e)); int fresh = g.Count(e => (last - Date(e)).TotalHours < 36);     // lo que llegó junto
                    return Card(series[g.Key], "series", last, Episode(g.OrderByDescending(e => Date(e)).First()), fresh, picture);
                }))
                .OrderByDescending(c => c.when).Take(MaxShown).ToList();

            var going = resume.Concat(nextUp).Where(i => IsId(ServerWatch.Text(i, "Id"))).GroupBy(i => ServerWatch.Text(i, "SeriesId") ?? ServerWatch.Text(i, "Id")).Select(g => g.First()).Take(12).Select(i =>
            {
                bool ep = ServerWatch.Text(i, "Type") == "Episode"; double? run = ServerWatch.Num(i, "RunTimeTicks"), pos = ServerWatch.Num(i, "UserData", "PlaybackPositionTicks");
                return new
                {
                    id = ServerWatch.Text(i, "Id"), name = ep ? ServerWatch.Text(i, "SeriesName") : ServerWatch.Text(i, "Name"), ep = ep ? Episode(i) : null, title = ep ? ServerWatch.Text(i, "Name") : null,
                    pct = run > 0 && pos > 0 ? (double?)Math.Round(100 * pos.Value / run.Value) : null, left = run > 0 ? (double?)Math.Round((run.Value - (pos ?? 0)) / 6e8) : null,
                    img = ep ? picture(ServerWatch.Text(i, "SeriesId"), ServerWatch.Text(i, "SeriesPrimaryImageTag")) : picture(ServerWatch.Text(i, "Id"), ServerWatch.Text(i, "ImageTags", "Primary"))
                };
            }).ToList();

            known = new HashSet<string>(latest.Select(c => c.id).Concat(going.Select(g => g.id)));
            monitor.Emit(new { type = "cineState", items = latest, going });

            // Las imágenes van en grupos pequeños: la lista se ve al momento y se van llenando
            var pack = new Dictionary<string, string>();
            foreach (var p in pictures)
            {
                if (stop.WaitOne(0) || login != l) return;
                string key = p.Key + " " + p.Value, img;
                if (art.TryGetValue(key, out img)) { if (!all) continue; }
                else
                {
                    try { byte[] b = Remote.Fetch(url + "/Items/" + p.Key + "/Images/Primary?fillWidth=260&fillHeight=390&quality=82&format=Jpg&tag=" + p.Value, "GET", null, auth); img = b.Length > 2 && b[0] == 0xFF && b[1] == 0xD8 ? "data:image/jpeg;base64," + Convert.ToBase64String(b) : null; }
                    catch (WebException) { img = null; }       // sin imagen sale el nombre
                    if (img == null) continue;
                    if (art.Count > 300) art.Clear();
                    art[key] = img;
                }
                pack[p.Key] = img;
                if (pack.Count == 8) { monitor.Emit(new { type = "cineArt", images = pack }); pack = new Dictionary<string, string>(); }
            }
            if (pack.Count > 0) monitor.Emit(new { type = "cineArt", images = pack });
        }

        sealed class CardInfo { public string id, kind, name, ep, about, img; public long when; public int fresh; public double? year, mins, score; public string[] genres; public bool seen; }

        static CardInfo Card(object o, string kind, DateTime when, string ep, int fresh, Func<string, string, string> picture)
        {
            string id = ServerWatch.Text(o, "Id"), about = Regex.Replace(ServerWatch.Text(o, "Overview") ?? "", "<[^>]+>", " ").Trim(); double? run = ServerWatch.Num(o, "RunTimeTicks");
            return new CardInfo
            {
                id = id, kind = kind, name = ServerWatch.Text(o, "Name") ?? L.T("Sin título"), ep = ep, fresh = fresh, about = about.Length > 900 ? about.Substring(0, 900) + "…" : about,
                img = picture(id, ServerWatch.Text(o, "ImageTags", "Primary")), when = when == DateTime.MinValue ? 0 : new DateTimeOffset(when).ToUnixTimeSeconds(), year = ServerWatch.Num(o, "ProductionYear"),
                mins = run > 0 ? (double?)Math.Round(run.Value / 6e8) : null, score = ServerWatch.Num(o, "CommunityRating"), genres = ServerWatch.List(o, "Genres").OfType<string>().Take(3).ToArray(), seen = ServerWatch.Get(o, "UserData", "Played") as bool? == true
            };
        }

        public void Dispose() { stop.Set(); }
    }
}
