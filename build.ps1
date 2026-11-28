param(
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts'),
    [string]$CacheDirectory = (Join-Path $env:LOCALAPPDATA 'LunaPatcher\build-cache')
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$OutputDirectory = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$CacheDirectory = [IO.Directory]::CreateDirectory($CacheDirectory).FullName

function Get-PinnedFile([string]$Name, [string]$Uri, [string]$Sha256) {
    $path = Join-Path $CacheDirectory $Name
    if ((Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $path).Hash -eq $Sha256) { return $path }
    $download = $path + '.' + [guid]::NewGuid().ToString('N') + '.download'
    try {
        Invoke-WebRequest -UseBasicParsing -Uri $Uri -OutFile $download
        if ((Get-FileHash -LiteralPath $download).Hash -ne $Sha256) { throw "SHA-256 mismatch for $Name" }
        if ([IO.File]::Exists($path)) { [IO.File]::Replace($download, $path, [NullString]::Value) }
        else {
            try { [IO.File]::Move($download, $path) }
            catch [IO.IOException] {
                if (!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -ne $Sha256) { throw }
            }
        }
        return $path
    } finally { if ([IO.File]::Exists($download)) { [IO.File]::Delete($download) } }
}

function Publish-Zip([string]$From, [string]$Name) {
    $target = Join-Path $OutputDirectory $Name
    $pending = $target + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    try {
        [IO.Compression.ZipFile]::CreateFromDirectory($From, $pending)
        if ([IO.File]::Exists($target)) { [IO.File]::Replace($pending, $target, [NullString]::Value) }
        else { [IO.File]::Move($pending, $target) }
        Write-Output $target
    } finally { if ([IO.File]::Exists($pending)) { [IO.File]::Delete($pending) } }
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework 4.x C# compiler is required.' }
$apktool = Get-PinnedFile 'apktool.jar' 'https://github.com/iBotPeaches/Apktool/releases/download/v3.0.2/apktool_3.0.2.jar' 'eee4669a704a14e0623407e6701b0b91887e61e1e4049cb7a82833e14ae8b5fd'
$signer = Get-PinnedFile 'signer.jar' 'https://github.com/patrickfav/uber-apk-signer/releases/download/v1.3.0/uber-apk-signer-1.3.0.jar' 'e1299fd6fcf4da527dd53735b56127e8ea922a321128123b9c32d619bba1d835'
$jre = Get-PinnedFile 'jre.zip' 'https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.12%2B8/OpenJDK21U-jre_x64_windows_hotspot_21.0.12_8.zip' 'b8aa18fef5edb69bee8618f99677d66d0873d22cb40d974c15ac9ffcdecf73ba'
$tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$tempName = 'luna-package-' + [guid]::NewGuid().ToString('N')
$stage = [IO.Directory]::CreateDirectory((Join-Path $tempParent $tempName)).FullName
try {
    $portable = [IO.Directory]::CreateDirectory((Join-Path $stage 'portable')).FullName
    $tools = [IO.Directory]::CreateDirectory((Join-Path $portable 'tools')).FullName
    $srcZip = [IO.Directory]::CreateDirectory((Join-Path $stage 'sources')).FullName
    $srcFiles = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | ForEach-Object FullName)
    $exe = Join-Path $portable 'LunaPatcher.exe'
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll @srcFiles
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\LunaPatcher.exe.config') -Destination $portable
    [IO.Compression.ZipFile]::ExtractToDirectory($jre, (Join-Path $stage 'jdk'))
    $runtime = Get-Item -LiteralPath (Join-Path $stage 'jdk\jdk-21.0.12+8-jre')
    [IO.Directory]::Move($runtime.FullName, (Join-Path $portable 'runtime'))
    Copy-Item -LiteralPath $apktool -Destination (Join-Path $tools 'apktool.jar')
    Copy-Item -LiteralPath $signer -Destination (Join-Path $tools 'signer.jar')
    foreach ($name in @('README.md','THIRD-PARTY.md')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $portable
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $srcZip
    }
    foreach ($name in @('build.ps1','.gitignore')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $srcZip
    }
    $srcDest = [IO.Directory]::CreateDirectory((Join-Path $srcZip 'src')).FullName
    foreach ($file in ($srcFiles + (Join-Path $PSScriptRoot 'src\LunaPatcher.exe.config'))) {
        Copy-Item -LiteralPath $file -Destination $srcDest
    }
    $testDest = [IO.Directory]::CreateDirectory((Join-Path $srcZip 'tests')).FullName
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'tests\smoke.ps1') -Destination $testDest
    Publish-Zip $portable 'LunaPatcher-TCL-Windows-x64.zip'
    Publish-Zip $srcZip 'LunaPatcher-TCL-sources.zip'
} finally {
    $dir = Get-Item -LiteralPath $stage
    if ($dir.Parent.FullName -eq $tempParent -and $dir.Name -ceq $tempName -and !($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force
    }
}
