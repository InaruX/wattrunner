using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Wattrunner
{
    /// <summary>
    /// Datos en JSON que aguantan un apagón. Se escriben aparte y se cambian de golpe, dejando la versión anterior en «.copia».
    /// Si al leer uno está dañado se guarda como «.danado» y se recupera la copia.
    /// </summary>
    internal static class SafeFile
    {
        static readonly object gate = new object();
        static readonly HashSet<string> locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);      // no se pudieron leer ni apartar: no se pisan

        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; } }

        /// <summary>Lo guardado, o null si no hay nada que se pueda leer.</summary>
        public static T Read<T>(string path) where T : class
        {
            lock (gate)
            {
                string name = Path.GetFileName(path), copy = path + ".copia"; T r;
                if (!File.Exists(path) && !File.Exists(copy)) return null;
                try { if (File.Exists(path)) return Parse<T>(path); Log.Write("Falta " + name, new FileNotFoundException("Se busca la copia anterior")); }
                catch (Exception ex)
                {
                    Log.Write("No se pudo leer " + name, ex);
                    if (ex is IOException || ex is UnauthorizedAccessException) { locked.Add(path); return null; }      // está bien, pero no deja leerlo
                    if (!Program.Testing) try { File.Copy(path, path + ".danado", true); } catch (Exception x) { locked.Add(path); Log.Write("No se pudo apartar " + name, x); }
                }
                try
                {
                    if (!File.Exists(copy)) return null;
                    r = Parse<T>(copy);
                    if (!Program.Testing && !locked.Contains(path)) File.Copy(copy, path, true);      // así el próximo guardado no cambia la copia buena por la dañada
                    Log.Write("Recuperado " + name, new InvalidDataException("Se usa la copia anterior"));
                    return r;
                }
                catch (Exception ex) { Log.Write("No se pudo leer la copia de " + name, ex); return null; }
            }
        }

        static T Parse<T>(string path) where T : class
        {
            string text = Retry(() => File.ReadAllText(path));
            T r = Json.Deserialize<T>(text); if (r == null) throw new InvalidDataException("El archivo está vacío"); return r;
        }

        /// <summary>Avisa con una excepción si no se ha podido guardar.</summary>
        public static void Write(string path, object data)
        {
            byte[] raw = new UTF8Encoding(false).GetBytes(Json.Serialize(data)); string tmp = path + ".tmp";
            lock (gate)
            {
                if (locked.Contains(path)) throw new IOException(L.T("No se guarda {0} para no pisar lo que no se pudo leer. Cierra Wattrunner y vuelve a abrirlo.", Path.GetFileName(path)));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Retry(() =>
                {
                    using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(raw, 0, raw.Length); f.Flush(true); }      // hasta el disco, no solo hasta la memoria
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".copia", true); else File.Move(tmp, path);
                    return true;
                });
            }
        }

        /// <summary>Un antivirus u otra copia abierta pueden tener el archivo cogido un instante.</summary>
        static T Retry<T>(Func<T> f)
        {
            for (int i = 0; ; i++) try { return f(); } catch (Exception ex) when (i < 4 && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(80); }
        }
    }
}
