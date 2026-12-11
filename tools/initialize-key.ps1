#requires -Version 7.0
[CmdletBinding()]
param([string]$KeyFile=(Join-Path $PSScriptRoot '..\..\zone-coop-signing\channel-private.pem'))
$ErrorActionPreference='Stop'
$keyPath=[IO.Path]::GetFullPath($KeyFile)
$project=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
[IO.Directory]::CreateDirectory((Split-Path -Parent $keyPath))|Out-Null
[IO.File]::WriteAllText((Join-Path (Split-Path -Parent $keyPath) '.gitignore'),"*`n",[Text.UTF8Encoding]::new($false))
$rsa=[Security.Cryptography.RSA]::Create(3072)
try{
    if(Test-Path -LiteralPath $keyPath){$rsa.ImportFromPem([IO.File]::ReadAllText($keyPath))}
    else{[IO.File]::WriteAllText($keyPath,$rsa.ExportRSAPrivateKeyPem(),[Text.UTF8Encoding]::new($false))}
    $public=$rsa.ExportSubjectPublicKeyInfoPem()
    $publicPath=Join-Path $project 'channel-public.pem'
    if((Test-Path -LiteralPath $publicPath) -and [IO.File]::ReadAllText($publicPath).Trim() -cne $public.Trim()){throw 'Signing key differs from the existing launcher identity. Refusing to replace it.'}
    [IO.File]::WriteAllText($publicPath,$public,[Text.UTF8Encoding]::new($false))
}finally{$rsa.Dispose()}
Write-Output 'Signing identity ready. Private key stays outside the launcher project and all public archives.'
