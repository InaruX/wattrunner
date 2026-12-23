using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>Textos en el idioma elegido. Se escriben en español y ui\en.js, el mismo archivo que usa la pantalla, trae cada uno en inglés.
    /// Lo que falte se queda en español. tools\textos.js comprueba que no falte ninguno.</summary>
    internal static class L
    {
        static readonly string[] Spanish = { "es", "ca", "gl", "eu", "ast" };
        static Dictionary<string, string> english;
        public static volatile string Lang = "es";

        /// <summary>El de Ajustes y, en automático, el de Windows: español si es una de las lenguas de España y, si no, inglés.</summary>
        public static string Of(string setting)
        {
            return setting == "es" || setting == "en" ? setting : Spanish.Contains(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ? "es" : "en";
        }

        public static void Set(Config c)
        {
            string to = Of(c.lang);
            if (to == "en" && english == null) english = Load();
            Lang = to;
        }

        static Dictionary<string, string> Load()
        {
            try
            {
                string s = File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui", "en.js"), Encoding.UTF8);
                int a = s.IndexOf('{'), b = s.LastIndexOf('}');
                return new JavaScriptSerializer { MaxJsonLength = 4000000 }.Deserialize<Dictionary<string, string>>(s.Substring(a, b - a + 1));
            }
            catch (Exception ex) { Log.Write("No se pudo leer en.js", ex); return new Dictionary<string, string>(); }
        }

        /// <summary>«L.T("Jellyfin no responde en {0}.", url)»</summary>
        public static string T(string s, params object[] v)
        {
            string t; var d = english; if (Lang != "en" || d == null || !d.TryGetValue(s, out t)) t = s;
            for (int i = 0; i < v.Length; i++) t = t.Replace("{" + i + "}", Convert.ToString(v[i], CultureInfo.InvariantCulture));
            return t;
        }
    }
}
