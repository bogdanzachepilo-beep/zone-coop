#requires -Version 7.0
param([Parameter(Mandatory)][string]$StarterZip,[Parameter(Mandatory)][string]$OutputExe)
$ErrorActionPreference='Stop'
$zip=(Resolve-Path -LiteralPath $StarterZip).Path
$output=[IO.Path]::GetFullPath($OutputExe)
$project=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$scratch=Join-Path ([IO.Path]::GetDirectoryName($output)) 'setup-build'
[IO.Directory]::CreateDirectory($scratch)|Out-Null
$rsa=[Security.Cryptography.RSA]::Create()
try{
 $rsa.ImportFromPem([IO.File]::ReadAllText((Join-Path $project 'channel-public.pem')))
 $p=$rsa.ExportParameters($false)
 $public='<RSAKeyValue><Modulus>'+[Convert]::ToBase64String($p.Modulus)+'</Modulus><Exponent>'+[Convert]::ToBase64String($p.Exponent)+'</Exponent></RSAKeyValue>'
 [IO.File]::WriteAllText((Join-Path $scratch 'public.xml'),$public)
}finally{$rsa.Dispose()}
[IO.File]::WriteAllText((Join-Path $scratch 'payload.sha256'),(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant())
$version=[string]([xml](Get-Content -LiteralPath (Join-Path $project 'src\ZoneCoop.App\ZoneCoop.App.csproj') -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid launcher version'}
[IO.File]::WriteAllText((Join-Path $scratch 'SetupVersion.cs'),('[assembly: System.Reflection.AssemblyVersion("'+$version+'.0")][assembly: System.Reflection.AssemblyFileVersion("'+$version+'.0")]'))
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try{$entry=$archive.GetEntry('Zone-Coop/bundled/channel.json');if(-not$entry){throw 'Missing signed channel'};$reader=[IO.StreamReader]::new($entry.Open());try{$channel=$reader.ReadToEnd()|ConvertFrom-Json}finally{$reader.Dispose()}}finally{$archive.Dispose()}
[IO.File]::WriteAllText((Join-Path $scratch 'game-version.txt'),[string]$channel.gameVersion)
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(-not(Test-Path -LiteralPath $compiler)){throw 'Windows .NET Framework compiler is unavailable'}
$arguments=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',('/out:'+$output),('/win32icon:'+(Join-Path $project 'src\ZoneCoop.App\Assets\zone-coop.ico')),'/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll','/reference:System.Web.Extensions.dll',('/resource:'+$zip+',ZoneCoop.payload.zip'),('/resource:'+(Join-Path $scratch 'payload.sha256')+',ZoneCoop.payload.sha256'),('/resource:'+(Join-Path $scratch 'public.xml')+',ZoneCoop.public.xml'),('/resource:'+(Join-Path $scratch 'game-version.txt')+',ZoneCoop.game-version'),('/resource:'+(Join-Path $project 'src\ZoneCoop.App\Assets\zone-background.png')+',ZoneCoop.background.png'),('/resource:'+(Join-Path $project 'src\ZoneCoop.App\Assets\zone-coop.ico')+',ZoneCoop.app.ico'),(Join-Path $scratch 'SetupVersion.cs'),(Join-Path $PSScriptRoot 'setup\ZoneCoopSetup.cs'))
& $compiler @arguments
if($LASTEXITCODE -ne 0){throw 'Setup compilation failed'}
Write-Output ('Prepared offline installer: '+$output)
