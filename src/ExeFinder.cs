using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Wattrunner
{
    /// <summary>
    /// Busca ejecutables en los discos, para añadir al lanzador los juegos que no tienen acceso en el menú Inicio. Solo mira nombres de archivo.
    /// Marca los que parecen juegos por lo que llevan al lado: las piezas de Unity, Unreal, Godot, Steam, Epic o GOG.
    /// </summary>
    internal sealed class ExeFinder
    {
        public sealed class Exe { public string Path, Name; public bool Game; }

        const int Depth = 8, Most = 6000;
        internal static int MaxSecs = 90;
        internal static Func<string[]> Drives = () => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToArray();
        static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'), Users = Path.GetDirectoryName(Profile) ?? "";
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "Windows.old", "ProgramData", "System Volume Information", "Recovery", "PerfLogs", "WindowsApps", "Common Files", "Windows Kits", "Reference Assemblies", "node_modules", "dotnet", "Temp",
            "MSBuild", "WindowsPowerShell", "Windows Defender", "Package Cache", "Installer", "_CommonRedist", "CommonRedist", "Redist", "Redistributables", "DirectX", "dosdevices", "drive_c",
        };
        /// <summary>Nunca se enseñan: no abren ningún juego.</summary>
        static readonly Regex Never = new Regex(@"unins|crash|redist|dxsetup|dxwebsetup|dotnet|vcruntime|cefprocess|subprocess|^(cef|7z|curl|ffmpeg|ffprobe|python|pythonw|node|git)\.exe$", RegexOptions.IgnoreCase);
        /// <summary>Se pueden buscar, pero no se proponen.</summary>
        static readonly Regex NotGame = new Regex(@"launcher|setup|install|updat|helper|cheat|battleye|beservice|anticheat|overlay|config|settings|server|editor|report|tool|browser|error|diag|service|driver|monitor|debug|console|download|util|(^|[-_ ])(cmd|cli|room|test)$|benchmark|proxy|packager|compiler|convert", RegexOptions.IgnoreCase);
        static readonly Regex Sign = new Regex(@"^(UnityPlayer|GameAssembly|steam_api(64)?|EOSSDK-.*|Galaxy(64)?|GalaxyPeer(64)?|fmod(64|ex|ex64|studio)?|bink2?w(32|64)|xinput1_[34]|PhysX3?_.*|OpenAL32|SDL2|nw|UE4SS)\.dll$|\.(pck|pak|vpk|forge|rpf|bsa|ba2|big|xnb|rgss3a|rgssad)$|^(data\.win|globalgamemanagers|goggame-\d+\.info)$", RegexOptions.IgnoreCase);
        /// <summary>Un programa hecho con un navegador por dentro: lleva también .pak y otras piezas de juego.</summary>
        static readonly Regex Web = new Regex(@"^(resources|chrome_\d+_percent|cef.*|icudtl)\.(pak|dat)$", RegexOptions.IgnoreCase), Sure = new Regex(@"^(UnityPlayer|GameAssembly|steam_api(64)?|EOSSDK-.*|Galaxy(64)?|nw)\.dll$|^(data\.win|globalgamemanagers|goggame-\d+\.info)$", RegexOptions.IgnoreCase);
        static readonly Regex Vague = new Regex(@"^(game|start|play|main|run|app|nw|client|win(32|64)?|x64|x86|bin|application)$", RegexOptions.IgnoreCase);

        static int busy;
        /// <summary>Una búsqueda cada vez. done recibe la lista, y si se ha quedado a medias por tiempo o por cantidad.</summary>
        public static bool Start(List<string> known, Action<List<Exe>, bool> done, Action<int> step)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return false;
            new Thread(() =>
            {
                var l = new List<Exe>(); bool part = false;
                try { l = Search(known, out part, step); } catch (Exception ex) { part = true; Log.Write("Buscar ejecutables", ex); } finally { Interlocked.Exchange(ref busy, 0); }
                done(l, part);
            }) { IsBackground = true, Name = "Buscar ejecutables", Priority = ThreadPriority.BelowNormal }.Start();
            return true;
        }

        /// <summary>known: carpetas de los juegos que ya salen, que no se miran.</summary>
        internal static List<Exe> Search(List<string> known, out bool part, Action<int> step)
        {
            var clock = Stopwatch.StartNew(); var found = new List<Exe>(); part = false; long told = 0;
            var skip = new HashSet<string>(known.Select(k => k.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            // A lo ancho: si no da tiempo a todo, lo que falta es lo más hondo
            var line = new Queue<KeyValuePair<DirectoryInfo, int>>(Drives().Select(d => new KeyValuePair<DirectoryInfo, int>(new DirectoryInfo(d), 0)));
            while (line.Count > 0)
            {
                if (clock.Elapsed.TotalSeconds > MaxSecs || found.Count >= Most) { part = true; break; }
                var at = line.Dequeue(); var exes = new List<string>(); bool sign = false, sure = false, web = false; var subs = new List<DirectoryInfo>();
                try
                {
                    foreach (var e in at.Key.EnumerateFileSystemInfos())
                    {
                        if ((e.Attributes & FileAttributes.Directory) != 0) { subs.Add((DirectoryInfo)e); continue; }
                        if (e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { if (!Never.IsMatch(e.Name)) exes.Add(e.FullName); }
                        else { sign |= Sign.IsMatch(e.Name); sure |= Sure.IsMatch(e.Name); web |= Web.IsMatch(e.Name); }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { /* no deja verla: se sigue con las demás */ }
                string here = at.Key.FullName.TrimEnd('\\');
                bool unreal = subs.Any(s => s.Name.Equals("Engine", StringComparison.OrdinalIgnoreCase)) && subs.Count > 1, inside = Regex.IsMatch(here, @"\\Binaries\\Win(64|32|GDK)$", RegexOptions.IgnoreCase), folder = GameLog.GameFolder.IsMatch(here + "\\");
                foreach (string f in exes)
                {
                    string bare = Path.GetFileNameWithoutExtension(f); bool unity = subs.Any(s => s.Name.Equals(bare + "_Data", StringComparison.OrdinalIgnoreCase));
                    found.Add(new Exe { Path = f, Name = NameOf(f), Game = !NotGame.IsMatch(bare) && (unity || sure || sign && !web || unreal || inside || folder) });
                }
                if (at.Value < Depth) foreach (var s in subs) if (Worth(s, here, skip)) line.Enqueue(new KeyValuePair<DirectoryInfo, int>(s, at.Value + 1));
                if (step != null && clock.ElapsedMilliseconds - told > 700) { told = clock.ElapsedMilliseconds; step(found.Count); }
            }
            // En Unreal, el de la carpeta principal abre al de dentro: se propone solo el primero
            var tops = found.Where(e => e.Game && !Regex.IsMatch(e.Path, @"\\Binaries\\Win", RegexOptions.IgnoreCase)).Select(e => Path.GetDirectoryName(e.Path) + "\\").Distinct().ToList();
            foreach (var e in found.Where(e => e.Game && Regex.IsMatch(e.Path, @"\\Binaries\\Win", RegexOptions.IgnoreCase))) if (tops.Any(t => t.Length > 4 && e.Path.StartsWith(t, StringComparison.OrdinalIgnoreCase))) e.Game = false;
            return found.OrderByDescending(e => e.Game).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static bool Worth(DirectoryInfo d, string parent, HashSet<string> skip)
        {
            string n = d.Name; if (n.StartsWith("$") || n.StartsWith(".") || Skip.Contains(n) || skip.Contains(d.FullName) || (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) return false;
            if (n.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("Microsoft Games", StringComparison.OrdinalIgnoreCase)) return false;
            if (n.Equals("bin", StringComparison.OrdinalIgnoreCase) && parent.EndsWith(@"\Steam", StringComparison.OrdinalIgnoreCase)) return false;
            if (parent.Equals(Users, StringComparison.OrdinalIgnoreCase)) return d.FullName.Equals(Profile, StringComparison.OrdinalIgnoreCase);      // las carpetas de los demás usuarios no se miran
            return true;
        }

        /// <summary>El del archivo. Si no dice nada, como «game», o es de un motor, el de su carpeta.</summary>
        internal static string NameOf(string path)
        {
            string n = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"[-_ ]?(Win(64|32|GDK)[-_]Shipping|Shipping|x64|x86|win64|win32|64bit)$", "", RegexOptions.IgnoreCase); string dir = Path.GetDirectoryName(path);
            while (Vague.IsMatch(n) && dir != null && Path.GetFileName(dir) != "") { n = Path.GetFileName(dir); dir = Path.GetDirectoryName(dir); }
            n = Regex.Replace(n, "[_]+", " ").Trim(); return n == "" ? Path.GetFileName(path) : n.Length > 40 ? n.Substring(0, 40) : n;
        }
    }
}
