"""LLDB helper for the experimental Mono runtime; keep attached while JIT runs.

Import after creating the executable target, before continuing its first launch.
iOS can reject execution of generated pages even with CS_DEBUGGED. Writing the
same byte through debugserver authorizes newly allocated executable pages.
"""
import lldb


def authorize(frame, bp_loc, internal_dict):
    process = frame.GetThread().GetProcess()
    address = frame.FindRegister("x0").GetValueAsUnsigned()
    length = frame.FindRegister("x1").GetValueAsUnsigned()
    if not address or not length:
        return False
    # iPhone ARM64 uses 16 KiB pages. Touch the allocated range on each.
    page_size = 16384
    end = address + length
    while address < end:
        error = lldb.SBError()
        data = process.ReadMemory(address, 1, error)
        if error.Fail() or len(data) != 1:
            print("RAL JIT: cannot read emitted page:", error)
            return True
        written = process.WriteMemory(address, data, error)
        if error.Fail() or written != 1:
            print("RAL JIT: cannot authorize emitted page:", error)
            return True
        address = (address // page_size + 1) * page_size
    return False


def __lldb_init_module(debugger, internal_dict):
    target = debugger.GetSelectedTarget()
    # Break at the actual function entry, where x0/x1 still contain its ABI
    # arguments. Name breakpoints can include inline instances and prologues.
    # The system routine catches inlined Mono cache flushes as well. It has no
    # C debug prologue, so the breakpoint receives the original x0/x1 arguments.
    bp = target.BreakpointCreateByName("sys_icache_invalidate")
    bp.SetScriptCallbackFunction(__name__ + ".authorize")
    print("RAL JIT: installed Mono code-page authorization breakpoint", bp.GetID())
