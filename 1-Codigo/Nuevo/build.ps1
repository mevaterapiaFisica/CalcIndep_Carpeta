<#
Compila Plugin (DLL ESAPI) para una o todas las versiones de Eclipse y corre el check del Core.
  .\build.ps1                 # 13_6, 15_6 y 18_2
  .\build.ps1 -Version 13_6
Salida: Plugin\bin\Eclipse<ver>\Debug\CalcIndepNuevo.esapi.dll
#>
param([ValidateSet('13_6', '15_6', '18_2')][string[]]$Version = @('13_6', '15_6', '18_2'),
      [string]$Configuration = 'Debug',
      [string]$MSBuildPath = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe")
$ErrorActionPreference = 'Stop'
dotnet run --project "$PSScriptRoot\Core.Tests"
if ($LASTEXITCODE -ne 0) { throw 'Core.Tests falló.' }
foreach ($v in $Version) {
    & $MSBuildPath "$PSScriptRoot\Plugin\Plugin.csproj" -restore -p:EclipseVersion=$v -p:Platform=x64 -p:Configuration=$Configuration -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "Build $v falló." }
}
