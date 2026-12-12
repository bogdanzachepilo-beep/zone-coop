#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameDir,[Parameter(Mandatory)][string]$OutputDir,[string]$Version='0.5.11',[string]$Server='159.224.186.228:27961')
$ErrorActionPreference='Stop'
$project=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$game=(Resolve-Path -LiteralPath $GameDir).Path
$output=[IO.Path]::GetFullPath($OutputDir)
[IO.Directory]::CreateDirectory($output)|Out-Null
& dotnet run --project (Join-Path $PSScriptRoot 'ContentSnapshot') -c Release -- $game $Version $Server (Join-Path $output 'content.json')
if($LASTEXITCODE -ne 0){throw 'Content snapshot failed'}
$workspace=(Resolve-Path -LiteralPath (Join-Path $project '..\..')).Path
Copy-Item -LiteralPath (Join-Path $workspace 'work\zone-install-runtime\online\fsgame-template.ltx') -Destination $output -Force
$repair=Join-Path $output 'repairs\gamedata\scripts'
[IO.Directory]::CreateDirectory($repair)|Out-Null
Copy-Item -LiteralPath (Join-Path $game 'gamedata\scripts\trader_autoinject.script') -Destination $repair -Force
[IO.File]::WriteAllText((Join-Path $output 'NOTICES.txt'),'The server content list contains file names, sizes and normalized text SHA-256 values, without game archives, textures or sounds. trader_autoinject.script is the original compatible shared trader helper from the existing GAMMA / Mags Redux distribution; it is also distributed in the existing Mags Reloaded 1.05 runtime. Underlying games and mods retain their authorship and component notices.')
$files=@('content.json','fsgame-template.ltx','NOTICES.txt','repairs')|ForEach-Object {Join-Path $output $_}
Compress-Archive -LiteralPath $files -DestinationPath (Join-Path $output 'zone-coop-content.zip') -Force
Write-Output ('Prepared server content reference: '+(Join-Path $output 'zone-coop-content.zip'))
