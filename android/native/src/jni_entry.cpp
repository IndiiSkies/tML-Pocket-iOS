#include "jni_entry.hpp"

#include <pthread.h>

#include <atomic>

#include "logger.hpp"

namespace {

std::atomic<JavaVM*> g_vm{nullptr};
pthread_key_t g_detach_key{};
std::atomic_bool g_detach_key_ready{false};
thread_local bool g_fallback_attached = false;

void detach_thread_on_exit(void* value) {
    if (value == nullptr) return;
    JavaVM* vm = g_vm.load(std::memory_order_acquire);
    if (vm != nullptr) {
        vm->DetachCurrentThread();
    }
}

}  // namespace

JNIEXPORT jint JNICALL JNI_OnLoad(JavaVM* vm, void*) {
    g_vm.store(vm, std::memory_order_release);
    if (!g_detach_key_ready.load(std::memory_order_acquire)) {
        if (pthread_key_create(&g_detach_key, detach_thread_on_exit) == 0) {
            g_detach_key_ready.store(true, std::memory_order_release);
        }
    }
    mobile_launcher::capture_standard_streams();
    mobile_launcher::install_crash_signal_breadcrumbs();
    mobile_launcher::log_info("JNI_OnLoad");
    return JNI_VERSION_1_6;
}

JNIEXPORT void JNICALL JNI_OnUnload(JavaVM*, void*) {
    g_vm.store(nullptr, std::memory_order_release);
    if (g_detach_key_ready.exchange(false, std::memory_order_acq_rel)) {
        pthread_key_delete(g_detach_key);
    }
    g_fallback_attached = false;
}

JNIEnv* mobile_launcher_get_env() {
    JavaVM* vm = g_vm.load(std::memory_order_acquire);
    if (vm == nullptr) {
        return nullptr;
    }

    JNIEnv* env = nullptr;
    const jint result = vm->GetEnv(reinterpret_cast<void**>(&env), JNI_VERSION_1_6);
    if (result == JNI_OK) {
        return env;
    }

    if (result == JNI_EDETACHED && vm->AttachCurrentThread(&env, nullptr) == JNI_OK) {
        if (g_detach_key_ready.load(std::memory_order_acquire)) {
            pthread_setspecific(g_detach_key, env);
        } else {
            g_fallback_attached = true;
        }
        return env;
    }

    return nullptr;
}

void mobile_launcher_detach_current_thread() {
    // Keep threads attached until thread exit via g_detach_key to avoid per-call ART attach/detach churn.
    if (!g_detach_key_ready.load(std::memory_order_acquire) && g_fallback_attached) {
        JavaVM* vm = g_vm.load(std::memory_order_acquire);
        if (vm != nullptr) {
            vm->DetachCurrentThread();
        }
        g_fallback_attached = false;
    }
}
