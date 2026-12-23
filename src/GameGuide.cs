using System;
using System.Linq;

namespace Wattrunner
{
    /// <summary>Qué página abre el botón «Guía» de cada juego: la que diga Ajustes y, si no, una búsqueda.</summary>
    internal static class GameGuide
    {
        public static string Url(string name, bool search, System.Collections.Generic.List<Config.Service> own)
        {
            string n = (name ?? "").Trim().ToLowerInvariant(); var mine = search ? null : own.FirstOrDefault(g => n.StartsWith(g.id.ToLowerInvariant(), StringComparison.Ordinal)); if (mine != null) return mine.url;
            return "https://duckduckgo.com/?kae=d&q=" + Uri.EscapeDataString((name ?? "juego").Trim() + L.T(" wiki guía"));
        }
    }
}
