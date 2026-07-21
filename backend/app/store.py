"""Model store: keeps generated code + schema on disk so the headset can
regenerate and export models across server restarts."""
from __future__ import annotations

import json
import uuid
from pathlib import Path

STORE_DIR = Path(__file__).resolve().parent.parent / "output" / "models"


def save(name: str, code: str, params: list[dict]) -> str:
    model_id = uuid.uuid4().hex[:12]
    STORE_DIR.mkdir(parents=True, exist_ok=True)
    (STORE_DIR / f"{model_id}.py").write_text(code, encoding="utf-8")
    (STORE_DIR / f"{model_id}.json").write_text(
        json.dumps({"name": name, "params": params}, indent=2), encoding="utf-8")
    return model_id


def load(model_id: str) -> tuple[str, str, list[dict]] | None:
    """Return (name, code, params) or None."""
    if not model_id.isalnum():
        return None
    code_path = STORE_DIR / f"{model_id}.py"
    meta_path = STORE_DIR / f"{model_id}.json"
    if not code_path.exists() or not meta_path.exists():
        return None
    meta = json.loads(meta_path.read_text(encoding="utf-8"))
    return meta["name"], code_path.read_text(encoding="utf-8"), meta["params"]


def update_params(model_id: str, params: list[dict]) -> None:
    meta_path = STORE_DIR / f"{model_id}.json"
    if meta_path.exists():
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        meta["params"] = params
        meta_path.write_text(json.dumps(meta, indent=2), encoding="utf-8")
