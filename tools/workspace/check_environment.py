"""Report development tools without changing system or editor settings."""

from pathlib import Path
import json
import os
import shutil
import subprocess
import sys


def main() -> int:
    workspace = Path(__file__).resolve().parents[2]
    print("Modal Testing Software - development environment")
    print(f"Workspace: {workspace}")
    print(f"Python: {sys.version.split()[0]} ({sys.executable})")

    for name in ("git", "code", "dotnet"):
        location = shutil.which(name)
        print(f"{name}: {location or 'not found on PATH'}")

    dotnet = shutil.which("dotnet")
    if not dotnet:
        installed = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "dotnet/dotnet.exe"
        if installed.is_file():
            dotnet = str(installed)
            print(f"SDK fallback: {dotnet} (restart your editor to refresh PATH)")
    if dotnet:
        try:
            result = subprocess.run(
                [dotnet, "--version"],
                cwd=workspace,
                capture_output=True,
                text=True,
                timeout=15,
                check=False,
            )
        except (OSError, subprocess.TimeoutExpired) as error:
            print(f"Unable to query .NET SDKs: {error}", file=sys.stderr)
            return 1
        if result.returncode:
            print(result.stderr or "Unable to query .NET SDKs.", file=sys.stderr)
            return 1
        print(f"Selected .NET SDK: {result.stdout.strip()}")
    else:
        print("ERROR: no .NET SDK found; install the version required by global.json.")
        return 1

    required = json.loads((workspace / "global.json").read_text(encoding="utf-8"))["sdk"]
    print(f"SDK policy: {required['version']} / {required['rollForward']}")
    if os.name != "nt":
        print("ERROR: the WPF desktop application requires Windows.")
        return 1
    if not shutil.which("git"):
        print("ERROR: Git is required for this workspace.")
        return 1
    print("Environment ready. Run the build task to verify compilation.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
