#include "ios_host.h"

#include <cerrno>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <dlfcn.h>
#include <libkern/OSCacheControl.h>
#include <mach-o/dyld.h>
#include <mach/mach.h>
#include <mach/vm_map.h>
#include <sys/mman.h>
#include <unistd.h>

extern "C" int csops(pid_t pid, unsigned int ops, void* useraddr, size_t usersize);

namespace {

constexpr unsigned int kCsOpsStatus = 0;
constexpr uint32_t kCsDebugged = 0x10000000u;

using JitWriteProtectFn = void (*)(int enabled);
using JitWriteProtectSupportedFn = int (*)(void);

JitWriteProtectFn resolve_jit_write_protect() {
    static JitWriteProtectFn fn = reinterpret_cast<JitWriteProtectFn>(
        dlsym(RTLD_DEFAULT, "pthread_jit_write_protect_np"));
    return fn;
}

bool jit_write_protect_supported() {
    static int supported = -1;
    if (supported < 0) {
        auto check = reinterpret_cast<JitWriteProtectSupportedFn>(
            dlsym(RTLD_DEFAULT, "pthread_jit_write_protect_supported_np"));
        supported = (check != nullptr && check() != 0 && resolve_jit_write_protect() != nullptr) ? 1 : 0;
    }
    return supported != 0;
}

size_t page_size() {
    static size_t cached = static_cast<size_t>(sysconf(_SC_PAGESIZE));
    return cached > 0 ? cached : 16384u;
}

size_t align_up(size_t value, size_t align) {
    return (value + (align - 1)) & ~(align - 1);
}

// MonoMod.Core's Core60+ NativeJitHookConfig ABI.
struct AllocMemArgs {
    uint32_t hotSize, coldSize, roSize, exceptionCount, flags;
    void *hot, *hotRW, *cold, *coldRW, *ro, *roRW;
};

using CompileFn = int (*)(void*, void*, void*, unsigned, uint8_t**, uint32_t*);
using AfterCompileFn = int (*)(void*, void*, void*, unsigned, uint8_t**, uint32_t*, int, AllocMemArgs*);
using AllocateFn = void (*)(void*, AllocMemArgs*);

struct HookConfig {
    CompileFn original, hook;
    AfterCompileFn notify;
    AllocateFn originalAllocate, allocateHook;
};

struct Compilation;
thread_local Compilation* g_current_compilation = nullptr;

struct Compilation {
    Compilation* parent = g_current_compilation;
    int savedErrno = errno;
    AllocMemArgs allocation{};
    Compilation() { g_current_compilation = this; }
    ~Compilation() {
        g_current_compilation = parent;
        errno = savedErrno;
    }
};

int monomod_compile(void*, void*, void*, unsigned, uint8_t**, uint32_t*);
void monomod_allocate(void*, AllocMemArgs*);
HookConfig g_hook_config{nullptr, monomod_compile, nullptr, nullptr, monomod_allocate};

int monomod_compile(void* jit, void* info, void* method, unsigned flags, uint8_t** entry, uint32_t* size) {
    Compilation call;
    int result = g_hook_config.original(jit, info, method, flags, entry, size);
    if (result == 0 && !call.parent) {
        result = g_hook_config.notify(jit, info, method, flags, entry, size, result, &call.allocation);
    }
    return result;
}

void monomod_allocate(void* info, AllocMemArgs* args) {
    g_hook_config.originalAllocate(info, args);
    if (g_current_compilation) {
        g_current_compilation->allocation = *args;
    }
}

bool prefer_wx_jit() {
    const char* env = std::getenv("DOTNET_EnableWriteXorExecute");
    return env != nullptr && env[0] == '1';
}

bool query_page_protection(vm_address_t addr, vm_prot_t* out_prot) {
    vm_address_t region_addr = addr;
    vm_size_t region_size = 0;
    vm_region_basic_info_data_64_t info{};
    mach_msg_type_number_t count = VM_REGION_BASIC_INFO_COUNT_64;
    mach_port_t object_name = MACH_PORT_NULL;

    kern_return_t kr = vm_region_64(
        mach_task_self(),
        &region_addr,
        &region_size,
        VM_REGION_BASIC_INFO_64,
        reinterpret_cast<vm_region_info_t>(&info),
        &count,
        &object_name);
    if (kr != KERN_SUCCESS || region_addr > addr) {
        return false;
    }
    if (out_prot) {
        *out_prot = info.protection;
    }
    return true;
}

void* map_memory(void* hint, size_t size, int executable) {
    size_t aligned = align_up(size > 0 ? size : 1, page_size());
    if (!executable) {
        void* p = mmap(hint, aligned, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANON, -1, 0);
        return (p == MAP_FAILED) ? nullptr : p;
    }

    // In RWX mode (DOTNET_EnableWriteXorExecute=0), prefer plain RWX without MAP_JIT so
    // Apple Silicon APRR doesn't fault direct writes into MonoMod trampoline slabs.
    if (!prefer_wx_jit()) {
        void* rwx_mem = mmap(hint, aligned, PROT_READ | PROT_WRITE | PROT_EXEC, MAP_PRIVATE | MAP_ANON, -1, 0);
        if (rwx_mem != MAP_FAILED) {
            return rwx_mem;
        }
    }

#ifdef MAP_JIT
    void* jit_mem = mmap(hint, aligned, PROT_READ | PROT_WRITE | PROT_EXEC, MAP_PRIVATE | MAP_ANON | MAP_JIT, -1, 0);
    if (jit_mem != MAP_FAILED) {
        return jit_mem;
    }
#endif

    void* rwx_fallback = mmap(hint, aligned, PROT_READ | PROT_WRITE | PROT_EXEC, MAP_PRIVATE | MAP_ANON, -1, 0);
    if (rwx_fallback != MAP_FAILED) {
        return rwx_fallback;
    }

    void* rx_mem = mmap(hint, aligned, PROT_READ | PROT_EXEC, MAP_PRIVATE | MAP_ANON, -1, 0);
    if (rx_mem != MAP_FAILED) {
        return rx_mem;
    }

    // Last resort: allocate RW and switch to RX.
    void* rw_mem = mmap(hint, aligned, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANON, -1, 0);
    if (rw_mem != MAP_FAILED) {
        if (vm_protect(mach_task_self(), reinterpret_cast<vm_address_t>(rw_mem), aligned, FALSE,
                       VM_PROT_READ | VM_PROT_EXECUTE) == KERN_SUCCESS) {
            return rw_mem;
        }
        munmap(rw_mem, aligned);
    }
    return nullptr;
}

} // namespace

extern "C" {

__attribute__((visibility("default"))) int tml_ios_is_jit_enabled(void) {
    uint32_t flags = 0;
    if (csops(getpid(), kCsOpsStatus, &flags, sizeof(flags)) != 0) {
        return 0;
    }
    return (flags & kCsDebugged) != 0 ? 1 : 0;
}

__attribute__((visibility("default"))) void* tml_ios_alloc_exec(size_t size, int executable) {
    return map_memory(nullptr, size, executable);
}

__attribute__((visibility("default"))) void* tml_ios_alloc_exec_in_range(
    size_t size,
    int executable,
    uintptr_t target,
    uintptr_t low_bound,
    uintptr_t high_bound) {
    size_t pg = page_size();
    size_t aligned = align_up(size > 0 ? size : 1, pg);
    uintptr_t step = 16u * 1024u * 1024u; // 16 MiB search stride within +-128 MiB

    // Probe outward from target within [low_bound, high_bound].
    for (uintptr_t delta = pg; delta <= 128u * 1024u * 1024u; delta += step) {
        uintptr_t candidates[2] = {
            (target + delta) & ~(pg - 1),
            (target > delta ? (target - delta) : 0) & ~(pg - 1)
        };
        for (uintptr_t cand : candidates) {
            if (cand == 0 || cand < low_bound || cand + aligned > high_bound) {
                continue;
            }
            void* mem = map_memory(reinterpret_cast<void*>(cand), aligned, executable);
            if (!mem) {
                continue;
            }
            uintptr_t addr = reinterpret_cast<uintptr_t>(mem);
            if (addr >= low_bound && addr + aligned <= high_bound) {
                return mem;
            }
            munmap(mem, aligned);
        }
    }
    return nullptr;
}

__attribute__((visibility("default"))) void tml_ios_free_exec(void* ptr, size_t size) {
    if (ptr != nullptr && size > 0) {
        munmap(ptr, align_up(size, page_size()));
    }
}

__attribute__((visibility("default"))) int tml_ios_patch_data(
    int target_kind,
    void* dst,
    const void* src,
    size_t length,
    void* backup,
    size_t backup_length) {
    if (dst == nullptr || src == nullptr || length == 0) {
        return 0;
    }

    if (backup != nullptr && backup_length > 0) {
        size_t copy_len = backup_length < length ? backup_length : length;
        std::memcpy(backup, dst, copy_len);
    }

    size_t pg = page_size();
    vm_address_t page_start = reinterpret_cast<vm_address_t>(dst) & ~(pg - 1);
    vm_address_t page_end = align_up(reinterpret_cast<vm_address_t>(dst) + length, pg);
    vm_size_t page_len = page_end - page_start;

    vm_prot_t orig_prot = (target_kind == 0)
        ? (VM_PROT_READ | VM_PROT_EXECUTE)
        : VM_PROT_READ;
    bool has_orig_prot = query_page_protection(page_start, &orig_prot);
    bool already_writable = has_orig_prot && ((orig_prot & VM_PROT_WRITE) != 0);

    bool changed_prot = false;
    bool toggled_wx = false;

    if (jit_write_protect_supported()) {
        resolve_jit_write_protect()(0);
        toggled_wx = true;
    }

    if (!already_writable) {
        kern_return_t kr = vm_protect(
            mach_task_self(),
            page_start,
            page_len,
            FALSE,
            VM_PROT_READ | VM_PROT_WRITE);
        if (kr != KERN_SUCCESS) {
            kr = vm_protect(
                mach_task_self(),
                page_start,
                page_len,
                FALSE,
                VM_PROT_READ | VM_PROT_WRITE | VM_PROT_COPY);
        }
        if (kr == KERN_SUCCESS) {
            changed_prot = true;
        } else if (!toggled_wx) {
            // Neither vm_protect nor pthread_jit_write_protect_np succeeded.
            return static_cast<int>(kr);
        }
    }

    std::memcpy(dst, src, length);

    if (changed_prot) {
        // Restore the page's exact prior protection so CoreCLR RWX slabs stay writable.
        vm_protect(mach_task_self(), page_start, page_len, FALSE, orig_prot);
    }

    if (toggled_wx) {
        resolve_jit_write_protect()(1);
    }

    sys_icache_invalidate(dst, length);
    return 0;
}

__attribute__((visibility("default"))) void tml_ios_flush_icache(void* address, size_t size) {
    if (address != nullptr && size > 0) {
        sys_icache_invalidate(address, size);
    }
}

__attribute__((visibility("default"))) size_t tml_ios_readable_size(uintptr_t start, size_t guess) {
    vm_address_t addr = static_cast<vm_address_t>(start);
    vm_size_t region_size = 0;
    vm_region_basic_info_data_64_t info{};
    mach_msg_type_number_t count = VM_REGION_BASIC_INFO_COUNT_64;
    mach_port_t object_name = MACH_PORT_NULL;

    kern_return_t kr = vm_region_64(
        mach_task_self(),
        &addr,
        &region_size,
        VM_REGION_BASIC_INFO_64,
        reinterpret_cast<vm_region_info_t>(&info),
        &count,
        &object_name);
    if (kr != KERN_SUCCESS || addr > start || (info.protection & VM_PROT_READ) == 0) {
        return 0;
    }
    size_t avail = static_cast<size_t>((addr + region_size) - start);
    return (guess > 0 && avail > guess) ? guess : avail;
}

__attribute__((visibility("default"))) int tml_ios_get_image_count(void) {
    return static_cast<int>(_dyld_image_count());
}

__attribute__((visibility("default"))) int tml_ios_get_image_info(
    int index,
    uintptr_t* base_address,
    const char** name_out) {
    if (index < 0 || static_cast<uint32_t>(index) >= _dyld_image_count()) {
        return 0;
    }
    const mach_header* header = _dyld_get_image_header(static_cast<uint32_t>(index));
    const char* name = _dyld_get_image_name(static_cast<uint32_t>(index));
    if (base_address) {
        *base_address = reinterpret_cast<uintptr_t>(header);
    }
    if (name_out) {
        *name_out = name;
    }
    return (header != nullptr && name != nullptr) ? 1 : 0;
}

__attribute__((visibility("default"))) void* tml_monomod_jit_config(int abi) {
    return abi == 60 ? &g_hook_config : nullptr;
}

} // extern "C"
