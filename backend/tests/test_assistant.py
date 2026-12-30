"""Headset AI assistant: answers, tools, headset commands, stopping, saved conversations, the Claude engine,
and voice clip checks.

The AI providers are replaced by scripted fakes (Claude Code is never launched), so these tests make no paid calls
and use none of the owner's plan.
"""
import array
import asyncio
import io
import json
import math
import threading
import time
import wave
from types import SimpleNamespace

import pytest
from fastapi.testclient import TestClient

from app import assistant, runtime_control
from app.main import app


class FakeResponses:
    """Plays back scripted Responses API replies: a list of (text, [(tool name, args), ...])."""
    def __init__(self, script, seen):
        self.script, self.seen = list(script), seen

    async def create(self, **kwargs):
        self.seen.append(kwargs)
        content, calls = self.script.pop(0)
        output = [SimpleNamespace(type="function_call", call_id=f"call{len(self.seen)}_{i}", name=name, arguments=json.dumps(args))
                  for i, (name, args) in enumerate(calls)]
        return SimpleNamespace(id=f"resp{len(self.seen)}", output=output, output_text=content, status="completed",
                               usage=SimpleNamespace(total_tokens=10))


@pytest.fixture(autouse=True)
def isolated(monkeypatch, tmp_path):
    """No test launches the real Claude Code, and saved conversations go to a temporary folder."""
    monkeypatch.setenv("ASSISTANT_DISABLE_CLAUDE", "1")
    monkeypatch.delenv("ASSISTANT_ENGINE", raising=False)
    monkeypatch.setattr(assistant, "CONVERSATION_DIR", tmp_path / "conversations")
    monkeypatch.setattr(assistant, "CONVERSATIONS", {})


@pytest.fixture
def fake_ai(monkeypatch):
    monkeypatch.setenv("OPENAI_API_KEY", "test-not-a-key")
    monkeypatch.setenv("PARAMETRICVR_PRICE_REFRESH", "0")
    seen = []

    def install(script):
        responses = FakeResponses(script, seen)
        monkeypatch.setattr(assistant, "_client", lambda: SimpleNamespace(responses=responses))
        return seen
    return install


async def _ask(text, conversation_id="", runtime_id="", stop_after_first_step=False, engine=""):
    job = await assistant.ask(assistant.AskRequest(text=text, conversation_id=conversation_id, runtime_id=runtime_id, engine=engine))
    job_id = job["job_id"]
    if stop_after_first_step:
        for _ in range(400):
            if assistant.JOBS[job_id]["steps"]:
                break
            await asyncio.sleep(.025)
        assistant.stop(job_id)
    task = assistant.TASKS.get(job_id)
    if task is not None:
        await asyncio.wait_for(task, 20)
    return assistant.job_state(job_id)


def ask(text, **kwargs):
    return asyncio.run(_ask(text, **kwargs))


def test_question_uses_the_calculator_and_keeps_the_conversation(fake_ai):
    seen = fake_ai([
        ("", [("calculate", {"expression": "10/25.4"})]),
        ("10 mm is 0.3937 in.", []),
        ("20 mm is 0.7874 in.", []),
    ])
    done = ask("what are 10mm in inches")
    assert done["status"] == "done" and done["reply"] == "10 mm is 0.3937 in."
    assert done["steps"] == [{"text": "Calculating", "tool": "calculate", "status": "done"}]
    tool_output = seen[1]["input"][-1]
    assert tool_output["type"] == "function_call_output" and json.loads(tool_output["output"])["value"] == pytest.approx(0.393700787)
    # The second round continues the first response (keeps its reasoning) and still asks for reasoning.
    assert seen[1]["previous_response_id"] == "resp1" and seen[0]["reasoning"] == {"effort": "medium"}
    # Every product tool is offered except paid reconstruction; runtime_id is filled in by the server.
    names = {t["name"] for t in seen[0]["tools"]}
    assert {"calculate", "component_catalog", "cad_component", "workshop_import_model"} <= names
    assert "workshop_acquisition" not in names and "workshop_result" not in names
    assert all("runtime_id" not in t["parameters"].get("properties", {}) for t in seen[0]["tools"])
    assert all("$ref" not in json.dumps(t["parameters"]) and t["strict"] is False for t in seen[0]["tools"])
    # A follow-up in the same conversation carries the earlier exchange.
    ask("and 20?", conversation_id=done["conversation_id"])
    history = [m["content"] for m in seen[2]["input"] if m.get("role") in ("user", "assistant")]
    assert "previous_response_id" not in seen[2]  # a new question starts a fresh response chain
    assert history == ["what are 10mm in inches", "10 mm is 0.3937 in.", "and 20?"]


def test_design_waits_for_the_headset_to_acknowledge(fake_ai):
    seen = fake_ai([
        ("Starting with the board.", [("component_catalog", {"search": "raspberry"}),
                                      ("workshop_create", {"template": "box"})]),
        ("Placed a box and found the Pi.", []),
    ])
    stop = threading.Event()
    client = TestClient(app)
    client.post("/runtime/assistanttest/poll", json={"snapshot": {"models": []}, "results": []})

    def headset():  # a stand-in Unity runtime that runs each command it is handed
        while not stop.is_set():
            commands = client.post("/runtime/assistanttest/poll", json={"snapshot": {"models": []}, "results": []}).json()["commands"]
            for command in commands:
                client.post("/runtime/assistanttest/poll", json={"snapshot": {}, "results": [
                    {"command_id": command["command_id"], "result": {"created": command["payload"]["template"], "model_id": "m1"}}]})
            time.sleep(.05)
    worker = threading.Thread(target=headset, daemon=True)
    worker.start()
    try:
        done = ask("build me a pi case", runtime_id="assistanttest")
    finally:
        stop.set()
        worker.join(2)
    assert done["status"] == "done", done
    assert [s["text"] for s in done["steps"]] == ["Searching the parts library", "Creating a box"]
    results = [json.loads(m["output"]) for m in seen[1]["input"] if m.get("type") == "function_call_output"]
    assert "raspberry_pi_b" in [m["kind"] for m in results[0]["matches"]]
    assert results[1] == {"status": "completed", "result": {"created": "box", "model_id": "m1"}, "error": None}
    assert "Current workspace" in seen[0]["instructions"]


def test_stop_ends_a_request_waiting_on_the_headset(fake_ai):
    fake_ai([("", [("workshop_create", {"template": "box"})]), ("never reached", [])])
    TestClient(app).post("/runtime/assistantstop/poll", json={"snapshot": {}, "results": []})
    done = ask("make a box", runtime_id="assistantstop", stop_after_first_step=True)
    assert done["status"] == "stopped"
    assert done["steps"][0]["status"] == "failed"


def test_without_a_key_the_assistant_says_so(monkeypatch):
    monkeypatch.delenv("OPENAI_API_KEY", raising=False)  # and Claude Code is switched off by the isolated fixture
    client = TestClient(app)
    assert client.get("/assistant/status").json()["available"] is False
    response = client.post("/assistant", json={"text": "hello"})
    assert response.status_code == 503 and "OpenAI key" in response.json()["detail"]


def test_conversations_are_saved_and_can_be_restored(fake_ai):
    fake_ai([("10 mm is 0.3937 in.", [])])
    done = ask("what are 10mm in inches")
    cid = done["conversation_id"]
    client = TestClient(app)
    saved = client.get(f"/assistant/conversations/{cid}").json()
    assert [t["content"] for t in saved["turns"]] == ["what are 10mm in inches", "10 mm is 0.3937 in."]
    # A backend restart keeps it: the turns come back from disk.
    assistant.CONVERSATIONS.clear()
    assert len(assistant.conversation(cid)["turns"]) == 2
    # A project puts its chat back under its own id; a session id that is not a UUID is dropped.
    restored = client.put("/assistant/conversations/proj1", json={
        "turns": [{"role": "user", "content": "design a frame"}, {"role": "assistant", "content": "Built a frame."}],
        "claude_session": "not-a-session", "engine": "claude"})
    assert restored.status_code == 200 and restored.json()["turns"] == 2
    assert assistant.conversation("proj1")["claude_session"] == ""
    assert client.put("/assistant/conversations/bad-id", json={"turns": []}).status_code == 422
    client.delete("/assistant/conversations/proj1")
    assistant.CONVERSATIONS.clear()
    assert assistant.conversation("proj1")["turns"] == []


def test_instructions_ask_for_changes_not_copies():
    assert "instead of piling up copies" in assistant.SYSTEM
    assert "workshop_delete" in assistant.SYSTEM and "Never delete a part the owner made" in assistant.SYSTEM


@pytest.fixture
def fake_claude(monkeypatch):
    """Claude Code stands in as a function: it records each command and prompt and plays back scripted outcomes."""
    monkeypatch.delenv("ASSISTANT_DISABLE_CLAUDE", raising=False)
    monkeypatch.setattr(assistant, "claude_path", lambda: "claude-fake.exe")
    seen = []

    def install(outcomes):
        def once(job, command, prompt):
            seen.append({"command": command, "prompt": prompt})
            outcome = outcomes.pop(0)
            if callable(outcome):
                outcome = outcome(job)
            return {"result": None, "is_error": False, "session": "", "cost": 0.0, "returncode": 0, "stderr": "", **outcome}
        monkeypatch.setattr(assistant, "_claude_once", once)
        return seen
    return install


def test_claude_engine_is_the_default_and_resumes_its_session(fake_claude, monkeypatch):
    monkeypatch.delenv("OPENAI_API_KEY", raising=False)
    session = "0b6c3a52-9a51-4c1e-9d3e-2f6f1d7d0a11"
    seen = fake_claude([{"result": "Built a 200 mm frame.", "session": session},
                        {"result": "Made it 20 mm wider.", "session": session}])
    assert assistant.default_engine() == "claude"
    first = ask("design a frame around this drivetrain")
    assert first["status"] == "done" and first["engine"] == "claude" and first["reply"] == "Built a 200 mm frame."
    command = seen[0]["command"]
    assert command[:2] == ["claude-fake.exe", "-p"] and "--session-id" in command and "--resume" not in command
    # Only the workbench tools, no built-in file or shell tools, nothing that would prompt.
    assert command[command.index("--tools") + 1] == "" and command[command.index("--allowedTools") + 1] == "mcp__workbench"
    assert command[command.index("--permission-mode") + 1] == "dontAsk" and "--strict-mcp-config" in command
    config = json.loads(command[command.index("--mcp-config") + 1])["mcpServers"]["workbench"]
    assert config["url"].endswith("/assistant-mcp/") and config["headers"]["X-Assistant-Job"] == first["job_id"]
    assert "design a frame around this drivetrain" in seen[0]["prompt"] and "No headset" in seen[0]["prompt"]
    second = ask("make it wider", conversation_id=first["conversation_id"])
    assert second["reply"] == "Made it 20 mm wider."
    assert seen[1]["command"][seen[1]["command"].index("--resume") + 1] == session
    assert "Earlier in this conversation" not in seen[1]["prompt"]  # the resumed session already has it
    assert "mcp_url" not in second


def test_claude_starts_fresh_with_the_saved_turns_when_its_session_is_gone(fake_claude):
    seen = fake_claude([{"result": None, "returncode": 1, "stderr": "No conversation found with session ID: x"},
                        {"result": "Picked up where we left off.", "session": "11111111-2222-3333-4444-555555555555"}])
    client = TestClient(app)
    client.put("/assistant/conversations/proj2", json={
        "turns": [{"role": "user", "content": "design a frame"}, {"role": "assistant", "content": "Built a frame."}],
        "claude_session": "0b6c3a52-9a51-4c1e-9d3e-2f6f1d7d0a11", "engine": "claude"})
    done = ask("make it lighter", conversation_id="proj2")
    assert done["status"] == "done", done
    assert "--resume" in seen[0]["command"] and "--session-id" in seen[1]["command"]
    assert "Earlier in this conversation" in seen[1]["prompt"] and "Built a frame." in seen[1]["prompt"]
    assert assistant.conversation("proj2")["claude_session"] == "11111111-2222-3333-4444-555555555555"


def test_claude_sign_in_problems_are_explained(fake_claude):
    fake_claude([{"result": "Invalid API key · Please run /login", "is_error": True}])
    done = ask("hello")
    assert done["status"] == "failed" and "/login" in done["error"]


def test_claude_runs_on_the_owners_sign_in_not_an_api_key(monkeypatch):
    for name, value in {"ANTHROPIC_API_KEY": "sk-test", "ANTHROPIC_BASE_URL": "http://proxy", "CLAUDECODE": "1",
                        "CLAUDE_CODE_ENTRYPOINT": "x", "CLAUDE_CODE_OAUTH_TOKEN": "t", "PATH_EXTRA": "kept"}.items():
        monkeypatch.setenv(name, value)
    env = assistant._claude_env()
    assert not any(k.startswith(("ANTHROPIC_", "CLAUDE_CODE_")) or k == "CLAUDECODE" for k in env)
    assert env["PATH_EXTRA"] == "kept" and int(env["MCP_TOOL_TIMEOUT"]) > assistant.COMMAND_WAIT_S * 1000


def test_workbench_tools_endpoint_records_steps_for_the_request(fake_claude, monkeypatch):
    """Claude Code's tool calls arrive on /assistant-mcp and show on the headset panel as steps."""
    import httpx
    from mcp.server.streamable_http_manager import StreamableHTTPSessionManager
    from app import assistant_mcp
    calls = []

    async def through_endpoint(job_id):
        # A fresh session manager: a manager runs once, and the app's lifespan may already have run it in this process.
        manager = StreamableHTTPSessionManager(app=assistant_mcp.server, stateless=True, json_response=True)
        monkeypatch.setattr(assistant_mcp, "manager", manager)
        headers = {"X-Assistant-Job": job_id, "Accept": "application/json, text/event-stream"}
        transport = httpx.ASGITransport(app=assistant_mcp.http_app)
        async with manager.run(), httpx.AsyncClient(transport=transport, base_url="http://127.0.0.1") as client:
            async def rpc(method, params=None, job=job_id):
                body = {"jsonrpc": "2.0", "id": 1, "method": method, **({"params": params} if params else {})}
                return (await client.post("/", headers={**headers, "X-Assistant-Job": job}, json=body)).json()
            listed = await rpc("tools/list")
            called = await rpc("tools/call", {"name": "calculate", "arguments": {"expression": "10/25.4"}})
            stranger = await rpc("tools/call", {"name": "calculate", "arguments": {"expression": "1"}}, job="nope")
        return {t["name"] for t in listed["result"]["tools"]}, called, stranger

    def call_through_endpoint(job):
        calls.append(asyncio.run(through_endpoint(job["job_id"])))
        return {"result": "10 mm is 0.3937 in.", "session": "0b6c3a52-9a51-4c1e-9d3e-2f6f1d7d0a11"}
    fake_claude([call_through_endpoint])
    done = ask("10 mm in inches?")
    names, called, stranger = calls[0]
    assert {"calculate", "component_catalog", "workshop_delete", "cad_modify"} <= names and "workshop_acquisition" not in names
    assert json.loads(called["result"]["content"][0]["text"])["value"] == pytest.approx(0.393700787)
    assert "no longer running" in stranger["result"]["content"][0]["text"]
    assert done["steps"] == [{"text": "Calculating", "tool": "calculate", "status": "done"}]


def test_improvement_requests_are_recorded_for_the_developers(fake_ai, monkeypatch, tmp_path):
    requests = tmp_path / "HEADSET_REQUESTS.md"
    monkeypatch.setattr(assistant, "REQUESTS_FILE", requests)
    seen = fake_ai([("", [("suggest_improvement", {"request": "The hinge tool should snap\nto holes", "context": "mating a lid"})]),
                    ("Noted for the next development session.", [])])
    done = assistant.job_state(asyncio.run(_ask_job("note an improvement: the hinge tool should snap to holes", project="Gearbox v2")))
    assert done["reply"] == "Noted for the next development session."
    assert done["steps"] == [{"text": "Noting your request", "tool": "suggest_improvement", "status": "done"}]
    text = requests.read_text(encoding="utf-8")
    assert text.startswith("# Requests from the headset")
    item = text.strip().splitlines()[-1]
    assert item.startswith("- [ ] ") and 'project "Gearbox v2"' in item and "via openai" in item
    assert "The hinge tool should snap to holes (context: mating a lid)" in item  # one line, the owner's words
    assert "suggest_improvement" in {t["name"] for t in seen[0]["tools"]} and "suggest_improvement" in assistant.SYSTEM
    assert "error" in assistant.suggest_improvement({}, "   ")


async def _ask_job(text, project=""):
    job = await assistant.ask(assistant.AskRequest(text=text, project=project))
    await asyncio.wait_for(assistant.TASKS[job["job_id"]], 20)
    return job["job_id"]


def test_calculator_refuses_code_and_huge_powers():
    assert assistant.calculate("2**10")["value"] == 1024
    assert "error" in assistant.calculate("9**9**9")
    assert "error" in assistant.calculate("__import__('os').system('echo hi')")
    assert "error" in assistant.calculate("(1).__class__")
    assert assistant.calculate("atan2(1, 1) * 180 / pi")["value"] == pytest.approx(45)


def _wav(seconds, amplitude):
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as clip:
        clip.setnchannels(1)
        clip.setsampwidth(2)
        clip.setframerate(16000)
        clip.writeframes(array.array("h", [int(amplitude * 32767 * math.sin(i / 5)) for i in range(int(seconds * 16000))]).tobytes())
    return buffer.getvalue()


def test_voice_clips_that_are_taps_or_silence_never_reach_the_provider(monkeypatch):
    monkeypatch.setenv("OPENAI_API_KEY", "test-not-a-key")
    import openai

    def refuse(*args, **kwargs):
        raise AssertionError("the speech provider must not be called")
    monkeypatch.setattr(openai, "OpenAI", refuse)
    client = TestClient(app)
    tap = client.post("/transcribe", content=_wav(.1, .5), headers={"Content-Type": "audio/wav"})
    assert tap.status_code == 422 and "too short" in tap.json()["detail"]
    silent = client.post("/transcribe", content=_wav(2, .0005), headers={"Content-Type": "audio/wav"})
    assert silent.status_code == 200 and silent.json()["text"] == ""
