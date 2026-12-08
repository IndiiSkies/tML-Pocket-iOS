"""Apply the small, independent Mono iOS experiment to the pinned upstream tree."""
from pathlib import Path
import sys

root = Path(sys.argv[1])
project = root / "src/mono/mono.proj"
source = project.read_text()
old = '<_MonoCMakeArgs Include="-DENABLE_MINIMAL=jit,logging" />'
new = '<_MonoCMakeArgs Include="-DENABLE_MINIMAL=logging" />'
if source.count(old) == 1:
    project.write_text(source.replace(old, new))
elif source.count(new) != 1:
    raise SystemExit("Unexpected upstream Mono build configuration")

path = root / "src/mono/mono/utils/mono-mmap.c"
source = path.read_text()
marker = "/* RAL iOS JIT allocation authorization point. */"
if marker not in source:
    anchor = "void*\nmono_valloc (void *addr, size_t length, int flags, MonoMemAccountType type)"
    hook = '''/* RAL iOS JIT allocation authorization point. */
#if defined(TARGET_IOS) && !defined(MONO_CROSS_COMPILE) && !defined(DISABLE_JIT)
void ral_mono_jit_authorize (void *memory, size_t length);
__attribute__((noinline, used)) void
ral_mono_jit_authorize (void *memory, size_t length)
{
    /* A debugger can authorize the newly allocated pages before code emission.
     * The empty asm retains this ABI boundary in optimized builds. */
    __asm__ volatile ("" : : "r" (memory), "r" (length) : "memory");
}
#endif

'''
    allocation = "\tmono_account_mem (type, (ssize_t)length);\n\n\treturn ptr;"
    authorization = '''\tmono_account_mem (type, (ssize_t)length);
#if defined(TARGET_IOS) && !defined(MONO_CROSS_COMPILE) && !defined(DISABLE_JIT)
    if (flags & MONO_MMAP_EXEC)
        ral_mono_jit_authorize (ptr, length);
#endif

\treturn ptr;'''
    if source.count(anchor) != 2 or source.count(allocation) != 1:
        raise SystemExit("Unexpected upstream Mono allocation code")
    # The first implementation is Unix mmap; the second is Windows VirtualAlloc.
    source = source.replace(anchor, hook + anchor, 1).replace(allocation, authorization)
    path.write_text(source)
