"""Regression for a restored GAMMA file rejected by the native join handshake.

Run with the installation runtime's Python (requests and bs4 installed).
"""
from pathlib import Path
import hashlib,importlib.util,json,tempfile

project=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('zone_install',project/'installer/zone_install.py')
installer=importlib.util.module_from_spec(spec);spec.loader.exec_module(installer)

with tempfile.TemporaryDirectory()as directory:
 root=Path(directory);installer.HERE=root
 file=root/'game/gamedata/configs/test.ltx';file.parent.mkdir(parents=True)
 # The second case reproduces the real NPC Spawns archive's mixed endings.
 for original in(b'[smart]\r\ncount=2\r\n',b'[smart]\r\nrespawn_idle=30000\n\r\r\n\r\n[spawn]\r\ncount=2\r\n'):
  file.write_bytes(original)
  native=original.replace(b'\r\n',b'\n')
  row=dict(file='gamedata/configs/test.ltx',bytes=len(native),sha256=hashlib.sha256(native).hexdigest(),utf8Bom=False)
  (root/'server-content.json').write_text(json.dumps(dict(files=[row])))
  installer.verify_server_content(root/'game');installer.verify_server_content(root/'game')
  assert file.read_bytes()==original,'verification must preserve the native handshake input'
  assert hashlib.sha256(file.read_bytes().replace(b'\r\n',b'\n')).hexdigest()==row['sha256']
  file.write_bytes(b'[smart]\ncount=999\n')
  try:installer.verify_server_content(root/'game')
  except ValueError:pass
  else:raise AssertionError('gameplay difference was accepted')
print('PASS installation preserves ordinary/mixed line endings across repeated verification and rejects gameplay differences')
