using System;
using System.Collections.Generic;
using System.Linq;

namespace Wattrunner
{
    /// <summary>
    /// Calcula los vatios que el PC saca del enchufe.
    ///   Medido:   CPU (contador de energía del procesador) y GPU (sensor de la tarjeta, placa completa).
    ///   Estimado: RAM, SSD, placa base, ventiladores y USB, según su actividad.
    ///   Si la fuente dice lo que entrega, ese es el total: lo que no es CPU, GPU, RAM ni SSD queda en la placa.
    ///   Fuente:   lo que se pierde en calor al convertir, según su curva 80 Plus a 230 V.
    /// </summary>
    internal static class PowerModel
    {
        // Eficiencia a 230 V según la carga: 2, 5, 10, 20, 50 y 100 %.
        // Los tramos de 20/50/100 % son los de la norma; por debajo son valores típicos.
        static readonly double[] LoadPoints = { 0.02, 0.05, 0.10, 0.20, 0.50, 1.00 };
        public static readonly Dictionary<string, double[]> Tiers = new Dictionary<string, double[]>
        {
            { "white",    new[] { .52, .69, .77, .82, .85, .82 } },
            { "bronze",   new[] { .55, .72, .80, .85, .88, .85 } },
            { "silver",   new[] { .58, .75, .83, .87, .90, .87 } },
            { "gold",     new[] { .62, .78, .86, .90, .92, .89 } },
            { "platinum", new[] { .65, .80, .88, .92, .94, .90 } },
            { "titanium", new[] { .70, .84, .90, .94, .96, .94 } },
        };

        const double VrmLoss = 0.10;        // calor en la alimentación de la CPU

        public sealed class Input
        {
            public double? Cpu, Gpu;
            public double CpuLoad;                               // 0..1
            public int RamSticks = 2;
            public List<double> DiskMBps = new List<double>();   // uno por SSD
            public List<double> DiskBusy = new List<double>();   // 0..1
            public List<KeyValuePair<double, bool>> Fans = new List<KeyValuePair<double, bool>>(); // rpm, ¿es bomba?
            public double Monitors;
            /// <summary>Lo que dice la fuente que está entregando, si lo dice, y qué fuente es.</summary>
            public double? Out; public int PsuMax; public string PsuTier;
            /// <summary>Un portátil sin enchufar: lo que sale de la batería, si se sabe. No hay fuente de por medio. Charge es lo que se lleva cargarla.</summary>
            public bool OnBattery; public double Charge;
        }

        public sealed class Result
        {
            public double Cpu, Gpu, Ram, Ssd, Board, Loss, Monitors, Charge, Dc, Wall, Eff, PsuLoad, Margin;
            public bool CpuMeasured, GpuMeasured, PsuMeasured, OnBattery;
            public double PsuMax; public string PsuTier;
        }

        public static double Efficiency(string tier, double load)
        {
            double[] e = Tiers[tier];
            if (load <= LoadPoints[0]) return e[0];
            for (int i = 1; i < LoadPoints.Length; i++)
                if (load <= LoadPoints[i])
                {
                    double t = (load - LoadPoints[i - 1]) / (LoadPoints[i] - LoadPoints[i - 1]);
                    return e[i - 1] + (e[i] - e[i - 1]) * t;
                }
            return e[e.Length - 1];
        }

        public static Result Compute(Input x, Config cfg)
        {
            var r = new Result { CpuMeasured = x.Cpu.HasValue, GpuMeasured = x.Gpu.HasValue, Monitors = x.OnBattery ? 0 : x.Monitors, OnBattery = x.OnBattery };
            r.Cpu = x.Cpu ?? cfg.cpuMax * (.1 + .9 * x.CpuLoad);
            r.Gpu = x.Gpu ?? 0;
            r.Ram = x.RamSticks * (1.6 + 1.9 * Math.Min(1, x.CpuLoad * 1.5));

            for (int i = 0; i < x.DiskMBps.Count; i++)
                r.Ssd += 0.6 + 5.0 * Math.Pow(Math.Min(1, x.DiskMBps[i] / 3000), 0.7) + 0.8 * x.DiskBusy[i];

            // Un ventilador de 120 mm gasta ~1,8 W a 1500 RPM y crece con el cubo de la velocidad.
            double fans = cfg.extraFans * 1.0;
            foreach (var f in x.Fans)
                if (f.Key > 0) fans += f.Value ? 4.0 : Math.Min(6, 0.2 + 1.6 * Math.Pow(f.Key / 1500, 3));
            r.Board = cfg.boardWatts + fans + r.Cpu * VrmLoss;

            r.Dc = r.Cpu + r.Gpu + r.Ram + r.Ssd + r.Board;
            r.PsuMax = x.PsuMax > 0 ? x.PsuMax : cfg.psuWatts; r.PsuTier = x.PsuTier != null && Tiers.ContainsKey(x.PsuTier) ? x.PsuTier : cfg.psuTier;
            // Una medida menor que la de CPU y gráfica juntas no puede ser: se sigue con la estimación. Se deja algo de hueco porque no se leen a la vez
            double sure = (r.CpuMeasured ? r.Cpu : 0) + r.Gpu;
            if (x.Out > (x.OnBattery ? 1 : 10) && x.Out >= sure * .8 && x.Out <= (x.OnBattery ? 400 : r.PsuMax * 1.3))
            {
                r.PsuMeasured = true; if (!r.CpuMeasured) r.Cpu = Math.Min(r.Cpu, Math.Max(5, x.Out.Value - r.Gpu - r.Ram - r.Ssd));
                r.Board = Math.Max(0, x.Out.Value - r.Cpu - r.Gpu - r.Ram - r.Ssd); r.Dc = x.Out.Value;
            }
            if (!x.OnBattery) { r.Charge = x.Charge; r.Dc += r.Charge; }
            r.PsuLoad = x.OnBattery ? 0 : r.Dc / r.PsuMax;
            r.Eff = x.OnBattery ? 1 : Efficiency(r.PsuTier, r.PsuLoad);
            double tower = r.Dc / r.Eff;
            r.Loss = tower - r.Dc;
            r.Wall = tower + r.Monitors;

            // Margen de error: 5 % en lo medido, 35 % en lo estimado, 3 puntos en la fuente, 30 % en monitores.
            double measured = r.PsuMeasured ? r.Dc : sure + r.Charge;
            double guessed = r.Dc - measured;
            r.Margin = Math.Sqrt(
                Math.Pow(measured * .05 / r.Eff, 2) + Math.Pow(guessed * .35 / r.Eff, 2) +
                Math.Pow(x.OnBattery ? 0 : tower * .03 / r.Eff, 2) + Math.Pow(r.Monitors * .30, 2));
            return r;
        }
    }
}
