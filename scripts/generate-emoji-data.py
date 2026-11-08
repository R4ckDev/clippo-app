#!/usr/bin/env python3
"""Rebuild Clippo's bundled emoji picker from Unicode Emoji 18.0 and CLDR 49."""
from pathlib import Path
import re
import urllib.request
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
asset = root / "src" / "Clippo.Windows" / "Assets" / "emoji-18.tsv"
license_file = root / "docs" / "UNICODE-LICENSE.txt"
symbols_file = root / "src" / "Clippo.Windows" / "Assets" / "symbols.tsv"
urls = {
    "emoji": "https://www.unicode.org/Public/18.0.0/emoji/emoji-test.txt",
    "short": "https://raw.githubusercontent.com/unicode-org/cldr/release-49/common/annotations/es.xml",
    "derived": "https://raw.githubusercontent.com/unicode-org/cldr/release-49/common/annotationsDerived/es.xml",
    "license": "https://www.unicode.org/license.txt",
}

def download(url):
    request = urllib.request.Request(url, headers={"User-Agent": "Clippo/0.1.1 (https://github.com/R4ckDev/clippo-app)"})
    with urllib.request.urlopen(request, timeout=40) as response:
        return response.read().decode("utf-8-sig")

translations = {}
for source in ("short", "derived"):
    xml = ET.fromstring(download(urls[source]))
    for annotation in xml.findall(".//annotation"):
        glyph = annotation.get("cp", "").replace("\ufe0f", "")
        if not glyph:
            continue
        names = translations.setdefault(glyph, ["", ""])
        if annotation.get("type") == "tts":
            names[0] = annotation.text or ""
        else:
            names[1] = annotation.text or ""

categories = {
    "Smileys & Emotion": "Caras y emociones",
    "People & Body": "Personas y cuerpo",
    "Component": "Componentes",
    "Animals & Nature": "Animales y naturaleza",
    "Food & Drink": "Comida y bebida",
    "Travel & Places": "Viajes y lugares",
    "Activities": "Actividades",
    "Objects": "Objetos",
    "Symbols": "Símbolos",
    "Flags": "Banderas",
}

group = ""
rows = []
for line in download(urls["emoji"]).splitlines():
    if line.startswith("# group: "):
        group = line[9:]
        continue
    match = re.match(r"^([0-9A-F ]+)\s*;\s*fully-qualified\s*#\s*(\S+)\s+E[0-9.]+\s+(.+)$", line)
    if not match or group not in categories:
        continue
    glyph = "".join(chr(int(cp, 16)) for cp in match.group(1).split())
    spanish_name, keywords = translations.get(glyph.replace("\ufe0f", ""), ["", ""])
    english_name = match.group(3)
    def clean(text):
        return text.replace("\t", " ").replace("\n", " ").replace("\r", " ").strip()
    rows.append("\t".join(map(clean, (glyph, categories[group], spanish_name or english_name, english_name, keywords))))

if len(rows) < 3500:
    raise SystemExit(f"Only {len(rows)} fully qualified emoji found; source may have changed")
asset.write_text("# Unicode Emoji 18.0 / CLDR 49; tab-separated glyph, group, es, en, es-keywords\n" + "\n".join(rows) + "\n", encoding="utf-8")
license_file.write_text(download(urls["license"]), encoding="utf-8")
print(f"Generated {len(rows)} emoji; {sum(bool(translations.get(row.split(chr(9))[0].replace(chr(0xfe0f), ''), [''])[0]) for row in rows)} have Spanish CLDR names")

symbol_groups = {
    "Puntuación": "«»‹›“”‘’‚„…¡¿—–•·§¶©®™°′″†‡※‼⁇⁈⁉",
    "Matemáticas": "±×÷≠≈≡≤≥∞√∑∏∫∂∆∇∈∉∋∩∪∅∀∃∴∵∝∼≅≪≫∧∨⊕⊗⊥∥∠∟⊢⊣⌈⌉⌊⌋",
    "Flechas": "←↑→↓↔↕↖↗↘↙⇐⇑⇒⇓⇔⇕↩↪⤴⤵➔➜➝➞➤",
    "Monedas": "€$£¥₹₩₽₿¢₡₨₦₱₫₭₮₲₴₵₸₺₼₾",
    "Formas": "■□▲△▼▽◆◇●○◐◑◒◓★☆✦✧✩✪✓✔✕✖✗✘☑☒",
    "Letras griegas": "αβγδεζηθικλμνξοπρστυφχψωΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩ",
    "Música y otros": "♪♫♩♬♭♮♯☀☁☂☃⚡☯☮☭☪☸☼☾☽",
}
import unicodedata
symbol_rows = []
for category, glyphs in symbol_groups.items():
    for glyph in dict.fromkeys(glyphs):
        spanish_name, keywords = translations.get(glyph, ["", ""])
        name = spanish_name or unicodedata.name(glyph, "símbolo")
        symbol_rows.append("\t".join((glyph, category, name, name, keywords or name)))
symbols_file.write_text("# Unicode CLDR 49; tab-separated glyph, group, es, en, es-keywords\n" + "\n".join(symbol_rows) + "\n", encoding="utf-8")
print(f"Generated {len(symbol_rows)} symbols")
