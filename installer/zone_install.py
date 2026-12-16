"""Zone Coop first installation, independent of any other launcher.

Only downloads data archives from the pinned GAMMA definition. Does not run mod
installers, FOMOD scripts, shell commands or downloaded setup executables.
Interrupted downloads remain in the selected installation's own cache.
"""
from __future__ import annotations
import argparse, hashlib, json, os, re, shutil, subprocess, sys, tempfile, time
from pathlib import Path, PureWindowsPath
from urllib.parse import urlparse, unquote
import requests
from bs4 import BeautifulSoup

HERE=Path(__file__).resolve().parent
GAMMA_VERSION="0.9.5.1"
GAMMA_DEFINITION=920
PINS={"Stalker_GAMMA":"d86732de2b2542f6007f56c8bdf63481d5ece0c9",
      "gamma_large_files_v2":"d83de0111c6060edfe7ae27e2102288ed0555aa2",
      "teivaz_anomaly_gunslinger":"d31ed61d91629329dec67c81706959ec8b2fd642"}
ANOMALY_SHA="e564d9110e673eacfa5604b0837f6e6208eae4cd46cd5682326ed59f931527ae"
MAX_ARCHIVE=32*1024**3
SOURCE_HASHES={"Stalker_GAMMA":"c9925bfb95d4d288f6905f35e0013a4f1faa93e85186cd57579ce02e9dbf6b38"}
SESSION=requests.Session();SESSION.headers['User-Agent']='ZoneCoop/0.2.5'
SESSION_TIMEOUT=(20,90)

def report(message,**data):
    print(json.dumps(dict(message=message,**data),ensure_ascii=False),flush=True)

def safe_parts(name):
    name=name.replace('\\','/')
    if not name or name.startswith('/') or PureWindowsPath(name).is_absolute():raise ValueError('Абсолютний шлях в архіві')
    parts=name.rstrip('/').split('/')
    for p in parts:
        if p in ('','.','..') or ':' in p or p.endswith((' ','.')) or any(ord(c)<32 for c in p):raise ValueError('Небезпечний шлях в архіві')
        if re.fullmatch(r'(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])',p.split('.')[0],re.I):raise ValueError('Зарезервоване ім’я файлу')
    return parts

def child(root,name):
    root=Path(os.path.abspath(root));p=root.joinpath(*safe_parts(name))
    for q in [root,p,*p.parents]:
        if q.is_symlink():raise ValueError('Папка містить посилання')
        if q.exists() and getattr(q.lstat(),'st_file_attributes',0)&0x400:raise ValueError('Папка містить junction/reparse point')
    if not p.resolve().is_relative_to(root):raise ValueError('Шлях виходить за папку встановлення')
    return p

def digest(path,algorithm='sha256'):
    h=hashlib.new(algorithm)
    with Path(path).open('rb') as f:
        for b in iter(lambda:f.read(4*1024**2),b''):h.update(b)
    return h.hexdigest()

def https(url):
    p=urlparse(url)
    if p.scheme!='https' or not p.netloc or p.username or p.password:raise ValueError('Завантаження потребує HTTPS')
    return url

def download(url,cache,name=None,expected=None,algorithm='sha256'):
    https(url);cache=Path(cache);cache.mkdir(parents=True,exist_ok=True)
    name=name or unquote(urlparse(url).path.rsplit('/',1)[-1]);safe_parts(name)
    if '/' in name or '\\' in name:raise ValueError('Некоректне ім’я архіву')
    final=child(cache,name);receipt=child(cache,name+'.receipt.json')
    if final.is_file():
        if expected and digest(final,algorithm).lower()==expected.lower():return final
        if not expected and receipt.is_file():
            rec=json.loads(receipt.read_text())
            if rec.get('url')==url and rec.get('sha256')==digest(final):return final
    part=child(cache,name+'.part');offset=part.stat().st_size if part.exists() else 0
    headers={'Range':f'bytes={offset}-'} if offset else {}
    with SESSION.get(url,stream=True,timeout=SESSION_TIMEOUT,headers=headers) as r:
        https(r.url);r.raise_for_status()
        resumed=r.status_code==206 and offset>0
        if resumed and not r.headers.get('Content-Range','').startswith(f'bytes {offset}-'):raise ValueError('Некоректне продовження завантаження')
        length=int(r.headers.get('Content-Length','0'))
        if length>MAX_ARCHIVE or offset>MAX_ARCHIVE:raise ValueError('Архів завеликий')
        total=offset+length if resumed else length;done=offset if resumed else 0;last=0
        with part.open('ab' if resumed else 'wb') as f:
            for block in r.iter_content(1024**2):
                if not block:continue
                done+=len(block)
                if done>MAX_ARCHIVE:raise ValueError('Архів завеликий')
                f.write(block)
                if time.monotonic()-last>1:
                    report('Завантаження: '+name,bytes=done,total=total);last=time.monotonic()
        if total and done!=total:raise ValueError('Неповний архів; натисніть продовжити')
    if expected and digest(part,algorithm).lower()!=expected.lower():
        part.unlink();raise ValueError('Контрольна сума архіву не збігається: '+name)
    sha=digest(part);os.replace(part,final)
    receipt.write_text(json.dumps(dict(url=url,sha256=sha)),encoding='utf8')
    return final

def seven(args):
    tool=HERE/'sevenzip/7z.exe'
    p=subprocess.run([str(tool),*map(str,args)],capture_output=True,encoding='utf8',errors='replace',creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
    if p.returncode!=0:raise ValueError('Не вдалося прочитати архів 7-Zip: '+p.stderr[-500:])
    return p.stdout

def extract(archive,to):
    to=Path(to);to.mkdir(parents=True,exist_ok=True)
    child(to,'zone-path-check')
    def check_links():
        for base,dirs,files in os.walk(to,followlinks=False):
            for name in dirs+files:
                p=Path(base)/name
                if p.is_symlink() or getattr(p.lstat(),'st_file_attributes',0)&0x400:raise ValueError('Посилання в папці розпакування')
    check_links()
    listing=seven(['l','-slt','-ba','-sccUTF-8',archive]);seen=set();total=0
    for block in re.split(r'\r?\n\r?\n',listing.strip()):
        row=dict(line.split(' = ',1) for line in block.splitlines() if ' = ' in line)
        if not row.get('Path'):continue
        name=row['Path'];safe_parts(name);key=name.replace('\\','/').lower().rstrip('/')
        if key in seen:raise ValueError('Архів містить дублікати шляхів')
        seen.add(key)
        if any('link' in k.lower() and v.strip() for k,v in row.items()) or 'L' in row.get('Attributes','').split(' ')[-1]:raise ValueError('Посилання в архіві заборонені')
        total+=int(row.get('Size','0') or 0)
        if total>300*1024**3 or len(seen)>1000000:raise ValueError('Розпакований архів завеликий')
    if not seen:raise ValueError('Порожній або нерозпізнаний архів')
    seven(['x','-y','-aoa','-sccUTF-8',f'-o{to}',archive])
    check_links()

def copy_data(source,target,hardlink=False):
    source=Path(source);target=Path(target)
    if not source.is_dir():return
    child(source,'zone-path-check');child(target,'zone-path-check')
    for base,dirs,files in os.walk(source,followlinks=False):
        for d in dirs:child(source,str((Path(base)/d).relative_to(source)))
        relative=Path(base).relative_to(source)
        destination=target if relative==Path('.') else child(target,str(relative))
        destination.mkdir(parents=True,exist_ok=True)
        for name in files:
            if name.lower().endswith('.mohidden'):continue
            src=Path(base)/name
            if src.is_symlink() or getattr(src.stat(),'st_file_attributes',0)&0x400:raise ValueError('Посилання в джерелі встановлення')
            dst=destination/name
            if dst.exists():dst.unlink() # never truncate a hardlinked original
            if hardlink and src.suffix.lower() in {'.dds','.ogg','.ogf','.omf','.db','.db0','.db1','.db2','.db3','.db4','.db5','.db6','.db7','.db8','.db9','.xdb'}:
                try:os.link(src,dst);continue
                except OSError:pass
            shutil.copy2(src,dst)

def github(repo,cache,tmp):
    rev=PINS[repo];archive=download(f'https://codeload.github.com/Grokitach/{repo}/zip/{rev}',cache,f'{repo}-{rev}.zip',SOURCE_HASHES.get(repo))
    dest=tmp/repo;extract(archive,dest);roots=list(dest.iterdir())
    if len(roots)!=1 or not roots[0].is_dir():raise ValueError('Некоректна структура репозиторію')
    return roots[0]

def moddb_url(start):
    r=SESSION.get(https(start),timeout=SESSION_TIMEOUT);r.raise_for_status()
    ident=start.rstrip('/').split('/')[-1]
    match=re.search(r'/(?:addons|downloads)/mirror/'+re.escape(ident)+r'/[^"\s<>]+',r.text)
    if not match:raise ValueError('ModDB очікує ручного завантаження. Відкрийте посилання в журналі, збережіть архів у папку downloads і натисніть продовжити: '+start)
    r=SESSION.get('https://www.moddb.com'+match[0],timeout=SESSION_TIMEOUT,allow_redirects=False);r.raise_for_status()
    return https(r.headers['Location'])

def resolve_archive(url,locks):
    lock=locks.get(url,{})
    parsed=urlparse(url)
    if parsed.netloc.lower()=='github.com' and '/archive/' in parsed.path and not lock:
        repo='/'.join(parsed.path.strip('/').split('/')[:2]).lower()
        candidates=[u for u in locks if urlparse(u).netloc.lower()=='github.com' and '/archive/'in urlparse(u).path and '/'.join(urlparse(u).path.strip('/').split('/')[:2]).lower()==repo]
        if len(candidates)!=1:raise ValueError('Немає однозначної зафіксованої версії мода: '+url)
        url=candidates[0];lock=locks[url]
    return url,lock

def mod_archive(row,cache,locks):
    url,lock=resolve_archive(row[0],locks)
    filename=lock.get('filename');expected=lock.get('md5');algorithm='md5'
    if 'moddb.com/' in url:
        if not filename or not expected:raise ValueError('Архів не зафіксовано для GAMMA '+GAMMA_VERSION+': '+row[3])
        local=child(cache,filename)
        if local.is_file() and digest(local,'md5')==expected:return local
        try:url=moddb_url(url)
        except requests.RequestException as error:
            raise ValueError(f'ModDB недоступний. Завантажте {filename} з {row[4] if len(row)>4 else row[0]}, збережіть у {cache} та повторіть встановлення.')from error
    else:
        if not lock and len(row)>6 and re.fullmatch('[0-9a-fA-F]{32}',row[6]):filename,expected=row[5:7]
    return download(url,cache,filename,expected,algorithm)

def install_mod(row,name,archive,mods,tmp):
    target=child(mods,name);stamp=child(target,'.zone-archive.json');sha=digest(archive)
    if stamp.is_file() and json.loads(stamp.read_text()).get('sha256')==sha and mod_has_payload(target):return
    with tempfile.TemporaryDirectory(dir=tmp,prefix='mod-') as temp:
        temp=Path(temp);extract(archive,temp)
        folders=[temp]
        if row[1]!='0':
            for p in row[1].split(':'):
                if not p:continue
                p=p.replace('\\','/').lstrip('/');target_path=child(temp,p)
                # A locked commit archive has a different top folder than the
                # moving branch/tag named in the official GAMMA definition.
                if not target_path.exists() and 'github.com/'in row[0] and '/archive/'in row[0]:
                    roots=list(temp.iterdir());parts=safe_parts(p);repo=urlparse(row[0]).path.strip('/').split('/')[1]
                    if len(roots)==1 and roots[0].is_dir() and parts[0].lower().startswith(repo.lower()+'-'):
                        target_path=roots[0].joinpath(*parts[1:])
                if not target_path.is_dir() and row[0]=='https://www.moddb.com/addons/start/232923' and digest(archive,'md5')=='738e517463e0c8e0994829685dd9e27a':
                    renamed={'Spawn Options/No Bloodsuckers':'Spawn - No Bloodsuckers','Timer Options/10 minutes':'Timer - 10 minutes'}
                    if p in renamed:target_path=child(temp,renamed[p])
                if not target_path.is_dir():raise ValueError('Архів мода має інші папки, ніж зафіксована інструкція: '+name+' / '+p)
                folders.append(target_path)
        # FOMOD folder directives are data mappings only; no executable is run.
        directives={};config=temp/'fomod/ModuleConfig.xml'
        if config.is_file():
            import xml.etree.ElementTree as ET
            for node in ET.parse(config).iter('folder'):
                source=node.attrib['source'];destination=node.attrib['destination']
                directives[temp if source in ('','.') else child(temp,source)]=target if destination in ('','.') else child(target,destination)
        for src in folders:
            if src in directives:copy_data(src,directives[src]);continue
            for folder in ('gamedata','db','appdata','bin'):
                copy_data(src/folder,target/folder)
        if not mod_has_payload(target):raise ValueError('Архів не встановив ігрових файлів: '+name)
        target.mkdir(parents=True,exist_ok=True);stamp.write_text(json.dumps(dict(sha256=sha)))

def mod_has_payload(folder):
    folder=Path(folder)
    return any(p.is_file()and not p.name.lower().endswith('.mohidden')for area in('gamedata','db','bin','appdata')for p in(folder/area).rglob('*'))

def selections(definition):
    lines=(definition/'modpack_data/modlist.txt').read_text(encoding='utf-8-sig').splitlines()
    rows=[line.split('\t') for line in (definition/'modpack_data/modpack_maker_list.txt').read_text(encoding='utf-8-sig').splitlines() if line and not line.startswith(' ')]
    result=[]
    for line in lines:
        if not line.startswith('+') or 'separator' in line:continue
        name=line[1:].strip().replace("DarkasleQif's and iTheon's Parts Condition Color Thresholds Changes","Darkasleif's and iTheon's Parts Condition Color Thresholds Changes");safe_parts(name)
        matches=[r for r in rows if len(r)>=4 and (r[3]+r[2]).strip() in name]
        if not matches:matches=[r for r in rows if len(r)>=4 and r[3].strip() and r[3].strip() in name]
        result.append((name,matches[0] if matches else None))
    return result

def compose(anomaly,mods,enabled,overlay,game):
    game=Path(game)
    for folder in ('bin','db','gamedata'):copy_data(Path(anomaly)/folder,game/folder,True)
    for folder in ('bin','db','gamedata'):copy_data(Path(overlay)/'engine-bottom'/folder,game/folder,True)
    for name in reversed(enabled):
        for folder in ('bin','db','gamedata'):copy_data(child(mods,name)/folder,game/folder,True)
    for folder in ('bin','db','gamedata'):copy_data(Path(overlay)/folder,game/folder,True)
    # All source files are now immutable inputs; generated player configs live outside game.
    template=(Path(overlay)/'fsgame-template.ltx').read_text(encoding='utf8')
    (game/'fsgame_a.ltx').write_text(template,encoding='utf8')
    (game/'fsgame.ltx').write_text(template,encoding='utf8')

def seed_sources(base_game,root):
    if not base_game:return None,None
    game=Path(base_game).absolute();child(game,'zone-path-check')
    if not(game/'gamedata').is_dir()or not(game/'bin/AnomalyCoopDX11AVX.exe').is_file():raise ValueError('Оберіть наявну готову GAMMA')
    if game.is_relative_to(root)or root.is_relative_to(game):raise ValueError('Оновлення GAMMA потребує окремої папки. Оберіть порожню папку для нової версії.')
    parent=game.parent
    mods=next((p for p in(parent/'mo2/mods',parent/'mods')if p.is_dir()),None)
    if mods:child(mods,'zone-path-check')
    anomaly=parent/'anomaly'
    if not(anomaly/'db').is_dir()or not(anomaly/'bin').is_dir():anomaly=None
    elif anomaly:child(anomaly,'zone-path-check')
    return mods,anomaly

def can_seed_mod(row,locks,old_locks):
    if not row:return False
    try:
        _,new=resolve_archive(row[0],locks);_,old=resolve_archive(row[0],old_locks)
        return bool(new.get('md5'))and new['md5']==old.get('md5')
    except ValueError:return False

def verify_server_content(game):
    descriptor=HERE/'server-content.json'
    if not descriptor.is_file():return
    snapshot=json.loads(descriptor.read_text(encoding='utf-8-sig'))
    text_types={'.ltx','.xml','.script','.lua','.pe','.pg','.ini','.h','.s','.ps','.vs','.gs','.cs','.hs','.ds','.hlsl','.fx','.json','.csv'}
    bad=[]
    for row in snapshot['files']:
        file=child(game,row['file'])
        if not file.is_file():bad.append(row['file']);continue
        if row['file'].startswith('gamedata/')and file.suffix.lower()in text_types:
            original=file.read_bytes();data=original.replace(b'\r\n',b'\n')
            if row.get('utf8Bom',False)and not data.startswith(b'\xef\xbb\xbf'):data=b'\xef\xbb\xbf'+data
            elif not row.get('utf8Bom',False)and data.startswith(b'\xef\xbb\xbf'):data=data[3:]
            match=len(data)==row['bytes']and hashlib.sha256(data).hexdigest()==row['sha256']
            # Hash normalization is one pass, as in the native handshake.
            # Rewriting CRCRLF into CRLF would change the next handshake hash.
            # Preserve original line endings; only align the declared BOM.
            corrected=original
            if row.get('utf8Bom',False)and not original.startswith(b'\xef\xbb\xbf'):corrected=b'\xef\xbb\xbf'+original
            elif not row.get('utf8Bom',False)and original.startswith(b'\xef\xbb\xbf'):corrected=original[3:]
            if match and corrected!=original:file.unlink();file.write_bytes(corrected)
        else:match=file.stat().st_size==row['bytes']and(not row.get('sha256')or digest(file)==row['sha256'])
        if not match:bad.append(row['file'])
    if bad:raise ValueError('Набір GAMMA не відповідає серверу. Потрібно відновити базові моди: '+', '.join(bad[:12]))

def run(root,base_game=None):
    root=Path(root).absolute();marker=child(root,'.zone-install.json')
    if root.exists() and any(root.iterdir()) and not marker.is_file():raise ValueError('Оберіть порожню папку або попередню установку Zone Coop')
    child(root,'downloads');root.mkdir(parents=True,exist_ok=True)
    if marker.exists() and json.loads(marker.read_text()).get('product')!='zone-coop':raise ValueError('Ця папка не належить інсталятору Zone Coop')
    seed_mods,seed_anomaly=seed_sources(base_game,root)
    marker.write_text(json.dumps(dict(product='zone-coop',gammaVersion=GAMMA_VERSION,definition=GAMMA_DEFINITION,status='installing')))
    cache=child(root,'downloads');tmp=child(root,'temp');mods=child(root,'mods');anomaly=child(root,'anomaly')
    for p in (cache,tmp,mods):p.mkdir(parents=True,exist_ok=True)
    os.environ['TMP']=os.environ['TEMP']=os.environ['TMPDIR']=str(tmp);tempfile.tempdir=str(tmp)
    required_space=35 if seed_mods and seed_anomaly and root.drive.lower()==seed_mods.drive.lower()else 180
    if shutil.disk_usage(root).free<required_space*1024**3:raise ValueError(f'Для встановлення потрібно щонайменше {required_space} ГБ вільного місця в обраній папці')
    locks=json.loads((HERE/'archive-lock.json').read_text(encoding='utf-8-sig'))
    old_locks=json.loads((HERE/'seed-archive-lock.json').read_text(encoding='utf-8-sig'))if(HERE/'seed-archive-lock.json').is_file()else{}
    old_overlay=json.loads((HERE/'seed-overlay-paths.json').read_text(encoding='utf-8-sig'))if(HERE/'seed-overlay-paths.json').is_file()else{}
    if not (anomaly/'.zone-complete').is_file():
        if seed_anomaly:
            report('Готуємо наявну базу Anomaly для нової GAMMA…')
            for folder in('bin','db','gamedata'):copy_data(seed_anomaly/folder,anomaly/folder,True)
        else:
            report('Завантаження Anomaly 1.5.3')
            base=child(cache,'Anomaly-1.5.3.7z')
            if not(base.is_file() and digest(base)==ANOMALY_SHA):base=download(moddb_url('https://www.moddb.com/downloads/start/277404'),cache,base.name,ANOMALY_SHA)
            extract(base,anomaly)
        (anomaly/'.zone-complete').write_text(ANOMALY_SHA)
    with tempfile.TemporaryDirectory(dir=tmp,prefix='sources-') as working:
        working=Path(working);definition=github('Stalker_GAMMA',cache,working)/'G.A.M.M.A'
        # Apply the official base patches before making the independent merged game.
        copy_data(definition/'modpack_patches',anomaly)
        selected=selections(definition)
        for i,(name,row) in enumerate(selected):
            report(f'GAMMA: {name}',mod=i+1,mods=len(selected))
            if row and not ('addons/start/222467' in row[0] and len(row)>4 and 'github.com' in row[4]):
                existing=seed_mods and child(seed_mods,name)
                if existing and existing.is_dir()and mod_has_payload(existing)and can_seed_mod(row,locks,old_locks):copy_data(existing,child(mods,name),True)
                else:install_mod(row,name,mod_archive(row,cache,locks),mods,tmp)
        if seed_mods:
            for name,row in selected:
                source=child(seed_mods,name)
                if not child(mods,name).is_dir()and source.is_dir():
                    target=child(mods,name);copy_data(source,target,True)
                    for relative in old_overlay.get(name,[]):
                        previous=child(target,relative)
                        if previous.is_file():previous.unlink()
        if not seed_mods:
            large=github('gamma_large_files_v2',cache,working)
            copy_data(large,mods)
            guns=github('teivaz_anomaly_gunslinger',cache,working)
            for gd in guns.rglob('gamedata'):copy_data(gd,mods/'312- Gunslinger Guns for Anomaly - Teivazcz & Gunslinger Team/gamedata')
        copy_data(definition/'modpack_addons',mods)
        # Preserve the server's reviewed Mags Reloaded compatibility layer.
        with tempfile.TemporaryDirectory(dir=tmp,prefix='magazines-') as magtemp:
            extract(HERE/'online/MagsReloaded105.zip',Path(magtemp))
            copy_data(Path(magtemp)/'GAMMA.Mags.Reloaded.1.05',mods/'Zone Coop Magazines')
        # Validate enabled mod resolution before building; never silently omit content.
        enabled=[name for name,_ in selected]
        missing=[name for name in enabled if not child(mods,name).is_dir()]
        if missing:raise ValueError('Немає потрібного мода: '+', '.join(missing[:5]))
        enabled.insert(0,'Zone Coop Magazines')
        report('Готуємо онлайн-версію Zone Coop…')
        compose(anomaly,mods,enabled,HERE/'online',child(root,'game'))
        # The Mags package can contain an older menu label; use the verified source.
        version_mod=definition/'modpack_addons/287- G.A.M.M.A. Massive Text Overhaul Project - SageDaHerb and Dr.Pr1nkos'
        for language in('eng','rus'):
            version_file=version_mod/f'gamedata/configs/text/{language}/_game_version.xml'
            if GAMMA_VERSION.encode()not in version_file.read_bytes():raise ValueError('Неправильна версія офіційної GAMMA')
            child(root/'game',f'gamedata/configs/text/{language}/_game_version.xml').write_bytes(version_file.read_bytes())
    manifest=json.loads((HERE/'online/manifest.json').read_text(encoding='utf8'))
    for entry in manifest['files']:
        if digest(child(root/'game',entry['file']))!=entry['sha256']:raise ValueError('Помилка перевірки онлайн-пакета: '+entry['file'])
    verify_server_content(root/'game')
    marker.write_text(json.dumps(dict(product='zone-coop',gammaVersion=GAMMA_VERSION,definition=GAMMA_DEFINITION,status='ready',version=manifest['version'])))
    report('GAMMA встановлена. Створіть свій профіль Zone Coop.',complete=True,game=str(root/'game'))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--root',required=True);parser.add_argument('--base-game');args=parser.parse_args()
    try:run(args.root,args.base_game)
    except Exception as error:report(str(error),error=True);sys.exit(1)
