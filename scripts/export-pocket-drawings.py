#!/usr/bin/env python3
"""Compile the Android launcher's geometric recipes into native Core Graphics PDFs."""
import hashlib
import json
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
DIRECTORY = ROOT / 'Assets/PocketDrawings'

def paint(value):
    if value is None:
        return 'none', None
    if len(value) == 9 and value.startswith('#'):
        return '#' + value[3:], str(int(value[1:3], 16) / 255)
    return value, None

def main():
    source = DIRECTORY / 'recipes.json'
    recipes = json.loads(source.read_bytes())
    for name, (size, viewport, operations) in recipes.items():
        if name.startswith('/') or '..' in Path(name).parts:
            raise ValueError('Invalid recipe path')
        svg = ET.Element('svg', xmlns='http://www.w3.org/2000/svg', width=str(size[0]), height=str(size[1]),
                         viewBox=f'0 0 {viewport[0]} {viewport[1]}')
        for kind, path, fill, stroke, width in operations:
            if kind != 'svgPath':
                raise ValueError('Unsupported drawing operation: ' + kind)
            attributes = {'d': path, 'stroke-width': str(width), 'stroke-linecap': 'round', 'stroke-linejoin': 'round'}
            for key, value in [('fill', fill), ('stroke', stroke)]:
                color, alpha = paint(value)
                attributes[key] = color
                if alpha is not None:
                    attributes[key + '-opacity'] = alpha
            ET.SubElement(svg, 'path', attributes)
        destination = DIRECTORY / (name + '.pdf')
        destination.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(['rsvg-convert', '--format', 'pdf', '--output', str(destination)], input=ET.tostring(svg), check=True)
    (DIRECTORY / 'index.json').write_text(json.dumps({'format': 1, 'recipeSHA256': hashlib.sha256(source.read_bytes()).hexdigest(),
        'sizes': {name: recipe[0] for name, recipe in recipes.items()}}, indent=2) + '\n')
    print(f'Exported {len(recipes)} original recipes as native PDF artwork')

if __name__ == '__main__':
    main()
