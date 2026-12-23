# Compila Wattrunner en la carpeta .\app  (necesita Visual Studio con MSBuild; no usa internet)
param([string]$Destino = (Join-Path $PSScriptRoot 'app'))
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $app = $Destino
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $vs) { throw 'No encuentro el compilador de C# (csc.exe) de Visual Studio.' }
New-Item -ItemType Directory -Force $app, "$app\ui" | Out-Null
if (-not (Test-Path "$root\src\app.ico")) { & "$root\tools\icono.ps1" -Out "$root\src\app.ico" }
# Con la app abierta el compilador renombraría el .exe en uso y dejaría roto el acceso directo
$exe = "$app\Wattrunner.exe"
if (Test-Path $exe) { try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close() } catch { throw "Wattrunner está abierto. Ciérralo desde su icono junto al reloj (o con: Wattrunner.exe --salir) y vuelve a probar." } }
# La versión sale de un solo sitio: el archivo VERSION
$version = [IO.File]::ReadAllText("$root\VERSION").Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "VERSION tiene que ser como 1.2.3, y pone: $version" }
[IO.File]::WriteAllText("$root\src\Version.g.cs", "[assembly: System.Reflection.AssemblyVersion(`"$version.0`")]`n[assembly: System.Reflection.AssemblyFileVersion(`"$version.0`")]`n[assembly: System.Reflection.AssemblyInformationalVersion(`"$version`")]`n")
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'netstandard','System.Security','System.Management','System.Web.Extensions','System.Windows.Forms','System.Drawing' | ForEach-Object { "-r:$fw\$_.dll" }
# Lo que suena lo publica Windows con su interfaz moderna, descrita en Windows.winmd
$refs += 'System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime' | ForEach-Object { "-r:$fw\$_.dll" }
$winmd = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1
if (-not $winmd) { throw 'Falta el SDK de Windows 10/11 (Windows.winmd). Se instala desde Visual Studio Installer.' }
$refs += "-r:$($winmd.FullName)"
& $vs -nologo -target:winexe -platform:x64 -optimize+ -langversion:latest -nowarn:1701,1702 `
  "-out:$app\Wattrunner.exe" "-win32manifest:$root\src\app.manifest" "-win32icon:$root\src\app.ico" `
  $refs "$root\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'La compilación ha fallado.' }
# Hasta la 0.15 llevaba bibliotecas de otros
foreach ($f in "LICENCIAS-TERCEROS.md", "BlackSharp.Core.dll", "BlackSharp.Core.1.0.dll", "BlackSharp.Core.1.2.dll", "RAMSPDToolkit-NDD.dll", "DiskInfoToolkit.dll", "HidSharp.dll", "LibreHardwareMonitorLib.dll", "Microsoft.Bcl.HashCode.dll", "Microsoft.Web.WebView2.Core.dll", "WebView2Loader.dll", "System.Buffers.dll", "System.CodeDom.dll", "System.Memory.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll", "System.Security.AccessControl.dll", "System.Security.Principal.Windows.dll", "System.Threading.AccessControl.dll", "sensores") { if (Test-Path "$app\$f") { Remove-Item "$app\$f" -Recurse -Force } }
if (Test-Path "$root\lib\speedtest.exe") { Copy-Item "$root\lib\speedtest.exe" $app -Force }      # solo en tu copia: su licencia no deja repartirlo
Copy-Item "$root\src\app.config" "$app\Wattrunner.exe.config" -Force
# Limpias: así no quedan archivos de una versión anterior
foreach ($d in "ui", "fondo") { if (Test-Path "$app\$d") { Remove-Item "$app\$d" -Recurse -Force }; New-Item -ItemType Directory -Force "$app\$d" | Out-Null }
Copy-Item "$root\ui\*" "$app\ui" -Recurse -Force
Copy-Item "$root\fondo\*" "$app\fondo" -Recurse -Force
Copy-Item "$root\CREDITOS.md", "$root\LICENSE" $app -Force
Write-Host "Listo: $app\Wattrunner.exe, version $version"
