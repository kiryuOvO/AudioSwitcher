# Builds AudioSwitcher for .NET Framework 4.8 without installing a .NET SDK or targeting pack.
#
#   .\build.ps1                 -> Release build into bin\Release
#   .\build.ps1 -Configuration Debug
#
# Local machines without the official .NET Framework reference assemblies are handled by
# passing /p:FrameworkPathOverride=... to MSBuild on the command line. The project file
# itself never hard-codes a machine-specific path, so CI and IDEs build normally.

[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'AudioSwitcher.csproj'

function Find-MsBuild {
    $candidates = @()
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null
        if ($found) { $candidates += @($found | Select-Object -First 1) }
        $inst = & $vswhere -latest -products '*' -property installationPath 2>$null
        if ($inst) { $candidates += (Join-Path $inst 'MSBuild\Current\Bin\MSBuild.exe') }
    }
    foreach ($c in $candidates) {
        if ($c -and (Test-Path $c)) { return $c }
    }
    return $null
}

$msbuild = Find-MsBuild
if (-not $msbuild) {
    throw '未找到带 Roslyn 的 MSBuild。本项目使用 LangVersion=latest，不能回退到 .NET Framework 4.0 的旧 MSBuild。请安装 Visual Studio Build Tools（含 MSBuild 与 C# 生成工具）。'
}
Write-Host "MSBuild: $msbuild"

# Fail early with a clear message instead of a mid-build MSB3021/MSB3027 error when the
# previous instance is still running from the Configuration output directory.
$output = Join-Path $root ("bin\$Configuration\AudioSwitcher.exe")
if (Test-Path $output) {
    $locked = $false
    try {
        $probe = [System.IO.File]::Open($output, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $probe.Close()
    }
    catch {
        $locked = $true
    }
    if ($locked) {
        $running = @(Get-Process -Name 'AudioSwitcher' -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and ($_.Path -ieq $output) })
        $pids = ($running | ForEach-Object { $_.Id }) -join ', '
        throw "无法构建：$output 正被运行中的实例占用 (PID: $pids)。请先从托盘右键退出 AudioSwitcher，或改用 .\build.ps1 -Configuration Debug。"
    }
}

$msbuildArgs = @(
    $project,
    "/nologo",
    "/v:minimal",
    "/t:Rebuild",
    "/p:Configuration=$Configuration"
)

# The official reference assemblies live here when the .NET Framework 4.8 targeting pack is installed.
$referenceAssemblies = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path (Join-Path $referenceAssemblies 'mscorlib.dll')) -and (Test-Path (Join-Path $frameworkDir 'mscorlib.dll'))) {
    Write-Host "No .NET Framework 4.8 targeting pack found; using runtime assemblies from $frameworkDir"
    $msbuildArgs += "/p:FrameworkPathOverride=$frameworkDir"
}

& $msbuild @msbuildArgs
if ($LASTEXITCODE -ne 0) {
    throw "构建失败，MSBuild 退出码 $LASTEXITCODE"
}

if (Test-Path $output) {
    $size = (Get-Item $output).Length
    Write-Host "构建成功: $output ($size bytes)"
}
else {
    throw "构建命令返回成功，但未找到 $output"
}
