using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Wattrunner
{
    /// <summary>Peticiones a los aparatos de casa y claves cifradas con la cuenta de Windows.</summary>
    internal static class Remote
    {
        public static string LoadSecret(string file)
        {
            string path = Path.Combine(Config.DataDir, file);
            try { return File.Exists(path) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser)) : null; }
            catch (Exception ex) { Log.Write("No se pudo leer " + file, ex); return null; }
        }

        /// <summary>Devuelve el texto del error, o null si se ha guardado.</summary>
        public static string SaveSecret(string file, ref string t)
        {
            t = (t ?? "").Trim();
            if (t.Length == 0 || t.Length > 1000 || t.Any(ch => ch <= ' ' || ch > '~')) return L.T("La clave no es válida.");
            try
            {
                Directory.CreateDirectory(Config.DataDir);
                File.WriteAllBytes(Path.Combine(Config.DataDir, file), ProtectedData.Protect(Encoding.UTF8.GetBytes(t), null, DataProtectionScope.CurrentUser));
                return null;
            }
            catch (Exception ex) { Log.Write("No se pudo guardar " + file, ex); return L.T("No se ha podido guardar la clave."); }
        }

        public static byte[] Fetch(string url, string method, string body, string token, int timeout = 10000)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Method = method; r.Timeout = timeout; r.ReadWriteTimeout = timeout; r.Proxy = null;
            r.AllowAutoRedirect = false;            // la clave no viaja a otra dirección
            r.ServicePoint.ConnectionLimit = 8;
            if (token != null) r.Headers[HttpRequestHeader.Authorization] = token.StartsWith("Basic ", StringComparison.Ordinal) || token.StartsWith("MediaBrowser ", StringComparison.Ordinal) ? token : "Bearer " + token;
            if (body != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(body);
                r.ContentType = "application/json"; r.ContentLength = b.Length;
                using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (var a = (HttpWebResponse)r.GetResponse())
            using (var s = a.GetResponseStream())
            using (var m = new MemoryStream())
            {
                if (a.StatusCode != HttpStatusCode.OK && a.StatusCode != HttpStatusCode.Created) throw new WebException("Respuesta " + (int)a.StatusCode, null, WebExceptionStatus.ProtocolError, a);
                var buf = new byte[65536]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); if (m.Length > 12 << 20) throw new InvalidDataException("Respuesta demasiado grande"); }
                return m.ToArray();
            }
        }
    }
}
