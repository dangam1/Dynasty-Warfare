param(
    [Parameter(Mandatory = $false)]
    [string]$WorldBoxDir = "",
    [string]$NmlDllPath = "",
    [string]$PublicizedAssemblyPath = ""
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "DynastyWarfare.csproj"

$arguments = @("build", $project, "-c", "Debug")
if ($WorldBoxDir) { $arguments += "-p:WorldBoxDir=$WorldBoxDir" }
if ($NmlDllPath) { $arguments += "-p:NmlDllPath=$NmlDllPath" }
if ($PublicizedAssemblyPath) { $arguments += "-p:PublicizedAssemblyPath=$PublicizedAssemblyPath" }

Write-Host "Building source project. This does not install a compiled DLL into the game."
& dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed. Check the missing reference path or compiler output above."
}
Write-Host "Compile check completed. NML source-mod discovery is a separate in-game test."
