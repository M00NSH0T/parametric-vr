"""Regression tests for the 2026-12-06 review fixes (sandbox, export header,
acquisition file separation, wine-glass constraints, transcription errors)."""
import base64
import subprocess
import sys
import types

import pytest
from fastapi.testclient import TestClient

from app import acquisition, executor, store
from app.executor import ExecutionError, run_model_code, validate_source
from app.local_cad import LocalCadRequest, source as local_source
from app.main import app, content_disposition


@pytest.mark.parametrize("code", [
    "import os\n",
    "import build123d.exporters\n",
    "from pathlib import Path\n",
    "from . import store\n",
    "x = ().__class__.__mro__\n",
    "f = getattr(1, 'real')\n",
    "eval('1')\n",
    "from build123d import export_stl\n",
    "def build(p):\n    return p.export_step('x.step')\n",
    "from cad_ops_runtime import os\n",
    "def __init__():\n    pass\n",
])
def test_sandbox_rejects_escape_routes(code):
    with pytest.raises(ExecutionError):
        validate_source(code)


def test_sandbox_accepts_project_model_code():
    validate_source("from build123d import *\nfrom math import cos, sin, tan, acos, pi\n"
                    "from cad_ops_runtime import apply_operation\nPARAMS = []\n"
                    "def _pvr_base_1(p):\n    return Box(1, 1, 1)\n"
                    "def build(p):\n    return apply_operation(_pvr_base_1(p), 'mirror', {})\n")


def test_syntax_error_reported_as_execution_error():
    with pytest.raises(ExecutionError, match="syntax error"):
        validate_source("def build(p) return 1\n")


def test_timeout_becomes_execution_error(monkeypatch):
    def slow(*_args, **kwargs):
        raise subprocess.TimeoutExpired(cmd="runner", timeout=kwargs.get("timeout", 1))
    monkeypatch.setattr(executor.subprocess, "run", slow)
    with pytest.raises(ExecutionError, match="exceeded"):
        run_model_code("from build123d import *\nPARAMS = []\ndef build(p):\n    return Box(1,1,1)\n", None)


def test_subprocess_environment_drops_secrets(monkeypatch):
    monkeypatch.setenv("OPENAI_API_KEY", "fixture-secret")
    monkeypatch.setenv("SKETCHFAB_TOKEN", "fixture-secret")
    env = executor._subprocess_env()
    assert "OPENAI_API_KEY" not in env and "SKETCHFAB_TOKEN" not in env
    assert "PATH" in env or "Path" in env


@pytest.mark.parametrize("name", ["make a bracket", "make a bracket — 40 mm wide",
                                  "make a 3/4″ spacer", 'make a "clip"\nwith tab', ""])
def test_content_disposition_is_latin1_safe(name):
    header = content_disposition(name, "stl")
    header.encode("latin-1")  # Starlette would raise here before the fix
    assert header.startswith('attachment; filename="') and "filename*=UTF-8''" in header
    assert "\n" not in header and header.count('"') == 2


def test_export_of_unicode_named_model_succeeds(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path)
    client = TestClient(app)
    model = client.post("/models/local", json={"template": "box", "values": {}}).json()
    meta = tmp_path / f"{model['model_id']}.json"
    meta.write_text(meta.read_text(encoding="utf-8").replace('"box"', '"box — 3/4″ \\"clip\\""'), encoding="utf-8")
    response = client.get(f"/models/{model['model_id']}/export", params={"format": "stl"})
    assert response.status_code == 200, response.text
    assert "filename*=UTF-8''box%20%E2%80%94" in response.headers["content-disposition"]


def test_wine_glass_total_height_is_respected():
    with pytest.raises(ValueError, match="Stem height"):
        local_source(LocalCadRequest(template="wine_glass", values={"total_height": 100, "stem_height": 90}))
    code = local_source(LocalCadRequest(template="wine_glass", values={"total_height": 120, "stem_height": 80}))
    result = run_model_code(code, None)
    assert result.glb[:4] == b"glTF"


def _session(tmp_path, monkeypatch, status):
    monkeypatch.setattr(acquisition, "ROOT", tmp_path)
    sid = "a" * 32
    acquisition.write(dict(session_id=sid, status=status, query="motor", task_id="task", frames=[],
                           candidates=[], search_status="completed"))
    return sid


def test_saved_legacy_reconstruction_is_served_without_provider(tmp_path, monkeypatch):
    sid = _session(tmp_path, monkeypatch, "reconstructing")
    (tmp_path / sid / "model.glb").write_bytes(b"glTF-legacy-reconstruction")
    monkeypatch.delenv("MESHY_API_KEY", raising=False)
    monkeypatch.setattr(acquisition, "provider", lambda *_a, **_k: pytest.fail("provider must not be called"))
    response = TestClient(app).get(f"/acquisition/{sid}/reconstruction")
    assert response.status_code == 200, response.text
    assert base64.b64decode(response.json()["glb_b64"]) == b"glTF-legacy-reconstruction"
    assert (tmp_path / sid / "reconstruction.glb").exists()


def test_catalog_import_is_never_served_as_reconstruction(tmp_path, monkeypatch):
    sid = _session(tmp_path, monkeypatch, "imported")
    (tmp_path / sid / "model.glb").write_bytes(b"glTF-catalog")
    monkeypatch.delenv("MESHY_API_KEY", raising=False)
    response = TestClient(app).get(f"/acquisition/{sid}/reconstruction")
    assert response.status_code == 503  # needs the provider; does not return the catalog file


def test_uppercase_session_ids_resolve(tmp_path, monkeypatch):
    sid = _session(tmp_path, monkeypatch, "searching")
    assert TestClient(app).get(f"/acquisition/{sid.upper()}").status_code == 200


def test_transcription_provider_failure_is_502(monkeypatch):
    monkeypatch.setenv("OPENAI_API_KEY", "fixture-only")

    class Broken:
        def __init__(self, *a, **k):
            self.audio = types.SimpleNamespace(transcriptions=types.SimpleNamespace(create=self.fail))

        @staticmethod
        def fail(**_kwargs):
            raise RuntimeError("provider down")

    monkeypatch.setitem(sys.modules, "openai", types.SimpleNamespace(OpenAI=Broken))
    response = TestClient(app).post("/transcribe", content=b"RIFF" + b"\0" * 200)
    assert response.status_code == 502
