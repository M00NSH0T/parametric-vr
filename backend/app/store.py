"""Model store: keeps generated code + schema on disk so the headset can
regenerate and export models across server restarts."""
from __future__ import annotations

import json
import re
import threading
import uuid
from pathlib import Path

STORE_DIR = Path(__file__).resolve().parent.parent / "output" / "models"
_LOCK = threading.RLock()
_ID = re.compile(r"[A-Za-z0-9]{1,64}")


def _write_atomic(path: Path, text: str) -> None:
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_text(text, encoding="utf-8")
    temporary.replace(path)


def save(name: str, code: str, params: list[dict]) -> str:
    model_id = uuid.uuid4().hex[:12]
    with _LOCK:
        STORE_DIR.mkdir(parents=True, exist_ok=True)
        _write_atomic(STORE_DIR / f"{model_id}.py", code)
        _write_atomic(STORE_DIR / f"{model_id}.json",
                      json.dumps({"name": name, "params": params}, indent=2))
    return model_id


def load(model_id: str) -> tuple[str, str, list[dict]] | None:
    """Return (name, code, params) or None."""
    if not _ID.fullmatch(model_id):
        return None
    code_path = STORE_DIR / f"{model_id}.py"
    meta_path = STORE_DIR / f"{model_id}.json"
    with _LOCK:
        if not code_path.exists() or not meta_path.exists():
            return None
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        return meta["name"], code_path.read_text(encoding="utf-8"), meta["params"]


def update_params(model_id: str, params: list[dict]) -> None:
    if not _ID.fullmatch(model_id):
        return
    meta_path = STORE_DIR / f"{model_id}.json"
    with _LOCK:
        if meta_path.exists():
            meta = json.loads(meta_path.read_text(encoding="utf-8"))
            meta["params"] = params
            _write_atomic(meta_path, json.dumps(meta, indent=2))
