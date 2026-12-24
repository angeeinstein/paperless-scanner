import argparse
import json
import shutil
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

from package_windows import ROOT, add_notices, add_published_files, verify_zip


PROJECT = ROOT / "tools/VirtualScanner"
VIRTUAL_SCANNER_PREFIX = "Virtual Scanner/"
FIXTURES = ("mixed-pages.pdf", "landscape-receipt.png")
REQUIRED_FILES = {
    "Paperless Scan/PaperlessScan.exe",
    VIRTUAL_SCANNER_PREFIX + "PaperlessVirtualScanner.exe",
    VIRTUAL_SCANNER_PREFIX + "README.md",
    VIRTUAL_SCANNER_PREFIX + "coreclr.dll",
    *(f"Test files/{name}" for name in FIXTURES),
}


def package_kit(windows_zip: Path, companion: Path, destination: Path) -> None:
    assets = json.loads((PROJECT / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    package_roots = [Path(folder) for folder in assets["packageFolders"]]
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(windows_zip, destination)
    with ZipFile(destination, "a", ZIP_DEFLATED, compresslevel=5) as archive:
        add_published_files(archive, companion, VIRTUAL_SCANNER_PREFIX)
        for package, entry in sorted(assets["libraries"].items()):
            if entry["type"] == "package":
                add_notices(archive, package_roots, entry["path"], package.replace("/", "-"), VIRTUAL_SCANNER_PREFIX)
        for name in FIXTURES:
            archive.write(PROJECT / "test-files" / name, f"Test files/{name}")

    verify_zip(destination, REQUIRED_FILES)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Package the Windows app, companion, and synthetic test files.")
    parser.add_argument("windows_zip", type=Path, help="Verified Paperless Scan ZIP")
    parser.add_argument("companion", type=Path, help="Self-contained virtual scanner publish directory")
    parser.add_argument("destination", type=Path, help="Output kit ZIP outside the publish directory")
    args = parser.parse_args()
    if args.destination.resolve().is_relative_to(args.companion.resolve()):
        parser.error("Choose an output ZIP outside the publish directory.")
    package_kit(args.windows_zip, args.companion, args.destination)
