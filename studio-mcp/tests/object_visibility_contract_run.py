"""Run isolated adapter contracts with cached dependencies; never load game DLLs."""
import os
from pathlib import Path
import subprocess
import tempfile


def main():
    project = Path(__file__).with_name("object_visibility_contract.csproj").resolve()
    package_root = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
    json_dll = package_root / "json.net.unity3d/9.0.1/lib/net35/Newtonsoft.Json.dll"
    if not json_dll.is_file():
        raise SystemExit("Cached Json.Net.Unity3D 9.0.1 is required; this runner will not install it.")
    with tempfile.TemporaryDirectory(prefix="studiomcp-object-visibility-") as temporary:
        root = Path(temporary)
        subprocess.run([
            "dotnet", "build", str(project), "-c", "Release", "--nologo",
            f"-p:NewtonsoftPath={json_dll.as_posix()}",
            f"-p:BaseIntermediateOutputPath={(root / 'obj').as_posix()}/",
            f"-p:OutputPath={(root / 'bin').as_posix()}/",
            f"-p:RestoreSources={root.as_posix()}",
        ], check=True, timeout=90)
        subprocess.run([
            "dotnet", str(root / "bin/object_visibility_contract.dll"), str(project.parent.parent)
        ], check=True, timeout=30)


if __name__ == "__main__":
    main()
