#!/usr/bin/env python3
"""Export vendored Pocket SVG layers as vector PDFs for the native Swift skin.
Requires rsvg-convert (librsvg); no game textures or game runtime are used.
"""
from pathlib import Path
import subprocess
import copy
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
NS = '{http://www.w3.org/2000/svg}'
LAYERS = {
    'PocketControlArtwork.svg': ['aim-knob', 'aim-only-knob', 'aim-mode', 'aim', 'satchel', 'settings',
        'jump', 'hook', 'interact', 'smart-on', 'smart', 'use', 'navy', 'ocean', 'pine', 'pressed', 'pad', 'knob', 'keyboard', 'magnify', 'reduce'],
    'PocketControlAdditionalArtwork.svg': {
        'MobileControls-Heal': 'heal', 'MobileControls-Map': 'map', 'MobileControls-PhoneMountGlyph': 'mount',
        'MobileControls-Mana': 'mana', 'MobileControls-Buff': 'buff', 'MobileControls-ChatBubble': 'chat',
        'MobileControls-MapStyle': 'minimap', 'MobileControls-PhoneEditorSlot': 'editor'},
}
for filename, names in LAYERS.items():
    source = ET.parse(ROOT / 'Native/Launcher' / filename).getroot()
    groups = {g.get('id'): g for g in source.iter(NS + 'g')}
    for name in names:
        output = names[name] if isinstance(names, dict) else name
        svg = ET.Element(NS + 'svg', dict(source.attrib))
        svg.append(groups[name])
        subprocess.run(['rsvg-convert', '--format=pdf', '--output',
            str(ROOT / 'Assets/PocketControls' / (output + '.pdf'))], input=ET.tostring(svg), check=True)
# These three upstream sprites include their own circular button background.
# Keep the bottle paths separate so pressed/idle bases are never drawn twice.
source = ET.parse(ROOT / 'Native/Launcher/PocketControlAdditionalArtwork.svg').getroot()
for kind in ['Heal', 'Mana', 'Buff']:
    original = next(g for g in source.iter(NS + 'g') if g.get('id') == 'MobileControls-' + kind)
    icon = copy.deepcopy(original)
    for index, path in reversed(list(enumerate(list(icon)))):
        if index in [0, 1, 2, 5]: icon.remove(path)
    svg = ET.Element(NS + 'svg', dict(source.attrib)); svg.append(icon)
    subprocess.run(['rsvg-convert', '--format=pdf', '--output',
        str(ROOT / 'Assets/PocketControls' / (kind.lower() + '-glyph.pdf'))], input=ET.tostring(svg), check=True)
print('Exported 32 Pocket vector layers.')
