param(
    [string] $BuildName = ("winvideo-" + (Get-Date -Format 'yyyyMMdd-HHmmss')),
    [string] $VisualStudio = 'D:\Microsoft Visual Studio',
    [string] $UnityData = 'D:\Developer\6000.7.0f1\Editor\Data',
    [string] $FfmpegHeaders,
    [string] $VulkanHeaders,
    [ValidateRange(1,32)] [int] $Jobs = 6
)

# 在独立 PowerShell 进程运行。只生成本机测试库和 CTest 产物，不写入正式包。
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$deps = "$repo\.codex\preview-sync-20261215\preview-size"
if (!$FfmpegHeaders) { $FfmpegHeaders = "$deps\traced\out\live-deps\ffmpeg-headers" }
if (!$VulkanHeaders) { $VulkanHeaders = "$deps\vk" }
if ($BuildName -notmatch '^[A-Za-z0-9][A-Za-z0-9_-]{0,55}$') { throw 'Invalid build name' }
$destination = "$repo\.codex\$BuildName"
if (Test-Path -LiteralPath $destination) { throw "Use a new, empty build path. Existing path $destination" }
$binaries = "$repo\upm\com.blazetc.humanvision.input\Runtime\Plugins\x86_64"
$libraries = 'avformat-61','avcodec-61','avutil-59','swscale-8','swresample-5'
$module = "$VisualStudio\Common7\Tools\Microsoft.VisualStudio.DevShell.dll"
$inputs = @($module, "$UnityData\PluginAPI\IUnityGraphicsD3D11.h",
    "$FfmpegHeaders\libavcodec\avcodec.h", "$VulkanHeaders\vulkan\vulkan_android.h")
foreach ($lib in $libraries) { $inputs += "$binaries\$lib.dll" }
foreach ($inputPath in $inputs) {
    if (!(Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "Missing $inputPath" }
}

$ff = "$destination\ffmpeg"
$build = "$destination\native"
New-Item -ItemType Directory -Path "$destination\tmp",$ff | Out-Null
$env:TEMP = $env:TMP = "$destination\tmp"
Import-Module $module
Enter-VsDevShell -VsInstallPath $VisualStudio -SkipAutomaticLocation -DevCmdArguments '-arch=amd64 -host_arch=amd64 -vcvars_ver=14.44' | Out-Null
$env:TEMP = $env:TMP = "$destination\tmp"
Set-Location -LiteralPath $destination
$env:INCLUDE = "$VulkanHeaders;$env:INCLUDE"
$env:PATH = "$ff;$env:PATH"
Get-FileHash -LiteralPath $inputs -Algorithm SHA256 | Export-Csv -NoTypeInformation -Encoding UTF8 "$destination\inputs.csv"
foreach ($lib in $libraries) {
    $name = $lib.Split('-')[0]
    Copy-Item -LiteralPath "$binaries\$lib.dll" -Destination "$ff\$lib.dll"
    $symbols = dumpbin.exe /nologo /exports "$ff\$lib.dll" | ForEach-Object {
        if ($_ -match '^\s+\d+\s+\w+\s+\w+\s+(\w+)') { $Matches[1] }
    }
    if ($LASTEXITCODE -or !$symbols) { throw "No exports $lib" }
    @("LIBRARY $lib.dll",'EXPORTS') + $symbols | Set-Content "$ff\$name.def" -Encoding ascii
    lib.exe /nologo "/def:$ff\$name.def" "/out:$ff\$name.lib" /machine:x64
    if ($LASTEXITCODE) { throw "Import library $lib" }
}

cmake -S "$repo\native\input" -B $build -G Ninja -DCMAKE_BUILD_TYPE=Release -DBUILD_TESTING=ON "-DHV_INPUT_FFMPEG_INCLUDE=$FfmpegHeaders" "-DHV_INPUT_FFMPEG_LIB_DIR=$ff" "-DHV_UNITY_D3D11_HEADERS=$UnityData\PluginAPI" "-DHV_INPUT_VULKAN_ANDROID_HEADER=$VulkanHeaders\vulkan\vulkan_android.h"
if ($LASTEXITCODE) { throw 'CMake configure failed' }
cmake --build $build --parallel $Jobs
if ($LASTEXITCODE) { throw 'Native build failed' }
ctest --test-dir $build -C Release --output-on-failure --no-tests=error
if ($LASTEXITCODE) { throw 'CTest failed' }
Get-FileHash -LiteralPath "$build\humanvision_winvideo.dll" -Algorithm SHA256
