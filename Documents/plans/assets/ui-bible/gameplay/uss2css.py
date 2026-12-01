"""Convert the shipped gameplay USS to CSS for the UI bible's gameplay tab: layout only.

    python Documents/plans/assets/ui-bible/gameplay/uss2css.py

Writes shipped.css beside this file. It keeps what places and sizes things (flex, sizes, spacing, positions,
border widths, font sizes) and drops what colours them (colours, backgrounds, radii, fonts), which skin.css
redraws. Each sheet's rules are scoped to the class `uss-<SheetName>`, which render.js puts on the element the
game attaches that sheet to, so a rule reaches what it reaches in UI Toolkit. Rerun after the shipped USS changes.
"""
import pathlib
import re

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parents[4]
UI = REPO / "Assets/Content/Systems/UI"

# Done before this tab, or never drawn here.
SKIP_DIRS = {"MainMenu", "Lobby", "MapEditor", "SettingsPanel", "InGameConsole"}

KEEP = re.compile(
    r"^(width|height|min-width|min-height|max-width|max-height|margin(-(top|right|bottom|left))?|"
    r"padding(-(top|right|bottom|left))?|flex(-(grow|shrink|basis|direction|wrap))?|align-(items|self|content)|"
    r"justify-content|position|left|top|right|bottom|display|visibility|overflow|white-space|text-overflow|"
    r"translate|rotate|scale|transform-origin|border-width|border-(top|right|bottom|left)-width|"
    r"letter-spacing|-unity-text-align|-unity-font-style|opacity|--[\w-]+)$"
)

# Properties whose bare numbers are px in USS.
LENGTH = re.compile(r"^(width|height|min-|max-|margin|padding|left|top|right|bottom|border|flex-basis)")

# The classes components.css also styles, from the old-build specimens: their layout is the shipped one here, so the
# specimen's is undone before the shipped rules apply (they outrank this block).
SPECIMEN_CLASSES = [
    "inventory-slot", "inventory-slot__well", "inventory-slot__icon", "hands-gear-strip", "equipment-grid__row",
    "storage-panel", "storage-slot", "radial-interaction-menu", "radial-interaction-petal",
    "radial-interaction-petal__icon", "radial-interaction-petal__label",
]

# What UI Toolkit does by default, and the dump's colours C# set (skin.css may override them).
BASE = """
.gp * {
    position: relative;
    min-width: 0;
    min-height: 0;
    border-color: transparent;
}

.gp .u-pic {
    position: absolute;
    left: 0;
    top: 0;
    right: 0;
    bottom: 0;
    pointer-events: none;
}

.gp .u-pic--glyph {
    background-color: var(--gp-tint, #fff);
    -webkit-mask-position: center;
    mask-position: center;
    -webkit-mask-repeat: no-repeat;
    mask-repeat: no-repeat;
}

.gp .gp-paint {
    position: absolute;
    left: 0;
    top: 0;
    overflow: visible;
    pointer-events: none;
}

.gp .u-text {
    flex-direction: column;
}

.gp .u-text[data-v="upper"] { justify-content: flex-start; }
.gp .u-text[data-v="middle"] { justify-content: center; }
.gp .u-text[data-v="lower"] { justify-content: flex-end; }
.gp .u-text[data-h="left"] { text-align: left; }
.gp .u-text[data-h="center"] { text-align: center; }
.gp .u-text[data-h="right"] { text-align: right; }

.gp .u-text__run {
    display: block;
    flex-shrink: 0;
}

.gp .u-text__run--ellipsis {
    overflow: hidden;
    text-overflow: ellipsis;
}

.gp .gp-rich {
    display: inline;
    color: var(--gp-rich);
}

.gp [data-i-bg] { background-color: var(--gp-i-bg) !important; }
.gp [data-i-color] { color: var(--gp-i-color) !important; }
.gp [data-i-bt] { border-top-color: var(--gp-i-bt) !important; }
.gp [data-i-br] { border-right-color: var(--gp-i-br) !important; }
.gp [data-i-bb] { border-bottom-color: var(--gp-i-bb) !important; }
.gp [data-i-bl] { border-left-color: var(--gp-i-bl) !important; }
.gp [data-i-tint] > .u-pic--glyph { background-color: var(--gp-i-tint) !important; }
"""

# Custom properties of every sheet, for the values that can't stay a var().
TOKENS = {}

TEXT_ALIGN = {
    "upper": "flex-start", "middle": "center", "lower": "flex-end",
    "left": ("flex-start", "left"), "center": ("center", "center"), "right": ("flex-end", "right"),
}


def strip_comments(text):
    return re.sub(r"/\*.*?\*/", "", text, flags=re.S)


def resolve_import(base, url):
    url = url.split("?")[0]
    if url.startswith("project://database/"):
        return REPO / url[len("project://database/"):]
    if url.startswith("/"):
        return REPO / url.lstrip("/")
    return (base.parent / url).resolve()


def read(path, seen):
    """The sheet's text with its @imports inlined, as UI Toolkit merges them."""
    if path in seen:
        return ""
    seen.add(path)
    text = strip_comments(path.read_text(encoding="utf-8-sig"))

    def inline(match):
        target = resolve_import(path, match.group(1))
        return read(target, seen) if target.exists() else ""

    return re.sub(r"@import\s+url\(\s*[\"']?([^\"')]+)[\"']?\s*\)\s*;", inline, text)


def rules(text):
    depth = 0
    selector = ""
    body = ""
    for char in text:
        if char == "{":
            depth += 1
            if depth == 1:
                continue
        elif char == "}":
            depth -= 1
            if depth == 0:
                yield selector.strip(), body
                selector = ""
                body = ""
                continue
        if depth:
            body += char
        else:
            selector += char


def compound(token):
    """One compound selector: USS types become .u-<Type>, #name becomes an attribute, states become classes."""
    token = re.sub(r"#([\w-]+)", r'[data-name="\1"]', token)
    token = re.sub(r"^([A-Z]\w*)", r".u-\1", token)
    token = token.replace(":checked", ".u-checked").replace(":disabled", ".u-disabled")
    token = token.replace(":enabled", ":not(.u-disabled)").replace(":selected", ".u-selected")
    return token


def scope(selector, sheet):
    """Both forms: the element carrying the sheet, and anything under it."""
    parts = re.split(r"(\s*>\s*|\s+)", selector.strip())
    parts = [compound(p) if i % 2 == 0 else (" > " if ">" in p else " ") for i, p in enumerate(parts)]
    inner = "".join(parts)
    if inner == ":root":
        return [f".uss-{sheet}"]
    head, tail = parts[0], "".join(parts[1:])
    own = f".uss-{sheet}" + head if head.startswith((".", "[", ":")) else f".uss-{sheet}"
    if head == "*":
        own = f".uss-{sheet}"
    return [f".gp .uss-{sheet} {inner}", f".gp {own}{tail}"]


def value_of(prop, value):
    value = value.strip()
    if LENGTH.match(prop):
        value = re.sub(r"(?<![\w.#-])(-?(?!0(?![.\d]))\d+(\.\d+)?)(?![\w.%-])", r"\1px", value)
    return value


def declarations(body):
    out = []
    for line in body.split(";"):
        if ":" not in line:
            continue
        prop, value = line.split(":", 1)
        prop, value = prop.strip(), value.strip()
        # A 50 % radius is the shape (dots, badges, rings), not the skin: it stays.
        if not KEEP.match(prop) and not (re.match(r"border(-\w+-\w+)?-radius$", prop) and value == "50%"):
            continue
        if prop == "-unity-text-align":
            vertical, horizontal = value.split("-", 1)
            flex, align = TEXT_ALIGN[horizontal]
            out.append(f"--gp-text-v: {TEXT_ALIGN[vertical]}")
            out.append(f"--gp-text-h: {flex}")
            out.append(f"--gp-text-align: {align}")
        elif prop == "-unity-font-style":
            out.append(f"font-weight: {'bold' if 'bold' in value else 'normal'}")
            out.append(f"font-style: {'italic' if 'italic' in value else 'normal'}")
        elif prop == "letter-spacing":
            # TextCore tracks in hundredths of the font size.
            match = re.match(r"var\(\s*(--[\w-]+)", value)
            raw = TOKENS.get(match.group(1), "0") if match else value
            number = float(re.match(r"-?[\d.]+", raw).group(0)) if re.match(r"-?[\d.]+", raw) else 0
            out.append(f"letter-spacing: {number / 100:g}em")
        else:
            out.append(f"{prop}: {value_of(prop, value)}")
    return out


def main():
    sheets = sorted(p for p in UI.rglob("*.uss") if p.relative_to(UI).parts[0] not in SKIP_DIRS)
    names = {}
    for path in sheets:
        names.setdefault(path.stem, []).append(path)
    clashes = {name: paths for name, paths in names.items() if len(paths) > 1}
    if clashes:
        raise SystemExit(f"Two sheets share a name, so one scope class can't tell them apart: {clashes}")

    # Token and theme sheets first: component and template sheets override them, as in game.
    def rank(path):
        rel = path.relative_to(UI).as_posix()
        if "/Tokens/" in "/" + rel or path.stem == "MachineInterfaceTheme":
            return 0, rel
        if "/Components/" in rel:
            return 1, rel
        return 2, rel

    for path in sheets:
        for _, body in rules(strip_comments(path.read_text(encoding="utf-8-sig"))):
            for line in body.split(";"):
                name, colon, value = line.partition(":")
                if colon and name.strip().startswith("--"):
                    TOKENS.setdefault(name.strip(), value.strip())

    css = ["/* Generated by uss2css.py from the shipped USS: layout only. Don't edit; edit skin.css. */"]
    reset = ",\n".join(f".gp .{name}" for name in SPECIMEN_CLASSES)
    css.append(f"""
/* ── Undo the specimens' layout and UI Toolkit's defaults ── */
{reset} {{
    position: relative;
    left: auto;
    top: auto;
    right: auto;
    bottom: auto;
    width: auto;
    height: auto;
    min-width: 0;
    min-height: 0;
    opacity: 1;
}}
""")
    css.append(BASE)
    css.append(".gp {\n" + "".join(f"    {name}: {value};\n" for name, value in TOKENS.items()) + "}")
    for path in sorted(sheets, key=rank):
        block = []
        for selector, body in rules(read(path, set())):
            if selector.startswith("@"):
                continue
            decls = declarations(body)
            if not decls:
                continue
            selectors = []
            for part in selector.split(","):
                selectors.extend(scope(part, path.stem))
            block.append(",\n".join(selectors) + " {\n    " + ";\n    ".join(decls) + ";\n}")
        css.append(f"\n/* ── {path.relative_to(REPO).as_posix()} ── */")
        css.extend(block)
    (HERE / "shipped.css").write_text("\n".join(css) + "\n", encoding="utf-8", newline="\n")
    print(f"shipped.css: {len(sheets)} sheets")


if __name__ == "__main__":
    main()
