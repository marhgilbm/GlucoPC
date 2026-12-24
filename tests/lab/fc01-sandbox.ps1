# FC01 DNS-rebinding lab: run INSIDE Windows Sandbox only (it trusts a lab certificate authority and rewrites the hosts file).
# Usage, in the Sandbox: powershell -ExecutionPolicy Bypass -File fc01-sandbox.ps1 -Dir C:\GlucoWinTest\fc01
# The folder must hold Fc01Lab.exe (tests\lab\build-fc01.bat). Results: fc01-results.txt in that folder.
param([Parameter(Mandatory)][string]$Dir)
$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount') { throw "Refusing to run: this lab is only for Windows Sandbox." }

$pw = ConvertTo-SecureString 'fc01' -AsPlainText -Force
$name = 'ns.fc01.test'
# a lab certificate authority, trusted inside this Sandbox only
$ca = New-SelfSignedCertificate -Subject 'CN=FC01 Lab Authority' -CertStoreLocation Cert:\LocalMachine\My -KeyUsage CertSign, CRLSign `
    -TextExtension @('2.5.29.19={critical}{text}ca=1') -NotAfter (Get-Date).AddDays(2)
$caFile = Join-Path $Dir 'lab-ca.cer'
Export-Certificate -Cert $ca -FilePath $caFile | Out-Null
Import-Certificate -FilePath $caFile -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
# the lab name, signed by that authority (trusted) and self-signed (not trusted)
$good = New-SelfSignedCertificate -DnsName $name -Signer $ca -CertStoreLocation Cert:\LocalMachine\My -NotAfter (Get-Date).AddDays(2)
$bad = New-SelfSignedCertificate -DnsName $name -CertStoreLocation Cert:\LocalMachine\My -NotAfter (Get-Date).AddDays(2)
Export-PfxCertificate -Cert $good -FilePath (Join-Path $Dir 'trusted.pfx') -Password $pw | Out-Null
Export-PfxCertificate -Cert $bad -FilePath (Join-Path $Dir 'selfsigned.pfx') -Password $pw | Out-Null

& (Join-Path $Dir 'Fc01Lab.exe') $Dir
"exit code $LASTEXITCODE"
