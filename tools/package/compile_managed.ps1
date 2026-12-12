param(
    [string]$UnityData = 'D:/Developer/2021.3.45f1/Editor/Data',
    [string]$UiAssembly = 'E:/UnityProject/Human-Vision-SDK-Test/Library/ScriptAssemblies/UnityEngine.UI.dll'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$output = New-Item "$root/out/live-managed-build" -ItemType Directory -Force
$references = @(Get-ChildItem "$UnityData/NetStandard/ref/2.1.0" -Filter '*.dll';
    Get-ChildItem "$UnityData/NetStandard/compat/2.1.0/shims/netfx" -Filter '*.dll';
    Get-ChildItem "$UnityData/Managed/UnityEngine" -Filter '*.dll')
$baseArgs = @('/nologo','/target:library','/unsafe','/langversion:9','/nostdlib+')
$refArgs = @($references | ForEach-Object { '/reference:"' + $_.FullName + '"' })
$refArgs += '/reference:"' + $UiAssembly + '"'
# 依照 asmdef 的顺序编译。Android 的三个程序集都必须使用同一组平台宏。
function Invoke-HumanVisionManagedCompile {
    param([string]$Part, [switch]$Android)
    $dest = if ($Android) { $androidOutput.FullName } else { $output.FullName }
    $source = if ($Part -eq 'Input') { "$root/upm/com.blazetc.humanvision.input/Runtime" }
              else { "$root/unity/HumanVisionDemo/Assets/HumanVision/$Part" }
    $arguments = $baseArgs + $refArgs + ('/out:"' + $dest + '/HumanVision.' + $Part + '.dll"')
    if ($Android) { $arguments += '/define:UNITY_ANDROID' }
    else { $arguments += '/define:UNITY_EDITOR' }
    if ($Part -ne 'Input') { $arguments += '/reference:"' + $dest + '/HumanVision.Input.dll"' }
    if ($Part -in 'Demo','Editor') { $arguments += '/reference:"' + $dest + '/HumanVision.Runtime.dll"' }
    if ($Part -eq 'Editor') {
        $arguments += '/reference:"' + $dest + '/HumanVision.Demo.dll"'
        $arguments += Get-ChildItem "$UnityData/Managed" -Filter 'UnityEditor*.dll' | Where-Object Name -ne 'UnityEditor.dll' | ForEach-Object { '/reference:"' + $_.FullName + '"' }
    }
    $arguments += Get-ChildItem -LiteralPath $source -Recurse -Filter '*.cs' | ForEach-Object { '"' + $_.FullName + '"' }
    $suffix = if ($Android) { 'Android' } else { '' }
    $response = Join-Path $output.FullName "$Part$suffix.rsp"
    $arguments | Set-Content -LiteralPath $response -Encoding utf8
    & "$UnityData/MonoBleedingEdge/bin/mono.exe" "$UnityData/MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe" "@$response"
    if ($LASTEXITCODE -ne 0) { throw "$Part$suffix assembly compilation failed" }
}
foreach ($part in 'Input','Runtime','Demo','Editor') { Invoke-HumanVisionManagedCompile -Part $part }
$androidOutput = New-Item (Join-Path $output.FullName 'Android') -ItemType Directory -Force
foreach ($part in 'Input','Runtime','Demo') { Invoke-HumanVisionManagedCompile -Part $part -Android }
Write-Output 'Managed assemblies and Android conditional code compiled. No Unity runtime or test execution.'
