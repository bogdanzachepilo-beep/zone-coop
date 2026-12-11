#requires -Version 7.0
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot=Join-Path $project ('tests\self-update-output\'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($testRoot)|Out-Null
Push-Location $project
try{
    foreach($version in @('0.1.0','0.1.1')){
        dotnet publish tests\ZoneCoop.UpdateFixture\ZoneCoop.UpdateFixture.csproj -c Release -p:Version=$version -o (Join-Path $testRoot $version) --nologo *> (Join-Path $testRoot ('build-'+$version+'.log'))
        if($LASTEXITCODE -ne 0){throw ('Fixture build failed: '+$version)}
    }
    $source=Join-Path $testRoot '0.1.1\ZoneCoop.UpdateFixture.exe'
    $target=Join-Path $testRoot '0.1.0\ZoneCoop.UpdateFixture.exe'
    $original=(Get-FileHash -LiteralPath $target).Hash
    $expected=(Get-FileHash -LiteralPath $source).Hash
    $env:ZONE_COOP_UPDATE_TEST_ROOT=$testRoot
    $rsa=[Security.Cryptography.RSA]::Create(2048)
    try{
        [IO.File]::WriteAllText((Join-Path $testRoot 'public.pem'),$rsa.ExportSubjectPublicKeyInfoPem())
        $artifact=[ordered]@{url='https://example.test/fixture.exe';sha256=$expected;bytes=(Get-Item -LiteralPath $source).Length;version='0.1.1'}
        $channel=[ordered]@{schema=1;product='zone-coop';gameVersion='0.5.10';minimumLauncherVersion='0.1.0';server='127.0.0.1:27961';package=$artifact;launcher=$artifact}
        $bytes=[Text.UTF8Encoding]::new($false).GetBytes(($channel|ConvertTo-Json -Depth 5))
        [IO.File]::WriteAllBytes((Join-Path $testRoot 'channel.json'),$bytes)
        $signature=$rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        [IO.File]::WriteAllText((Join-Path $testRoot 'channel.sig'),[Convert]::ToBase64String($signature))
    }finally{$rsa.Dispose()}
    $info=[Diagnostics.ProcessStartInfo]::new($target);$info.UseShellExecute=$false;$info.CreateNoWindow=$true
    foreach($argument in @('--start-test',$testRoot,$source)){$info.ArgumentList.Add($argument)}
    $process=[Diagnostics.Process]::Start($info)
    if(-not $process.WaitForExit(25000) -or $process.ExitCode -ne 0){throw 'Old launcher did not complete handoff'}
    $deadline=[DateTime]::UtcNow.AddSeconds(20)
    while(-not(Test-Path -LiteralPath (Join-Path $testRoot 'completed')) -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Milliseconds 100}
    if(Test-Path -LiteralPath (Join-Path $testRoot 'failure.log')){throw ([IO.File]::ReadAllText((Join-Path $testRoot 'failure.log')))}
    if(-not(Test-Path -LiteralPath (Join-Path $testRoot 'completed'))){throw 'New launcher was not restarted'}
    if([IO.File]::ReadAllText((Join-Path $testRoot 'completed')) -ne '0.1.1'){throw 'Wrong version restarted'}
    if((Get-FileHash -LiteralPath $target).Hash -ne $expected){throw 'Target was not replaced'}
    $backup=Get-ChildItem -LiteralPath (Join-Path $testRoot 'self-updates') -Filter ZoneCoop.previous.exe -Recurse
    if(@($backup).Count -ne 1 -or (Get-FileHash -LiteralPath $backup.FullName).Hash -ne $original){throw 'Backup does not preserve the original launcher'}
    Write-Output 'PASS production self-update: signed validation, helper handshake, parent exit, backup, replacement, restart0.1.1'
    Write-Output ('Evidence: '+$testRoot)
}finally{Remove-Item Env:\ZONE_COOP_UPDATE_TEST_ROOT -ErrorAction SilentlyContinue;Pop-Location}
