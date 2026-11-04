"""Report development tools without changing system or editor settings."""

from pathlib import Path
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
    if dotnet:
        try:
            result = subprocess.run(
                [dotnet, "--list-sdks"],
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
        print(".NET SDKs:")
        print(result.stdout.strip() or "WARNING: runtime found, but no SDK installed.")
    else:
        print("WARNING: no .NET SDK available through PATH; C# build is not ready.")

    print("Status: repository scaffold; build tasks will follow SDK selection.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
