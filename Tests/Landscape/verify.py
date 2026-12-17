"""Check the resolved package and print the inputs for the test record."""
import hashlib
import json
from pathlib import Path
import sys

project = Path(sys.argv[1])
package = 'com.taunaria.voxelnexus.unity'
version = '0.2.0-rc.2'
registry = 'https://ctf.thegamby.de/unity/taunaria-unity'


def read(path):
    return json.loads(path.read_text())


def digest(path):
    result = hashlib.sha256(path.read_bytes()).hexdigest()
    print(result, path.name)
    return result


manifest = project / 'Packages/manifest.json'
lock = project / 'Packages/packages-lock.json'
entry = read(lock)['dependencies'][package]
if (read(manifest)['dependencies'][package] != version or
        entry['version'] != version or entry['source'] != 'registry' or
        entry['url'] != registry or entry['depth'] != 0):
    raise SystemExit('Expected direct registry dependency ' + package + '@' + version)
digest(manifest)
digest(lock)
cache, = (project / 'Library/PackageCache').glob(package + '@*')
if read(cache / 'package.json')['version'] != version:
    raise SystemExit('Unexpected cache version')
print('Source', read(cache / 'distribution-provenance.json')['base_commit'])
plugins = cache / 'Runtime/Plugins'
outputs = {row['file']: row['sha256']
           for name in ('build-manifest.json', 'storage-build-manifest.json')
           for row in read(plugins / name)['outputs']}
if set(outputs) != {dll.name for dll in plugins.glob('*.dll')} or len(outputs) != 6:
    raise SystemExit('Unexpected plugin set')
for name, expected in outputs.items():
    if digest(plugins / name) != expected:
        raise SystemExit('Checksum mismatch for ' + name)
print(package, version, 'package checks passed')
