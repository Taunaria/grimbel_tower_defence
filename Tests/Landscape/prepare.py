"""Create a disposable project on the same volume. Never edit the source project."""
import json
from pathlib import Path
import shutil
import tempfile

root = Path(__file__).resolve().parents[2]
out = root / 'artifacts'
out.mkdir(exist_ok=True)
project = Path(tempfile.mkdtemp(prefix='Landscape-', dir=out))
(project / '.gitignore').write_text('*\n')
for folder in ('Assets', 'Packages', 'ProjectSettings'):
    shutil.copytree(root / 'Unity' / folder, project / folder)
manifest = project / 'Packages/manifest.json'
data = json.loads(manifest.read_text())
package = 'com.taunaria.voxelnexus.unity'
if data['dependencies'][package] != '0.2.0-rc.1':
    raise SystemExit('Expected rc.1 as the baseline')
data['dependencies'][package] = '0.2.0-rc.2'
manifest.write_text(json.dumps(data, indent=2) + '\n')
shutil.copytree(Path(__file__).parent / 'Editor', project / 'Assets/Editor/Landscape')
print(project)
