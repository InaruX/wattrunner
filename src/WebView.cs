using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Wattrunner
{
    internal enum WebAsk { Other = 0, Microphone = 1, Camera = 2, ClipboardRead = 6 }
    internal enum WebFail { Browser = 0, Page = 1, Other = 2 }

    /// <summary>
    /// El navegador que Windows lleva dentro (WebView2), puesto en una ventana. Aquí se habla con él directamente, sin la biblioteca de Microsoft:
    /// se busca dónde está instalado, se carga su pieza y se usan sus funciones públicas por su número de orden, que Microsoft no cambia entre versiones.
    /// Todo va por el hilo de la ventana.
    /// </summary>
    internal sealed class WebView
    {
        // Lo que se llama cuando pasa algo. Devolver true es pararlo, atenderlo o negarlo, según el caso
        public Func<string, bool, bool> Going;            // va a ir a otra dirección (si lo ha pedido la persona) → true: no va
        public Func<string, bool, bool> NewWindow;        // quiere abrir otra ventana → true: no se abre
        public Func<string, WebAsk, bool> Asking;         // pide un permiso → true: se le niega
        public Func<int, bool> Key;                       // tecla de función o atajo → true: no le llega
        public Func<bool> Download;                       // → true: no se descarga
        public Action<string, string> Message;            // de qué página viene y qué dice, en JSON
        public Action<string> Title; public Action<double> Zoomed; public Action<WebFail> Failed;

        IntPtr control, web, prefs, profile; bool muted;

        // ---------- Abrirlo ----------
        const string Runtime = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", Oldest = "104.0.1293.44"; const int Busy = unchecked((int)0x800700AA), Other = unchecked((int)0x8007139F);      // su carpeta la tiene otro, o uno que arrancó de otra manera
        static readonly Guid Unknown = new Guid("00000000-0000-0000-c000-000000000046");

        /// <summary>Dónde está instalado, o null. Primero el de todo el equipo; luego, el de este usuario.
        /// Con permisos de administrador solo vale el primero: el del usuario lo puede cambiar cualquier programa, y se colaría con esos permisos.</summary>
        internal static string Folder()
        {
            foreach (var root in Program.IsAdmin ? new[] { RegistryHive.LocalMachine } : new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser }) foreach (var bits in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                using (var b = RegistryKey.OpenBaseKey(root, bits)) using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\EdgeUpdate\ClientState\" + Runtime))
                {
                    string dir = k == null ? null : k.GetValue("EBWebView") as string; Version v;
                    if (!string.IsNullOrEmpty(dir) && Version.TryParse(Path.GetFileName(dir.TrimEnd('\\')), out v) && v >= new Version(Oldest) && File.Exists(Piece(dir))) return dir;
                }
            return null;
        }
        static string Piece(string dir) { return Path.Combine(dir, @"EBWebView\x64\EmbeddedBrowserWebView.dll"); }
        static MakeFn make;
        static MakeFn Load()
        {
            if (make != null) return make;
            string dir = Folder(); if (dir == null) throw new FileNotFoundException("Microsoft Edge WebView2 Runtime" + (Program.IsAdmin ? "\n" + L.T("Tiene que estar instalado para todo el equipo: abre su instalador como administrador.") : ""));
            IntPtr dll = LoadLibraryExW(Piece(dir), IntPtr.Zero, 0x1100), f; if (dll == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            f = GetProcAddress(dll, "CreateWebViewEnvironmentWithOptionsInternal"); if (f == IntPtr.Zero) throw new EntryPointNotFoundException("Microsoft Edge WebView2 Runtime");
            return make = (MakeFn)Marshal.GetDelegateForFunctionPointer(f, typeof(MakeFn));
        }

        /// <summary>Lo pone dentro de una ventana. data: su carpeta de datos. Si sigue cogida por otra que se acaba de cerrar, espera un poco. Con gone, lo deja.</summary>
        public static async Task<WebView> Open(IntPtr window, string data, string arguments, Func<bool> gone)
        {
            IntPtr env = await Start<IntPtr>("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d", done =>
            {
                using (var o = Options(arguments)) return Load()(true, 0, data, o.Pointer, done);
            }, Keep);
            try
            {
                for (int i = 0; ; i++)
                {
                    try
                    {
                        IntPtr c = await Start<IntPtr>("6c4819f3-c9b7-4260-8127-c9f5bde7f68c", done => Fn<PtrPtr>(env, 3)(env, window, done), Keep);
                        var v = new WebView(c); if (gone()) { v.Close(); return null; }
                        return v;
                    }
                    catch (Exception ex) when ((ex.HResult == Busy || ex.HResult == Other) && i < 12) { }
                    await Task.Delay(700); if (gone()) return null;
                }
            }
            finally { Marshal.Release(env); }
        }

        WebView(IntPtr c)
        {
            control = c; Check(Fn<OutPtr>(c, 25)(c, out web));
            On(7, "9adbe429-f36d-432b-9ddc-f8881fbd76e3", a => { if (Going != null && Going(Text(a, 3), Flag(a, 4))) Set(a, 8, 1); });
            On(44, "d4c185fe-c81c-4989-97af-2d3fa7ab5651", a => { if (NewWindow != null && NewWindow(Text(a, 3), Flag(a, 8))) Set(a, 6, 1); });
            On(23, "15e1c6a3-c72a-4df3-91d7-d097fbec6bfd", a => { if (Asking != null && Asking(Text(a, 3), (WebAsk)Get(a, 4))) Set(a, 7, 2); });
            On(25, "79e0aea4-990b-42d9-aa1d-0fcc2e5bc7f1", a => { if (Failed != null) { int k = Get(a, 3); Failed(k < 2 ? (WebFail)k : WebFail.Other); } });
            On(34, "57213f19-00e6-49fa-8e07-898ea01ecbd2", a => { if (Message != null) Message(Text(a, 3), Text(a, 4)); });
            On(46, "f5f2b923-953e-4042-9f95-f3a118e1afd4", a => { if (Title != null) Title(Text(web, 48)); });
            As(web, "20d02d59-6df2-42dc-bd06-f98a694b1302", p => Listen(p, 75, "efedc989-c396-41ca-83f7-07f845a55724", a => { if (Download != null && Download()) Set(a, 5, 1); }));
            Listen(control, 9, "b52d71d6-c4df-4543-a90c-64a3e60f38cb", a => { if (Zoomed != null) Zoomed(Zoom); });
            Listen(control, 19, "b29c7e28-fa79-41a8-8e44-65811c76dcb2", a => { if (Key != null && Key(Get(a, 4))) Set(a, 8, 1); });
            Check(Fn<OutPtr>(web, 3)(web, out prefs));
            Set(prefs, 10, 0); Set(prefs, 12, 0);      // sin la barra de abajo ni las herramientas de desarrollo
            As(prefs, "cb56846c-4168-4d53-b04f-03b6d6796ff2", p => { Set(p, 26, 0); Set(p, 28, 0); });      // no guarda contraseñas ni rellena formularios
        }
        public void Close()
        {
            if (control == IntPtr.Zero) return; IntPtr c = control; control = IntPtr.Zero;
            try { Fn<Call>(c, 24)(c); } finally { foreach (var p in new[] { profile, prefs, web, c }) if (p != IntPtr.Zero) Marshal.Release(p); profile = prefs = web = IntPtr.Zero; }
        }

        // ---------- El marco ----------
        public bool Visible { get { return Flag(control, 3); } set { Set(control, 4, value ? 1 : 0); } }
        public Rectangle Bounds { set { Check(Fn<PutRect>(control, 6)(control, new Rect { L = value.Left, T = value.Top, R = value.Right, B = value.Bottom })); } }
        public double Zoom { get { double z; Check(Fn<OutDouble>(control, 7)(control, out z)); return z; } set { Check(Fn<PutDouble>(control, 8)(control, value)); } }
        /// <summary>El color que se ve hasta que la página dibuja.</summary>
        public Color Back { set { As(control, "c979903e-d4ca-4228-92eb-47ee3fa96eab", p => Set(p, 27, value.A | value.R << 8 | value.G << 16 | value.B << 24)); } }
        public void Focus() { Set(control, 12, 0); }
        public void Moved() { Check(Fn<Call>(control, 23)(control)); }

        // ---------- La página ----------
        public void Go(string address) { Check(Fn<PutText>(web, 5)(web, address)); }
        public void Reload() { Check(Fn<Call>(web, 31)(web)); }
        public bool CanGoBack { get { return Flag(web, 38); } }
        public void GoBack() { Check(Fn<Call>(web, 40)(web)); }
        public void Post(string json) { Check(Fn<PutText>(web, 32)(web, json)); }
        public bool Menus { set { Set(prefs, 14, value ? 1 : 0); } }
        public bool Muted { get { return muted; } set { As(web, "e9632730-6e1e-43ab-b7b8-7b2c9e62e094", p => Set(p, 84, value ? 1 : 0)); muted = value; } }
        public void Dark() { As(web, "f75f09a8-667e-4983-88d6-c8773f315e84", p => { if (profile == IntPtr.Zero) Check(Fn<OutPtr>(p, 105)(p, out profile)); }); if (profile != IntPtr.Zero) Set(profile, 9, 2); }
        /// <summary>Enseña una carpeta como si fuera una web, solo a ella misma.</summary>
        public void Serve(string host, string folder) { As(web, "a0d6df20-3b92-416d-aa0c-437a9c727857", p => Check(Fn<Map>(p, 71)(p, host, folder, 0))); }
        /// <summary>Lo que se ejecuta en cada página antes que lo suyo.</summary>
        public Task OnEveryPage(string script) { return Start<string>("b99369f3-9b11-47b5-bc6f-8e7895fcea17", done => Fn<TextPtr>(web, 27)(web, script, done), Marshal.PtrToStringUni); }
        public Task<string> Run(string script) { return Start<string>("49511172-cc67-4bca-9923-137112f4c4cc", done => Fn<TextPtr>(web, 29)(web, script, done), Marshal.PtrToStringUni); }
        public async Task<byte[]> Picture()
        {
            IStream s; Check(CreateStreamOnHGlobal(IntPtr.Zero, true, out s));
            try
            {
                await Start<bool>("697e05e9-3d8f-45fa-96f4-8ffe1ededaf5", done => Fn<Shot>(web, 30)(web, 0, s, done), p => true);
                System.Runtime.InteropServices.ComTypes.STATSTG st; s.Stat(out st, 1); var b = new byte[st.cbSize]; s.Seek(0, 0, IntPtr.Zero); s.Read(b, b.Length, IntPtr.Zero); return b;
            }
            finally { Marshal.ReleaseComObject(s); }
        }

        // ---------- Avisos ----------
        void On(int slot, string id, Action<IntPtr> what) { Listen(web, slot, id, what); }
        static void Listen(IntPtr who, int slot, string id, Action<IntPtr> what)
        {
            Two f = (me, from, args) => { try { what(args); } catch (Exception ex) { Log.Write("Aviso del navegador integrado", ex); } return 0; };
            long token; using (var n = new ForBrowser(new Guid(id), f)) Check(Fn<Add>(who, slot)(who, n.Pointer, out token));
        }
        /// <summary>Pide algo que contesta más tarde.</summary>
        static Task<T> Start<T>(string id, Func<IntPtr, int> ask, Func<IntPtr, T> read)
        {
            var t = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);      // lo que siga puede cerrarlo, y no debe ser dentro de su propio aviso
            Two f = (me, code, result) =>
            {
                int hr = unchecked((int)code.ToInt64());
                try { if (hr < 0) t.TrySetException(Marshal.GetExceptionForHR(hr, new IntPtr(-1))); else t.TrySetResult(read(result)); } catch (Exception ex) { t.TrySetException(ex); }
                return 0;
            };
            using (var n = new ForBrowser(new Guid(id), f)) Check(ask(n.Pointer));
            return t.Task;
        }
        static IntPtr Keep(IntPtr p) { if (p != IntPtr.Zero) Marshal.AddRef(p); return p; }

        /// <summary>Los ajustes con los que arranca. Solo se le dicen los argumentos y la versión más antigua que vale.</summary>
        static ForBrowser Options(string arguments)
        {
            GetText args = (IntPtr me, out IntPtr s) => { s = Marshal.StringToCoTaskMemUni(arguments ?? ""); return 0; }, none = (IntPtr me, out IntPtr s) => { s = IntPtr.Zero; return 0; }, oldest = (IntPtr me, out IntPtr s) => { s = Marshal.StringToCoTaskMemUni(Oldest); return 0; };
            One put = (me, a) => 0; GetInt no = (IntPtr me, out int v) => { v = 0; return 0; };
            return new ForBrowser(new Guid("2fde08a8-1e9a-4766-8c05-95a9ceb9d1c5"), args, put, none, put, oldest, put, no, put);
        }

        /// <summary>Un objeto nuestro que el navegador puede llamar: una tabla con sus funciones, delante las tres de siempre. Vive mientras alguien lo guarde.</summary>
        sealed class ForBrowser : IDisposable
        {
            static readonly HashSet<ForBrowser> alive = new HashSet<ForBrowser>(); readonly Guid id; readonly Delegate[] all; int count = 1; IntPtr table; public IntPtr Pointer;
            public ForBrowser(Guid id, params Delegate[] own)
            {
                this.id = id; QueryFn q = Query; CountFn add = me => Add(1), drop = me => Add(-1); all = new Delegate[] { q, add, drop }.Concat(own).ToArray();
                table = Marshal.AllocHGlobal(8 * all.Length); for (int i = 0; i < all.Length; i++) Marshal.WriteIntPtr(table, 8 * i, Marshal.GetFunctionPointerForDelegate(all[i]));
                Pointer = Marshal.AllocHGlobal(8); Marshal.WriteIntPtr(Pointer, table); lock (alive) alive.Add(this);
            }
            int Query(IntPtr me, ref Guid what, out IntPtr p) { if (what == id || what == Unknown) { p = me; Add(1); return 0; } p = IntPtr.Zero; return unchecked((int)0x80004002); }
            int Add(int n) { int left = System.Threading.Interlocked.Add(ref count, n); if (left == 0) { lock (alive) alive.Remove(this); Marshal.FreeHGlobal(Pointer); Marshal.FreeHGlobal(table); } return left; }
            /// <summary>Lo suelta quien lo hizo; si el navegador se lo ha quedado, sigue vivo.</summary>
            public void Dispose() { Add(-1); }
        }

        // ---------- Llamar por número de orden ----------
        static T Fn<T>(IntPtr o, int slot) where T : class { if (o == IntPtr.Zero) throw new ObjectDisposedException("WebView"); return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), 8 * slot), typeof(T)); }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, new IntPtr(-1)); }
        static void As(IntPtr o, string id, Action<IntPtr> use) { var g = new Guid(id); IntPtr p; if (o == IntPtr.Zero) throw new ObjectDisposedException("WebView"); Check(Marshal.QueryInterface(o, ref g, out p)); try { use(p); } finally { Marshal.Release(p); } }
        static void Set(IntPtr o, int slot, int v) { Check(Fn<PutInt>(o, slot)(o, v)); }
        static int Get(IntPtr o, int slot) { int v; Check(Fn<GetInt>(o, slot)(o, out v)); return v; }
        static bool Flag(IntPtr o, int slot) { return Get(o, slot) != 0; }
        static string Text(IntPtr o, int slot) { IntPtr s; Check(Fn<GetText>(o, slot)(o, out s)); try { return Marshal.PtrToStringUni(s) ?? ""; } finally { Marshal.FreeCoTaskMem(s); } }

        [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
        delegate int MakeFn([MarshalAs(UnmanagedType.I1)] bool checkRunning, int kind, [MarshalAs(UnmanagedType.LPWStr)] string data, IntPtr options, IntPtr done);
        delegate int QueryFn(IntPtr me, ref Guid id, out IntPtr p); delegate int CountFn(IntPtr me);
        delegate int Two(IntPtr me, IntPtr a, IntPtr b); delegate int One(IntPtr me, IntPtr a);
        delegate int Call(IntPtr me); delegate int PutInt(IntPtr me, int v); delegate int GetInt(IntPtr me, out int v); delegate int GetText(IntPtr me, out IntPtr s); delegate int OutPtr(IntPtr me, out IntPtr p);
        delegate int PutText(IntPtr me, [MarshalAs(UnmanagedType.LPWStr)] string s); delegate int TextPtr(IntPtr me, [MarshalAs(UnmanagedType.LPWStr)] string s, IntPtr done); delegate int PtrPtr(IntPtr me, IntPtr a, IntPtr b);
        delegate int PutRect(IntPtr me, Rect r); delegate int PutDouble(IntPtr me, double v); delegate int OutDouble(IntPtr me, out double v); delegate int Add(IntPtr me, IntPtr handler, out long token);
        delegate int Map(IntPtr me, [MarshalAs(UnmanagedType.LPWStr)] string host, [MarshalAs(UnmanagedType.LPWStr)] string folder, int access); delegate int Shot(IntPtr me, int format, IStream s, IntPtr done);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryExW(string file, IntPtr none, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)] static extern IntPtr GetProcAddress(IntPtr dll, string name);
        [DllImport("ole32.dll")] static extern int CreateStreamOnHGlobal(IntPtr memory, bool free, out IStream s);
    }
}
