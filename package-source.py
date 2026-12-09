#!/usr/bin/env python3
"""Create a shareable Firefly source ZIP without build output or local secrets."""

from __future__ import annotations

import argparse
import os
import stat
import sys
import zipfile
from collections import Counter
from datetime import datetime
from pathlib import Path, PurePosixPath


EXCLUDED_DIRECTORIES = {
    ".git",
    ".idea",
    ".pytest_cache",
    ".ruff_cache",
    ".tox",
    ".venv",
    ".vs",
    ".vscode",
    ".wrangler",
    "__pycache__",
    "app_packages",
    "artifacts",
    "benchmarkdotnet.artifacts",
    "bin",
    "binconfigs",
    "build",
    "bundleartifacts",
    "coverage",
    "debug",
    "dist",
    "guibackups",
    "guiconfigs",
    "guifonts",
    "guilogs",
    "log",
    "logs",
    "node_modules",
    "obj",
    "packages",
    "publish",
    "release",
    "releases",
    "testresults",
    "x64",
    "x86",
}

EXCLUDED_FILE_NAMES = {
    ".dev.vars",
    ".env",
    ".envrc",
    ".npmrc",
    ".pypirc",
    "guindb.db",
    "guinconfig.json",
    "nuget.config",
    "wrangler.jsonc",
    "github-publish-checklist.md",
    "更新日志.txt",
}

EXCLUDED_SUFFIXES = {
    ".7z",
    ".appx",
    ".appxbundle",
    ".bak",
    ".cache",
    ".coverage",
    ".db",
    ".gz",
    ".ilk",
    ".ipdb",
    ".key",
    ".log",
    ".mobileprovision",
    ".msi",
    ".msix",
    ".nupkg",
    ".p12",
    ".p8",
    ".pdb",
    ".pem",
    ".pfx",
    ".pyc",
    ".rar",
    ".snupkg",
    ".suo",
    ".tar",
    ".tmp",
    ".user",
    ".zip",
}


def parse_args() -> argparse.Namespace:
    project_root = Path(__file__).resolve().parent
    timestamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    parser = argparse.ArgumentParser(
        description="Collect the Firefly project source and create a clean ZIP archive."
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=project_root,
        help=f"project root (default: {project_root})",
    )
    parser.add_argument(
        "-o",
        "--output",
        type=Path,
        default=Path("artifacts") / f"Firefly-source-{timestamp}.zip",
        help="output ZIP; a relative path is resolved below --root",
    )
    parser.add_argument(
        "--prefix",
        default="Firefly-Desktop-Push",
        help="top-level directory name stored in the ZIP",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="show what would be archived without creating a ZIP",
    )
    parser.add_argument(
        "--force",
        action="store_true",
        help="replace an existing output ZIP",
    )
    return parser.parse_args()


def is_example_secret(name: str) -> bool:
    lower_name = name.lower()
    return lower_name.endswith((".example", ".sample", ".template"))


def exclusion_reason(relative_path: Path) -> str | None:
    lower_parts = tuple(part.lower() for part in relative_path.parts)
    if lower_parts[:4] == ("backend", "nodejs", "deploy", "production"):
        return "local deployment configuration"
    if lower_parts == ("backend", "nodejs", "deploy", "server_deployment.md"):
        return "local deployment notes"
    if any(part in EXCLUDED_DIRECTORIES for part in lower_parts[:-1]):
        return "generated directory"

    name = lower_parts[-1]
    if name in EXCLUDED_FILE_NAMES:
        return "local configuration or secret"
    if (name.startswith(".env.") or name.startswith(".dev.vars.")) and not is_example_secret(name):
        return "local configuration or secret"
    if name.startswith("guindb.db-"):
        return "runtime database"
    if Path(name).suffix.lower() in EXCLUDED_SUFFIXES:
        return "generated, archive, or sensitive file type"
    return None


def collect_files(root: Path, output: Path) -> tuple[list[Path], Counter[str]]:
    files: list[Path] = []
    skipped: Counter[str] = Counter()
    output_resolved = output.resolve(strict=False)

    for current, directory_names, file_names in os.walk(root, topdown=True, followlinks=False):
        current_path = Path(current)
        kept_directories: list[str] = []
        for directory_name in sorted(directory_names, key=str.casefold):
            directory_path = current_path / directory_name
            relative = directory_path.relative_to(root)
            if directory_path.is_symlink():
                skipped["symbolic link"] += 1
            elif directory_name.lower() in EXCLUDED_DIRECTORIES:
                skipped["generated directory"] += 1
            else:
                kept_directories.append(directory_name)
        directory_names[:] = kept_directories

        for file_name in sorted(file_names, key=str.casefold):
            source = current_path / file_name
            relative = source.relative_to(root)
            if source.resolve(strict=False) == output_resolved:
                skipped["output archive"] += 1
                continue
            if source.is_symlink():
                skipped["symbolic link"] += 1
                continue
            reason = exclusion_reason(relative)
            if reason is not None:
                skipped[reason] += 1
                continue
            files.append(source)

    files.sort(key=lambda path: path.relative_to(root).as_posix().casefold())
    return files, skipped


def archive_name(prefix: str, relative_path: Path) -> str:
    clean_prefix = prefix.strip().strip("/\\")
    prefix_path = PurePosixPath(clean_prefix.replace("\\", "/"))
    if (
        not clean_prefix
        or prefix_path.is_absolute()
        or len(prefix_path.parts) != 1
        or prefix_path.parts[0] in {".", ".."}
        or ":" in prefix_path.parts[0]
    ):
        raise ValueError("--prefix must be a normal directory name")
    return str(prefix_path / PurePosixPath(relative_path.as_posix()))


def add_to_zip(archive: zipfile.ZipFile, source: Path, stored_name: str) -> None:
    info = zipfile.ZipInfo.from_file(source, arcname=stored_name)
    info.compress_type = zipfile.ZIP_DEFLATED
    mode = source.stat().st_mode
    if mode & stat.S_IXUSR:
        info.external_attr = (mode & 0xFFFF) << 16
    with source.open("rb") as input_file, archive.open(info, "w", force_zip64=True) as output_file:
        while chunk := input_file.read(1024 * 1024):
            output_file.write(chunk)


def main() -> int:
    args = parse_args()
    root = args.root.expanduser().resolve()
    if not root.is_dir():
        print(f"error: project root does not exist: {root}", file=sys.stderr)
        return 2

    output = args.output.expanduser()
    if not output.is_absolute():
        output = root / output
    output = output.resolve(strict=False)

    try:
        files, skipped = collect_files(root, output)
        if not files:
            print("error: no source files were found", file=sys.stderr)
            return 3

        total_bytes = sum(path.stat().st_size for path in files)
        if args.dry_run:
            for source in files:
                print(source.relative_to(root).as_posix())
            print(f"\nDry run: {len(files)} files, {total_bytes / 1024 / 1024:.2f} MiB")
            return 0

        if output.exists() and not args.force:
            print(f"error: output already exists (use --force): {output}", file=sys.stderr)
            return 4

        output.parent.mkdir(parents=True, exist_ok=True)
        temporary_output = output.with_name(output.name + ".tmp")
        if temporary_output.exists():
            temporary_output.unlink()

        try:
            with zipfile.ZipFile(
                temporary_output,
                mode="w",
                compression=zipfile.ZIP_DEFLATED,
                compresslevel=9,
                allowZip64=True,
            ) as archive:
                for source in files:
                    relative = source.relative_to(root)
                    add_to_zip(archive, source, archive_name(args.prefix, relative))
            os.replace(temporary_output, output)
        finally:
            if temporary_output.exists():
                temporary_output.unlink()

        archive_bytes = output.stat().st_size
        print(f"Source archive created: {output}")
        print(
            f"Included {len(files)} files ({total_bytes / 1024 / 1024:.2f} MiB), "
            f"ZIP size {archive_bytes / 1024 / 1024:.2f} MiB."
        )
        if skipped:
            details = ", ".join(f"{reason}: {count}" for reason, count in sorted(skipped.items()))
            print(f"Skipped: {details}")
        return 0
    except (OSError, ValueError, zipfile.BadZipFile) as exception:
        print(f"error: {exception}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
