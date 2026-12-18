"""LLDB authorization for the independent CoreCLR RX/RW backend experiment."""
import lldb
import struct
import time
import os

authorization_stats = {"requests": 0, "pages": 0, "seconds": 0.0}


def _read(process, address, length):
    error = lldb.SBError()
    data = process.ReadMemory(address, length, error)
    if error.Fail() or len(data) != length:
        raise RuntimeError("memory read failed: " + str(error))
    return data


def _write(process, address, data):
    error = lldb.SBError()
    if process.WriteMemory(address, data, error) != len(data) or error.Fail():
        raise RuntimeError("memory write failed: " + str(error))


def _authorize(process, base, length):
    if not base or base % 16384 or length <= 0 or length > 128 * 1024 * 1024:
        raise RuntimeError("invalid RX allocation request")
    started = time.monotonic()
    if length >= 65536:
        print(f"RAL CoreCLR: authorizing {length / (1024 * 1024):.1f} MiB of executable memory", flush=True)
    step = 1024 * 1024 if length >= 65536 else 16384
    for offset in range(0, length, step):
        count = min(step, length - offset) if length >= 65536 else 1
        _write(process, base + offset, _read(process, base + offset, count))
    authorization_stats["requests"] += 1
    authorization_stats["pages"] += (length + 16383) // 16384
    authorization_stats["seconds"] += time.monotonic() - started
    if length >= 65536:
        print(f"RAL CoreCLR: authorization finished in {time.monotonic() - started:.1f}s", flush=True)


def exception_probe(frame, location, internal_dict):
    """Inspect the original exception before a failing native unwind hides it."""
    process = frame.GetThread().GetProcess()
    address = frame.FindRegister("x0").GetValueAsUnsigned()
    error = lldb.SBError()
    for _ in range(4):
        data = process.ReadMemory(address, 112, error)
        if error.Fail() or len(data) != 112:
            print("RAL exception probe: cannot read object", hex(address), error)
            break
        message = struct.unpack_from('<Q', data, 16)[0]
        inner = struct.unpack_from('<Q', data, 32)[0]
        hresult = struct.unpack_from('<I', data, 108)[0]
        text = '<message not initialized>'
        if message:
            header = process.ReadMemory(message, 12, error)
            if error.Success() and len(header) == 12:
                count = struct.unpack_from('<I', header, 8)[0]
                if count < 8192:
                    text = process.ReadMemory(message + 12, count * 2, error).decode('utf-16-le', errors='replace')
        print('RAL original exception:', hex(hresult), text)
        if not inner: break
        address = inner
    return True


def install_exception_probe(debugger):
    debugger.HandleCommand('settings set target.skip-prologue false')
    bp = debugger.GetSelectedTarget().BreakpointCreateByName('IL_Throw')
    bp.SetScriptCallbackFunction(__name__ + '.exception_probe')


def code_ready(frame, location, internal_dict):
    process = frame.GetThread().GetProcess()
    base = frame.FindRegister("x0").GetValueAsUnsigned()
    length = frame.FindRegister("x1").GetValueAsUnsigned()
    acknowledgement = frame.FindRegister("x2").GetValueAsUnsigned()
    stack = frame.FindRegister("sp").GetValueAsUnsigned()
    if not base or base % 16384 or not (stack <= acknowledgement < stack + 1024 * 1024) or length == 0 or length > 128 * 1024 * 1024:
        print("RAL CoreCLR: invalid RX allocation request")
        return True
    try:
        _authorize(process, base, length)
        _write(process, acknowledgement, b"\x01\x00\x00\x00")
        if os.environ.get("RAL_JIT_COMPANION") == "1" and frame.GetFunctionName() == "RAL_CoreClrProbeReady":
            print("RAL_COMPANION_PROBE_OK", flush=True)
    except Exception as error:
        print("RAL CoreCLR: authorization failed:", error)
        return True
    return False


def _bounded_frames(thread):
    result = []
    for index in range(24):
        frame = thread.GetFrameAtIndex(index)
        if not frame.IsValid(): break
        result.append(frame)
    return result


_startup_failures = 0
def startup_allocation_failure(frame, location, internal_dict):
    global _startup_failures
    name = frame.GetFunctionName() or ''
    code = frame.FindRegister('x0').GetValueAsUnsigned() & 0xffffffff
    if 'OutOfMemory' not in name and 'ThrowOM' not in name and 'OUT_OF_MEMORY' not in name and code != 0x8007000e:
        return False
    if _startup_failures < 4:
        _startup_failures += 1
        print('RAL startup allocation failure:', name, hex(code), flush=True)
        for entry in _bounded_frames(frame.GetThread()):
            print('RAL startup stack:', entry.GetFunctionName() or str(entry.GetPCAddress()), flush=True)
    return False


_phase_seen = set()
_phase_returns = {}
_phase_arguments = {}
_phase_counts = {}
def startup_phase_return(frame, location, internal_dict):
    name = _phase_returns.get(location.GetBreakpoint().GetID(), 'startup')
    value = frame.FindRegister('x0').GetValueAsUnsigned()
    count = _phase_counts.get(name, 0)
    _phase_counts[name] = count + 1
    allocator = any(part in name for part in ('::Reserve(', '::Commit(', 'DoubleMapped', 'VirtualReserve', 'VirtualCommit'))
    if count < 2 or (allocator and value == 0 and count < 20):
        arguments = _phase_arguments.get((name, frame.GetThread().GetThreadID()), [])
        print('RAL startup return:', name, hex(value), 'args=', arguments, flush=True)
        if allocator and value == 0:
            for entry in _bounded_frames(frame.GetThread())[:12]:
                print('RAL failed allocation stack:', entry.GetFunctionName() or str(entry.GetPCAddress()), flush=True)
    return False

def startup_phase(frame, location, internal_dict):
    name = frame.GetFunctionName() or str(frame.GetSymbol().GetName())
    _phase_arguments[(name, frame.GetThread().GetThreadID())] = [hex(frame.FindRegister('x'+str(i)).GetValueAsUnsigned()) for i in range(5)]
    if name in _phase_seen:
        return False
    _phase_seen.add(name)
    print('RAL startup phase:', name, flush=True)
    try:
        target = frame.GetThread().GetProcess().GetTarget()
        symbol = frame.GetSymbol()
        end = symbol.GetEndAddress().GetLoadAddress(target)
        for instruction in target.ReadInstructions(symbol.GetStartAddress(), 256):
            address = instruction.GetAddress().GetLoadAddress(target)
            if address >= end:
                break
            if instruction.GetMnemonic(target) in ('ret', 'retab'):
                bp = target.BreakpointCreateByAddress(address)
                bp.SetOneShot(False)
                bp.SetScriptCallbackFunction(__name__ + '.startup_phase_return')
                _phase_returns[bp.GetID()] = name
    except Exception as error:
        print('RAL startup return probe unavailable:', str(error), flush=True)
    return False


_native_throws = 0
def startup_native_throw(frame, location, internal_dict):
    global _native_throws
    if _native_throws >= 4: return False
    frames = _bounded_frames(frame.GetThread())
    if not any(entry.GetModule().GetFileSpec().GetFilename() == 'libcoreclr.dylib' for entry in frames):
        return False
    _native_throws += 1
    print('RAL native startup exception:', frame.GetFunctionName(), flush=True)
    for entry in frames:
        print('RAL native exception stack:', entry.GetFunctionName() or str(entry.GetPCAddress()), flush=True)
    return False


def __lldb_init_module(debugger, internal_dict):
    debugger.HandleCommand("settings set auto-confirm true")
    debugger.HandleCommand("settings set target.skip-prologue false")
    debugger.HandleCommand("settings set target.process.disable-memory-cache true")
    debugger.HandleCommand("settings set platform.plugin.darwin.ignored-exceptions EXC_BAD_ACCESS")
    debugger.HandleCommand("process handle -p true -s false -n false SIGSEGV SIGBUS SIGPIPE SIGUSR1 SIGUSR2 SIGKILL")
    target = debugger.GetSelectedTarget()
    breakpoint = target.BreakpointCreateByName("ral_coreclr_code_ready")
    breakpoint.SetScriptCallbackFunction(__name__ + ".code_ready")
    probe = target.BreakpointCreateByName("RAL_CoreClrProbeReady")
    probe.SetScriptCallbackFunction(__name__ + ".code_ready")
    if os.environ.get("RAL_JIT_OOM_DIAGNOSTICS") == "1":
        for name in ("ThrowOutOfMemory", "RealCOMPlusThrowOM", "ThrowHR"):
            diagnostic = target.BreakpointCreateByName(name)
            diagnostic.SetScriptCallbackFunction(__name__ + ".startup_allocation_failure")
        for name in ("Debugger::Startup", "WKS::GCHeap::Initialize", "SVR::GCHeap::Initialize", "GCToOSInterface::VirtualReserve", "GCToOSInterface::VirtualCommit"):
            phase = target.BreakpointCreateByName(name)
            phase.SetScriptCallbackFunction(__name__ + ".startup_phase")
        for name in ("__cxa_throw", "RaiseException"):
            throwing = target.BreakpointCreateByName(name)
            throwing.SetScriptCallbackFunction(__name__ + ".startup_native_throw")
        print("RAL CoreCLR: bounded startup allocation diagnostics enabled")
    print("RAL CoreCLR: waiting for RX allocation authorization requests")
