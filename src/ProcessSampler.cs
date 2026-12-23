using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Wattrunner
{
    /// <summary>Un programa: todos sus procesos sumados.</summary>
    internal sealed class AppUsage
    {
        public string Id, Name, Path;
        public int Count;
        public bool Open;
        public double CpuShare;      // parte del trabajo total de la CPU, 0..1
        public double Cpu;           // % de toda la CPU
        public double Gpu;           // % de la GPU
        public double RamMB, VramMB, IoMBps, Watts;
    }

    internal sealed class ProcessSampler : IDisposable
    {
        sealed class Proc
        {
            public int Pid, Parent;
            public long Created, CpuTime, Io, Ram;
            public string Image;
            public Info Info;
            public double Gpu, Vram;
        }
        sealed class Info { public string Path, Dir, Name; }

        const string GPU_LOAD = @"\GPU Engine(*)\Utilization Percentage";
        const string GPU_MEM = @"\GPU Process Memory(*)\Dedicated Usage";

        readonly Pdh pdh = new Pdh(GPU_LOAD, GPU_MEM);
        readonly Dictionary<string, string> friendly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, Proc> last = new Dictionary<int, Proc>();
        IntPtr buffer; int bufferSize = 1 << 20; string lang;
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";

        public int ProcessCount { get; private set; }

        /// <summary>A qué programa pertenece cada proceso: identificador y nombre. Se sustituye entero en cada lectura.</summary>
        public Dictionary<int, KeyValuePair<string, string>> Owners { get { return Volatile.Read(ref owners); } }
        Dictionary<int, KeyValuePair<string, string>> owners = new Dictionary<int, KeyValuePair<string, string>>();

        /// <param name="busyTicks">Trabajo total de la CPU desde la última lectura (en 100 ns).</param>
        /// <param name="capacityTicks">Trabajo máximo posible en ese intervalo.</param>
        public List<AppUsage> Sample(double seconds, double busyTicks, double capacityTicks)
        {
            var now = Snapshot();
            ProcessCount = now.Count;
            ReadGpu(now);
            var windows = Native.PidsWithWindows();

            var groups = new Dictionary<string, AppUsage>(StringComparer.OrdinalIgnoreCase);
            var map = new Dictionary<int, KeyValuePair<string, string>>();
            foreach (var p in now.Values)
            {
                Proc owner = Owner(p, now, windows);
                string key = owner.Info.Path ?? owner.Info.Name;
                if (IsServiceHost(owner)) key = "svchost";
                AppUsage g;
                if (!groups.TryGetValue(key, out g))
                    groups[key] = g = new AppUsage { Id = key.ToLowerInvariant(), Name = key == "svchost" ? L.T("Servicios de Windows") : owner.Info.Name, Path = owner.Info.Path };

                g.Count++;
                map[p.Pid] = new KeyValuePair<string, string>(g.Id, g.Name);
                if (windows.Contains(p.Pid)) g.Open = true;
                g.RamMB += p.Ram / 1048576.0;
                g.Gpu += p.Gpu;
                g.VramMB += p.Vram / 1048576.0;

                Proc old;
                if (last.TryGetValue(p.Pid, out old) && old.Created == p.Created && seconds > 0)
                {
                    double cpu = Math.Max(0, p.CpuTime - old.CpuTime);
                    if (capacityTicks > 0) g.Cpu += 100 * cpu / capacityTicks;
                    if (busyTicks > 0) g.CpuShare += cpu / busyTicks;
                    g.IoMBps += Math.Max(0, p.Io - old.Io) / seconds / 1048576.0;
                }
            }
            last = now; Volatile.Write(ref owners, map);
            var list = new List<AppUsage>(groups.Values);
            foreach (var g in list) { g.Gpu = Math.Min(100, g.Gpu); g.Cpu = Math.Min(100, g.Cpu); }
            return list;
        }

        static bool IsServiceHost(Proc p) { return string.Equals(p.Image, "svchost.exe", StringComparison.OrdinalIgnoreCase); }

        /// <summary>
        /// Atribuye los procesos auxiliares a su programa: el motor web de Steam a Steam,
        /// los WebView2 a quien los abrió, etc. Un juego lanzado desde Steam sigue siendo él mismo.
        /// </summary>
        static Proc Owner(Proc p, Dictionary<int, Proc> all, HashSet<int> windows)
        {
            for (int depth = 0; depth < 6; depth++)
            {
                Proc parent;
                if (!all.TryGetValue(p.Parent, out parent) || parent.Created > p.Created || parent == p) return p;
                if (parent.Info.Path == null || IsServiceHost(parent)) return p;
                string img = p.Image.ToLowerInvariant();
                bool helper = img == "msedgewebview2.exe" || img == "steamwebhelper.exe" || img.Contains("crashpad") || img.Contains("crashhandler");
                if (!helper)
                {
                    if (p.Info.Path == null || windows.Contains(p.Pid)) return p;
                    if (parent.Info.Dir.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) return p;
                    if (!p.Info.Dir.StartsWith(parent.Info.Dir, StringComparison.OrdinalIgnoreCase)) return p;
                    if (p.Info.Dir.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0) return p;
                }
                else if (parent.Info.Dir.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase) &&
                         string.Equals(parent.Image, "explorer.exe", StringComparison.OrdinalIgnoreCase)) return p;
                p = parent;
            }
            return p;
        }

        Dictionary<int, Proc> Snapshot()
        {
            var map = new Dictionary<int, Proc>();
            bool known = lang == L.Lang; if (!known) { lang = L.Lang; friendly.Clear(); }      // con otro idioma los nombres se vuelven a poner
            if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(bufferSize);
            int needed, status;
            while ((status = Native.NtQuerySystemInformation(5, buffer, bufferSize, out needed)) == unchecked((int)0xC0000004))
            {
                Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero;
                bufferSize = needed + (1 << 17);
                buffer = Marshal.AllocHGlobal(bufferSize);
            }
            if (status != 0) return map;

            IntPtr e = buffer;
            while (true)
            {
                int next = Marshal.ReadInt32(e, 0);
                int pid = (int)Marshal.ReadInt64(e, 80);
                if (pid != 0)
                {
                    int chars = (ushort)Marshal.ReadInt16(e, 56) / 2;
                    IntPtr name = Marshal.ReadIntPtr(e, 64);
                    var p = new Proc
                    {
                        Pid = pid,
                        Parent = (int)Marshal.ReadInt64(e, 88),
                        Ram = Marshal.ReadInt64(e, 8),
                        Created = Marshal.ReadInt64(e, 32),
                        CpuTime = Marshal.ReadInt64(e, 40) + Marshal.ReadInt64(e, 48),
                        Io = Marshal.ReadInt64(e, 232) + Marshal.ReadInt64(e, 240),
                        Image = name == IntPtr.Zero ? "System" : Marshal.PtrToStringUni(name, chars),
                    };
                    Proc old;
                    p.Info = known && last.TryGetValue(pid, out old) && old.Created == p.Created ? old.Info : Describe(p);
                    map[pid] = p;
                }
                if (next == 0) break;
                e += next;
            }
            return map;
        }

        Info Describe(Proc p)
        {
            string path = null;
            IntPtr h = Native.OpenProcess(0x1000, false, p.Pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h != IntPtr.Zero)
            {
                var sb = new StringBuilder(1024); int n = sb.Capacity;
                if (Native.QueryFullProcessImageNameW(h, 0, sb, ref n) && sb.Length > 3 && sb[1] == ':') path = sb.ToString();
                Native.CloseHandle(h);
            }
            return new Info
            {
                Path = path,
                Dir = path == null ? "" : Path.GetDirectoryName(path).TrimEnd('\\') + "\\",
                Name = path == null ? SystemName(p.Image) : FriendlyName(path)
            };
        }

        static string SystemName(string image)
        {
            switch (image)
            {
                case "System": return L.T("Núcleo de Windows");
                case "Memory Compression": return L.T("Memoria comprimida");
                case "Registry": return L.T("Registro de Windows");
                case "Secure System": return L.T("Sistema seguro");
                default: return image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? image.Substring(0, image.Length - 4) : image;
            }
        }

        string FriendlyName(string path)
        {
            string name;
            if (friendly.TryGetValue(path, out name)) return name;
            string file = Path.GetFileNameWithoutExtension(path);
            name = file;
            try
            {
                string d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrWhiteSpace(d) && d.Trim().Length <= 60) name = d.Trim();
            }
            catch (Exception) { /* sin permiso para leer el archivo: vale el nombre del ejecutable */ }
            if (string.Equals(file, "explorer", StringComparison.OrdinalIgnoreCase)) name = L.T("Explorador de archivos");
            if (file.StartsWith("wallpaper", StringComparison.OrdinalIgnoreCase) && path.IndexOf("wallpaper_engine", StringComparison.OrdinalIgnoreCase) >= 0) name = "Wallpaper Engine";
            if (name.EndsWith(".Root", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 5);   // WhatsApp.Root
            return friendly[path] = name;
        }

        void ReadGpu(Dictionary<int, Proc> procs)
        {
            pdh.Collect();
            // Como el Administrador de tareas: por proceso se suma cada tipo de motor y cuenta el más ocupado.
            var byEngine = new Dictionary<string, double>();
            pdh.Each(GPU_LOAD, (inst, v) =>
            {
                if (v <= 0.005) return;
                int us = inst.IndexOf('_', 4), et = inst.LastIndexOf("_engtype_", StringComparison.Ordinal);
                if (us < 0 || et < 0) return;
                string k = inst.Substring(4, us - 4) + "|" + inst.Substring(et + 9);
                double old; byEngine.TryGetValue(k, out old); byEngine[k] = old + v;
            });
            foreach (var kv in byEngine)
            {
                int pid; Proc p;
                if (int.TryParse(kv.Key.Substring(0, kv.Key.IndexOf('|')), out pid) && procs.TryGetValue(pid, out p))
                    p.Gpu = Math.Max(p.Gpu, kv.Value);
            }
            pdh.Each(GPU_MEM, (inst, v) =>
            {
                int us = inst.IndexOf('_', 4), pid; Proc p;
                if (us > 0 && int.TryParse(inst.Substring(4, us - 4), out pid) && procs.TryGetValue(pid, out p)) p.Vram += v;
            });
        }

        public void Dispose() { pdh.Dispose(); if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; } }

        /// <summary>Icono del programa como imagen PNG incrustable, o null.</summary>
        public static string IconData(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                using (Icon ico = Icon.ExtractAssociatedIcon(path))
                {
                    if (ico == null) return null;
                    using (var bmp = ico.ToBitmap())
                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
            catch (Exception) { return null; }   // apps de la Store y rutas protegidas no dejan leer su icono
        }
    }
}
