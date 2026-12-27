"""Isolated contracts against production face adapter; no game or network."""
import os
from pathlib import Path
import subprocess
import tempfile

project = Path(__file__).with_name('FaceContracts.csproj').resolve()
packages = Path(os.environ.get('NUGET_PACKAGES', Path.home() / '.nuget/packages'))
dll = packages / 'json.net.unity3d/9.0.1/lib/net35/Newtonsoft.Json.dll'
if not dll.is_file():
    raise SystemExit('Cached Json.Net.Unity3D 9.0.1 required')
with tempfile.TemporaryDirectory(prefix='studio-face-contracts-') as tmp:
    root = Path(tmp)
    subprocess.run(['dotnet', 'build', str(project), '-c', 'Release', '--nologo',
                    f'-p:NewtonsoftPath={dll.as_posix()}',
                    f'-p:BaseIntermediateOutputPath={(root / "obj").as_posix()}/',
                    f'-p:OutputPath={(root / "bin").as_posix()}/',
                    f'-p:RestoreSources={root.as_posix()}'], check=True, timeout=90)
    subprocess.run(['dotnet', str(root / 'bin/FaceContracts.dll')], check=True, timeout=30)
