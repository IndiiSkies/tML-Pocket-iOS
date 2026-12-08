"""Patch only an isolated experimental build's generated Xamarin startup."""
from pathlib import Path
import sys

path = Path(sys.argv[1])
source = path.read_text()
original = "mono_jit_set_aot_mode (MONO_AOT_MODE_INTERP);"
replacement = r'''// RAL experimental dual-mode runtime. Mode is selected before Mono starts.
	const char *ral_requested_jit = getenv ("RAL_ENABLE_JIT");
	uint32_t ral_csflags = 0;
	typedef int (*RALCsops)(pid_t, unsigned int, void *, size_t);
	RALCsops ral_csops = (RALCsops)dlsym (RTLD_DEFAULT, "csops");
	bool ral_debugged = ral_csops && ral_csops (getpid (), 0, &ral_csflags, sizeof (ral_csflags)) == 0
		&& (ral_csflags & 0x10000000u) != 0;
	bool ral_jit = ral_requested_jit && strcmp (ral_requested_jit, "1") == 0 && ral_debugged;
	fprintf (stderr, "RAL: experimental Mono startup: %s (debugged=%d)\n",
		ral_jit ? "JIT requested; execution not yet verified" : "JITless", ral_debugged);
	mono_jit_set_aot_mode (ral_jit ? MONO_AOT_MODE_NORMAL : MONO_AOT_MODE_INTERP);'''
marker = "// RAL experimental dual-mode runtime."
if marker not in source:
    if source.count(original) != 1:
        raise SystemExit("Unexpected generated startup; refusing to change runtime mode")
    source = source.replace("#include <stdlib.h>",
                            "#include <stdlib.h>\n#include <stdint.h>\n#include <stdio.h>\n"
                            "#include <string.h>\n#include <unistd.h>\n#include <dlfcn.h>")
    source = source.replace(original, replacement)
    path.write_text(source)
