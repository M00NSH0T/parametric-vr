"""Executes every canned template through the sandboxed runner and checks
that a non-trivial GLB comes back, plus parameter overrides and validation."""
import pytest

from app import templates
from app.executor import ExecutionError, run_model_code, validate_source


@pytest.mark.parametrize("name,code", [
    ("socket wrench", templates.SOCKET_WRENCH),
    ("washer", templates.WASHER),
    ("hex bolt", templates.HEX_BOLT),
    ("wine glass", templates.WINE_GLASS),
])
def test_template_builds_glb(name, code):
    result = run_model_code(code, values=None)
    assert result.glb[:4] == b"glTF", f"{name}: not a GLB"
    assert len(result.glb) > 1000, f"{name}: suspiciously small GLB"
    assert len(result.params) >= 3


def test_parameter_override_changes_geometry():
    small = run_model_code(templates.WASHER, values={"outer_diameter": 10})
    large = run_model_code(templates.WASHER, values={"outer_diameter": 100})
    assert small.glb != large.glb
    assert next(p for p in large.params if p["name"] == "outer_diameter")["value"] == 100


def test_banned_tokens_rejected():
    with pytest.raises(ExecutionError):
        validate_source("import subprocess\n")
    with pytest.raises(ExecutionError):
        validate_source("f = open('x')\n")


def test_broken_code_raises():
    with pytest.raises(Exception):
        run_model_code("PARAMS = []\ndef build(p):\n    raise ValueError('boom')\n", values=None)
