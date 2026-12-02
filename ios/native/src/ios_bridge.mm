#import <CoreFoundation/CoreFoundation.h>
#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <os/log.h>
#import <os/proc.h>

#include "ios_host.h"

#include <atomic>
#include <cstdint>
#include <deque>
#include <mutex>
#include <string>

namespace {

struct TmlPocketAndroidEvent {
    std::int32_t kind;
    std::int32_t action;
    std::int64_t timestamp_nanos;
    std::int32_t key_code;
    std::int32_t pointer_id;
    float x;
    float y;
    std::int32_t pressed;
    std::int32_t focused;
    std::int32_t paused;
    std::int32_t request_code;
    std::int32_t granted;
    const char* text;
};

struct QueuedEvent {
    TmlPocketAndroidEvent raw;
    std::string owned_text;
};

std::mutex g_cb_mutex;
TmlIosLogCallback g_log_cb = nullptr;
TmlIosStatusCallback g_status_cb = nullptr;
TmlIosHideStatusCallback g_hide_status_cb = nullptr;
TmlIosToastCallback g_toast_cb = nullptr;

std::mutex g_event_mutex;
std::deque<QueuedEvent> g_events;
std::string g_last_polled_text;
std::string g_clipboard_buf;

std::atomic<int> g_back_pressed{0};
std::atomic<int> g_keyboard_requested{0};

os_log_t ios_logger() {
    static os_log_t logger = os_log_create("app.com.tmlpocket.ios", "coreclr");
    return logger;
}

void pump_ui_briefly_if_main() {
    if ([NSThread isMainThread]) {
        CFRunLoopRunInMode(kCFRunLoopDefaultMode, 0.002, true);
    }
}

} // namespace

extern "C" {

__attribute__((visibility("default"))) void tml_ios_set_callbacks(
    TmlIosLogCallback log_cb,
    TmlIosStatusCallback status_cb,
    TmlIosHideStatusCallback hide_status_cb,
    TmlIosToastCallback toast_cb) {
    std::lock_guard lock(g_cb_mutex);
    g_log_cb = log_cb;
    g_status_cb = status_cb;
    g_hide_status_cb = hide_status_cb;
    g_toast_cb = toast_cb;
}

__attribute__((visibility("default"))) uint64_t tml_ios_available_memory_bytes(void) {
    if (@available(iOS 13.0, *)) {
        return static_cast<uint64_t>(os_proc_available_memory());
    }
    return 0;
}

__attribute__((visibility("default"))) uint64_t tml_ios_physical_memory_bytes(void) {
    return static_cast<uint64_t>([NSProcessInfo processInfo].physicalMemory);
}

__attribute__((visibility("default"))) void tml_pocket_managed_log(int priority, const char* message) {
    if (!message) {
        return;
    }
    if (priority >= 6) {
        os_log_error(ios_logger(), "%{public}s", message);
    } else {
        os_log_info(ios_logger(), "%{public}s", message);
    }

    TmlIosLogCallback cb = nullptr;
    {
        std::lock_guard lock(g_cb_mutex);
        cb = g_log_cb;
    }
    if (cb) {
        cb(priority, message);
    }
}

__attribute__((visibility("default"))) int tml_pocket_bridge_open_url(const char* url) {
    if (!url || !*url) {
        return -1;
    }
    NSString* str = [NSString stringWithUTF8String:url];
    NSURL* nsurl = [NSURL URLWithString:str];
    if (!nsurl) {
        return -1;
    }
    dispatch_async(dispatch_get_main_queue(), ^{
        [[UIApplication sharedApplication] openURL:nsurl options:@{} completionHandler:nil];
    });
    return 0;
}

__attribute__((visibility("default"))) const char* tml_pocket_bridge_get_clipboard_text() {
    __block NSString* text = nil;
    if ([NSThread isMainThread]) {
        text = [UIPasteboard generalPasteboard].string;
    } else {
        dispatch_sync(dispatch_get_main_queue(), ^{
            text = [UIPasteboard generalPasteboard].string;
        });
    }
    if (!text) {
        return nullptr;
    }
    g_clipboard_buf = [text UTF8String];
    return g_clipboard_buf.c_str();
}

__attribute__((visibility("default"))) int tml_pocket_bridge_set_clipboard_text(const char* text) {
    if (!text) {
        return -1;
    }
    NSString* str = [NSString stringWithUTF8String:text];
    dispatch_async(dispatch_get_main_queue(), ^{
        [UIPasteboard generalPasteboard].string = str ?: @"";
    });
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_set_orientation(int /*landscape*/) {
    // Orientation is locked to landscape via Info.plist / view controller preferences.
    return 0;
}

__attribute__((visibility("default"))) std::int64_t tml_pocket_bridge_get_display_size() {
    __block CGSize nativePixels = CGSizeZero;
    auto query = ^{
        UIScreen* screen = [UIScreen mainScreen];
        CGRect bounds = screen.nativeBounds;
        nativePixels = bounds.size;
    };
    if ([NSThread isMainThread]) {
        query();
    } else {
        dispatch_sync(dispatch_get_main_queue(), query);
    }
    int32_t w = static_cast<int32_t>(nativePixels.width);
    int32_t h = static_cast<int32_t>(nativePixels.height);
    // Normalize to landscape (width >= height) to match AndroidDisplayResolution expectations.
    if (h > w) {
        std::swap(w, h);
    }
    return (static_cast<int64_t>(w) << 32) | static_cast<uint32_t>(h);
}

__attribute__((visibility("default"))) int tml_pocket_bridge_set_fullscreen(int /*fullscreen*/) {
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_set_ime_visible(int /*visible*/) {
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_show_toast(const char* message, int long_duration) {
    if (!message) {
        return 0;
    }
    tml_pocket_managed_log(4, (std::string("[Toast] ") + message).c_str());
    TmlIosToastCallback cb = nullptr;
    {
        std::lock_guard lock(g_cb_mutex);
        cb = g_toast_cb;
    }
    if (cb) {
        cb(message, long_duration);
    }
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_set_startup_status(
    const char* title,
    const char* detail,
    int progress_percent) {
    TmlIosStatusCallback cb = nullptr;
    {
        std::lock_guard lock(g_cb_mutex);
        cb = g_status_cb;
    }
    if (cb) {
        cb(title ? title : "", detail ? detail : "", progress_percent);
    }
    pump_ui_briefly_if_main();
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_hide_startup_status() {
    TmlIosHideStatusCallback cb = nullptr;
    {
        std::lock_guard lock(g_cb_mutex);
        cb = g_hide_status_cb;
    }
    if (cb) {
        cb();
    }
    pump_ui_briefly_if_main();
    return 0;
}

__attribute__((visibility("default"))) void tml_pocket_bridge_report_frame_rate(int /*fps*/) {}

__attribute__((visibility("default"))) int tml_pocket_bridge_set_game_state(int /*is_loading*/, int /*mode*/) {
    return 0;
}

__attribute__((visibility("default"))) void tml_pocket_bridge_report_frame_work(
    std::int64_t /*target_duration_nanos*/,
    std::int64_t /*actual_duration_nanos*/) {}

__attribute__((visibility("default"))) int tml_pocket_bridge_get_thermal_pressure() {
    switch ([NSProcessInfo processInfo].thermalState) {
        case NSProcessInfoThermalStateNominal:
            return 0;
        case NSProcessInfoThermalStateFair:
            return 1;
        case NSProcessInfoThermalStateSerious:
        case NSProcessInfoThermalStateCritical:
        default:
            return 2;
    }
}

__attribute__((visibility("default"))) float tml_pocket_bridge_get_thermal_headroom() {
    return 1.0f;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_is_frame_pacing_active() {
    return 0;
}

__attribute__((visibility("default"))) void tml_pocket_bridge_set_target_frame_rate(int /*fps*/) {}

__attribute__((visibility("default"))) int tml_pocket_bridge_has_permission(const char* /*permission*/) {
    return 1;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_request_permission(
    const char* /*permission*/,
    int /*request_code*/) {
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_begin_text_prompt(
    const char* /*title*/,
    int /*password*/,
    int /*request_code*/) {
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_poll_event(TmlPocketAndroidEvent* event) {
    if (!event) {
        return 0;
    }
    std::lock_guard lock(g_event_mutex);
    if (g_events.empty()) {
        return 0;
    }
    QueuedEvent item = std::move(g_events.front());
    g_events.pop_front();
    g_last_polled_text = std::move(item.owned_text);
    *event = item.raw;
    event->text = g_last_polled_text.empty() ? nullptr : g_last_polled_text.c_str();
    return 1;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_take_back() {
    return g_back_pressed.exchange(0);
}

__attribute__((visibility("default"))) int tml_pocket_bridge_take_keyboard_request() {
    return g_keyboard_requested.exchange(0);
}

__attribute__((visibility("default"))) int tml_pocket_bridge_poll_control_editor(int /*available*/) {
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_take_title_editor(int /*available*/) {
    return 0;
}

__attribute__((visibility("default"))) int tml_pocket_bridge_touch_mouse_enabled() {
    return 0;
}

} // extern "C"
