"""Create a disposable project on the same volume. Never edit the source project."""
import argparse
import json
from pathlib import Path
import shutil
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument('--benchmark', action='store_true', help='include the 783 driver in the standalone player')
args = parser.parse_args()
root = Path(__file__).resolve().parents[2]
out = root / 'artifacts'
out.mkdir(exist_ok=True)
project = Path(tempfile.mkdtemp(prefix='Landscape-', dir=out))
(project / '.gitignore').write_text('*\n')
for folder in ('Assets', 'Packages', 'ProjectSettings'):
    # Legacy fixtures supply their own package, content reader and definitions.
    shutil.copytree(root / 'Unity' / folder, project / folder, ignore=shutil.ignore_patterns(
        'VoxelLab.Content.dll*', 'L5', 'L5.meta', 'csc.rsp*', 'com.taunaria.voxelnexus.unity-*.tgz'))
manifest = project / 'Packages/manifest.json'
data = json.loads(manifest.read_text())
package = 'com.taunaria.voxelnexus.unity'
if data['dependencies'][package] != 'file:com.taunaria.voxelnexus.unity-0.2.0-v5.813.gdec16da.2dad438c.tgz':
    raise SystemExit('Expected regular V5 as the baseline')
data['dependencies'][package] = '0.2.0-rc.2'
manifest.write_text(json.dumps(data, indent=2) + '\n')
source = Path(__file__).parent / 'Editor'
if args.benchmark:
    # The 770 suite depends on other Editor-only classes. The benchmark shares
    # its field, fixtures and full reference, with a separate runtime entry.
    shutil.copytree(source, project / 'Assets/Landscape', ignore=shutil.ignore_patterns('LandscapeCheck.cs'))
else:
    shutil.copytree(source, project / 'Assets/Editor/Landscape', ignore=shutil.ignore_patterns('LandscapeBenchmark.cs'))
print(project)
