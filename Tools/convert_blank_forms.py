"""Turns /tg/station's printable forms (config/blanks.json, HTML) into the blocks our photocopier lays out on paper
(Assets/Content/Data/Paper/Resources/BlankForms.json, read by Systems/Bureaucracy/BlankForms.cs).

    python Tools/convert_blank_forms.py <tgstation root>
"""
import json
import re
import sys
from html.parser import HTMLParser
from pathlib import Path

COLOURS = {'royalblue': '#4169E1', 'firebrick': '#B22222', 'darkorange': '#FF8C00', 'darkviolet': '#9400D3',
           'steelblue': '#4682B4', 'darkgoldenrod': '#B8860B', 'slategray': '#708090'}
HEADINGS = {'h1', 'h2', 'h3', 'h4'}
BREAKS = {'p', 'br', 'h1', 'h2', 'h3', 'h4', 'h6', 'dt', 'dd', 'li', 'ul', 'dl', 'table', 'center', 'tr', 'td', 'th', 'b'}
FIELD = re.compile(r'^(?P<before>[^\[\]]{0,12})\[(?P<line>_{2,})\](?P<after>[^\[\]]{0,8})$')
# A blank to fill in; a single [_] is a box to tick and keeps its brackets.
BLANK = re.compile(r'\[(_{2,})\]')
FIXES = {'Judgemnt': 'Judgment'}


class Form(HTMLParser):
    def __init__(self):
        super().__init__()
        self.blocks, self.text, self.open, self.colour, self.cells = [], '', [], '', None

    def flush(self):
        text = re.sub(r'\s+', ' ', self.text).strip()
        self.text = ''
        if not text:
            return
        if self.cells is not None:
            self.cells[-1].append(BLANK.sub(r'\1', text))
            return
        field = FIELD.match(text)
        if re.match(r'(x )?- - -', text):
            self.blocks.append({'t': 'rule'})
        elif field:
            self.blocks.append({'t': 'field', 's': field['before'].strip(), 'n': len(field['line']), 'e': field['after'].strip()})
        else:
            kind = ('band' if self.colour else 'head' if HEADINGS & set(self.open)
                    else 'fine' if 'font' in self.open else 'label' if {'strong', 'b'} & set(self.open) else 'text')
            self.blocks.append({'t': kind, 's': ('- ' if 'li' in self.open else '') + BLANK.sub(r'\1', text)})

    def handle_starttag(self, tag, attributes):
        if tag in BREAKS or tag in {'hr', 'strong', 'font'}:
            self.flush()
        attributes = dict(attributes)
        if tag == 'hr':
            self.blocks.append({'t': 'rule'})
        elif tag == 'table' and attributes.get('bgcolor'):
            self.colour = attributes['bgcolor']
        elif tag == 'tr' and not self.colour:
            self.cells = []
        elif tag == 'td':
            self.cells.append([])
        if tag not in {'hr', 'br'}:
            self.open.append(tag)

    def handle_startendtag(self, tag, attributes):
        self.handle_starttag(tag, attributes)

    def handle_endtag(self, tag):
        if tag in BREAKS or tag in {'strong', 'font', 'div'}:
            self.flush()
        if tag == 'table':
            self.colour = ''
        elif tag == 'tr' and self.cells is not None:
            cells, self.cells = ['\n'.join(cell) for cell in self.cells], None
            if any(cells):
                self.blocks.append({'t': 'row', 'c': cells})
        if tag in self.open:
            self.open.reverse()
            self.open.remove(tag)
            self.open.reverse()

    def handle_data(self, data):
        self.text += data


def convert(blank):
    form = Form()
    html = ''.join(blank['info'])
    for wrong, right in FIXES.items():
        html, blank['name'] = html.replace(wrong, right), blank['name'].replace(wrong, right)
    form.feed(html)
    form.flush()
    colour = re.search(r'bgcolor="(\w+)"', html)
    blocks = [block for i, block in enumerate(form.blocks)
              if block['t'] != 'rule' or (0 < i < len(form.blocks) - 1 and form.blocks[i - 1]['t'] not in ('rule', 'band'))]
    return {'code': blank['code'], 'category': blank['category'], 'name': blank['name'],
            'colour': COLOURS[colour[1]] if colour else '', 'blocks': blocks}


blanks = json.loads((Path(sys.argv[1]) / 'config/blanks.json').read_text(encoding='utf-8'))
forms = [convert(blank) for blank in blanks]
out = Path(__file__).resolve().parents[1] / 'Assets/Content/Data/Paper/Resources/BlankForms.json'
lines = []
for form in forms:
    blocks = ',\n'.join('      ' + json.dumps(block, ensure_ascii=False) for block in form.pop('blocks'))
    lines.append('    {' + json.dumps(form, ensure_ascii=False)[1:-1] + ', "blocks": [\n' + blocks + '\n    ]}')
out.write_text('{"forms": [\n' + ',\n'.join(lines) + '\n]}\n', encoding='utf-8', newline='\n')
print(len(forms), 'forms ->', out)
