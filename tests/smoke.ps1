param(
    [Parameter(Mandatory)][string]$Patcher,
    [Parameter(Mandatory)][string]$Apk
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$exe = (Get-Item -LiteralPath $Patcher).FullName
$original = Get-Item -LiteralPath $Apk
$tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$name = 'luna-smoke-' + [guid]::NewGuid().ToString('N')
$scratch = [IO.Directory]::CreateDirectory((Join-Path $tempParent $name)).FullName

function Invoke-Patch([string]$Source, [string]$Output, [int]$Expected) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $exe
    $info.Arguments = '--patch "' + $Source + '" "' + $Output + '"'
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    $info.EnvironmentVariables['JAVA_HOME'] = 'Z:\absent'
    $info.EnvironmentVariables['PATH'] = $env:SystemRoot + '\System32'
    $p = [Diagnostics.Process]::Start($info)
    $stdout = $p.StandardOutput.ReadToEndAsync()
    $stderr = $p.StandardError.ReadToEndAsync()
    $p.WaitForExit()
    $code = $p.ExitCode
    $p.Dispose()
    $text = $stdout.Result + $stderr.Result
    if ($code -ne $Expected) { throw "Expected $Expected, got $code. $text" }
    return $text
}

function Get-EntryHash($Archive, [string]$Name) {
    $entry = $Archive.GetEntry($Name)
    if (!$entry) { throw "Missing $Name" }
    $stream = $entry.Open()
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}

try {
    $dir = [IO.Directory]::CreateDirectory((Join-Path $scratch ('TV & (' + [char]0x00e9 + ') [1]'))).FullName
    $inputApk = Join-Path $dir ('test - ' + $original.Name)
    Copy-Item -LiteralPath $original.FullName -Destination $inputApk
    $before = (Get-FileHash -LiteralPath $inputApk).Hash
    $result = Join-Path $dir 'output (TCL) & 1080p.apk'
    $progress = Invoke-Patch $inputApk $result 0
    if (!$progress.Contains('Applying the low-latency codec filter')) { throw 'Expected English progress messages.' }
    if ((Get-FileHash -LiteralPath $inputApk).Hash -ne $before) { throw 'Input changed.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($result)
    try {
        $expected = @{
            'armeabi-v7a' = '1a743164fa59de4c333905243d46c8827915ee2e8916b3c15c06011aa31a0f37'
            'arm64-v8a' = '4058e880ce6baccb87054782c09f8914a673463ea3b59b3e7231449fc3211d92'
        }
        foreach ($abi in $expected.Keys) {
            if ((Get-EntryHash $zip "lib/$abi/libDCVClient.so") -ne $expected[$abi]) { throw "Wrong $abi decoder" }
        }
        # This fixture is the universal 141001810 APK. Check the bytecode and
        # resource table against the build exercised on the physical TCL.
        $reference = @{
            'classes2.dex' = 'ad4aec9989f6112f5d00d6be9a4d3c007a7a85ae1b128c4c716e4528c7488e12'
            'resources.arsc' = '18e2a47add48b62c7f559d66cea0a8fbd58c0a2eb17a9d19548dc6fc446ef5fc'
        }
        foreach ($key in $reference.Keys) {
            if ((Get-EntryHash $zip $key) -ne $reference[$key]) { throw "Unexpected $key" }
        }
        foreach ($key in @('res/anim/abc_tooltip_exit.xml','res/xml/file_paths.xml','res/transition/lb_enter_transition.xml')) {
            if (!$zip.GetEntry($key)) { throw "Missing resource $key" }
        }
    } finally { $zip.Dispose() }
    $portable = [IO.Path]::GetDirectoryName($exe)
    & (Join-Path $portable 'runtime\bin\java.exe') -jar (Join-Path $portable 'tools\signer.jar') --apks $result --onlyVerify
    if ($LASTEXITCODE -ne 0) { throw 'Invalid output signature or alignment.' }
    $outHash = (Get-FileHash -LiteralPath $result).Hash
    $null = Invoke-Patch $inputApk $result 1
    $null = Invoke-Patch $inputApk $inputApk 1
    if ((Get-FileHash -LiteralPath $result).Hash -ne $outHash -or (Get-FileHash -LiteralPath $inputApk).Hash -ne $before) {
        throw 'A conflicting path was overwritten.'
    }
    $bad = Join-Path $scratch 'unsupported.apk'
    $zip = [IO.Compression.ZipFile]::Open($bad, 'Create')
    try {
        foreach ($entry in @('AndroidManifest.xml','classes.dex','lib/armeabi-v7a/libDCVClient.so')) {
            $null = $zip.CreateEntry($entry)
        }
    } finally { $zip.Dispose() }
    $rejected = Join-Path $scratch 'rejected.apk'
    $message = Invoke-Patch $bad $rejected 1
    if ((Test-Path -LiteralPath $rejected) -or !$message.Contains('Unexpected armeabi-v7a decoder library (SHA-256 ')) {
        throw 'Expected an English error identifying the unknown native library.'
    }
    Write-Output 'PASS: original name, special characters, bundled Java, ARM payloads, signature and failure paths.'
} finally {
    $dir = Get-Item -LiteralPath $scratch
    if ($dir.Parent.FullName -eq $tempParent -and $dir.Name -ceq $name -and !($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force
    }
}
