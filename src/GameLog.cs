using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>
    /// Diario de juego: detecta cuándo hay un juego abierto y apunta cuánto dura la partida, lo que gasta
    /// el PC entero mientras tanto y las temperaturas. Todo se queda en data\partidas.json.
    /// </summary>
    internal sealed class GameLog : IDisposable
    {
        public sealed class Session
        {
            public string id { get; set; }
            public long start { get; set; }
            public long end { get; set; }
            public double secs { get; set; }
            public double front { get; set; }       // con el juego delante
            public double kwh { get; set; }
            public double eur { get; set; }
            public double cpuSum { get; set; }
            public double cpuSecs { get; set; }
            public double cpuMax { get; set; }
            public double gpuSum { get; set; }
            public double gpuSecs { get; set; }
            public double gpuMax { get; set; }
            public double fpsSum { get; set; }
            public double fpsSecs { get; set; }     // solo con el juego delante: minimizado muchos se frenan
            public Dictionary<string, double> days { get; set; } = new Dictionary<string, double>();   // una partida puede cruzar la medianoche
        }
        public sealed class Known { public string name { get; set; } public string icon { get; set; } }
        public sealed class Book
        {
            public List<Session> sessions { get; set; } = new List<Session>();
            public Dictionary<string, Known> games { get; set; } = new Dictionary<string, Known>();
        }

        const int MinSecs = 120, JoinSecs = 600;     // menos de 2 min no es una partida; reabrir antes de 10 la continúa
        static readonly Regex NotTheGame = new Regex(@"launcher|crash|unins|setup|install|updat|helper|cheat|battleye|beservice|redist|dxweb|overlay|config|settings|server|mod.?manager|workshop", RegexOptions.IgnoreCase);
        internal static volatile Regex GameFolder = Folders("Games");
        /// <summary>Las carpetas donde se guardan juegos, separadas por comas.</summary>
        internal static Regex Folders(string names)
        {
            var l = (names ?? "").Split(',').Select(n => n.Trim().Trim('\\')).Where(n => n != "").Select(Regex.Escape).ToArray();
            return new Regex(l.Length == 0 ? "(?!)" : @"^(.*\\(?:" + string.Join("|", l) + @")\\([^\\]+)\\)", RegexOptions.IgnoreCase);
        }
        volatile bool diary;
        public void SetConfig(Config c) { diary = c.gameDiary && c.Tab("juegos"); GameFolder = Folders(c.gameDirs); rootsUsed = null; }

        readonly Monitor monitor; readonly Launcher launcher;
        public volatile bool Playing;
        readonly FrameWatch frames = new FrameWatch();
        readonly object gate = new object();
        readonly Book book;
        readonly Dictionary<string, Session> open = new Dictionary<string, Session>();
        readonly HashSet<string> joined = new HashSet<string>();      // las que siguen una partida ya guardada: no se pierden aunque se apague el diario
        Dictionary<string, Launcher.GameRoot> found = new Dictionary<string, Launcher.GameRoot>();
        List<Launcher.GameRoot> rootsUsed;
        DateTime lastSave = DateTime.UtcNow;

        static string FilePath { get { return Path.Combine(Config.DataDir, "partidas.json"); } }

        public GameLog(Monitor monitor, Launcher launcher, Config cfg)
        {
            SetConfig(cfg);
            this.monitor = monitor; this.launcher = launcher;
            book = SafeFile.Read<Book>(FilePath) ?? new Book();
            book.sessions = book.sessions ?? new List<Session>(); book.games = book.games ?? new Dictionary<string, Known>();      // un archivo a medias
            book.sessions.RemoveAll(s => s == null || s.id == null || s.days == null);
            foreach (string id in book.games.Where(g => g.Value == null).Select(g => g.Key).ToList()) book.games.Remove(id);
            monitor.Ticked = Tick;
        }

        static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }

        /// <summary>Lo llama el motor en cada lectura, una vez por segundo.</summary>
        void Tick(List<AppUsage> apps, double wall, double? cpuTemp, double? gpuTemp, double dt)
        {
            if (dt <= 0 || dt > 10) return;       // tras una suspensión no se inventa tiempo
            var playing = new Dictionary<string, AppUsage>(); var names = new Dictionary<string, Launcher.GameRoot>();
            foreach (var a in apps)
            {
                if (a.Path == null) continue;
                var g = Match(a.Path);
                if (g == null || !(a.Open || open.ContainsKey(g.Id))) continue;
                AppUsage had;
                if (!playing.TryGetValue(g.Id, out had) || a.Gpu > had.Gpu) playing[g.Id] = a;
                names[g.Id] = g;
            }
            Playing = playing.Count > 0; if (!Program.Testing) frames.Watch(Playing);
            if (playing.Count == 0 && open.Count == 0) return;

            int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            KeyValuePair<string, string> owner; string frontApp = monitor.Owners != null && monitor.Owners.TryGetValue(pid, out owner) ? owner.Key : null;
            string front = playing.Where(p => p.Value.Id == frontApp).Select(p => p.Key).FirstOrDefault();
            // Con dos juegos abiertos, el gasto del PC se apunta a uno solo: el de delante o el que más usa la gráfica
            string payer = front ?? playing.OrderByDescending(p => p.Value.Gpu).Select(p => p.Key).FirstOrDefault();
            string app = payer == null ? null : playing[payer].Id; var owners = monitor.Owners; KeyValuePair<string, string> o;
            var fps = app == null ? null : frames.Read(id => owners.TryGetValue(id, out o) && o.Key == app);
            bool closed = false;

            lock (gate)
            {
                foreach (var p in playing)
                {
                    Session s;
                    if (!open.TryGetValue(p.Key, out s))
                    {
                        s = book.sessions.LastOrDefault(x => x.id == p.Key);
                        if (s != null && diary && Now - s.end < JoinSecs) { book.sessions.Remove(s); joined.Add(p.Key); }
                        else s = new Session { id = p.Key, start = Now };
                        open[p.Key] = s;
                        Known k; string icon = book.games.TryGetValue(p.Key, out k) ? k.icon : null;
                        book.games[p.Key] = new Known { name = names[p.Key].Name, icon = icon ?? ProcessSampler.IconData(p.Value.Path) };
                        closed = true;      // la lista cambia: hay que volver a enviarla
                    }
                    s.end = Now; s.secs += dt;
                    string day = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); double d; s.days.TryGetValue(day, out d); s.days[day] = d + dt;
                    if (p.Key == front) s.front += dt;
                    if (p.Key != payer) continue;
                    if (fps != null && p.Key == front) { s.fpsSum += fps.Fps * dt; s.fpsSecs += dt; }
                    double kwh = wall * dt / 3600000; s.kwh += kwh; s.eur += kwh * monitor.Price;
                    if (cpuTemp.HasValue) { s.cpuSum += cpuTemp.Value * dt; s.cpuSecs += dt; s.cpuMax = Math.Max(s.cpuMax, cpuTemp.Value); }
                    if (gpuTemp.HasValue) { s.gpuSum += gpuTemp.Value * dt; s.gpuSecs += dt; s.gpuMax = Math.Max(s.gpuMax, gpuTemp.Value); }
                }
                foreach (string id in open.Keys.Where(k => !playing.ContainsKey(k)).ToList()) { Close(id); closed = true; }
                if (closed || (DateTime.UtcNow - lastSave).TotalSeconds > 60) Save();
            }
            if (closed) Send();
            object[] now; lock (gate) now = open.Values.Select(Row).ToArray();
            monitor.Emit(new { type = "gameNow", now, fps = fps == null ? null : new { id = payer, v = Math.Round(fps.Fps), low = Math.Round(fps.Low) } });
        }

        void Close(string id)
        {
            var s = open[id]; open.Remove(id); bool kept = joined.Remove(id);
            if (s.secs >= MinSecs && (diary || kept)) book.sessions.Add(s);
            else if (!book.sessions.Any(x => x.id == id)) book.games.Remove(id);
        }

        /// <summary>A qué juego pertenece un ejecutable, o null si no es un juego.</summary>
        DateTime renew; HashSet<string> known;      // Windows puede tardar en apuntar que un programa nuevo es un juego
        Launcher.GameRoot Match(string path)
        {
            var roots = launcher.Roots;
            if (roots != rootsUsed || DateTime.UtcNow >= renew) { rootsUsed = roots; renew = DateTime.UtcNow.AddMinutes(1); known = null; found = new Dictionary<string, Launcher.GameRoot>(StringComparer.OrdinalIgnoreCase); }
            Launcher.GameRoot g;
            if (found.TryGetValue(path, out g)) return g;
            return found[path] = Find(path, roots, () => known ?? (known = Launcher.KnownGames()));
        }

        static Launcher.GameRoot Find(string path, List<Launcher.GameRoot> roots, Func<HashSet<string>> known)
        {
            var g = roots.FirstOrDefault(r => path.Equals(r.Exe, StringComparison.OrdinalIgnoreCase)); if (g != null) return g;      // lo ha elegido el usuario
            if (NotTheGame.IsMatch(Path.GetFileNameWithoutExtension(path))) return null;
            g = roots.Where(r => path.StartsWith(r.Root, StringComparison.OrdinalIgnoreCase)).OrderByDescending(r => r.Root.Length).FirstOrDefault();
            if (g != null) return g.Ignore ? null : g;
            var m = GameFolder.Match(path);       // en una carpeta de juegos, aunque no tenga acceso directo
            if (m.Success) return new Launcher.GameRoot { Id = "x" + Launcher.ShortId(m.Groups[1].Value.ToLowerInvariant()), Name = m.Groups[2].Value, Root = m.Groups[1].Value };
            if (!known().Contains(path)) return null;
            string name = Path.GetFileNameWithoutExtension(path);
            if (path.IndexOf("minecraft", StringComparison.OrdinalIgnoreCase) >= 0) name = "Minecraft";
            else try { string p = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductName; if (!string.IsNullOrWhiteSpace(p) && p.Trim().Length <= 60) name = p.Trim(); } catch (Exception) { /* vale el del archivo */ }
            return new Launcher.GameRoot { Id = "x" + Launcher.ShortId(path.ToLowerInvariant()), Name = name, Root = path };
        }

        // Mismo orden que ROW en juegos.js
        static object Row(Session s)
        {
            return new object[] { s.id, s.start, s.end, Math.Round(s.secs), Math.Round(s.front), Math.Round(s.kwh, 5), Math.Round(s.eur, 5),
                s.cpuSecs > 0 ? (object)Math.Round(s.cpuSum / s.cpuSecs) : null, s.cpuSecs > 0 ? (object)s.cpuMax : null,
                s.gpuSecs > 0 ? (object)Math.Round(s.gpuSum / s.gpuSecs) : null, s.gpuSecs > 0 ? (object)s.gpuMax : null,
                s.days.ToDictionary(d => d.Key, d => Math.Round(d.Value)), s.fpsSecs >= 30 ? (object)Math.Round(s.fpsSum / s.fpsSecs) : null };
        }

        /// <summary>El diario entero, para quien abra la pestaña.</summary>
        public void Send()
        {
            object[] rows, now; Dictionary<string, Known> games;
            lock (gate) { rows = book.sessions.Select(Row).ToArray(); now = open.Values.Select(Row).ToArray(); games = new Dictionary<string, Known>(book.games); }
            var steam = launcher.SteamHours();
            var art = games.ToDictionary(g => g.Key, g => new { g.Value.name, img = launcher.Art(g.Key) ?? g.Value.icon });
            monitor.Emit(new { type = "gameLog", sessions = rows, now, games = art, steam });
        }

        /// <summary>Los del diario y los de Steam instalados.</summary>
        public List<string> Ids() { List<string> l; lock (gate) l = book.games.Keys.ToList(); return launcher.Roots.Where(r => r.Id != null).Select(r => r.Id).Concat(l).Distinct().ToList(); }

        public string NameOf(string id)
        {
            lock (gate) { Known k; if (book.games.TryGetValue(id, out k)) return k.name; }
            var g = launcher.Roots.FirstOrDefault(r => r.Id == id); return g == null ? null : g.Name;
        }

        void Save()
        {
            lastSave = DateTime.UtcNow;
            if (Program.Testing || !diary) return;
            try
            {
                // Las partidas abiertas también se guardan: si se va la luz, no se pierden
                var all = new Book { games = book.games, sessions = book.sessions.Concat(open.Values.Where(s => s.secs >= MinSecs)).ToList() };
                SafeFile.Write(FilePath, all);
            }
            catch (Exception ex) { Log.Write("No se pudo guardar partidas.json", ex); }
        }

        /// <summary>Se llama con el motor de lectura ya parado.</summary>
        public void Dispose() { frames.Dispose(); lock (gate) { if (open.Count == 0) return; foreach (string id in open.Keys.ToList()) Close(id); Save(); } }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    }
}
