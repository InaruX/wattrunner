using System.Reflection;
using System.Runtime.InteropServices;
[assembly: AssemblyTitle("Wattrunner")]
[assembly: AssemblyProduct("Wattrunner")]
[assembly: AssemblyCopyright("Copyright © 2026 Wattrunner. GPL-3.0")]
// Las DLL, solo de la carpeta de Windows: así no se carga una que alguien deje junto al programa
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
// La versión la añade compilar.ps1 en Version.g.cs, a partir del archivo VERSION
