"""Where the headset keeps projects and exports on the PC side (owner, 2026-12-14).

Owner: "I'd like to be able to save all this to Google Drive, ideally, by logging in. Or pick a network location on my
LAN." The headset saves every project on itself; when a PC location is chosen it also copies the project there, lists
projects from there and opens them from there. A location is a folder the PC can write:

* ``pc``: ``Documents/ParametricVR`` on this PC;
* ``onedrive`` and ``gdrive``: found automatically when OneDrive or Google Drive for desktop is installed and signed in
  (their folders sync to the cloud, which is the "log in" part: Drive for desktop does the Google sign-in);
* folders the owner adds, such as a LAN share ``\\\\nas\\share\\cad`` or a mapped drive.

Each location holds ``ParametricVR/Projects`` and ``ParametricVR/Exports``. Only project files (``*.pvr.json``) and
export files (``.3mf .stl .step .svg``) with cleaned names are ever written, only inside those two folders.
"""
from __future__ import annotations

import hashlib
import json
import os
import re
import shutil
import string
from datetime import datetime
from pathlib import Path

from fastapi import APIRouter, HTTPException, Request
from fastapi.responses import Response
from pydantic import BaseModel

from . import exports

router = APIRouter(prefix="/storage", tags=["Storage"])

CONFIG_FILE = Path(__file__).resolve().parent.parent / "output" / "storage_locations.json"
PC_ROOT = Path.home() / "Documents"
EXTENSION = ".pvr.json"
MAX_PROJECT_BYTES = 200 * 1024 * 1024
_NAME = re.compile(r"^[\w \-().,']{1,64}$")


def _google_drive_root() -> Path | None:
    """Google Drive for desktop's "My Drive" folder (a drive letter of its own, or the older folder in the profile)."""
    candidates = [Path(f"{letter}:\\My Drive") for letter in string.ascii_uppercase] if os.name == "nt" else []
    candidates += [Path.home() / "Google Drive" / "My Drive", Path.home() / "Google Drive", Path.home() / "My Drive"]
    for candidate in candidates:
        try:
            if candidate.is_dir():
                return candidate
        except OSError:
            continue
    return None


def _onedrive_root() -> Path | None:
    for key in ("OneDriveConsumer", "OneDrive", "OneDriveCommercial"):
        value = os.environ.get(key)
        if value and Path(value).is_dir():
            return Path(value)
    return None


def _added() -> list[dict]:
    try:
        data = json.loads(CONFIG_FILE.read_text(encoding="utf-8"))
        return [entry for entry in data if isinstance(entry, dict) and entry.get("path")]
    except (OSError, ValueError):
        return []


def _save_added(entries: list[dict]) -> None:
    CONFIG_FILE.parent.mkdir(parents=True, exist_ok=True)
    temporary = CONFIG_FILE.with_suffix(".tmp")
    temporary.write_text(json.dumps(entries, indent=2), encoding="utf-8")
    temporary.replace(CONFIG_FILE)


def _id_for(path: str) -> str:
    return "net-" + hashlib.sha1(path.lower().encode("utf-8")).hexdigest()[:8]


def locations() -> list[dict]:
    found = [{"id": "pc", "label": "This PC", "kind": "pc", "root": PC_ROOT}]
    if (root := _onedrive_root()) is not None:
        found.append({"id": "onedrive", "label": "OneDrive", "kind": "cloud", "root": root})
    if (root := _google_drive_root()) is not None:
        found.append({"id": "gdrive", "label": "Google Drive", "kind": "cloud", "root": root})
    for entry in _added():
        found.append({"id": _id_for(entry["path"]), "label": entry.get("label") or entry["path"], "kind": "folder",
                      "root": Path(entry["path"])})
    out = []
    for location in found:
        try:
            available = location["root"].is_dir()
        except OSError:
            available = False
        out.append({**location, "folder": str(location["root"] / "ParametricVR"), "available": available})
    return out


def _location(location_id: str) -> dict:
    for location in locations():
        if location["id"] == location_id:
            if not location["available"]:
                raise HTTPException(409, f"{location['label']} is not reachable from the PC right now ({location['root']})")
            return location
    raise HTTPException(404, "Unknown storage location")


def _folder(location_id: str, kind: str) -> Path:
    folder = Path(_location(location_id)["folder"]) / kind
    folder.mkdir(parents=True, exist_ok=True)
    return folder


def _project_path(location_id: str, name: str) -> Path:
    name = name.strip()
    if not _NAME.fullmatch(name) or name.startswith("."):
        raise HTTPException(400, "Project names may use letters, digits, spaces and - _ ( ) . , '")
    return _folder(location_id, "Projects") / (name + EXTENSION)


def _public(location: dict) -> dict:
    return {key: str(value) if isinstance(value, Path) else value for key, value in location.items()}


@router.get("/locations")
def list_locations():
    return {"locations": [_public(location) for location in locations()]}


class LocationIn(BaseModel):
    path: str
    label: str = ""


@router.post("/locations")
def add_location(req: LocationIn):
    path = req.path.strip().strip('"')
    if os.name == "nt":
        path = path.replace("/", "\\")  # the headset keyboard may type //nas/share or Z:/cad
    if not (re.match(r"^[A-Za-z]:\\", path) or path.startswith("\\\\")) and not Path(path).is_absolute():
        raise HTTPException(400, "Give a full folder path, such as \\\\nas\\share\\cad or Z:\\cad")
    root = Path(path)
    try:
        if not root.is_dir():
            raise HTTPException(400, f"The PC cannot see a folder at {path} (is the share or drive connected?)")
        probe = root / "ParametricVR" / ".write-test"
        probe.parent.mkdir(parents=True, exist_ok=True)
        probe.write_text("ok", encoding="utf-8")
        probe.unlink()
    except OSError as exc:
        raise HTTPException(400, f"The PC cannot write to {path}: {exc.strerror or exc}") from exc
    entries = [entry for entry in _added() if entry["path"].lower() != path.lower()]
    label = re.sub(r"\s+", " ", req.label).strip()[:40] or path.rstrip("\\/").split("\\")[-1].split("/")[-1] or path
    entries.append({"path": path, "label": label})
    _save_added(entries)
    return _public(next(location for location in locations() if location["id"] == _id_for(path)))


@router.delete("/locations/{location_id}")
def remove_location(location_id: str):
    entries = _added()
    kept = [entry for entry in entries if _id_for(entry["path"]) != location_id]
    if len(kept) == len(entries):
        raise HTTPException(404, "Only folders you added can be removed")
    _save_added(kept)
    return {"removed": location_id}


def _summary(path: Path) -> dict:
    parts = exchanges = 0
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        parts = len(data.get("models") or [])
        turns = ((data.get("chat") or {}).get("turns")) or []
        exchanges = len(turns) // 2
    except (OSError, ValueError, AttributeError):
        pass
    stat = path.stat()
    return {"name": path.name[: -len(EXTENSION)], "modified": datetime.fromtimestamp(stat.st_mtime).isoformat(timespec="seconds"),
            "bytes": stat.st_size, "parts": parts, "exchanges": exchanges}


@router.get("/{location_id}/projects")
def list_projects(location_id: str):
    folder = _folder(location_id, "Projects")
    projects = [_summary(path) for path in folder.glob("*" + EXTENSION) if path.is_file()]
    projects.sort(key=lambda entry: entry["modified"], reverse=True)
    return {"location": location_id, "folder": str(folder), "projects": projects}


@router.get("/{location_id}/projects/{name}")
def read_project(location_id: str, name: str):
    path = _project_path(location_id, name)
    if not path.is_file():
        raise HTTPException(404, f"No project called {name} there")
    return Response(path.read_bytes(), media_type="application/json")


@router.put("/{location_id}/projects/{name}")
async def write_project(location_id: str, name: str, request: Request):
    data = await request.body()
    if not data or len(data) > MAX_PROJECT_BYTES:
        raise HTTPException(400 if not data else 413, "Empty or too large project")
    try:
        parsed = json.loads(data)
        if not isinstance(parsed, dict) or not isinstance(parsed.get("models"), list):
            raise ValueError
    except ValueError:
        raise HTTPException(400, "Not a ParametricVR project")
    path = _project_path(location_id, name)
    temporary = path.with_name(path.name + ".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)
    return {"path": str(path), **_summary(path)}


@router.post("/{location_id}/exports/{name}")
async def write_export(location_id: str, name: str, request: Request):
    filename = exports.safe_name(name)
    data = await request.body()
    if not data:
        raise HTTPException(400, "Empty file")
    if len(data) > exports.MAX_BYTES:
        raise HTTPException(413, "File too large")
    if filename.endswith(".3mf"):
        exports.check_3mf(data)
    path = _folder(location_id, "Exports") / filename
    temporary = path.with_name(path.name + ".tmp")
    temporary.write_bytes(data)
    shutil.move(str(temporary), str(path))
    return {"path": str(path), "bytes": len(data)}
