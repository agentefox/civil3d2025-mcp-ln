# Escribe la version del DLL compilado en el paquete para compartir (manifiesto, INSTALAR y LEEME).
param([string]$Dll, [string]$Paquete)
$v = [Reflection.AssemblyName]::GetAssemblyName($Dll).Version.ToString(3)
foreach ($n in 'GrillaSinco.bundle\PackageContents.xml', 'INSTALAR.bat', 'LEEME - Instalacion.txt') {
  $f = Join-Path $Paquete $n
  if (-not (Test-Path -LiteralPath $f)) { continue }
  $t = [IO.File]::ReadAllText($f)
  $t = $t -replace '(AppVersion|Version)="\d+\.\d+\.\d+"', ('$1="' + $v + '"')
  $t = $t -replace 'GRILLA SINCO v\d+\.\d+\.\d+', ('GRILLA SINCO v' + $v)
  [IO.File]::WriteAllText($f, $t, (New-Object Text.UTF8Encoding($n -like '*.txt')))
}
Write-Output $v
