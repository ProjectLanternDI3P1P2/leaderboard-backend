#!/usr/bin/env python3
"""Refresh the statistics workbook from its business reference and repository sources.

No database or third-party dependency is needed. The workbook preserves the business
names/definitions and initial numbers; availability, units, rules and priorities come
from code and docs/avancement.md. SQL parsing deliberately accepts literal seed VALUES
only and fails on an unrecognized rule-seeding file instead of inventing a result.
"""

import argparse
from collections import Counter
from datetime import date
import hashlib
from io import BytesIO
import json
from pathlib import Path
import re
from urllib.parse import quote
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape, quoteattr
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


ROOT = Path(__file__).resolve().parents[2]
DOCS = ROOT / "docs"
DEFAULT = DOCS / "catalogue-statistiques.xlsx"
PROGRESS = "docs/avancement.md"
INITIAL_NUMBER = "Nº initial"
UNDEFINED = "À définir"
EXPOSED = "Exposée dans le code"
RESERVED = "Réservée — lot F"
NS = {"s": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
XML = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
BASE = "Leaderboard.Infrastructure/"
SEEDS = [
    BASE + "Migrations/Ranking/Achievements.sql",
    BASE + "Migrations/Evidence/Progress.sql",
    BASE + "Migrations/Hybrid/HeroCatalogue.sql",
    BASE + "Migrations/Hybrid/PlayerCatalogue.sql",
]
CODE_SOURCES = [
    BASE + "Statistics/Catalogue.json", *SEEDS,
    BASE + "Migrations/20261225180000_EnglishLeaderboardContent.cs",
    "Leaderboard.Domain/ValueObjects/HeroCounterDefinition.cs",
    "Leaderboard.Domain/ValueObjects/RankingCatalogue.cs",
    "contracts.json", ".release-please-manifest.json",
]


def column(number):
    result = ""
    while number:
        number, remainder = divmod(number - 1, 26)
        result = chr(65 + remainder) + result
    return result


def workbook_cell(cell, strings):
    value = cell.find("s:v", NS)
    inline = cell.find("s:is", NS)
    text = ""
    if value is not None:
        text = value.text
    elif inline is not None:
        text = "".join(inline.itertext())
    if cell.attrib.get("t") == "s":
        return strings[int(text)]
    return text or ""


def workbook_rows(path, sheet_name):
    with ZipFile(path) as archive:
        strings = []
        if "xl/sharedStrings.xml" in archive.namelist():
            strings = ["".join(node.itertext()) for node in ET.fromstring(archive.read("xl/sharedStrings.xml"))]
        relations = {node.attrib["Id"]: node.attrib["Target"]
                     for node in ET.fromstring(archive.read("xl/_rels/workbook.xml.rels"))}
        workbook = ET.fromstring(archive.read("xl/workbook.xml"))
        sheet = next(node for node in workbook.findall("s:sheets/s:sheet", NS)
                     if node.attrib["name"] == sheet_name)
        target = relations[sheet.attrib[f"{{{REL}}}id"]]
        target = target.lstrip("/") if target.startswith("/") else "xl/" + target
        return [{re.sub(r"\d", "", cell.attrib["r"]): workbook_cell(cell, strings) for cell in node}
                for node in ET.fromstring(archive.read(target)).findall("s:sheetData/s:row", NS)]


def business_reference(path):
    rows = workbook_rows(path, "Catalogue")
    header_index = next(i for i, row in enumerate(rows) if "Clé" in row.values() and "Statistique" in row.values())
    names = {name: col for col, name in rows[header_index].items()}
    definition = next(name for name in names if name.startswith("Définition"))
    result = []
    for row in rows[header_index + 1:]:
        key = row.get(names["Clé"], "")
        if not key:
            continue
        result.append({
            "number": int(row[names[INITIAL_NUMBER]]) if INITIAL_NUMBER in names else len(result) + 1,
            "key": key, "name": row.get(names["Statistique"], ""),
            "family": row.get(names["Famille"] , ""),
            "definition": row.get(names[definition], ""),
        })
    if not result or len({row["key"] for row in result}) != len(result):
        raise ValueError("Missing or duplicate business statistic keys")
    return result


def literal(value):
    value = value.strip()
    if value.startswith("'") and value.endswith("'"):
        return value[1:-1].replace("''", "'")
    if re.fullmatch(r"-?\d+", value):
        return int(value)
    if value.upper() == "NULL":
        return None
    raise ValueError(f"Unsupported SQL seed literal: {value}")


def skip_sql_separators(sql, i):
    while i < len(sql):
        if sql[i].isspace() or sql[i] == ",":
            i += 1
            continue
        if sql.startswith("--", i):
            end = sql.find("\n", i)
            i = end + 1 if end >= 0 else len(sql)
            continue
        break
    return i


def seed_row(sql, start):
    i = start + 1
    beginning, quoted, fields = i, False, []
    while i < len(sql):
        char = sql[i]
        if char == "'":
            if quoted and sql.startswith("''", i):
                i += 2
                continue
            quoted = not quoted
        elif not quoted and char in ",)":
            fields.append(literal(sql[beginning:i]))
            beginning = i + 1
            if char == ")":
                return fields, i + 1
        i += 1
    raise ValueError("Unclosed SQL seed row")


def values_rows(sql, start=0):
    """Read one literal VALUES block, including escaped quotes and multiline rows."""
    match = re.search(r"\bVALUES\b", sql[start:], re.I)
    if not match:
        raise ValueError("Missing SQL VALUES block")
    i = start + match.end()
    rows = []
    while True:
        i = skip_sql_separators(sql, i)
        if i >= len(sql) or sql[i] != "(":
            break
        fields, i = seed_row(sql, i)
        rows.append(fields)
    if not rows:
        raise ValueError("Empty SQL seed block")
    return rows, i


def validate_rule_seeds():
    for path in (ROOT / BASE / "Migrations").rglob("*.sql"):
        if re.search(r"INSERT\s+INTO\s+warehouse_ranking_rules\b", path.read_text(), re.I):
            if path.relative_to(ROOT).as_posix() not in SEEDS:
                raise ValueError(f"New rule seed requires exporter support: {path}")


def base_hero_rules():
    rules = {}
    for source in SEEDS[:2]:
        sql = (ROOT / source).read_text()
        rows, _ = values_rows(sql, sql.index("INSERT INTO warehouse_ranking_rules"))
        for key, label, target, streams in rows:
            rules[key] = {"id": key, "label_fr": label, "metric": key, "target": target,
                          "streams": streams, "unit": {"total-xp": "xp", "level": "level", "ally_healing": "hp"}.get(key, "count"),
                          "scope": "hero", "hero_class": "", "version": 1, "source": source}
    return rules


def hero_rules():
    rules = base_hero_rules()
    source = SEEDS[2]
    sql = (ROOT / source).read_text()
    retired = re.search(r"achievement_id IN\s*\(([^)]+)\)", sql).group(1)
    for token in re.findall(r"'((?:[^']|'')*)'", retired):
        del rules[token.replace("''", "'")]
    common, offset = values_rows(sql)
    for key, label, target in common:
        rules[key] = {"id": key, "label_fr": label, "metric": key, "target": target,
                      "streams": "D04,R18,C05,P07", "unit": "count", "scope": "hero",
                      "hero_class": "", "version": 1, "source": source}
    classes, offset = values_rows(sql, offset)
    for key, version, hero_class, label, metric, target, streams, unit in classes:
        rules[key] = {"id": key, "label_fr": label, "metric": metric, "target": target,
                      "streams": streams.strip("{}"), "unit": unit, "scope": "hero",
                      "hero_class": hero_class, "version": version, "source": source}
    descriptions, _ = values_rows(sql, offset)
    descriptions = {(key, version): (label, condition_fr, condition_en)
                    for key, version, label, condition_fr, condition_en in descriptions}
    for rule in rules.values():
        rule["label_en"], rule["condition_fr"], rule["condition_en"] = descriptions[(rule["id"], rule["version"])]
    return rules


def player_unit(metric):
    if metric.startswith("classes_"):
        return "classes"
    return {"lifetime_xp": "xp", "best_level": "level"}.get(metric, "count")


def achievement_rules():
    validate_rule_seeds()
    rules = hero_rules()
    source = SEEDS[3]
    for key, metric, target, streams, label, label_en, goal_fr, goal_en in values_rows((ROOT / source).read_text())[0]:
        if key in rules:
            raise ValueError(f"Duplicate achievement: {key}")
        rules[key] = {"id": key, "metric": metric, "target": target, "streams": streams,
                      "label_fr": label, "label_en": label_en, "condition_fr": goal_fr,
                      "condition_en": goal_en, "scope": "player", "hero_class": "", "version": 1,
                      "unit": player_unit(metric), "source": source}
    return list(rules.values())


def plain(text):
    return re.sub(r"\[([^]]+)\]\([^)]+\)", r"\1", text).replace("`", "").replace("**", "")


def priorities():
    text = (ROOT / PROGRESS).read_text()
    return [[plain(cell.strip()) for cell in line.strip("|").split("|")]
            for line in text.splitlines() if re.match(r"\| P[012](?:-\d+)? \|", line)]


STYLES = '''<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
<fonts count="4"><font><sz val="11"/><color rgb="FF24354B"/><name val="Calibri"/></font><font><b/><sz val="20"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FF183951"/><name val="Calibri"/></font></fonts>
<fills count="7"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF183951"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FF147D83"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFF0F5F9"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFE0F2E9"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFFEAC2"/><bgColor indexed="64"/></patternFill></fill></fills>
<borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left/><right/><top/><bottom style="hair"><color rgb="FFD6E0E7"/></bottom><diagonal/></border></borders>
<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
<cellXfs count="8"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyAlignment="1"><alignment vertical="center"/></xf><xf numFmtId="0" fontId="0" fillId="4" borderId="0" xfId="0" applyAlignment="1"><alignment wrapText="1" vertical="center"/></xf><xf numFmtId="0" fontId="2" fillId="3" borderId="0" xfId="0" applyAlignment="1"><alignment wrapText="1" vertical="center"/></xf><xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyAlignment="1"><alignment wrapText="1" vertical="top"/></xf><xf numFmtId="0" fontId="0" fillId="4" borderId="1" xfId="0" applyAlignment="1"><alignment wrapText="1" vertical="top"/></xf><xf numFmtId="0" fontId="3" fillId="5" borderId="1" xfId="0" applyAlignment="1"><alignment wrapText="1" vertical="top"/></xf><xf numFmtId="0" fontId="3" fillId="6" borderId="1" xfId="0" applyAlignment="1"><alignment wrapText="1" vertical="top"/></xf></cellXfs>
<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles><dxfs count="0"/>
</styleSheet>'''


def cell_xml(value, reference, style):
    if isinstance(value, int):
        return f'<c r="{reference}" s="{style}"><v>{value}</v></c>'
    return f'<c r="{reference}" s="{style}" t="inlineStr"><is><t xml:space="preserve">{escape(str(value or ""))}</t></is></c>'


def cell_style(value, row_index):
    if value == EXPOSED:
        return 6
    if value == RESERVED:
        return 7
    return 4 if row_index % 2 == 0 else 5


def sheet_xml(title, subtitle, headers, rows, widths, note=""):
    last = column(len(headers))
    data = []
    for index, values, height, style in [(1, [title], 38, 1), (2, [subtitle], 34, 2),
                                         (3, [note], 38, 2), (5, headers, 34, 3)]:
        data.append(f'<row r="{index}" ht="{height}" customHeight="1">' +
                    "".join(cell_xml(value, f"{column(i)}{index}", style) for i, value in enumerate(values, 1)) + "</row>")
    for index, row in enumerate(rows, 6):
        height = min(150, max(30, 15 * max(1 + len(str(v)) // max(12, int(width - 2)) for v, width in zip(row, widths))))
        cells = []
        for i, value in enumerate(row, 1):
            cells.append(cell_xml(value, f"{column(i)}{index}", cell_style(value, index)))
        data.append(f'<row r="{index}" ht="{height}" customHeight="1">' + "".join(cells) + "</row>")
    cols = "".join(f'<col min="{i}" max="{i}" width="{width}" customWidth="1"/>' for i, width in enumerate(widths, 1))
    end = max(5, len(rows) + 5)
    return XML + f'''<worksheet xmlns="{NS['s']}"><dimension ref="A1:{last}{end}"/>
<sheetViews><sheetView workbookViewId="0" showGridLines="0"><pane ySplit="5" topLeftCell="A6" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>
<sheetFormatPr defaultRowHeight="30"/><cols>{cols}</cols><sheetData>{''.join(data)}</sheetData>
<autoFilter ref="A5:{last}{end}"/><mergeCells count="3"><mergeCell ref="A1:{last}1"/><mergeCell ref="A2:{last}2"/><mergeCell ref="A3:{last}3"/></mergeCells>
<printOptions horizontalCentered="1"/><pageMargins left="0.25" right="0.25" top="0.4" bottom="0.4" header="0.2" footer="0.2"/><pageSetup paperSize="9" orientation="landscape" fitToWidth="1" fitToHeight="0"/>
</worksheet>'''


def archive_bytes(sheets, as_of):
    entries = {
        "xl/styles.xml": XML + STYLES,
        "_rels/.rels": XML + f'<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{REL}/officeDocument" Target="xl/workbook.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/></Relationships>',
        "docProps/core.xml": XML + f'<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"><dc:title>Lantern — statistiques et succès actuels</dc:title><dc:creator>ProjectLantern</dc:creator><dcterms:modified xsi:type="dcterms:W3CDTF">{as_of.isoformat()}T00:00:00Z</dcterms:modified></cp:coreProperties>',
    }
    sheet_nodes, relationships, overrides = [], [], []
    for i, (name, content) in enumerate(sheets, 1):
        entries[f"xl/worksheets/sheet{i}.xml"] = content
        sheet_nodes.append(f'<sheet name={quoteattr(name)} sheetId="{i}" r:id="rId{i}"/>')
        relationships.append(f'<Relationship Id="rId{i}" Type="{REL}/worksheet" Target="worksheets/sheet{i}.xml"/>')
        overrides.append(f'<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>')
    relationships.append(f'<Relationship Id="rIdStyles" Type="{REL}/styles" Target="styles.xml"/>')
    entries["xl/workbook.xml"] = XML + f'<workbook xmlns="{NS["s"]}" xmlns:r="{REL}"><bookViews><workbookView/></bookViews><sheets>{"".join(sheet_nodes)}</sheets></workbook>'
    entries["xl/_rels/workbook.xml.rels"] = XML + '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' + "".join(relationships) + '</Relationships>'
    entries["[Content_Types].xml"] = XML + '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/>' + "".join(overrides) + '</Types>'
    result = BytesIO()
    with ZipFile(result, "w", ZIP_DEFLATED, compresslevel=9) as archive:
        for name, content in sorted(entries.items()):
            ET.fromstring(content)
            entry = ZipInfo(name, (as_of.year, as_of.month, as_of.day, 0, 0, 0))
            entry.compress_type = ZIP_DEFLATED
            entry.external_attr = 0o600 << 16
            archive.writestr(entry, content.encode("utf-8"))
    return result.getvalue()


def metric_catalogue(reference):
    catalogue = json.loads((ROOT / CODE_SOURCES[0]).read_text())
    metrics = {m["key"]: (section, m) for section in catalogue for m in section["metrics"]}
    if len(metrics) != sum(len(s["metrics"]) for s in catalogue):
        raise ValueError("Duplicate API metric key")
    known = {row["key"] for row in reference}
    for key in sorted(metrics.keys() - known):
        section, metric = metrics[key]
        reference.append({"number": max(r["number"] for r in reference) + 1, "key": key,
                          "name": metric["label"], "family": section["label"], "definition": "À préciser côté métier."})
    return catalogue, metrics


def catalogue_rows(reference, metrics):
    units = {"number": "Nombre", "ratio": "Ratio (0 à 1)", "seconds": "Secondes",
             "date": "Date UTC", "gold": "Or, unité principale", "text": "Texte"}
    scopes = {"hero": "Héros", "account": "Compte", "wallet": "Portefeuille"}
    rows, families = [], {}
    for row in sorted(reference, key=lambda r: r["number"]):
        section, metric = metrics.get(row["key"], (None, None))
        family = row["family"]
        summary = families.setdefault(family, {"category": "", "active": 0, "reserved": 0, "scope": set()})
        if metric is not None:
            summary["active"] += 1
            summary["category"] = section["category"]
            summary["scope"].add(scopes[section["scope"]])
            availability = [scopes[section["scope"]], units[metric["unit"]], EXPOSED]
            source = f'{BASE}Statistics/Queries/{section["category"]:02d}.sql'
            calculation = [metric["label"], source, section["category"]]
        else:
            summary["reserved"] += 1
            availability = [UNDEFINED, UNDEFINED, RESERVED]
            calculation = ["Non exposée", PROGRESS + " — lot F", ""]
        rows.append([row["number"], family, row["name"], row["key"],
                     *availability, row["definition"], *calculation])
    return rows, families


def source_rows(catalogue):
    source_paths = [*CODE_SOURCES, PROGRESS, "docs/statistics-explorer.md", "docs/architecture.md",
                    *[f"{BASE}Statistics/Queries/{s['category']:02d}.sql" for s in catalogue],
                    "scripts/docs/update-statistics-workbook.py"]
    rows = []
    for path in source_paths:
        rows.append([path, hashlib.sha256((ROOT / path).read_bytes()).hexdigest(),
                     "Code / documentation du dépôt", "https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/dev/" + quote(path, safe="/.") if path in CODE_SOURCES else path])
    return rows


def achievement_rows(rules):
    rows = []
    for rule in sorted(rules, key=lambda r: (r["scope"], r["hero_class"], r["id"])):
        rows.append([rule["id"], "Compte" if rule["scope"] == "player" else "Héros", rule["hero_class"] or "Toutes",
                     rule["label_fr"], rule["label_en"], rule["condition_fr"], rule["condition_en"], rule["metric"],
                     ">=", rule["target"], rule["unit"], rule["version"], rule["streams"], rule["source"]])
    return rows


def generate(template, as_of):
    reference = business_reference(template)
    catalogue, metrics = metric_catalogue(reference)
    rows, families = catalogue_rows(reference, metrics)
    rules = achievement_rules()
    totals = Counter((r["scope"], r["hero_class"]) for r in rules)
    common = totals[("hero", "")]
    personal = common + totals[("hero", "warrior")]
    release = json.loads((ROOT / ".release-please-manifest.json").read_text())
    code_id = hashlib.sha256(b"".join(path.encode() + b"\0" + (ROOT / path).read_bytes() for path in CODE_SOURCES)).hexdigest()
    label = f"État des sources au {as_of.strftime('%d/%m/%Y')} · application {release['.']} · empreinte code {code_id[:12]}"
    sheets = []
    def add(name, title, headers, data, widths, note):
        sheets.append((name, sheet_xml(title, label, headers, data, widths, note)))
    add("Accueil", "LANTERN  /  STATISTIQUES ET SUCCÈS", ["Repère", "Valeur", "Lecture", "Référence"], [
        ["Statistiques exposées", len(metrics), "Présentes dans le catalogue API ; données réelles non interrogées.", CODE_SOURCES[0]],
        ["Mesures réservées", len(reference) - len(metrics), "À raccorder et valider ; elles ne sont pas exposées actuellement.", PROGRESS],
        ["Familles exposées", len(catalogue), "Familles numérotées par l'API.", "Feuille Familles"],
        ["Règles de succès actives", len(rules), "Définitions initialisées par les migrations, hors règles retirées.", "Feuille Succès"],
        ["Objectifs personnels par classe", personal, f"{common} communs et {personal-common} propres à la classe du héros.", "hero"],
        ["Objectifs de compte", totals[("player", "")], "Journal partagé entre les héros d'un même compte.", "player"],
        ["Barème par défaut", "XP + 50 × victoires + 5 × boss + 2 × mini-boss", "Utiliser les coefficients et preuves de la publication ; les autres mesures ne contribuent pas automatiquement au score.", "Leaderboard.Domain/ValueObjects/RankingCatalogue.cs"],
        ["Couverture de production", "Non vérifiée", "Une clé exposée ne prouve pas une collecte complète. Les valeurs inconnues restent inconnues.", "asOf, available, partial, unavailable"],
        ["Empreinte des sources de code", code_id, "Identifie les contenus utilisés sans dépendre de l'historique Git disponible.", "Feuille Sources"],
        ["Définitions métier", "Contexte du catalogue", "Les libellés français et définitions sont conservés comme référence métier. Les unités, disponibilités et sources de calcul sont actualisées depuis le code.", "Feuille Catalogue"],
        ["Lecture des succès", "Seul grantedAt confirme le déblocage", "Titres et conditions API en anglais ; la traduction française de référence provient des définitions SQL.", "docs/statistics-explorer.md"],
        ["Recréer ce classeur", "python3 scripts/docs/update-statistics-workbook.py", "Les définitions métier sont relues dans le classeur ; états, règles et priorités sont relus dans les sources.", "Aucune donnée de joueur ; aucun accès base ou cluster."],
    ], [31, 54, 95, 78], "Vue de documentation actuelle. Aucun résultat de joueur ni état du cluster n'est inventé.")
    add("Catalogue", "CATALOGUE  /  STATISTIQUES", [INITIAL_NUMBER, "Famille", "Statistique", "Clé", "Portée actuelle", "Unité actuelle", "État du code", "Définition métier de référence", "Libellé actuel (API)", "Source du calcul", "Catégorie API"], rows,
        [10, 25, 38, 34, 19, 23, 27, 85, 42, 75, 15], "Filtrer l'état pour séparer les clés exposées et réservées. Les requêtes SQL définissent le calcul effectif ; le catalogue ne mesure pas leur couverture réelle.")
    family_rows = [[data["category"], family, data["active"], data["reserved"], ", ".join(sorted(data["scope"])) or UNDEFINED]
                   for family, data in families.items()]
    add("Familles", "FAMILLES  /  EXPOSITION", ["Catégorie API", "Famille", "Clés exposées", "Clés réservées", "Portée"], family_rows,
        [18, 38, 20, 20, 32], "Les clans sont réservés et n'ont pas de catégorie API actuelle. Les totaux portent sur le code et le catalogue métier.")
    add("Succès", "SUCCÈS  /  RÈGLES ACTIVES", ["Identifiant", "Portée", "Classe", "Titre FR (référence)", "Titre API (EN)", "Condition FR (référence)", "Condition API (EN)", "Mesure", "Opérateur", "Seuil", "Unité", "Version", "Flux déclarés", "Source de définition"], achievement_rows(rules),
        [33, 14, 16, 33, 34, 82, 82, 32, 13, 13, 15, 13, 50, 78], f"{len(rules)} règles actives : {common} communes, 8 par classe et {totals[('player', '')]} de compte. Les attributions et personnalisations en base ne sont pas consultées.")
    add("Priorités", "AVANCEMENT  /  RESTE À FAIRE", ["Priorité", "Travail", "Responsable", "Critère de fin"], priorities(),
        [15, 100, 40, 115], "Repris de docs/avancement.md ; les repères ne sont pas des tickets. L'activation et la recette restent à confirmer en environnement.")
    add("Sources", "SOURCES  /  TRAÇABILITÉ", ["Fichier", "SHA-256 du contenu", "Type", "Référence"], source_rows(catalogue),
        [86, 70, 38, 110], "Les empreintes identifient les fichiers exportés ; les liens vers dev sont évolutifs. Les versions distantes et les répliques de production n'ont pas été réinterrogées.")
    return archive_bytes(sheets, as_of), {"statistics": len(metrics), "reserved": len(reference)-len(metrics),
                                         "achievements": len(rules), "hero_common": common,
                                         "class_rules": {key: totals[("hero", key)] for key in ["mage", "warrior", "shaman"]},
                                         "account_rules": totals[("player", "")], "sheets": len(sheets)}


def workbook_path(value):
    """Keep CLI reads and writes in the repository's documentation directory."""
    candidate = Path(value).resolve()
    if not candidate.is_relative_to(DOCS) or candidate.suffix.lower() != ".xlsx":
        raise argparse.ArgumentTypeError("Workbook paths must be .xlsx files inside this repository's docs directory")
    return candidate


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", help="Existing .xlsx workbook in docs (defaults to --output)")
    parser.add_argument("--output", default=str(DEFAULT), help="Destination .xlsx workbook in docs")
    parser.add_argument("--as-of", type=date.fromisoformat)
    parser.add_argument("--check", action="store_true", help="Verify byte-for-byte regeneration without changing files")
    args = parser.parse_args()
    try:
        output = workbook_path(args.output)
        template = workbook_path(args.input) if args.input else output
    except argparse.ArgumentTypeError as error:
        parser.error(str(error))
    as_of = args.as_of
    if as_of is None and args.check:
        with ZipFile(template) as archive:
            properties = ET.fromstring(archive.read("docProps/core.xml"))
            as_of = date.fromisoformat(properties.find("{http://purl.org/dc/terms/}modified").text[:10])
    content, summary = generate(template, as_of or date.today())
    if args.check:
        if output.read_bytes() != content:
            raise SystemExit("Workbook differs from current sources; regenerate it.")
        summary["check"] = "identical"
    else:
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_bytes(content)
    print(json.dumps(summary, ensure_ascii=False))


if __name__ == "__main__":
    main()
