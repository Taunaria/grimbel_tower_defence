"""Prepare the isolated 779 consumer from the 776 and 778 handoffs."""
import hashlib
import json
from pathlib import Path
import shutil
import sys
import tempfile
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
kit, maps = (Path(arg).resolve() for arg in sys.argv[1:])
version = '0.2.0-v4.776.gf9eb5ba.0fa33fad'
package = 'com.taunaria.voxelnexus.unity'
archive = kit / 'unity' / f'{package}-{version}.tgz'
content = maps / 'TerrainReader.app/Contents/Resources/Data/Managed/VoxelLab.Content.dll'


def verify(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError(f'Unexpected SHA-256 for {path}')


verify(kit / 'SHA256SUMS', 'ca08493439d7deb4b4b2c2ba37237cd6cb0a89f2111d2ab73ee8a46eaa2280d6')
sums = {}
for line in (kit / 'SHA256SUMS').read_text().splitlines():
    digest, filename = line.split(maxsplit=1)
    sums[kit / filename] = digest
verify(archive, sums[archive])
verify(content, '76837e0d3a8fed7dd0b6b961e6ada74e8b5e8f1ae3d627116f9c1a3d5a81c598')
verify(maps / 'manifest.json', '20876f50d827dea771dd2a97b2f50dcd7768eb582463781f0a141a47d171411d')
for item in json.loads((maps / 'manifest.json').read_text())['files']:
    verify(maps / item['path'], item['sha256'])

out = root / 'artifacts'
out.mkdir(exist_ok=True)
project = Path(tempfile.mkdtemp(prefix='Trench-', dir=out))
(project / '.gitignore').write_text('*\n')
for folder in ('Assets', 'Packages', 'ProjectSettings'):
    shutil.copytree(root / 'Unity' / folder, project / folder)
manifest = project / 'Packages/manifest.json'
data = json.loads(manifest.read_text())
if data['dependencies'][package] != '0.2.0-rc.1':
    raise ValueError('Expected rc.1 baseline')
data['dependencies'][package] = 'file:' + archive.as_posix()
manifest.write_text(json.dumps(data, indent=2) + '\n')
editor = project / 'Assets/Editor/Trench'
editor.mkdir()
for name in ('LandscapeWorld.cs', 'LandscapeSurface.cs', 'LocalSurface.cs'):
    shutil.copy2(root / 'Tests/Landscape/Editor' / name, editor)
shutil.copy2(content, editor)
shutil.copy2(Path(__file__).with_name('TrenchCheck.cs'), editor)

# Delete only from a new, private negative fixture. Keep both exports pristine.
for name in ('start', 'edited'):
    shutil.copytree(maps / name, project / name)
missing = project / 'missing'
shutil.copytree(project / 'start', missing)
level = missing / ET.parse(missing / 'export.xml').getroot().attrib['generation'] / 'level'
tile = ET.parse(level / 'level.xml').find("tile[@x='0'][@z='0']")
(level / tile.attrib['file']).unlink()
print(project)
