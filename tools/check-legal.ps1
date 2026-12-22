# Checks GlucoWin's legal documents before they are built into GlucoWin.exe (LEG-01).
#
#   check-legal.ps1                 production check: every current document must be approved, dated, free of
#                                   draft markers, placeholders and internal notes, and match its published page
#   check-legal.ps1 -Preview        also accepts draft documents (local test builds only; the app then shows a
#                                   PREVIEW banner). Same as setting GLUCOWIN_LEGAL_PREVIEW=1.
#   check-legal.ps1 -ListResources  prints the /resource arguments for csc (no checks)
#
# Every document is hashed byte for byte (SHA-256 of UTF-8 without BOM, LF line endings), the same way GlucoWin
# hashes the copy built into it. An approved document is never edited: a changed agreement gets a new version.
param([switch]$Preview, [switch]$ListResources)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $root "legal\manifest.json"
if (-not $Preview -and $env:GLUCOWIN_LEGAL_PREVIEW -eq "1") { $Preview = $true }

$m = Get-Content -Raw -Encoding UTF8 $manifestPath | ConvertFrom-Json
$docs = @($m.documents)

if ($ListResources) {
    $args2 = @("/resource:legal\manifest.json,GlucoPC.legal.manifest.json")
    foreach ($d in $docs) { $args2 += "/resource:" + ($d.path -replace '/', '\') + ",GlucoPC.legal." + $d.kind + "." + $d.version + "." + $d.language + ".md" }
    Write-Output ($args2 -join " ")
    exit 0
}

$errors = New-Object System.Collections.Generic.List[string]
function Fail([string]$msg) { $errors.Add($msg) }

# Every version the owner has approved, with the hash of the exact text approved (GW-05). These never change: a
# changed text is a new version, added here only after the owner approves it. Editing an approved file, or the
# manifest's hash for it, fails the check whatever the manifest says.
$approvedText = @{
    "terms 1.0 (en)"   = "789aba180854a0ab263f4fc14266b1555fdd39c3d5e1b98ff33eeb6b49347e17"
    "privacy 1.0 (en)" = "01f962d5675c3e44779f37cb26933f151525dddcc03f9f935cdecfe1c87e8c5a"
    "privacy 1.1 (en)" = "23f28b6dff07554f6f47ee8b177e1b721c4dd00eea831be66ffb41d3119a4cb5"
    "privacy 1.2 (en)" = "184019b00dde2cac09ded99897bc94b403c049ea9dc6ce75eaa318240e68fe2b"
    "privacy 1.3 (en)" = "d76767c6ee35c17a99bc8d5b89db617c92703f3202e447170f0bf943e0c6a832"
}
foreach ($k in $approvedText.Keys) {
    $e = @($docs | Where-Object { "$($_.kind) $($_.version) ($($_.language))" -eq $k })
    if ($e.Count -ne 1) { Fail "manifest: the approved document $k must stay listed" }
    elseif ($e[0].status -ne "approved") { Fail "manifest: $k was approved and must stay approved" }
    elseif ($e[0].sha256 -ne $approvedText[$k]) { Fail "manifest: the hash of the approved $k was changed" }
}

if ($m.schemaVersion -ne 1) { Fail "manifest: schemaVersion must be 1" }
foreach ($kind in "terms", "privacy") {
    $cur = @($docs | Where-Object { $_.kind -eq $kind -and $_.current })
    if ($cur.Count -ne 1) { Fail "manifest: exactly one current $kind document is needed (found $($cur.Count))" }
}
$seen = @{}
foreach ($d in $docs) {
    $id = "$($d.kind) $($d.version) ($($d.language))"
    if ($seen.ContainsKey($id)) { Fail "manifest: $id is listed twice" }; $seen[$id] = 1
    if ($d.kind -notin "terms", "privacy") { Fail "${id}: unknown kind" }
    if ($d.version -notmatch '^\d+\.\d+$') { Fail "${id}: version must look like 1.0" }
    if ($d.language -notmatch '^[a-z]{2,3}$') { Fail "${id}: language must be a code such as en" }
    if ($d.status -notin "draft", "approved") { Fail "${id}: status must be draft or approved" }
    if ($d.path -ne "legal/$($d.kind)/v$($d.version)/$($d.language).md") { Fail "${id}: path must be legal/$($d.kind)/v$($d.version)/$($d.language).md" }
    $f = Join-Path $root ($d.path -replace '/', '\')
    if (-not (Test-Path -LiteralPath $f -PathType Leaf)) { Fail "${id}: missing file $($d.path)"; continue }
    $bytes = [IO.File]::ReadAllBytes($f)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { Fail "${id}: must be UTF-8 without BOM" }
    if ([Array]::IndexOf($bytes, [byte]13) -ge 0) { Fail "${id}: must use LF line endings (see .gitattributes)" }
    $hash = -join ([Security.Cryptography.SHA256]::Create().ComputeHash($bytes) | ForEach-Object { $_.ToString("x2") })
    if ($hash -ne $d.sha256) { Fail "${id}: SHA-256 $hash does not match the manifest ($($d.sha256)). Approved text must never change; a draft's hash is updated together with its text." }
    if ($approvedText.ContainsKey($id) -and $hash -ne $approvedText[$id]) { Fail "${id}: the approved text was changed. Approved text must never change; make a new version instead." }
    if ($d.status -eq "approved" -and -not $approvedText.ContainsKey($id)) { Fail "${id}: is marked approved but is not in the list of owner-approved versions in this script" }
    $text = (New-Object Text.UTF8Encoding($false, $true)).GetString($bytes)
    if ($text -match 'Maintainer-only|implementation and legal review notes') { Fail "${id}: contains internal maintainer notes" }
    if ($d.kind -eq "terms") {
        foreach ($n in 1..18) { if ($text -notmatch "(?m)^## $n\. ") { Fail "${id}: section $n is missing" } }
    }
    $strict = $d.current -and -not $Preview
    if ($d.status -eq "approved" -or $strict) {
        if ($d.status -ne "approved") { Fail "${id}: is a draft. Production builds need owner-approved text (status approved)." }
        $dt = [DateTime]::MinValue
        if ($d.effectiveDate -notmatch '^\d{4}-\d{2}-\d{2}$' -or -not [DateTime]::TryParseExact($d.effectiveDate, "yyyy-MM-dd", [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$dt)) { Fail "${id}: effectiveDate must be a real date, YYYY-MM-DD" }
        foreach ($bad in 'DRAFT', 'NOT YET IN EFFECT', '(draft)', '[Insert', '[insert', '[owner to confirm', 'TODO', 'TBD') {
            if ($text.Contains($bad)) { Fail "${id}: contains the placeholder or draft marker '$bad'" }
        }
        if (-not $text.Contains("**Version:** $($d.version)")) { Fail "${id}: the text must state **Version:** $($d.version)" }
        if ($d.effectiveDate -and -not $text.Contains("**Effective date:** ")) { Fail "${id}: the text must state its effective date" }
        # the published pages must be built from exactly this text (tools\build-legal-pages.ps1)
        $pages = @("docs\$($d.kind)\v$($d.version)\index.html")
        if ($d.current) { $pages += "docs\$($d.kind)\index.html" }
        foreach ($p in $pages) {
            $pf = Join-Path $root $p
            if (-not (Test-Path -LiteralPath $pf)) { Fail "${id}: published page $p is missing (run tools\build-legal-pages.ps1)" }
            elseif (-not (Get-Content -Raw -Encoding UTF8 $pf).Contains("data-sha256=`"$hash`"")) { Fail "${id}: $p was not built from this text" }
        }
        $raw = Join-Path $root "docs\$($d.kind)\v$($d.version)\$($d.language).md"
        if ((Test-Path -LiteralPath $raw) -and ((Get-FileHash -LiteralPath $raw -Algorithm SHA256).Hash.ToLower() -ne $hash)) { Fail "${id}: the published copy docs\$($d.kind)\v$($d.version)\$($d.language).md differs" }
    }
}
# drafts must never reach the public website
foreach ($pf in Get-ChildItem -LiteralPath (Join-Path $root "docs") -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in ".html", ".md", ".txt" }) {
    $c = Get-Content -Raw -Encoding UTF8 $pf.FullName
    if ($c -match 'DRAFT FOR LEGAL REVIEW|Maintainer-only implementation') { Fail "website: $($pf.FullName.Substring($root.Length + 1)) contains draft legal text or internal notes" }
}

if ($errors.Count -gt 0) {
    Write-Host ("Legal documents check FAILED" + $(if ($Preview) { " (preview)" } else { "" }) + ":")
    $errors | ForEach-Object { Write-Host "  - $_" }
    exit 1
}
if ($Preview -and @($docs | Where-Object { $_.current -and $_.status -ne "approved" }).Count -gt 0) {
    Write-Host "Legal documents check passed in PREVIEW mode: draft documents are built in. Not for release."
} else {
    Write-Host "Legal documents check passed."
}
exit 0
