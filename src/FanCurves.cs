using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Wattrunner
{
    /// <summary>La curva de un ventilador: a qué velocidad va con cada temperatura.</summary>
    internal sealed class FanCurve
    {
        /// <summary>Las de los modos Silencio y Máximo: «Silenciosa» y «Fresca» de ui/curvas.js.</summary>
        internal const string Quiet = "35/20,55/30,70/50,80/75,88/100", Cool = "25/45,40/55,52/68,62/85,70/100";
        public const int MinPct = 20, Full = 90;      // por debajo de esa velocidad muchos se paran; a 90 °C, siempre al máximo
        public string Id, Text; public List<int[]> Pts;
        public bool Gpu { get { return Id.StartsWith("nv-"); } }

        /// <summary>«asus-06040013:30/25,50/40;nv-1a2b3c4d:…». Lo que no se entiende se quita, y la velocidad nunca baja al subir la temperatura.</summary>
        internal static List<FanCurve> Parse(string s)
        {
            var l = new List<FanCurve>();
            foreach (string one in (s ?? "").Split(';').Take(32))
            {
                var m = Regex.Match(one, @"^((?:asus|nv)-[0-9a-f]{8}):(\d{1,3}/\d{1,3}(?:,\d{1,3}/\d{1,3}){1,7})$"); if (!m.Success || l.Any(c => c.Id == m.Groups[1].Value)) continue;
                var pts = new List<int[]>(); int top = MinPct;
                foreach (var p in m.Groups[2].Value.Split(',').Select(x => x.Split('/').Select(int.Parse).ToArray()).OrderBy(x => x[0]))
                { int t = Math.Max(20, Math.Min(100, p[0])); top = Math.Max(top, Math.Min(100, p[1])); if (pts.Count == 0 || t > pts[pts.Count - 1][0]) pts.Add(new[] { t, top }); }
                if (pts.Count >= 2) l.Add(new FanCurve { Id = m.Groups[1].Value, Pts = pts, Text = m.Groups[1].Value + ":" + string.Join(",", pts.Select(p => p[0] + "/" + p[1])) });
            }
            return l;
        }
        internal static string Clean(string s) { return string.Join(";", Parse(s).Select(c => c.Text)); }

        public double At(double t) { return t >= Full ? 100 : At(Pts, t); }
        static double At(List<int[]> l, double t)
        {
            if (t <= l[0][0]) return l[0][1];
            for (int i = 1; i < l.Count; i++) if (t < l[i][0]) { int[] a = l[i - 1], b = l[i]; return a[1] + (b[1] - a[1]) * (t - a[0]) / (double)(b[0] - a[0]); }
            return l[l.Count - 1][1];
        }

        /// <summary>Lo mismo con los puntos justos que admite la placa y la velocidad de 0 a 255. El último es siempre el máximo, a 90 °C como tarde.</summary>
        internal int[][] Chip(int n)
        {
            var l = Pts.Where(p => p[0] < Full).Select(p => new[] { p[0], p[1] }).ToList(); if (l.Count == 0) l.Add(new[] { Full - 5, Pts[0][1] }); int end = l.FindIndex(p => p[1] >= 100);
            if (end >= 0) l.RemoveRange(end + 1, l.Count - end - 1); else l.Add(new[] { Full, 100 });
            while (l.Count > n) { int i = Enumerable.Range(1, l.Count - 2).OrderBy(k => Math.Abs(At(l.Where((p, j) => j != k).ToList(), l[k][0]) - l[k][1])).First(); l.RemoveAt(i); }      // el que menos se nota
            while (l.Count < n)
            {
                int i = Enumerable.Range(1, Math.Max(0, l.Count - 1)).OrderByDescending(k => l[k][0] - l[k - 1][0]).FirstOrDefault();
                if (i == 0 || l[i][0] - l[i - 1][0] < 2) l.Insert(0, new[] { l[0][0] - 1, l[0][1] }); else { int t = (l[i][0] + l[i - 1][0]) / 2; l.Insert(i, new[] { t, (int)Math.Round(At(l, t)) }); }
            }
            return l.Select(p => new[] { p[0], (int)Math.Round(p[1] * 2.55) }).ToArray();
        }
    }

    /// <summary>Un ventilador que se puede mover, como lo ve la interfaz.</summary>
    internal sealed class FanCtl { public string Id, Name, State = ""; public double? Rpm, Pct, Temp; public bool Gpu; }

    /// <summary>
    /// Pone las curvas que elige el usuario. Los de la placa los lleva la propia placa con la curva que se le da, así que siguen aunque Wattrunner se cierre
    /// de golpe. Los de la gráfica los mueve Wattrunner, con un vigilante que los devuelve si deja de contestar. Nunca toca la bomba.
    /// Lo que había se apunta antes de cambiar nada, y se devuelve al quitar la curva o cerrar. Tiene su propio hilo: el servicio de ASUS puede tardar.
    /// </summary>
    internal sealed class FanCurves : IDisposable
    {
        public sealed class Kept { public string id { get; set; } public string fan { get; set; } public string curve { get; set; } public int[][] before { get; set; } public int[][] put { get; set; } }
        public sealed class Book { public List<Kept> board { get; set; } = new List<Kept>(); public List<string> gpus { get; set; } = new List<string>(); }
        sealed class Held { public double Temp = double.NaN, Out = -1, Sent = -1, Lost, Off, Calm, Age; public int Fights; public bool Had; public string Curve; }
        sealed class Look { public double Next, Gone, Calm; public int Fights; public bool Again; }

        internal static string FilePath { get { return System.IO.Path.Combine(Config.DataDir, "ventiladores.json"); } }
        const string Trial = "prueba"; const double TrialFor = 8;
        readonly IBoardFans board; readonly IGpuFans gpus; readonly IFanGuard guard; readonly Action<object> tell; readonly ManualResetEvent stop = new ManualResetEvent(false); Thread thread;
        readonly Dictionary<string, Look> looks = new Dictionary<string, Look>(); readonly Dictionary<string, Held> held = new Dictionary<string, Held>();
        /// <summary>Los que se han dejado por imposibles, con la curva que tenían: al cambiarla se vuelve a probar.</summary>
        readonly Dictionary<string, string[]> given = new Dictionary<string, string[]>();
        readonly object gate = new object(); Config cfg; List<FanReading> seen; List<FanCtl> state = new List<FanCtl>(); string ask, mode = "";
        readonly HashSet<string> forced = new HashSet<string>(); string forcedBy = "";      // los que lleva el modo; se recuerdan aunque se paren
        Book book; List<FanCurve> curves = new List<FanCurve>(); string text = "", test, boardSaid; double testLeft, testFrom, boardWait; DateTime last = DateTime.UtcNow;

        public FanCurves(IBoardFans board, IGpuFans gpus, IFanGuard guard, Action<object> tell) { this.board = board; this.gpus = gpus; this.guard = guard; this.tell = tell; book = SafeFile.Read<Book>(FilePath) ?? new Book(); book.board = (book.board ?? new List<Kept>()).Where(k => k != null && k.fan != null && Good(k.before) && Good(k.put)).ToList(); book.gpus = book.gpus ?? new List<string>(); }
        public void Start() { thread = new Thread(Loop) { IsBackground = true, Name = "Ventiladores" }; thread.SetApartmentState(ApartmentState.MTA); thread.Start(); }

        /// <summary>Lo último que se ha leído. fans: los de la placa según Armoury Crate, o null si ahora no los da. how: «silencio» o «maximo» si ese modo está puesto.</summary>
        public void Feed(Config c, List<FanReading> fans, string how = "") { lock (gate) { cfg = c; seen = fans; mode = how == "silencio" && c.quietFans || how == "maximo" && c.maxFans ? how : ""; } }
        /// <summary>Lo pone unos segundos al máximo para saber cuál es y si obedece.</summary>
        public void Test(string id) { lock (gate) ask = id; }
        public List<FanCtl> State() { lock (gate) return state; }

        void Loop()
        {
            string told = null;
            do
            {
                var now = DateTime.UtcNow; double dt = (now - last).TotalSeconds; last = now;
                try { Pass(dt); told = null; } catch (Exception ex) { if (told != ex.Message) { told = ex.Message; Log.Write("Ventiladores", ex); } }
            } while (!stop.WaitOne(1000));
            Release();
        }

        internal void Pass(double dt)
        {
            Config c; List<FanReading> fans; string want, how; lock (gate) { c = cfg; fans = seen; want = ask; ask = null; how = mode; } if (c == null) return;
            if (dt > 15) { foreach (var l in looks.Values) { l.Next = 0; l.Again = true; } foreach (var h in held.Values) h.Sent = -1; }      // el PC ha estado suspendido: el chip puede haber empezado de nuevo
            dt = Math.Max(0, Math.Min(dt, 3));
            var cards = gpus.Read();
            if (how != forcedBy) { forcedBy = how; forced.Clear(); }
            if (how != "") { foreach (var f in fans ?? new List<FanReading>()) if (!f.Pump && !AsusFans.Pump(f.Raw)) forced.Add(f.Id); if (how == "maximo") foreach (var g in cards) forced.Add(g.Id); }      // en Silencio la gráfica no: sola ya se para en reposo
            string all0 = how == "" ? c.fanCurves : string.Join(";", FanCurve.Parse(c.fanCurves).Where(x => !forced.Contains(x.Id)).Select(x => x.Text).Concat(forced.Select(id => id + ":" + (how == "silencio" ? FanCurve.Quiet : FanCurve.Cool))));
            if (all0 != text) { text = all0; curves = FanCurve.Parse(text); foreach (var k in given.Keys.Where(k => !curves.Any(x => x.Id == k && x.Text == given[k][0])).ToList()) given.Remove(k); }
            var all = new List<FanCtl>();
            var own = Board(fans, all, want, dt); Graphics(cards, all, c, want, dt);
            if (test != null && own == null && !cards.Any(g => g.Id == test)) Tested(0);      // ha desaparecido a media prueba
            foreach (var x in all) if (x.State == "activa" && forced.Contains(x.Id)) x.State = "modo";
            lock (gate) state = all;
        }
        void Begin(string id, double? rpm) { test = id; testLeft = TrialFor; testFrom = rpm ?? 0; given.Remove(id); }
        void Tested(double now) { tell(new { type = "fanTest", id = test, from = Math.Round(testFrom), to = Math.Round(now), ok = now > testFrom * 1.08 + 30 }); test = null; }
        void Give(string id, string why)
        {
            var c = curves.FirstOrDefault(x => x.Id == id); given[id] = new[] { c == null ? "" : c.Text, why };
            Log.Write("Ventilador " + id, new InvalidOperationException(why == "otro" ? "Otro programa lo cambia todo el rato. Se deja como estaba." : why == "parado" ? "Se ha parado. Se deja como estaba." : "No admite la curva. Se deja como estaba."));
        }
        void Note() { SafeFile.Write(FilePath, book); }
        static bool Good(int[][] l) { return l != null && l.Length >= 2 && l.Length <= 16 && l.All(p => p != null && p.Length == 2 && p[0] >= 0 && p[0] <= 127 && p[1] >= 0 && p[1] <= 255); }
        internal static bool Same(int[][] a, int[][] b) { return a != null && b != null && a.Length == b.Length && !a.Where((p, i) => p[0] != b[i][0] || Math.Abs(p[1] - b[i][1]) > 2).Any(); }

        // ---------- La placa ----------
        /// <returns>El que se está probando, si es de la placa y sigue ahí.</returns>
        FanCtl Board(List<FanReading> fans, List<FanCtl> all, string want, double dt)
        {
            FanCtl trial = null; var mine = curves.Where(c => !c.Gpu).ToList(); if (fans == null && book.board.Count == 0 && mine.Count == 0) return null;
            if ((boardWait -= dt) > 0) { foreach (var f in mine) all.Add(new FanCtl { Id = f.Id, State = "programa" }); return null; }
            try
            {
                var names = board.Fans(); if (names == null) { foreach (var f in mine) all.Add(new FanCtl { Id = f.Id, State = "programa" }); return null; }      // Armoury Crate no está abierto
                var by = new Dictionary<string, FanReading>(); foreach (var f in (fans ?? new List<FanReading>()).Where(f => !f.Pump && !AsusFans.Pump(f.Raw) && names.Contains(f.Raw))) if (!by.ContainsKey(f.Id)) by[f.Id] = f;
                if (want != null && test == null && by.ContainsKey(want)) Begin(want, by[want].Rpm);

                foreach (var k in book.board.Where(k => k.id != test && !mine.Any(c => c.Id == k.id && !given.ContainsKey(c.Id)) || fans != null && fans.Any(f => f.Id == k.id && f.Pump)).ToList()) Back(k, names);
                foreach (var f in by.Values)
                {
                    var x = new FanCtl { Id = f.Id, Name = f.Name, Rpm = f.Rpm }; all.Add(x); var c = mine.FirstOrDefault(m => m.Id == f.Id);
                    if (f.Id == test)
                    {
                        trial = x; Put(f.Id, f.Raw, Trial, null, dt); testLeft -= dt; x.State = Trial; string[] no; if (given.TryGetValue(f.Id, out no)) { Tested(0); continue; }
                        if (testLeft <= 0) { Tested(f.Rpm); looks.Remove(f.Id); if (c == null) { var k = book.board.FirstOrDefault(b => b.id == f.Id); if (k != null) Back(k, names); } }
                        continue;
                    }
                    if (c == null) continue; string[] g; if (!given.TryGetValue(c.Id, out g)) { Put(f.Id, f.Raw, c.Text, c, dt); given.TryGetValue(c.Id, out g); }
                    x.State = g != null ? g[1] : "activa";
                }
                foreach (var c in mine.Where(c => !by.ContainsKey(c.Id)))      // con curva, pero ahora no gira o no se lee
                {
                    var k = book.board.FirstOrDefault(b => b.id == c.Id); string[] g; string how = given.TryGetValue(c.Id, out g) ? g[1] : fans == null ? "programa" : "ausente";
                    if (k != null && fans != null && fans.Count > 0 && g == null) { Look l = Seen(c.Id); if ((l.Gone += dt) > 12) { Give(c.Id, "parado"); Back(k, names); how = "parado"; } }
                    all.Add(new FanCtl { Id = c.Id, State = how });
                }
                boardSaid = null;
            }
            catch (Exception ex)
            {
                boardWait = 15; board.Dispose(); if (boardSaid != ex.Message) { boardSaid = ex.Message; Log.Write("Ventiladores de la placa", ex); }
                foreach (var f in mine) if (!all.Any(a => a.Id == f.Id)) all.Add(new FanCtl { Id = f.Id, State = "programa" });
            }
            return trial;
        }
        Look Seen(string id) { Look l; if (!looks.TryGetValue(id, out l)) looks[id] = l = new Look(); return l; }

        void Put(string id, string fan, string key, FanCurve c, double dt)
        {
            var l = Seen(id); l.Gone = 0; if ((l.Calm += dt) > 600) l.Fights = 0; var k = book.board.FirstOrDefault(b => b.id == id);
            if ((l.Next -= dt) > 0 && k != null && k.curve == key) return; bool again = l.Again; l.Again = false; l.Next = 10;
            var now = board.Now(fan); if (!Good(now)) throw new InvalidOperationException("El servicio de ASUS no da la curva de " + fan);
            var to = c == null ? now.Select((p, i) => new[] { 20 + i * 10, 255 }).ToArray() : c.Chip(now.Length);
            if (k == null) book.board.Add(k = new Kept { id = id, fan = fan, before = now });
            else if (!Same(now, k.put))      // la ha cambiado otro, o el PC ha reiniciado: lo que hay ahora es lo que se devolverá
            {
                l.Calm = 0; if (++l.Fights > 3) { book.board.Remove(k); Note(); Give(id, "otro"); return; }
                k.before = now;
            }
            else if (k.curve == key && !again) return;
            k.curve = key; k.put = to; Note(); board.Put(fan, to);      // apuntado antes de cambiarlo
            var got = board.Now(fan); if (Same(got, to)) return;
            if (Same(got, k.before) || !Good(got)) { board.Put(fan, k.before); book.board.Remove(k); Note(); Give(id, "nohace"); return; }
            k.put = got; Note();      // el servicio la ha ajustado
        }
        /// <summary>Devuelve la que había, salvo que alguien la haya cambiado después. Si la placa ya no tiene ese ventilador solo se olvida: preguntar por él fallaría y pararía los demás.</summary>
        void Back(Kept k, HashSet<string> names) { if (names.Contains(k.fan) && Same(board.Now(k.fan), k.put)) board.Put(k.fan, k.before); book.board.Remove(k); looks.Remove(k.id); Note(); }

        // ---------- La gráfica ----------
        void Graphics(List<GpuFan> cards, List<FanCtl> all, Config cfg, string want, double dt)
        {
            if (want != null && test == null && cards.Any(g => g.Id == want)) Begin(want, cards.First(g => g.Id == want).Rpm);
            var mine = curves.Where(c => c.Gpu).ToDictionary(c => c.Id); var on = cards.Where(g => (mine.ContainsKey(g.Id) && !given.ContainsKey(g.Id)) || g.Id == test).ToList();
            foreach (var id in held.Keys.Concat(book.gpus).Distinct().Where(id => !on.Any(g => g.Id == id)).ToList()) Drop(id);
            string how = ""; if (on.Count == 0) guard.Rest(); else { how = guard.Ready(); if (how == "") { var add = on.Select(g => g.Id).Except(book.gpus).ToList(); if (add.Count > 0) { book.gpus.AddRange(add); Note(); } guard.Beat(); } }
            foreach (var g in cards)
            {
                var x = new FanCtl { Id = g.Id, Name = g.Name, Gpu = true, Rpm = g.Rpm, Pct = g.Pct, Temp = g.Temp }; all.Add(x); FanCurve c; mine.TryGetValue(g.Id, out c); string[] no; if (given.TryGetValue(g.Id, out no) && g.Id != test) { x.State = no[1]; continue; }
                if (!on.Contains(g)) continue;
                if (how != "") { if (held.ContainsKey(g.Id)) Drop(g.Id); x.State = how; if (g.Id == test && how == "sinvigia") Tested(0); continue; }      // sin vigilante no se mueve
                Held h; if (!held.TryGetValue(g.Id, out h)) held[g.Id] = h = new Held();
                if (g.Id == test)
                {
                    x.State = Trial; if (h.Sent != 100) { h.Out = h.Sent = 100; if (!gpus.Set(g.Id, 100)) testLeft = 0; } testLeft -= dt;
                    if (testLeft <= 0) { Tested(g.Rpm ?? 0); if (c == null) Drop(g.Id); else h.Curve = null; }
                    continue;
                }
                if (h.Curve != c.Text) { h.Curve = c.Text; h.Temp = double.NaN; }
                if (!g.Temp.HasValue) { x.State = "sintemp"; if ((h.Lost += dt) > 5) Drop(g.Id); continue; }
                h.Lost = 0; h.Temp = double.IsNaN(h.Temp) ? g.Temp.Value : h.Temp + (g.Temp.Value - h.Temp) * Math.Min(1, dt / (g.Temp > h.Temp ? 3 : 10));      // baja más despacio, para que no suba y baje a cada rato

                if (g.Rpm > 0) { h.Had = true; h.Off = 0; } else if (g.Rpm == 0 && h.Had && (h.Off += dt) > 8) { Give(g.Id, "parado"); Drop(g.Id); x.State = "parado"; continue; }
                if ((h.Calm += dt) > 600) h.Fights = 0;
                if (h.Sent >= 0 && h.Age > 3 && (!g.Manual || Math.Abs(g.Target - h.Sent) > 3)) { h.Calm = 0; h.Sent = -1; if (++h.Fights > 3) { Give(g.Id, "otro"); Drop(g.Id); x.State = "otro"; continue; } }

                bool danger = g.Temp >= cfg.gpuCrit; double to = Math.Max(g.Min, danger ? 100 : c.At(h.Temp)); if (h.Out < 0) h.Out = Math.Max(g.Min, g.Pct);
                if (!danger && h.Out - to > 0 && h.Out - to < 2 && to > g.Min) to = h.Out;      // por un punto no se mueve
                h.Out = danger ? 100 : to > h.Out ? Math.Min(to, h.Out + 15 * dt) : Math.Max(to, h.Out - 3 * dt); h.Age += dt;
                int put = (int)Math.Round(h.Out); if (put != h.Sent) { if (!gpus.Set(g.Id, put)) { Give(g.Id, "nohace"); Drop(g.Id); x.State = "nohace"; continue; } h.Sent = put; h.Age = 0; }
                x.State = danger ? "peligro" : "activa";
            }
        }
        void Drop(string id) { held.Remove(id); if (gpus.Free(id) && book.gpus.Remove(id)) Note(); }

        /// <summary>Lo devuelve todo como estaba.</summary>
        internal void Release()
        {
            test = null; foreach (var id in held.Keys.Concat(book.gpus).Distinct().ToList()) try { Drop(id); } catch (Exception ex) { Log.Write("Devolver los ventiladores de la gráfica", ex); }
            try { var names = book.board.Count > 0 ? board.Fans() : null; if (names != null) foreach (var k in book.board.ToList()) Back(k, names); } catch (Exception ex) { Log.Write("Devolver los ventiladores de la placa", ex); }
            try { guard.Rest(); } catch (Exception ex) { Log.Write("Vigilante de los ventiladores", ex); } board.Dispose(); gpus.Dispose();
        }
        public void Dispose() { stop.Set(); if (thread != null) thread.Join(8000); }
    }
}
