"""Store-page import, spec sheets, saved parts with weekly prices, and 3MF exports (no network)."""
import io
import json
import zipfile
import zlib
from datetime import datetime, timedelta, timezone

import pytest
from fastapi.testclient import TestClient

from app import exports, shop
from app.main import app

client = TestClient(app)

BEARING = """<html><head><title>608ZZ bearing</title>
<script type="application/ld+json">{"@context":"https://schema.org","@type":"Product","name":"608ZZ Ball Bearing 8x22x7mm (10 pack)",
"sku":"B608","brand":{"@type":"Brand","name":"Acme"},"offers":{"@type":"Offer","price":"8.99","priceCurrency":"USD"}}</script></head>
<body><table><tr><th>Inner Diameter</th><td>8 mm</td></tr><tr><th>Outer Diameter</th><td>22 mm</td></tr><tr><th>Width</th><td>7 mm</td></tr></table>
<a href="/files/608-datasheet.pdf">Datasheet</a> <a href="/cad/608.step">STEP model</a></body></html>"""

STEPPER = """<html><head><meta property="og:title" content="NEMA 17 Stepper Motor 42x40mm 1.7A">
<meta property="product:price:amount" content="13.50"><meta property="product:price:currency" content="USD"></head>
<body><ul><li>Shaft Diameter: 5mm</li><li>Shaft Length: 22mm</li><li>Body Length: 40mm</li></ul></body></html>"""

GEAR = """<html><head><title>Spur Gear Module 1 30 Teeth 8mm Bore for NEMA 17 | Shop</title></head><body>
<h1>Spur Gear Module 1 30 Teeth 8mm Bore for NEMA 17</h1><p>Price: $4.20</p>
<dl><dt>Module</dt><dd>1</dd><dt>Number of Teeth</dt><dd>30</dd><dt>Bore</dt><dd>8 mm</dd><dt>Face Width</dt><dd>10 mm</dd></dl></body></html>"""

SERVO = """<html><head><meta property="og:title" content="MG90S Metal Gear Micro Servo"><meta itemprop="price" content="5.95">
<meta itemprop="priceCurrency" content="USD"></head><body></body></html>"""

ENCLOSURE = """<html><head><title>Project enclosure</title></head><body><h1>ABS project enclosure</h1>
<p>Dimensions: 50 x 30 x 20 mm</p><span itemprop="price">£3.10</span></body></html>"""


@pytest.fixture(autouse=True)
def isolated(tmp_path, monkeypatch):
    monkeypatch.setattr(shop, "ROOT", tmp_path)
    monkeypatch.setattr(shop, "PARTS", tmp_path / "parts.json")
    monkeypatch.setattr(shop, "PRICES", tmp_path / "prices.json")
    monkeypatch.setattr(shop, "INBOX", tmp_path / "inbox.json")
    monkeypatch.setattr(exports, "ROOT", tmp_path / "exports")
    monkeypatch.setattr(shop, "tracked_links", lambda: {p["url"]: p["name"] for p in shop._read(shop.PARTS, []) if p.get("url")})


def draft(html, url="https://shop.example.com/p/1", kind=None):
    r = client.post("/shop/fetch", json=dict(url=url, html=html, kind=kind))
    assert r.status_code == 200, r.text
    return r.json()


def test_bearing_page_gives_price_links_and_exact_size():
    d = draft(BEARING)
    assert d["name"].startswith("608ZZ") and d["price"] == 8.99 and d["currency"] == "USD" and d["vendor"] == "shop.example.com"
    assert d["kind"] == "ball_bearing" and d["category"] == "Bearings"
    assert d["values"]["inner_diameter"] == 8 and d["values"]["diameter"] == 22 and d["values"]["height"] == 7
    assert {"inner_diameter", "diameter", "height"} <= set(d["from_page"]) and not d["needs_review"]
    assert d["spec_links"][0]["url"] == "https://shop.example.com/files/608-datasheet.pdf"
    assert d["cad_links"][0]["url"].endswith("/cad/608.step")


def test_stepper_gear_servo_and_envelope_pages():
    s = draft(STEPPER)
    assert s["kind"] == "nema_stepper" and s["price"] == 13.5 and s["from_size"].startswith("NEMA 17")
    assert s["values"]["width"] == pytest.approx(42.3) and s["values"]["height"] == 40 and s["values"]["shaft_length"] == 22
    assert "shaft_length" in s["from_page"]
    g = draft(GEAR)
    assert g["kind"] == "gear_spur", "the product is the gear, not the motor it is for"
    assert (g["values"]["module"], g["values"]["teeth"], g["values"]["bore_diameter"], g["values"]["height"]) == (1, 30, 8, 10)
    assert g["price"] == 4.2 and "check" in g["price_source"]
    v = draft(SERVO)
    assert v["kind"] == "micro_servo" and v["from_size"].startswith("MG90S") and v["price"] == 5.95
    e = draft(ENCLOSURE)
    assert e["kind"] is None and e["template"] == "box" and e["values"] == dict(width=50, depth=30, height=20)
    assert e["price"] == 3.1 and e["currency"] == "GBP"


def test_spec_sheet_pdf_text_and_scan():
    content = b"BT /F1 12 Tf 72 700 Td (Deep groove bearing 6001) Tj T* (Outer Diameter: 28 mm) Tj T* (Bore: 12 mm) Tj T* (Width: 8 mm) Tj ET"
    stream = zlib.compress(content)
    pdf = (b"%PDF-1.4\n1 0 obj << /Length " + str(len(stream)).encode() + b" /Filter /FlateDecode >>\nstream\n" + stream
           + b"\nendstream\nendobj\ntrailer << >>\n%%EOF")
    assert "Outer Diameter: 28 mm" in shop.pdf_text(pdf)
    import base64
    r = client.post("/shop/spec", json=dict(pdf_b64=base64.b64encode(pdf).decode(), name="Bearing 6001", product_url="https://shop.example.com/b"))
    assert r.status_code == 200, r.text
    d = r.json()
    assert d["kind"] == "ball_bearing" and (d["values"]["diameter"], d["values"]["inner_diameter"], d["values"]["height"]) == (28, 12, 8)
    assert d["text_found"] and d["url"] == "https://shop.example.com/b"
    scan = b"%PDF-1.4\n1 0 obj << /Length 4 /Subtype /Image >>\nstream\nABCD\nendstream\nendobj\n%%EOF"
    r = client.post("/shop/spec", json=dict(pdf_b64=base64.b64encode(scan).decode(), name="Motor drawing"))
    assert r.status_code == 200 and not r.json()["text_found"] and "Read with AI" in r.json()["notes"][0]


def test_saved_parts_compare_and_weekly_prices(monkeypatch):
    a = draft(BEARING, "https://a.example.com/608")
    b = draft(BEARING.replace("8.99", "6.49"), "https://b.example.com/608")
    for d in (a, b):
        r = client.post("/shop/parts", json=dict(url=d["url"], name=d["name"], vendor=d["vendor"], category=d["category"], kind=d["kind"],
                                                 values=d["values"], price=d["price"], currency=d["currency"]))
        assert r.status_code == 201, r.text
    parts = client.get("/shop/parts").json()["parts"]
    assert [p["price"] for p in parts] == [6.49, 8.99] and parts[0]["cheapest"] and not parts[1]["cheapest"]
    assert parts[0]["price_history"][0]["price"] == 6.49
    # A week later the price is re-read; a shop that refuses robots is reported, not worked around.
    pages = {"https://a.example.com/608": (BEARING.replace("8.99", "5.99"), 200), "https://b.example.com/608": ("<html>captcha</html>", 503)}
    monkeypatch.setattr(shop, "fetch", lambda url: (pages[url][0].encode(), "text/html", url, pages[url][1]))
    assert client.post("/shop/refresh").json()["checked"] == 0, "nothing is due yet"
    old = (datetime.now(timezone.utc) - timedelta(days=8)).isoformat()
    prices = json.loads(shop.PRICES.read_text())
    for record in prices.values():
        record["checked"] = old
        record["history"][0]["date"] = old[:10]
    shop.PRICES.write_text(json.dumps(prices))
    assert client.post("/shop/refresh").json()["checked"] == 2
    parts = {p["url"]: p for p in client.get("/shop/parts").json()["parts"]}
    a2, b2 = parts["https://a.example.com/608"], parts["https://b.example.com/608"]
    assert a2["price"] == 5.99 and [h["price"] for h in a2["price_history"]] == [8.99, 5.99] and a2["cheapest"]
    assert b2["price_status"] == "blocked" and b2["price"] == 6.49
    r = client.post(f"/shop/parts/{b2['id']}/price", json=dict(price=4.75, currency="USD"))
    assert r.json()["price"] == 4.75 and r.json()["price_status"] == "manual"
    assert client.get("/shop/prices").json()["by_url"]["https://b.example.com/608"]["price"] == 4.75
    assert client.delete(f"/shop/parts/{a2['id']}").status_code == 200 and len(client.get("/shop/parts").json()["parts"]) == 1


def test_inbox_links_from_the_pc():
    assert "Send a part link" in client.get("/shop").text
    assert client.post("/shop/inbox", json=dict(url="ftp://x")).status_code == 400
    client.post("/shop/inbox", json=dict(url="https://shop.example.com/gear", kind="product"))
    links = client.post("/shop/inbox", json=dict(url="https://shop.example.com/gear.pdf", kind="spec")).json()["links"]
    assert [l["kind"] for l in links] == ["product", "spec"]
    assert len(client.request("DELETE", "/shop/inbox", params=dict(url="https://shop.example.com/gear")).json()["links"]) == 1
    assert client.request("DELETE", "/shop/inbox").json()["links"] == []


def test_3mf_export_is_saved_on_the_pc():
    package = io.BytesIO()
    with zipfile.ZipFile(package, "w") as z:
        z.writestr("[Content_Types].xml", "<Types/>")
        z.writestr("3D/3dmodel.model", "<model/>")
    r = client.post("/exports/Robot arm.3mf", content=package.getvalue(), params=dict(open="false"))
    assert r.status_code == 200, r.text
    assert r.json()["path"].endswith("Robot_arm.3mf") and not r.json()["opened"]
    assert (exports.ROOT / "Robot_arm.3mf").read_bytes() == package.getvalue()
    assert client.post("/exports/x.3mf", content=b"not a zip").status_code == 400
    assert client.post("/exports/x.exe", content=b"MZ").status_code == 400
