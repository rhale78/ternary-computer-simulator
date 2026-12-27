<#
.SYNOPSIS
  Builds whatever is missing or out of date, starts TernarySim and opens it in the browser.
.PARAMETER Port
  Port of the local server. It only listens on this computer, unless -Network is given.
.PARAMETER NoBrowser
  Do not open the browser.
.PARAMETER Network
  Other computers on the local network may watch. Only this computer can control the machine, and files stay private.
.PARAMETER NoInternet
  For schools: the internet gateway is locked off until TernarySim ends, and the page cannot switch it on. Machines that are joined with
  NET or LINK still reach each other. The first start still fetches the web packages.
.PARAMETER Rebuild
  Build the web app and the book even if they look up to date.
#>
param(
    [int]$Port = 5117,
    [switch]$NoBrowser,
    [switch]$Network,
    [switch]$NoInternet,
    [switch]$Rebuild
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$web = Join-Path $root 'web'
$url = "http://localhost:$Port"

function Test-Tool([string]$Name, [string]$Hint) {
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        Write-Host "$Name was not found. $Hint" -ForegroundColor Yellow
        exit 1
    }
}

# 'yes' when TernarySim answers on the port, 'other' when somebody else does, 'free' when nobody does.
function Get-Answer {
    $client = [System.Net.Sockets.TcpClient]::new()
    try {
        $client.Connect('127.0.0.1', $Port)
    }
    catch {
        return 'free'
    }
    try {
        $client.ReceiveTimeout = 3000
        $stream = $client.GetStream()
        $question = [System.Text.Encoding]::ASCII.GetBytes("GET / HTTP/1.0`r`nHost: localhost:$Port`r`n`r`n")
        $stream.Write($question, 0, $question.Length)
        $text = [System.IO.StreamReader]::new($stream).ReadToEnd()
        if ($text -match 'TernarySim') { return 'yes' } else { return 'other' }
    }
    catch {
        return 'other'
    }
    finally {
        $client.Dispose()
    }
}

# 2026-12-26: another program on the port got its page opened and the exit code 0, as if all were well.
switch (Get-Answer) {
    'yes' {
        # Nobody knows how that one was started. Whoever wants the lock must not believe that it is there.
        if ($NoInternet) {
            Write-Host "TernarySim is running already on port $Port, perhaps without -NoInternet. End it first, or choose another port: .\start.cmd -NoInternet -Port 5200" -ForegroundColor Yellow
            exit 1
        }
        Write-Host "TernarySim is running already on port ${Port}: $url. For a second one choose another port: .\start.cmd -Port 5200"
        if (-not $NoBrowser) {
            Start-Process $url
        }
        exit 0
    }
    'other' {
        Write-Host "Another program uses port $Port. Choose a different one: .\start.cmd -Port 5200" -ForegroundColor Yellow
        exit 1
    }
}

$wanted = (Get-Content (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).sdk.version
# 2026-12-26: every SDK of this version will do (rollForward latestFeature), so only 11.0 is said.
$wanted = $wanted.Split('.')[0..1] -join '.'
$sdk = "Install the .NET SDK $wanted from https://dotnet.microsoft.com/download/dotnet/$wanted."
$nodeHint = 'Install Node.js 24 (22.12 or newer will do) from https://nodejs.org.'
Test-Tool 'dotnet' $sdk
# In this folder, because global.json there says which SDK is wanted. Windows PowerShell takes a line of error text for a failure.
Push-Location $root
$ErrorActionPreference = 'Continue'
dotnet --version 2>&1 | Out-Null
$fits = $LASTEXITCODE -eq 0
$ErrorActionPreference = 'Stop'
Pop-Location
if (-not $fits) {
    Write-Host "The .NET SDK on this computer does not fit. $sdk" -ForegroundColor Yellow
    exit 1
}
Test-Tool 'node' $nodeHint
$version = "$(node --version)".Trim()
if ([version]($version.TrimStart('v') -replace '-.*$', '') -lt [version]'22.12') {
    Write-Host "Node.js $version is too old. $nodeHint" -ForegroundColor Yellow
    exit 1
}
Test-Tool 'npm' "It belongs to Node.js. $nodeHint"

$built = Join-Path $web 'dist/index.html'
# The book is made of docs/ by tools/book, in the same build.
$book = Join-Path $web 'dist/book/index.html'
# The two files stand apart: with -Recurse, Windows PowerShell would look for their names in all folders below, and find the finished book.
$newest = @(Get-ChildItem -Path (Join-Path $root 'docs'), (Join-Path $root 'tools/book'), (Join-Path $web 'src'), (Join-Path $web 'public') -Recurse -File) +
    @(Get-Item (Join-Path $web 'index.html'), (Join-Path $web 'package-lock.json')) |
    Measure-Object -Property LastWriteTimeUtc -Maximum
if ($Rebuild -or -not (Test-Path $built) -or -not (Test-Path $book) -or (Get-Item $built).LastWriteTimeUtc -lt $newest.Maximum) {
    # npm writes this file last. It is missing after a break, and old after an update of the packages.
    $fetched = Join-Path $web 'node_modules/.package-lock.json'
    if (-not (Test-Path $fetched) -or (Get-Item $fetched -Force).LastWriteTimeUtc -lt (Get-Item (Join-Path $web 'package-lock.json')).LastWriteTimeUtc) {
        Write-Host 'Fetching web packages (first start, or after an update)...'
        npm --prefix $web ci --no-fund --no-audit
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    Write-Host 'Building the web app and the book...'
    npm --prefix $web run --silent build
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host "Starting TernarySim on $url. Close this window or press Ctrl+C to stop."
$arguments = @('run', '--project', (Join-Path $root 'src/TernarySim.Server'), '-c', 'Release', '--', '--port', "$Port")
if ($Network) {
    $arguments += '--network'
    Write-Host "Other computers on this network can watch at http://$([System.Net.Dns]::GetHostName().ToLowerInvariant()):$Port"
    Write-Host 'If Windows asks, allow TernarySim.Server on private networks.'
}
if ($NoInternet) {
    $arguments += '--no-internet'
    Write-Host 'The internet gateway is locked off: programs in the machine cannot reach the internet.'
}
if ($NoBrowser) {
    $arguments += '--no-browser'
}
dotnet @arguments
exit $LASTEXITCODE
