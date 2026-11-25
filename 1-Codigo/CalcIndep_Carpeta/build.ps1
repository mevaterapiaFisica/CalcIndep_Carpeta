<#
Compila CalcIndep_Carpeta para una versión de Eclipse, generando los 2 outputs del mismo código:
  - CalcIndep_Carpeta.exe        (standalone, Program.Main)
  - CalcIndep_Carpeta.esapi.dll  (plugin ESAPI, VMS.TPS.Script.Execute)
Siempre en x64 (única plataforma soportada por las DLL de ESAPI).

Uso:
  .\build.ps1 -Version 13_6
  .\build.ps1 -Version 15_6 -Configuration Release
  .\build.ps1 -Version 18_2 -MSBuildPath "C:\ruta\a\MSBuild.exe"
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('13_6', '15_6', '18_2')]
    [string]$Version,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [string]$MSBuildPath = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $MSBuildPath)) {
    throw "No se encontró MSBuild en '$MSBuildPath'. Pasar la ruta correcta con -MSBuildPath."
}

$proj = Join-Path $PSScriptRoot "CalcIndep_Carpeta.Eclipse$Version.csproj"
if (-not (Test-Path $proj)) {
    throw "No existe el proyecto '$proj'."
}

function Invoke-Build {
    param([string[]]$ExtraArgs, [string]$Label)
    Write-Host "=== $Label ($Version, $Configuration, x64) ===" -ForegroundColor Cyan
    & $MSBuildPath $proj -p:Configuration=$Configuration -p:Platform=x64 -nologo -v:minimal -t:Rebuild @ExtraArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Build '$Label' falló para Eclipse$Version ($Configuration)."
    }
}

# EXE standalone: configuración por default del .csproj (OutputType=WinExe, AssemblyName=CalcIndep_Carpeta).
Invoke-Build -Label "EXE" -ExtraArgs @(
    "-p:IntermediateOutputPath=obj\Eclipse$Version\$Configuration\exe\"
)

# DLL plugin ESAPI: mismo código, overrideado a Library sin tocar el .csproj.
Invoke-Build -Label "DLL ESAPI" -ExtraArgs @(
    "-p:OutputType=Library",
    "-p:AssemblyName=CalcIndep_Carpeta.esapi",
    "-p:IntermediateOutputPath=obj\Eclipse$Version\$Configuration\dll\"
)

Write-Host "OK: bin\Eclipse$Version\$Configuration\CalcIndep_Carpeta.exe y CalcIndep_Carpeta.esapi.dll" -ForegroundColor Green
