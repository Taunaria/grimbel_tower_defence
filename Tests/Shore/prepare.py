"""Create a disposable editor project. Run from a checkout with local LFS assets."""
from pathlib import Path
import shutil
import tempfile

source = Path(__file__).resolve().parent
repo = source.parents[1]
output = repo / 'artifacts'
output.mkdir(exist_ok=True)
project = Path(tempfile.mkdtemp(prefix='Shore948-', dir=output))
(project / '.gitignore').write_text('*\n')
for folder in ('Assets', 'Packages', 'ProjectSettings'):
    shutil.copytree(repo / 'Unity' / folder, project / folder)
target = project / 'Assets' / 'Shore'
target.mkdir()
for name in ('ShoreStage', 'Courier', 'Spray', 'ShorePlayback'):
    shutil.copy2(source / (name + '.cs'), target)
shutil.copy2(source / 'ShoreCheck.cs', project / 'Assets' / 'Editor')
shutil.copy2(source / 'ShakeCheck.cs', project / 'Assets' / 'Editor')
print(project)
