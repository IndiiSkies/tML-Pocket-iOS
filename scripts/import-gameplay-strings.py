#!/usr/bin/env python3
"""Copy the original flat UI localization section, including HJSON multiline text."""
from pathlib import Path
import argparse,json,re,textwrap,hashlib
ROOT=Path(__file__).resolve().parent.parent

def read_ui(source):
    lines=source.split('\nUI: {',1)[1].splitlines();result={};i=0
    while i<len(lines):
        line=lines[i];i+=1
        if not line.strip() or line.strip()=='}' or line.lstrip().startswith('//'):continue
        match=re.fullmatch(r'\s+(\w+):\s*(.*?)\s*',line)
        if not match:raise ValueError('Unexpected original UI localization syntax: '+line)
        key,value=match.groups()
        if not value:
            if i>=len(lines) or lines[i].strip()!="'''":raise ValueError('Unexpected multiline value: '+key)
            i+=1;block=[]
            while i<len(lines) and lines[i].strip()!="'''":block.append(lines[i]);i+=1
            if i>=len(lines):raise ValueError('Unterminated multiline value: '+key)
            i+=1;value=textwrap.dedent('\n'.join(block))
        elif value.startswith('"'):value=json.loads(value)
        result[key]=value
    return result

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source',type=Path,help='MobileLauncher.Gameplay/Localization directory')
    args=parser.parse_args();output=ROOT/'Assets/PocketGameplayStrings';output.mkdir(exist_ok=True)
    sources={}
    for lang in ['en-US','zh-Hans']:
        path=args.source/(lang+'_Mods.MobileJoystick.hjson');data=path.read_bytes()
        values=read_ui(data.decode('utf-8'))
        (output/(lang+'.json')).write_text(json.dumps(values,ensure_ascii=False,indent=2)+'\n')
        sources[path.name]=hashlib.sha256(data).hexdigest();print(lang,len(values),'original strings')
    (output/'sources.json').write_text(json.dumps({'source':'MobileLauncher.Gameplay/Localization','license':'GPL-3.0','sha256':sources},indent=2)+'\n')
if __name__=='__main__':main()
