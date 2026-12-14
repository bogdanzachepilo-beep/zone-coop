"""Publish exact locally verified, already signed public artifacts; no signing key."""
from pathlib import Path
import base64,hashlib,http.client,json,os,re,shutil,subprocess,tempfile,time,urllib.error,urllib.parse,urllib.request,zipfile
HERE=Path(__file__).resolve().parent
M=json.loads((HERE/'transfer.json').read_text())
REPO='bogdanzachepilo-beep/zone-coop'
TAG='coop-0.5.16-launcher-0.2.3'
assert M['repository']==REPO and M['tag']==TAG and M['baseTag']=='coop-0.5.15-launcher-0.2.3'
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def checked(path,record):
    assert path.stat().st_size==record['bytes']and sha(path)==record['sha256'],f'Artifact verification failed: {path.name}'
def git(folder,*args):subprocess.run(['git','-c','core.autocrlf=false',*args],cwd=folder,check=True,stdout=subprocess.DEVNULL)
def download(old,target):
    if os.environ.get('ZONE_RELEASE_BASE'):
        shutil.copy2(Path(os.environ['ZONE_RELEASE_BASE'])/old['source'],target);checked(target,old);return
    url=f'https://github.com/{REPO}/releases/download/{M["baseTag"]}/{old["source"]}'
    for attempt in range(3):
        try:
            req=urllib.request.Request(url,headers={'User-Agent':'ZoneCoop-release-verifier'})
            with urllib.request.urlopen(req,timeout=90)as src,target.open('wb')as dst:shutil.copyfileobj(src,dst)
            checked(target,old);return
        except Exception:
            if attempt==2:raise
            time.sleep(2)
def reconstruct(folder):
    folder.mkdir(parents=True,exist_ok=True)
    assert len(M['base'])==len(M['assets'])==6
    for old in M['base']:
        assert re.fullmatch(r'[A-Za-z0-9_.-]+',old['name'])and re.fullmatch(r'[A-Za-z0-9_.-]+',old['source'])
        target=folder/old['name']
        download(old,target)
        print('Verified public baseline:',old['source'],flush=True)
    patch=folder.parent/'zone-release.patch'
    assert all(re.fullmatch(r'\d{4}\.patch',p)for p in M['patch']['parts'])
    patch.write_bytes(b''.join((HERE/'chunks'/part).read_bytes()for part in M['patch']['parts']))
    checked(patch,M['patch'])
    git(folder,'init','-b','transfer');git(folder,'add','--all')
    git(folder,'-c','user.name=Zone Coop release transfer','-c','user.email=release@users.noreply.github.com','commit','-m','Verified public baseline')
    git(folder,'apply','--check',str(patch));git(folder,'apply','--binary',str(patch))
    for asset in M['assets']:checked(folder/asset['name'],asset)
    verify_channel(folder)
    print('PASS exact reconstruction: six signed artifacts and valid RSA signature',flush=True)
def signed(data,signature):
    sig=base64.b64decode(signature.strip(),validate=True)
    n=int(M['trust']['modulus'],16);e=int(M['trust']['exponent'],16);k=(n.bit_length()+7)//8
    assert len(sig)==k
    tail=bytes.fromhex('3031300d060960864801650304020105000420')+hashlib.sha256(data).digest()
    expected=b'\0\1'+b'\xff'*(k-len(tail)-3)+b'\0'+tail
    assert pow(int.from_bytes(sig,'big'),e,n).to_bytes(k,'big')==expected,'Channel signature invalid'
    channel=json.loads(data)
    assert channel['gameVersion']=='0.5.16'and channel['minimumLauncherVersion']=='0.2.3'
    return channel
def verify_channel(folder):
    channel=signed((folder/'channel.json').read_bytes(),(folder/'channel.sig').read_bytes())
    assert channel['gameVersion']=='0.5.16'and channel['launcher']['version']=='0.2.3'and channel['minimumLauncherVersion']=='0.2.3'
    for name in('package','launcher','content','installation'):
        asset=channel[name];url=urllib.parse.urlparse(asset['url'])
        assert asset['url'].startswith(f'https://github.com/{REPO}/releases/download/{TAG}/')
        file=folder/Path(url.path).name;checked(file,asset)
    with zipfile.ZipFile(folder/'zone-coop-pack.zip')as z:
        manifest=json.loads(z.read('manifest.json'));assert manifest['version']=='0.5.16'and len(manifest['files'])==82
        for record in manifest['files']:assert hashlib.sha256(z.read(record['file'])).hexdigest()==record['sha256']
def build_wrappers(folder):
    extras=[]
    for old in M['wrapperBase']:
        name=old['name'];baseline=folder.parent/('old-'+name);download(old,baseline)
        with zipfile.ZipFile(baseline)as zold,zipfile.ZipFile(folder/name,'w',zipfile.ZIP_DEFLATED,compresslevel=6)as znew:
            for entry in M['wrappers'][name]:
                assert not any(p in('..','.')for p in entry['name'].split('/'))
                if entry['source']=='baseline':data=zold.read(entry['name'])
                elif entry['source']=='artifact':data=(folder/entry['artifact']).read_bytes()
                else:data=base64.b64decode(entry['data'],validate=True)
                assert len(data)==entry['bytes']and hashlib.sha256(data).hexdigest()==entry['sha256']
                info=zipfile.ZipInfo(entry['name'],tuple(entry['date']));info.external_attr=entry['attributes'];info.compress_type=zipfile.ZIP_DEFLATED
                znew.writestr(info,data)
        with zipfile.ZipFile(folder/name)as z:
            assert z.testzip()is None and set(z.namelist())=={e['name']for e in M['wrappers'][name]}
            for entry in M['wrappers'][name]:assert hashlib.sha256(z.read(entry['name'])).hexdigest()==entry['sha256']
            prefix='Zone-Coop/bundled/'
            signed(z.read(prefix+'channel.json'),z.read(prefix+'channel.sig'))
        extras.append(dict(name=name,bytes=(folder/name).stat().st_size,sha256=sha(folder/name)))
        print('PASS verified wrapper contents and embedded signature:',name,flush=True)
    project=Path(os.environ.get('ZONE_RELEASE_PROJECT',str(HERE.parents[1])))
    setup=folder/'ZoneCoopSetup.exe'
    subprocess.run(['pwsh','-NoProfile','-File',str(project/'tools/build-setup.ps1'),'-StarterZip',str(folder/'Zone-Coop-Offline.zip'),'-OutputExe',str(setup)],check=True)
    proof=folder.parent/'setup-verification'
    subprocess.run([str(setup),'--verify',str(proof)],check=True)
    result=json.loads((proof/'setup-result.json').read_text())
    assert result['version']=='0.2.3'and result['game']=='0.5.16'and result['signature']=='valid'and result['rollbackPassed']and result['noNetwork']
    extras.append(dict(name=setup.name,bytes=setup.stat().st_size,sha256=sha(setup)))
    print('PASS built installer: offline install, signature and rollback verified',flush=True)
    source=folder/'Zone-Coop-Launcher-0.2.3-source.zip'
    with zipfile.ZipFile(source,'w',zipfile.ZIP_DEFLATED,compresslevel=6)as z:
        for name in('.gitignore','global.json','README.md','channel-public.pem','THIRD-PARTY-NOTICES.txt'):
            z.write(project/name,name)
        for directory in('src','tools','tests','notices','installer'):
            for p in sorted((project/directory).rglob('*')):
                if not p.is_file()or any(n in('bin','obj','scratch','self-update-output','__pycache__')or n.startswith('ui-')for n in p.relative_to(project).parts):continue
                if p.suffix not in('.cs','.csproj','.ps1','.md','.txt','.png','.ico','.py','.json'):continue
                if p.name=='publish-release.ps1':continue
                z.write(p,p.relative_to(project).as_posix())
    with zipfile.ZipFile(source)as z:
        assert not any('publish-release.ps1'in n or n.endswith('.key')or'channel-private'in n for n in z.namelist())
        assert b'<Version>0.2.3</Version>'in z.read('src/ZoneCoop.App/ZoneCoop.App.csproj')
    extras.append(dict(name=source.name,bytes=source.stat().st_size,sha256=sha(source)))
    print('PASS public launcher source archive excludes operational signing helper',flush=True)
    return M['assets']+extras
def api(method,path,body=None):
    token=os.environ['GH_TOKEN']
    assert path.startswith(f'/repos/{REPO}/')
    headers={'User-Agent':'ZoneCoop-release-verifier','Accept':'application/vnd.github+json','Authorization':'Bearer '+token,'X-GitHub-Api-Version':'2022-11-28'}
    payload=json.dumps(body).encode()if body is not None else None
    if payload is not None:headers['Content-Type']='application/json'
    conn=http.client.HTTPSConnection('api.github.com',timeout=90)
    try:
        conn.request(method,path,payload,headers);response=conn.getresponse();raw=response.read()
        if response.status==404:return None
        if response.status>=300:raise RuntimeError(f'GitHub {method} failed: HTTP {response.status}')
        return json.loads(raw)if raw else{}
    finally:conn.close()
def matches(remote,expected):return remote['name']==expected['name']and remote['size']==expected['bytes']and remote.get('digest','').lower()=='sha256:'+expected['sha256']
def publish(folder,assets):
    release=api('GET',f'/repos/{REPO}/releases/tags/{TAG}')
    if release is None:
        release=api('POST',f'/repos/{REPO}/releases',dict(tag_name=TAG,target_commitish=os.environ['GITHUB_SHA'],name='Zone Coop · 0.5.16 / 0.2.3 — крафт замка та сховище верстака',body=(HERE/'notes.md').read_text(encoding='utf-8'),draft=True,prerelease=False))
    assert release and release['tag_name']==TAG
    rid=release['id'];existing={a['name']:a for a in release['assets']}
    for asset in assets:
        if asset['name']in existing:
            assert matches(existing[asset['name']],asset),'Existing release asset differs; refusing overwrite'
            continue
        assert release['draft'],'Published releases are immutable'
        target=f'/repos/{REPO}/releases/{rid}/assets?name='+urllib.parse.quote(asset['name'])
        conn=http.client.HTTPSConnection('uploads.github.com',timeout=180)
        try:
            data=(folder/asset['name']).read_bytes()
            conn.request('POST',target,data,{'User-Agent':'ZoneCoop-release-verifier','Authorization':'Bearer '+os.environ['GH_TOKEN'],'Accept':'application/vnd.github+json','Content-Type':'application/octet-stream','Content-Length':str(len(data))})
            response=conn.getresponse();raw=response.read()
            if response.status!=201:raise RuntimeError(f'Upload failed: {asset["name"]}, HTTP {response.status}')
            assert matches(json.loads(raw),asset),'Uploaded digest differs'
        finally:conn.close()
        print('Verified uploaded asset:',asset['name'],flush=True)
    release=api('GET',f'/repos/{REPO}/releases/{rid}')
    assert len(release['assets'])==10
    remote={a['name']:a for a in release['assets']}
    assert all(matches(remote[a['name']],a)for a in assets)
    if release['draft']:
        release=api('PATCH',f'/repos/{REPO}/releases/{rid}',dict(draft=False,prerelease=False,make_latest='true'))
    latest=api('GET',f'/repos/{REPO}/releases/latest')
    assert latest['tag_name']==TAG and not latest['draft']and not latest['prerelease']
    print('PUBLICATION_ASSETS='+json.dumps(assets,separators=(',',':')),flush=True)
    print('PASS published latest:',release['html_url'],flush=True)
if __name__=='__main__':
    if os.environ.get('ZONE_RELEASE_LOCAL_VERIFY'):
        verify_channel(Path(os.environ['ZONE_RELEASE_LOCAL_VERIFY']));print('PASS public-key and signed artifact verification')
    elif os.environ.get('ZONE_RELEASE_LOCAL_BUILD'):
        folder=Path(os.environ['ZONE_RELEASE_LOCAL_BUILD']);folder.mkdir(parents=True,exist_ok=True)
        for a in M['assets']:shutil.copy2(Path(os.environ['ZONE_RELEASE_TARGET'])/a['name'],folder/a['name'])
        result=build_wrappers(folder);(folder.parent/'local-build-assets.json').write_text(json.dumps(result,indent=2))
    else:
        assert os.environ.get('GITHUB_REPOSITORY')==REPO
        assert os.environ.get('GITHUB_REF')=='refs/heads/main','Publish only from main'
        folder=Path(tempfile.mkdtemp(prefix='zone-release-',dir=os.environ.get('RUNNER_TEMP')))/'assets'
        reconstruct(folder);assets=build_wrappers(folder);publish(folder,assets)
