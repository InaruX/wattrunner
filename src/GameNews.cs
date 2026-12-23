using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Noticias y parches de los juegos de Steam, de su servicio público (sin cuenta ni clave). Solo se envía el número del juego,
    /// y solo al abrir la pestaña Juegos. Cada juego se pregunta como mucho una vez cada tres horas.
    /// </summary>
    internal sealed class GameNews : IDisposable
    {
        public sealed class Item { public string id, t, url; public long at; public bool patch; }
        sealed class Entry { public DateTime Next; public List<Item> List = new List<Item>(); }

        internal static Func<string, string> Get = Download;
        internal const string Api = "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?format=json&count=15&maxlength=1&feeds=steam_community_announcements&appid=";
        static readonly Regex Patch = new Regex(@"\b(patch(es|ed)?|hot-?fix(es)?|bug ?fix(es)?|update notes|release notes|changelog|parche|notas de la versión)\b|\b(v|version |update )\d+\.\d", RegexOptions.IgnoreCase);
        static readonly Regex Safe = new Regex(@"^https://(steamstore-a\.akamaihd\.net|store\.steampowered\.com|steamcommunity\.com)/[\w\-./%?=&]*$", RegexOptions.IgnoreCase);
        readonly Monitor monitor; readonly AutoResetEvent wake = new AutoResetEvent(false); readonly object gate = new object();
        readonly Dictionary<string, Entry> known = new Dictionary<string, Entry>(); List<string> wanted = new List<string>(); volatile bool on, closing;

        public GameNews(Monitor monitor, Config cfg) { this.monitor = monitor; SetConfig(cfg); new Thread(Loop) { IsBackground = true, Name = "Novedades", Priority = ThreadPriority.BelowNormal }.Start(); }
        public void SetConfig(Config c) { on = c.gameNews && c.Tab("juegos"); }
        public void Dispose() { closing = true; wake.Set(); }

        /// <summary>ids del diario: «s» y el número de Steam. Los demás no tienen noticias.</summary>
        public void Want(IEnumerable<string> ids)
        {
            if (!on) return;
            lock (gate) wanted = ids.Where(i => Regex.IsMatch(i, @"^s\d{1,10}$")).Distinct().Take(60).ToList();
            wake.Set();
        }

        void Loop()
        {
            while (!closing)
            {
                wake.WaitOne(); List<string> todo; var ready = new Dictionary<string, object>(); lock (gate) todo = wanted;
                foreach (string id in todo) { Entry e; if (known.TryGetValue(id, out e)) ready[id] = Row(e); }
                if (ready.Count > 0) monitor.Emit(new { type = "gameNews", items = ready });
                int bad = 0;
                foreach (string id in todo)
                {
                    if (closing || !on || bad >= 3) break; Entry e;      // sin internet no se insiste con todos
                    lock (gate) if (!known.TryGetValue(id, out e)) known[id] = e = new Entry(); if (DateTime.UtcNow < e.Next) continue;
                    try { var l = Parse(Get(Api + id.Substring(1))); lock (gate) e.List = l; e.Next = DateTime.UtcNow.AddHours(3); bad = 0; monitor.Emit(new { type = "gameNews", items = new Dictionary<string, object> { { id, Row(e) } } }); }
                    catch (Exception ex)
                    {
                        var w = ex as WebException; var r = w == null ? null : w.Response as HttpWebResponse; bool refused = r != null && (int)r.StatusCode < 500 && (int)r.StatusCode != 429;      // juegos retirados: no hay noticias, y no es un fallo de red
                        e.Next = refused ? DateTime.UtcNow.AddHours(3) : DateTime.UtcNow.AddMinutes(5); if (!refused) bad++; if (w == null) Log.Write("Novedades de " + id, ex);
                    }
                    Thread.Sleep(150);
                }
            }
        }

        static object Row(Entry e) { return e.List.Select(i => new object[] { i.id, i.at, i.t, i.patch }).ToArray(); }

        internal static List<Item> Parse(string json)
        {
            var list = new List<Item>(); var root = new JavaScriptSerializer { MaxJsonLength = 4000000 }.DeserializeObject(json) as Dictionary<string, object>; object a, n;
            if (root == null || !root.TryGetValue("appnews", out a) || !(a is Dictionary<string, object>) || !((Dictionary<string, object>)a).TryGetValue("newsitems", out n) || !(n is IEnumerable)) return list;
            foreach (var d in ((IEnumerable)n).OfType<Dictionary<string, object>>())
            {
                Func<string, object> f = k => { object v; return d.TryGetValue(k, out v) ? v : null; }; long at;
                string id = f("gid") as string, url = f("url") as string, t = Regex.Replace(WebUtility.HtmlDecode(f("title") as string ?? ""), @"\s+", " ").Trim();
                if (id == null || !Regex.IsMatch(id, @"^\d{1,24}$") || url == null || !Safe.IsMatch(url) || t == "" || !long.TryParse(Convert.ToString(f("date")), out at)) continue;
                var tags = f("tags") as IEnumerable; list.Add(new Item { id = id, url = url, at = at, t = t.Length > 140 ? t.Substring(0, 139) + "…" : t, patch = tags != null && tags.OfType<string>().Contains("patchnotes") || Patch.IsMatch(t) });
            }
            return list.OrderByDescending(i => i.at).ToList();
        }

        /// <summary>La dirección de una noticia ya leída, o null. v es «juego-noticia»: la página nunca manda direcciones.</summary>
        internal string UrlOf(string v)
        {
            string[] p = (v ?? "").Split('-'); Entry e; if (p.Length != 2) return null;
            lock (gate) return known.TryGetValue(p[0], out e) ? e.List.Where(i => i.id == p[1]).Select(i => i.url).FirstOrDefault() : null;
        }
        public void Open(string v)
        {
            string url = UrlOf(v); if (url == null) return;
            var t = new Thread(() => { try { Launcher.ShellOpen(url); } catch (Exception ex) { Log.Write("Abrir una noticia", ex); } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        static string Download(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "Mozilla/5.0"; r.Timeout = r.ReadWriteTimeout = 12000; r.AutomaticDecompression = DecompressionMethods.GZip;
            using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }
    }
}
