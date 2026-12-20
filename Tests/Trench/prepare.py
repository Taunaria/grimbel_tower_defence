"""Prepare the isolated 779 consumer from the 776 and 778 handoffs."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import tempfile
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument('kit', type=Path)
parser.add_argument('maps', type=Path)
parser.add_argument('--benchmark', action='store_true', help='build the shared #812 editor/player test')
parser.add_argument('--delivery', type=Path, help='G4 only: V5 delivery directory from #815')
args = parser.parse_args()
delivery = args.delivery.resolve() if args.delivery else None
kit, maps = args.kit.resolve(), args.maps.resolve()
version = '0.2.0-v5.813.gdec16da.2dad438c' if delivery else '0.2.0-v4.776.gf9eb5ba.0fa33fad'
package = 'com.taunaria.voxelnexus.unity'
archive = kit / 'unity' / f'{package}-{version}.tgz'
content = maps / 'TerrainReader.app/Contents/Resources/Data/Managed/VoxelLab.Content.dll'


def verify(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError(f'Unexpected SHA-256 for {path}')


if delivery:
    if not args.benchmark:
        parser.error('--delivery requires --benchmark')
    verify(kit / 'SHA256SUMS', 'b12781255dadbf570c95ed38e4c4901712507613741a589ea01fb64070500e89')
    level = delivery / 'GTD'
    verify(level / 'manifest.json', '11e58579e9eb130ee08d569c13f1c5c1fde4fa101e213f6c0722d4cdf20563b1')
    inputs = json.loads((level / 'manifest.json').read_text())
    if inputs['unity'] != version or len(inputs['steps']) != 19:
        raise ValueError('Wrong L5 delivery')
    for item in inputs['files']:
        verify(level / item['path'], item['sha256'])
    verify(level / 'V5-cells.txt', '61f405c694b910425915154ca8a6befd9e00a020dcd02b4e2530ea578d8e9571')
else:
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
    # Legacy fixtures supply their own package, content reader and definitions.
    shutil.copytree(root / 'Unity' / folder, project / folder, ignore=shutil.ignore_patterns(
        'VoxelLab.Content.dll*', 'L5', 'L5.meta', 'csc.rsp*', 'com.taunaria.voxelnexus.unity-*.tgz'))
manifest = project / 'Packages/manifest.json'
data = json.loads(manifest.read_text())
if data['dependencies'][package] != 'file:com.taunaria.voxelnexus.unity-0.2.0-v5.813.gdec16da.2dad438c.tgz':
    raise ValueError('Expected regular V5 baseline')
data['dependencies'][package] = 'file:' + archive.as_posix()
manifest.write_text(json.dumps(data, indent=2) + '\n')
target = project / ('Assets/Trench' if args.benchmark else 'Assets/Editor/Trench')
target.mkdir()
for name in ('LandscapeWorld.cs', 'LandscapeSurface.cs', 'LocalSurface.cs'):
    shutil.copy2(root / 'Tests/Landscape/Editor' / name, target)
if delivery:
    content = delivery / 'TerrainReader.app/Contents/Resources/Data/Managed/VoxelLab.Content.dll'
    verify(content, '7fded494b8d30d6157f54c5e11fdbab149dabeb7240004f88b0c763bb27aae89')
    (project / 'Assets/csc.rsp').write_text('-define:GTD_V5\n')
    # Only the playable base is bundled. Tests read all 22 exports externally.
    shutil.copytree(level / 'flat', project / 'Assets/StreamingAssets/L5')
    checks = root / 'Tests/Ground'
    if checks.exists():
        for path in checks.glob('*.cs'):
            shutil.copy2(path, target)
shutil.copy2(content, target)
for name in ('TrenchCheck.cs', 'TrenchBenchmark.cs' if args.benchmark else 'Trench779.cs'):
    shutil.copy2(Path(__file__).with_name(name), target)

# Delete only from a new, private negative fixture. Keep both exports pristine.
for name in ('start', 'edited'):
    shutil.copytree(maps / name, project / name)
missing = project / 'missing'
shutil.copytree(project / 'start', missing)
level = missing / ET.parse(missing / 'export.xml').getroot().attrib['generation'] / 'level'
tile = ET.parse(level / 'level.xml').find("tile[@x='0'][@z='0']")
(level / tile.attrib['file']).unlink()
print(project)
