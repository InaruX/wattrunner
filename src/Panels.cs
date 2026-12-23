using System.Collections.Generic;
using System.Linq;

namespace Wattrunner
{
    /// <summary>
    /// Cómo ha puesto el usuario las cajas de la pestaña PC. Se guarda en una línea: r(…) es una fila y c(…) una columna,
    /// con lo que ocupa cada parte delante, como «r(300:c(600:power,400:media),700:history)». Lo pinta ui/paneles.js.
    /// </summary>
    internal static class Panels
    {
        public static readonly string[] All = { "power", "media", "history", "cpu", "gpu", "store", "apps", "chats" };

        /// <summary>Lo devuelve igual si está bien escrito, y vacío, que es «como viene», si no.</summary>
        public static string Clean(string s)
        {
            s = (s ?? "").Trim(); if (s == "" || s.Length > 600) return "";
            int i = 0; var seen = new HashSet<string>();
            return Node(s, ref i, seen, 0) && i == s.Length ? s : "";
        }

        static bool Node(string s, ref int i, HashSet<string> seen, int deep)
        {
            if (deep > 8) return false;
            if (i + 1 < s.Length && (s[i] == 'r' || s[i] == 'c') && s[i + 1] == '(')
            {
                i += 2; int n = 0;
                while (true)
                {
                    int from = i; while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
                    if (i == from || i - from > 5 || int.Parse(s.Substring(from, i - from)) < 1 || i >= s.Length || s[i++] != ':') return false;
                    if (!Node(s, ref i, seen, deep + 1) || i >= s.Length) return false;
                    n++; char c = s[i++]; if (c == ')') return n > 1; if (c != ',') return false;
                }
            }
            int at = i; while (i < s.Length && s[i] >= 'a' && s[i] <= 'z') i++;
            string name = s.Substring(at, i - at); return All.Contains(name) && seen.Add(name);
        }
    }
}
