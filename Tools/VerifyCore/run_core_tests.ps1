[CmdletBinding()]
param(
    [string]$Filter,
    [switch]$CoreOnly,
    [switch]$CheckPresentation,
    [string]$UnityEditorData = 'D:\unity\2022.3.62f3c1\Editor\Data'
)
$ErrorActionPreference = 'Stop'
$timer = [Diagnostics.Stopwatch]::StartNew()
$oldFilter = $env:FE_VERIFY_FILTER
Push-Location (Resolve-Path "$PSScriptRoot\..\..")
try {
    $out = [IO.Directory]::CreateDirectory("$PWD\Temp\VerifyCore").FullName
    $sdk = dotnet --list-sdks | Where-Object { $_ -match '^\d+\.\d+\.\d+ ' } | Select-Object -Last 1
    if ($sdk -notmatch '^(\d+)\.\d+\.\d+ \[(.+)\]$' -or [int]$Matches[1] -lt 8) {
        throw 'Install .NET SDK 8+ with NETStandard.Library.Ref 2.1.0.'
    }
    $major = $Matches[1]
    $packs = "$($Matches[2])\..\packs"
    $roslyn = "$($Matches[2])\$($sdk.Split(' ')[0])\Roslyn\bincore"
    $standard = (Resolve-Path "$packs\NETStandard.Library.Ref\2.1.0\ref\netstandard2.1\netstandard.dll").Path
    $refs = Get-ChildItem "$packs\Microsoft.NETCore.App.Ref" -Directory -Filter "$major.*" |
        Sort-Object { [version]$_.Name } | Select-Object -Last 1
    $runtime = "$($refs.FullName)\ref\net$major.0"
    $source = "$PSScriptRoot\Compiler.cs"
    $driver = "$out\Compiler.dll"
    $key = "$roslyn $( (Get-FileHash $source).Hash )"
    if (!(Test-Path $driver) -or (Get-Content "$out\stamp" -ErrorAction SilentlyContinue) -ne $key) {
        $argsList = Get-ChildItem "$runtime\*.dll" | ForEach-Object { "/r:`"$($_.FullName)`"" }
        foreach ($name in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
            Copy-Item "$roslyn\$name" $out -Force
            $argsList += "/r:`"$out\$name`""
        }
        $argsList | Set-Content "$out\refs.rsp" -Encoding UTF8
        & dotnet "$roslyn\csc.dll" /nologo /nowarn:1701 /nostdlib /noconfig /optimize "/out:$driver" "@$out\refs.rsp" $source
        if ($LASTEXITCODE) { throw 'Compiler bootstrap failed.' }
        Copy-Item "$roslyn\csc.runtimeconfig.json" "$out\Compiler.runtimeconfig.json" -Force
        Set-Content "$out\stamp" $key -Encoding UTF8
    }
    $common = git rev-parse --git-common-dir
    $libraries = @("$PWD\Library", "$(Split-Path (Resolve-Path $common).Path)\Library")
    $env:FE_VERIFY_FILTER = $Filter
    & dotnet $driver $standard $runtime $UnityEditorData $CoreOnly.IsPresent $CheckPresentation.IsPresent @libraries
    exit $LASTEXITCODE
} finally {
    $env:FE_VERIFY_FILTER = $oldFilter
    Pop-Location
    Write-Host ('Total {0:F3}s' -f $timer.Elapsed.TotalSeconds)
}
