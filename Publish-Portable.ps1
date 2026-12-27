# Run from PowerShell. Both outputs are self-contained Windows x64 applications.
param([ValidateSet("Debug","Release")][string]$Configuration = "Debug")
$ErrorActionPreference = "Stop"
foreach ($name in "LogicMCP.WinForms", "LogicMCP.Server") {
    $project = Join-Path $PSScriptRoot "$name\$name.csproj"
    dotnet publish $project -c $Configuration -r win-x64 --self-contained true -p:PublishProfile=Portable -p:DebugType=embedded -m:1
    if ($LASTEXITCODE -ne 0) { throw "Publishing $name failed." }
    $folder = Join-Path $PSScriptRoot "Portable\$Configuration\$name"
    $items = @(Get-ChildItem -LiteralPath $folder -Force)
    if ($items.Count -ne 1 -or $items[0].Name -ne "$name.exe") {
        throw "Expected only $name.exe in $folder. Inspect the contents before distributing."
    }
    Write-Host ("{0} ({1:N1} MiB)" -f $items[0].FullName, ($items[0].Length / 1MB))
}
