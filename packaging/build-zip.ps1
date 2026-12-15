# Makes the ready-to-run download: SFSearch-<version>-win-x64.zip, in dist\ (or -Out).
#
#   powershell -ExecutionPolicy Bypass -File packaging\build-zip.ps1
#
# The download holds SFSearch.exe and SFSearch.Mcp.exe in one folder (bin\) with .NET itself, so nothing has to be
# installed or built; the agent files, the README (with a start for the download in place of the build steps), and the
# licence of every library in bin\ (licenses\). It stops when a library's licence text or copyright line is missing.
param([string]$Out)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
if (-not $Out) { $Out = Join-Path $repo 'dist' }
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Read-Text([string]$p) { [IO.File]::ReadAllText($p) }
function Write-Text([string]$p, [string]$t) { [IO.File]::WriteAllText($p, $t, $utf8) }

$version = [regex]::Match((Read-Text (Join-Path $repo 'SFSearch\SFSearch.csproj')), '<Version>([^<]+)</Version>').Groups[1].Value
if (-not $version) { throw 'No <Version> in SFSearch\SFSearch.csproj.' }
$name = "SFSearch-$version-win-x64"
$work = Join-Path $Out 'work'
$root = Join-Path $Out $name
$bin = Join-Path $root 'bin'
foreach ($d in $work, $root) { if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force } }
New-Item -ItemType Directory -Force -Path $bin | Out-Null

# ---------------------------------------------------------------- 1. Both programs, each with .NET, for Windows x64
foreach ($p in 'SFSearch', 'SFSearch.Mcp') {
    Write-Host "[zip] Publishing $p..."
    $log = & dotnet publish (Join-Path $repo "$p\$p.csproj") -c Release -r win-x64 --self-contained true -p:DebugType=none -o (Join-Path $work $p) --nologo -v q 2>&1
    if ($LASTEXITCODE -ne 0) { $log | Write-Host; throw "Publishing $p failed." }
    if ($log -match 'warning ') { $log | Write-Host; throw "Publishing $p gave warnings." }
}

# ---------------------------------------------------------------- 2. One folder: a file both have must be the same file
Copy-Item -Path (Join-Path $work 'SFSearch\*') -Destination $bin -Recurse
$mcp = Join-Path $work 'SFSearch.Mcp'
foreach ($f in Get-ChildItem -LiteralPath $mcp -Recurse -File) {
    $rel = $f.FullName.Substring($mcp.Length + 1)
    $to = Join-Path $bin $rel
    if (Test-Path -LiteralPath $to) {
        if ((Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash) {
            throw "bin\$rel differs between SFSearch and SFSearch.Mcp: bring the two projects to one version of it (SFSearch.csproj names the shared Microsoft.Extensions packages)."
        }
    } else {
        New-Item -ItemType Directory -Force -Path (Split-Path $to -Parent) | Out-Null
        Copy-Item -LiteralPath $f.FullName -Destination $to
    }
}
# The schema generator's program is a build tool; SFSearch uses its library (schemagen.dll) only.
foreach ($f in 'schemagen.exe', 'schemagen.deps.json', 'schemagen.runtimeconfig.json') { Remove-Item -LiteralPath (Join-Path $bin $f) -ErrorAction SilentlyContinue }
foreach ($f in 'SFSearch.exe', 'SFSearch.Mcp.exe', 'schema.db', 'schemagen.dll', 'e_sqlite3.dll', 'coreclr.dll', 'queries') {
    if (-not (Test-Path -LiteralPath (Join-Path $bin $f))) { throw "bin\$f is missing from the publish." }
}

# ---------------------------------------------------------------- 3. The download's own files, the documents, the agent files
foreach ($f in 'sfs.cmd', 'Setup.cmd', 'sfsearch.home') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination $root }
foreach ($f in 'LICENSE', 'THIRD_PARTY_NOTICES.md') { Copy-Item -LiteralPath (Join-Path $repo $f) -Destination $root }
Copy-Item -LiteralPath (Join-Path $repo 'agent-docs') -Destination $root -Recurse

# Champollion, the Papyrus decompiler the scripts report runs (a separate program, LGPL-3.0): its official release,
# fetched once into dist\cache and held to the hashes below. Its source: https://github.com/Orvid/Champollion at tag
# v1.3.2 (commit 108bb84fb960884639560c04cd67143ba0a9608f). A new release: change the four values, and
# THIRD_PARTY_NOTICES.md.
$champVersion = '1.3.2'
$champUrl = 'https://github.com/Orvid/Champollion/releases/download/v1.3.2/Champollion.v1.3.2.zip'
$champZipHash = 'EA53054276AC8006CCD3B323286BFBC6E34A454FA419D08DA9BD440CBD31B383'
$champExeHash = '450D9C74DADE66331D573CFAD881EF3E55384B5478E019AF6D90A82378D1A1EC'
$cache = Join-Path $Out 'cache'
New-Item -ItemType Directory -Force -Path $cache | Out-Null
$champZip = Join-Path $cache (Split-Path $champUrl -Leaf)
if (-not (Test-Path -LiteralPath $champZip)) {
    Write-Host "[zip] Downloading $champUrl..."
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $champUrl -OutFile $champZip -UseBasicParsing
}
if ((Get-FileHash -LiteralPath $champZip -Algorithm SHA256).Hash -ne $champZipHash) { throw "$champZip isn't the Champollion $champVersion release this script names (its SHA-256 differs). Delete it and run again." }
$champWork = Join-Path $work 'champollion'
Expand-Archive -LiteralPath $champZip -DestinationPath $champWork
$champExe = Join-Path $champWork 'Champollion.exe'
if ((Get-FileHash -LiteralPath $champExe -Algorithm SHA256).Hash -ne $champExeHash) { throw "Champollion.exe in $champZip isn't the file this script names (its SHA-256 differs)." }
New-Item -ItemType Directory -Force -Path (Join-Path $root 'tools\champollion') | Out-Null
Copy-Item -LiteralPath $champExe -Destination (Join-Path $root 'tools\champollion')

# In the download SFSearch's home is the folder itself, not a folder SFSearch\ in a repository.
function Use-DownloadPaths([string]$t) {
    $t = [regex]::Replace($t, 'SFSearch\\(?=(sfs\.cmd|sfsearch\.json|indexes|scratch|kept|state|Service|extensions|tools|Cache|queries)\b)', '')
    $t.Replace('If you''re changing SFSearch''s own code, read `DEVELOPING.md` first.', 'SFSearch''s own code and `DEVELOPING.md` are in its repository, not in this download.')
}
Write-Text (Join-Path $root 'AGENTS.md') (Use-DownloadPaths (Read-Text (Join-Path $repo 'AGENTS.md')))
foreach ($f in Get-ChildItem -LiteralPath (Join-Path $root 'agent-docs') -Recurse -File -Filter '*.md') { Write-Text $f.FullName (Use-DownloadPaths (Read-Text $f.FullName)) }

# The README: the repository's, with the download's start in place of the sections about getting and building the source.
$readme = (Read-Text (Join-Path $repo 'README.md')) -replace "`r`n", "`n"
$parts = [regex]::Split($readme, '(?m)^(?=## )')
$drop = 'Try it in 5 minutes', 'What you need', 'Install', 'Connect your agent', 'Updating'
$seen = @()
$kept = foreach ($part in $parts) {
    $title = [regex]::Match($part, '^## (.+)').Groups[1].Value.Trim()
    if ($drop -contains $title) { $seen += $title; continue }
    $part
}
$missing = $drop | Where-Object { $seen -notcontains $_ }
if ($missing) { throw "README.md has no section '$($missing -join "', '")': bring build-zip.ps1 up to date with the README." }
$head = $kept[0] -replace '(?m)^!\[[^\n]*\n\s*', ''   # the picture isn't in the download
$start = (Read-Text (Join-Path $PSScriptRoot 'README-download.md')) -replace "`r`n", "`n"
$body = ($kept | Select-Object -Skip 1) -join ''
# Making an add-on needs the source
$body = [regex]::Replace($body, '(?s)\*\*Making one:\*\*.*?(?=\*\*For a question that is only SQL)', "**Making one** needs SFSearch's source: see the repository's README.`n`n")
if ($body -match 'dotnet build') { throw 'The download''s README still talks about building: bring build-zip.ps1 up to date with the README.' }
Write-Text (Join-Path $root 'README.md') ("# SFSearch $version`n`n" + $head.TrimEnd() + "`n`n" + $start.TrimEnd() + "`n`n" + (Use-DownloadPaths $body))

# ---------------------------------------------------------------- 4. The licence of every library in bin\
$lic = Join-Path $root 'licenses'
New-Item -ItemType Directory -Force -Path $lic | Out-Null
$own = Join-Path $PSScriptRoot 'licenses'
foreach ($f in 'MIT.txt', 'Apache-2.0.txt', 'Champollion.LGPL-3.0.txt') { Copy-Item -LiteralPath (Join-Path $own $f) -Destination $lic }
$map = @(Get-Content -LiteralPath (Join-Path $own 'map.tsv') | Where-Object { $_.Trim() } | ForEach-Object { $c = $_.Split("`t"); [pscustomobject]@{ Pattern = $c[0]; Licence = $c[1]; File = $c[2] } })
$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$packages = @{}
foreach ($deps in Get-ChildItem -LiteralPath $bin -Filter '*.deps.json') {
    $json = Read-Text $deps.FullName | ConvertFrom-Json
    foreach ($prop in $json.libraries.PSObject.Properties) {
        if ($prop.Value.type -ne 'package' -or $prop.Name -like 'runtimepack.*') { continue }
        $packages[$prop.Name] = $prop.Value.path
    }
}
$rows = @(); $problems = @()
foreach ($key in ($packages.Keys | Sort-Object)) {
    $id, $ver = $key.Split('/')
    $folder = Join-Path $cache ($packages[$key] -replace '/', '\')
    if (-not (Test-Path -LiteralPath $folder)) { $problems += "$key isn't in the NuGet cache ($folder)"; continue }
    $licence = ''; $copyright = ''
    $nuspec = Get-ChildItem -LiteralPath $folder -Filter '*.nuspec' | Select-Object -First 1
    if ($nuspec) {
        $meta = ([xml](Read-Text $nuspec.FullName)).package.metadata
        if ($meta.license -and $meta.license.type -eq 'expression') { $licence = $meta.license.'#text' }
        $copyright = "$($meta.copyright)".Trim()
    }
    $files = @()
    foreach ($f in Get-ChildItem -LiteralPath $folder -File | Where-Object { $_.Name -match '^(license|licence|notice|third.?party|copying)' }) {
        Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $lic "$id.$($f.Name)"); $files += "$id.$($f.Name)"
    }
    $m = $map | Where-Object { $id -like $_.Pattern } | Select-Object -First 1
    if ($m) {
        $licence = $m.Licence
        if ($m.File) { Copy-Item -LiteralPath (Join-Path $own $m.File) -Destination $lic -Force; $files += $m.File }
    }
    $hasText = @($files | Where-Object { $_ -match 'licen[sc]e|copying' }).Count -gt 0
    $text = if ($files) { ($files | ForEach-Object { "``$_``" }) -join ', ' } else { '' }
    if (-not $hasText) {
        if ($licence -match 'GPL') { $text = (@('`..\LICENSE`') + @($text | Where-Object { $_ })) -join ', ' }
        elseif ($licence -match 'Apache' -and $copyright) { $text = (@('`Apache-2.0.txt`') + @($text | Where-Object { $_ })) -join ', ' }
        elseif ($licence -match 'MIT' -and $copyright) { $text = (@('`MIT.txt`') + @($text | Where-Object { $_ })) -join ', ' }
        else { $problems += "$key ($licence): no licence text in the package and no copyright line: add its licence file to packaging\licenses and a line to map.tsv" }
    }
    $rows += "| $id | $ver | $licence | $copyright | $text |"
}
if ($problems) { throw ("Licences:`n  " + ($problems -join "`n  ")) }
$dotnet = Split-Path (Get-Command dotnet).Source -Parent
foreach ($f in 'LICENSE.txt', 'ThirdPartyNotices.txt') { Copy-Item -LiteralPath (Join-Path $dotnet $f) -Destination (Join-Path $lic "dotnet.$f") }
$index = @(
    '# Licences of the libraries in `bin\`', '',
    'SFSearch itself is GPL-3.0 (`..\LICENSE`), as are Mutagen and the other GPL libraries below: that file is their licence text.',
    'A library with a licence or notices file of its own has it here, named in the last column. For the others the text is',
    '`MIT.txt` or `Apache-2.0.txt` here, with the copyright line in this table. .NET itself (the runtime in `bin\`):',
    '`dotnet.LICENSE.txt` and `dotnet.ThirdPartyNotices.txt`. Where each library comes from: `..\THIRD_PARTY_NOTICES.md`.', '',
    '| Library | Version | Licence | Copyright | Text |', '|---|---|---|---|---|') + $rows + @('',
    "Champollion (``..\tools\champollion\Champollion.exe``, a separate program that the scripts report runs), version ${champVersion}: LGPL-3.0,",
    'which adds to the GPL-3.0: `Champollion.LGPL-3.0.txt` and `..\LICENSE`. It is the unchanged official release; its source',
    'is named in `..\THIRD_PARTY_NOTICES.md`.', '',
    'SQLite itself (inside `e_sqlite3.dll`) is in the public domain: https://www.sqlite.org/copyright.html')
Write-Text (Join-Path $lic 'README.md') (($index -join "`n") + "`n")

# ---------------------------------------------------------------- 5. The zip
$zip = Join-Path $Out "$name.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
# Written entry by entry, each name with forward slashes as the zip format asks. Compress-Archive of Windows
# PowerShell 5.1 writes backslashes: Explorer and 7-Zip on Windows unpack that, but tools that follow the format
# (and the scanners of download sites) see one flat list of odd names. 2.6.1's zip was made that way.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$base = (Split-Path -Parent $root).TrimEnd('\') + '\'
$stream = [IO.File]::Open($zip, [IO.FileMode]::Create)
$archive = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($f in @(Get-ChildItem -LiteralPath $root -Recurse -File | Sort-Object FullName)) {
        $entry = $f.FullName.Substring($base.Length).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $archive.Dispose(); $stream.Dispose() }
$check = [IO.Compression.ZipFile]::OpenRead($zip)
try { $bad = @($check.Entries | Where-Object { $_.FullName.Contains('\') }); $entries = $check.Entries.Count } finally { $check.Dispose() }
if ($bad.Count) { throw "The zip has $($bad.Count) names with a backslash." }
if ($entries -ne @(Get-ChildItem -LiteralPath $root -Recurse -File).Count) { throw 'The zip does not hold every file of the folder.' }
Remove-Item -LiteralPath $work -Recurse -Force
$files = @(Get-ChildItem -LiteralPath $root -Recurse -File)
Write-Host ("[zip] {0}: {1:N1} MB ({2} files, {3:N0} MB unpacked; {4} libraries listed in licenses\README.md)" -f $zip, ((Get-Item $zip).Length / 1MB), $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB), $rows.Count)
