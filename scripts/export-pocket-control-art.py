#!/usr/bin/env python3
"""Export vendored Pocket SVG layers as vector PDFs for the native Swift skin.
Requires rsvg-convert (librsvg); no game textures or game runtime are used.
"""
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
NS = '{http://www.w3.org/2000/svg}'
LAYERS = {
    'PocketControlArtwork.svg': ['aim-knob', 'aim-only-knob', 'aim-mode', 'satchel', 'settings',
        'jump', 'hook', 'interact', 'smart-on', 'use', 'navy', 'ocean', 'pine', 'pressed', 'pad', 'knob'],
    'PocketControlAdditionalArtwork.svg': {
        'MobileControls-Heal': 'heal', 'MobileControls-Map': 'map', 'MobileControls-PhoneMountGlyph': 'mount'},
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
print('Exported 19 Pocket vector layers.')
