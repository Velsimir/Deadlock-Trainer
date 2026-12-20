param(
    [string]$Repo = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$props = [xml](Get-Content (Join-Path $root "src\Directory.Build.props"))
$version = $props.Project.PropertyGroup.Version
$updateRepo = if ($Repo -ne "") { $Repo } else { "$($props.Project.PropertyGroup.UpdateRepo.InnerText)".Trim() }
$dist = Join-Path $root "dist"
$stage = Join-Path $dist "stage"
$zip = Join-Path $dist "DeadlockTrainer-$version.zip"

if (Test-Path $stage) { Remove-Item -Recurse -Force -Confirm:$false $stage }
New-Item -ItemType Directory -Force (Join-Path $stage "plugin") | Out-Null

$repoArgs = @()
if ($Repo -ne "") { $repoArgs = @("-p:UpdateRepo=$Repo") }

dotnet publish (Join-Path $root "src\DeadlockTrainer.Launcher\DeadlockTrainer.Launcher.csproj") -c Release -r win-x64 --self-contained false -p:DebugType=none -o $stage -nologo -v q @repoArgs
if ($LASTEXITCODE -ne 0) { throw "Лаунчер не собрался." }

dotnet build (Join-Path $root "src\DeadlockTrainer\DeadlockTrainer.csproj") -c Release -p:NoDeploy=true -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Плагин не собрался." }

Copy-Item (Join-Path $root "src\DeadlockTrainer\bin\Release\net10.0\DeadlockTrainer.dll") (Join-Path $stage "plugin")
Copy-Item (Join-Path $root "tools\release\README.txt") (Join-Path $stage "README.txt")

if (Test-Path $zip) { Remove-Item -Force -Confirm:$false $zip }
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem -Path $stage -Recurse -File) {
        $name = $file.FullName.Substring($stage.Length + 1).Replace("\", "/")
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $name, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $archive.Dispose()
}
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()

Write-Output "Версия:  $version"
Write-Output "Архив:   $zip"
Write-Output "SHA-256: $hash"
if ($updateRepo -eq "") { Write-Output "Репозиторий обновлений не задан: лаунчер из этого архива обновления искать не будет." }
else { Write-Output "Обновления: github.com/$updateRepo, тег релиза должен быть v$version" }
