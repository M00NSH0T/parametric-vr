"""LLM pipeline: natural-language description -> build123d code.

Tries Anthropic first, then OpenAI. Generated code is executed via the
sandboxed executor; on failure the traceback is fed back to the model for
up to MAX_ATTEMPTS repair rounds.
"""
from __future__ import annotations

import os
import re

from . import templates
from .executor import ExecutionError, ExecutionResult, run_model_code

MAX_ATTEMPTS = 3

SYSTEM_PROMPT = f"""You are a CAD engineer writing parametric models with the \
Python build123d library (algebra mode).

Output rules — follow them EXACTLY:
1. Reply with a single ```python code block and nothing else.
2. The module must define PARAMS: a list of dicts, each with keys
   name, label, value, unit, min, max (optional step).
   Allowed units: "mm", "cm", "m", "in", "deg", "count".
3. The module must define build(p) -> Part, where p maps parameter names to
   numeric values in the units declared in PARAMS. Convert inches with * 25.4.
4. Work in millimeters internally. Expose every meaningful dimension the user
   might want to tweak as a parameter with sensible min/max.
5. Use only build123d and the Python standard math module. No file access,
   no network, no other imports.
6. Build solids with algebra mode: Box, Cylinder, Cone, Sphere, Torus,
   RegularPolygon + extrude, Polyline + make_face + revolve, boolean + - &,
   Pos(...) * shape and Rot(...) * shape for placement, fillet/chamfer on edges.
7. The part should be watertight and 3D-printable at the default values.

{templates.few_shot_examples()}
"""

_CODE_FENCE = re.compile(r"```(?:python)?\s*\n(.*?)```", re.S)


class LlmUnavailable(Exception):
    pass


def _extract_code(text: str) -> str:
    m = _CODE_FENCE.search(text)
    return (m.group(1) if m else text).strip()


def _chat_anthropic(messages: list[dict]) -> str:
    import anthropic
    client = anthropic.Anthropic()
    resp = client.messages.create(
        model=os.environ.get("ANTHROPIC_MODEL", "claude-sonnet-4-5"),
        max_tokens=4000,
        system=SYSTEM_PROMPT,
        messages=messages,
    )
    return resp.content[0].text


def _chat_openai(messages: list[dict]) -> str:
    from openai import OpenAI
    client = OpenAI()
    resp = client.chat.completions.create(
        model=os.environ.get("OPENAI_MODEL", "gpt-4o"),
        max_tokens=4000,
        messages=[{"role": "system", "content": SYSTEM_PROMPT}, *messages],
    )
    return resp.choices[0].message.content


def _chat(messages: list[dict]) -> str:
    if os.environ.get("ANTHROPIC_API_KEY"):
        return _chat_anthropic(messages)
    if os.environ.get("OPENAI_API_KEY"):
        return _chat_openai(messages)
    raise LlmUnavailable("No ANTHROPIC_API_KEY or OPENAI_API_KEY configured")


def llm_available() -> bool:
    return bool(os.environ.get("ANTHROPIC_API_KEY") or os.environ.get("OPENAI_API_KEY"))


def generate_model_code(prompt: str) -> tuple[str, ExecutionResult]:
    """Generate, execute and (if needed) repair build123d code for a prompt.

    Returns (code, execution_result). Raises ExecutionError if all attempts fail.
    """
    messages: list[dict] = [{
        "role": "user",
        "content": f"Create a parametric model of: {prompt}",
    }]

    last_error: Exception | None = None
    for _attempt in range(MAX_ATTEMPTS):
        reply = _chat(messages)
        code = _extract_code(reply)
        try:
            result = run_model_code(code, values=None)
            return code, result
        except (ExecutionError, Exception) as exc:  # noqa: BLE001 - feed anything back
            last_error = exc
            messages.append({"role": "assistant", "content": reply})
            messages.append({
                "role": "user",
                "content": "That code failed with the error below. Fix it and "
                           "reply with the complete corrected code block only.\n\n"
                           f"{exc}",
            })

    raise ExecutionError(f"All {MAX_ATTEMPTS} attempts failed. Last error:\n{last_error}")
