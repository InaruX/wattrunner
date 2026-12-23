using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Wattrunner
{
    /// <summary>
    /// Antes de la 0.13 los ventiladores de la placa se guardaban por su puesto en el chip (mb0, mb1…). Armoury Crate los da por su nombre, y el puesto
    /// de cada uno está en un archivo suyo: así los nombres que ya puso el usuario siguen valiendo. El archivo solo se lee.
    /// </summary>
    internal static class FanNames
    {
        const int MaxFile = 4 * 1024 * 1024;
        static Dictionary<string, string> known;

        /// <summary>Cómo se llamaba antes un ventilador de Armoury Crate, o null.</summary>
        internal static string Old(string name)
        {
            if (known == null)
            {
                var d = new Dictionary<string, string>();
                try { string f = Newest(); if (f != null) foreach (var k in Asus(File.ReadAllBytes(f))) d[k.Value] = "mb" + k.Key; } catch (Exception ex) { Log.Write("Nombres de los ventiladores", ex); }
                known = d;
            }
            string old; return known.TryGetValue(name ?? "", out old) ? old : null;
        }

        static string Newest()
        {
            return new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(Environment.GetFolderPath).Where(p => p != "").Distinct().Select(r => Path.Combine(r, @"ASUS\AsusFanControlService"))
                .Where(Directory.Exists).SelectMany(Directory.GetDirectories).Select(d => new FileInfo(Path.Combine(d, "FanInfo.data"))).Where(f => f.Exists && f.Length > 0 && f.Length < MaxFile).OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).FirstOrDefault();
        }

        // Banco del chip Nuvoton de cada conector, en el orden en que se numeraban
        static readonly int[] Banks = { 1, 2, 3, 8, 9, 10, 11 };
        /// <summary>La lista de conectores de Armoury Crate (Fan_Info.FanRPMSensors en el Fan.proto que trae al lado). Solo vale para chips Nuvoton.</summary>
        internal static Dictionary<int, string> Asus(byte[] file)
        {
            var found = new Dictionary<int, string>();
            foreach (var item in Fields(file, 0, file.Length).Where(f => f.Id == 21 && f.Text))
            {
                string name = null; int bank = -1;
                foreach (var f in Fields(file, item.From, item.To)) if (f.Id == 3 && f.Text) name = Clean(Encoding.UTF8.GetString(file, f.From, f.To - f.From)); else if (f.Id == 5 && !f.Text) bank = (int)Math.Min(f.Value, 999);
                int i = Array.IndexOf(Banks, bank); if (i >= 0 && name != null) found[i] = name;
            }
            return found;
        }
        struct Field { public int Id, From, To; public bool Text; public ulong Value; }
        static IEnumerable<Field> Fields(byte[] b, int at, int end)
        {
            while (at < end)
            {
                ulong tag = Number(b, ref at, end); var f = new Field { Id = (int)(tag >> 3) }; int kind = (int)(tag & 7);
                if (kind == 0) f.Value = Number(b, ref at, end);
                else if (kind == 2) { ulong n = Number(b, ref at, end); if (n > (ulong)(end - at)) throw new InvalidDataException("El archivo está cortado."); f.Text = true; f.From = at; f.To = at += (int)n; }
                else if (kind == 1 || kind == 5) { at += kind == 1 ? 8 : 4; continue; }
                else throw new InvalidDataException("El archivo no tiene el formato esperado.");
                yield return f;
            }
        }
        static ulong Number(byte[] b, ref int at, int end)
        {
            ulong v = 0; for (int s = 0; s < 64; s += 7) { if (at >= end) throw new InvalidDataException("El archivo está cortado."); byte c = b[at++]; v |= (ulong)(c & 127) << s; if (c < 128) return v; }
            throw new InvalidDataException("El archivo no tiene el formato esperado.");
        }
        static string Clean(string s) { s = Regex.Replace(s ?? "", @"[\p{C}\s]+", " ").Trim(); return s == "" ? null : s.Length > 28 ? s.Substring(0, 28).Trim() : s; }
    }
}
