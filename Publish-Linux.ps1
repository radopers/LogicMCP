# Self-contained Ubuntu x64 build. PowerShell 7, .NET SDK and tar are required.
$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "LogicMCP.Server/LogicMCP.Server.csproj"
$folder = Join-Path $PSScriptRoot "Portable/Release/linux-x64"
$archive = Join-Path $PSScriptRoot "Portable/Release/LogicMCP-Server-linux-x64.tar.gz"
dotnet publish $project -c Release -r linux-x64 --self-contained true -p:DebugType=embedded -m:1 -o $folder
if ($LASTEXITCODE -ne 0) { throw "Linux publish failed." }
if (!(Test-Path (Join-Path $folder "LogicMCP.Server"))) { throw "Missing Linux executable." }
# Keep the publish directory exclusively for build output. Store credentials elsewhere.
tar -czf $archive -C $folder .
if ($LASTEXITCODE -ne 0) { throw "Could not create archive." }
Get-FileHash -Algorithm SHA256 $archive | Format-List
