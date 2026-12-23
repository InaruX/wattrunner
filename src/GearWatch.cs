using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Wattrunner
{
    /// <summary>Un aparato sin cable. «kind»: raton, teclado, cascos u otro.</summary>
    internal sealed class Gear { public string id { get; set; } public string name { get; set; } public string kind { get; set; } public int pct { get; set; } public bool charging { get; set; } }

    /// <summary>
    /// Batería de ratones, teclados y cascos, una vez por minuto. Los de Bluetooth la dan a Windows; a los Razer y Logitech con adaptador se les
    /// pregunta, sin cambiarles nada. Uno dormido no contesta: se deja su último dato un rato. Con Synapse abierto a los Razer no se les pregunta,
    /// salvo que en Ajustes se haya elegido preguntar siempre. Los datos de sus protocolos salen de OpenRazer y Solaar; no se usa su código.
    /// </summary>
    internal sealed class GearWatch : IDisposable
    {
        internal static Func<bool, List<Gear>> Razer = RazerReal; internal static Func<List<Gear>> Logitech = LogitechReal, Bluetooth = BluetoothReal;
        internal static double Keep = 30;      // minutos que vale el último dato
        readonly Monitor monitor; readonly Func<Config> cfg; readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Dictionary<string, KeyValuePair<Gear, DateTime>> last = new Dictionary<string, KeyValuePair<Gear, DateTime>>(); string sent = "";

        public GearWatch(Monitor monitor, Func<Config> cfg)
        {
            this.monitor = monitor; this.cfg = cfg; if (Program.Testing) return;
            new Thread(() => { while (!stop.WaitOne(sent == "" ? 4000 : 60000)) Check(DateTime.UtcNow); }) { IsBackground = true, Name = "Baterías" }.Start();
        }

        internal void Check(DateTime now)
        {
            var c = cfg();
            if (!c.gear) last.Clear();
            else foreach (var ask in new Func<List<Gear>>[] { () => c.hubs == "no" ? new List<Gear>() : Razer(c.hubs == "siempre"), () => c.hubs == "no" ? new List<Gear>() : Logitech(), Bluetooth })
                try { foreach (var g in ask()) last[g.id] = new KeyValuePair<Gear, DateTime>(g, now); }
                catch (Exception ex) { if (told.Add(ex.GetType().Name + ex.TargetSite)) Log.Write("Batería de los aparatos", ex); }
            foreach (var k in last.Where(x => Math.Abs((now - x.Value.Value).TotalMinutes) > Keep).Select(x => x.Key).ToList()) last.Remove(k);
            var all = last.Values.Select(x => x.Key).OrderBy(g => Array.IndexOf(Kinds, g.kind)).ThenBy(g => g.name).ToArray(); string key = "|" + string.Join("|", all.Select(g => g.id + g.name + g.pct + g.charging));
            if (key == sent || sent == "" && all.Length == 0) { sent = key; return; }
            sent = key; monitor.Keep("gear", new { type = "gear", items = all });
        }
        readonly HashSet<string> told = new HashSet<string>();
        static readonly string[] Kinds = { "raton", "teclado", "cascos", "otro" };
        public void Dispose() { stop.Set(); }

        internal static string KindOf(string name, string other)
        {
            Func<string, bool> has = p => Regex.IsMatch(name, p, RegexOptions.IgnoreCase);
            return has("keyboard|teclado|BlackWidow|DeathStalker|Huntsman|Keychron|MX Keys|K380|G915|G715") ? "teclado" : has("headset|headphone|earbuds|buds|airpods|auricular|cascos|WH-|WF-|Kraken|BlackShark|Barracuda|Arctis") ? "cascos" : has("mouse|rat[oó]n|MX Master|MX Anywhere") ? "raton" : other;
        }

        // ---------- Razer ----------
        static readonly byte[] RazerIds = { 0x1f, 0x3f, 0xff };      // cada generación espera uno
        static readonly Dictionary<string, byte> razerId = new Dictionary<string, byte>(); static readonly Dictionary<string, DateTime> razerMute = new Dictionary<string, DateTime>();

        static List<Gear> RazerReal(bool always)
        {
            var l = new List<Gear>(); var all = HidInfo.All().Where(d => d.Vid == 0x1532 && d.Feature == 91).ToList();
            if (all.Count == 0 || !always && Process.GetProcesses().Any(p => { using (p) return Regex.IsMatch(p.ProcessName, "^(RazerAppEngine|Razer Synapse.*|RzSynapse)$", RegexOptions.IgnoreCase); })) return l;
            foreach (var g in all.GroupBy(d => d.Pid)) foreach (var d in g)
            {
                DateTime until; if (razerMute.TryGetValue(d.Path, out until) && DateTime.UtcNow < until) continue;
                using (var h = CreateFileW(d.Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) continue;
                    byte id; bool asleep; var r = RazerRead(b => Feature(h, b), razerId.TryGetValue(d.Path, out id) ? new[] { id } : RazerIds, out id, out asleep);
                    if (r == null) { if (!asleep) razerMute[d.Path] = DateTime.UtcNow.AddMinutes(10); continue; }      // no lleva batería
                    razerId[d.Path] = id; string name = d.Product(); if (name == "") name = "Razer";
                    l.Add(new Gear { id = "rz" + d.Pid.ToString("x4"), name = name, kind = KindOf(name, "raton"), pct = r[0], charging = r[1] != 0 }); break;
                }
            }
            return l;
        }

        /// <summary>Porcentaje y si está cargando, o null. Un 0 sin cargar es de los que van con cable.</summary>
        internal static int[] RazerRead(Func<byte[], byte[]> send, byte[] ids, out byte id, out bool asleep)
        {
            asleep = false; id = 0;
            foreach (byte t in ids)
            {
                var r = send(RazerAsk(t, 0x80)); if (r == null) continue;
                if (r[1] == 4) asleep = true;
                if (r[1] != 2 || r[7] != 7 || r[8] != 0x80) continue;
                var c = send(RazerAsk(t, 0x84)); int busy = c != null && c[1] == 2 && c[8] == 0x84 ? c[10] : 0;
                if (r[10] == 0 && busy == 0) { asleep = true; return null; }      // recién despierto también dice 0
                id = t; return new[] { (int)Math.Round(r[10] / 2.55), busy };
            }
            return null;
        }
        static byte[] RazerAsk(byte id, byte what) { var b = new byte[91]; b[2] = id; b[6] = 2; b[7] = 7; b[8] = what; byte x = 0; for (int i = 3; i < 89; i++) x ^= b[i]; b[89] = x; return b; }
        static byte[] Feature(SafeFileHandle h, byte[] ask)
        {
            if (!HidD_SetFeature(h, ask, ask.Length)) return null;
            for (int i = 0; i < 6; i++) { Thread.Sleep(60); var r = new byte[91]; if (!HidD_GetFeature(h, r, r.Length)) return null; if (r[1] > 1) return r; }
            return null;
        }

        // ---------- Logitech (HID++ 2.0) ----------
        internal interface ILink { void Write(byte[] b); byte[] Read(int ms); }
        sealed class Link : ILink, IDisposable
        {
            readonly HidPipe s; public Link(HidPipe s) { this.s = s; }
            public void Write(byte[] b) { s.Write(b); }
            public byte[] Read(int ms) { return s.Read(ms); }
            public void Dispose() { s.Dispose(); }
        }
        internal static int Wait = 350; const byte Me = 0x0b;
        sealed class Known { public string Name, Kind; public byte Feature; public int Way; }
        static readonly Dictionary<string, Known> known = new Dictionary<string, Known>(); static readonly Dictionary<string, DateTime> logiMute = new Dictionary<string, DateTime>();

        static List<Gear> LogitechReal()
        {
            var l = new List<Gear>();
            foreach (var d in HidInfo.All().Where(d => d.Vid == 0x046d && d.In == 20 && d.Out == 20))
            {
                HidPipe s; try { s = new HidPipe(d); } catch (Win32Exception) { continue; }
                using (var link = new Link(s)) try { l.AddRange(LogitechRead(link, d.Path, (d.Pid & 0xff00) == 0xc500, DateTime.UtcNow)); } catch (Exception ex) when (ex is Win32Exception || ex is TimeoutException) { /* se ha desenchufado o no contesta */ }
            }
            return l.GroupBy(g => g.name).Select(g => g.First()).ToList();      // con cable y adaptador a la vez sale dos veces
        }

        /// <summary>Un adaptador lleva hasta seis aparatos; conectado directamente, el número es 255.</summary>
        internal static List<Gear> LogitechRead(ILink link, string path, bool receiver, DateTime now)
        {
            var l = new List<Gear>();
            foreach (byte n in receiver ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 255 })
            {
                string id = path + "#" + n; Known k; DateTime until;
                if (!known.TryGetValue(id, out k))
                {
                    if (logiMute.TryGetValue(id, out until) && now < until) continue;
                    foreach (int way in new[] { 0x1004, 0x1000, 0x1001 }) { var f = Ask(link, n, 0, 0, (byte)(way >> 8), (byte)way); if (f == null) break; if (f[4] != 0) { k = new Known { Feature = f[4], Way = way }; break; } }
                    if (k == null) { logiMute[id] = now.AddMinutes(10); continue; }
                    Title(link, n, k); known[id] = k;
                }
                var r = Ask(link, n, k.Feature, (byte)(k.Way == 0x1004 ? 1 : 0)); if (r == null) continue;
                bool busy = k.Way == 0x1001 ? (r[6] & 0x80) != 0 : r[6] >= 1 && r[6] <= 4; int pct = k.Way == 0x1001 ? Volts(r[4] << 8 | r[5]) : r[4];
                if (k.Way == 0x1004 && pct == 0) pct = (r[5] & 8) != 0 ? 90 : (r[5] & 4) != 0 ? 50 : (r[5] & 2) != 0 ? 15 : 5;      // los que solo dan niveles
                if (pct > 0 && pct <= 100) l.Add(new Gear { id = "lg" + (k.Name.GetHashCode() & 0x7fffffff) + n, name = k.Name, kind = k.Kind, pct = pct, charging = busy });
            }
            return l;
        }
        static void Title(ILink link, byte n, Known k)
        {
            var f = Ask(link, n, 0, 0, 0, 5); byte at = f == null ? (byte)0 : f[4]; var t = new List<byte>(); int type = -1;
            if (at != 0)
            {
                var c = Ask(link, n, at, 0); int size = c == null ? 0 : Math.Min(60, (int)c[4]);
                while (t.Count < size) { var r = Ask(link, n, at, 1, (byte)t.Count); if (r == null) break; t.AddRange(r.Skip(4).Take(Math.Min(16, size - t.Count))); }
                var y = Ask(link, n, at, 2); if (y != null) type = y[4];
            }
            string name = new string(Encoding.UTF8.GetString(t.ToArray()).Where(c => !char.IsControl(c)).ToArray()).Trim();
            k.Name = name == "" ? "Logitech" : name; k.Kind = type == 0 ? "teclado" : type >= 3 && type <= 5 ? "raton" : type == 8 ? "cascos" : KindOf(k.Name, "otro");
        }
        static byte[] Ask(ILink link, byte dev, byte feature, byte what, params byte[] more)
        {
            var b = new byte[20]; b[0] = 0x11; b[1] = dev; b[2] = feature; b[3] = (byte)(what << 4 | Me); more.CopyTo(b, 4); link.Write(b);
            for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < Wait;)
            {
                var r = link.Read(Wait - (int)t.ElapsedMilliseconds); if (r == null) return null; if (r.Length < 7 || r[0] != 0x11 || r[1] != dev) continue;
                if (r[2] == 0xff && r[3] == feature && r[4] == b[3]) return null;      // dice que no
                if (r[2] == feature && r[3] == b[3]) return r;
            }
            return null;
        }
        /// <summary>De los que solo dan los milivoltios de una pila de litio: es aproximado.</summary>
        internal static int Volts(int mv)
        {
            int[] v = { 3500, 3650, 3750, 3800, 3900, 4000, 4150 }, p = { 1, 10, 30, 50, 70, 85, 100 }; if (mv <= v[0]) return p[0];
            for (int i = 1; i < v.Length; i++) if (mv < v[i]) return p[i - 1] + (p[i] - p[i - 1]) * (mv - v[i - 1]) / (v[i] - v[i - 1]);
            return 100;
        }

        // ---------- Bluetooth: lo que ya sabe Windows ----------
        static List<Gear> BluetoothReal()
        {
            var by = new Dictionary<string, Gear>(); var off = new HashSet<string>(); var names = new Dictionary<string, string>();
            foreach (string bus in new[] { "BTHENUM", "BTHLE", "BTHLEDevice" })
                foreach (string id in Nodes(bus))
                {
                    var mac = Regex.Match(id, "(?:DEV_|[&_])([0-9A-F]{12})(?:[^0-9A-F]|$)", RegexOptions.IgnoreCase); uint node; if (!mac.Success || CM_Locate_DevNodeW(out node, id, 0) != 0) continue;
                    string m = mac.Groups[1].Value.ToUpperInvariant(); byte[] b = Prop(node, "83DA6326-97A6-4088-9453-A1923F573B29", 15); if (b != null && b.Length == 1 && b[0] == 0) off.Add(m);
                    byte[] n = Prop(node, "A45C254E-DF1C-4EFD-8020-67D146A850E0", 14); string name = n == null ? "" : Encoding.Unicode.GetString(n).Trim('\0', ' ');
                    if (id.IndexOf("\\DEV_", StringComparison.OrdinalIgnoreCase) >= 0 && name != "") names[m] = name;
                    byte[] p = Prop(node, "104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2); if (p == null || p.Length < 1 || p[0] < 1 || p[0] > 100) continue;
                    by[m] = new Gear { id = "bt" + m, name = name, pct = p[0], kind = bus == "BTHENUM" ? "cascos" : "otro" };
                }
            foreach (var g in by) { string n; if (names.TryGetValue(g.Key, out n)) g.Value.name = n; g.Value.name = Regex.Replace(g.Value.name, @"\s*(Hands-Free( AG)?( Audio)?|Stereo)$", "", RegexOptions.IgnoreCase); g.Value.kind = KindOf(g.Value.name, g.Value.kind); g.Value.id = "bt" + (g.Key.GetHashCode() & 0x7fffffff); }
            return by.Where(g => !off.Contains(g.Key) && g.Value.name != "" && !Regex.IsMatch(g.Value.name, "xbox", RegexOptions.IgnoreCase)).Select(g => g.Value).ToList();      // los de Xbox ya salen como mandos
        }
        static string[] Nodes(string bus)
        {
            int n; const uint Flags = 0x101;      // de ese bus y conectados
            if (CM_Get_Device_ID_List_SizeW(out n, bus, Flags) != 0 || n < 2) return new string[0];
            var b = new char[n]; return CM_Get_Device_ID_ListW(bus, b, n, Flags) == 0 ? new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];
        }
        [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid G; public uint Id; }
        static byte[] Prop(uint node, string g, uint id)
        {
            var k = new PropKey { G = new Guid(g), Id = id }; uint type; int size = 0; CM_Get_DevNode_PropertyW(node, ref k, out type, null, ref size, 0); if (size <= 0 || size > 4096) return null;
            var b = new byte[size]; return CM_Get_DevNode_PropertyW(node, ref k, out type, b, ref size, 0) == 0 ? b : null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int n, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] b, int n, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint node, ref PropKey key, out uint type, byte[] b, ref int size, uint flags);
    }
}
