#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PackDir,
    [Parameter(Mandatory=$true)][string]$LauncherExe,
    [string]$InstallationZip,
    [string]$Repository='bogdanzachepilo-beep/zone-coop',
    [string]$KeyFile=(Join-Path $PSScriptRoot '..\..\zone-coop-signing\channel-private.pem'),
    [string]$OutputDir=(Join-Path $PSScriptRoot '..\..\..\outputs\Zone-Coop-Release'),
    [string]$Server='159.224.186.228:27961'
)
$ErrorActionPreference='Stop'
if($Repository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$'){throw 'Use GitHub owner/repository'}
$pack=(Resolve-Path -LiteralPath $PackDir).Path
$exe=(Resolve-Path -LiteralPath $LauncherExe).Path
$manifest=Get-Content -LiteralPath (Join-Path $pack 'manifest.json') -Raw|ConvertFrom-Json
$version=[string]$manifest.version
if($version -notmatch '^\d+\.\d+\.\d+$' -or $manifest.base -ne 'b73'){throw 'Unsupported game package'}
$archive=Join-Path $pack ('RayLink-Coop-Pack-MO2-b73-'+$version+'.zip')
if(-not(Test-Path -LiteralPath $archive)){throw 'Build the reviewed game package first'}
foreach($file in $manifest.files){if((Get-FileHash -LiteralPath (Join-Path $pack $file.file)).Hash -ine $file.sha256){throw 'Game payload hash mismatch'}}
# Refuse an archive built before the current reviewed source/manifest.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipCheck=[IO.Compression.ZipFile]::OpenRead($archive)
try{
    foreach($file in $manifest.files){
        $entry=$zipCheck.GetEntry($file.file)
        if(-not $entry){throw ('Game archive missing reviewed file: '+$file.file)}
        $stream=$entry.Open()
        try{$hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}finally{$stream.Dispose()}
        if($hash -ine $file.sha256){throw ('Game archive is stale: '+$file.file)}
    }
}finally{$zipCheck.Dispose()}
$launcherVersion=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion.Split('+')[0]
if($launcherVersion -notmatch '^\d+\.\d+\.\d+$'){throw 'Launcher has no valid version'}
$tag='coop-'+$version+'-launcher-'+$launcherVersion
$releaseDir=Join-Path ([IO.Path]::GetFullPath($OutputDir)) $tag
$starter=Join-Path $releaseDir 'Zone-Coop'
[IO.Directory]::CreateDirectory((Join-Path $starter 'bundled'))|Out-Null
Copy-Item -LiteralPath $archive -Destination (Join-Path $releaseDir 'zone-coop-pack.zip') -Force
Copy-Item -LiteralPath $exe -Destination (Join-Path $releaseDir 'ZoneCoop.exe') -Force
Copy-Item -LiteralPath $exe -Destination (Join-Path $starter 'ZoneCoop.exe') -Force
Copy-Item -LiteralPath $archive -Destination (Join-Path $starter 'bundled\zone-coop-pack.zip') -Force
$base='https://github.com/'+$Repository+'/releases/download/'+$tag+'/'
$config=[ordered]@{productName='Zone Coop';feedUrl='https://github.com/'+$Repository+'/releases/latest/download/channel.json';repository=$Repository}
$notes=@(('Пакет '+$version+' для нашого сервера.'),'Окремий прогрес і камери фракцій.','Моди та рушій оновлюються разом.')
$gameArtifact=[ordered]@{url=$base+'zone-coop-pack.zip';sha256=(Get-FileHash -LiteralPath $archive).Hash.ToLowerInvariant();bytes=(Get-Item -LiteralPath $archive).Length}
$launcherArtifact=[ordered]@{url=$base+'ZoneCoop.exe';sha256=(Get-FileHash -LiteralPath $exe).Hash.ToLowerInvariant();bytes=(Get-Item -LiteralPath $exe).Length;version=$launcherVersion}
$online=[ordered]@{schema=1;product='zone-coop';gameVersion=$version;minimumLauncherVersion='0.1.0';server=$Server;notes=$notes;package=$gameArtifact;launcher=$launcherArtifact}
$offline=[ordered]@{schema=1;product='zone-coop';gameVersion=$version;minimumLauncherVersion='0.1.0';server=$Server;notes=$notes;package=[ordered]@{url='zone-coop-pack.zip';sha256=$gameArtifact.sha256;bytes=$gameArtifact.bytes}}
if($InstallationZip){
    $bootstrap=(Resolve-Path -LiteralPath $InstallationZip).Path
    Copy-Item -LiteralPath $bootstrap -Destination (Join-Path $releaseDir 'zone-coop-installation.zip') -Force
    Copy-Item -LiteralPath $bootstrap -Destination (Join-Path $starter 'bundled\zone-coop-installation.zip') -Force
    $hash=(Get-FileHash -LiteralPath $bootstrap).Hash.ToLowerInvariant();$length=(Get-Item -LiteralPath $bootstrap).Length
    $online.minimumLauncherVersion=$offline.minimumLauncherVersion='0.2.0'
    $online.installation=[ordered]@{url=$base+'zone-coop-installation.zip';sha256=$hash;bytes=$length}
    $offline.installation=[ordered]@{url='zone-coop-installation.zip';sha256=$hash;bytes=$length}
}
$rsa=[Security.Cryptography.RSA]::Create()
try{
    $rsa.ImportFromPem([IO.File]::ReadAllText([IO.Path]::GetFullPath($KeyFile)))
    foreach($item in @(@{folder=$releaseDir;body=$online},@{folder=(Join-Path $starter 'bundled');body=$offline})){
        $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($item.body|ConvertTo-Json -Depth 6))
        [IO.File]::WriteAllBytes((Join-Path $item.folder 'channel.json'),$bytes)
        $signature=$rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        [IO.File]::WriteAllText((Join-Path $item.folder 'channel.sig'),[Convert]::ToBase64String($signature),[Text.UTF8Encoding]::new($false))
    }
}finally{$rsa.Dispose()}
[IO.File]::WriteAllText((Join-Path $starter 'launcher-config.json'),($config|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\THIRD-PARTY-NOTICES.txt') -Destination $starter -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\notices') -Destination $starter -Recurse -Force
$readme=@"
ZONE COOP — лаунчер $launcherVersion, пакет $version

1. Розпакуйте всю папку Zone-Coop у своє зручне місце.
2. Запустіть ZoneCoop.exe. Один раз оберіть готову GAMMA
   з bin, gamedata і fsgame_a.ltx. У «Профілі» оберіть чинного персонажа
   або створіть свій профіль Zone Coop. Новий профіль — новий персонаж.
3. Натисніть «Встановити / оновити», якщо пакет відрізняється, а потім «Грати».
   GAMMA та MO2 під час встановлення мають бути закриті.
4. Лаунчер перевіряє GitHub і оновлює себе при запуску. У вкладці
   «Завантаження» можна перевірити стан і вручну оновити пакет гри.
5. «Грати» вмикається, коли сервер відповідає. Перевірка кожні 15 секунд.
6. Кнопка «Створити ярлик» створює ярлик на робочому столі.
   У налаштуваннях можна очистити старі файли оновлень.

Сервер: $Server
Наявні ключі персонажів і серверні речі зберігаються.
Нові профілі створюються окремо в LocalAppData\ZoneCoopLauncher\profiles.
Адмінський сценарій задається тільки локально у налаштуваннях.
Не передавайте іншим свій профіль або ключі.

Повне встановлення: «Завантаження» → «Встановити GAMMA».
Оберіть порожню папку з достатнім вільним місцем. Інший лаунчер
для встановлення та гри не потрібний.
"@
[IO.File]::WriteAllText((Join-Path $starter 'START-HERE-UA.txt'),$readme,[Text.UTF8Encoding]::new($false))
$zip=Join-Path $releaseDir ('Zone-Coop-Launcher-'+$launcherVersion+'-pack-'+$version+'.zip')
Compress-Archive -LiteralPath $starter -DestinationPath $zip -Force
$projectRoot=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$sourcePaths=@('.gitignore','global.json','README.md','channel-public.pem','THIRD-PARTY-NOTICES.txt')
foreach($directory in @('src','tools','tests','notices','installer')){
    $sourcePaths+=@(Get-ChildItem -LiteralPath (Join-Path $projectRoot $directory) -File -Recurse | Where-Object {$_.FullName -notmatch '\\(bin|obj|scratch|self-update-output|ui-[^\\]+|__pycache__)\\' -and $_.Name -notmatch '^ui-' -and $_.Extension -in @('.cs','.csproj','.ps1','.md','.txt','.png','.ico','.py','.json')} | ForEach-Object {[IO.Path]::GetRelativePath($projectRoot,$_.FullName)})
}
$sourceZip=Join-Path $releaseDir ('Zone-Coop-Launcher-'+$launcherVersion+'-source.zip')
$sourceStream=[IO.File]::Create($sourceZip)
try{
    $sourceArchive=[IO.Compression.ZipArchive]::new($sourceStream,[IO.Compression.ZipArchiveMode]::Create,$true)
    try{
        foreach($relative in ($sourcePaths|Sort-Object -Unique)){
            if($relative -match '(?i)(channel-private|operator\.key|coop_player\.key)'){throw 'Private file rejected from public source archive'}
            $entry=$sourceArchive.CreateEntry($relative.Replace('\','/'),[IO.Compression.CompressionLevel]::Optimal)
            $inputFile=[IO.File]::OpenRead((Join-Path $projectRoot $relative)); $entryStream=$entry.Open()
            try{$inputFile.CopyTo($entryStream)}finally{$entryStream.Dispose();$inputFile.Dispose()}
        }
    }finally{$sourceArchive.Dispose()}
}finally{$sourceStream.Dispose()}
$instructions=@"
Оновлення на GitHub: $Repository
Створіть release з тегом $tag, не позначайте prerelease.
Додайте channel.json, channel.sig, zone-coop-pack.zip, ZoneCoop.exe
та Zone-Coop-Launcher-$launcherVersion-pack-$version.zip з цієї папки.
Додайте також Zone-Coop-Launcher-$launcherVersion-source.zip із вихідним кодом.
Зробіть його latest лише після перевірки пакета та узгодження сервера.
Ключ підпису НЕ завантажувати. Його приватна резервна копія потрібна
для всіх майбутніх оновлень цього лаунчера.
"@
[IO.File]::WriteAllText((Join-Path $releaseDir 'PUBLISH-UA.txt'),$instructions,[Text.UTF8Encoding]::new($false))
Write-Output "Prepared release assets: $releaseDir"
Write-Output "Friends starter: $zip"
Write-Output 'Nothing uploaded to GitHub; no game/server files changed.'
