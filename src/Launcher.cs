using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Wattrunner
{
    /// <summary>
    /// Lanzador: los juegos instalados aparecen solos y el resto de programas los elige el usuario en Ajustes.
    /// Solo abre lo que está en la lista, y lo hace a través del Explorador para que arranque con los
    /// permisos normales del usuario, aunque Wattrunner tenga los de administrador.
    /// </summary>
    internal sealed class Launcher : IDisposable
    {
        /// <summary>Carpeta de un juego instalado, para reconocer sus partidas.</summary>
        public sealed class GameRoot { public string Id, Name, Root, Exe; public bool Ignore; }
        sealed class App { public string Id, Name, Target, Shell, Cover, Root, Exe; public bool Game; public long Played; }

        static readonly HashSet<string> NotGames = new HashSet<string> { "228980", "431960" };   // componentes de Steam y Wallpaper Engine
        static readonly Regex Junk = new Regex(@"^(desinstal|uninstall)|\.(chm|txt|html?|url|pdf|bat)$|^https?:", RegexOptions.IgnoreCase);

        readonly Monitor monitor;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object gate = new object();
        readonly Dictionary<string, string> images = new Dictionary<string, string>();
        readonly Dictionary<string, long> played;
        Dictionary<string, App> visible = new Dictionary<string, App>();
        List<App> all = new List<App>();
        volatile Config cfg;
        volatile List<GameRoot> roots = new List<GameRoot>();
        public List<GameRoot> Roots { get { return roots; } }
        volatile bool closing;
        string sent, lastId; DateTime lastTime;

        static string PlayedPath { get { return Path.Combine(Config.DataDir, "lanzador.json"); } }

        public Launcher(Monitor monitor, Config cfg)
        {
            this.monitor = monitor; this.cfg = cfg;
            played = SafeFile.Read<Dictionary<string, long>>(PlayedPath) ?? new Dictionary<string, long>();
            var t = new Thread(Loop) { IsBackground = true, Name = "Lanzador", Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        public void SetConfig(Config c) { cfg = c; wake.Set(); }
        public void Dispose() { closing = true; wake.Set(); }

        void Loop()
        {
            int bad = 0;
            while (!closing)
            {
                bool ok = true; try { Refresh(); bad = 0; } catch (Exception ex) { ok = false; if (bad++ == 0) Log.Write("Lista del lanzador", ex); }
                wake.WaitOne(TimeSpan.FromMinutes(ok || bad > 5 ? 10 : .5));      // un juego recién instalado aparece solo
            }
        }

        void Refresh()
        {
            var list = SteamGames(); var steam = new HashSet<string>(list.Select(a => a.Target));
            foreach (var a in Installed()) if (!steam.Contains(a.Target)) list.Add(a);
            list.AddRange(Own(cfg.exes, list));
            var r = list.Where(a => a.Game && !string.IsNullOrEmpty(a.Root)).Select(a => new GameRoot { Id = a.Id, Name = a.Name, Root = a.Root, Exe = a.Exe }).ToList();
            foreach (string lib in SteamLibraries()) r.Add(new GameRoot { Root = Path.Combine(lib, @"steamapps\common\wallpaper_engine\"), Ignore = true });
            if (string.Join("|", r.Select(x => x.Id + x.Name + x.Root)) != string.Join("|", roots.Select(x => x.Id + x.Name + x.Root))) roots = r;
            Config c = cfg;
            lock (gate) foreach (var a in list) { long p; if (played.TryGetValue(a.Id, out p) && p > a.Played) a.Played = p; }
            var show = list.Where(a => a.Exe != null || (a.Game ? !c.launchHide.Contains(a.Id) : c.launchAdd.Contains(a.Id)))
                .OrderByDescending(a => a.Game).ThenByDescending(a => a.Played).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Take(80).ToList();
            foreach (var a in show)
            {
                lock (images) if (images.ContainsKey(a.Id)) continue;
                string img = (a.Cover != null ? Cover(a.Cover) : null) ?? IconOf(a.Shell);
                lock (images) images[a.Id] = img;
            }
            lock (gate) { all = list; visible = show.ToDictionary(a => a.Id); }

            lock (images) {
            var items = show.Select(a => new { id = a.Id, name = a.Name, game = a.Game, cover = a.Cover != null && images[a.Id] != null && images[a.Id].StartsWith("data:image/jpeg"), img = images[a.Id] }).ToList();
            string key = string.Join("|", items.Select(i => i.id + i.name));
            if (key == sent) return;
            sent = key; monitor.Keep("launch", new { type = "launch", items }); }
        }

        /// <summary>Todo lo que se puede elegir en Ajustes.</summary>
        public string Catalog()
        {
            Config c = cfg; List<App> list; lock (gate) list = all;
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new
            {
                type = "launchCatalog",
                apps = list.Where(a => a.Exe == null).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(a => new { id = a.Id, name = a.Name, game = a.Game, on = a.Game ? !c.launchHide.Contains(a.Id) : c.launchAdd.Contains(a.Id) })
            });
        }

        public void Open(string id)
        {
            App a;
            lock (gate)
            {
                if (!visible.TryGetValue(id ?? "", out a)) return;
                if (id == lastId && (DateTime.UtcNow - lastTime).TotalSeconds < 3) return;      // doble clic
                lastId = id; lastTime = DateTime.UtcNow;
            }
            var t = new Thread(() =>
            {
                try
                {
                    if (a.Exe != null && !File.Exists(a.Exe)) { monitor.Emit(new { type = "launchError", id = a.Id, text = L.T("No se encuentra el archivo de {0}. Quizá se ha movido o borrado.", a.Name) }); return; }
                    ShellOpen(a.Target, "", a.Exe == null ? "" : Path.GetDirectoryName(a.Exe));
                }
                catch (Exception ex)
                {
                    Log.Write("No se pudo abrir " + a.Name, ex);
                    monitor.Emit(new { type = "launchError", id = a.Id, text = L.T("Windows no ha podido abrir {0}.", a.Name) });
                    return;
                }
                lock (gate)
                {
                    played[a.Id] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if (Program.Testing) return;
                    try { SafeFile.Write(PlayedPath, played); }
                    catch (Exception ex) { Log.Write("No se pudo guardar lanzador.json", ex); }
                }
            }) { IsBackground = true, Name = "Abrir" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        // ---- Abrir sin permisos de administrador ----

        /// <summary>Se lo pide al escritorio, que corre como el usuario. Si no está, no se abre nada: nunca se hereda el permiso.</summary>
        internal static void ShellOpen(string target, string arguments = "", string folder = "")
        {
            object windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
            var args = new object[] { 0, 0, 8, 0, 1 };
            var by = new ParameterModifier(5); by[3] = true;
            object desk = windows.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows, args, new[] { by }, null, null);
            if (desk == null) throw new InvalidOperationException("No se encuentra el escritorio de Windows");
            object shell = Get(Get(desk, "Document"), "Application");
            shell.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, shell, new object[] { target, arguments, folder, "open", 1 });
        }

        static object Get(object o, string name) { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null); }

        // ---- Añadidos a mano ----

        internal static bool IsExe(string path) { return path != null && path.Length < 260 && Regex.IsMatch(path.Trim(), @"^[A-Za-z]:\\[^<>""/|?*:]+\.exe$", RegexOptions.IgnoreCase) && !path.Contains(@"\..\"); }

        static List<App> Own(List<Config.Item> exes, List<App> others)
        {
            var list = new List<App>(); var used = new HashSet<string>(others.Select(o => o.Id));
            foreach (var x in exes)
            {
                // Con el mismo número que ya le daba el diario, para no perder sus partidas
                string byFile = "x" + ShortId(x.id.ToLowerInvariant()), id = byFile; var m = GameLog.GameFolder.Match(x.id); if (m.Success) id = "x" + ShortId(m.Groups[1].Value.ToLowerInvariant());
                if (!used.Add(id) && !used.Add(id = byFile)) continue;
                list.Add(new App { Id = id, Name = x.name, Target = x.id, Shell = x.id, Exe = x.id, Game = true, Root = Own(x.id) });
            }
            return list;
        }
        /// <summary>La carpeta que cuenta como el juego. Si está suelto en Descargas, el Escritorio o parecidos, solo su archivo.</summary>
        internal static string Own(string exe)
        {
            string dir = Path.GetDirectoryName(exe).TrimEnd('\\'); var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var wide = new[] { Environment.SpecialFolder.Desktop, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath).Concat(new[] { Path.Combine(home, "Downloads") });
            return dir.Length < 3 || wide.Any(w => w.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase)) || GameLog.GameFolder.IsMatch(dir + @"\x\") && !GameLog.GameFolder.IsMatch(dir + "\\") ? exe : dir + "\\";
        }

        /// <summary>Busca en los discos y manda a la ventana lo que encuentra, sin lo que ya sale en el lanzador.</summary>
        public void FindExes(Action<string> post)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; var known = roots.Where(r => r.Exe == null && r.Root.EndsWith("\\")).Select(r => r.Root).ToList();
            if (!ExeFinder.Start(known, (l, part) => post(js.Serialize(new { type = "launchExes", part, exes = l.Select(e => new { path = e.Path, name = e.Name, game = e.Game }) })), n => post(js.Serialize(new { type = "launchExes", n }))))
                post(js.Serialize(new { type = "launchExes", n = 0 }));
        }

        // ---- Qué hay instalado ----

        internal static string ShortId(string s)
        {
            using (var h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 8).Replace("-", "").ToLowerInvariant();
        }

        static string Field(string text, string name)
        {
            var m = Regex.Match(text, "\"" + name + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : null;
        }

        static List<App> SteamGames()
        {
            var list = new List<App>();
            string root = SteamRoot(); if (root == null) return list;
            var seen = new HashSet<string>();
            foreach (string lib in SteamLibraries())
            {
                string dir = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir, "appmanifest_*.acf"))
                {
                    string t;
                    try { t = File.ReadAllText(f); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }      // Steam lo está escribiendo, o no se deja leer
                    string id = Field(t, "appid"), name = Field(t, "name"); int state; long last;
                    int.TryParse(Field(t, "StateFlags"), out state); long.TryParse(Field(t, "LastPlayed"), out last);
                    if (id == null || !Regex.IsMatch(id, "^\\d+$") || name == null || NotGames.Contains(id) || (state & 4) == 0 || !seen.Add(id)) continue;
                    list.Add(new App { Id = "s" + id, Name = name, Target = "steam://rungameid/" + id, Shell = "shell:AppsFolder\\steam://rungameid/" + id, Game = true, Played = last, Root = Path.Combine(dir, "common", Field(t, "installdir") ?? "?") + "\\", Cover = FindCover(root, id) });
                }
            }
            return list;
        }

        static string SteamRoot() { string r = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; return string.IsNullOrEmpty(r) ? null : r.Replace('/', '\\'); }

        static IEnumerable<string> SteamLibraries()
        {
            string root = SteamRoot(); if (root == null) return new string[0];
            var libs = new List<string> { root }; string vdf = Path.Combine(root, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf)) foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            return libs.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Horas totales que Steam tiene apuntadas de los juegos instalados. minutes es null si no las guarda.</summary>
        public object SteamHours()
        {
            List<App> list; lock (gate) list = all.Where(a => a.Game && a.Id.StartsWith("s") && a.Target.StartsWith("steam://")).ToList();
            var minutes = new Dictionary<string, int>();
            try
            {
                string dir = Path.Combine(SteamRoot() ?? "?", "userdata");
                if (Directory.Exists(dir)) foreach (string user in Directory.GetDirectories(dir))
                {
                    string f = Path.Combine(user, @"config\localconfig.vdf"); if (!File.Exists(f)) continue;
                    string t = File.ReadAllText(f);
                    foreach (var a in list) foreach (Match m in Regex.Matches(t, "\"" + a.Id.Substring(1) + "\"\\s*\\{([^{}]*)"))
                    {
                        int n, had; if (int.TryParse(Field(m.Groups[1].Value, "Playtime"), out n) && (!minutes.TryGetValue(a.Id, out had) || n > had)) minutes[a.Id] = n;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* Steam lo está escribiendo: se verá la próxima vez */ }
            return list.Select(a => new { id = a.Id, name = a.Name, last = a.Played, minutes = minutes.ContainsKey(a.Id) ? (int?)minutes[a.Id] : null, img = Art(a.Id) }).ToArray();
        }

        /// <summary>Carátula o icono de un juego, también si ya no está instalado pero Steam guarda su imagen.</summary>
        public string Art(string id)
        {
            string img; lock (images) if (images.TryGetValue(id, out img)) return img;
            string root = SteamRoot(), cover = root != null && Regex.IsMatch(id, "^s\\d+$") ? FindCover(root, id.Substring(1)) : null;
            if (cover == null) return null;
            img = Cover(cover); lock (images) images[id] = img; return img;
        }

        static string FindCover(string root, string id)
        {
            string dir = Path.Combine(root, @"appcache\librarycache\" + id);
            if (!Directory.Exists(dir)) return null;
            return new[] { "library_600x900.jpg", "library_capsule.jpg" }.SelectMany(n => Directory.GetFiles(dir, n, SearchOption.AllDirectories)).FirstOrDefault();
        }

        /// <summary>Los programas del menú Inicio, también los de la Store.</summary>
        static List<App> Installed()
        {
            var list = new List<App>(); var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase); var known = KnownGames();
            EachApp(item =>
            {
                string name = Get(item, "Name") as string, path = Get(item, "Path") as string;
                if (name == null || path == null) return;
                string exe = Prop(item, "System.Link.TargetParsingPath"), args = Prop(item, "System.Link.Arguments");
                if (Junk.IsMatch(name) || Junk.IsMatch(path) || Junk.IsMatch(exe)) return;
                if (Regex.IsMatch(exe, @"^[A-Za-z]:\\") && !File.Exists(exe) && !Directory.Exists(exe)) return;     // acceso directo de algo ya desinstalado
                bool steam = path.StartsWith("steam://", StringComparison.OrdinalIgnoreCase);
                if (!steam && !names.Add(name)) return;
                bool game = GameLog.GameFolder.IsMatch(exe) || known.Contains(exe)
                    || args.Contains("--launch-product=");
                if (!game && path.Contains("!"))
                {
                    string dir = Prop(item, "System.AppUserModel.PackageInstallPath");
                    try { game = dir != "" && File.Exists(Path.Combine(dir, "MicrosoftGame.config")); } catch (ArgumentException) { }
                }
                // «Riot Games» es también la carpeta de su propio cliente, que no es un juego
                if (exe.EndsWith("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase) && !args.Contains("--launch-product=")) game = false;
                string folder = null; var inGames = GameLog.GameFolder.Match(exe);
                if (args.Contains("--launch-product=league_of_legends")) folder = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(exe)), @"League of Legends\Game\");
                else if (inGames.Success) folder = inGames.Value;
                else if (known.Contains(exe)) folder = Path.GetDirectoryName(exe) + "\\";
                else if (game && path.Contains("!")) folder = Prop(item, "System.AppUserModel.PackageInstallPath").TrimEnd('\\') + "\\";
                list.Add(new App { Root = folder, Id = ShortId(path), Name = name, Target = steam ? path : "shell:AppsFolder\\" + path, Shell = "shell:AppsFolder\\" + path, Game = game });
            });
            return list;
        }

        static void EachApp(Action<object> each)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            object folder = shell.GetType().InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, new object[] { "shell:AppsFolder" });
            if (folder == null) return;
            object items = folder.GetType().InvokeMember("Items", BindingFlags.InvokeMethod, null, folder, null);
            foreach (object item in (System.Collections.IEnumerable)items) each(item);
        }

        static string Prop(object item, string name)
        {
            try { return item.GetType().InvokeMember("ExtendedProperty", BindingFlags.InvokeMethod, null, item, new object[] { name }) as string ?? ""; }
            catch (TargetInvocationException) { return ""; }
            catch (COMException) { return ""; }
        }

        /// <summary>Los ejecutables que la barra de juegos de Windows ha reconocido como juegos.</summary>
        internal static HashSet<string> KnownGames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                if (k != null) foreach (string n in k.GetSubKeyNames()) using (var s = k.OpenSubKey(n))
                {
                    string exe = s == null ? null : s.GetValue("MatchedExeFullPath") as string;
                    if (!string.IsNullOrEmpty(exe)) set.Add(exe);
                }
            return set;
        }

        // ---- Imágenes ----

        static string Cover(string path)
        {
            try
            {
                using (var src = Image.FromFile(path))
                using (var bmp = new Bitmap(220, 330, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(src, 0, 0, 220, 330); }
                    using (var ms = new MemoryStream())
                    using (var p = new EncoderParameters(1))
                    {
                        p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 84L);
                        bmp.Save(ms, ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg"), p);
                        return "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
            catch (Exception ex) { Log.Write("Carátula " + path, ex); return null; }
        }

        static string IconOf(string shellPath)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                Guid iid = typeof(IImageFactory).GUID; IImageFactory f;
                if (SHCreateItemFromParsingName(shellPath, IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
                if (f.GetImage(new Size96 { cx = 96, cy = 96 }, 4, out h) != 0) return null;      // 4 = solo icono
                DibSection d; if (GetObject(h, Marshal.SizeOf(typeof(DibSection)), out d) == 0 || d.bits == IntPtr.Zero || d.bpp != 32) return null;
                using (var raw = new Bitmap(d.width, d.height, d.stride, PixelFormat.Format32bppPArgb, d.bits))
                using (var bmp = new Bitmap(raw))
                using (var ms = new MemoryStream())
                {
                    if (d.biHeight > 0) bmp.RotateFlip(RotateFlipType.RotateNoneFlipY);
                    bmp.Save(ms, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
            catch (Exception ex) { Log.Write("Icono " + shellPath, ex); return null; }
            finally { if (h != IntPtr.Zero) DeleteObject(h); }
        }

        [StructLayout(LayoutKind.Sequential)] struct Size96 { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)]
        struct DibSection
        {
            public int type, width, height, stride; public short planes, bpp; public IntPtr bits;
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biX, biY, biUsed, biImportant;
            public int m0, m1, m2; public IntPtr section; public int offset;
        }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory { [PreserveSig] int GetImage(Size96 size, int flags, out IntPtr bitmap); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IImageFactory item);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr h, int size, out DibSection d);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    }
}
