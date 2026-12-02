#include "cpu_scheduling.hpp"

#include <sched.h>
#include <unistd.h>

#include <array>
#include <cerrno>
#include <climits>
#include <cstdio>
#include <cstdlib>
#include <cstring>

#include "logger.hpp"

namespace {

// Compare a single hardware metric across online readable cores the calling thread may use.
bool read_core_scores(const cpu_set_t& allowed, const char* attribute, std::array<int, CPU_SETSIZE>& scores) {
    scores.fill(0);
    int valid_count = 0;
    for (int cpu = 0; cpu < CPU_SETSIZE; ++cpu) {
        if (!CPU_ISSET(cpu, &allowed)) continue;
        char path[128];
        std::snprintf(path, sizeof(path), "/sys/devices/system/cpu/cpu%d/%s", cpu, attribute);
        FILE* file = std::fopen(path, "r");
        if (!file) continue;
        int value = 0;
        const bool valid = std::fscanf(file, "%d", &value) == 1 && value > 0;
        std::fclose(file);
        if (valid) {
            scores[cpu] = value;
            ++valid_count;
        }
    }
    return valid_count >= 2;
}

}

void mobile_launcher::configure_game_thread_scheduling() {
    const char* mode = std::getenv("TML_CPU_SCHEDULING");
    if (!mode || std::strcmp(mode, "performance") != 0) return;

    cpu_set_t allowed;
    CPU_ZERO(&allowed);
    if (sched_getaffinity(0, sizeof(allowed), &allowed) != 0) {
        log_warn("CPU scheduling: cannot read game thread affinity; keeping system scheduling");
        return;
    }

    std::array<int, CPU_SETSIZE> scores{};
    if (!read_core_scores(allowed, "cpu_capacity", scores) &&
        !read_core_scores(allowed, "cpufreq/cpuinfo_max_freq", scores)) {
        log_info("CPU scheduling: no complete core topology; keeping system scheduling");
        return;
    }
    int lowest = INT_MAX;
    for (int cpu = 0; cpu < CPU_SETSIZE; ++cpu) {
        if (CPU_ISSET(cpu, &allowed) && scores[cpu] > 0 && scores[cpu] < lowest) lowest = scores[cpu];
    }
    // Include both big and prime cores on three-cluster devices.
    cpu_set_t performance;
    CPU_ZERO(&performance);
    for (int cpu = 0; cpu < CPU_SETSIZE; ++cpu) {
        if (CPU_ISSET(cpu, &allowed) && scores[cpu] > lowest) CPU_SET(cpu, &performance);
    }
    const int count = CPU_COUNT(&performance);
    if (count == 0) {
        log_info("CPU scheduling: allowed cores have equal capacity; keeping system scheduling");
        return;
    }
    if (sched_setaffinity(0, sizeof(performance), &performance) != 0) {
        __android_log_print(ANDROID_LOG_WARN, "tMLPocketCoreClr", "CPU scheduling: game thread affinity failed: %s", std::strerror(errno));
        return;
    }
    __android_log_print(ANDROID_LOG_INFO, "tMLPocketCoreClr", "CPU scheduling: game thread %d restricted to %d performance cores", gettid(), count);
}
