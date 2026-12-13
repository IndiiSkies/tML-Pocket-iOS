#!/usr/bin/env python3
"""Regression: neither native nor managed logs may wait for an attached console."""
from pathlib import Path
import subprocess, tempfile, json
root=Path(__file__).resolve().parents[2]
subprocess.run(['dotnet','build',str(Path(__file__).with_name('ProcessCapture.csproj'))],cwd=root,check=True,capture_output=True)
with tempfile.TemporaryDirectory(prefix='pocket-capture-test-') as temporary:
    marker=Path(temporary)/'completed'
    child=subprocess.Popen(['dotnet',str(Path(__file__).parent/'bin/Debug/net10.0/ProcessCapture.dll'),str(marker)],cwd=root,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
    try:
        child.wait(timeout=10) # Deliberately leave both console pipes undrained.
        assert child.returncode==0,(child.returncode,child.stderr.read().decode())
        assert marker.exists(),'Capture did not finish'
        result=json.loads(marker.read_text())
        assert result['managed']==1048832 and result['captured']==result['managed']+result['nativeAccepted'],'Incomplete managed/accepted native capture'
        print('PASS: undrained console/native pipes do not block; managed and accepted native output preserved',result)
    finally:
        if child.poll() is None: child.kill();child.wait()
