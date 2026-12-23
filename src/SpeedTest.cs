using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>Prueba de velocidad de Internet, solo cuando se pide. Usa el programa oficial de Speedtest (speedtest.exe, de Ookla) y, si falla,
    /// mide contra speed.cloudflare.com: baja y sube datos vacíos por varias conexiones a la vez y descarta el arranque. Guarda los resultados.</summary>
    internal sealed class SpeedTest : IDisposable
    {
        public sealed class Result { public long t { get; set; } public double down { get; set; } public double up { get; set; } public double? ms { get; set; } public double? busy { get; set; } public double mb { get; set; } public string by { get; set; } public string server { get; set; } }
        internal static string Tool = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "speedtest.exe"); internal static int ToolSeconds = 60; Process tool;
        internal static string Site = "https://speed.cloudflare.com/"; const int Lines = 8, Seconds = 6, Keep = 300; const double Warm = 1.4;
        const long DownMax = 780000000, UpMax = 500000000;      // el servidor limita los datos por hora: cuanto menos, más pruebas deja hacer
        readonly Monitor monitor; readonly List<Result> list = new List<Result>(); readonly object gate = new object(); readonly List<HttpWebRequest> open = new List<HttpWebRequest>();
        int running; volatile bool closing; long bytes, spent; DateTime last = DateTime.MinValue, until = DateTime.MinValue;
        static string FilePath { get { return Path.Combine(Config.DataDir, "velocidad.json"); } }

        public volatile bool Accepted; public volatile string Target = "1.1.1.1";
        public SpeedTest(Monitor monitor)
        {
            this.monitor = monitor;
            list.AddRange((SafeFile.Read<List<Result>>(FilePath) ?? new List<Result>()).Where(r => r != null));
            Tell("", 0, null);
        }

        public void SetConfig(Config c) { bool tell = c.speedtestOk != Accepted; Accepted = c.speedtestOk; Target = c.pingTo; if (tell && running == 0) Tell("", 0, null); }

        public void Start()
        {
            if (closing || (DateTime.UtcNow - last).TotalSeconds < 5 || Interlocked.Exchange(ref running, 1) == 1) return;
            new Thread(() =>
            {
                string error = null;
                try { if (!Ookla() && !closing) { if (DateTime.Now < until) error = Wait(); else Run(); } }
                catch (Exception ex) { error = Explain(ex); if (!closing && Limit(ex) == null) Log.Write("Prueba de velocidad", ex); }
                last = DateTime.UtcNow; Interlocked.Exchange(ref running, 0); if (!closing) Tell("", 0, error);
            }) { IsBackground = true, Name = "Prueba de velocidad" }.Start();
        }

        void Run()
        {
            spent = 0; Tell("ms", 0, null);
            var calm = Pings(8, 120); if (calm.Count == 0) calm = null;
            var busy = new List<double>(); double down = Phase("down", Down, DownMax, busy), up = Phase("up", Up, UpMax, busy);
            if (closing) return;
            Save(new Result { by = "cloudflare", server = "Cloudflare", t = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds, down = Math.Round(down, 1), up = Math.Round(up, 1), ms = Middle(calm), busy = Middle(busy), mb = Math.Round(spent / 1e6) });
        }
        void Save(Result r)
        {
            lock (gate)
            {
                list.Add(r); if (list.Count > Keep) list.RemoveRange(0, list.Count - Keep);
                SafeFile.Write(FilePath, list);
            }
        }

        /// <summary>Mide con Speedtest. Devuelve false si no ha podido. No viene con el programa: cada uno la pone junto a él y acepta su licencia en Ajustes.</summary>
        bool Ookla()
        {
            if (!Accepted || !File.Exists(Tool)) return false;
            Tell("ms", 0, null); string fault = null; Result r = null;
            try
            {
                var info = new ProcessStartInfo(Tool, "--accept-license --accept-gdpr --format=jsonl --progress=yes --progress-update-interval=200")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
                using (var p = tool = Process.Start(info))
                using (new Timer(_ => Kill(p), null, ToolSeconds * 1000, Timeout.Infinite))
                {
                    if (closing) Kill(p);
                    p.ErrorDataReceived += (s, e) => { string m = Message(e.Data); if (m != null) fault = m; }; p.BeginErrorReadLine();
                    string line; while ((line = p.StandardOutput.ReadLine()) != null) { string m = Message(line); if (m != null) fault = m; else r = Follow(line) ?? r; }
                    p.WaitForExit();
                }
            }
            catch (Exception ex) { fault = ex.Message; r = null; }
            finally { tool = null; }
            if (closing) return false;
            if (r == null) { Log.Write("Speedtest no ha podido medir", new InvalidOperationException(fault ?? "sin resultado")); return false; }
            Save(r); return true;
        }
        static void Kill(Process p) { try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        static object Parse(string line) { try { return line != null && line.StartsWith("{", StringComparison.Ordinal) ? new JavaScriptSerializer().DeserializeObject(line) : null; } catch (ArgumentException) { return null; } }
        static string Message(string line) { var o = Parse(line); return ServerWatch.Text(o, "level") == "error" || ServerWatch.Get(o, "error") != null ? ServerWatch.Text(o, "message") ?? ServerWatch.Text(o, "error") ?? "error" : null; }
        /// <summary>Cada línea es un paso de la prueba; la última trae el resultado. Las direcciones IP y el enlace que también trae no se guardan.</summary>
        Result Follow(string line)
        {
            var o = Parse(line); string type = ServerWatch.Text(o, "type");
            if (type == "download" || type == "upload") { double? v = ServerWatch.Num(o, type, "bandwidth"); if (v > 0) Tell(type == "download" ? "down" : "up", v.Value * 8 / 1e6, null); }
            if (type != "result") return null;
            double? down = ServerWatch.Num(o, "download", "bandwidth"), up = ServerWatch.Num(o, "upload", "bandwidth"); if (!(down > 0) || !(up > 0)) return null;
            double? a = ServerWatch.Num(o, "download", "latency", "iqm"), b = ServerWatch.Num(o, "upload", "latency", "iqm"); string name = ServerWatch.Text(o, "server", "name"), city = ServerWatch.Text(o, "server", "location");
            return new Result
            {
                t = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds, down = Math.Round(down.Value * 8 / 1e6, 1), up = Math.Round(up.Value * 8 / 1e6, 1), ms = ServerWatch.Num(o, "ping", "latency"),
                busy = a == null || b > a ? b : a, mb = Math.Round(((ServerWatch.Num(o, "download", "bytes") ?? 0) + (ServerWatch.Num(o, "upload", "bytes") ?? 0)) / 1e6), by = "speedtest", server = city == null ? name : name + ", " + city
            };
        }

        /// <summary>Mb/s de una fase, sin contar los primeros segundos.</summary>
        double Phase(string name, Action<Func<bool>> work, long max, List<double> busy)
        {
            Interlocked.Exchange(ref bytes, 0); var clock = Stopwatch.StartNew(); bool end = false; Exception fault = null; int failed = 0;
            Func<bool> go = () => !closing && !Volatile.Read(ref end) && Interlocked.Read(ref bytes) < max;
            var threads = Enumerable.Range(0, Lines).Select(_ => new Thread(() => { try { while (go()) work(go); } catch (Exception ex) { if (go()) { if (fault == null || Limit(ex) != null) fault = ex; Interlocked.Increment(ref failed); } } }) { IsBackground = true, Name = "Velocidad" }).ToArray();
            foreach (var t in threads) t.Start();
            var ping = new Thread(() => { while (go()) { var p = Pings(1, 0); if (clock.Elapsed.TotalSeconds > Warm) lock (busy) busy.AddRange(p); Thread.Sleep(150); } }) { IsBackground = true }; ping.Start();
            double t0 = 0, t1 = 0, shown = 0, before = 0, at = 0; long b0 = 0, b1 = 0;
            while (go() && failed < Lines / 2 && Limit(fault) == null && clock.Elapsed.TotalSeconds < Seconds)
            {
                Thread.Sleep(200); double s = clock.Elapsed.TotalSeconds; long b = Interlocked.Read(ref bytes);
                double v = (b - before) * 8 / 1e6 / Math.Max(.05, s - at); before = b; at = s; shown = shown == 0 ? v : shown + (v - shown) * .4; Tell(name, shown, null);
                if (t0 == 0 && s >= Warm) { t0 = s; b0 = b; } t1 = s; b1 = b;
            }
            Volatile.Write(ref end, true); HttpWebRequest[] all; lock (open) { all = open.ToArray(); open.Clear(); } foreach (var r in all) try { r.Abort(); } catch (WebException) { }
            foreach (var t in threads) t.Join(2500); ping.Join(1500); spent += Interlocked.Read(ref bytes);
            if (Limit(fault) != null) { until = DateTime.Now.AddSeconds(Limit(fault).Value); throw fault; }      // con el servidor frenando, lo medido no vale
            if (failed >= Lines / 2) throw fault;
            if (b1 == b0) throw fault ?? new WebException("Sin datos", WebExceptionStatus.Timeout);
            return t0 > 0 && t1 - t0 >= .8 ? (b1 - b0) * 8 / 1e6 / (t1 - t0) : b1 * 8 / 1e6 / t1;      // con una conexión rapidísima el tope llega antes
        }

        /// <summary>Segundos que pide esperar el servidor, o null si el fallo es otro.</summary>
        static double? Limit(Exception ex)
        {
            var w = ex as WebException; var r = w == null ? null : w.Response as HttpWebResponse; if (r == null || (int)r.StatusCode != 429) return null;
            double s; return double.TryParse(r.Headers["Retry-After"], out s) && s > 0 ? Math.Min(s, 86400) + 30 : 900;
        }
        string Wait() { return L.T("El servidor limita las pruebas por hora. Puedes repetir a partir de las {0}.", until.AddMinutes(1).ToString("H:mm")); }

        HttpWebRequest Ask(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url); r.Proxy = null; r.UserAgent = "Mozilla/5.0"; r.Timeout = 20000; r.ReadWriteTimeout = 6000;      // Timeout abarca el envío entero: tiene que pasar de lo que dura la fase
            lock (open) open.Add(r);
            r.ServicePoint.ConnectionLimit = Lines * 3; r.ServicePoint.Expect100Continue = false; r.ServicePoint.UseNagleAlgorithm = false; return r;
        }
        void Down(Func<bool> go)
        {
            var r = Ask(Site + "__down?bytes=99000000"); var b = new byte[262144];
            using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) { int n; while (go() && (n = s.Read(b, 0, b.Length)) > 0) Interlocked.Add(ref bytes, n); if (!go()) r.Abort(); }
        }
        void Up(Func<bool> go)
        {
            const int size = 25000000; var b = new byte[65536]; var r = Ask(Site + "__up"); r.Method = "POST"; r.ContentType = "application/octet-stream"; r.AllowWriteStreamBuffering = false; r.ContentLength = size;
            var s = r.GetRequestStream(); int left = size;
            while (left > 0) { if (!go()) { r.Abort(); return; } int n = Math.Min(left, b.Length); try { s.Write(b, 0, n); } catch (Exception ex) when (ex is IOException || ex is WebException) { if (go()) using (r.GetResponse()) { } throw; }      // si el servidor ha contestado antes de tiempo, su respuesta dice por qué
                Interlocked.Add(ref bytes, n); left -= n; }
            s.Close(); using (r.GetResponse()) { }
        }

        List<double> Pings(int n, int gap)
        {
            var l = new List<double>(); using (var p = new Ping()) for (int i = 0; i < n; i++) { try { var r = p.Send(Target, 900); if (r.Status == IPStatus.Success) l.Add(r.RoundtripTime); } catch (PingException) { } if (gap > 0) Thread.Sleep(gap); }
            return l;
        }
        static double? Middle(List<double> l) { if (l == null) return null; lock (l) { if (l.Count == 0) return null; var s = l.OrderBy(x => x).ToList(); return s[s.Count / 2]; } }

        string Explain(Exception ex)
        {
            var w = ex as WebException; var r = w == null ? null : w.Response as HttpWebResponse;
            if (Limit(ex) != null) return Wait();
            if (r != null) return L.T("El servidor de medida ha respondido con el error {0}. Prueba más tarde.", (int)r.StatusCode);
            return w != null || ex is IOException ? L.T("No se ha podido medir. Comprueba la conexión.") : L.T("La prueba ha fallado. Detalles en errores.log.");
        }

        void Tell(string phase, double v, string error)
        {
            if (phase != "") { monitor.Emit(new { type = "speedTest", phase, v = Math.Round(v, 1) }); return; }
            Result[] all; lock (gate) all = Enumerable.Reverse(list).Take(60).ToArray();
            monitor.Keep("speedTest", new { type = "speedTest", phase, error, ookla = Accepted && File.Exists(Tool), list = all });
        }

        public void Dispose() { closing = true; var p = tool; if (p != null) Kill(p); }
    }
}
