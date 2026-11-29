#include "logger.hpp"

#include <atomic>
#include <cerrno>
#include <csignal>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <ctime>
#include <jni.h>
#include <SDL3/SDL_log.h>
#include <fcntl.h>
#include <mutex>
#include <new>
#include <pthread.h>
#include <string>
#include <sys/syscall.h>
#include <unistd.h>

namespace {
static_assert(std::atomic<int>::is_always_lock_free, "crash breadcrumb atomics must be lock-free");

std::mutex game_log_mutex;
std::string game_log_path;
FILE* game_log = nullptr;
std::atomic<int> crash_log_fd{-1};
std::mutex crash_stage_mutex;
char crash_stage_buffers[2][256] = {"unknown", "unknown"};
std::atomic<int> crash_stage_index{0};
std::atomic_flag crash_breadcrumb_active = ATOMIC_FLAG_INIT;
SDL_LogOutputFunction previous_sdl_log = nullptr;
void* previous_sdl_data = nullptr;

struct SavedSignalAction {
    int signum;
    const char* name;
    struct sigaction previous;
    bool installed;
};

SavedSignalAction fatal_signals[] = {
    {SIGSEGV, "SIGSEGV", {}, false},
    {SIGABRT, "SIGABRT", {}, false},
    {SIGBUS, "SIGBUS", {}, false},
};

void update_crash_log_fd_locked(const char* path) {
    const int opened = open(path, O_WRONLY | O_CREAT | O_APPEND | O_CLOEXEC, 0600);
    if (opened < 0) return;
    const int current = crash_log_fd.load(std::memory_order_relaxed);
    if (current < 0) {
        crash_log_fd.store(opened, std::memory_order_release);
    } else {
        // Keep the fd slot stable across log rotations so a concurrent signal handler never writes a closed/reused fd.
        dup2(opened, current);
        close(opened);
    }
}

struct StackWriter {
    char* data;
    size_t capacity;
    size_t length = 0;

    void append_char(char ch) {
        if (length < capacity) data[length++] = ch;
    }

    void append_str(const char* text, size_t max_chars = 256) {
        if (!text) return;
        for (size_t i = 0; i < max_chars && text[i] != '\0'; ++i) {
            const char ch = text[i];
            append_char((ch == '\n' || ch == '\r') ? ' ' : ch);
        }
    }

    void append_uint(uint64_t value, int min_digits = 1) {
        char digits[24];
        int count = 0;
        do {
            digits[count++] = static_cast<char>('0' + (value % 10));
            value /= 10;
        } while (value > 0 && count < static_cast<int>(sizeof(digits)));
        while (count < min_digits && count < static_cast<int>(sizeof(digits))) {
            digits[count++] = '0';
        }
        while (count > 0) append_char(digits[--count]);
    }

    void append_int(int64_t value) {
        if (value < 0) {
            append_char('-');
            append_uint(static_cast<uint64_t>(-(value + 1)) + 1ULL);
        } else {
            append_uint(static_cast<uint64_t>(value));
        }
    }

    void append_hex(uintptr_t value) {
        static constexpr char kHex[] = "0123456789abcdef";
        char digits[16];
        int count = 0;
        do {
            digits[count++] = kHex[value & 0xfU];
            value >>= 4;
        } while (value > 0 && count < static_cast<int>(sizeof(digits)));
        append_str("0x");
        while (count > 0) append_char(digits[--count]);
    }
};

void write_all_async_safe(int fd, const char* data, size_t length) {
    size_t offset = 0;
    while (offset < length) {
        const ssize_t written = write(fd, data + offset, length - offset);
        if (written > 0) {
            offset += static_cast<size_t>(written);
        } else if (written < 0 && errno == EINTR) {
            continue;
        } else {
            break;
        }
    }
}

void handle_fatal_signal(int signum, siginfo_t* info, void* ucontext) {
    SavedSignalAction* matched = nullptr;
    for (auto& entry : fatal_signals) {
        if (entry.signum == signum) {
            matched = &entry;
            break;
        }
    }

    const int fd = crash_log_fd.load(std::memory_order_acquire);
    if (fd >= 0 && !crash_breadcrumb_active.test_and_set(std::memory_order_acq_rel)) {
        char buffer[512];
        StackWriter writer{buffer, sizeof(buffer)};
        timespec now{};
        clock_gettime(CLOCK_REALTIME, &now);
        writer.append_int(static_cast<int64_t>(now.tv_sec));
        writer.append_char('.');
        writer.append_uint(static_cast<uint64_t>(now.tv_nsec / 1000000), 3);
        writer.append_str(" [fatal-signal] sig=");
        writer.append_str(matched ? matched->name : "UNKNOWN");
        writer.append_char('(');
        writer.append_int(signum);
        writer.append_str(") code=");
        writer.append_int(info ? info->si_code : 0);
        writer.append_str(" addr=");
        writer.append_hex(info ? reinterpret_cast<uintptr_t>(info->si_addr) : 0);
        writer.append_str(" pid=");
        writer.append_int(static_cast<int64_t>(getpid()));
        writer.append_str(" tid=");
        writer.append_int(static_cast<int64_t>(syscall(SYS_gettid)));
        writer.append_str(" stage=");
        const int stage_idx = crash_stage_index.load(std::memory_order_acquire);
        writer.append_str(crash_stage_buffers[stage_idx & 1], sizeof(crash_stage_buffers[0]) - 1);
        writer.append_char('\n');
        write_all_async_safe(fd, writer.data, writer.length);
    }

    // Restore Android's debuggerd handler (SA_RESETHAND cleared it) and chain so tombstones remain intact.
    if (matched != nullptr && matched->installed) {
        sigaction(signum, &matched->previous, nullptr);
        if ((matched->previous.sa_flags & SA_SIGINFO) != 0 && matched->previous.sa_sigaction != nullptr) {
            matched->previous.sa_sigaction(signum, info, ucontext);
            return;
        }
        if (matched->previous.sa_handler != SIG_DFL && matched->previous.sa_handler != SIG_IGN) {
            matched->previous.sa_handler(signum);
            return;
        }
    } else {
        signal(signum, SIG_DFL);
    }
    syscall(SYS_tgkill, getpid(), static_cast<pid_t>(syscall(SYS_gettid)), signum);
}

void SDLCALL log_sdl(void*, int category, SDL_LogPriority priority, const char* message) {
    mobile_launcher::append_game_log(priority >= SDL_LOG_PRIORITY_ERROR ? "SDL error" :
        priority >= SDL_LOG_PRIORITY_WARN ? "SDL warning" : "SDL", message);
    if (previous_sdl_log) previous_sdl_log(previous_sdl_data, category, priority, message);
}

struct StreamReader {
    int fd;
    int priority;
};

void* read_stream(void* argument) {
    const auto reader = *static_cast<StreamReader*>(argument);
    delete static_cast<StreamReader*>(argument);
    char buffer[1024];
    std::string line;
    auto emit = [&]() {
        if (!line.empty()) {
            __android_log_write(reader.priority, "tMLPocketNative", line.c_str());
            mobile_launcher::append_game_log(reader.priority >= ANDROID_LOG_ERROR ? "stderr" : "stdout", line.c_str());
            line.clear();
        }
    };
    while (true) {
        const auto count = read(reader.fd, buffer, sizeof(buffer));
        if (count < 0 && errno == EINTR) continue;
        if (count <= 0) break;
        for (ssize_t i = 0; i < count; ++i) {
            const auto value = buffer[i];
            if (value == '\n') emit();
            else {
                // Split before the next UTF-8 character, not within one.
                if (line.size() >= 3000 &&
                    (static_cast<unsigned char>(value) & 0xc0) != 0x80) emit();
                line += value == '\0' ? '?' : value;
                // Also bound malformed input containing only continuation bytes.
                if (line.size() >= 3500) emit();
            }
        }
    }
    emit();
    close(reader.fd);
    return nullptr;
}

void redirect_stream(FILE* stream, int target, int priority) {
    int descriptors[2];
    if (pipe2(descriptors, O_CLOEXEC) != 0) {
        mobile_launcher::log_warn("Could not create native log pipe");
        return;
    }
    auto* reader = new (std::nothrow) StreamReader{descriptors[0], priority};
    pthread_t thread;
    if (reader == nullptr || pthread_create(&thread, nullptr, read_stream, reader) != 0) {
        delete reader;
        close(descriptors[0]);
        close(descriptors[1]);
        mobile_launcher::log_warn("Could not start native log reader");
        return;
    }
    pthread_detach(thread);
    fflush(stream);
    if (dup2(descriptors[1], target) < 0) {
        mobile_launcher::log_warn("Could not redirect native log stream");
    } else {
        setvbuf(stream, nullptr, _IONBF, 0);
    }
    close(descriptors[1]);
}
}

void mobile_launcher::append_game_log(const char* source, const char* message) {
    std::lock_guard lock(game_log_mutex);
    if (!game_log || !message) return;
    if (ftell(game_log) >= 512 * 1024) {
        fclose(game_log);
        rename(game_log_path.c_str(), (game_log_path + ".1").c_str());
        game_log = fopen(game_log_path.c_str(), "we");
        if (!game_log) return;
        update_crash_log_fd_locked(game_log_path.c_str());
    }
    timespec now{};
    clock_gettime(CLOCK_REALTIME, &now);
    fprintf(game_log, "%lld.%03ld [%s] %.8192s\n", static_cast<long long>(now.tv_sec),
        now.tv_nsec / 1000000, source, message);
    fflush(game_log);
}

extern "C" JNIEXPORT jboolean JNICALL
Java_app_com_tmlpocket_core_platform_NativeCoreClr_nativeStartGameLog(JNIEnv* env, jclass, jstring path) {
    const char* chars = env->GetStringUTFChars(path, nullptr);
    if (!chars) return JNI_FALSE;
    {
        std::lock_guard lock(game_log_mutex);
        if (game_log) fclose(game_log);
        game_log_path = chars;
        game_log = fopen(chars, "ae");
        if (game_log) update_crash_log_fd_locked(chars);
        env->ReleaseStringUTFChars(path, chars);
        if (!game_log) return JNI_FALSE;
    }
    static std::once_flag installed;
    std::call_once(installed, [] {
        SDL_GetLogOutputFunction(&previous_sdl_log, &previous_sdl_data);
        SDL_SetLogOutputFunction(log_sdl, nullptr);
    });
    mobile_launcher::append_game_log("startup", "Game process logging started");
    return JNI_TRUE;
}

void mobile_launcher::set_crash_stage(const char* stage) {
    std::lock_guard lock(crash_stage_mutex);
    const int next = (crash_stage_index.load(std::memory_order_relaxed) + 1) & 1;
    char* dest = crash_stage_buffers[next];
    if (!stage || stage[0] == '\0') {
        std::memcpy(dest, "unknown", 8);
    } else {
        size_t i = 0;
        for (; i < sizeof(crash_stage_buffers[0]) - 1 && stage[i] != '\0'; ++i) {
            dest[i] = (stage[i] == '\n' || stage[i] == '\r') ? ' ' : stage[i];
        }
        dest[i] = '\0';
    }
    crash_stage_index.store(next, std::memory_order_release);
}

extern "C" JNIEXPORT void JNICALL
Java_app_com_tmlpocket_core_platform_NativeCoreClr_nativeSetCrashStage(JNIEnv* env, jclass, jstring stage) {
    if (!stage) return;
    const char* chars = env->GetStringUTFChars(stage, nullptr);
    if (!chars) return;
    mobile_launcher::set_crash_stage(chars);
    env->ReleaseStringUTFChars(stage, chars);
}

void mobile_launcher::install_crash_signal_breadcrumbs() {
    static std::once_flag installed;
    std::call_once(installed, [] {
        struct sigaction action{};
        sigemptyset(&action.sa_mask);
        action.sa_sigaction = handle_fatal_signal;
        action.sa_flags = SA_SIGINFO | SA_ONSTACK | SA_RESETHAND;
        for (auto& entry : fatal_signals) {
            if (sigaction(entry.signum, &action, &entry.previous) == 0) {
                entry.installed = true;
            }
        }
        log_info("Native crash signal breadcrumbs installed");
    });
}

extern "C" __attribute__((visibility("default")))
void tml_pocket_managed_log(int priority, const char* message) {
    mobile_launcher::append_game_log(priority >= ANDROID_LOG_ERROR ? ".NET error" : ".NET", message);
}

void mobile_launcher::capture_standard_streams() {
    static std::once_flag initialized;
    std::call_once(initialized, [] {
        redirect_stream(stdout, STDOUT_FILENO, ANDROID_LOG_INFO);
        redirect_stream(stderr, STDERR_FILENO, ANDROID_LOG_ERROR);
        log_info("Native stdout/stderr capture initialized");
    });
}

extern "C" void mobile_launcher_log_info(const char* message) {
    mobile_launcher::log_info(message);
}
