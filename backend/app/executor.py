"""Sandboxed execution of generated build123d code.

Generated code must define:
  PARAMS: list[dict]  - parameter schema (name, label, value, unit, min, max)
  build(p: dict) -> Part - returns the solid for the given parameter values

Execution happens in a subprocess (crash isolation + timeout); the subprocess
tessellates the part and writes GLB / STEP / STL artifacts.
"""
from __future__ import annotations

import ast
import json
import os
import re
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

RUNNER = Path(__file__).parent / "runner.py"
TIMEOUT_S = 90
MAX_SOURCE_CHARS = 200_000

# Modules model code may import. build123d and math cover generated and template
# code; cad_ops_runtime is the project's own feature-history kernel.
ALLOWED_IMPORTS: dict[str, frozenset[str] | None] = {
    "build123d": None,  # any public name
    "math": None,
    "__future__": None,
    "cad_ops_runtime": frozenset({"apply_operation", "make_thread", "make_curve", "make_profile", "make_sweep", "make_revolve", "make_loft", "place_shape"}),
    # Standard-part generators (ISO / ASME tables ship inside the package; model code
    # passes sizes and lengths only).
    "bd_warehouse.thread": frozenset({"Thread", "IsoThread", "TrapezoidalThread", "AcmeThread", "MetricTrapezoidalThread"}),
    "bd_warehouse.gear": frozenset({"SpurGear", "SpurGearPlan", "InvoluteToothProfile"}),
    "bd_warehouse.fastener": frozenset({
        "ButtonHeadScrew", "ButtonHeadWithCollarScrew", "ChamferedWasher", "CheeseHeadScrew", "CheeseHeadWasher", "CounterSunkScrew",
        "DomedCapNut", "HeatSetNut", "HexHeadScrew", "HexHeadWithFlangeScrew", "HexNut", "HexNutWithFlange", "InternalToothLockWasher",
        "LowProfileScrew", "PanHeadScrew", "PanHeadWithCollarScrew", "PlainWasher", "RaisedCheeseHeadScrew", "RaisedCounterSunkOvalHeadScrew",
        "SetScrew", "SocketHeadCapScrew", "SquareNut", "UnchamferedHexagonNut"}),
    "bd_warehouse.bearing": frozenset({
        "SingleRowAngularContactBallBearing", "SingleRowCappedDeepGrooveBallBearing", "SingleRowCylindricalRollerBearing",
        "SingleRowDeepGrooveBallBearing", "SingleRowTaperedRollerBearing"}),
    "bd_warehouse.sprocket": frozenset({"Sprocket"}),
    "bd_warehouse.flange": frozenset({"BlindFlange", "LappedFlange", "SlipOnFlange", "SocketWeldFlange", "WeldNeckFlange"}),
    "bd_warehouse.pipe": frozenset({"Pipe"}),
    "bd_warehouse.open_builds": frozenset({
        "AluminumSpacer", "CBeamLinearRail", "EccentricSpacer", "FlexibleCoupler", "LockCollar", "MetricLeadScrew", "ShimWasher",
        "SpacerBlock", "StepperMotor", "VSlotLinearRail", "XtremeSolidVWheel", "AcmeAntiBacklashNutBlock8mm", "CBeamGantryPlate"}),
}
BANNED_NAMES = frozenset({
    "__import__", "eval", "exec", "compile", "open", "input", "breakpoint",
    "globals", "locals", "vars", "getattr", "setattr", "delattr", "memoryview",
    "help", "exit", "quit", "dir", "type", "super", "classmethod", "staticmethod",
})
# build123d re-exports file readers/writers; model code must only return geometry.
_FILE_IO_NAME = re.compile(r"^((import|export)_\w+|Mesher|Export[A-Z]\w*|Import[A-Z]\w*)$")
_SECRET_ENV = re.compile(r"KEY|TOKEN|SECRET|PASSWORD|CREDENTIAL|AUTH", re.IGNORECASE)


class ExecutionError(Exception):
    """Raised when generated code fails; message carries the traceback for LLM retry."""


@dataclass
class ExecutionResult:
    params: list[dict]
    glb: bytes


def _reject(node: ast.AST, message: str) -> None:
    line = getattr(node, "lineno", "?")
    raise ExecutionError(f"Generated code rejected at line {line}: {message}")


def validate_source(code: str) -> None:
    """Static guardrails before running LLM-generated code in the subprocess.

    The subprocess remains the crash/timeout boundary; this check keeps model
    code to geometry: whitelisted imports only, no dunder access, no builtins
    that reach files, other modules or interpreter internals.
    """
    if len(code) > MAX_SOURCE_CHARS:
        raise ExecutionError(f"Generated code is too long ({len(code)} characters)")
    try:
        tree = ast.parse(code)
    except SyntaxError as exc:
        raise ExecutionError(f"Generated code has a syntax error: {exc}") from exc

    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            for alias in node.names:
                root = alias.name.split(".")[0]
                if root not in ALLOWED_IMPORTS or ALLOWED_IMPORTS[root] is not None or "." in alias.name:
                    _reject(node, f"import of {alias.name!r} is not allowed")
        elif isinstance(node, ast.ImportFrom):
            module = node.module or ""
            if node.level or module not in ALLOWED_IMPORTS:
                _reject(node, f"import from {module or '.'!r} is not allowed")
            allowed = ALLOWED_IMPORTS[module]
            for alias in node.names:
                if allowed is not None and alias.name not in allowed:
                    _reject(node, f"{module}.{alias.name} is not allowed")
                if alias.name != "*" and _FILE_IO_NAME.match(alias.name):
                    _reject(node, f"file access through {alias.name!r} is not allowed")
        elif isinstance(node, ast.Name):
            if node.id in BANNED_NAMES:
                _reject(node, f"use of {node.id!r} is not allowed")
            if node.id.startswith("__") or _FILE_IO_NAME.match(node.id):
                _reject(node, f"name {node.id!r} is not allowed")
        elif isinstance(node, ast.Attribute):
            if node.attr.startswith("_") or _FILE_IO_NAME.match(node.attr):
                _reject(node, f"attribute {node.attr!r} is not allowed")
        elif isinstance(node, (ast.FunctionDef, ast.ClassDef)):
            if node.name.startswith("__"):
                _reject(node, f"definition {node.name!r} is not allowed")
        elif isinstance(node, (ast.Global, ast.Nonlocal, ast.AsyncFunctionDef, ast.Await)):
            _reject(node, f"{type(node).__name__} statements are not allowed")


def _subprocess_env() -> dict[str, str]:
    """Child environment without API keys or tokens (model code never needs them)."""
    return {k: v for k, v in os.environ.items() if not _SECRET_ENV.search(k)}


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

        try:
            proc = subprocess.run(
                [sys.executable, str(RUNNER), str(job_path)],
                capture_output=True, text=True, encoding="utf-8", errors="replace",
                timeout=TIMEOUT_S, env=_subprocess_env(), cwd=tmp,
            )
        except subprocess.TimeoutExpired as exc:
            raise ExecutionError(
                f"Model build exceeded {TIMEOUT_S} s and was stopped; simplify the "
                "geometry or reduce feature counts") from exc
        if proc.returncode != 0:
            raise ExecutionError(
                f"Model code failed (exit {proc.returncode}):\n"
                f"{proc.stderr[-4000:] if proc.stderr else proc.stdout[-4000:]}"
            )
        if not result_path.is_file() or not glb_path.is_file():
            raise ExecutionError("Model code finished without producing geometry")

        result = json.loads(result_path.read_text(encoding="utf-8"))
        return ExecutionResult(params=result["params"], glb=glb_path.read_bytes())
