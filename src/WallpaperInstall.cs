using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Wattrunner
{
    /// <summary>Copia el fondo a los proyectos de Wallpaper Engine. No cambia el fondo que esté puesto.
    /// Es la misma página que la ventana: solo cambia de dónde puede cargar y se añade el puente (fondo.js) con la clave de este PC.</summary>
    internal static class WallpaperInstall
    {
        /// <summary>Devuelve null si todo va bien, o el motivo del fallo. «where» es la carpeta de Wallpaper Engine; sin ella se busca en Steam.</summary>
        public static string Run(Config cfg, string where)
        {
            try
            {
                string engine = where ?? Find(); if (engine == null) return L.T("No encuentro Wallpaper Engine en tus bibliotecas de Steam.");
                if (where != null && !Directory.Exists(where)) return L.T("No existe la carpeta {0}.", where);
                string here = AppDomain.CurrentDomain.BaseDirectory, ui = Path.Combine(here, "ui"), extra = Path.Combine(here, "fondo"), to = Path.Combine(engine, @"projects\myprojects", Product.Id.ToLowerInvariant());
                string html = File.ReadAllText(Path.Combine(ui, "index.html"), Encoding.UTF8), page = Page(html, cfg.port); if (page == null) return L.T("La página ha cambiado y no sé adaptarla al fondo.");
                string key = WallpaperServer.LoadKey(); if (!Regex.IsMatch(key, "^[0-9a-f]{32,}$")) return L.T("La clave guardada no es válida. Borra clave.txt de la carpeta de datos y vuelve a abrir Wattrunner.");
                Copy(ui, to); Copy(extra, to);
                var utf8 = new UTF8Encoding(false);
                File.WriteAllText(Path.Combine(to, "clave.js"), "const WR = { port: " + cfg.port + ", key: '" + key + "', lang: '" + L.Lang + "' };\n", utf8);
                File.WriteAllText(Path.Combine(to, "index.html"), page, utf8);
                // Las opciones que enseña Wallpaper Engine, en el idioma de la app
                string options = Path.Combine(to, "project.json"); File.WriteAllText(options, Regex.Replace(File.ReadAllText(options, Encoding.UTF8), "(\"(?:description|text|label)\": \")([^\"]+)", m => m.Groups[1].Value + L.T(m.Groups[2].Value)), utf8);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        internal static string Page(string html, int port)
        {
            const string csp = "script-src 'self'; style-src 'self'; img-src 'self' data:", first = "<script src=\"fallos.js\">";
            if (!html.Contains(csp) || !html.Contains(first)) return null;
            return html.Replace(csp, "script-src 'self' file:; style-src 'self' file:; img-src 'self' file: data:; connect-src http://127.0.0.1:" + port)
                .Replace(first, "<script src=\"clave.js\"></script>\n<script src=\"fondo.js\"></script>\n" + first);
        }

        static string Find()
        {
            string steam; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) steam = k == null ? null : k.GetValue("SteamPath") as string; if (steam == null) return null;
            string list = Path.Combine(steam, @"steamapps\libraryfolders.vdf"); if (!File.Exists(list)) return null;
            return Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"(.+?)\"").Cast<Match>().Select(m => Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common\wallpaper_engine")).FirstOrDefault(d => File.Exists(Path.Combine(d, "wallpaper64.exe")));
        }

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }
}
