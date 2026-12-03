"""Exercise the spoken/typed command entry point with fixture provider replies."""
import json
from types import SimpleNamespace

import pytest
from fastapi.testclient import TestClient

from app import feature_assistant, store
from app.main import app


PART = {
    "name": "Hinge plate",
    "unit": "in",
    "base": {"kind": "box", "width": 1, "length": 1, "height": 0.125},
    "features": [{"kind": "hole", "diameter": 0.255}],
}
PROMPT = "Make a one inch square plate, 0.125 inches thick, with a 0.255 inch hole."


class FakeProvider(SimpleNamespace):
    def __enter__(self):
        return self

    def __exit__(self, *_):
        return False


@pytest.mark.parametrize("provider", ["openai", "claude", "grok"])
def test_cad_part_command_creates_dimensioned_model(provider, tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    monkeypatch.setenv("CAD_FEATURE_PROVIDER", provider)
    monkeypatch.setenv(feature_assistant.PROVIDER_KEYS[provider], "test-key")

    def responses_create(**request):
        assert request["input"] == PROMPT
        assert request["tools"][0]["name"] == "create_cad_part"
        return SimpleNamespace(output=[SimpleNamespace(
            type="function_call", name="create_cad_part", arguments=json.dumps(PART)
        )])

    def openai_client(**options):
        assert options.get("base_url") == (
            "https://api.x.ai/v1" if provider == "grok" else None
        )
        return FakeProvider(responses=SimpleNamespace(create=responses_create))

    def messages_create(**request):
        assert request["messages"] == [{"role": "user", "content": PROMPT}]
        assert request["tools"][0]["name"] == "create_cad_part"
        return SimpleNamespace(content=[SimpleNamespace(
            type="tool_use", name="create_cad_part", input=PART
        )])

    def claude_client(**_options):
        return FakeProvider(messages=SimpleNamespace(create=messages_create))

    monkeypatch.setattr(feature_assistant.openai, "OpenAI", openai_client)
    monkeypatch.setattr(feature_assistant.anthropic, "Anthropic", claude_client)

    response = TestClient(app).post("/generate", json={"prompt": f"CAD part, {PROMPT}"})
    assert response.status_code == 200, response.text
    params = {p["name"]: p for p in response.json()["parameters"]}
    assert params["feature_1_diameter"]["value"] == 0.255
    assert params["feature_1_diameter"]["unit"] == "in"
    assert store.load(response.json()["model_id"]) is not None


def test_unsupported_command_returns_provider_clarification(tmp_path, monkeypatch):
    monkeypatch.setattr(store, "STORE_DIR", tmp_path / "models")
    monkeypatch.setenv("CAD_FEATURE_PROVIDER", "openai")
    monkeypatch.setenv("OPENAI_API_KEY", "test-key")

    def create(**_request):
        return SimpleNamespace(output=[], output_text="What diameter is the hole?")

    monkeypatch.setattr(feature_assistant.openai, "OpenAI", lambda **_options:
                        FakeProvider(responses=SimpleNamespace(create=create)))
    response = TestClient(app).post("/generate", json={"prompt": "CAD part. Make a hole."})
    assert response.status_code == 422
    assert response.json()["detail"] == "What diameter is the hole?"
    assert not store.STORE_DIR.exists()
