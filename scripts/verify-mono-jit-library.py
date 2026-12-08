"""Reject interpreter-only archives before linking the experimental app."""
import subprocess
import sys

symbols = subprocess.run(["xcrun", "nm", "-g", sys.argv[1]],
                         check=True, capture_output=True, text=True).stdout
required = {"_mono_arch_emit_prolog", "_mono_arch_output_basic_block", "_ral_mono_jit_authorize"}
defined = {line.split()[-1] for line in symbols.splitlines()
           if len(line.split()) >= 3 and line.split()[-2] == "T"}
missing = required - defined
if missing:
    raise SystemExit("Not a JIT compiler archive; missing " + ", ".join(sorted(missing)))
print("Mono native JIT compiler present; device execution remains to be verified")
