import argparse
import json
from collections.abc import Set
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile


ROOT = Path(__file__).resolve().parents[1]
PREFIX = "Paperless Scan/"
REQUIRED_FILES = {
    "PaperlessScan.exe",
    "PaperlessScan.dll",
    "Create desktop shortcut.cmd",
    "README.md",
    "NAPS2.Worker.exe",
    "_win64/tesseract.exe",
    "assets/tessdata/osd.traineddata",
    "assets/tessdata/LICENSE",
    "licenses/NAPS2-SDK.txt",
    "licenses/Tesseract.txt",
    "licenses/Velopack.txt",
    "coreclr.dll",
}
NOTICE_PREFIXES = ("LICENSE", "NOTICE", "THIRD-PARTY-NOTICES")


def add_notices(archive: ZipFile, package_roots: list[Path], package_path: str, label: str, prefix: str = PREFIX) -> None:
    for package_root in package_roots:
        folder = package_root / package_path
        if folder.is_dir():
            for notice in sorted(folder.iterdir()):
                if notice.is_file() and notice.name.upper().startswith(NOTICE_PREFIXES):
                    archive.write(notice, f"{prefix}licenses/{label}/{notice.name}")
            return


def add_published_files(archive: ZipFile, published: Path, prefix: str) -> None:
    for path in sorted(published.rglob("*")):
        if not path.is_file() or path.suffix.lower() == ".pdb":
            continue
        name = prefix + path.relative_to(published).as_posix()
        if path.suffix.lower() == ".cmd":
            # Windows batch scripts need CRLF even when Git checks them out with LF.
            archive.writestr(name, path.read_text(encoding="utf-8").replace("\n", "\r\n"))
        else:
            archive.write(path, name)


def verify_zip(destination: Path, required: Set[str] = frozenset()) -> None:
    with ZipFile(destination) as archive:
        missing = sorted(required.difference(archive.namelist()))
        if missing:
            raise ValueError(f"{destination.name} is missing: " + ", ".join(missing))
        corrupt_file = archive.testzip()
        if corrupt_file:
            raise ValueError(f"Unable to read {corrupt_file} from {destination.name}.")

    print(f"{destination} ({destination.stat().st_size / 1024**2:.1f} MiB)")


def package_windows(published: Path, destination: Path) -> None:
    assets = json.loads((ROOT / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    package_roots = [Path(folder) for folder in assets["packageFolders"]]
    packages = assets["targets"]["net10.0-windows/win-x64"]
    runtime = json.loads((published / "PaperlessScan.runtimeconfig.json").read_text(encoding="utf-8"))
    frameworks = runtime["runtimeOptions"].get("includedFrameworks", [])
    if not {"Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"} <= {item["name"] for item in frameworks}:
        raise ValueError("Publish the Windows x64 app with --self-contained before packaging.")

    missing = sorted(file for file in REQUIRED_FILES if not (published / file).is_file())
    if missing:
        raise ValueError("Missing files in the Windows publish: " + ", ".join(missing))

    destination.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(destination, "w", ZIP_DEFLATED, compresslevel=5) as archive:
        add_published_files(archive, published, PREFIX)

        for package in sorted(packages):
            entry = assets["libraries"][package]
            if entry["type"] == "package":
                add_notices(archive, package_roots, entry["path"], package.replace("/", "-"))

        for framework in frameworks:
            name = framework["name"] + ".Runtime.win-x64"
            version = framework["version"]
            add_notices(archive, package_roots, f"{name.lower()}/{version}", f"{name}-{version}")

    verify_zip(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Package a self-contained win-x64 publish.")
    parser.add_argument("published", type=Path, help="Directory produced by dotnet publish")
    parser.add_argument("destination", type=Path, help="Output ZIP outside the publish directory")
    args = parser.parse_args()
    if args.destination.resolve().is_relative_to(args.published.resolve()):
        parser.error("Choose an output ZIP outside the publish directory.")
    package_windows(args.published, args.destination)
