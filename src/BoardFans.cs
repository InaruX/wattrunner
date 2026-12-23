using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace Wattrunner
{
    /// <summary>Quien sabe ponerle una curva a los ventiladores de la placa. Aparte, para poder probarlo sin tocar ninguno.</summary>
    internal interface IBoardFans : IDisposable
    {
        /// <summary>Los nombres de los conectores, o null si ahora no contesta.</summary>
        HashSet<string> Fans();
        /// <summary>Temperatura y velocidad, de 0 a 255.</summary>
        int[][] Now(string fan);
        void Put(string fan, int[][] curve);
    }

    /// <summary>
    /// Los de una placa ASUS, pidiéndoselo al servicio de ventiladores de Armoury Crate. Se usa solo la orden que no guarda: lo que el usuario
    /// tiene puesto en Armoury Crate no cambia, y al reiniciar el PC vuelve solo.
    /// </summary>
    internal sealed class AsusFans : IBoardFans
    {
        static readonly Guid Manager = new Guid("14083C53-B8E7-48E4-9320-811F3478C4A4");
        internal static Func<bool> Ready = () => Program.IsAdmin && Process.GetProcessesByName("AsusFanControlService").Select(p => { p.Dispose(); return true; }).ToList().Count > 0;
        object root, list; readonly Dictionary<string, object> fans = new Dictionary<string, object>();
        internal static bool Pump(string name) { return Programs.Has(name, "pump|water|flow"); }

        public HashSet<string> Fans()
        {
            if (!Ready()) { Dispose(); return null; }
            if (root == null)
            {
                root = Activator.CreateInstance(Type.GetTypeFromCLSID(Manager, true)); list = AsusGiver.Get(root, "Controls"); int n = Math.Min(32, Convert.ToInt32(AsusGiver.Get(list, "Count")));
                for (int i = 0; i < n; i++) { object f = AsusGiver.Get(list, "Item", i); string name = Convert.ToString(AsusGiver.Get(f, "Name")); if (Pump(name) || name == "" || fans.ContainsKey(name)) AsusGiver.Free(f); else fans[name] = f; }
            }
            return new HashSet<string>(fans.Keys);
        }

        public int[][] Now(string fan)
        {
            object c = AsusGiver.Get(fans[fan], "CurrentFanCurve");
            try { return Points(c, (p, i) => new[] { Convert.ToInt32(AsusGiver.Get(p, "Temperature")), Convert.ToInt32(AsusGiver.Get(p, "Speed")) }); } finally { AsusGiver.Free(c); }
        }
        public void Put(string fan, int[][] curve)
        {
            object c = AsusGiver.Get(fans[fan], "CurrentFanCurve");
            try
            {
                if (Convert.ToInt32(AsusGiver.Get(c, "Count")) != curve.Length) throw new InvalidOperationException("La curva tiene otro número de puntos");
                Points(c, (p, i) => { AsusGiver.Do(p, "Temperature", BindingFlags.SetProperty, curve[i][0]); AsusGiver.Do(p, "Speed", BindingFlags.SetProperty, curve[i][1]); return null; });
                AsusGiver.Do(fans[fan], "ApplyFanCurveButNotSave", BindingFlags.InvokeMethod, c);
            }
            finally { AsusGiver.Free(c); }
        }
        static int[][] Points(object c, Func<object, int, int[]> what)
        {
            var l = new int[Math.Min(16, Convert.ToInt32(AsusGiver.Get(c, "Count")))][];
            for (int i = 0; i < l.Length; i++) { object p = AsusGiver.Get(c, "Item", i); try { l[i] = what(p, i); } finally { AsusGiver.Free(p); } }
            return l;
        }
        public void Dispose() { foreach (object f in fans.Values) AsusGiver.Free(f); fans.Clear(); AsusGiver.Free(list); AsusGiver.Free(root); list = root = null; }
    }
}
