using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace Wattrunner
{
    /// <summary>La batería de un portátil. OnBattery es sin enchufar; Watts, lo que sale de ella, y ChargeWatts, lo que entra.</summary>
    internal sealed class BatteryReading { public double? Percent, Watts, ChargeWatts, Minutes, Health, LeftWh; public bool OnBattery, Charging; }

    /// <summary>
    /// Solo cuenta si el PC es un portátil: así un sobremesa con un SAI, que Windows también enseña como batería, no la muestra.
    /// </summary>
    internal sealed class BatteryWatch
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct PowerStatus { public byte Line, Flag, Percent, Saver; public int Life, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);

        // Las clases de caja de SMBIOS que se llevan encima: portátil, notebook, convertible, tableta…
        static readonly int[] Portable = { 8, 9, 10, 11, 12, 14, 30, 31, 32 };
        internal static bool IsLaptop(IEnumerable<int> chassis, byte flag) { return flag != 255 && (flag & 128) == 0 && chassis.Any(Portable.Contains); }

        internal static Func<PowerStatus> Status = () => { PowerStatus s; return GetSystemPowerStatus(out s) ? s : new PowerStatus { Line = 255, Flag = 255, Percent = 255, Life = -1 }; };
        internal static Func<List<int>> Chassis = () =>
        {
            var l = new List<int>();
            try
            {
                using (var q = new ManagementObjectSearcher(@"root\cimv2", "SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                using (var all = q.Get())
                    foreach (ManagementBaseObject m in all) { using (m) { var t = m["ChassisTypes"] as ushort[]; if (t != null) l.AddRange(t.Select(x => (int)x)); } }
            }
            catch (Exception ex) { Log.Write("Tipo de caja", ex); }
            return l;
        };

        static bool? laptop;
        /// <summary>Sin batería no hace falta preguntar por la caja. Se mira una vez: la caja no cambia.</summary>
        public static bool Laptop { get { if (laptop == null) { byte f = Status().Flag; laptop = f != 255 && (f & 128) == 0 && IsLaptop(Chassis(), f); } return laptop.Value; } }
        internal static void Forget() { laptop = null; }

        internal static Func<List<Cell>> Cells = Cell.Real;
        static double? Sum(List<Cell> all, Func<Cell, double?> what) { var l = all.Select(what).Where(v => v.HasValue).ToList(); return l.Count > 0 ? l.Sum() : null; }

        double drain, fill;
        /// <summary>Las baterías dan los vatios y lo que queda; Windows, el porcentaje y si está enchufado. Con dos baterías se suman.</summary>
        public BatteryReading Read(List<Cell> all)
        {
            var w = Status(); if ((w.Flag & 128) != 0) return null;      // 255 también: no se sabe
            double? left = Sum(all, c => c.Left), full = Sum(all, c => c.Full), made = Sum(all, c => c.Made);
            double? outW = Sum(all, c => c.Watts < 0 ? -c.Watts : null), inW = Sum(all, c => c.Watts > 0 ? c.Watts : null);
            var r = new BatteryReading { OnBattery = w.Line == 0, Charging = w.Line != 0 && (inW > .1 || (w.Flag & 8) != 0) };
            r.Percent = w.Percent <= 100 ? w.Percent : left.HasValue && full > 0 ? (double?)Math.Min(100, left.Value / full.Value * 100) : null;
            r.Health = full > 0 && made > 0 ? (double?)Math.Min(100, full.Value / made.Value * 100) : null; r.LeftWh = left / 1000;
            if (r.OnBattery) { fill = 0; if (outW > .1 && outW < 400) { r.Watts = outW; drain = drain > 0 ? drain + (outW.Value - drain) * .05 : outW.Value; } }
            else { drain = 0; if (inW > .1 && inW < 400) { r.ChargeWatts = inW; fill = fill > 0 ? fill + (inW.Value - fill) * .05 : inW.Value; } }
            // El tiempo va con la media de los últimos segundos: con el gasto de cada instante bailaría
            if (r.OnBattery) r.Minutes = left > 0 && drain > .1 ? left.Value / 1000 / drain * 60 : w.Life > 0 ? (double?)(w.Life / 60.0) : null;
            else if (r.Charging && fill > .5 && full > left) r.Minutes = (full.Value - left.Value) / 1000 / fill * 60;
            if (r.Minutes > 48 * 60) r.Minutes = null;
            return r;
        }
    }
}
