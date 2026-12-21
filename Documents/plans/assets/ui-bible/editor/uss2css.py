"""Convert the shipped MapEditor.uss to the UI bible's CSS, rule for rule: editor/map-editor.css.

    python Documents/plans/assets/ui-bible/editor/uss2css.py

Rerun after MapEditor.uss changes. It overwrites map-editor.css, so carry a prototype's rules to the USS first.
What can't be said the same way in CSS is converted and marked:
- @import dropped (tokens.css is global on the page).
- -unity-font-definition Disket/Kode -> font-family var(--ui-font-label|text).
- -unity-text-align -> text-align plus the flex alignment that puts a Label's text in the same place.
- -unity-background-image-tint-color: var(--ui-glyph-*) -> opacity (the bible's glyph tokens are alphas);
  any other colour -> background-color, drawn through a mask (map-editor.js adds .me-tint and the mask image).
- -unity-background-scale-mode -> background-size / mask-size.
- text-overflow: ellipsis -> also display: block (CSS draws an ellipsis only in a block box).
- Type selectors (Label, Button, ...) -> the classes the runtime gives those controls.
- :hover / :active / :focus / :disabled rules get .is-hover / .is-pressed / .is-focus / .unity-disabled twins.
"""
import datetime
import pathlib
import re

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parents[4]
src = REPO / "Assets/Content/Systems/UI/MapEditor/MapEditor.uss"
dst = HERE / "map-editor.css"
text = open(src, encoding="utf-8").read()

text = re.sub(r'@import url\("[^"]*"\);\s*\n', "", text)

FONTS = {"DisketMonoBoldSDF": "var(--ui-font-label)", "KodeMonoSDF": "var(--ui-font-text)"}


def font(m):
    for key, fam in FONTS.items():
        if key in m.group(1):
            return f"font-family: {fam}, monospace; /* USS: -unity-font-definition {key} */"
    raise SystemExit("unknown font " + m.group(1))


text = re.sub(r"-unity-font-definition:\s*url\(\"([^\"]*)\"\);", font, text)

ALIGN = {
    "upper-left": ("flex-start", "flex-start", "left"),
    "upper-center": ("flex-start", "center", "center"),
    "upper-right": ("flex-start", "flex-end", "right"),
    "middle-left": ("center", "flex-start", "left"),
    "middle-center": ("center", "center", "center"),
    "middle-right": ("center", "flex-end", "right"),
    "lower-left": ("flex-end", "flex-start", "left"),
    "lower-center": ("flex-end", "center", "center"),
    "lower-right": ("flex-end", "flex-end", "right"),
}


def align(m):
    indent, value = m.group(1), m.group(2)
    jc, ai, ta = ALIGN[value]
    return (f"{indent}text-align: {ta}; /* USS: -unity-text-align: {value} */\n"
            f"{indent}justify-content: {jc}; /* web-only: places a Label's text */\n"
            f"{indent}align-items: {ai}; /* web-only */")


text = re.sub(r"^([ \t]*)-unity-text-align:\s*([a-z-]+);", align, text, flags=re.M)


def tint(m):
    indent, value = m.group(1), m.group(2).strip()
    g = re.fullmatch(r"var\((--ui-glyph-[a-z]+)\)", value)
    if g:
        return f"{indent}opacity: var({g.group(1)}); /* USS: -unity-background-image-tint-color: {value} (a white glyph) */"
    return (f"{indent}background-color: {value}; /* USS: -unity-background-image-tint-color: {value}; "
            f"web: the glyph is a mask (.me-tint) */")


text = re.sub(r"^([ \t]*)-unity-background-image-tint-color:\s*([^;]+);", tint, text, flags=re.M)

SCALE = {
    "scale-to-fit": "background-size: contain; background-repeat: no-repeat; background-position: center; "
                    "-webkit-mask-size: contain; mask-size: contain;",
    "stretch-to-fill": "background-size: 100% 100%; background-repeat: no-repeat; "
                       "-webkit-mask-size: 100% 100%; mask-size: 100% 100%;",
    "scale-and-crop": "background-size: cover; background-position: center;",
}
text = re.sub(r"-unity-background-scale-mode:\s*([a-z-]+);",
              lambda m: SCALE[m.group(1)] + f" /* USS: -unity-background-scale-mode: {m.group(1)} */", text)

text = text.replace('url("project://database/Assets/', 'url("../../../../../Assets/')

# An ellipsis needs a block box on the web; the bible's .ui makes every element a flex box.
text = re.sub(r"^([ \t]*)text-overflow:\s*ellipsis;",
              lambda m: f"{m.group(1)}text-overflow: ellipsis;\n{m.group(1)}display: block; /* web-only: CSS draws an ellipsis only in a block box */",
              text, flags=re.M)

leftover = sorted(set(re.findall(r"-unity-[a-z-]+", re.sub(r"/\*.*?\*/", "", text, flags=re.S))))
if leftover:
    print("unconverted:", leftover)

# State twins: a :hover/:active/:focus selector gets a twin with the bible's state class.
TWIN = [(":hover", ".is-hover"), (":active", ".is-pressed"), (":focus", ".is-focus"), (":disabled", ".unity-disabled")]


def twin_selector(sel):
    out = sel
    for pseudo, cls in TWIN:
        out = re.sub(re.escape(pseudo) + r"(?![\w-])", cls, out)
    return out


TYPES = {"Label": ".unity-label", "Button": ".unity-button", "TextField": ".unity-text-field", "Toggle": ".unity-toggle",
         "Slider": ".unity-slider", "ScrollView": ".unity-scroll-view", "DropdownField": ".unity-popup-field"}


def add_twins(block):
    # block: "selector list {". USS type selectors become the class the runtime gives that control.
    for t, cls in TYPES.items():
        block = re.sub(r"(?<![\w.#-])" + t + r"(?![\w-])", cls, block)
    sels = [s.strip() for s in block.split(",")]
    extra = [twin_selector(s) for s in sels if any(p in s for p, _ in TWIN)]
    # :disabled means nothing on a div: the twin is the only rule that applies on the page.
    extra = [e for e in extra if e not in sels]
    if not extra:
        return block
    return ",\n".join(sels + extra)


out, pos = [], 0
for m in re.finditer(r"(?:^|(?<=\}))([^{}]*?)\{", text, flags=re.S):
    pre, sel = m.group(0)[: m.start(1) - m.start(0)], m.group(1)
    # Keep a leading comment attached to the selector text untouched.
    comment_end = sel.rfind("*/")
    head, selector = (sel[: comment_end + 2], sel[comment_end + 2:]) if comment_end >= 0 else ("", sel)
    lead = re.match(r"\s*", selector).group(0)
    body = selector.strip()
    out.append(text[pos:m.start(1)] + head + lead + (add_twins(body) if body else "") + " {")
    pos = m.end()
out.append(text[pos:])
text = "".join(out)

header = """/* ══════════════════════════════════════════════════════════════════════════
 * Map editor: Assets/Content/Systems/UI/MapEditor/MapEditor.uss as CSS, rule for rule
 * ══════════════════════════════════════════════════════════════════════════
 * Made by uss2css.py from the shipped sheet on {date}, so the page draws what the game draws. Prototype here, then
 * copy each rule back to MapEditor.uss: running uss2css.py again overwrites this file.
 *
 * What CSS says differently is marked: fonts are the --ui-font-* tokens, -unity-text-align is text-align plus the flex
 * alignment that puts a Label's text there, a white glyph's tint is its opacity (the bible's glyph tokens are alphas),
 * a coloured tint is a mask over background-color (.me-tint), an ellipsis needs a block box, and every :hover,
 * :active, :focus and :disabled rule has its .is-hover, .is-pressed, .is-focus or .unity-disabled twin. */

"""
open(dst, "w", encoding="utf-8", newline="\n").write(header.replace("{date}", datetime.date.today().isoformat()) + text.lstrip())
print("wrote", dst)
