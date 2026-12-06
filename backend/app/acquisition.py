"""Search-first object acquisition. Provider keys remain on the CAD server."""
from __future__ import annotations

import base64
import io
import json
import os
import re
import struct
import threading
import uuid
import zipfile
from pathlib import Path, PurePosixPath
from urllib.parse import urlparse

import httpx
from fastapi import APIRouter, HTTPException
from pydantic import BaseModel, Field

router = APIRouter(prefix="/acquisition", tags=["Object acquisition"])
ROOT = Path(__file__).resolve().parent.parent / "output" / "acquisition"
LOCK = threading.RLock()
CATALOG_GLB = "catalog.glb"
RECONSTRUCTION_GLB = "reconstruction.glb"
LEGACY_GLB = "model.glb"  # pre-2026-12-06 sessions stored either source here


def folder(session_id):
    session_id = session_id.lower()
    if not re.fullmatch(r"[a-f0-9]{32}", session_id):
        raise HTTPException(404, "Unknown acquisition")
    return ROOT / session_id


def reconstruction_file(session_id, session):
    """Path of the provider reconstruction, honoring legacy sessions.

    Older sessions wrote both catalog imports and reconstructions to model.glb.
    A legacy file counts as the reconstruction only if the session was never a
    catalog import; it is renamed so the saved (already paid) result is kept.
    """
    base = folder(session_id)
    target = base / RECONSTRUCTION_GLB
    legacy = base / LEGACY_GLB
    if not target.exists() and legacy.exists() and session.get("status") != "imported":
        with LOCK:
            if legacy.exists() and not target.exists():
                legacy.replace(target)
    return target


def read(session_id):
    target = folder(session_id) / "session.json"
    if not target.exists():
        raise HTTPException(404, "Unknown acquisition")
    return json.loads(target.read_text(encoding="utf-8"))


def write(session):
    target = folder(session["session_id"])
    target.mkdir(parents=True, exist_ok=True)
    temporary = target / "session.tmp"
    temporary.write_text(json.dumps(session), encoding="utf-8")
    temporary.replace(target / "session.json")


def public(session):
    angles = sorted({frame["angle_deg"] for frame in session["frames"]})
    return {k: v for k, v in session.items() if k != "frames"} | dict(
        captured_angles=angles, missing_angles=[angle for angle in range(0, 360, 45) if angle not in angles],
        coverage_basis="User-indexed object rotation; top/bottom and hidden surfaces require additional views")


class Frame(BaseModel):
    image_b64: str = Field(max_length=4_000_000)
    angle_deg: int = Field(ge=0, lt=360, multiple_of=45)


class Search(BaseModel):
    query: str = Field("", max_length=180)


class Generate(BaseModel):
    reject_candidates: bool = False


def provider(method, url, **kwargs):
    try:
        response = httpx.request(method, url, timeout=45, **kwargs)
        response.raise_for_status()
        return response.json()
    except (httpx.HTTPError, ValueError) as exc:
        raise HTTPException(502, "Acquisition provider failed; check connectivity, credentials, and provider quota") from exc


@router.post("", status_code=201)
def create():
    session = dict(session_id=uuid.uuid4().hex, frames=[], search_status="not_searched",
                   query="", candidates=[], task_id="", status="capture", provenance="", scale_verified=False)
    with LOCK:
        write(session)
    return public(session)


@router.get("/{session_id}")
def state(session_id: str):
    with LOCK:
        return public(read(session_id))


@router.post("/{session_id}/frames")
def add_frame(session_id: str, req: Frame):
    try:
        image = base64.b64decode(req.image_b64, validate=True)
    except ValueError as exc:
        raise HTTPException(422, "Invalid base64 camera image") from exc
    if len(image) > 2_500_000 or not (image.startswith(b"\xff\xd8\xff") or image.startswith(b"\x89PNG\r\n\x1a\n")):
        raise HTTPException(422, "Provide a JPEG or PNG camera frame under 2.5 MB")
    with LOCK:
        session = read(session_id)
        if session["task_id"]:
            raise HTTPException(409, "Reconstruction has started; begin a new acquisition to change views")
        name = f"view-{req.angle_deg}.image"
        (folder(session_id) / name).write_bytes(image)
        session["frames"] = [f for f in session["frames"] if f["angle_deg"] != req.angle_deg]
        session["frames"].append(dict(angle_deg=req.angle_deg, filename=name))
        if req.angle_deg == 0:
            session.update(search_status="not_searched", candidates=[], query="")
        write(session)
    return public(session)


@router.post("/{session_id}/search")
def search(session_id: str, req: Search):
    with LOCK:
        session = read(session_id)
    if not session["frames"]:
        raise HTTPException(422, "Capture the object before searching")
    query = req.query.strip()
    if not query:
        if not os.getenv("OPENAI_API_KEY"):
            raise HTTPException(503, "Image identification needs OPENAI_API_KEY; or supply an object name in the search query")
        from openai import OpenAI
        frame = min(session["frames"], key=lambda f: f["angle_deg"])
        image = (folder(session_id) / frame["filename"]).read_bytes()
        mime = "image/png" if image.startswith(b"\x89PNG") else "image/jpeg"
        try:
            with OpenAI(timeout=40, max_retries=0) as client:
                response = client.chat.completions.create(
                    model=os.getenv("VISION_MODEL", "gpt-4o"), max_tokens=100,
                    messages=[{"role": "user", "content": [
                        {"type": "text", "text": "Identify the central held object for a 3D model search. Return only a short search phrase, including visible brand/model when certain. Do not invent an exact model."},
                        {"type": "image_url", "image_url": {"url": f"data:{mime};base64," + base64.b64encode(image).decode()}}]}])
            query = (response.choices[0].message.content or "").strip()[:180]
        except Exception as exc:
            raise HTTPException(502, "Image identification failed; retry or enter an object name") from exc
    if not query:
        raise HTTPException(422, "Could not identify an object; provide a search phrase")
    try:
        data = provider("GET", "https://api.sketchfab.com/v3/search", params={
            "type": "models", "q": query, "downloadable": "true", "count": 8})
    except HTTPException:
        with LOCK:
            session = read(session_id); session["search_status"] = "failed"; write(session)
        raise
    candidates = []
    for model in data.get("results", []):
        candidates.append(dict(uid=model["uid"], name=model["name"], source_url=model.get("viewerUrl", ""),
                               author=model.get("user", {}).get("displayName", ""),
                               license=model.get("license", {}).get("label", "Check source usage terms")))
    with LOCK:
        session = read(session_id)
        session.update(query=query, candidates=candidates, search_status="completed",
                       status="choose_model" if candidates else "capture", search_source="Sketchfab downloadable model catalog")
        write(session)
    return public(session)


def download(url):
    # Only backend-issued provider URLs are accepted; no arbitrary URL endpoint.
    host = (urlparse(url).hostname or "").lower()
    if urlparse(url).scheme != "https" or not any(host == suffix or host.endswith("." + suffix)
                                                 for suffix in ("sketchfab.com", "sketchfab-cdn.com", "meshy.ai")):
        raise HTTPException(502, "Provider returned an unsupported asset host")
    try:
        with httpx.stream("GET", url, timeout=90) as response:
            response.raise_for_status()
            chunks, size = [], 0
            for chunk in response.iter_bytes():
                size += len(chunk)
                if size > 64 * 1024 * 1024:
                    raise HTTPException(413, "Acquired models are limited to 64 MB")
                chunks.append(chunk)
        return b"".join(chunks)
    except httpx.HTTPError as exc:
        raise HTTPException(502, "Could not download the provider's model") from exc


def archive_to_glb(data):
    """Pack a provider glTF archive into one self-contained GLB, without extraction."""
    if data[:4] == b"glTF":
        return data
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        if sum(info.file_size for info in archive.infolist()) > 96 * 1024 * 1024:
            raise HTTPException(413, "Expanded model archive is too large")
        names = archive.namelist()
        glbs = [n for n in names if n.endswith(".glb")]
        if glbs:
            return archive.read(glbs[0])
        gltfs = [n for n in names if n.endswith(".gltf")]
        if not gltfs:
            raise HTTPException(422, "Downloaded archive contains no glTF model")
        name = gltfs[0]; root = PurePosixPath(name).parent
        tree = json.loads(archive.read(name))
        binary = bytearray(); buffer_offsets = []

        def resource(uri):
            if uri.startswith("data:"):
                return base64.b64decode(uri.split(",", 1)[1])
            target = str(root / uri)
            if ".." in PurePosixPath(uri).parts or target not in names:
                raise HTTPException(422, "Model archive has an invalid resource reference")
            return archive.read(target)

        for buffer in tree.get("buffers", []):
            binary.extend(b"\0" * (-len(binary) % 4)); buffer_offsets.append(len(binary))
            binary.extend(resource(buffer["uri"]))
        for view in tree.get("bufferViews", []):
            view["byteOffset"] = view.get("byteOffset", 0) + buffer_offsets[view.get("buffer", 0)]
            view["buffer"] = 0
        for image in tree.get("images", []):
            if "uri" not in image:
                continue
            contents = resource(image.pop("uri"))
            binary.extend(b"\0" * (-len(binary) % 4)); offset = len(binary); binary.extend(contents)
            image["bufferView"] = len(tree.setdefault("bufferViews", []))
            image["mimeType"] = "image/png" if contents.startswith(b"\x89PNG") else "image/jpeg"
            tree["bufferViews"].append(dict(buffer=0, byteOffset=offset, byteLength=len(contents)))
        tree["buffers"] = [dict(byteLength=len(binary))]
        encoded = json.dumps(tree, separators=(",", ":")).encode()
        encoded += b" " * (-len(encoded) % 4); binary.extend(b"\0" * (-len(binary) % 4))
        return (struct.pack("<4sII", b"glTF", 2, 28 + len(encoded) + len(binary)) +
                struct.pack("<I4s", len(encoded), b"JSON") + encoded +
                struct.pack("<I4s", len(binary), b"BIN\0") + binary)


@router.post("/{session_id}/import/{uid}")
def import_candidate(session_id: str, uid: str):
    with LOCK:
        session = read(session_id)
    candidate = next((c for c in session["candidates"] if c["uid"] == uid), None)
    if not candidate:
        raise HTTPException(404, "Choose a candidate returned by this acquisition's search")
    key = os.getenv("SKETCHFAB_TOKEN")
    if not key:
        raise HTTPException(503, "Set SKETCHFAB_TOKEN on the backend to download catalog models")
    data = provider("GET", f"https://api.sketchfab.com/v3/models/{uid}/download", headers={"Authorization": f"Token {key}"})
    archive = data.get("glb") or data.get("gltf")
    if not archive or not archive.get("url"):
        raise HTTPException(422, "This candidate has no downloadable glTF asset")
    glb = archive_to_glb(download(archive["url"]))
    with LOCK:
        session = read(session_id); session.update(status="imported", provenance=candidate["source_url"]); write(session)
        # Catalog imports and provider reconstructions keep separate files so an
        # import can never be served later as the paid reconstruction (or vice versa).
        (folder(session_id) / CATALOG_GLB).write_bytes(glb)
    return dict(name=candidate["name"], glb_b64=base64.b64encode(glb).decode(), provenance=candidate["source_url"], scale_verified=False)


@router.post("/{session_id}/reconstruct", status_code=202)
def reconstruct(session_id: str, req: Generate):
    with LOCK:
        session = read(session_id)
        if session["search_status"] != "completed":
            raise HTTPException(409, "Complete an online model search before reconstruction; a failed search is not a no-match result")
        if session["candidates"] and not req.reject_candidates:
            raise HTTPException(409, "Review the existing models first, then explicitly reject unsuitable candidates")
        if public(session)["missing_angles"]:
            raise HTTPException(422, "Capture all eight 45-degree views while rotating the object through 360 degrees")
        if session["task_id"]:
            return public(session)
        key = os.getenv("MESHY_API_KEY")
        if not key:
            raise HTTPException(503, "Set MESHY_API_KEY on the backend for multi-view reconstruction")
        images = []
        # Provider accepts at most four views; retain all eight for coverage/provenance.
        for angle in (0, 90, 180, 270):
            frame = next(f for f in session["frames"] if f["angle_deg"] == angle)
            image = (folder(session_id) / frame["filename"]).read_bytes()
            mime = "image/png" if image.startswith(b"\x89PNG") else "image/jpeg"
            images.append(f"data:{mime};base64," + base64.b64encode(image).decode())
        result = provider("POST", "https://api.meshy.ai/openapi/v2/multi-image-to-3d",
                          headers={"Authorization": f"Bearer {key}"}, json={"image_urls": images,
                          "should_texture": False, "target_formats": ["glb"], "should_remesh": True,
                          "target_polycount": 20000, "ai_model": os.getenv("MESHY_MODEL", "latest")})
        task_id = result.get("id")
        if not task_id:
            raise HTTPException(502, "Reconstruction provider returned no task ID")
        session.update(task_id=task_id, status="reconstructing"); write(session)
    return public(session)


@router.get("/{session_id}/reconstruction")
def reconstruction(session_id: str):
    with LOCK:
        session = read(session_id)
    if not session["task_id"]:
        raise HTTPException(409, "No reconstruction has been started")
    provenance = "Meshy multi-image generation from user-indexed object views; dimensions unverified"
    target = reconstruction_file(session_id, session)
    if target.exists():
        # Already downloaded: serve the saved result without another provider call.
        return dict(status="SUCCEEDED", progress=100, name=session["query"], scale_verified=False,
                    glb_b64=base64.b64encode(target.read_bytes()).decode(), provenance=provenance)
    key = os.getenv("MESHY_API_KEY")
    if not key:
        raise HTTPException(503, "Set MESHY_API_KEY on the backend to check reconstruction progress")
    result = provider("GET", f"https://api.meshy.ai/openapi/v2/tasks/{session['task_id']}",
                      headers={"Authorization": f"Bearer {key}"})
    status = result.get("status", "UNKNOWN")
    response = dict(status=status, progress=result.get("progress", 0), name=session["query"], glb_b64="", scale_verified=False)
    if status == "SUCCEEDED":
        output = result.get("output") or {}
        url = output.get("model_urls", {}).get("glb")
        if not url:
            raise HTTPException(502, "Reconstruction completed without a GLB result")
        glb = archive_to_glb(download(url))
        with LOCK:
            target.write_bytes(glb)
        response["glb_b64"] = base64.b64encode(glb).decode()
        response["provenance"] = provenance
    if status in ("FAILED", "CANCELED"):
        response["error"] = "Reconstruction failed at the provider; retained captures can be reviewed"
    return response
