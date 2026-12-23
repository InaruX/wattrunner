using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Wattrunner
{
    /// <summary>La temperatura de los discos, que se le pregunta a Windows sin abrirlos para leer.</summary>
    internal static class Drives
    {
        internal static double? Temp(int index)
        {
            using (var h = Devices.Open(@"\\.\PhysicalDrive" + index, 0, false))
            {
                if (h.IsInvalid) return null; bool awake;
                if (GetDevicePowerState(h, out awake) && !awake) return null;      // parado: no se le despierta para esto
                int n; var ask = new byte[12]; var b = new byte[1024];
                foreach (byte what in new byte[] { 52, 51 })      // la del disco y, si no la da, la de su controladora
                {
                    ask[0] = what; if (DeviceIoControl(h, 0x2D1400, ask, 12, b, b.Length, out n, IntPtr.Zero)) { var t = Reported(b, n); if (t != null) return t; }
                }
                ask[0] = 0; int bus = DeviceIoControl(h, 0x2D1400, ask, 12, b, b.Length, out n, IntPtr.Zero) && n >= 32 ? BitConverter.ToInt32(b, 28) : 0;
                if (bus != 3 && bus != 11) return null;
            }
            // Los SATA que no se lo dicen a Windows lo tienen en su tabla de estado, y para verla sí hacen falta permisos
            if (!Program.IsAdmin) return null;
            using (var h = Devices.Open(@"\\.\PhysicalDrive" + index, 0xC0000000, false))
            {
                if (h.IsInvalid) return null;
                var ask = new byte[33]; BitConverter.GetBytes(512).CopyTo(ask, 0); ask[4] = 0xd0; ask[5] = 1; ask[6] = 1; ask[7] = 0x4f; ask[8] = 0xc2; ask[9] = 0xa0; ask[10] = 0xb0;      // solo leer
                var b = new byte[16 + 512]; int n; return DeviceIoControl(h, 0x7C088, ask, ask.Length, b, b.Length, out n, IntPtr.Zero) && n >= 16 + 362 ? Table(b, 16) : null;
            }
        }
        /// <summary>Lo que contesta Windows: cuántos sensores hay y, de cada uno, su número y sus grados. El primero es el del conjunto.</summary>
        internal static double? Reported(byte[] b, int n)
        {
            if (n < 40) return null; int count = BitConverter.ToInt16(b, 12);
            for (int i = 0; i < count && 24 + i * 16 + 4 <= n; i++) { int t = BitConverter.ToInt16(b, 24 + i * 16 + 2); if (t > 0 && t < 120) return t; }
            return null;
        }
        /// <summary>La tabla SMART: 30 filas de 12 bytes. La 194 es la temperatura y la 190 la del aire, que algunos usan en su lugar.</summary>
        internal static double? Table(byte[] b, int from)
        {
            double? air = null;
            for (int i = 0; i < 30; i++)
            {
                int at = from + 2 + i * 12; if (at + 6 > b.Length) break; int t = b[at + 5]; if (t < 1 || t > 119) continue;
                if (b[at] == 194) return t; if (b[at] == 190) air = t;
            }
            return air;
        }
        [DllImport("kernel32.dll")] static extern bool GetDevicePowerState(SafeFileHandle h, out bool on);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] a, int an, byte[] b, int bn, out int n, IntPtr ov);
    }

    /// <summary>Cómo se llaman el procesador y la placa, sin lo que les sobra.</summary>
    internal static class Names
    {
        static string Reg(string key, string value) { using (var k = Registry.LocalMachine.OpenSubKey(key)) return k == null ? "" : Convert.ToString(k.GetValue(value)).Trim(); }
        public static string Cpu() { string n = CpuOf(Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString")); return n == "" ? "CPU" : n; }
        public static string Board() { const string k = @"HARDWARE\DESCRIPTION\System\BIOS"; return BoardOf(Reg(k, "BaseBoardManufacturer"), Reg(k, "BaseBoardProduct")); }

        internal static string CpuOf(string n)
        {
            n = Regex.Replace(n, @"\((R|TM)\)|®|™|\bCPU\b|@.*$|^\s*\d+(st|nd|rd|th) Gen\b|\b(\d+|Two|Three|Four|Six|Eight|Dual|Triple|Quad|Twelve|Sixteen)[- ]Core\b.*$|\bProcessor\b|\b(with|w/) Radeon.*$", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(n, @"\s+", " ").Trim();
        }
        internal static string BoardOf(string maker, string model)
        {
            if (Regex.IsMatch(model, @"^(|default string|to be filled.*|base board.*|system product name|not (applicable|available).*|none|n/a)$", RegexOptions.IgnoreCase)) return "";
            foreach (var k in new[] { "ASUS", "MSI|Micro-Star=MSI", "Gigabyte", "ASRock", "Biostar", "EVGA", "NZXT", "Dell", "HP|Hewlett.*=HP", "Lenovo", "Acer", "Intel", "Colorful", "Maxsun", "Huanan", "Razer", "Framework", "Samsung", "Microsoft" })
            {
                var p = k.Split('='); if (!Regex.IsMatch(maker, "^(" + p[0] + ")", RegexOptions.IgnoreCase)) continue;
                string name = p[p.Length - 1]; return model.StartsWith(name, StringComparison.OrdinalIgnoreCase) ? model : name + " " + model;
            }
            return Regex.IsMatch(maker, @"^(|default string|to be filled.*|system manufacturer|unknown)$", RegexOptions.IgnoreCase) ? model : Regex.Replace(maker, @",? *(Inc|Ltd|Co|Corp|Corporation|Computer|Technology|GmbH)\b\.?.*$", "", RegexOptions.IgnoreCase).Trim() + " " + model;
        }
    }

    /// <summary>Lo que dice una batería. Lo que queda y lo que cabe, en mWh; los vatios, con signo: menos es que sale.</summary>
    internal sealed class Cell
    {
        public double? Left, Full, Made, Watts;

        internal static List<Cell> Real()
        {
            var l = new List<Cell>();
            foreach (string p in Devices.Paths(new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a")))
                using (var h = Devices.Open(p, 0xC0000000, false))
                {
                    if (h.IsInvalid) continue; int n; var tag = new byte[4]; if (!DeviceIoControl(h, 0x294040, new byte[4], 4, tag, 4, out n, IntPtr.Zero) || BitConverter.ToInt32(tag, 0) == 0) continue;
                    var ask = new byte[12]; tag.CopyTo(ask, 0); var info = new byte[36]; if (!DeviceIoControl(h, 0x294044, ask, 12, info, 36, out n, IntPtr.Zero)) continue;
                    var wait = new byte[20]; tag.CopyTo(wait, 0); var state = new byte[16]; if (!DeviceIoControl(h, 0x29404C, wait, 20, state, 16, out n, IntPtr.Zero)) state = null;
                    var c = Of(info, state); if (c != null) l.Add(c);
                }
            return l;
        }
        internal static Cell Of(byte[] info, byte[] state)
        {
            uint caps = BitConverter.ToUInt32(info, 0); if ((caps & 0x80000000) == 0 || (caps & 0x20000000) != 0) return null;      // no es la del equipo, o es la de un SAI
            Func<uint, double?> ok = v => v == 0xffffffff || v == 0 ? (double?)null : v; bool relative = (caps & 0x40000000) != 0;      // en porcentaje, no en mWh
            var c = new Cell(); if (!relative) { c.Made = ok(BitConverter.ToUInt32(info, 12)); c.Full = ok(BitConverter.ToUInt32(info, 16)); }
            if (state == null || relative) return c;
            c.Left = ok(BitConverter.ToUInt32(state, 4)); int rate = BitConverter.ToInt32(state, 12); if (rate != int.MinValue) c.Watts = rate / 1000.0;
            return c;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] a, int an, byte[] b, int bn, out int n, IntPtr ov);
    }
}
