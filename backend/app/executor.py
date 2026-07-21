"""Sandboxed execution of generated build123d code.

Generated code must define:
  PARAMS: list[dict]  - parameter schema (name, label, value, unit, min, max)
  build(p: dict) -> Part - returns the solid for the given parameter values

Execution happens in a subprocess (crash isolation + timeout); the subprocess
tessellates the part and writes GLB / STEP / STL artifacts.
"""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

RUNNER = Path(__file__).parent / "runner.py"
TIMEOUT_S = 90


class ExecutionError(Exception):
    """Raised when generated code fails; message carries the traceback for LLM retry."""


@dataclass
class ExecutionResult:
    params: list[dict]
    glb: bytes


def validate_source(code: str) -> None:
    """Cheap guardrails before running LLM-generated code in the subprocess."""
    banned = ("subprocess", "socket", "urllib", "requests", "shutil",
              "os.system", "os.remove", "os.unlink", "eval(", "exec(",
              "__import__", "open(")
    lowered = code.lower()
    for token in banned:
        if token in lowered:
            raise ExecutionError(f"Generated code contains banned token: {token!r}")


def run_model_code(code: str, values: dict[str, float] | None,
                   export_step: Path | None = None,
                   export_stl: Path | None = None) -> ExecutionResult:
    """Execute model code in a subprocess and return schema + GLB bytes."""
    validate_source(code)

    with tempfile.TemporaryDirectory(prefix="pvr_") as tmp:
        tmp_path = Path(tmp)
        code_path = tmp_path / "model_code.py"
        code_path.write_text(code, encoding="utf-8")
        glb_path = tmp_path / "out.glb"
        result_path = tmp_path / "result.json"

        job = {
            "code_path": str(code_path),
            "values": values or {},
            "glb_path": str(glb_path),
            "step_path": str(export_step) if export_step else None,
            "stl_path": str(export_stl) if export_stl else None,
            "result_path": str(result_path),
        }
        job_path = tmp_path / "job.json"
        job_path.write_text(json.dumps(job), encoding="utf-8")

        proc = subprocess.run(
            [sys.executable, str(RUNNER), str(job_path)],
            capture_output=True, text=True, timeout=TIMEOUT_S,
        )
        if proc.returncode != 0:
            raise ExecutionError(
                f"Model code failed (exit {proc.returncode}):\n"
                f"{proc.stderr[-4000:] if proc.stderr else proc.stdout[-4000:]}"
            )

        result = json.loads(result_path.read_text(encoding="utf-8"))
        return ExecutionResult(params=result["params"], glb=glb_path.read_bytes())
