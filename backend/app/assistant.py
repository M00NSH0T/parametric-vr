"""The headset's general AI assistant.

Anything typed or spoken that is not a local voice command lands here: a quick
question ("what are 10 mm in inches"), an engineering question, or a whole design
("design a working drone around a Raspberry Pi"). The model answers directly or
works through the same product tools the MCP server offers (exact CAD, the parts
library, placing, mating, driving and simulating parts in the connected headset),
then replies in a few short lines for the headset panel.

A request runs as a background job: POST /assistant starts it, GET /assistant/{id}
reports the steps taken so far and the reply, POST /assistant/{id}/stop ends it.
Headset commands are waited on until Unity acknowledges them, so the model only
sees what actually happened. Paid camera reconstruction (Meshy) is not offered.

Two engines answer (owner, 2026-12-14: "I like the option ... to be able to speak to Claude directly in my
headset"; personal use for now):
- claude: the official Claude Code program on this PC, signed in with the owner's own Claude plan, run headless
  (claude -p) per request. Its only tools are this workbench's, served on /assistant-mcp (see assistant_mcp.py),
  which runs every call through the same step recording and headset waiting as below. No API key is used.
- openai: the OpenAI Responses API with OPENAI_API_KEY (billed per call).

Conversations are kept per conversation id (the questions, the replies and, for Claude, its session id so a
follow-up resumes with the full context), written to backend/output/assistant_conversations so a backend restart
keeps them, and readable/restorable through /assistant/conversations/{id} so the headset saves them in projects.
"""
from __future__ import annotations

import ast
import asyncio
import copy
import json
import logging
import math
import os
import re
import shutil
import subprocess
import threading
import time
import uuid
from pathlib import Path

from fastapi import APIRouter, HTTPException, Request
from pydantic import BaseModel, Field

from . import runtime_control

log = logging.getLogger("parametricvr.assistant")
router = APIRouter(prefix="/assistant", tags=["AI assistant"])

MAX_TOOL_CALLS = 80          # per request; a full assembly takes a few dozen
MAX_SECONDS = 15 * 60        # per request
COMMAND_WAIT_S = 240         # same deadline the runtime bridge gives Unity
RESULT_CHARS = 9000          # tool output shown to the model
HISTORY_TURNS = 12           # earlier questions and replies sent with a request
SAVED_TURNS = 200            # questions and replies kept per conversation (and saved in projects)
# Tools the assistant is not given: paid reconstruction, and result polling it does itself.
EXCLUDED = {"workshop_acquisition", "workshop_result"}

JOBS: dict[str, dict] = {}
TASKS: dict[str, asyncio.Task] = {}
CONVERSATIONS: dict[str, dict] = {}
MAX_JOBS = 64
CONVERSATION_DIR = Path(__file__).resolve().parent.parent / "output" / "assistant_conversations"
CLAUDE_WORKDIR = Path(__file__).resolve().parent.parent / "output" / "claude_assistant"
CLAUDE_PROCS: dict[str, subprocess.Popen] = {}
# Owner requests for the app itself, made from the headset (owner, 2026-12-14: "yes, add the improvement tool").
# Development sessions read this file (AGENTS.md points to it) and tick requests off when they are handled.
REQUESTS_FILE = Path(__file__).resolve().parents[2] / "docs" / "corpus" / "HEADSET_REQUESTS.md"
REQUESTS_HEADER = """# Requests from the headset

Improvements the owner asked for while using the app, recorded by the headset AI (Ask AI) in the owner's words.
Development sessions: read the open items, treat each as an owner request (record it in
[technical requirements](TECHNICAL_REQUIREMENTS.md) when you act on it), and tick it off with what was done.

"""

SYSTEM = """You are the AI assistant inside ParametricVR, a VR CAD and robotics workbench on a Meta Quest 3. \
The owner talks or types to you from the headset. Your reply appears on a small floating panel, so it must be short and plain.

Answer anything: unit conversions, maths, engineering and materials questions, how to use the app, general knowledge. \
For a plain question, just answer; use the calculate tool for any arithmetic that matters (conversions, loads, ratios).

You can also build and change things in the owner's workspace with your tools:
- Exact CAD: cad_primitive, cad_features, cad_modify (holes, pockets, bosses, fillets, chamfers, mirror, patterns), cad_curve, cad_regenerate, cad_from_description.
- The parts library (about 300 editable real-world parts: motors, ESCs, propellers, Raspberry Pi boards, sensors, bearings, gears, fasteners, wheels...): \
search it with component_catalog, build parts with cad_component using its parameter names.
- The headset: workshop_import_model puts a backend model ID into the workspace (nothing appears until you import it), \
workshop_inspect shows what is there now, workshop_pose places parts (design-space metres at true size, Y up; at full size the owner \
is near the origin facing +Z; the snapshot's view.work_spot_m is a comfortable spot in front of them), workshop_view shrinks the owner \
to look closely (view only, nothing is resized; owner_size 1 is full size), workshop_mate joins parts, workshop_drive / workshop_physics / workshop_vehicle run mechanisms, \
workshop_analysis runs FEA/CFD, workshop_dimension edits dimensions.

When asked to design something:
1. Decide the architecture and the key real parts first (look them up in the catalogue), sized to work together \
(e.g. drone: frame size from propeller size, motor KV and thrust for the weight, battery, ESCs, flight controller or Pi).
2. Build the parts, import them, and lay them out sensibly together around the work spot, not on top of each other. \
Prefer library parts and exact CAD features over cad_from_description.
3. Check the workspace with workshop_inspect before you claim something is there.
4. Reply with what you built, the key numbers, and what is still missing or assumed. Be honest about limits: \
wiring, firmware and electronics behaviour are not simulated, and a library part's mounting holes are only as exact as its data.

Rules:
- Millimetres unless the owner uses other units; give inches in brackets when the workspace display unit is imperial.
- Never claim a step succeeded unless the tool result says it did. If a tool fails, adapt or say what failed.
- Change what is there instead of piling up copies. When the owner asks for a change, edit the existing part \
(workshop_dimension, cad_modify, workshop_pose) when it can express the change; when it cannot, build the replacement, \
check it is in the workspace, then delete the part it replaces with workshop_delete (deletes can be undone). \
Delete parts you built earlier in this conversation when a newer design supersedes them, and say what you removed. \
Never delete a part the owner made or imported unless they ask; if one is in the way, ask.
- Areas of interest: the owner can place translucent orbs (focus_areas in the snapshot). "Here", "this area", "there" and "this spot" mean \
the area with current=true (else the only one). Put new parts at its centre or on the surface point it lists (pose them there with \
workshop_pose; surface_point_cad_mm is the same point in that part's CAD frame for cad_features / cad_modify), keep what you add within \
its radius, and change the parts it lists rather than others. If the owner says "here" and there is no area, ask them to mark one \
(Area on the wrist menu) or say where.
- Do not save, load, undo or export unless asked. Never buy anything.
- Keep the final reply under about 120 words, no headings, no tables, no markdown. Lead with the direct answer.
- If the request is ambiguous and building the wrong thing would waste the owner's time, ask one short question instead.
- When the owner asks for a change to the app itself rather than to their design (a tool that should work differently, \
something missing, a bug, "note an improvement", "tell the developer"), record it with suggest_improvement in their own words, \
then say it is noted for the next development session. Do not try to change the app yourself."""

LOCAL_TOOLS = [
    {"type": "function", "function": {
        "name": "calculate",
        "description": "Evaluate an arithmetic expression exactly (Python syntax: + - * / ** %, parentheses, pi, e, "
                       "sqrt, sin, cos, tan, asin, acos, atan, atan2, radians, degrees, log, log10, exp, hypot, floor, ceil, round, abs, min, max). "
                       "Use it for conversions (10 / 25.4 = inches), loads, ratios and sizes.",
        "parameters": {"type": "object", "properties": {"expression": {"type": "string"}}, "required": ["expression"]}}},
    {"type": "function", "function": {
        "name": "component_catalog",
        "description": "Search the parts library by words in the kind, title, category or summary (e.g. 'motor', 'raspberry', "
                       "'propeller', 'battery'). Returns kinds with their parameters (name, default, min, max, unit) and standard sizes. "
                       "An empty search lists every kind briefly.",
        "parameters": {"type": "object", "properties": {"search": {"type": "string"}}, "required": ["search"]}}},
    {"type": "function", "function": {
        "name": "suggest_improvement",
        "description": "Record the owner's request for an improvement to the app itself (not to their design) for its developers. "
                       "Put the owner's own words in request; add what they were doing or what went wrong in context if it helps.",
        "parameters": {"type": "object", "properties": {"request": {"type": "string"}, "context": {"type": "string"}},
                       "required": ["request"]}}},
]

FRIENDLY = {
    "calculate": "Calculating", "component_catalog": "Searching the parts library", "suggest_improvement": "Noting your request",
    "cad_primitive": "Building a {template}", "cad_component": "Building {kind}", "cad_features": "Building a part with features",
    "cad_modify": "Adding a {feature.operation}", "cad_curve": "Building a curve", "cad_regenerate": "Rebuilding a part",
    "cad_from_description": "Designing “{prompt}”", "hardware_catalog": "Reading the hardware catalogue",
    "workshop_inspect": "Looking at the workspace", "workshop_import_model": "Placing the part in your workspace",
    "workshop_pose": "Arranging parts", "workshop_view": "Changing your size", "workshop_mate": "Joining parts", "workshop_select": "Selecting a part",
    "workshop_dimension": "Setting {parameter}", "workshop_delete": "Removing a part", "workshop_physics": "Physics: {action}",
    "workshop_drive": "Setting a {mode} drive", "workshop_vehicle": "Test drive: {action}", "workshop_analysis": "Running {kind}",
    "analysis_result": "Reading analysis results", "workshop_create": "Creating a {template}", "workshop_mount": "Making a mount",
    "store_read_page": "Reading a shop page", "store_saved_parts": "Checking saved parts and prices",
}


class AskRequest(BaseModel):
    text: str = Field(min_length=1, max_length=4000)
    conversation_id: str = Field(default="", max_length=64)
    runtime_id: str = Field(default="", max_length=64)
    engine: str = Field(default="", max_length=16)
    project: str = Field(default="", max_length=64)


class Turn(BaseModel):
    role: str = Field(pattern="^(user|assistant)$")
    content: str = Field(max_length=20000)


class ConversationIn(BaseModel):
    turns: list[Turn] = Field(default_factory=list, max_length=SAVED_TURNS * 2)
    claude_session: str = Field(default="", max_length=64)
    engine: str = Field(default="", max_length=16)


def model_name(engine: str = "openai") -> str:
    if engine == "claude":
        return os.environ.get("ASSISTANT_CLAUDE_MODEL", "opus")
    return os.environ.get("ASSISTANT_MODEL", "gpt-5.5")


def claude_path() -> str:
    """The Claude Code program on this PC (ASSISTANT_CLAUDE_PATH overrides)."""
    configured = os.environ.get("ASSISTANT_CLAUDE_PATH", "")
    if configured:
        return configured if Path(configured).is_file() else ""
    found = shutil.which("claude")
    if found:
        return found
    for candidate in (Path.home() / ".local" / "bin" / "claude.exe", Path.home() / ".local" / "bin" / "claude"):
        if candidate.is_file():
            return str(candidate)
    return ""


def engines() -> list[str]:
    found = []
    if os.environ.get("ASSISTANT_DISABLE_CLAUDE", "") != "1" and claude_path():
        found.append("claude")
    if os.environ.get("OPENAI_API_KEY"):
        found.append("openai")
    return found


def default_engine() -> str:
    found = engines()
    wanted = os.environ.get("ASSISTANT_ENGINE", "").lower()
    if wanted in found:
        return wanted
    return found[0] if found else ""


def available() -> bool:
    return bool(engines())


# ------------------------------------------------------------------ conversations
def _conversation_file(conversation_id: str) -> Path:
    return CONVERSATION_DIR / f"{conversation_id}.json"


def conversation(conversation_id: str) -> dict:
    """The stored conversation (turns, claude_session), loaded from disk after a restart."""
    found = CONVERSATIONS.get(conversation_id)
    if found is None:
        found = {"turns": [], "claude_session": "", "engine": ""}
        path = _conversation_file(conversation_id)
        if conversation_id.isalnum() and path.is_file():
            try:
                saved = json.loads(path.read_text(encoding="utf-8"))
                found.update(turns=list(saved.get("turns", []))[-SAVED_TURNS * 2:],
                             claude_session=str(saved.get("claude_session", "")), engine=str(saved.get("engine", "")))
            except (OSError, ValueError):
                log.warning("Could not read saved conversation %s", conversation_id)
        CONVERSATIONS[conversation_id] = found
    return found


def save_conversation(conversation_id: str) -> None:
    if not conversation_id.isalnum():
        return
    try:
        CONVERSATION_DIR.mkdir(parents=True, exist_ok=True)
        _conversation_file(conversation_id).write_text(json.dumps(CONVERSATIONS.get(conversation_id, {})), encoding="utf-8")
    except OSError:
        log.warning("Could not save conversation %s", conversation_id, exc_info=True)


def remember(conversation_id: str, question: str, reply: str) -> None:
    convo = conversation(conversation_id)
    convo["turns"].extend([{"role": "user", "content": question}, {"role": "assistant", "content": reply}])
    del convo["turns"][:-SAVED_TURNS * 2]
    save_conversation(conversation_id)


def _client():
    from openai import AsyncOpenAI
    return AsyncOpenAI(timeout=180, max_retries=2)


# ------------------------------------------------------------------ local tools
_MATH = {name: getattr(math, name) for name in (
    "sqrt", "sin", "cos", "tan", "asin", "acos", "atan", "atan2", "radians", "degrees",
    "log", "log10", "exp", "hypot", "floor", "ceil")}
_MATH.update(pi=math.pi, e=math.e, round=round, abs=abs, min=min, max=max)
_OPS = (ast.Expression, ast.BinOp, ast.UnaryOp, ast.Constant, ast.Name, ast.Load, ast.Call,
        ast.Add, ast.Sub, ast.Mult, ast.Div, ast.FloorDiv, ast.Mod, ast.Pow, ast.USub, ast.UAdd)


def _pow(base, exponent):
    # Bounded so 9**9**9 cannot hang the server.
    if abs(exponent) > 1000:
        raise ValueError("exponent too large")
    return base ** exponent


class _SafePow(ast.NodeTransformer):
    def visit_BinOp(self, node):
        self.generic_visit(node)
        if isinstance(node.op, ast.Pow):
            return ast.copy_location(ast.Call(func=ast.Name(id="_pow", ctx=ast.Load()), args=[node.left, node.right], keywords=[]), node)
        return node


def calculate(expression: str) -> dict:
    expression = (expression or "").replace("^", "**").strip()
    if len(expression) > 300:
        return {"error": "Expression too long"}
    try:
        tree = ast.parse(expression, mode="eval")
        for node in ast.walk(tree):
            if not isinstance(node, _OPS):
                raise ValueError(f"'{type(node).__name__}' is not allowed")
            if isinstance(node, ast.Name) and node.id not in _MATH:
                raise ValueError(f"unknown name '{node.id}'")
            if isinstance(node, ast.Call) and not (isinstance(node.func, ast.Name) and node.func.id in _MATH):
                raise ValueError("only the listed maths functions can be called")
            if isinstance(node, ast.Constant) and (isinstance(node.value, bool) or not isinstance(node.value, (int, float))):
                raise ValueError("only numbers are allowed")
        tree = ast.fix_missing_locations(_SafePow().visit(tree))
        value = eval(compile(tree, "<calc>", "eval"), {"__builtins__": {}}, {**_MATH, "_pow": _pow})
    except Exception as exc:  # noqa: BLE001 - report any bad expression back to the model
        return {"error": f"{type(exc).__name__}: {exc}"}
    if isinstance(value, float) and not math.isfinite(value):
        return {"error": "Result is not a finite number"}
    if isinstance(value, int) and abs(value) > 10 ** 60:
        value = float(value)
    return {"expression": expression, "value": value}


def component_catalog(search: str) -> dict:
    from .components import CATALOG
    words = [w for w in (search or "").lower().split() if w]
    found = []
    for kind, spec in CATALOG.items():
        text = " ".join(str(spec.get(k, "")) for k in ("title", "category", "section", "summary")).lower() + " " + kind
        if words and not all(w in text for w in words) and not any(w in kind for w in words):
            continue
        if not words:
            found.append(f"{kind}: {spec.get('title', kind)} ({spec.get('category', '')})")
            continue
        entry = {"kind": kind, "title": spec.get("title"), "category": spec.get("category"), "summary": spec.get("summary"),
                 "parameters": [{"name": p[0], "label": p[1], "default": p[2], "min": p[3], "max": p[4], "unit": p[5]}
                                for p in spec.get("params", ())]}
        if spec.get("sizes"):
            entry["sizes"] = [{"label": s[0], "values": s[1]} for s in spec["sizes"]][:12]
        found.append(entry)
    if not found:
        return {"matches": [], "note": "No kind matched; try a broader word, or an empty search for the full list."}
    return {"matches": found[:25] if words else found, "total": len(found)}


def _one_line(text: str, limit: int) -> str:
    return " ".join(str(text or "").split())[:limit]


def suggest_improvement(job: dict, request: str, context: str = "") -> dict:
    """Appends one open item to HEADSET_REQUESTS.md: date, project, engine, the owner's words, and context."""
    words = _one_line(request, 2000)
    if not words:
        return {"error": "Say what should be improved"}
    when = time.strftime("%Y-%m-%d %H:%M")
    where = f'project "{_one_line(job.get("project"), 64)}"' if job.get("project") else "no project open"
    line = f"- [ ] {when} · {where} · via {job.get('engine') or 'AI'}: {words}"
    if _one_line(context, 600):
        line += f" (context: {_one_line(context, 600)})"
    try:
        REQUESTS_FILE.parent.mkdir(parents=True, exist_ok=True)
        new = not REQUESTS_FILE.is_file()
        with REQUESTS_FILE.open("a", encoding="utf-8") as handle:
            if new:
                handle.write(REQUESTS_HEADER)
            handle.write(line + "\n")
    except OSError as exc:
        return {"error": f"Could not save the request on the PC: {exc}"}
    return {"recorded": words, "file": "docs/corpus/HEADSET_REQUESTS.md",
            "note": "Saved for the next development session; it is not changed in the app yet."}


# ------------------------------------------------------------------ MCP tools
def _deref(schema: dict) -> dict:
    """Inline $ref/$defs so every provider reads the parameters the same way."""
    defs = schema.get("$defs", {})

    def walk(node):
        if isinstance(node, dict):
            if "$ref" in node and node["$ref"].startswith("#/$defs/"):
                target = copy.deepcopy(defs.get(node["$ref"].split("/")[-1], {}))
                rest = {k: v for k, v in node.items() if k != "$ref"}
                return walk({**target, **rest})
            return {k: walk(v) for k, v in node.items() if k != "$defs"}
        if isinstance(node, list):
            return [walk(v) for v in node]
        return node
    return walk(schema)


_TOOLS: list[dict] | None = None
_RUNTIME_TOOLS: set[str] = set()


async def tool_specs() -> list[dict]:
    global _TOOLS
    if _TOOLS is None:
        from .mcp_server import mcp
        specs = []
        for tool in await mcp.list_tools():
            if tool.name in EXCLUDED:
                continue
            params = _deref(copy.deepcopy(tool.inputSchema or {"type": "object", "properties": {}}))
            if "runtime_id" in params.get("properties", {}):
                _RUNTIME_TOOLS.add(tool.name)
                params["properties"].pop("runtime_id")
                if "required" in params:
                    params["required"] = [r for r in params["required"] if r != "runtime_id"]
            params.pop("title", None)
            specs.append({"type": "function", "function": {
                "name": tool.name, "description": (tool.description or "")[:1000], "parameters": params}})
        _TOOLS = LOCAL_TOOLS + specs
    return _TOOLS


async def wait_for_command(job: dict, queued: dict) -> dict:
    """Unity runs headset commands one at a time; wait for its acknowledgement."""
    command_id = queued.get("command_id")
    deadline = time.monotonic() + COMMAND_WAIT_S
    while time.monotonic() < deadline:
        if job.get("stop"):
            return {"status": "stopped", "note": "The owner stopped the request"}
        state = runtime_control.result(command_id)
        if state["status"] in ("completed", "failed"):
            return {k: state.get(k) for k in ("status", "result", "error")}
        await asyncio.sleep(.25)
    return {"status": "timeout", "error": "The headset did not acknowledge within 4 minutes; inspect before retrying"}


async def run_tool(job: dict, name: str, args: dict) -> dict:
    if name == "calculate":
        return calculate(str(args.get("expression", "")))
    if name == "component_catalog":
        return component_catalog(str(args.get("search", "")))
    if name == "suggest_improvement":
        return suggest_improvement(job, str(args.get("request", "")), str(args.get("context", "")))
    if name in EXCLUDED:
        return {"error": f"{name} is not available to the assistant"}
    from .mcp_server import mcp
    await tool_specs()
    if name in _RUNTIME_TOOLS and job.get("runtime_id"):
        args = {**args, "runtime_id": job["runtime_id"]}
    try:
        result = await mcp._tool_manager.call_tool(name, args)
    except Exception as exc:  # noqa: BLE001 - every tool failure goes back to the model as text
        message = str(exc)
        return {"error": message[:1500] or type(exc).__name__}
    if isinstance(result, dict) and result.get("status") == "queued" and result.get("command_id"):
        return await wait_for_command(job, result)
    return result if isinstance(result, dict) else {"result": result}


async def tool_step(job: dict, name: str, args: dict) -> dict:
    """Runs one tool for a request and records it as a step the headset shows."""
    step = {"text": friendly(name, args), "tool": name, "status": "running"}
    job["steps"].append(step)
    job["thinking"] = False
    try:
        result = await run_tool(job, name, args)
    finally:
        job["thinking"] = True
    failed = bool(result.get("error")) or result.get("status") in ("failed", "timeout", "stopped")
    step["status"] = "failed" if failed else "done"
    if failed:
        step["error"] = str(result.get("error") or result.get("status"))[:200]
    return result


def clip_result(result: dict) -> str:
    output = json.dumps(result, default=str)
    return output[:RESULT_CHARS] + ("…(truncated)" if len(output) > RESULT_CHARS else "")


def friendly(name: str, args: dict) -> str:
    """A short progress line for the headset, e.g. 'Building brushless motor'."""
    template = FRIENDLY.get(name, name.replace("_", " ").capitalize())
    flat = dict(args)
    for key, value in args.items():
        if isinstance(value, dict):
            flat.update({f"{key}.{k}": v for k, v in value.items()})

    def fill(match):
        value = flat.get(match.group(1))
        return str(value).replace("_", " ")[:50] if value not in (None, "") else "part"
    return re.sub(r"\{([\w.]+)\}", fill, template).strip()[:90]


def _workspace(runtime_id: str) -> str:
    try:
        state = runtime_control.inspect(runtime_id) if runtime_id else None
    except Exception:  # noqa: BLE001
        state = None
    if not state:
        return "No headset is connected to this request; headset tools may fail."
    snapshot = dict(state.get("snapshot") or {})
    # The owner's areas of interest come first and are never cut off by the size limit below.
    areas = snapshot.pop("focus_areas", None) or []
    head = ""
    if areas:
        head = ("Areas of interest the owner marked (\"here\" / \"this area\" = current): "
                + json.dumps(areas, separators=(",", ":"), default=str)[:3000] + "\n")
    text = json.dumps(snapshot, separators=(",", ":"), default=str)
    return head + "Current workspace (headset snapshot): " + text[:6000] + ("…" if len(text) > 6000 else "")


# ------------------------------------------------------------------ the loop
def responses_tools(tools: list[dict]) -> list[dict]:
    """Chat-style tool specs in the Responses API's flat form. strict is off because MCP schemas do not meet
    strict mode's rules (every property required, no additional properties)."""
    return [{"type": "function", "name": t["function"]["name"], "description": t["function"].get("description", ""),
             "parameters": t["function"]["parameters"], "strict": False} for t in tools]


async def run(job_id: str) -> None:
    """One question, answered through the Responses API. gpt-5.5 refuses function tools together with a reasoning
    effort on /v1/chat/completions (HTTP 400, seen 2026-12-13), so the assistant uses /v1/responses, which keeps both.
    Each round continues from the previous response (previous_response_id), which carries the model's reasoning."""
    job = JOBS[job_id]
    history = conversation(job["conversation_id"])["turns"]
    instructions = SYSTEM + "\n\n" + _workspace(job["runtime_id"])
    pending: list[dict] = [*history[-HISTORY_TURNS * 2:], {"role": "user", "content": job["question"]}]
    previous = None
    started = time.monotonic()
    calls = 0
    try:
        client = _client()
        tools = responses_tools(await tool_specs())
        while True:
            if job.get("stop"):
                job.update(status="stopped", reply=job.get("reply") or "Stopped.")
                break
            if time.monotonic() - started > MAX_SECONDS:
                job.update(status="done", reply="I ran out of time on this one; here is where it stands: " + ", ".join(s["text"] for s in job["steps"][-5:]))
                break
            job["thinking"] = True
            kwargs = dict(model=model_name(), instructions=instructions, input=pending, max_output_tokens=16000)
            if previous:
                kwargs["previous_response_id"] = previous
            if calls < MAX_TOOL_CALLS:
                kwargs["tools"] = tools
            effort = os.environ.get("ASSISTANT_REASONING", "medium")
            if effort and model_name().startswith(("gpt-5", "o")):
                kwargs["reasoning"] = {"effort": effort}
            response = await client.responses.create(**kwargs)
            job["thinking"] = False
            previous = response.id
            usage = getattr(response, "usage", None)
            if usage is not None:
                job["tokens"] = job.get("tokens", 0) + (getattr(usage, "total_tokens", 0) or 0)
            tool_calls = [item for item in (response.output or []) if getattr(item, "type", None) == "function_call"]
            text = (getattr(response, "output_text", "") or "").strip()
            if not tool_calls:
                if not text and getattr(response, "status", "") == "incomplete":
                    text = "I ran out of room before answering; try asking for less at once."
                reply = text or "Done."
                job.update(status="done", reply=reply)
                remember(job["conversation_id"], job["question"], reply)
                break
            if text:
                job["note"] = text[:300]
            pending = []
            for call in tool_calls:
                calls += 1
                try:
                    args = json.loads(call.arguments or "{}")
                except json.JSONDecodeError:
                    args = {}
                result = await tool_step(job, call.name, args)
                pending.append({"type": "function_call_output", "call_id": call.call_id, "output": clip_result(result)})
                if job.get("stop"):
                    break
    except asyncio.CancelledError:
        job.update(status="stopped", reply=job.get("reply") or "Stopped.")
        raise
    except Exception as exc:  # noqa: BLE001 - the panel shows the reason
        log.warning("Assistant request failed: %s", type(exc).__name__, exc_info=True)
        message = getattr(exc, "message", None) or str(exc) or type(exc).__name__
        job.update(status="failed", error=f"The AI request failed: {message[:300]}")
    finally:
        job["thinking"] = False
        job["finished_at"] = time.time()
        TASKS.pop(job_id, None)


# ------------------------------------------------------------------ the Claude engine
CLAUDE_SYSTEM = SYSTEM + """

You run as Claude Code on the owner's PC, but your only tools are the workbench tools listed (named \
mcp__workbench__...). You cannot read files or run commands. Headset tools wait until the headset has done the \
work and return what happened. Each message from the owner ends with a snapshot of the workspace as it is now; \
trust it over your memory of earlier turns."""


def _claude_env() -> dict:
    """The PC's environment without anything that would redirect Claude Code away from the owner's own sign-in:
    no API key or token (those bill per call), no gateway URL, no settings inherited from a parent Claude session."""
    env = {k: v for k, v in os.environ.items()
           if not k.startswith(("ANTHROPIC_", "CLAUDE_CODE_", "CLAUDE_AGENT_SDK", "CLAUDECODE"))
           and k not in ("CLAUDE_EFFORT", "CLAUDE_PID")}
    env["MCP_TOOL_TIMEOUT"] = str((COMMAND_WAIT_S + 60) * 1000)
    env["MCP_TIMEOUT"] = "30000"
    return env


def claude_command(job: dict, mcp_url: str, session: str, resume: bool) -> list[str]:
    config = {"mcpServers": {"workbench": {"type": "http", "url": mcp_url, "headers": {"X-Assistant-Job": job["job_id"]}}}}
    command = [claude_path(), "-p", "--output-format", "stream-json", "--verbose",
               "--model", model_name("claude"), "--effort", os.environ.get("ASSISTANT_CLAUDE_EFFORT", "high"),
               "--mcp-config", json.dumps(config, separators=(",", ":")), "--strict-mcp-config",
               "--tools", "", "--allowedTools", "mcp__workbench", "--permission-mode", "dontAsk",
               "--setting-sources", "project", "--disable-slash-commands",
               "--system-prompt", CLAUDE_SYSTEM]
    command += ["--resume", session] if resume else ["--session-id", session]
    return command


def claude_prompt(job: dict, earlier: list[dict]) -> str:
    parts = []
    if earlier:
        lines = [("Owner: " if t["role"] == "user" else "You: ") + t["content"] for t in earlier[-HISTORY_TURNS * 2:]]
        parts.append("Earlier in this conversation (restored from the saved project):\n" + "\n".join(lines))
    parts.append(job["question"])
    parts.append(_workspace(job["runtime_id"]))
    return "\n\n".join(parts)


def _claude_once(job: dict, command: list[str], prompt: str) -> dict:
    """Runs one claude -p request (in a worker thread) and follows its stream: notes between tool calls go to the
    panel; the result message carries the reply."""
    CLAUDE_WORKDIR.mkdir(parents=True, exist_ok=True)
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    proc = subprocess.Popen(command, cwd=CLAUDE_WORKDIR, env=_claude_env(), stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, encoding="utf-8", errors="replace", creationflags=flags)
    CLAUDE_PROCS[job["job_id"]] = proc
    errors: list[str] = []
    threading.Thread(target=lambda: errors.extend(proc.stderr.read().splitlines()[-20:]), daemon=True).start()
    outcome = {"result": None, "is_error": False, "session": "", "cost": 0.0}
    try:
        proc.stdin.write(prompt)
        proc.stdin.close()
        for line in proc.stdout:
            try:
                event = json.loads(line)
            except ValueError:
                continue
            kind = event.get("type")
            if kind == "system" and event.get("session_id"):
                outcome["session"] = event["session_id"]
            elif kind == "assistant":
                texts = [b.get("text", "") for b in (event.get("message") or {}).get("content", []) if b.get("type") == "text"]
                if any(t.strip() for t in texts):
                    job["note"] = " ".join(t.strip() for t in texts if t.strip())[:300]
            elif kind == "result":
                outcome.update(result=event.get("result") or "", is_error=bool(event.get("is_error")),
                               session=event.get("session_id") or outcome["session"],
                               cost=float(event.get("total_cost_usd") or 0), subtype=event.get("subtype", ""))
        proc.wait(timeout=30)
    finally:
        if proc.poll() is None:
            proc.kill()
        CLAUDE_PROCS.pop(job["job_id"], None)
    outcome["returncode"] = proc.returncode
    outcome["stderr"] = "\n".join(errors)[-600:]
    return outcome


def _claude_failure(outcome: dict) -> str:
    text = (outcome.get("result") or outcome.get("stderr") or "").strip()
    lowered = text.lower()
    if "login" in lowered or "not logged in" in lowered or "invalid api key" in lowered:
        return "Claude Code on the PC is not signed in. Open a terminal, run claude, and sign in with /login."
    return (text or f"Claude Code stopped (exit {outcome.get('returncode')})")[:300]


async def run_claude(job_id: str) -> None:
    job = JOBS[job_id]
    convo = conversation(job["conversation_id"])
    started = time.monotonic()
    try:
        session = convo.get("claude_session") or ""
        resume = bool(session)
        for attempt in range(2):
            if not resume:
                session = str(uuid.uuid4())
            earlier = [] if resume else convo["turns"]
            command = claude_command(job, job["mcp_url"], session, resume)
            job["thinking"] = True
            outcome = await asyncio.wait_for(asyncio.to_thread(_claude_once, job, command, claude_prompt(job, earlier)),
                                             MAX_SECONDS)
            if job.get("stop"):
                job.update(status="stopped", reply=job.get("reply") or "Stopped.")
                return
            missing = resume and outcome["result"] is None and "no conversation found" in outcome["stderr"].lower()
            if missing and attempt == 0:
                resume = False                      # the saved session is not on this PC: start one with the turns
                continue
            break
        if outcome["result"] is None or outcome["is_error"]:
            job.update(status="failed", error=_claude_failure(outcome))
            return
        reply = outcome["result"].strip() or "Done."
        convo["claude_session"] = outcome.get("session") or session
        convo["engine"] = "claude"
        job.update(status="done", reply=reply, seconds=round(time.monotonic() - started, 1), claude_session=convo["claude_session"])
        remember(job["conversation_id"], job["question"], reply)
    except asyncio.TimeoutError:
        job.update(status="done", reply="I ran out of time on this one; here is where it stands: " + ", ".join(s["text"] for s in job["steps"][-5:]))
    except asyncio.CancelledError:
        job.update(status="stopped", reply=job.get("reply") or "Stopped.")
        raise
    except Exception as exc:  # noqa: BLE001 - the panel shows the reason
        log.warning("Claude request failed: %s", type(exc).__name__, exc_info=True)
        job.update(status="failed", error=f"Claude Code could not run: {str(exc)[:300] or type(exc).__name__}")
    finally:
        proc = CLAUDE_PROCS.pop(job_id, None)
        if proc is not None and proc.poll() is None:
            proc.kill()
        job["thinking"] = False
        job["finished_at"] = time.time()
        TASKS.pop(job_id, None)


def public(job: dict) -> dict:
    return {k: v for k, v in job.items() if k not in ("stop", "mcp_url")}


# ------------------------------------------------------------------ endpoints
@router.get("/status")
def status() -> dict:
    engine = default_engine()
    return {"available": available(), "engine": engine, "engines": engines(), "model": model_name(engine or "openai"),
            "note": "" if available() else "Install Claude Code on the PC (signed in), or set OPENAI_API_KEY, to use the assistant"}


def _mcp_url(request: Request | None) -> str:
    port = None
    if request is not None:
        port = (request.scope.get("server") or (None, None))[1]
    port = port or int(os.environ.get("PARAMETRICVR_BACKEND_PORT", "8000"))
    return f"http://127.0.0.1:{port}/assistant-mcp/"


@router.post("", status_code=202)
async def ask(req: AskRequest, request: Request = None) -> dict:
    found = engines()
    if not found:
        raise HTTPException(503, "The AI assistant needs Claude Code signed in on the PC, or an OpenAI key (OPENAI_API_KEY)")
    engine = req.engine.lower() if req.engine.lower() in found else default_engine()
    text = req.text.strip()
    if not text:
        raise HTTPException(422, "Ask a question or describe what to build")
    conversation_id = req.conversation_id if req.conversation_id.isalnum() else uuid.uuid4().hex
    runtime_id = req.runtime_id if req.runtime_id.isalnum() else ""
    for old in [k for k, j in JOBS.items() if j["status"] not in ("queued", "working")][:max(0, len(JOBS) - MAX_JOBS + 1)]:
        JOBS.pop(old, None)
    job_id = uuid.uuid4().hex
    JOBS[job_id] = dict(job_id=job_id, conversation_id=conversation_id, runtime_id=runtime_id, question=text,
                        status="working", steps=[], reply="", error="", note="", thinking=True, engine=engine,
                        project=_one_line(req.project, 64),
                        model=model_name(engine), started_at=time.time(), finished_at=None, mcp_url=_mcp_url(request))
    TASKS[job_id] = asyncio.create_task(run_claude(job_id) if engine == "claude" else run(job_id))
    return public(JOBS[job_id])


@router.get("/{job_id}")
def job_state(job_id: str) -> dict:
    job = JOBS.get(job_id)
    if job is None:
        raise HTTPException(404, "Unknown or expired request")
    return public(job)


@router.post("/{job_id}/stop")
def stop(job_id: str) -> dict:
    job = JOBS.get(job_id)
    if job is None:
        raise HTTPException(404, "Unknown or expired request")
    job["stop"] = True
    proc = CLAUDE_PROCS.get(job_id)
    if proc is not None and proc.poll() is None:
        proc.kill()
    task = TASKS.get(job_id)
    if task is not None and job.get("thinking") and job.get("engine") != "claude":
        task.cancel()
    return public(job)


def _check_id(conversation_id: str) -> None:
    if not conversation_id.isalnum() or len(conversation_id) > 64:
        raise HTTPException(422, "Conversation ids are letters and digits")


@router.get("/conversations/{conversation_id}")
def read_conversation(conversation_id: str) -> dict:
    _check_id(conversation_id)
    return {"conversation_id": conversation_id, **conversation(conversation_id)}


@router.put("/conversations/{conversation_id}")
def restore_conversation(conversation_id: str, body: ConversationIn) -> dict:
    """Puts back a conversation saved in a project, so follow-ups carry it. A Claude session id is kept only when
    Claude Code on this PC still has that session; otherwise the turns are sent with the next question."""
    _check_id(conversation_id)
    session = body.claude_session if re.fullmatch(r"[0-9a-fA-F-]{36}", body.claude_session or "") else ""
    CONVERSATIONS[conversation_id] = {"turns": [t.model_dump() for t in body.turns][-SAVED_TURNS * 2:],
                                      "claude_session": session, "engine": body.engine}
    save_conversation(conversation_id)
    return {"conversation_id": conversation_id, "turns": len(CONVERSATIONS[conversation_id]["turns"])}


@router.delete("/conversations/{conversation_id}")
def forget(conversation_id: str) -> dict:
    CONVERSATIONS.pop(conversation_id, None)
    if conversation_id.isalnum():
        _conversation_file(conversation_id).unlink(missing_ok=True)
    return {"forgotten": conversation_id}
