<#
  Regression tests for tools\release-signing.ps1 (R-06, GW-04). A blocking step of both GitHub workflows, and run by
  hand with:
      powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File tests\signing-script-tests.ps1

  Everything happens in a new temporary folder with a THROWAWAY key: each run of the script gets its own APPDATA
  there, and the "app" is a fake src\Updater.cs that trusts only that key. The test copies of the script are unchanged
  except that the passphrase prompt (Read-Host) answers with a test passphrase. While the tests run, this process's
  APPDATA points to a sentinel folder too, so nothing here can reach the real one by mistake.
  The real release key is never read: only whether it exists, its size and its time are compared before and after.
  The previous script (v2.9.0) is a pinned copy in tests\fixtures, checked by its hash: no git history is needed.
  GLUCOWIN_TEST_FORCE_FAIL=1 adds a deliberate failure, to check that a failure really stops a workflow.
#>
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot -Parent
$script:realAppData = $env:APPDATA
$real = Join-Path $env:APPDATA "GlucoWin-release-signing\release-key.dpapi"
# metadata only: the key's contents are never opened
function KeyState { if (Test-Path -LiteralPath $real) { $i = Get-Item -LiteralPath $real; "$($i.Length)|$($i.LastWriteTimeUtc.Ticks)" } else { "none" } }
$realBefore = KeyState
$root = Join-Path ([IO.Path]::GetTempPath()) ("GlucoWin-signing-test-" + [guid]::NewGuid().ToString("N"))
$script:pass = 0; $script:fail = 0
function Check([bool]$ok, [string]$what) { if ($ok) { $script:pass++; "  ok    $what" } else { $script:fail++; "  FAIL  $what" } }

$fixture = Join-Path $PSScriptRoot "fixtures\release-signing-1c80114.ps1"
$fixtureSha256 = "a228e3c5ba0370e81d0d6fe6a33b1b9387d47ed790688f9586f5543491697c99"

# a test copy of a version of the script, in its own tools folder next to a fake src\Updater.cs
$mock = @'
function Read-Host { param([switch]$AsSecureString, [Parameter(Position = 0)]$Prompt)
    $v = if ("$Prompt" -like "Type it again*") { $env:T_PASS2 } else { $env:T_PASS }
    ConvertTo-SecureString $v -AsPlainText -Force }
'@
function New-Copy([string]$name, [string]$text) {
    $dir = Join-Path $root "$name\tools"; New-Item -ItemType Directory -Force $dir | Out-Null
    New-Item -ItemType Directory -Force (Join-Path $root "$name\src") | Out-Null
    $i = $text.IndexOf('$ErrorActionPreference = "Stop"'); if ($i -lt 0) { throw "unexpected script layout" }
    $i = $text.IndexOf("`n", $i) + 1
    [IO.File]::WriteAllText((Join-Path $dir "release-signing.ps1"), $text.Substring(0, $i) + $mock + $text.Substring($i))
    return Join-Path $dir "release-signing.ps1"
}
function Set-Trusted([string]$name, [string]$modulus) {
    [IO.File]::WriteAllText((Join-Path $root "$name\src\Updater.cs"), "static readonly string[] TrustedKeys = { `"$modulus`" };")
}
# runs a copy in a separate PowerShell with its own APPDATA and passphrases; returns its output (errors included)
# and keeps its exit code in $script:exit
function Run([string]$copy, [string]$appdata, [string]$p1, [string]$p2, [string[]]$a) {
    $saved = $env:APPDATA
    $env:APPDATA = $appdata; $env:T_PASS = $p1; $env:T_PASS2 = $p2
    $ErrorActionPreference = "Continue" # the copy's refusals arrive as error text to check, not as our own failure
    try { $o = (& powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $copy @a 2>&1 | Out-String); $script:exit = $LASTEXITCODE; return $o }
    finally { $env:APPDATA = $saved; $env:T_PASS = $null; $env:T_PASS2 = $null }
}

try {
    New-Item -ItemType Directory -Force $root | Out-Null
    # sentinel: from here on, this process's APPDATA is a throwaway folder with a decoy key file
    $sentinel = Join-Path $root "sentinel-appdata"
    New-Item -ItemType Directory -Force (Join-Path $sentinel "GlucoWin-release-signing") | Out-Null
    $decoy = Join-Path $sentinel "GlucoWin-release-signing\release-key.dpapi"
    [IO.File]::WriteAllBytes($decoy, [byte[]](1..64))
    $env:APPDATA = $sentinel

    $new = New-Copy "new" (Get-Content -Raw (Join-Path $repo "tools\release-signing.ps1"))
    $A = Join-Path $root "appdataA"; $B = Join-Path $root "appdataB"; $C = Join-Path $root "appdataC"
    $P = "correct horse battery staple"

    "Throwaway key and backup with the current script:"
    $o = Run $new $A $P $P @("-Init"); Check (($o -match "Release key created") -and $script:exit -eq 0) "creates a throwaway key"
    $mod = (Get-Content -Raw (Join-Path $root "new\tools\release-public-key.txt")).Trim()
    Set-Trusted "new" $mod
    $bk = Join-Path $root "new.backup"
    $o = Run $new $A $P $P @("-Backup", $bk); Check (($o -match "Backup written") -and $script:exit -eq 0) "writes a backup"
    $o = Run $new $A $P $P @("-CheckBackup", $bk)
    Check (($o -match "backup opens: yes") -and ($o -match "built-in public key accepts it") -and ($o -match "on this PC: yes") -and $script:exit -eq 0) "check: opens, accepted, same key"

    "Wrong input is refused, with a failing exit code:"
    $o = Run $new $A "wrong passphrase 123" "" @("-CheckBackup", $bk); Check (($o -match "Wrong passphrase") -and $script:exit -ne 0) "wrong passphrase"
    $o = Run $new $A "short" "short" @("-Backup", (Join-Path $root "x.backup")); Check (($o -match "too short") -and $script:exit -ne 0) "passphrase under 12 characters"
    $o = Run $new $A $P "something else entirely" @("-Backup", (Join-Path $root "y.backup")); Check (($o -match "passphrases differ") -and $script:exit -ne 0) "two different passphrases"
    Check (-not (Test-Path (Join-Path $root "x.backup")) -and -not (Test-Path (Join-Path $root "y.backup"))) "no backup file written when refused"
    $o = Run $new $A $P $P @("-Init"); Check ($script:exit -ne 0) "a second -Init never replaces the key"

    "Restore:"
    $o = Run $new $B $P "" @("-Restore", $bk); Check (($o -match "Release key restored") -and $script:exit -eq 0) "restores into an empty account"
    $o = Run $new $B $P "" @("-CheckBackup", $bk); Check ($o -match "on this PC: yes") "restored key is the same key"
    $o = Run $new $B $P "" @("-Restore", $bk); Check (($o -match "already exists") -and $script:exit -ne 0) "never replaces an existing key"
    Set-Trusted "new" ("A" * 512)
    $o = Run $new $C $P "" @("-Restore", $bk); Check (($o -match "not the key built into GlucoWin") -and $script:exit -ne 0) "refuses a key the app does not trust"
    Check (-not (Test-Path (Join-Path $C "GlucoWin-release-signing\release-key.dpapi"))) "nothing written when refused"
    Set-Trusted "new" $mod

    "Backups stay compatible with the previous script (v2.9.0, pinned copy):"
    if (-not (Test-Path -LiteralPath $fixture)) { Check $false "the pinned copy tests\fixtures\release-signing-1c80114.ps1 exists" }
    else {
        $fh = (Get-FileHash -LiteralPath $fixture -Algorithm SHA256).Hash.ToLower()
        Check ($fh -eq $fixtureSha256) "the pinned copy is byte for byte the v2.9.0 script ($fh)"
        if ($fh -eq $fixtureSha256) {
            $oldCopy = New-Copy "old" ([IO.File]::ReadAllText($fixture)); Set-Trusted "old" $mod
            $obk = Join-Path $root "old.backup"
            $o = Run $oldCopy $A $P $P @("-Backup", $obk); Check (($o -match "Backup written") -and $script:exit -eq 0) "previous script writes a backup of the same key"
            $o = Run $new $A $P "" @("-CheckBackup", $obk); Check (($o -match "backup opens: yes") -and ($o -match "on this PC: yes")) "current script opens a previous backup"
            $o = Run $oldCopy $A $P "" @("-CheckBackup", $bk); Check (($o -match "backup opens: yes") -and ($o -match "on this PC: yes")) "previous script opens a current backup"
        }
    }

    "Secrets are wiped (functions loaded on their own, Read-Host mocked):"
    $ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $repo "tools\release-signing.ps1"), [ref]$null, [ref]$null)
    foreach ($f in $ast.FindAll({ $args[0] -is [Management.Automation.Language.FunctionDefinitionAst] }, $false)) { . ([scriptblock]::Create($f.Extent.Text)) }
    function Read-Host { param([switch]$AsSecureString, [Parameter(Position = 0)]$Prompt) ConvertTo-SecureString $P -AsPlainText -Force }
    $b = Read-Secret "x"
    Check (($b -is [byte[]]) -and ([Text.Encoding]::UTF8.GetString($b) -eq $P)) "passphrase comes back as UTF-8 bytes, not a string"
    $salt = [byte[]](1..16)
    $k = Get-BackupKeys $b $salt
    $kdf = New-Object Security.Cryptography.Rfc2898DeriveBytes($P, $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256)
    Check ([Convert]::ToBase64String($k) -eq [Convert]::ToBase64String($kdf.GetBytes(64))) "same backup keys as from the passphrase string before"
    $kdf.Dispose()
    Clear-Bytes $b $k
    Check ((@($b | Where-Object { $_ -ne 0 }).Count -eq 0) -and (@($k | Where-Object { $_ -ne 0 }).Count -eq 0)) "Clear-Bytes wipes the arrays"
    $src = Get-Content -Raw (Join-Path $repo "tools\release-signing.ps1")
    Check (($src -match "ZeroFreeBSTR") -and ($src -notmatch "PtrToStringBSTR")) "the unmanaged copy is wiped, and the passphrase never becomes a string"

    "Signed manifests are read exactly as the app reads them (G06):"
    $Header = "GlucoWin-update-manifest-v1"
    Check ($src -match [regex]::Escape('$Header = "' + $Header + '"')) "the script uses the same header as the app"
    $good = "$Header`nrepo: marhgilbm/GlucoWin`ntag: v9.9.9`nversion: 9.9.9`nfile: GlucoWin.exe`nsize: 1234`nsha256: $('a' * 64)`n"
    $m = Read-Manifest ([Text.Encoding]::UTF8.GetBytes($good))
    Check (($m.tag -eq "v9.9.9") -and ($m.size -eq "1234") -and ($m.Count -eq 6)) "a well-formed manifest is read"
    $bad = [ordered]@{
        "repeated key"       = $good + "tag: v1.0.0`n"
        "extra key"          = $good + "note: x`n"
        "missing key"        = $good.Replace("size: 1234`n", "")
        "upper-case hash"    = $good.Replace(('a' * 64), ('A' * 64))
        "short hash"         = $good.Replace(('a' * 64), ('a' * 63))
        "size not a number"  = $good.Replace("size: 1234", "size: 12x")
        "other header"       = $good.Replace($Header, "GlucoWin-update-manifest-v2")
        "line without a key" = $good + "garbage`n"
    }
    foreach ($k in $bad.Keys) {
        $threw = $false
        try { Read-Manifest ([Text.Encoding]::UTF8.GetBytes($bad[$k])) | Out-Null } catch { $threw = $true }
        Check $threw "refused: $k"
    }
    $threw = $false
    try { Read-Manifest ([byte[]](0x47, 0xC3, 0x28, 0x0A)) | Out-Null } catch { $threw = $true }
    Check $threw "refused: bytes that are not valid UTF-8"
    Check (($src -match "merge-base --is-ancestor") -and ($src -match "GlucoPC\.exe")) "-Sign checks the commit is on main and that GlucoPC.exe is the same program"

    Check ([IO.File]::ReadAllBytes($decoy).Length -eq 64 -and (@([IO.File]::ReadAllBytes($decoy)) -join ",") -eq ((1..64) -join ",")) "the sentinel key file was not touched"
    if ($env:GLUCOWIN_TEST_FORCE_FAIL -eq "1") { Check $false "deliberate failure (GLUCOWIN_TEST_FORCE_FAIL=1)" }
}
catch { Check $false ("the tests themselves failed: " + $_.Exception.GetType().Name + ": " + $_.Exception.Message) }
finally {
    $env:APPDATA = $script:realAppData
    Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue
}
Check ($realBefore -eq (KeyState)) "the real release key file was not changed (size and time; its contents are never read)"
""
if ($script:fail) { "FAILED: $($script:pass) passed, $($script:fail) failed"; exit 1 } else { "ALL PASSED: $($script:pass) passed"; exit 0 }
