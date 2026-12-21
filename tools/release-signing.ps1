<#
.SYNOPSIS
  GlucoWin release signing: the private key stays on the maintainer's PC (never on GitHub).

.DESCRIPTION
  -Init            Creates the release key (RSA 3072). The private key is saved encrypted with your Windows account
                   (DPAPI) in %APPDATA%\GlucoWin-release-signing\release-key.dpapi; the public key is written to
                   tools\release-public-key.txt and must be put in Updater.TrustedKeys (src\Updater.cs).
  -PublicKey       Writes the public key of the key on this PC to tools\release-public-key.txt again.
  -Backup <file>   Saves a copy of the private key protected by a passphrase you type (keep it offline, e.g. USB stick).
  -Restore <file>  Restores the key from such a backup on this Windows account.
  -CheckBackup <file>  Opens a backup with your passphrase and checks it matches the key on this PC and the
                   key built into the app. Changes nothing.
  -Sign <tag>      For a (draft) release: downloads GlucoWin.exe and its .sha256, checks them and the build
                   attestation (built by the release workflow from the commit this PC has for the tag), writes
                   GlucoWin.exe.manifest (repo, tag, version, file, size, SHA-256), signs it (RSA-PSS, SHA-256),
                   verifies the signature and uploads GlucoWin.exe.manifest and GlucoWin.exe.manifest.sig to the release.
  -Verify <tag>    Downloads a release's files and checks the signature and the file, as the app does.

  Needs the GitHub CLI (gh) signed in to an account that can edit the releases.
#>
param(
    [switch]$Init,
    [switch]$PublicKey,
    [string]$Backup,
    [string]$Restore,
    [string]$CheckBackup,
    [string]$Sign,
    [string]$Verify,
    [string]$Repo = "marhgilbm/GlucoWin"
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Security
Add-Type -AssemblyName System.Core

$KeyDir = Join-Path $env:APPDATA "GlucoWin-release-signing"
$KeyFile = Join-Path $KeyDir "release-key.dpapi"
$PubFile = Join-Path $PSScriptRoot "release-public-key.txt"
$Entropy = [Text.Encoding]::UTF8.GetBytes("GlucoWin-release-signing-v1")
$Header = "GlucoWin-update-manifest-v1"

# Secrets are kept in byte arrays that are wiped after use, crypto objects are disposed, and the passphrase never
# becomes a .NET string (R-06). The key's XML text is the one copy that can't be wiped: .NET strings are immutable.
function Clear-Bytes { foreach ($b in $args) { if ($b -is [array] -and $b.Length) { [Array]::Clear($b, 0, $b.Length) } } }
function Close-All { foreach ($o in $args) { if ($o -is [IDisposable]) { $o.Dispose() } } }

function Get-PrivateKey {
    if (-not (Test-Path $KeyFile)) { throw "No release key on this PC ($KeyFile). Run -Init, or -Restore a backup." }
    $plain = $null
    try {
        $plain = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($KeyFile), $Entropy, 'CurrentUser')
        $rsa = New-Object Security.Cryptography.RSACng
        $rsa.FromXmlString([Text.Encoding]::UTF8.GetString($plain))
        return $rsa
    }
    finally { Clear-Bytes $plain }
}

function Save-PrivateKey([string]$xml) {
    New-Item -ItemType Directory -Force $KeyDir | Out-Null
    $plain = [Text.Encoding]::UTF8.GetBytes($xml)
    try { [IO.File]::WriteAllBytes($KeyFile, [Security.Cryptography.ProtectedData]::Protect($plain, $Entropy, 'CurrentUser')) }
    finally { Clear-Bytes $plain }
}

function Get-PublicKeys {
    # the keys the app trusts, read from src\Updater.cs
    $src = Get-Content -Raw (Join-Path $PSScriptRoot "..\src\Updater.cs")
    $block = [regex]::Match($src, 'TrustedKeys\s*=\s*\{([^}]*)\}').Groups[1].Value
    return [regex]::Matches($block, '"([A-Za-z0-9+/=]{300,})"') | ForEach-Object { $_.Groups[1].Value }
}

function Test-Signature([byte[]]$manifest, [byte[]]$sig) {
    foreach ($k in Get-PublicKeys) {
        $rsa = New-Object Security.Cryptography.RSACng
        try {
            $p = New-Object Security.Cryptography.RSAParameters
            $p.Modulus = [Convert]::FromBase64String($k); $p.Exponent = [byte[]](1, 0, 1)
            $rsa.ImportParameters($p)
            if ($rsa.VerifyData($manifest, $sig, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pss)) { return $true }
        }
        finally { $rsa.Dispose() }
    }
    return $false
}

function Read-Secret([string]$prompt) {
    # SecureString -> unmanaged BSTR -> char[] -> UTF-8 bytes; the BSTR and the char[] are wiped here, the bytes by the caller.
    $ss = Read-Host -AsSecureString $prompt
    $bstr = [IntPtr]::Zero; $chars = $null
    try {
        if ($ss.Length -lt 12) { throw "Passphrase too short." }
        $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($ss)
        $chars = New-Object char[] $ss.Length
        [Runtime.InteropServices.Marshal]::Copy($bstr, $chars, 0, $ss.Length)
        return ,([Text.Encoding]::UTF8.GetBytes($chars))
    }
    finally {
        if ($bstr -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
        if ($chars) { [Array]::Clear($chars, 0, $chars.Length) }
        $ss.Dispose()
    }
}

function Get-Passphrase([switch]$Twice) {
    # the passphrase as UTF-8 bytes (what PBKDF2 used from the string before, so old backups still open); caller wipes them
    $a = Read-Secret "Backup passphrase (at least 12 characters)"
    if ($Twice) {
        $b = $null
        try {
            $b = Read-Secret "Type it again"
            $same = $a.Length -eq $b.Length
            for ($i = 0; $same -and $i -lt $a.Length; $i++) { if ($a[$i] -ne $b[$i]) { $same = $false } }
            if (-not $same) { Clear-Bytes $a; throw "The passphrases differ." }
        }
        finally { Clear-Bytes $b }
    }
    return ,$a
}

function Get-BackupKeys([byte[]]$pass, [byte[]]$salt) {
    $kdf = [Security.Cryptography.Rfc2898DeriveBytes]::new($pass, $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256)
    try { return ,($kdf.GetBytes(64)) }  # 32 for AES-256, 32 for HMAC-SHA256
    finally { $kdf.Dispose() }
}

function Get-Mac([byte[]]$k, [byte[]]$data) {
    $macKey = [byte[]]$k[32..63]
    $h = New-Object Security.Cryptography.HMACSHA256(,$macKey)
    try { return ,($h.ComputeHash($data)) }
    finally { $h.Dispose(); Clear-Bytes $macKey }
}

function Invoke-Aes([byte[]]$k, [byte[]]$iv, [byte[]]$data, [switch]$Decrypt) {
    $encKey = [byte[]]$k[0..31]
    $aes = [Security.Cryptography.Aes]::Create(); $t = $null
    try {
        $aes.Key = $encKey; $aes.IV = $iv
        $t = if ($Decrypt) { $aes.CreateDecryptor() } else { $aes.CreateEncryptor() }
        return ,($t.TransformFinalBlock($data, 0, $data.Length))
    }
    finally { Close-All $t $aes; Clear-Bytes $encKey }
}

function Open-Backup([string]$file) {
    if (-not (Test-Path $file)) { throw "Backup file not found: $file" }
    $obj = Get-Content -Raw $file | ConvertFrom-Json
    if ($obj.format -ne "GlucoWin-release-key-backup-v1") { throw "Not a GlucoWin release key backup." }
    $salt = [Convert]::FromBase64String($obj.salt); $iv = [Convert]::FromBase64String($obj.iv); $ct = [Convert]::FromBase64String($obj.data)
    $pass = $null; $k = $null; $plain = $null
    try {
        $pass = Get-Passphrase
        $k = Get-BackupKeys $pass $salt
        $mac = Get-Mac $k ([byte[]]($salt + $iv + $ct))
        if ([Convert]::ToBase64String($mac) -ne $obj.mac) { throw "Wrong passphrase, or the backup is damaged." }
        $plain = Invoke-Aes $k $iv $ct -Decrypt
        return [Text.Encoding]::UTF8.GetString($plain)
    }
    finally { Clear-Bytes $pass $k $plain }
}

function Get-Modulus([string]$xml) {
    $rsa = New-Object Security.Cryptography.RSACng
    try { $rsa.FromXmlString($xml); return [Convert]::ToBase64String($rsa.ExportParameters($false).Modulus) }
    finally { $rsa.Dispose() }
}
# Reads a signed manifest exactly as the app does (Updater.VerifyManifest): strict UTF-8, the header line first, then
# "key: value" lines, each of the six keys exactly once and nothing else (G06). Throws on anything else.
function Read-Manifest([byte[]]$bytes) {
    $text = (New-Object Text.UTF8Encoding($false, $true)).GetString($bytes)
    $lines = $text -split "`n"
    if ($lines[0] -cne $Header) { throw "Manifest is not valid (header)." }
    $m = @{}
    foreach ($l in ($lines | Select-Object -Skip 1)) {
        if ($l -eq "") { continue }
        $i = $l.IndexOf(": ", [StringComparison]::Ordinal)
        if ($i -le 0) { throw "Manifest is not valid (line)." }
        $k = $l.Substring(0, $i)
        if ($m.ContainsKey($k)) { throw "Manifest is not valid (repeated $k)." }
        $m[$k] = $l.Substring($i + 2)
    }
    $need = "repo", "tag", "version", "file", "size", "sha256"
    if ($m.Count -ne $need.Count -or ($need | Where-Object { -not $m.ContainsKey($_) })) { throw "Manifest is not valid (keys)." }
    if ($m.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $m.size -notmatch '^\d{1,12}$') { throw "Manifest is not valid (values)." }
    return $m
}

function Get-ReleaseFiles([string]$tag, [string]$dir, [string[]]$patterns) {
    New-Item -ItemType Directory -Force $dir | Out-Null
    foreach ($p in $patterns) { gh release download $tag --repo $Repo --pattern $p --dir $dir --clobber | Out-Null; if ($LASTEXITCODE) { throw "Could not download $p from $tag." } }
}

if ($Init) {
    if (Test-Path $KeyFile) { throw "A release key already exists ($KeyFile). Not replacing it." }
    $rsa = New-Object Security.Cryptography.RSACng(3072)
    try {
        Save-PrivateKey $rsa.ToXmlString($true)
        $pub = [Convert]::ToBase64String($rsa.ExportParameters($false).Modulus)
    }
    finally { $rsa.Dispose() }
    [IO.File]::WriteAllText($PubFile, $pub, [Text.Encoding]::ASCII)
    "Release key created and saved (encrypted with this Windows account): $KeyFile"
    "Public key written to $PubFile. Put it in Updater.TrustedKeys (src\Updater.cs)."
    "Now make an offline backup: .\tools\release-signing.ps1 -Backup E:\glucowin-release-key.backup"
    return
}

if ($PublicKey) {
    $rsa = Get-PrivateKey
    try { $pub = [Convert]::ToBase64String($rsa.ExportParameters($false).Modulus) }
    finally { $rsa.Dispose() }
    [IO.File]::WriteAllText($PubFile, $pub, [Text.Encoding]::ASCII)
    "Public key written to $PubFile."
    return
}

if ($Backup) {
    $rsa = Get-PrivateKey
    $pass = $null; $k = $null; $plain = $null; $rng = $null
    try {
        $pass = Get-Passphrase -Twice
        $salt = New-Object byte[] 16; $iv = New-Object byte[] 16
        $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($salt); $rng.GetBytes($iv)
        $k = Get-BackupKeys $pass $salt
        $plain = [Text.Encoding]::UTF8.GetBytes($rsa.ToXmlString($true))
        $ct = Invoke-Aes $k $iv $plain
        $mac = Get-Mac $k ([byte[]]($salt + $iv + $ct))
    }
    finally { Close-All $rng $rsa; Clear-Bytes $pass $k $plain }
    $obj = [ordered]@{ format = "GlucoWin-release-key-backup-v1"; kdf = "PBKDF2-SHA256-600000"; salt = [Convert]::ToBase64String($salt); iv = [Convert]::ToBase64String($iv); data = [Convert]::ToBase64String($ct); mac = [Convert]::ToBase64String($mac) }
    $obj | ConvertTo-Json | Set-Content -Encoding ascii $Backup
    "Backup written to $Backup. Keep it and the passphrase safe and separate; anyone with both can sign GlucoWin updates."
    return
}

if ($CheckBackup) {
    # Opens the backup with the passphrase and compares it with the key on this PC and the key built into the app.
    # Changes nothing.
    $xml = Open-Backup $CheckBackup
    $pub = Get-Modulus $xml
    $rsa = New-Object Security.Cryptography.RSACng
    try {
        $rsa.FromXmlString($xml)
        $test = [Text.Encoding]::UTF8.GetBytes("GlucoWin backup check")
        $sig = $rsa.SignData($test, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pss)
    }
    finally { $rsa.Dispose(); $xml = $null }
    "Passphrase correct, backup opens: yes"
    "Key in the backup can sign: " + $(if (Test-Signature $test $sig) { "yes, and the app's built-in public key accepts it" } else { "it signs, but the app's built-in public key does NOT accept it" })
    if (Test-Path $KeyFile) {
        $here = Get-PrivateKey
        try { $herePub = [Convert]::ToBase64String($here.ExportParameters($false).Modulus) } finally { $here.Dispose() }
        "Same key as the one on this PC: " + $(if ($herePub -eq $pub) { "yes" } else { "NO" })
    } else { "No release key on this PC to compare with." }
    return
}
if ($Restore) {
    if (Test-Path $KeyFile) { throw "A release key already exists on this PC ($KeyFile). Remove it first if you really want to replace it." }
    $xml = Open-Backup $Restore
    try {
        if (-not ((Get-PublicKeys) -contains (Get-Modulus $xml))) { throw "This backup is not the key built into GlucoWin (src\Updater.cs). Not restoring." }
        Save-PrivateKey $xml
    }
    finally { $xml = $null }
    "Release key restored to $KeyFile."
    return
}

if ($Sign) {
    if ($Sign -notmatch '^v(\d{1,4})\.(\d{1,4})\.(\d{1,4})$') { throw "Tag must look like v2.9.0." }
    $version = $Sign.Substring(1)
    $rsa = Get-PrivateKey
    $work = Join-Path ([IO.Path]::GetTempPath()) ("GlucoWin-sign-" + [guid]::NewGuid().ToString("N"))
    try {
        Get-ReleaseFiles $Sign $work @("GlucoWin.exe", "GlucoWin.exe.sha256", "GlucoPC.exe", "GlucoPC.exe.sha256")
        $exe = Join-Path $work "GlucoWin.exe"
        $hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
        $published = ((Get-Content -Raw (Join-Path $work "GlucoWin.exe.sha256")).Trim() -split '\s+')[0].ToLower()
        if ($hash -ne $published) { throw "GlucoWin.exe does not match its published .sha256 ($hash vs $published). Not signing." }
        # GlucoPC.exe (for GlucoPC 2.7.0 and older, which only check a checksum) must be exactly the same program (G06)
        $old = Join-Path $work "GlucoPC.exe"
        $oldHash = (Get-FileHash $old -Algorithm SHA256).Hash.ToLower()
        $oldPublished = ((Get-Content -Raw (Join-Path $work "GlucoPC.exe.sha256")).Trim() -split '\s+')[0].ToLower()
        if ($oldHash -ne $hash -or $oldPublished -ne $hash) { throw "GlucoPC.exe or its .sha256 is not the same program as GlucoWin.exe. Not signing." }
        # Built by this repository's release workflow, on GitHub's own machines, from the commit THIS PC has for the tag:
        # a file uploaded by someone else, or built from a commit pushed by someone else, is not signed.
        $root = Split-Path $PSScriptRoot -Parent
        $commit = (git -C $root rev-parse --verify --quiet "$Sign^{commit}")
        if ($LASTEXITCODE -or -not $commit) { throw "Tag $Sign is not in this PC's copy of the repository. Create or fetch it here first and check it is your commit. Not signing." }
        # only a commit that is on the repository's main branch is signed (G06)
        git -C $root fetch --quiet --no-tags "https://github.com/$Repo.git" main 2>$null | Out-Null
        if ($LASTEXITCODE) { throw "Could not fetch main from $Repo to check the tagged commit. Not signing." }
        git -C $root merge-base --is-ancestor $commit FETCH_HEAD
        if ($LASTEXITCODE) { throw "The tagged commit $commit is not on main in $Repo. Not signing." }
        gh attestation verify $exe --repo $Repo --signer-workflow "$Repo/.github/workflows/release.yml" --source-digest $commit --source-ref "refs/tags/$Sign" --deny-self-hosted-runners | Out-Host
        if ($LASTEXITCODE) { throw "GlucoWin.exe has no valid build attestation from the release workflow for commit $commit. Not signing." }
        $fv = (Get-Item $exe).VersionInfo.ProductVersion
        if ($fv -ne $version) { throw "GlucoWin.exe reports version $fv, the tag says $version. Not signing." }
        $size = (Get-Item $exe).Length
        $text = "$Header`nrepo: $Repo`ntag: $Sign`nversion: $version`nfile: GlucoWin.exe`nsize: $size`nsha256: $hash`n"
        $manifest = (New-Object Text.UTF8Encoding($false)).GetBytes($text)
        $sig = $rsa.SignData($manifest, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pss)
        if (-not (Test-Signature $manifest $sig)) { throw "The signature does not verify with the public key in src\Updater.cs. Is the right key installed?" }
        [IO.File]::WriteAllBytes((Join-Path $work "GlucoWin.exe.manifest"), $manifest)
        [IO.File]::WriteAllText((Join-Path $work "GlucoWin.exe.manifest.sig"), [Convert]::ToBase64String($sig), [Text.Encoding]::ASCII)
        gh release upload $Sign (Join-Path $work "GlucoWin.exe.manifest") (Join-Path $work "GlucoWin.exe.manifest.sig") --repo $Repo --clobber | Out-Null
        if ($LASTEXITCODE) { throw "Upload to the release failed." }
        "Signed $Sign`: GlucoWin.exe $size bytes, SHA-256 $hash. Manifest and signature uploaded."
    }
    finally { $rsa.Dispose(); Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue }
    return
}

if ($Verify) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ("GlucoWin-verify-" + [guid]::NewGuid().ToString("N"))
    try {
        Get-ReleaseFiles $Verify $work @("GlucoWin.exe", "GlucoWin.exe.manifest", "GlucoWin.exe.manifest.sig")
        $manifest = [IO.File]::ReadAllBytes((Join-Path $work "GlucoWin.exe.manifest"))
        $sig = [Convert]::FromBase64String((Get-Content -Raw (Join-Path $work "GlucoWin.exe.manifest.sig")).Trim())
        if (-not (Test-Signature $manifest $sig)) { throw "Signature NOT valid." }
        $m = Read-Manifest $manifest
        $exe = Join-Path $work "GlucoWin.exe"
        $hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
        if ($m.repo -ne $Repo -or $m.tag -ne $Verify -or $m.version -ne $Verify.Substring(1) -or $m.file -ne "GlucoWin.exe" -or $m.sha256 -ne $hash -or [long]$m.size -ne (Get-Item $exe).Length) { throw "Manifest does NOT match the file or the tag." }
        "OK: $Verify is signed and GlucoWin.exe matches (SHA-256 $hash)."
    }
    finally { Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue }
    return
}

Get-Help $MyInvocation.MyCommand.Path -Detailed
