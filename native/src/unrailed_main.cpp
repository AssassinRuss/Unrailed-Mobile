#include <SDL.h>
#include <jni.h>
#include <android/log.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>
#include <time.h>
#include <vector>

#define LOGI(...) __android_log_print(ANDROID_LOG_INFO, "UnrailedMain", __VA_ARGS__)

extern "C" {
void unrailed_photon_set_target_ip(const char* ip);
int unrailed_photon_get_status(char* buf, int bufLen);
typedef void (*SDL_AndroidPreSwapHookFn)(void);
typedef void (*SDL_AndroidSwapHookFn)(int64_t end_ns, uint32_t swap_us, int drawable_w, int drawable_h);
void SDL_AndroidSetPreSwapHook(SDL_AndroidPreSwapHookFn fn);
void SDL_AndroidSetSwapHook(SDL_AndroidSwapHookFn fn);
}

using ManagedMainFn = void (*)(void);
using ManagedActionFn = void (*)(void);
using ManagedSetIntFn = void (*)(int);
using ManagedGetStrFn = void (*)(char*, int);
using ManagedTextInputResultFn = void (*)(int, const char*);

static std::atomic<ManagedMainFn> g_managed_main{nullptr};
static std::atomic<ManagedGetStrFn> g_start_epic_login{nullptr};
static std::atomic<ManagedActionFn> g_logout_epic{nullptr};
static std::atomic<ManagedActionFn> g_trigger_epic_poll{nullptr};
static std::atomic<ManagedSetIntFn> g_set_online_mode{nullptr};
static std::atomic<ManagedGetStrFn> g_get_online_status{nullptr};
static std::atomic<ManagedGetStrFn> g_get_managed_telemetry{nullptr};
static std::atomic<ManagedTextInputResultFn> g_text_input_result{nullptr};
static std::atomic<ManagedActionFn> g_clear_pings{nullptr};
static std::atomic<ManagedSetIntFn> g_managed_input_mode{nullptr};
static std::atomic<bool> g_java_paused{false};
static std::atomic<bool> g_sdl_paused{false};

static std::mutex g_jni_mtx;
static JavaVM* g_jvm = nullptr;
static jobject g_activity = nullptr;
static jmethodID g_show_text_input_mid = nullptr;
static jmethodID g_set_auto_gamepad_mode_mid = nullptr;

static int SDLCALL OnSdlLifecycleEvent(void* /*userdata*/, SDL_Event* event) {
    if (!event) return 1;
    switch (event->type) {
        case SDL_APP_WILLENTERBACKGROUND:
        case SDL_APP_DIDENTERBACKGROUND:
            g_sdl_paused.store(true);
            break;
        case SDL_APP_WILLENTERFOREGROUND:
        case SDL_APP_DIDENTERFOREGROUND:
            g_sdl_paused.store(false);
            break;
        default:
            break;
    }
    return 1;
}

namespace {

struct FrameSample {
    int64_t ts_ns;
    uint32_t dt_us;
    uint32_t work_us;
    uint32_t swap_us;
    uint32_t gpu_us;
};

constexpr size_t FRAME_RING_CAP = 40960;
static FrameSample g_frame_ring[FRAME_RING_CAP];
static size_t g_frame_head = 0;
static size_t g_frame_count = 0;
static int64_t g_prev_end_ns = 0;
static uint64_t g_total_swaps = 0;
static uint32_t g_pause_count = 0;
static std::mutex g_frame_mtx;

static bool g_gl_info_init = false;
static std::string g_gl_renderer = "unknown";
static std::string g_gl_vendor = "unknown";
static std::string g_gl_version = "unknown";
static int g_drawable_w = 0;
static int g_drawable_h = 0;
static int g_vp_w = 0;
static int g_vp_h = 0;

using GlGetStringFn = const unsigned char* (*)(unsigned int);
using GlGetStringiFn = const unsigned char* (*)(unsigned int, unsigned int);
using GlGetIntegervFn = void (*)(unsigned int, int*);
using GlGetErrorFn = unsigned int (*)(void);
using GlGenQueriesFn = void (*)(int, unsigned int*);
using GlBeginQueryFn = void (*)(unsigned int, unsigned int);
using GlEndQueryFn = void (*)(unsigned int);
using GlGetQueryObjectuivFn = void (*)(unsigned int, unsigned int, unsigned int*);
using GlGetQueryObjectui64vFn = void (*)(unsigned int, unsigned int, uint64_t*);

static GlGetStringFn g_glGetString = nullptr;
static GlGetStringiFn g_glGetStringi = nullptr;
static GlGetIntegervFn g_glGetIntegerv = nullptr;
static GlGetErrorFn g_glGetError = nullptr;
static GlGenQueriesFn g_glGenQueries = nullptr;
static GlBeginQueryFn g_glBeginQuery = nullptr;
static GlEndQueryFn g_glEndQuery = nullptr;
static GlGetQueryObjectuivFn g_glGetQueryObjectuiv = nullptr;
static GlGetQueryObjectui64vFn g_glGetQueryObjectui64v = nullptr;

constexpr int GPU_Q_COUNT = 4;
static bool g_gpu_timer_init = false;
static bool g_gpu_timer_ok = false;
static unsigned int g_gpu_queries[GPU_Q_COUNT]{};
static bool g_gpu_query_pending[GPU_Q_COUNT]{};
static bool g_gpu_query_active = false;
static int g_gpu_cur_slot = 0;
static uint32_t g_last_gpu_us = 0;

static std::string SanitizeField(const char* s) {
    if (!s) return "unknown";
    std::string out(s);
    for (char& ch : out) {
        if (ch == '|' || ch == '\n' || ch == '\r' || ch == ';') ch = ' ';
    }
    return out.empty() ? "unknown" : out;
}

static bool HasGlExtension(const char* extName) {
    if (!g_glGetString) return false;
    const char* exts = reinterpret_cast<const char*>(g_glGetString(0x1F03 /*GL_EXTENSIONS*/));
    if (exts && std::strstr(exts, extName) != nullptr) return true;
    if (g_glGetIntegerv && g_glGetStringi) {
        int count = 0;
        g_glGetIntegerv(0x821D /*GL_NUM_EXTENSIONS*/, &count);
        for (int i = 0; i < count; ++i) {
            const char* e = reinterpret_cast<const char*>(g_glGetStringi(0x1F03, static_cast<unsigned int>(i)));
            if (e && std::strcmp(e, extName) == 0) return true;
        }
    }
    return false;
}

static void InitGlAndGpuTimer() {
    if (!g_gl_info_init) {
        g_gl_info_init = true;
        g_glGetString = reinterpret_cast<GlGetStringFn>(SDL_GL_GetProcAddress("glGetString"));
        g_glGetStringi = reinterpret_cast<GlGetStringiFn>(SDL_GL_GetProcAddress("glGetStringi"));
        g_glGetIntegerv = reinterpret_cast<GlGetIntegervFn>(SDL_GL_GetProcAddress("glGetIntegerv"));
        g_glGetError = reinterpret_cast<GlGetErrorFn>(SDL_GL_GetProcAddress("glGetError"));
        std::string r = g_glGetString ? SanitizeField(reinterpret_cast<const char*>(g_glGetString(0x1F01))) : "unknown";
        std::string v = g_glGetString ? SanitizeField(reinterpret_cast<const char*>(g_glGetString(0x1F00))) : "unknown";
        std::string ver = g_glGetString ? SanitizeField(reinterpret_cast<const char*>(g_glGetString(0x1F02))) : "unknown";
        std::lock_guard<std::mutex> lk(g_frame_mtx);
        g_gl_renderer = r;
        g_gl_vendor = v;
        g_gl_version = ver;
    }
    if (!g_gpu_timer_init) {
        g_gpu_timer_init = true;
        bool hasExt = HasGlExtension("GL_EXT_disjoint_timer_query");
        if (hasExt) {
            g_glGenQueries = reinterpret_cast<GlGenQueriesFn>(SDL_GL_GetProcAddress("glGenQueriesEXT"));
            g_glBeginQuery = reinterpret_cast<GlBeginQueryFn>(SDL_GL_GetProcAddress("glBeginQueryEXT"));
            g_glEndQuery = reinterpret_cast<GlEndQueryFn>(SDL_GL_GetProcAddress("glEndQueryEXT"));
            g_glGetQueryObjectuiv = reinterpret_cast<GlGetQueryObjectuivFn>(SDL_GL_GetProcAddress("glGetQueryObjectuivEXT"));
            g_glGetQueryObjectui64v = reinterpret_cast<GlGetQueryObjectui64vFn>(SDL_GL_GetProcAddress("glGetQueryObjectui64vEXT"));
            if (g_glGenQueries && g_glBeginQuery && g_glEndQuery && g_glGetQueryObjectuiv && g_glGetQueryObjectui64v) {
                if (g_glGetError) { while (g_glGetError() != 0) {} }
                g_glGenQueries(GPU_Q_COUNT, g_gpu_queries);
                unsigned int err = g_glGetError ? g_glGetError() : 0u;
                if (err == 0u && g_gpu_queries[0] != 0u) {
                    g_gpu_timer_ok = true;
                }
            }
        }
        LOGI("GPU timer init: GL_EXT_disjoint_timer_query=%d ok=%d", hasExt ? 1 : 0, g_gpu_timer_ok ? 1 : 0);
    }
}

static void OnAndroidPreSwap() {
    InitGlAndGpuTimer();
    if (!g_gpu_timer_ok) return;

    if (g_gpu_query_active) {
        g_glEndQuery(0x88BF /*GL_TIME_ELAPSED_EXT*/);
        g_gpu_query_active = false;
        g_gpu_query_pending[g_gpu_cur_slot] = true;
        g_gpu_cur_slot = (g_gpu_cur_slot + 1) % GPU_Q_COUNT;
    }

    int readSlot = g_gpu_cur_slot;
    if (g_gpu_query_pending[readSlot]) {
        unsigned int avail = 0;
        g_glGetQueryObjectuiv(g_gpu_queries[readSlot], 0x8867 /*GL_QUERY_RESULT_AVAILABLE_EXT*/, &avail);
        if (avail) {
            int disjoint = 0;
            if (g_glGetIntegerv) {
                g_glGetIntegerv(0x8FBB /*GL_GPU_DISJOINT_EXT*/, &disjoint);
            }
            uint64_t ns = 0;
            g_glGetQueryObjectui64v(g_gpu_queries[readSlot], 0x8866 /*GL_QUERY_RESULT_EXT*/, &ns);
            g_gpu_query_pending[readSlot] = false;
            if (!disjoint && ns > 0 && ns < 2000000000ULL) {
                std::lock_guard<std::mutex> lk(g_frame_mtx);
                g_last_gpu_us = static_cast<uint32_t>(ns / 1000ULL);
            }
        }
    }
}

static void OnAndroidSwap(int64_t end_ns, uint32_t swap_us, int dw, int dh) {
    InitGlAndGpuTimer();

    int vpw = 0, vph = 0;
    bool refreshVp = (g_total_swaps % 60 == 0) && (g_glGetIntegerv != nullptr);
    if (refreshVp) {
        int vp[4]{0, 0, 0, 0};
        g_glGetIntegerv(0x0BA2, vp);
        vpw = vp[2];
        vph = vp[3];
    }

    {
        std::lock_guard<std::mutex> lk(g_frame_mtx);
        g_total_swaps++;
        if (dw > 0 && dh > 0) {
            g_drawable_w = dw;
            g_drawable_h = dh;
        }
        if (refreshVp && vpw > 0 && vph > 0) {
            g_vp_w = vpw;
            g_vp_h = vph;
        }

        if (g_prev_end_ns > 0 && end_ns > g_prev_end_ns) {
            int64_t dt_ns = end_ns - g_prev_end_ns;
            if (dt_ns > 2000000000LL) {
                g_pause_count++;
            } else {
                uint32_t dt_us = static_cast<uint32_t>(dt_ns / 1000LL);
                if (dt_us == 0) dt_us = 1;
                uint32_t work_us = (dt_us > swap_us) ? (dt_us - swap_us) : 0u;
                g_frame_ring[g_frame_head] = FrameSample{end_ns, dt_us, work_us, swap_us, g_last_gpu_us};
                g_frame_head = (g_frame_head + 1) % FRAME_RING_CAP;
                if (g_frame_count < FRAME_RING_CAP) g_frame_count++;
            }
        }
        g_prev_end_ns = end_ns;
    }

    if (g_gpu_timer_ok && !g_gpu_query_active && !g_gpu_query_pending[g_gpu_cur_slot]) {
        g_glBeginQuery(0x88BF /*GL_TIME_ELAPSED_EXT*/, g_gpu_queries[g_gpu_cur_slot]);
        g_gpu_query_active = true;
    }
}

static int64_t NowMonotonicNs() {
    struct timespec ts{};
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return static_cast<int64_t>(ts.tv_sec) * 1000000000LL + static_cast<int64_t>(ts.tv_nsec);
}

static double PercentileSorted(const std::vector<uint32_t>& v, double p) {
    if (v.empty()) return 0.0;
    double idx = p * static_cast<double>(v.size() - 1);
    size_t lo = static_cast<size_t>(idx);
    size_t hi = std::min(lo + 1, v.size() - 1);
    double frac = idx - static_cast<double>(lo);
    return static_cast<double>(v[lo]) * (1.0 - frac) + static_cast<double>(v[hi]) * frac;
}

static double TopFractionAvgUs(const std::vector<uint32_t>& sortedAsc, double frac) {
    if (sortedAsc.empty()) return 0.0;
    size_t k = std::max<size_t>(1, static_cast<size_t>(std::ceil(static_cast<double>(sortedAsc.size()) * frac)));
    if (k > sortedAsc.size()) k = sortedAsc.size();
    uint64_t sum = 0;
    for (size_t i = sortedAsc.size() - k; i < sortedAsc.size(); ++i) {
        sum += sortedAsc[i];
    }
    return static_cast<double>(sum) / static_cast<double>(k);
}

} // namespace

extern "C" __attribute__((visibility("default")))
void unrailed_set_managed_telemetry_callback(ManagedGetStrFn fn) {
    g_get_managed_telemetry.store(fn);
}

extern "C" __attribute__((visibility("default")))
void unrailed_set_text_input_result_callback(ManagedTextInputResultFn fn) {
    g_text_input_result.store(fn);
}

extern "C" __attribute__((visibility("default")))
void unrailed_set_clear_pings_callback(ManagedActionFn fn) {
    g_clear_pings.store(fn);
}

extern "C" __attribute__((visibility("default")))
int unrailed_request_text_input(const char* title, const char* initial, int maxLen) {
    JavaVM* jvm = nullptr;
    jobject act = nullptr;
    jmethodID mid = nullptr;
    {
        std::lock_guard<std::mutex> lk(g_jni_mtx);
        jvm = g_jvm;
        act = g_activity;
        mid = g_show_text_input_mid;
    }
    if (!jvm || !act || !mid) {
        LOGI("unrailed_request_text_input: activity/JNI not bound yet");
        return 0;
    }
    JNIEnv* env = nullptr;
    bool attached = false;
    jint st = jvm->GetEnv(reinterpret_cast<void**>(&env), JNI_VERSION_1_6);
    if (st == JNI_EDETACHED) {
        if (jvm->AttachCurrentThread(&env, nullptr) != JNI_OK || !env) {
            return 0;
        }
        attached = true;
    } else if (st != JNI_OK || !env) {
        return 0;
    }

    jstring jTitle = env->NewStringUTF(title ? title : "");
    jstring jInit = env->NewStringUTF(initial ? initial : "");
    env->CallVoidMethod(act, mid, jTitle, jInit, static_cast<jint>(maxLen));
    bool ok = true;
    if (env->ExceptionCheck()) {
        env->ExceptionClear();
        ok = false;
    }
    if (jTitle) env->DeleteLocalRef(jTitle);
    if (jInit) env->DeleteLocalRef(jInit);
    if (attached) {
        jvm->DetachCurrentThread();
    }
    return ok ? 1 : 0;
}

extern "C" __attribute__((visibility("default")))
void unrailed_set_managed_main(ManagedMainFn fn) {
    g_managed_main.store(fn);
    LOGI("Registered managed main callback %p", reinterpret_cast<void*>(fn));
}

extern "C" __attribute__((visibility("default")))
int unrailed_is_app_paused() {
    if (g_java_paused.load() || g_sdl_paused.load()) {
        return 1;
    }
    return (SDL_GL_GetCurrentContext() == nullptr) ? 1 : 0;
}

extern "C" __attribute__((visibility("default")))
void unrailed_set_managed_input_mode_callback(ManagedSetIntFn fn) {
    g_managed_input_mode.store(fn);
    LOGI("Registered managed input mode callback %p", reinterpret_cast<void*>(fn));
}

extern "C" __attribute__((visibility("default")))
void unrailed_notify_input_mode_to_java(int isGamepad) {
    JavaVM* jvm = nullptr;
    jobject act = nullptr;
    jmethodID mid = nullptr;
    {
        std::lock_guard<std::mutex> lk(g_jni_mtx);
        jvm = g_jvm;
        act = g_activity;
        mid = g_set_auto_gamepad_mode_mid;
    }
    if (!jvm || !act || !mid) return;
    JNIEnv* env = nullptr;
    bool attached = false;
    jint st = jvm->GetEnv(reinterpret_cast<void**>(&env), JNI_VERSION_1_6);
    if (st == JNI_EDETACHED) {
        if (jvm->AttachCurrentThread(&env, nullptr) != JNI_OK || !env) {
            return;
        }
        attached = true;
    } else if (st != JNI_OK || !env) {
        return;
    }
    env->CallVoidMethod(act, mid, isGamepad ? JNI_TRUE : JNI_FALSE);
    if (env->ExceptionCheck()) {
        env->ExceptionClear();
    }
    if (attached) {
        jvm->DetachCurrentThread();
    }
}

extern "C" __attribute__((visibility("default")))
void unrailed_set_online_callbacks(
        ManagedGetStrFn startLogin,
        ManagedActionFn logout,
        ManagedActionFn triggerPoll,
        ManagedSetIntFn setOnlineMode,
        ManagedGetStrFn getOnlineStatus) {
    g_start_epic_login.store(startLogin);
    g_logout_epic.store(logout);
    g_trigger_epic_poll.store(triggerPoll);
    g_set_online_mode.store(setOnlineMode);
    g_get_online_status.store(getOnlineStatus);
    LOGI("Registered online callbacks");
}

extern "C" int SDL_main(int argc, char* argv[]) {
    SDL_AddEventWatch(&OnSdlLifecycleEvent, nullptr);
    SDL_AndroidSetPreSwapHook(&OnAndroidPreSwap);
    SDL_AndroidSetSwapHook(&OnAndroidSwap);
    LOGI("SDL_main entered on thread, waiting for managed entry...");
    for (int i = 0; i < 200; ++i) {
        auto fn = g_managed_main.load();
        if (fn) {
            LOGI("Invoking managed entry...");
            fn();
            LOGI("Managed entry returned");
            return 0;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    LOGI("Timed out waiting for managed entry!");
    return 1;
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeInjectKey(
        JNIEnv* env, jclass cls, jint scancode, jint keycode, jboolean down) {
    SDL_Event ev{};
    ev.type = down ? SDL_KEYDOWN : SDL_KEYUP;
    ev.key.state = down ? SDL_PRESSED : SDL_RELEASED;
    ev.key.repeat = 0;
    ev.key.keysym.scancode = static_cast<SDL_Scancode>(scancode);
    ev.key.keysym.sym = static_cast<SDL_Keycode>(keycode);
    ev.key.keysym.mod = KMOD_NONE;
    SDL_PushEvent(&ev);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeBindActivity(
        JNIEnv* env, jobject thiz) {
    std::lock_guard<std::mutex> lk(g_jni_mtx);
    env->GetJavaVM(&g_jvm);
    if (g_activity) {
        env->DeleteGlobalRef(g_activity);
        g_activity = nullptr;
    }
    g_activity = env->NewGlobalRef(thiz);
    jclass cls = env->GetObjectClass(thiz);
    g_show_text_input_mid = cls
        ? env->GetMethodID(cls, "showNativeTextInput", "(Ljava/lang/String;Ljava/lang/String;I)V")
        : nullptr;
    g_set_auto_gamepad_mode_mid = cls
        ? env->GetMethodID(cls, "setAutoGamepadMode", "(Z)V")
        : nullptr;
    if (cls) env->DeleteLocalRef(cls);
    LOGI("Bound UnrailedActivity (textMid=%p, gamepadMid=%p)",
         reinterpret_cast<void*>(g_show_text_input_mid),
         reinterpret_cast<void*>(g_set_auto_gamepad_mode_mid));
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeUnbindActivity(
        JNIEnv* env, jobject thiz) {
    std::lock_guard<std::mutex> lk(g_jni_mtx);
    if (g_activity) {
        env->DeleteGlobalRef(g_activity);
        g_activity = nullptr;
    }
    g_show_text_input_mid = nullptr;
    g_set_auto_gamepad_mode_mid = nullptr;
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeSetAppPaused(
        JNIEnv* env, jclass cls, jboolean paused) {
    g_java_paused.store(paused != JNI_FALSE);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeNotifyTouchInput(
        JNIEnv* env, jclass cls) {
    auto fn = g_managed_input_mode.load();
    if (fn) fn(0);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeNotifyGamepadInput(
        JNIEnv* env, jclass cls) {
    auto fn = g_managed_input_mode.load();
    if (fn) fn(1);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeOnTextInputResult(
        JNIEnv* env, jclass cls, jboolean accepted, jstring jtext) {
    auto fn = g_text_input_result.load();
    if (!fn) return;
    const char* utf = jtext ? env->GetStringUTFChars(jtext, nullptr) : nullptr;
    fn(accepted ? 1 : 0, utf ? utf : "");
    if (utf) env->ReleaseStringUTFChars(jtext, utf);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeClearPings(
        JNIEnv* env, jclass cls) {
    auto fn = g_clear_pings.load();
    if (fn) fn();
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeSetTargetHostIp(
        JNIEnv* env, jclass cls, jstring jip) {
    if (!jip) {
        unrailed_photon_set_target_ip("");
        return;
    }
    const char* ip = env->GetStringUTFChars(jip, nullptr);
    unrailed_photon_set_target_ip(ip ? ip : "");
    if (ip) env->ReleaseStringUTFChars(jip, ip);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeGetPhotonStatus(
        JNIEnv* env, jclass cls) {
    char buf[256]{};
    unrailed_photon_get_status(buf, sizeof(buf));
    return env->NewStringUTF(buf);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeStartEpicLogin(
        JNIEnv* env, jclass cls) {
    auto fn = g_start_epic_login.load();
    if (!fn) return env->NewStringUTF("ERR|Runtime not ready");
    char buf[2048]{};
    fn(buf, sizeof(buf));
    return env->NewStringUTF(buf);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeLogoutEpic(
        JNIEnv* env, jclass cls) {
    auto fn = g_logout_epic.load();
    if (fn) fn();
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeTriggerEpicPoll(
        JNIEnv* env, jclass cls) {
    auto fn = g_trigger_epic_poll.load();
    if (fn) fn();
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeSetOnlineMode(
        JNIEnv* env, jclass cls, jboolean online) {
    auto fn = g_set_online_mode.load();
    if (fn) fn(online ? 1 : 0);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_mobileports_unrailed_UnrailedActivity_nativeGetOnlineStatus(
        JNIEnv* env, jclass cls) {
    auto fn = g_get_online_status.load();
    if (!fn) return env->NewStringUTF("0\n0\n0\nNot signed in\nInitializing...");
    char buf[2048]{};
    fn(buf, sizeof(buf));
    return env->NewStringUTF(buf);
}

extern "C" JNIEXPORT void JNICALL
Java_com_mobileports_unrailed_TelemetryMonitor_nativeInitHook(
        JNIEnv* env, jclass cls) {
    SDL_AndroidSetPreSwapHook(&OnAndroidPreSwap);
    SDL_AndroidSetSwapHook(&OnAndroidSwap);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_mobileports_unrailed_TelemetryMonitor_nativeGetGlInfo(
        JNIEnv* env, jclass cls) {
    std::string renderer, vendor, version;
    int dw = 0, dh = 0, vpw = 0, vph = 0;
    {
        std::lock_guard<std::mutex> lk(g_frame_mtx);
        renderer = g_gl_renderer;
        vendor = g_gl_vendor;
        version = g_gl_version;
        dw = g_drawable_w;
        dh = g_drawable_h;
        vpw = g_vp_w;
        vph = g_vp_h;
    }
    char buf[512];
    std::snprintf(buf, sizeof(buf), "%s|%s|%s|%d|%d|%d|%d",
                  renderer.c_str(), vendor.c_str(), version.c_str(),
                  dw, dh, vpw, vph);
    return env->NewStringUTF(buf);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_mobileports_unrailed_TelemetryMonitor_nativeGetManagedTelemetry(
        JNIEnv* env, jclass cls) {
    auto fn = g_get_managed_telemetry.load();
    if (!fn) return env->NewStringUTF("");
    char buf[1024]{};
    fn(buf, sizeof(buf));
    return env->NewStringUTF(buf);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_mobileports_unrailed_TelemetryMonitor_nativeGetFrameStats(
        JNIEnv* env, jclass cls, jint windowMs) {
    int64_t nowNs = NowMonotonicNs();
    int64_t winNs = static_cast<int64_t>(std::max<int>(100, windowMs)) * 1000000LL;
    int64_t cutoffNs = nowNs - winNs;

    std::vector<uint32_t> dts;
    std::vector<uint32_t> works;
    std::vector<uint32_t> swaps;
    std::vector<uint32_t> gpus;
    uint64_t sumDtUs = 0;
    uint64_t sumWorkUs = 0;
    uint64_t sumSwapUs = 0;
    uint64_t sumGpuUs = 0;
    uint32_t jank20 = 0, jank33 = 0, jank50 = 0;
    int64_t firstTsNs = 0, lastTsNs = 0;
    uint32_t pauses = 0;
    int dw = 0, dh = 0, vpw = 0, vph = 0;
    bool gpuTimerOk = false;

    {
        std::lock_guard<std::mutex> lk(g_frame_mtx);
        pauses = g_pause_count;
        dw = g_drawable_w;
        dh = g_drawable_h;
        vpw = g_vp_w;
        vph = g_vp_h;
        gpuTimerOk = g_gpu_timer_ok;
        if (g_frame_count > 0) {
            dts.reserve(std::min<size_t>(g_frame_count, 40960));
            works.reserve(std::min<size_t>(g_frame_count, 40960));
            swaps.reserve(std::min<size_t>(g_frame_count, 40960));
            gpus.reserve(std::min<size_t>(g_frame_count, 40960));
            size_t startIdx = (g_frame_count < FRAME_RING_CAP) ? 0 : g_frame_head;
            for (size_t i = 0; i < g_frame_count; ++i) {
                const FrameSample& s = g_frame_ring[(startIdx + i) % FRAME_RING_CAP];
                if (s.ts_ns < cutoffNs) continue;
                if (firstTsNs == 0) firstTsNs = s.ts_ns;
                lastTsNs = s.ts_ns;
                dts.push_back(s.dt_us);
                works.push_back(s.work_us);
                swaps.push_back(s.swap_us);
                if (s.gpu_us > 0) {
                    gpus.push_back(s.gpu_us);
                    sumGpuUs += s.gpu_us;
                }
                sumDtUs += s.dt_us;
                sumWorkUs += s.work_us;
                sumSwapUs += s.swap_us;
                if (s.dt_us > 20000u) jank20++;
                if (s.dt_us > 33333u) jank33++;
                if (s.dt_us > 50000u) jank50++;
            }
        }
    }

    char out[900];
    if (dts.empty()) {
        std::snprintf(out, sizeof(out),
                      "n=0;span_ms=0;fps=0.0;avg_ms=0.0;min_ms=0.0;p50_ms=0.0;p95_ms=0.0;p99_ms=0.0;p999_ms=0.0;max_ms=0.0;"
                      "fps_1pct=0.0;fps_01pct=0.0;work_avg_ms=0.0;work_p95_ms=0.0;swap_avg_ms=0.0;swap_p95_ms=0.0;"
                      "gpu_ok=%d;gpu_avg_ms=0.0;gpu_p95_ms=0.0;gpu_pct=0.0;"
                      "j20=0;j33=0;j50=0;pauses=%u;dw=%d;dh=%d;vpw=%d;vph=%d",
                      gpuTimerOk ? 1 : 0, pauses, dw, dh, vpw, vph);
        return env->NewStringUTF(out);
    }

    std::sort(dts.begin(), dts.end());
    std::sort(works.begin(), works.end());
    std::sort(swaps.begin(), swaps.end());
    if (!gpus.empty()) std::sort(gpus.begin(), gpus.end());

    size_t n = dts.size();
    double avgDtUs = static_cast<double>(sumDtUs) / static_cast<double>(n);
    double spanMs = static_cast<double>(sumDtUs) / 1000.0;
    if (lastTsNs > firstTsNs) {
        double wallSpanMs = static_cast<double>(lastTsNs - firstTsNs) / 1000000.0;
        if (wallSpanMs > spanMs) spanMs = wallSpanMs;
    }
    double avgFps = (avgDtUs > 0.0) ? (1000000.0 / avgDtUs) : 0.0;
    double low1Us = TopFractionAvgUs(dts, 0.01);
    double low01Us = TopFractionAvgUs(dts, 0.001);
    double fps1 = (low1Us > 0.0) ? (1000000.0 / low1Us) : 0.0;
    double fps01 = (low01Us > 0.0) ? (1000000.0 / low01Us) : 0.0;

    double avgWorkMs = (static_cast<double>(sumWorkUs) / static_cast<double>(n)) / 1000.0;
    double p95WorkMs = PercentileSorted(works, 0.95) / 1000.0;
    double avgSwapMs = (static_cast<double>(sumSwapUs) / static_cast<double>(n)) / 1000.0;
    double p95SwapMs = PercentileSorted(swaps, 0.95) / 1000.0;
    double avgGpuMs = !gpus.empty() ? (static_cast<double>(sumGpuUs) / static_cast<double>(gpus.size())) / 1000.0 : 0.0;
    double p95GpuMs = !gpus.empty() ? (PercentileSorted(gpus, 0.95) / 1000.0) : 0.0;
    double gpuPct = (gpuTimerOk && !gpus.empty() && avgDtUs > 0.0) ? std::min(100.0, (avgGpuMs * 1000.0 / avgDtUs) * 100.0) : 0.0;

    std::snprintf(out, sizeof(out),
                  "n=%zu;span_ms=%.0f;fps=%.2f;avg_ms=%.2f;min_ms=%.2f;p50_ms=%.2f;p95_ms=%.2f;p99_ms=%.2f;p999_ms=%.2f;max_ms=%.2f;"
                  "fps_1pct=%.2f;fps_01pct=%.2f;work_avg_ms=%.2f;work_p95_ms=%.2f;swap_avg_ms=%.2f;swap_p95_ms=%.2f;"
                  "gpu_ok=%d;gpu_avg_ms=%.2f;gpu_p95_ms=%.2f;gpu_pct=%.1f;"
                  "j20=%u;j33=%u;j50=%u;pauses=%u;dw=%d;dh=%d;vpw=%d;vph=%d",
                  n, spanMs, avgFps,
                  avgDtUs / 1000.0,
                  static_cast<double>(dts.front()) / 1000.0,
                  PercentileSorted(dts, 0.50) / 1000.0,
                  PercentileSorted(dts, 0.95) / 1000.0,
                  PercentileSorted(dts, 0.99) / 1000.0,
                  PercentileSorted(dts, 0.999) / 1000.0,
                  static_cast<double>(dts.back()) / 1000.0,
                  fps1, fps01,
                  avgWorkMs, p95WorkMs, avgSwapMs, p95SwapMs,
                  gpuTimerOk ? 1 : 0, avgGpuMs, p95GpuMs, gpuPct,
                  jank20, jank33, jank50, pauses, dw, dh, vpw, vph);
    return env->NewStringUTF(out);
}
