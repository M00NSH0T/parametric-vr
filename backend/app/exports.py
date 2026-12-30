"""Files the headset exports for use on the PC (3MF prints for a slicer).

The headset writes a coloured 3MF and posts it here; the file lands in
``backend/output/exports``. With ``open=true`` the PC opens it in whatever program
owns ``.3mf`` files there (Bambu Studio on the owner's PC), so painting in VR and
pressing 3MF ends in the slicer with one filament slot per colour.
"""
from __future__ import annotations

import os
import re
import shutil
import sys
import zipfile
from io import BytesIO
from pathlib import Path

from fastapi import APIRouter, HTTPException, Request

router = APIRouter(prefix="/exports", tags=["Exports"])

ROOT = Path(__file__).resolve().parent.parent / "output" / "exports"
MAX_BYTES = 200 * 1024 * 1024
ALLOWED = {".3mf", ".stl", ".step", ".svg"}


def safe_name(name: str) -> str:
    stem, dot, ext = name.rpartition(".")
    if not dot:
        stem, ext = name, ""
    stem = re.sub(r"[^A-Za-z0-9_-]+", "_", stem).strip("_")[:80] or "export"
    ext = "." + re.sub(r"[^A-Za-z0-9]", "", ext).lower()
    if ext not in ALLOWED:
        raise HTTPException(400, f"Only {', '.join(sorted(ALLOWED))} files can be exported")
    return stem + ext


def slicer_name() -> str | None:
    """The program that opens .3mf files on this PC, when it can be found."""
    if sys.platform != "win32":
        return None
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CLASSES_ROOT, ".3mf") as key:
            progid = winreg.QueryValue(key, None)
        if progid:
            return "Bambu Studio" if "bambu" in progid.lower() else progid
    except OSError:
        pass
    return None


def check_3mf(data: bytes) -> None:
    try:
        with zipfile.ZipFile(BytesIO(data)) as package:
            names = set(package.namelist())
    except zipfile.BadZipFile:
        raise HTTPException(400, "Not a 3MF package (not a zip file)")
    if "3D/3dmodel.model" not in names or "[Content_Types].xml" not in names:
        raise HTTPException(400, "Not a 3MF package (3D/3dmodel.model missing)")


@router.post("/{name}")
async def save_export(name: str, request: Request, open: bool = False):
    filename = safe_name(name)
    data = await request.body()
    if not data:
        raise HTTPException(400, "Empty file")
    if len(data) > MAX_BYTES:
        raise HTTPException(413, "File too large")
    if filename.endswith(".3mf"):
        check_3mf(data)
    ROOT.mkdir(parents=True, exist_ok=True)
    path = ROOT / filename
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_bytes(data)
    shutil.move(str(temporary), str(path))
    opened, app = False, None
    if open and filename.endswith(".3mf"):
        app = slicer_name()
        if app is not None and hasattr(os, "startfile"):
            os.startfile(str(path))  # noqa: S606 - the PC's own file association, our own file
            opened = True
    return {"path": str(path), "bytes": len(data), "opened": opened, "app": app or ""}
