"""Project and export locations on the PC (owner, 2026-12-14: Google Drive or a LAN folder)."""
import json

import pytest
from fastapi.testclient import TestClient

from app import storage
from app.main import app

client = TestClient(app)


@pytest.fixture(autouse=True)
def isolated(tmp_path, monkeypatch):
    monkeypatch.setattr(storage, "CONFIG_FILE", tmp_path / "locations.json")
    monkeypatch.setattr(storage, "PC_ROOT", tmp_path / "Documents")
    (tmp_path / "Documents").mkdir()
    monkeypatch.setattr(storage, "_onedrive_root", lambda: None)
    monkeypatch.setattr(storage, "_google_drive_root", lambda: tmp_path / "My Drive")
    (tmp_path / "My Drive").mkdir()
    return tmp_path


def project(parts=2, turns=4):
    return json.dumps({"version": 1, "models": [{"id": str(i)} for i in range(parts)],
                       "chat": {"turns": [{"role": "user", "content": "x"}] * turns}})


def test_locations_include_this_pc_and_google_drive(isolated):
    found = {entry["id"]: entry for entry in client.get("/storage/locations").json()["locations"]}
    assert found["pc"]["available"] and found["gdrive"]["label"] == "Google Drive"
    assert found["gdrive"]["folder"].endswith("ParametricVR")


def test_save_list_and_open_a_project_in_google_drive(isolated):
    saved = client.put("/storage/gdrive/projects/Dragonfly v2", content=project())
    assert saved.status_code == 200, saved.text
    assert (isolated / "My Drive" / "ParametricVR" / "Projects" / "Dragonfly v2.pvr.json").is_file()
    listed = client.get("/storage/gdrive/projects").json()["projects"]
    assert listed[0]["name"] == "Dragonfly v2" and listed[0]["parts"] == 2 and listed[0]["exchanges"] == 2
    opened = client.get("/storage/gdrive/projects/Dragonfly v2")
    assert opened.status_code == 200 and json.loads(opened.content)["models"][1]["id"] == "1"


def test_names_and_contents_are_checked(isolated):
    assert client.put("/storage/pc/projects/..%5Cevil", content=project()).status_code in (400, 404)
    assert client.put("/storage/pc/projects/a<b", content=project()).status_code == 400
    assert client.put("/storage/pc/projects/Fine name", content=b"not json").status_code == 400
    assert client.put("/storage/pc/projects/Fine name", content=b'{"no":"models"}').status_code == 400
    assert not list((isolated / "Documents").rglob("*evil*"))


def test_add_a_lan_folder_then_remove_it(isolated):
    share = isolated / "nas share"
    assert client.post("/storage/locations", json={"path": str(isolated / "missing")}).status_code == 400
    share.mkdir()
    added = client.post("/storage/locations", json={"path": str(share), "label": "NAS"})
    assert added.status_code == 200, added.text
    location = added.json()
    assert location["label"] == "NAS" and location["kind"] == "folder" and location["available"]
    assert client.put(f"/storage/{location['id']}/projects/On the NAS", content=project(1, 0)).status_code == 200
    assert (share / "ParametricVR" / "Projects" / "On the NAS.pvr.json").is_file()
    assert client.delete("/storage/locations/pc").status_code == 404
    assert client.delete(f"/storage/locations/{location['id']}").status_code == 200
    assert all(entry["id"] != location["id"] for entry in client.get("/storage/locations").json()["locations"])


def test_exports_land_in_the_location_exports_folder(isolated):
    stl = b"solid x\nendsolid x\n"
    saved = client.post("/storage/gdrive/exports/Wing root.stl", content=stl)
    assert saved.status_code == 200, saved.text
    assert (isolated / "My Drive" / "ParametricVR" / "Exports" / "Wing_root.stl").read_bytes() == stl
    assert client.post("/storage/gdrive/exports/evil.exe", content=b"x").status_code == 400


def test_an_unreachable_location_says_so(isolated, monkeypatch):
    share = isolated / "gone"
    share.mkdir()
    location = client.post("/storage/locations", json={"path": str(share)}).json()
    import shutil; shutil.rmtree(share)
    reply = client.get(f"/storage/{location['id']}/projects")
    assert reply.status_code == 409 and "not reachable" in reply.json()["detail"]
