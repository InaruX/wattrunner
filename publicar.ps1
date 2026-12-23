# Prepara una versión para repartir: revisa, compila en una carpeta limpia y hace el ZIP. No sube nada a ningún sitio.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8      # git escribe así los nombres con tilde
$root = $PSScriptRoot; $version = [IO.File]::ReadAllText("$root\VERSION").Trim()
if (-not (Select-String -Path "$root\CAMBIOS.md" -Pattern "^## $([regex]::Escape($version))\s*$" -Quiet)) { throw "Falta el apartado «## $version» en CAMBIOS.md." }
$sin = @(git -C $root status --porcelain); if ($LASTEXITCODE -ne 0) { throw 'No encuentro el historial de git.' }
if ($sin.Count) { throw "Hay cambios sin guardar en el historial:`n$($sin -join "`n")" }
if ((git -C $root tag --points-at HEAD) -notcontains "v$version") { throw "Esto no está marcado como v$version. Hazlo con: git tag v$version" }

# El correo y la hora de quien guarda también se ven en el historial
$who = @(git -C $root log --all --format='%ae%n%ce' | Sort-Object -Unique | Where-Object { $_ -notmatch '@(example\.invalid|users\.noreply\.github\.com|anthropic\.com)$' })
if ($who.Count) { throw "El historial lleva un correo de verdad: $($who -join ', ')" }

# Direcciones de casa, el usuario de este PC y archivos con claves. privado.txt (no se guarda en el historial) añade palabras tuyas, una por línea
$words = @('192\.168\.\d', '\b10\.\d+\.\d+\.\d+', '\b172\.(1[6-9]|2\d|3[01])\.\d+\.\d', [regex]::Escape($env:USERNAME), [regex]::Escape($env:COMPUTERNAME), 'eyJ[A-Za-z0-9_-]{20,}', '\b([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b', '[\w.+-]+@(gmail|hotmail|outlook|yahoo|icloud|live|proton)\w*\.\w+', '[A-Z]:\\Users\\\w', '(?<![\w.-])(?!(servidor|server)\.(local|lan)\b)[a-z0-9][\w-]*(\.[\w-]+)*\.(local|lan)\b')      # servidor.local es el ejemplo de los textos
if (Test-Path "$root\privado.txt") { $words += Get-Content "$root\privado.txt" -Encoding UTF8 | Where-Object { $_.Trim() } | ForEach-Object { [regex]::Escape($_.Trim()) } }
$files = git -C $root ls-files | ForEach-Object { Join-Path $root $_ }
$ban = '\.(dat|log|reg)$|(^|[\\/])(clave\.(js|txt)|config\.json|speedtest\.exe|datos\.txt)$'
$bad = @($files | Where-Object { $_ -match $ban })
$bad += @($files | Where-Object { $_ -notmatch '\.(dll|ico|jpg|png)$' } | ForEach-Object { Select-String -Path $_ -Pattern $words -Encoding UTF8 } | ForEach-Object { "$($_.Path):$($_.LineNumber)" })
# Una foto puede llevar dentro el lugar, la fecha y el aparato
$bad += @($files | Where-Object { $_ -match '\.(jpe?g|png|webp|tiff?|heic)$' } | Where-Object { [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($_)) -cmatch 'Exif\x00\x00|eXIf|EXIF' } | ForEach-Object { "$_ (lleva metadatos EXIF)" })
if ($bad.Count) { throw "Hay datos personales o archivos que no se pueden repartir:`n$($bad -join "`n")" }

# Lo borrado sigue en el historial, y el historial también se publica
$old = @(git -C $root -c core.quotepath=off log --all -m --full-history -p --no-color --no-ext-diff --format='commit %h%n%an%n%cn%n%B' -- . ':!*.dll' ':!*.exe'); $at = ''; $kept = @{}; $all = [regex]::new($words -join '|', 'IgnoreCase')
foreach ($l in $old) { if ($l -match '^commit ([0-9a-f]{7,})$') { $at = $matches[1] } elseif ($all.IsMatch($l)) { $kept[$at] = 1 + $kept[$at] } }
# También los nombres de todo lo que ha habido, aunque ya esté borrado
$gone = @(git -C $root -c core.quotepath=off log --all -m --full-history --no-renames --name-only --format= | Where-Object { $_ } | Sort-Object -Unique | Where-Object { $_ -match $ban -or $all.IsMatch($_) })
if ($gone.Count) { throw "En el historial hay archivos que no se pueden repartir, aunque ahora estén borrados. Publica desde una copia con historial nuevo:`n$($gone -join "`n")" }
if ($kept.Count) { throw "El historial guarda datos personales de versiones anteriores. Publica desde una copia con historial nuevo. Están en: $(($kept.Keys | Sort-Object) -join ', ')" }

$name = "Wattrunner-$version"; $out = "$root\publicado"; $dir = "$out\$name"
if (Test-Path "$out\$name.zip") { throw "Ya existe $name.zip. Una versión repartida no se cambia: sube el número." }
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
& "$root\compilar.ps1" -Destino $dir
if (Test-Path "$dir\speedtest.exe") { Remove-Item "$dir\speedtest.exe" }      # su licencia no deja repartirlo
# El programa ya compilado también se mira por dentro
$raw = [IO.File]::ReadAllBytes("$dir\Wattrunner.exe"); $seen = [Text.Encoding]::Unicode.GetString($raw) + [Text.Encoding]::Unicode.GetString($raw, 1, $raw.Length - 1) + [Text.Encoding]::UTF8.GetString($raw)
foreach ($w in $words) { if ($seen -match $w) { throw "El programa compilado lleva dentro algo que no se puede repartir: $w" } }
Copy-Item "$root\docs" $dir -Recurse
Copy-Item "$root\README.md", "$root\README.es.md", "$root\MANUAL.md", "$root\CAMBIOS.md", "$root\CREDITOS.md", "$root\LICENSE" $dir
# No lleva nada de otros: si aparece una biblioteca, no se publica
$extra = @(Get-ChildItem $dir -Recurse -Include *.dll, *.exe | Where-Object { $_.Name -ne 'Wattrunner.exe' }); if ($extra.Count) { throw "Hay programas de otros en la carpeta: $($extra.Name -join ', ')" }
Compress-Archive -Path $dir -DestinationPath "$out\$name.zip"
$hash = (Get-FileHash "$out\$name.zip" -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText("$out\$name.zip.sha256", "$hash  $name.zip`n")
Write-Host "Listo: $out\$name.zip"

