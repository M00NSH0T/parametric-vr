"""Store parts: read a product page or spec sheet, model the part, keep its price current.

The owner finds a part in a shop (a gear, a motor, a bearing) and gives its link. The
backend reads the page: product name, price and currency (schema.org JSON-LD, Open
Graph / microdata tags), the spec table, links to CAD files and spec sheets, and any
dimensions. The dimensions are matched to a parametric library family (``/components``)
so the part arrives as an editable, exact model; a standard size named in the product
title ("608", "NEMA 17 x 40", "SG90") seeds the values and explicit dimensions override
it. What came from the page, from a standard size or from the family defaults is kept
apart so the owner can see what to check.

Saved store parts live in ``output/shop/parts.json``. Every tracked link (saved parts
and the curated hardware catalog's supplier pages) has its price re-read once a week by
a background task; the history is kept so comparable parts can be chosen on price.

Shops that refuse automated reading (HTTP 403/429/503, robot checks) are reported as
blocked and are not retried around: the owner can enter the price by hand instead.
"""
from __future__ import annotations

import asyncio
import base64
import html as htmllib
import json
import logging
import os
import re
import threading
import uuid
import zlib
from datetime import datetime, timedelta, timezone
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import urljoin, urlparse

from fastapi import APIRouter, HTTPException
from fastapi.responses import HTMLResponse
from pydantic import BaseModel, Field

router = APIRouter(prefix="/shop", tags=["Store parts"])
log = logging.getLogger("parametric-vr.shop")

ROOT = Path(__file__).resolve().parent.parent / "output" / "shop"
PARTS = ROOT / "parts.json"
PRICES = ROOT / "prices.json"
INBOX = ROOT / "inbox.json"
REFRESH_DAYS = 7
MAX_PAGE = 12 * 1024 * 1024
USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ParametricVR/0.1 (parts library; weekly price check)"
_lock = threading.Lock()


# --------------------------------------------------------------------------- storage
def _read(path: Path, default):
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return default


def _write(path: Path, data) -> None:
    ROOT.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(data, indent=1, ensure_ascii=False), encoding="utf-8")
    os.replace(tmp, path)


def now_iso() -> str:
    return datetime.now(timezone.utc).replace(microsecond=0).isoformat()


# --------------------------------------------------------------------------- page reading
class _Page(HTMLParser):
    """Collects what a product page says about itself, without running its scripts."""

    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.meta: dict[str, str] = {}
        self.jsonld: list[str] = []
        self.links: list[tuple[str, str]] = []
        self.title = ""
        self.rows: list[tuple[str, str]] = []
        self.text: list[str] = []
        self._stack: list[str] = []
        self._script_type = None
        self._buf: list[str] = []
        self._cell: list[str] | None = None
        self._cells: list[str] = []
        self._link: tuple[str, list[str]] | None = None
        self._dt: str | None = None
        self._itemprop: str | None = None

    def handle_starttag(self, tag, attrs):
        a = {k.lower(): (v or "") for k, v in attrs}
        if tag in ("script", "style", "noscript", "template", "svg"):
            self._script_type = a.get("type", "").lower() if tag == "script" else "skip"
            self._buf = []
        if tag == "meta":
            key = (a.get("property") or a.get("name") or a.get("itemprop") or "").lower()
            if key and "content" in a:
                self.meta.setdefault(key, a["content"].strip())
        if a.get("itemprop") in ("price", "pricecurrency", "name", "sku", "mpn") and "content" in a:
            self.meta.setdefault("itemprop:" + a["itemprop"].lower(), a["content"].strip())
        elif a.get("itemprop") in ("price", "pricecurrency"):
            self._itemprop = a["itemprop"].lower()
            self._buf = []
        if tag == "a" and a.get("href"):
            self._link = (a["href"], [])
        if tag == "tr":
            self._cells = []
        if tag in ("td", "th", "dt", "dd"):
            self._cell = []
        if tag in ("br", "p", "div", "li", "tr", "h1", "h2", "h3", "h4", "table"):
            self.text.append("\n")
        self._stack.append(tag)

    def handle_endtag(self, tag):
        if tag == "script" and self._script_type is not None:
            if "ld+json" in (self._script_type or ""):
                self.jsonld.append("".join(self._buf))
            self._script_type = None
        elif tag in ("style", "noscript", "template", "svg"):
            self._script_type = None
        if self._itemprop and tag in ("span", "div", "p", "strong", "b", "meta"):
            value = "".join(self._buf).strip()
            if value:
                self.meta.setdefault("itemprop:" + self._itemprop, value)
            self._itemprop = None
        if tag == "a" and self._link:
            href, words = self._link
            self.links.append((href, " ".join("".join(words).split())))
            self._link = None
        if tag in ("td", "th", "dt", "dd") and self._cell is not None:
            cell = " ".join("".join(self._cell).split())
            self._cell = None
            if tag == "dt":
                self._dt = cell
            elif tag == "dd" and self._dt is not None:
                self.rows.append((self._dt, cell))
                self._dt = None
            else:
                self._cells.append(cell)
        if tag == "tr" and len(self._cells) >= 2:
            self.rows.append((self._cells[0], self._cells[1]))
        while self._stack and self._stack.pop() != tag:
            pass

    def handle_data(self, data):
        if self._script_type is not None:
            if self._script_type != "skip":
                self._buf.append(data)
            return
        if self._itemprop:
            self._buf.append(data)
        if self._stack and self._stack[-1] == "title" and not self.title:
            self.title = " ".join(data.split())
        if self._cell is not None:
            self._cell.append(data)
        if self._link:
            self._link[1].append(data)
        self.text.append(data)


def _walk(node):
    if isinstance(node, dict):
        yield node
        for v in node.values():
            yield from _walk(v)
    elif isinstance(node, list):
        for v in node:
            yield from _walk(v)


def _is_type(node, name):
    t = node.get("@type")
    return name in t if isinstance(t, list) else t == name


def _number(value):
    if isinstance(value, (int, float)):
        return float(value)
    if isinstance(value, str):
        s = value.replace(" ", " ").strip()
        m = re.search(r"\d[\d.,\s]*", s)
        if not m:
            return None
        n = m.group(0).replace(" ", "")
        if "," in n and "." in n:
            n = n.replace(",", "") if n.rfind(".") > n.rfind(",") else n.replace(".", "").replace(",", ".")
        elif "," in n:
            n = n.replace(",", ".") if re.search(r",\d{1,2}$", n) else n.replace(",", "")
        try:
            return float(n)
        except ValueError:
            return None
    return None


CURRENCY_SIGNS = {"$": "USD", "US$": "USD", "£": "GBP", "€": "EUR", "¥": "JPY", "C$": "CAD", "A$": "AUD"}
BLOCK_MARKS = ("captcha", "robot check", "are you a human", "unusual traffic", "access denied", "enable javascript and cookies")


def parse_product(page_html: str, url: str = "") -> dict:
    """Name, price, currency, specs and links that a product page states about itself."""
    p = _Page()
    try:
        p.feed(page_html)
        p.close()
    except Exception:  # malformed markup: keep whatever was read
        pass
    out = dict(url=url, vendor=urlparse(url).netloc.removeprefix("www.") if url else "", name="", sku="", brand="", image="",
               description="", price=None, currency="", price_source="", specs=[], cad_links=[], spec_links=[])
    product = None
    for block in p.jsonld:
        try:
            data = json.loads(block.strip().rstrip(";"))
        except ValueError:
            continue
        for node in _walk(data):
            if _is_type(node, "Product") or _is_type(node, "ProductGroup"):
                product = node
                break
        if product:
            break
    if product:
        out["name"] = str(product.get("name") or "")
        out["sku"] = str(product.get("sku") or product.get("mpn") or "")
        brand = product.get("brand")
        out["brand"] = str(brand.get("name", "") if isinstance(brand, dict) else brand or "")
        image = product.get("image")
        out["image"] = str(image[0] if isinstance(image, list) and image else image.get("url", "") if isinstance(image, dict) else image or "")
        out["description"] = htmllib.unescape(str(product.get("description") or ""))[:4000]
        offers = product.get("offers")
        for offer in ([offers] if isinstance(offers, dict) else offers if isinstance(offers, list) else []):
            if not isinstance(offer, dict):
                continue
            price = _number(offer.get("price", offer.get("lowPrice")))
            if price is None and isinstance(offer.get("priceSpecification"), dict):
                price = _number(offer["priceSpecification"].get("price"))
            if price is not None:
                out["price"], out["currency"], out["price_source"] = price, str(offer.get("priceCurrency") or ""), "schema.org offer"
                break
        for prop in product.get("additionalProperty") or []:
            if isinstance(prop, dict) and prop.get("name") is not None:
                value = str(prop.get("value", ""))
                if prop.get("unitText") or prop.get("unitCode"):
                    value += " " + str(prop.get("unitText") or prop.get("unitCode"))
                out["specs"].append((str(prop["name"]), value))
    m = p.meta
    out["name"] = out["name"] or m.get("og:title") or m.get("itemprop:name") or m.get("twitter:title") or p.title
    out["image"] = out["image"] or m.get("og:image", "")
    out["description"] = out["description"] or m.get("og:description") or m.get("description", "")
    out["sku"] = out["sku"] or m.get("itemprop:sku") or m.get("itemprop:mpn") or m.get("product:retailer_item_id", "")
    if out["price"] is None:
        for key in ("product:price:amount", "og:price:amount", "itemprop:price", "twitter:data1"):
            price = _number(m.get(key))
            if price is not None and price > 0:
                out["price"], out["price_source"] = price, "page tag " + key
                out["currency"] = m.get("product:price:currency") or m.get("og:price:currency") or m.get("itemprop:pricecurrency") or ""
                break
    text = htmllib.unescape("".join(p.text))
    text = re.sub(r"[ \t\r\f\v]+", " ", text)
    text = re.sub(r"\n\s*\n+", "\n", text)
    if out["price"] is None:
        # Last resort: the first currency amount on the page next to the word price.
        hit = re.search(r"(?i)price[^\n$£€]{0,40}?(US\$|C\$|A\$|\$|£|€)\s?(\d{1,6}(?:[.,]\d{2})?)", text)
        if hit:
            out["price"], out["currency"], out["price_source"] = _number(hit.group(2)), CURRENCY_SIGNS.get(hit.group(1), ""), "page text (check)"
    if out["price"] is not None and not out["currency"]:
        sign = re.search(r"(US\$|C\$|A\$|\$|£|€)\s?\d", text)
        out["currency"] = CURRENCY_SIGNS.get(sign.group(1), "") if sign else ""
    out["specs"] += [(k.rstrip(": "), v) for k, v in p.rows if k and v and len(k) < 80 and len(v) < 200]
    for href, words in p.links:
        full = urljoin(url, href) if url else href
        low = full.lower().split("?")[0]
        label = words or Path(urlparse(full).path).name
        if low.endswith((".step", ".stp", ".stl", ".3mf", ".iges", ".igs")):
            out["cad_links"].append(dict(url=full, label=label[:80]))
        elif low.endswith(".pdf") or re.search(r"(?i)data ?sheet|spec(ification)? sheet|dimension(al)? drawing|technical drawing", words or ""):
            out["spec_links"].append(dict(url=full, label=label[:80]))
    out["text"] = text[:60000]
    out["name"] = " ".join(htmllib.unescape(out["name"]).split())[:200]
    return out


def blocked(status: int, body: str) -> bool:
    low = body[:20000].lower()
    return status in (401, 403, 429, 503) or any(mark in low for mark in BLOCK_MARKS) and len(low) < 15000


def fetch(url: str) -> tuple[bytes, str, str, int]:
    """(bytes, content type, final url, status) of a shop or spec-sheet link."""
    import httpx
    if urlparse(url).scheme not in ("http", "https"):
        raise HTTPException(400, "Give an http(s) link")
    try:
        with httpx.Client(follow_redirects=True, timeout=25, headers={"User-Agent": USER_AGENT, "Accept-Language": "en"}) as client:
            with client.stream("GET", url) as r:
                data = bytearray()
                for chunk in r.iter_bytes():
                    data += chunk
                    if len(data) > MAX_PAGE:
                        raise HTTPException(413, "The page is too large to read")
                return bytes(data), r.headers.get("content-type", ""), str(r.url), r.status_code
    except httpx.HTTPError as exc:
        raise HTTPException(502, f"Could not reach the page: {exc}") from exc


# --------------------------------------------------------------------------- PDF text
_PDF_STREAM = re.compile(rb"<<(.*?)>>\s*stream\r?\n(.*?)\r?\nendstream", re.S)
_PDF_TEXT = re.compile(rb"\((?:\\.|[^\\)])*\)\s*Tj|\[(?:[^\]]*)\]\s*TJ|T\*|Td|TD|Tm|ET")


def _pdf_string(raw: bytes) -> str:
    out, i = bytearray(), 1
    while i < len(raw) - 1:
        c = raw[i]
        if c == 0x5C and i + 1 < len(raw) - 1:
            n = raw[i + 1]
            esc = {ord("n"): b"\n", ord("r"): b"", ord("t"): b" ", ord("("): b"(", ord(")"): b")", 0x5C: b"\\"}
            if n in esc:
                out += esc[n]
                i += 2
                continue
            m = re.match(rb"[0-7]{1,3}", raw[i + 1:i + 4])
            if m:
                out.append(int(m.group(0), 8) & 255)
                i += 1 + len(m.group(0))
                continue
            i += 1
            continue
        out.append(c)
        i += 1
    return out.decode("latin-1")


def pdf_text(data: bytes) -> str:
    """Text of simple PDFs (Flate streams, literal-string fonts); empty for scans and CID fonts."""
    pieces = []
    for head, body in _PDF_STREAM.findall(data[:40 * 1024 * 1024]):
        if b"/Image" in head or b"/XObject" in head and b"/Form" not in head:
            continue
        if b"FlateDecode" in head:
            try:
                body = zlib.decompress(body)
            except zlib.error:
                try:
                    body = zlib.decompressobj().decompress(body)
                except zlib.error:
                    continue
        if b"Tj" not in body and b"TJ" not in body:
            continue
        line = []
        for op in _PDF_TEXT.finditer(body):
            token = op.group(0)
            if token.endswith(b"Tj"):
                line.append(_pdf_string(token[:token.rfind(b")") + 1]))
            elif token.endswith(b"TJ"):
                for s in re.findall(rb"\((?:\\.|[^\\)])*\)", token):
                    line.append(_pdf_string(s))
            elif line:
                pieces.append("".join(line))
                line = []
        if line:
            pieces.append("".join(line))
    text = "\n".join(p.strip() for p in pieces if p.strip())
    return text if sum(ch.isalnum() for ch in text) > 20 else ""


# --------------------------------------------------------------------------- dimensions
UNITS = {"mm": 1.0, "millimeter": 1.0, "millimeters": 1.0, "millimetre": 1.0, "millimetres": 1.0, "cm": 10.0, "m": 1000.0,
         "in": 25.4, "inch": 25.4, "inches": 25.4, '"': 25.4, "″": 25.4}
NUM = r"(\d+(?:[.,]\d+)?)"
UNIT_RE = r"(mm|millimet(?:er|re)s?|cm|in(?:ch(?:es)?)?\b|\"|″|m\b)?"
SYNONYMS = {
    "bore": {"bore", "inner diameter", "inside diameter", "id", "i.d.", "hole", "inner dia", "shaft hole", "bore diameter", "hole diameter"},
    "outer diameter": {"outer diameter", "outside diameter", "od", "o.d.", "outer dia", "diameter", "dia", "body diameter", "can diameter"},
    "width": {"width", "thickness", "face width", "b"},
    "face width": {"face width", "width", "thickness", "face"},
    "teeth": {"teeth", "number of teeth", "tooth count", "no. of teeth", "tooth number", "t"},
    "module": {"module", "mod", "m"},
    "shaft diameter": {"shaft diameter", "shaft dia", "output shaft diameter", "shaft"},
    "shaft length": {"shaft length", "output shaft length", "shaft extension"},
    "body length": {"body length", "motor length", "length", "body height", "height"},
    "frame size": {"frame size", "flange size", "flange", "frame", "square"},
    "length": {"length", "overall length", "total length"},
    "height": {"height", "overall height"},
    "free length": {"free length", "length"},
    "wire diameter": {"wire diameter", "wire dia", "wire"},
}


OTHER = {"shaft", "inner", "inside", "bore", "hole", "wire", "pitch", "hub", "pilot", "boss", "mount", "mounting", "output", "flange", "root", "tip"}


def _words(s: str) -> str:
    return " ".join(re.sub(r"[^a-z0-9.]+", " ", s.lower().replace("ø", " diameter ")).split())


def measure(value: str, unit_kind: str):
    """A spec value in the parameter's unit: millimetres for lengths, plain numbers otherwise."""
    m = re.search(NUM + r"\s*" + UNIT_RE, value.replace(" ", " "))
    if not m:
        return None
    number = _number(m.group(1))
    if number is None:
        return None
    if unit_kind == "mm":
        unit = (m.group(2) or "mm").lower()
        if unit.startswith("in"):
            unit = "in"
        if unit.startswith("millimet"):
            unit = "mm"
        return number * UNITS.get(unit, 1.0)
    return number


def free_text_specs(text: str) -> list[tuple[str, str]]:
    """'Label: 12 mm' pairs written in descriptions and spec-sheet text."""
    pairs = []
    for m in re.finditer(r"(?im)^[\s•\-*·]*([A-Za-zØ][A-Za-zØ .()/#-]{1,40}?)\s*[:=：]\s*([^\n;|]{1,60})", text):
        key, value = m.group(1).strip(), m.group(2).strip()
        if re.search(r"\d", value):
            pairs.append((key, value))
    for m in re.finditer(r"(?i)([A-Za-zØ][A-Za-z .]{2,30}?)\s+(?:of\s+)?" + NUM + r"\s*(mm|cm|in(?:ch(?:es)?)?|\")", text):
        pairs.append((m.group(1).strip(), m.group(2) + " " + m.group(3)))
    return pairs[:200]


def envelope(text: str):
    """'42 x 42 x 40 mm' style overall size, millimetres."""
    m = re.search(NUM + r"\s*(?:mm)?\s*[x×*]\s*" + NUM + r"\s*(?:mm)?\s*[x×*]\s*" + NUM + r"\s*(mm|cm|in(?:ch(?:es)?)?|\")", text, re.I)
    if not m:
        return None
    scale = UNITS.get("in" if m.group(4).lower().startswith("in") else m.group(4).lower(), 1.0)
    values = [_number(m.group(i)) for i in (1, 2, 3)]
    return [v * scale for v in values] if all(v for v in values) else None


# --------------------------------------------------------------------------- matching to a family
CLASSES = [  # (keyword pattern, kind, category for comparison)
    (r"\bherringbone\b", "gear_herringbone", "Gears"), (r"\bhelical gear", "gear_helical", "Gears"),
    (r"\bbevel gear|\bmiter gear", "gear_bevel", "Gears"), (r"\bworm wheel", "gear_worm_wheel", "Gears"),
    (r"\bgear rack|\brack gear", "gear_rack", "Gears"), (r"\bpinion\b", "gear_pinion", "Gears"),
    (r"\bspur gear", "gear_spur", "Gears"),
    (r"\bnema\s?\d+|\bstepper\b|\bstepping motor", "nema_stepper", "Motors"),
    (r"\bmicro servo|\bsg90\b|\bmg90s?\b|\b9 ?g servo", "micro_servo", "Servos"), (r"\bcontinuous (rotation )?servo", "continuous_servo", "Servos"),
    (r"\bservo\b", "standard_servo", "Servos"),
    (r"\bn20\b", "n20_gearmotor", "Motors"), (r"\b37 ?mm\b.*gear ?motor|\bgear ?motor\b.*\b37 ?mm\b|\bjgb37", "gearmotor_37mm", "Motors"),
    (r"\bjga25|\b25 ?mm\b.*gear ?motor", "jga25_gearmotor", "Motors"), (r"\btt motor|\btt gear ?motor", "tt_gearmotor", "Motors"),
    (r"\bgear ?motor|\bgearbox motor", "gearmotor_37mm", "Motors"),
    (r"\bgimbal motor", "gimbal_motor", "Motors"), (r"\boutrunner|\bbrushless\b|\bbldc\b", "outrunner_motor", "Motors"),
    (r"\bcoreless", "coreless_motor", "Motors"), (r"\bvibration motor", "vibration_motor", "Motors"),
    (r"\bdc motor|\bbrushed motor|\b(130|280|370|385|540|550|775) motor", "can_motor", "Motors"),
    (r"\blinear bearing|\blm\d+uu", "linear_bearing", "Bearings"), (r"\bpillow block", "pillow_block_bearing", "Bearings"),
    (r"\bflange(d)? bearing\b", "flange_bearing", "Bearings"), (r"\bbearing\b", "ball_bearing", "Bearings"),
    (r"\bhtd|\btiming pulley|\bgt2 pulley", "htd_pulley", "Pulleys"), (r"\bcompression spring", "compression_spring", "Springs"),
    (r"\bextension spring", "extension_spring", "Springs"), (r"\btorsion spring", "torsion_spring", "Springs"),
    (r"\bd[- ]shaft", "d_shaft", "Shafts"), (r"\blead ?screw\b", "lead_screw", "Linear motion"),
    (r"\bstandoff\b", "mm_hex_standoff", "Spacers"), (r"\bspacer\b", "round_spacer", "Spacers"),
    (r"\bwheel\b", "wheel", "Wheels"), (r"\bpropeller\b|\bprop\b", "propeller", "Propellers"),
    (r"\bgear\b(?!\s*(motor|box|head))", "gear_spur", "Gears"),
]
BEARINGS = {"608": (8, 22, 7), "623": (3, 10, 4), "624": (4, 13, 5), "625": (5, 16, 5), "626": (6, 19, 6), "683": (3, 7, 3),
            "688": (8, 16, 5), "695": (5, 13, 4), "6000": (10, 26, 8), "6001": (12, 28, 8), "6002": (15, 32, 9),
            "6200": (10, 30, 9), "6201": (12, 32, 10), "6202": (15, 35, 11), "6203": (17, 40, 12), "6204": (20, 47, 14),
            "6800": (10, 19, 5), "6900": (10, 22, 6), "MR85": (5, 8, 2.5), "MR105": (5, 10, 4)}


def classify(name: str, text: str):
    # What the product is comes before "for ..." ("Spur gear 20T for NEMA 17" is a gear).
    main = re.split(r"\b(?:for|fits|compatible with|to suit)\b", name.lower())[0]
    for source in (main, name, text[:3000]):
        low = source.lower()
        for pattern, kind, category in CLASSES:
            if re.search(pattern, low):
                return kind, category
    return None, "Other"


def _tokens(s: str) -> set[str]:
    s = re.sub(r"(\d)\s*[x×*]\s*(?=\d)", r"\1 ", s.lower())
    s = re.sub(r"(\d)\s*(mm|cm)\b", r"\1", s)
    return {t for t in re.findall(r"[a-z]*\d+[a-z0-9.]*|[a-z]{2,}", s) if t not in {"mm", "approx", "the", "and", "with", "no"}}


def best_size(spec: dict, name: str):
    """The catalogue standard size the product title names, e.g. 'NEMA 17 x 40' or 'SG90'."""
    words = _tokens(name)
    best, score = None, 0
    for label, values in spec.get("sizes", []):
        tokens = _tokens(label)
        digits = {t for t in tokens if re.search(r"\d", t)}
        if not digits or not digits & words:
            continue
        hit = len(tokens & words) + 2 * len(digits & words) - .5 * len(digits - words)
        if hit > score:
            best, score = (label, values), hit
    return best


def _label_key(name: str, label: str) -> str:
    low = label.lower()
    for key in SYNONYMS:
        if low == key or low.startswith(key):
            return key
    if "bore" in low or name in ("bore_diameter", "inner_diameter"):
        return "bore"
    if name == "diameter" or "outer diameter" in low:
        return "outer diameter"
    return low


def match_family(kind: str, name: str, specs: list[tuple[str, str]], text: str):
    """Values for a library family: standard size from the title, then stated dimensions."""
    from .components import CATALOG
    spec = CATALOG[kind]
    params = spec["params"]
    values, origin = {}, {}
    size = best_size(spec, name)
    if size:
        for k, v in size[1].items():
            values[k], origin[k] = v, "size"
    if kind == "ball_bearing":
        code = next((c for c in re.finditer(r"\b(MR\d{2,3}|6[0-9]{2,3}|[0-9]{3})(?:[- ]?(?:2RS|ZZ|RS|Z|2Z))?\b", name.upper()) if c.group(1) in BEARINGS), None)
        if code:
            d, D, B = BEARINGS[code.group(1)]
            for k, v in (("inner_diameter", d), ("diameter", D), ("height", B)):
                values[k], origin[k] = v, "size"
            size = (code.group(1), {})
    if kind == "nema_stepper":
        frame = re.search(r"nema\s?(8|11|14|17|23|34)\b", (name + " " + text[:2000]).lower())
        from .library_electro import _NEMA_SIZES
        if frame and not size:
            for k, v in _NEMA_SIZES["NEMA " + frame.group(1)].items():
                values[k], origin[k] = v, "size"
            size = ("NEMA " + frame.group(1), {})
    pairs = [(_words(k), v) for k, v in specs] + [(_words(k), v) for k, v in free_text_specs(text)]
    for pname, label, default, lo, hi, unit in params:
        key = _label_key(pname, label)
        wanted = SYNONYMS.get(key, {key}) | {_words(label)}
        found = None
        tests = (lambda k, w: k == w,
                 lambda k, w: len(w) > 3 and k.startswith(w + " "),
                 lambda k, w: len(w) > 3 and k.endswith(" " + w) and not (OTHER & set(k[:-len(w)].split())) - set(w.split()))
        for test in tests:
            for spec_key, raw in pairs:
                if any(test(spec_key, w) for w in wanted):
                    v = measure(raw, "mm" if unit == "mm" else "n")
                    if v is not None and lo <= v <= hi:
                        found = v
                        break
            if found is not None:
                break
        if found is not None:
            values[pname], origin[pname] = round(found, 3), "page"
    for pname, label, default, lo, hi, unit in params:
        if pname not in values:
            values[pname], origin[pname] = default, "default"
    return values, origin, (size[0] if size else "")


def model_plan(name: str, specs: list[tuple[str, str]], text: str, kind: str | None = None) -> dict:
    """Library family and values for a product, or a plain box/cylinder envelope."""
    from .components import CATALOG
    category = "Other"
    if kind is None or kind not in CATALOG:
        kind, category = classify(name, text + " " + " ".join(f"{k} {v}" for k, v in specs))
    else:
        category = next((c for _, k, c in CLASSES if k == kind), CATALOG[kind]["category"])
    env = envelope(name + "\n" + text)
    if kind and kind in CATALOG:
        values, origin, size = match_family(kind, name, specs, text)
        stated = [k for k, o in origin.items() if o == "page"]
        sized = [k for k, o in origin.items() if o == "size"]
        assumed = [k for k, o in origin.items() if o == "default"]
        first = [p[0] for p in CATALOG[kind]["params"][:3]]
        return dict(kind=kind, kind_title=CATALOG[kind]["title"], category=category, values=values, from_page=stated,
                    from_size=size, size_values=sized, defaults=assumed, envelope_mm=env,
                    needs_review=not size and any(origin[k] == "default" for k in first), template=None)
    # No family: an envelope box (or cylinder) so the part can still be placed and spaced.
    template, values = None, {}
    diameter = next((measure(v, "mm") for k, v in specs if "diameter" in k.lower()), None)
    if env:
        template, values = "box", dict(width=env[0], depth=env[1], height=env[2])
    elif diameter:
        length = next((measure(v, "mm") for k, v in specs if re.search(r"length|height", k, re.I)), None)
        template, values = "cylinder", dict(diameter=diameter, height=length or diameter)
    return dict(kind=None, kind_title="", category=category, values=values, from_page=list(values), from_size="", size_values=[],
                defaults=[], envelope_mm=env, needs_review=True, template=template)


def draft_from(page: dict, kind: str | None = None) -> dict:
    from . import llm
    plan = model_plan(page["name"], page["specs"], page.get("description", "") + "\n" + page.get("text", ""), kind)
    notes = []
    if page.get("price") is None:
        notes.append("No price found on the page; enter it by hand if needed")
    elif "check" in page.get("price_source", ""):
        notes.append("Price read from page text; check it")
    if plan["needs_review"]:
        notes.append("Key dimensions not stated: add a spec sheet or check the values")
    if page.get("cad_links"):
        notes.append("The page links a CAD file: " + page["cad_links"][0]["label"])
    out = {k: v for k, v in page.items() if k != "text"}
    out["specs"] = [list(s) for s in page["specs"][:40]]
    out.update(plan)
    out["notes"] = notes
    out["ai_available"] = llm.llm_available()
    return out


# --------------------------------------------------------------------------- AI reading of a drawing (owner-pressed only)
def ai_read(name: str, kind: str | None, document: bytes | None, media: str, text: str) -> dict:
    """Ask the configured model to read dimensions off a spec sheet or drawing. Costs an API call."""
    from .components import CATALOG
    from . import llm
    if not llm.llm_available():
        raise HTTPException(503, "No AI key is configured on the backend")
    if kind in CATALOG:
        kinds = [kind]
    else:
        guess, category = classify(name, text)
        kinds = ([guess] if guess else []) + [k for _, k, c in CLASSES if c == category and k != guess]
        kinds = list(dict.fromkeys(kinds))[:5] or ["gear_spur", "ball_bearing", "can_motor", "nema_stepper", "micro_servo"]
    families = {k: dict(title=CATALOG[k]["title"], params=[dict(name=n, label=l, unit=u, min=lo, max=hi) for n, l, d, lo, hi, u in CATALOG[k]["params"]])
                for k in dict.fromkeys(kinds) if k in CATALOG}
    prompt = ("Read the dimensions of this product from its spec sheet / drawing and fit them to one parametric family.\n"
              f"Product: {name}\nFamilies (JSON): {json.dumps(families)}\n"
              "Reply with JSON only: {\"kind\": <family key>, \"values\": {<param name>: <number in the param unit>}, "
              "\"stated\": [<param names read from the document>], \"notes\": <one short sentence>}. "
              "Use only numbers the document states; leave out anything it does not give.")
    content = []
    if document and media == "application/pdf":
        content.append({"type": "document", "source": {"type": "base64", "media_type": media, "data": base64.b64encode(document).decode()}})
    elif document and media.startswith("image/"):
        content.append({"type": "image", "source": {"type": "base64", "media_type": media, "data": base64.b64encode(document).decode()}})
    elif text:
        content.append({"type": "text", "text": text[:30000]})
    content.append({"type": "text", "text": prompt})
    if os.environ.get("ANTHROPIC_API_KEY"):
        import anthropic
        reply = anthropic.Anthropic().messages.create(model=os.environ.get("ANTHROPIC_MODEL", "claude-sonnet-4-5"), max_tokens=1500,
                                                       messages=[{"role": "user", "content": content}]).content[0].text
    else:
        if document and media == "application/pdf" and not text:
            raise HTTPException(503, "The configured AI provider cannot read PDFs here; give the spec sheet text")
        reply = llm._chat_openai([{"role": "user", "content": (text[:30000] + "\n\n" + prompt)}])
    m = re.search(r"\{.*\}", reply, re.S)
    try:
        data = json.loads(m.group(0)) if m else {}
    except ValueError:
        data = {}
    kind = data.get("kind") if data.get("kind") in CATALOG else kinds[0]
    params = {p[0]: p for p in CATALOG[kind]["params"]}
    values, stated = {}, []
    for k, v in (data.get("values") or {}).items():
        if k in params and isinstance(v, (int, float)) and params[k][3] <= v <= params[k][4]:
            values[k] = float(v)
            stated.append(k)
    for k, p in params.items():
        values.setdefault(k, p[2])
    return dict(kind=kind, kind_title=CATALOG[kind]["title"], values=values, from_page=stated, from_size="", size_values=[],
                defaults=[k for k in params if k not in stated], needs_review=True, template=None,
                notes=["Dimensions read by AI from the document; check them", str(data.get("notes", ""))[:200]])


# --------------------------------------------------------------------------- prices
def _price_record(url: str) -> dict:
    return _read(PRICES, {}).get(url, {})


def check_price(url: str) -> dict:
    """Re-read one link's price now and record it in the history."""
    record = dict(_price_record(url))
    try:
        data, ctype, final, status = fetch(url)
        body = data.decode("utf-8", "replace")
        if blocked(status, body):
            record.update(status="blocked", checked=now_iso(), note=f"The shop refused automated reading (HTTP {status})")
        elif status >= 400:
            record.update(status="error", checked=now_iso(), note=f"HTTP {status}")
        else:
            page = parse_product(body, final)
            if page["price"] is None:
                record.update(status="no price", checked=now_iso(), note="No price on the page")
            else:
                history = record.get("history", [])
                today = now_iso()[:10]
                history = [h for h in history if h.get("date") != today] + [dict(date=today, price=page["price"], currency=page["currency"])]
                record.update(status="ok", checked=now_iso(), price=page["price"], currency=page["currency"], source=page["price_source"],
                              history=history[-104:], note="")
    except HTTPException as exc:
        record.update(status="error", checked=now_iso(), note=str(exc.detail))
    with _lock:
        prices = _read(PRICES, {})
        prices[url] = record
        _write(PRICES, prices)
    return record


def tracked_links() -> dict[str, str]:
    """Every link whose price is kept current: saved store parts and catalog supplier pages."""
    links = {p["url"]: p["name"] for p in _read(PARTS, []) if p.get("url")}
    try:
        from .hardware import catalog
        links.update({p["supplier_url"]: p["name"] for p in catalog() if p.get("supplier_url")})
    except Exception:
        pass
    return links


def due(url: str, days: float = REFRESH_DAYS) -> bool:
    checked = _price_record(url).get("checked")
    if not checked:
        return True
    try:
        return datetime.now(timezone.utc) - datetime.fromisoformat(checked) >= timedelta(days=days)
    except ValueError:
        return True


def refresh_due(force: bool = False) -> int:
    count = 0
    for url in tracked_links():
        if force or due(url):
            check_price(url)
            count += 1
    return count


async def price_loop():
    """Weekly price check of every tracked link, run from the app lifespan."""
    await asyncio.sleep(float(os.environ.get("PARAMETRICVR_PRICE_FIRST_DELAY", "180")))
    while True:
        try:
            n = await asyncio.to_thread(refresh_due)
            if n:
                log.info("Weekly price check: %d link(s) re-read", n)
        except Exception:  # keep the loop alive; the next pass retries
            log.exception("Price check failed")
        await asyncio.sleep(6 * 3600)


def price_loop_enabled() -> bool:
    return os.environ.get("PARAMETRICVR_PRICE_REFRESH", "1") != "0"


def with_price(part: dict) -> dict:
    record = _price_record(part.get("url", ""))
    out = dict(part)
    if record.get("price") is not None:
        out.update(price=record["price"], currency=record.get("currency", part.get("currency", "")))
    out.update(price_status=record.get("status", part.get("price_status", "")), price_checked=record.get("checked", part.get("price_checked", "")),
               price_history=record.get("history", []), price_note=record.get("note", ""))
    return out


# --------------------------------------------------------------------------- API
class FetchRequest(BaseModel):
    url: str = ""
    html: str | None = Field(default=None, description="Page markup already in hand (tests, pasted pages); skips the download")
    kind: str | None = None


class SpecRequest(BaseModel):
    url: str = ""
    pdf_b64: str | None = None
    image_b64: str | None = None
    image_type: str = "image/png"
    text: str | None = None
    name: str = ""
    kind: str | None = None
    product_url: str = ""
    ai: bool = False


class SaveRequest(BaseModel):
    url: str = ""
    name: str
    vendor: str = ""
    sku: str = ""
    category: str = "Other"
    kind: str | None = None
    template: str | None = None
    values: dict[str, float] = Field(default_factory=dict)
    price: float | None = None
    currency: str = ""
    spec_url: str = ""
    notes: list[str] = Field(default_factory=list)


class PriceEdit(BaseModel):
    price: float = Field(ge=0)
    currency: str = "USD"


@router.post("/fetch")
def fetch_product(req: FetchRequest):
    """Read a product page and plan its model (nothing is saved)."""
    if req.html is not None:
        page = parse_product(req.html, req.url)
    else:
        data, ctype, final, status = fetch(req.url)
        if "pdf" in ctype or data[:4] == b"%PDF":
            return spec_sheet(SpecRequest(url=req.url, pdf_b64=base64.b64encode(data).decode(), kind=req.kind))
        body = data.decode("utf-8", "replace")
        if blocked(status, body):
            raise HTTPException(423, f"{urlparse(final).netloc} refused automated reading (HTTP {status}). Open the page and give its spec sheet or price by hand.")
        if status >= 400:
            raise HTTPException(502, f"The shop answered HTTP {status}")
        page = parse_product(body, final)
    if not page["name"]:
        raise HTTPException(422, "No product found on that page")
    return draft_from(page, req.kind)


@router.post("/spec")
def spec_sheet(req: SpecRequest):
    """Model a part from its spec sheet (PDF, image or text); AI reading only when asked."""
    document, media, text = None, "", req.text or ""
    if req.pdf_b64:
        document, media = base64.b64decode(req.pdf_b64), "application/pdf"
    elif req.image_b64:
        document, media = base64.b64decode(req.image_b64), req.image_type
    elif req.url:
        data, ctype, final, status = fetch(req.url)
        if status >= 400:
            raise HTTPException(502, f"The spec sheet link answered HTTP {status}")
        if "pdf" in ctype or data[:4] == b"%PDF":
            document, media = data, "application/pdf"
        elif ctype.startswith("image/"):
            document, media = data, ctype.split(";")[0]
        else:
            page = parse_product(data.decode("utf-8", "replace"), final)
            text = "\n".join(f"{k}: {v}" for k, v in page["specs"]) + "\n" + page["text"]
            req.name = req.name or page["name"]
    if media == "application/pdf" and not text:
        text = pdf_text(document)
    name = req.name or (text.strip().splitlines()[0][:120] if text.strip() else "Spec sheet part")
    if req.ai:
        plan = ai_read(name, req.kind, document, media, text)
        notes = plan.pop("notes")
    else:
        plan = model_plan(name, [], text, req.kind)
        notes = []
        if not text:
            notes.append("No readable text in the document (a scan or drawing): Read with AI to take dimensions off the drawing")
        elif plan["needs_review"]:
            notes.append("Key dimensions not found in the text: check them, or Read with AI")
    from . import llm
    out = dict(url=req.product_url, spec_url=req.url, vendor=urlparse(req.product_url or req.url).netloc.removeprefix("www."), name=name, sku="",
               price=None, currency="", price_source="", specs=[], cad_links=[], spec_links=[], envelope_mm=None)
    out.update(plan)
    out.update(category=plan.get("category") or classify(name, text)[1], notes=notes, text_found=bool(text), ai_available=llm.llm_available())
    return out


@router.get("/parts")
def list_parts(category: str = ""):
    """Saved store parts with their current price; comparable parts (same category) sorted cheapest first."""
    parts = [with_price(p) for p in _read(PARTS, []) if not category or p.get("category") == category]
    parts.sort(key=lambda p: (p.get("category", ""), p.get("price") is None, p.get("price") or 0))
    cheapest = {}
    for p in parts:
        if p.get("price") is not None and p.get("category") not in cheapest:
            cheapest[p.get("category")] = p["id"]
    for p in parts:
        p["cheapest"] = cheapest.get(p.get("category")) == p["id"] and sum(1 for q in parts if q.get("category") == p.get("category")) > 1
    return {"parts": parts, "categories": sorted({p.get("category", "Other") for p in parts})}


@router.post("/parts", status_code=201)
def save_part(req: SaveRequest):
    part = req.model_dump()
    part.update(id=uuid.uuid4().hex[:12], saved=now_iso())
    with _lock:
        parts = _read(PARTS, [])
        same = next((p for p in parts if req.url and p.get("url") == req.url and p.get("kind") == req.kind), None)
        if same:
            part["id"] = same["id"]
            parts = [p for p in parts if p is not same]
        parts.append(part)
        _write(PARTS, parts)
        if req.url and req.price is not None:
            prices = _read(PRICES, {})
            record = prices.get(req.url, {})
            if record.get("price") is None:
                today = now_iso()[:10]
                record.update(status="ok", checked=now_iso(), price=req.price, currency=req.currency, source="page when saved",
                              history=[dict(date=today, price=req.price, currency=req.currency)])
                prices[req.url] = record
                _write(PRICES, prices)
    return with_price(part)


@router.delete("/parts/{part_id}")
def delete_part(part_id: str):
    with _lock:
        parts = _read(PARTS, [])
        kept = [p for p in parts if p.get("id") != part_id]
        if len(kept) == len(parts):
            raise HTTPException(404, "No saved part with that id")
        _write(PARTS, kept)
        url = next(p.get("url") for p in parts if p.get("id") == part_id)
        if url and not any(p.get("url") == url for p in kept) and url not in tracked_links():
            prices = _read(PRICES, {})
            if prices.pop(url, None) is not None:
                _write(PRICES, prices)
    return {"deleted": part_id}


@router.post("/parts/{part_id}/price")
def set_price(part_id: str, edit: PriceEdit):
    """Price entered by hand (shops that refuse automated reading)."""
    part = next((p for p in _read(PARTS, []) if p.get("id") == part_id), None)
    if part is None or not part.get("url"):
        raise HTTPException(404, "No saved part with a link and that id")
    with _lock:
        prices = _read(PRICES, {})
        record = prices.get(part["url"], {})
        today = now_iso()[:10]
        history = [h for h in record.get("history", []) if h.get("date") != today] + [dict(date=today, price=edit.price, currency=edit.currency)]
        record.update(status="manual", checked=now_iso(), price=edit.price, currency=edit.currency, source="entered by hand", history=history[-104:], note="")
        prices[part["url"]] = record
        _write(PRICES, prices)
    return with_price(part)


@router.post("/refresh")
def refresh(force: bool = False, part_id: str = ""):
    """Re-read prices now: one saved part, every due link, or (force) every tracked link."""
    if part_id:
        part = next((p for p in _read(PARTS, []) if p.get("id") == part_id), None)
        if part is None or not part.get("url"):
            raise HTTPException(404, "No saved part with a link and that id")
        check_price(part["url"])
        return {"checked": 1, "part": with_price(part)}
    return {"checked": refresh_due(force)}


@router.get("/prices")
def prices():
    """Known prices by link and by hardware-catalog id, for parts lists and part labels."""
    table = _read(PRICES, {})
    by_hardware = {}
    try:
        from .hardware import catalog
        for p in catalog():
            if table.get(p.get("supplier_url", ""), {}).get("price") is not None:
                by_hardware[p["id"]] = dict(url=p["supplier_url"], **table[p["supplier_url"]])
    except Exception:
        pass
    return {"by_url": table, "by_hardware": by_hardware, "refresh_days": REFRESH_DAYS}


# Links sent from the PC or phone (typing a URL in VR is slow): the headset lists them.
@router.get("/inbox")
def inbox():
    return {"links": _read(INBOX, [])}


class InboxItem(BaseModel):
    url: str
    kind: str = "product"   # product | spec


@router.post("/inbox", status_code=201)
def add_inbox(item: InboxItem):
    if urlparse(item.url).scheme not in ("http", "https"):
        raise HTTPException(400, "Give an http(s) link")
    with _lock:
        links = [l for l in _read(INBOX, []) if l.get("url") != item.url]
        links.append(dict(url=item.url, kind=item.kind if item.kind in ("product", "spec") else "product", added=now_iso()))
        _write(INBOX, links[-30:])
    return {"links": _read(INBOX, [])}


@router.delete("/inbox")
def clear_inbox(url: str = ""):
    with _lock:
        _write(INBOX, [l for l in _read(INBOX, []) if url and l.get("url") != url])
    return {"links": _read(INBOX, [])}


@router.get("", response_class=HTMLResponse)
def inbox_page():
    """A one-field page for the PC or phone: paste a shop or spec-sheet link, it appears in VR."""
    return """<!doctype html><meta name=viewport content="width=device-width,initial-scale=1"><title>Send a part to ParametricVR</title>
<style>body{font:16px system-ui;margin:2em;max-width:40em}input{width:100%;font-size:1em;padding:.5em}button{font-size:1em;padding:.5em 1em;margin:.5em .5em 0 0}</style>
<h2>Send a part link to the headset</h2><p>Paste a shop page or a spec sheet (PDF) link. It shows in VR under Library &rsaquo; Store &rsaquo; From PC.</p>
<input id=u placeholder="https://..."><br><button onclick="send('product')">Send shop page</button><button onclick="send('spec')">Send spec sheet</button><p id=s></p>
<script>async function send(k){const r=await fetch('/shop/inbox',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({url:u.value.trim(),kind:k})});
s.textContent=r.ok?'Sent. Open Library > Store in VR.':'Not sent: '+(await r.text());if(r.ok)u.value='';}</script>"""
