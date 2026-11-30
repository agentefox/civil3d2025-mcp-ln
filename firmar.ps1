# ======================================================================
#  Firma digital (Authenticode) del plugin Civil3D MCP
#  Autor: Ing. Leonard Natividad
#
#  La primera vez crea un certificado de firma de codigo autofirmado a nombre
#  del autor en el almacen del usuario y lo agrega a "Entidades de certificacion
#  raiz de confianza" y "Editores de confianza" (Windows pide confirmar).
#  Despues firma el DLL indicado. Civil 3D mostrara al autor como editor.
# ======================================================================
param([Parameter(Mandatory = $true)][string]$Dll)

$subject = "CN=Ing. Leonard Natividad"

$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
  Where-Object { $_.Subject -eq $subject -and $_.NotAfter -gt (Get-Date) } |
  Sort-Object NotAfter -Descending | Select-Object -First 1

if (-not $cert) {
  Write-Host "Creando certificado de firma de codigo: $subject"
  $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject `
    -CertStoreLocation Cert:\CurrentUser\My -KeyUsage DigitalSignature `
    -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(5)

  $cer = Join-Path $env:TEMP "Leonard_Natividad_firma_codigo.cer"
  Export-Certificate -Cert $cert -FilePath $cer | Out-Null
  Import-Certificate -FilePath $cer -CertStoreLocation Cert:\CurrentUser\Root | Out-Null
  Import-Certificate -FilePath $cer -CertStoreLocation Cert:\CurrentUser\TrustedPublisher | Out-Null
  Write-Host "Certificado instalado como confiable para el usuario actual."
}

if (-not (Test-Path $Dll)) {
  Write-Host "No se encontro el archivo a firmar: $Dll"
  exit 1
}

$r = Set-AuthenticodeSignature -FilePath $Dll -Certificate $cert -HashAlgorithm SHA256
Write-Host ("Firma de {0}: {1}" -f (Split-Path $Dll -Leaf), $r.Status)
