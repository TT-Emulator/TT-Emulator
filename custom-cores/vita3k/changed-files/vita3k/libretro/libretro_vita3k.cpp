// Vita3K emulator project
// Copyright (C) 2026 Vita3K team
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along
// with this program; if not, write to the Free Software Foundation, Inc.,
// 51 Franklin Street, Fifth Floor, Boston, MA 02110-1301 USA.

#include "libretro_state.h"
#include "libretro_mic.h"
#include <mem/state.h>
#include <cpu/common.h>
#include <cpu/functions.h>
#include <cpu/impl/interface.h>
#include <cpu/state.h>
#include <kernel/state.h>
#include <kernel/thread/thread_state.h>
#include "libretro_core_options.h"
#include "libretro_text.h"
#include "libretro_input.h"
#include "libretro_installer.h"
#include "libretro_vfs.h"
#include "libretro_lazy_pkg.h"
#include "libretro_log.h"
#include "libretro_game_loader.h"
#include "libretro_accounts.h"
#include "libretro_input_state.h"
#include "libretro_load_overlay.h"

#include <app/functions.h>
#include <fstream>
#include <cstdlib>
#include <camera/camera.h>
#include <audio/impl/libretro_audio.h>
#include <config/functions.h>
#include <config/state.h>
#include <config/version.h>
#include <fmt/format.h>
#include <display/functions.h>
#include <display/state.h>
#include <emuenv/state.h>
#include <gxm/functions.h>
#include <gxm/state.h>
#include <io/state.h>
#include <io/vfs.h>
#include <overlay/display_manager.h>
#include <overlay/shader_compile_notice.h>
#include <overlay/shader_precompile_progress.h>
#include <kernel/state.h>
#include <mem/functions.h>
#include <renderer/frame_host.h>
#include <renderer/functions.h>
#include <renderer/gl/state.h>
#include <renderer/shaders.h>
#include <renderer/state.h>
#include <renderer/vulkan/state.h>
#include <vkutil/objects.h>
#include <vkutil/vkutil.h>
#include <util/fs.h>
#include <util/log.h>
#include <util/string_utils.h>
#include <np/state.h>
#include <np/trophy/collection.h>

#ifndef _WIN32
#include <signal.h>
#endif

#include <glad/glad.h>

#include <SDL3/SDL_hints.h>

#include <miniz.h>
#include <chrono>

#include <algorithm>
#include <string_view>
#include <limits>
#include <array>
#include <atomic>
#include <condition_variable>
#include <thread>
#include <cstdarg>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <functional>
#include <mutex>

#ifdef _WIN32
#include <Windows.h>
#endif

LibretroState libretro;

LibretroInputState &libretro_input_state() {
    return libretro.input;
}

// Forward declarations for core options functions
static void read_core_option(const char *key, const char *default_value, std::function<void(const char *)> apply_func);
static void apply_config_changes();
static void read_core_options();
static void stop_render_thread();
static void request_guest_shutdown(EmuEnvState &emuenv, const char *reason);
static bool perform_core_reset();
static bool present_vulkan_frame(uint64_t run_index, bool trace_this_tick);
static bool load_job_active();

/* RETROTOOL 即时存档诊断用的两个探针（实现分别在 module_parent.cpp / 本文件末尾附近）。
   只读档/存档时打开，正常游玩零开销。 */
namespace retrotoollive {
void set_import_trace(bool on);
std::string import_recent(SceUID thread_id);
void sem_trace_begin(int window_ms);
void sem_trace_pump();
int complete_notification_waits(EmuEnvState &emuenv);
uint64_t audioout_take_calls();
uint32_t audioout_last_rms_milli();
/* 2026-12-03 21:xx：显示队列 guest 线程被读档截断后会在 1–3 秒内退出（dormant），
   retro_run 里周期性检查并重建（实现在 SceGxm.cpp）。 */
int revive_display_queue(EmuEnvState &emuenv, int *recreated = nullptr);
}
std::atomic<int32_t> &retrotoollive_last_display_add_thread();
std::atomic<int64_t> &retrotoollive_notif_catchup_deadline_ms();

/* RETROTOOL M1a：patcher 槽位 pin（实现在 SceGxm.cpp；见那里的登记表注释）。
   mark_epoch 在存档成功后把"当前 live 的槽位"钉住；restore 在读档写完页后恢复其 refcount。 */
void retrotoollive_pin_mark_epoch(EmuEnvState &emuenv);
void retrotoollive_pin_restore_refcounts(EmuEnvState &emuenv);

// The renderer made while the content is prepared (Vulkan), to draw the load
// progress with Vita3K's overlays before there is an emulator: it becomes the
// emulator's renderer in finish_load, its overlays the emulator's (sco8487)
static std::unique_ptr<renderer::State> s_boot_renderer;
static std::unique_ptr<overlay::display_manager> s_boot_overlays;
static std::shared_ptr<overlay::libretro_load_progress> s_load_overlay;

static void drop_boot_renderer();

// The core's own texts: categories msg_... of the core options
static std::atomic<unsigned> s_text_language{ RETRO_LANGUAGE_ENGLISH };

void lr_text_set_language(unsigned language) {
    s_text_language = language < RETRO_LANGUAGE_LAST ? language : RETRO_LANGUAGE_ENGLISH;
}

static const char *find_text(const retro_core_options_v2 *options, const char *key) {
    if (!options || !options->categories)
        return nullptr;
    for (const retro_core_option_v2_category *c = options->categories; c->key; ++c)
        if (!std::strcmp(c->key, key))
            return c->desc;
    return nullptr;
}

const char *lr_text_us(const char *key) {
    const char *text = find_text(&options_us, key);
    return text ? text : key;
}

const char *lr_text(const char *key) {
    const unsigned language = s_text_language;
    if (language != RETRO_LANGUAGE_ENGLISH)
        if (const char *text = find_text(options_intl[language], key))
            return text;
    return lr_text_us(key);
}

static void lr_message(const std::string &msg, unsigned frames = 240) {
    if (!libretro.environ_cb)
        return;
    retro_message m{};
    m.msg = msg.c_str();
    m.frames = frames;
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_MESSAGE, &m);
}

void lr_log(enum retro_log_level level, const char *fmt, ...);

extern const unsigned char g_vita3k_bundled_zip[];
extern const std::size_t g_vita3k_bundled_zip_size;
extern const char g_vita3k_bundled_version[];

// The emulator's data, built-in shaders and dialog icons are compiled into the
// core (embed_system_files.cmake) and unpacked into system/vita3k, where
// static_assets points: only when what is there is not this build's, as
// bundled_files.txt says, so a start normally writes nothing. The folders are
// emptied first, so a file the new build no longer has does not linger.
static void install_bundled_files(const fs::path &pref_path) {
    const fs::path version_file = pref_path / "bundled_files.txt";
    {
        std::ifstream in(version_file.string());
        std::string had;
        std::getline(in, had);
        if (had == g_vita3k_bundled_version)
            return;
    }

    mz_zip_archive zip{};
    if (!mz_zip_reader_init_mem(&zip, g_vita3k_bundled_zip, g_vita3k_bundled_zip_size, 0)) {
        lr_log(RETRO_LOG_ERROR, "The files compiled into the core could not be opened\n");
        return;
    }
    std::error_code ec;
    for (const char *dir : { "data", "shaders-builtin", "icons" })
        fs::remove_all(pref_path / dir, ec);

    unsigned written = 0;
    bool ok = true;
    const mz_uint count = mz_zip_reader_get_num_files(&zip);
    for (mz_uint i = 0; i < count; i++) {
        mz_zip_archive_file_stat st;
        if (!mz_zip_reader_file_stat(&zip, i, &st))
            continue;
        const std::string name = st.m_filename;
        if (name.empty() || name.find("..") != std::string::npos || name.front() == '/')
            continue;
        const fs::path path = pref_path / fs_utils::utf8_to_path(name);
        if (mz_zip_reader_is_file_a_directory(&zip, i)) {
            fs::create_directories(path, ec);
            continue;
        }
        fs::create_directories(path.parent_path(), ec);
        size_t size = 0;
        void *data = mz_zip_reader_extract_to_heap(&zip, i, &size, 0);
        if (!data) {
            ok = false;
            continue;
        }
        std::ofstream out(path, std::ios::binary | std::ios::trunc);
        out.write(static_cast<const char *>(data), static_cast<std::streamsize>(size));
        mz_free(data);
        if (out)
            written++;
        else
            ok = false;
    }
    mz_zip_reader_end(&zip);

    // Written only when all went in, so that a start cut short tries again
    if (ok) {
        std::ofstream out(version_file.string(), std::ios::trunc);
        out << g_vita3k_bundled_version << "\n";
    }
    lr_log(RETRO_LOG_INFO, "Unpacked the %u files compiled into the core (data, built-in shaders, icons) into %s\n",
        written, pref_path.string().c_str());
}

// Whether the system folder's file system can hold files with holes
// (lazy_pkg::holes_supported). Without, Run Mode offers Install only:
// Run Without Installing and Persistent Cache would take as much space as an
// install and save nothing (sco8487).
static bool s_holes_supported = true;

static const retro_core_option_v2_definition install_only_preload = [] {
    retro_core_option_v2_definition def{};
    for (const retro_core_option_v2_definition *d = option_defs_us; d->key; d++) {
        if (std::string_view(d->key) == "vita3k_pkg_mode")
            def = *d;
    }
    def.info = "Installed: the title, its update and downloadable content are installed to the emulated Vita's memory card. Direct and Direct with Cache are not offered: the system directory is on a file system without sparse files (such as FAT32 or exFAT), where they would take as much space as an install.";
    def.values[0] = { "install", "Installed" };
    def.values[1] = { nullptr, nullptr };
    def.default_value = "install";
    return def;
}();

// The loaded game's own options (its updates and DLC, libretro_installer.cpp)
// and the accounts' (libretro_accounts.cpp), declared after the core's: the
// frontend is given the whole list again whenever either changes, and the
// texts are kept here for as long as it holds on to them.
static std::vector<ContentOption> s_kept_content_options;
static std::vector<ContentOption> s_kept_account_options;
static std::vector<ContentOption> s_kept_module_options;
static std::vector<ContentOption> s_kept_network_options;
static std::vector<ContentOption> s_kept_trophy_options;

static bool show_trophy_entries();
static bool s_job_active_elsewhere();
static void start_load_job(bool close_first = false);
static bool RETRO_CALLCONV update_option_display();

static std::map<std::string, std::string> declare_extra_options(const std::vector<ContentOption> &options, std::vector<ContentOption> &kept_for) {
    static std::vector<retro_core_option_v2_definition> definitions;

    std::map<std::string, std::string> values;
    if (!libretro.environ_cb)
        return values;

    kept_for = options;
    std::vector<const ContentOption *> kept;
    for (const ContentOption &option : s_kept_content_options)
        kept.push_back(&option);
    for (const ContentOption &option : s_kept_account_options)
        kept.push_back(&option);
    for (const ContentOption &option : s_kept_module_options)
        kept.push_back(&option);
    for (const ContentOption &option : s_kept_network_options)
        kept.push_back(&option);
    for (const ContentOption &option : s_kept_trophy_options)
        kept.push_back(&option);
    definitions.clear();
    for (const retro_core_option_v2_definition *def = option_defs_us; def->key; def++)
        definitions.push_back(!s_holes_supported && std::string_view(def->key) == "vita3k_pkg_mode" ? install_only_preload : *def);
    for (const ContentOption *kept_option : kept) {
        const ContentOption &option = *kept_option;
        retro_core_option_v2_definition def{};
        def.key = option.key.c_str();
        def.desc = option.label.c_str();
        def.info = option.info.c_str();
        def.category_key = option.category.c_str();
        size_t count = 0;
        for (const auto &value : option.values) {
            if (count >= RETRO_NUM_CORE_OPTION_VALUES_MAX - 1)
                break;
            def.values[count].value = value.first.c_str();
            def.values[count].label = value.second.c_str();
            count++;
        }
        def.default_value = option.default_value.c_str();
        definitions.push_back(def);
    }
    // RetroArch lists the categories in the order their first options come:
    // Remove Content's go right after the first run of Content's, so that
    // it follows Content rather than every category of the core's own
    // (sco8487)
    {
        const auto in = [](const retro_core_option_v2_definition &d, std::string_view category) {
            return d.category_key && category == d.category_key;
        };
        std::vector<retro_core_option_v2_definition> removals;
        for (const auto &d : definitions)
            if (in(d, "remove"))
                removals.push_back(d);
        definitions.erase(std::remove_if(definitions.begin(), definitions.end(),
                              [&](const auto &d) { return in(d, "remove"); }),
            definitions.end());
        auto at = std::find_if(definitions.begin(), definitions.end(),
            [&](const auto &d) { return in(d, "install"); });
        while (at != definitions.end() && in(*at, "install"))
            ++at;
        definitions.insert(at, removals.begin(), removals.end());
    }
    definitions.push_back(retro_core_option_v2_definition{});

    // The translations are matched by key, so the core's own options keep
    // theirs; the game's have none
    options_us.definitions = definitions.data();
    bool categories_supported = false;
    libretro_set_core_options(libretro.environ_cb, &categories_supported);
    // Declaring shows every option again: the trophies, the renderer's
    // options and the modules are hidden again as they were. With the
    // trophies alone, Disable Mask Bit (OpenGL) showed on Vulkan until an
    // option changed and RetroArch asked for the display again (#2, i30817)
    update_option_display();

    for (const ContentOption &option : kept_for) {
        if (!option.set_value.empty()) {
            retro_variable set{};
            set.key = option.key.c_str();
            set.value = option.set_value.c_str();
            libretro.environ_cb(RETRO_ENVIRONMENT_SET_VARIABLE, &set);
        }
        retro_variable variable{};
        variable.key = option.key.c_str();
        if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &variable) && variable.value)
            values[option.key] = variable.value;
    }
    return values;
}

static std::map<std::string, std::string> declare_content_options(const std::vector<ContentOption> &options) {
    return declare_extra_options(options, s_kept_content_options);
}

static std::map<std::string, std::string> declare_account_options(const std::vector<ContentOption> &options) {
    return declare_extra_options(options, s_kept_account_options);
}

// The firmware's modules (vs0/sys/external/<name>.suprx) under Modules, each
// on or off: the ones loaded from it when Modules Mode is not Automatic, as
// upstream's per-game module list. Saved per game with RetroArch's game options.
static std::vector<std::string> s_module_names;
static constexpr const char *MODULE_KEY_PREFIX = "vita3k_module_";

// The address adhoc networking uses, one of the host's (by its index among
// them, as upstream's setting), its subnet mask shown beside it
static void declare_adhoc_address_option() {
    ContentOption option;
    option.key = "vita3k_adhoc_addr";
    option.category = "network";
    option.label = "Adhoc Address";
    option.info = "Select the IP address to be used in adhoc networking, among the host's network interfaces; its subnet mask is shown beside it. Applies the next time the game is started.";
    const auto addresses = app::get_available_adhoc_address_options();
    for (size_t i = 0; i < addresses.size() && i < RETRO_NUM_CORE_OPTION_VALUES_MAX - 1; i++)
        option.values.emplace_back(std::to_string(i), addresses[i].label + ", subnet mask " + addresses[i].subnet_mask);
    if (option.values.empty())
        option.values.emplace_back("0", "No network interface");
    option.default_value = "0";
    declare_extra_options({ option }, s_kept_network_options);
}

// The frontend's camera, for a Vita camera set to Host Camera. Asked for only
// then: it can be asked for only while the content is loaded, and asking turns
// on the frontend's camera driver. RetroArch hands frames in from its main
// loop, between retro_run calls.
static const char *get_core_option_value(const char *key, const char *fallback);
static retro_camera_callback s_host_camera{};

static void RETRO_CALLCONV host_camera_frame(const uint32_t *buffer, unsigned width, unsigned height, size_t pitch) {
    push_host_camera_frame(buffer, width, height, pitch);
}

static void request_host_camera() {
    if (std::string_view(get_core_option_value("vita3k_front_camera", "host")) != "host"
        && std::string_view(get_core_option_value("vita3k_back_camera", "host")) != "host") {
        set_host_camera_control(nullptr, nullptr);
        return;
    }
    s_host_camera = {};
    s_host_camera.caps = 1 << RETRO_CAMERA_BUFFER_RAW_FRAMEBUFFER;
    s_host_camera.width = 640;
    s_host_camera.height = 480;
    s_host_camera.frame_raw_framebuffer = host_camera_frame;
    if (!libretro.environ_cb(RETRO_ENVIRONMENT_GET_CAMERA_INTERFACE, &s_host_camera) || !s_host_camera.start) {
        lr_log(RETRO_LOG_INFO, "The frontend has no camera to give; Host Camera falls back to Image or Solid Color\n");
        set_host_camera_control(nullptr, nullptr);
        return;
    }
    set_host_camera_control([] { return s_host_camera.start && s_host_camera.start(); },
        [] {
            if (s_host_camera.stop)
                s_host_camera.stop();
        });
}

// Trophies (Shoegzer): the running title's trophy list under Trophies, one
// entry per trophy - grade and name, earned or not and when, its description
// and ID - after a Progress entry. RetroArch's options are text, so there are
// no icons. The list is declared once in each Sort Method order; the Display
// options and Sort Method only change which entries are visible, so they apply
// in the menu right away. Empty rows above and below Progress set it apart.
// Declared again when the title's trophy data changes.
static const char *const TROPHY_GRADES[] = { "", "Platinum", "Gold", "Silver", "Bronze" };
static const char *const TROPHY_SORTS[] = { "type", "name", "date" };

struct TrophyEntry {
    std::string key, sort;
    bool earned = false;
    int grade = 0;
    // 0: always, 2: only with Display: Hidden on (a hidden trophy not earned)
    int hidden_variant = 0;
};
static std::vector<TrophyEntry> s_trophy_entries;

static std::vector<std::string> title_trophy_ids(const EmuEnvState &emuenv) {
    std::vector<std::string> ids;
    std::error_code ec;
    const fs::path dir = emuenv.vita_fs_path / "ux0" / "app" / emuenv.io.title_id / "sce_sys" / "trophy";
    for (fs::directory_iterator it(dir, ec), end; !ec && it != end; it.increment(ec))
        ids.push_back(it->path().filename().string());
    return ids;
}

static bool show_trophy_entries() {
    if (!libretro.environ_cb || s_trophy_entries.empty())
        return false;
    const std::string_view show = get_core_option_value("vita3k_trophy_show", "all");
    const std::string_view grade = get_core_option_value("vita3k_trophy_grade", "all");
    const std::string_view sort = get_core_option_value("vita3k_trophy_sort", "type");
    const bool show_hidden = std::string_view(get_core_option_value("vita3k_trophy_hidden", "disabled")) == "enabled";
    for (const TrophyEntry &entry : s_trophy_entries) {
        bool visible = entry.sort == sort
            && !(show == "earned" && !entry.earned) && !(show == "unearned" && entry.earned)
            && (grade == "all" || string_utils::tolower(TROPHY_GRADES[entry.grade]) == grade)
            && !(entry.hidden_variant == 2 && !show_hidden);
        if (entry.sort.empty())
            visible = true;
        retro_core_option_display display{ entry.key.c_str(), visible };
        libretro.environ_cb(RETRO_ENVIRONMENT_SET_CORE_OPTIONS_DISPLAY, &display);
    }
    return true;
}

// The options only the Vulkan renderer reads, hidden while the content runs
// on OpenGL; shown before content, when the renderer is not known yet (#2, i30817)
static bool show_renderer_options() {
    if (!libretro.environ_cb)
        return false;
    const bool vulkan_only_shown = libretro.active_context != RETRO_HW_CONTEXT_OPENGL_CORE;
    for (const char *key : { "vita3k_async_pipeline", "vita3k_memory_mapping", "vita3k_high_accuracy" }) {
        retro_core_option_display display{ key, vulkan_only_shown };
        libretro.environ_cb(RETRO_ENVIRONMENT_SET_CORE_OPTIONS_DISPLAY, &display);
    }
    // and the one only the OpenGL renderer reads, of which macOS has none
#ifdef __APPLE__
    const bool opengl_only_shown = false;
#else
    const bool opengl_only_shown = libretro.active_context != RETRO_HW_CONTEXT_VULKAN;
#endif
    retro_core_option_display mask_bit{ "vita3k_disable_mask_bit", opengl_only_shown };
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_CORE_OPTIONS_DISPLAY, &mask_bit);
#ifdef __ANDROID__
    // OpenGL on Android has no surface copy to turn off (renderer/src/scene.cpp)
    retro_core_option_display surface_sync{ "vita3k_disable_surface_sync", vulkan_only_shown };
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_CORE_OPTIONS_DISPLAY, &surface_sync);
#endif
    return true;
}

// The modules under Modules, shown only while Modules Mode (in System) uses
// them. Also from the display callback: set at load only, switching the mode
// in the menu showed them from the next start, so with the firmware just
// installed at the first start the list looked missing (sco8487)
static bool show_module_options() {
    if (!libretro.environ_cb)
        return false;
    const bool manual_modules = std::string_view(get_core_option_value("vita3k_modules_mode", "0")) != "0";
    for (const std::string &name : s_module_names) {
        const std::string key = MODULE_KEY_PREFIX + name;
        retro_core_option_display display{ key.c_str(), manual_modules };
        libretro.environ_cb(RETRO_ENVIRONMENT_SET_CORE_OPTIONS_DISPLAY, &display);
    }
    return !s_module_names.empty();
}

static bool RETRO_CALLCONV update_option_display() {
    // while the content is prepared its thread declares the options; from
    // the frontend's thread meanwhile the lists it fills in are not to be
    // read, and the display is set again once it is done (finish_load)
    if (s_job_active_elsewhere())
        return false;
    const bool trophies = show_trophy_entries();
    const bool renderer = show_renderer_options();
    const bool modules = show_module_options();
    return renderer || modules || trophies;
}

static void declare_trophy_options(EmuEnvState &emuenv) {
    np::trophy::CollectionSource source;
    source.io = &emuenv.io;
    source.vita_fs_path = emuenv.vita_fs_path;
    source.user_id = emuenv.io.user_id;
    source.lang = static_cast<uint32_t>(emuenv.cfg.sys_lang);
    const std::vector<std::string> collections = np::trophy::list_collection_ids(source);

    std::vector<ContentOption> options;
    std::vector<TrophyEntry> entries;
    for (const std::string &id : title_trophy_ids(emuenv)) {
        if (std::find(collections.begin(), collections.end(), id) == collections.end())
            continue;
        np::trophy::CollectionSnapshot snapshot;
        if (!np::trophy::load_collection(source, id, snapshot) || snapshot.trophies.empty())
            continue;

        const int total = static_cast<int>(snapshot.trophies.size());
        // Empty rows above and below Progress set it apart from the Display
        // options and from the list (Shoegzer): a space for the label and the
        // value, as RetroArch shows the key or the value's name for an empty
        // one
        const auto add_spacer = [&](const char *where) {
            ContentOption spacer;
            spacer.key = fmt::format("vita3k_trophy_spacer_{}_{}", where, id);
            spacer.category = "trophies";
            spacer.label = " ";
            spacer.values.emplace_back("_", " ");
            spacer.default_value = "_";
            options.push_back(std::move(spacer));
            entries.push_back({ options.back().key, "" });
        };
        add_spacer("above");
        ContentOption progress;
        progress.key = "vita3k_trophy_progress_" + id;
        progress.category = "trophies";
        progress.label = "Progress";
        // The title as Content's Current Title names it (Shoegzer), not by the
        // trophy set's own name and ID
        progress.info = emuenv.current_app_title.empty() ? emuenv.io.title_id
                                                         : fmt::format("{} ({})", emuenv.current_app_title, emuenv.io.title_id);
        const std::string count = fmt::format("{}/{} ({}%)", snapshot.unlocked, total, snapshot.unlocked * 100 / total);
        progress.values.emplace_back(count, count);
        progress.default_value = count;
        progress.set_value = count;
        options.push_back(std::move(progress));
        entries.push_back({ options.back().key, "" });
        add_spacer("below");

        for (const char *sort : TROPHY_SORTS) {
            std::vector<const np::trophy::TrophyRecord *> sorted;
            for (const np::trophy::TrophyRecord &trophy : snapshot.trophies)
                sorted.push_back(&trophy);
            // Type: Platinum to Bronze; Name: alphabetical; Completion Date:
            // earned first, oldest first, the ones not earned last. Ties by ID.
            std::stable_sort(sorted.begin(), sorted.end(), [&](const np::trophy::TrophyRecord *a, const np::trophy::TrophyRecord *b) {
                if (std::string_view(sort) == "type")
                    return a->grade < b->grade;
                if (std::string_view(sort) == "name")
                    return string_utils::tolower(a->name) < string_utils::tolower(b->name);
                if (a->earned != b->earned)
                    return a->earned;
                return a->earned && a->timestamp < b->timestamp;
            });
            for (const np::trophy::TrophyRecord *record : sorted) {
                const np::trophy::TrophyRecord &trophy = *record;
                const int grade = trophy.grade >= 1 && trophy.grade <= 4 ? trophy.grade : 0;
                const char *grade_name = TROPHY_GRADES[grade];
                std::string state = "Not Earned";
                if (trophy.earned) {
                    state = "Earned";
                    const std::time_t when = static_cast<std::time_t>(trophy.timestamp);
                    std::tm tm{};
#ifdef _WIN32
                    const bool have = when > 0 && localtime_s(&tm, &when) == 0;
#else
                    const bool have = when > 0 && localtime_r(&when, &tm);
#endif
                    if (have)
                        state += fmt::format(" {:04}-{:02}-{:02} {:02}:{:02}", tm.tm_year + 1900, tm.tm_mon + 1, tm.tm_mday, tm.tm_hour, tm.tm_min);
                }
                // A hidden trophy not earned yet is listed only with Display:
                // Hidden on (Shoegzer); once earned it is not hidden any more
                const int variant = trophy.hidden && !trophy.earned ? 2 : 0;
                ContentOption option;
                option.key = fmt::format("vita3k_trophy_{}_{}_{}", sort, id, trophy.id);
                option.category = "trophies";
                option.label = fmt::format("{}: {}", grade_name, trophy.name);
                option.info = fmt::format("{}{} ID {}.", trophy.detail, trophy.hidden ? " (Hidden.)" : "", trophy.id);
                option.values.emplace_back(state, state);
                option.default_value = state;
                option.set_value = state;
                options.push_back(std::move(option));
                entries.push_back({ options.back().key, sort, trophy.earned, grade, variant });
            }
        }
    }
    s_trophy_entries = std::move(entries);
    declare_extra_options(options, s_kept_trophy_options);
}

// What the list was made from - the title's trophy configuration, written when
// the game opens its trophies, and its progress, written when one is earned;
// checked every few seconds of play
static void refresh_trophy_options(EmuEnvState &emuenv) {
    static std::string made_from;
    if (emuenv.io.title_id.empty())
        return;
    std::string now = emuenv.io.title_id;
    std::error_code ec;
    const fs::path trophy = vfs::user_data_dir(emuenv.vita_fs_path, emuenv.io.user_id, "trophy");
    for (const std::string &id : title_trophy_ids(emuenv)) {
        now += " " + id + (fs::exists(trophy / "conf" / id / "TROP.SFM", ec) ? "+" : "-");
        const auto stamp = fs_utils::to_time_t(fs::last_write_time(trophy / "data" / id / "TROPUSR.DAT", ec));
        now += ec ? std::string("-") : std::to_string(static_cast<long long>(stamp));
        ec.clear();
    }
    if (now == made_from)
        return;
    made_from = now;
    record_title_user_data(emuenv.vita_fs_path, emuenv.io.title_id, emuenv.io.savedata, title_trophy_ids(emuenv));
    declare_trophy_options(emuenv);
}

static void declare_module_options(const fs::path &pref_path) {
    s_module_names.clear();
    std::error_code ec;
    const fs::path external = pref_path / "vs0" / "sys" / "external";
    if (fs::is_directory(external, ec)) {
        for (const auto &entry : fs::directory_iterator(external, ec)) {
            if (entry.path().extension() == ".suprx")
                s_module_names.push_back(entry.path().stem().string());
        }
    }
    std::sort(s_module_names.begin(), s_module_names.end());

    std::vector<ContentOption> options;
    for (const std::string &name : s_module_names) {
        ContentOption option;
        option.key = MODULE_KEY_PREFIX + name;
        option.category = "modules";
        option.label = name;
        option.info = "Load vs0:sys/external/" + name + ".suprx from the firmware in place of the core's own implementation, when Modules Mode (in System) is Auto & Manual or Manual. Applies the next time the game is started.";
        option.values = { { "disabled", "OFF" }, { "enabled", "ON" } };
        option.default_value = "disabled";
        options.push_back(std::move(option));
    }
    declare_extra_options(options, s_kept_module_options);
}

static const char *get_core_option_value(const char *key, const char *fallback) {
    if (!libretro.environ_cb)
        return fallback;

    retro_variable variable{};
    variable.key = key;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &variable) && variable.value)
        return variable.value;
    return fallback;
}

static int parse_int_option(const char *value, int fallback) {
    if (!value)
        return fallback;
    char *end = nullptr;
    const long parsed = std::strtol(value, &end, 10);
    if (end == value)
        return fallback;
    return static_cast<int>(parsed);
}

static float parse_float_option(const char *value, float fallback) {
    if (!value)
        return fallback;
    char *end = nullptr;
    const float parsed = std::strtof(value, &end);
    if (end == value)
        return fallback;
    return parsed;
}

static std::string normalize_option_token(const char *value) {
    std::string token = value ? value : "";
    std::transform(token.begin(), token.end(), token.begin(), [](unsigned char c) {
        return static_cast<char>(std::tolower(c));
    });
    return token;
}

static bool parse_enabled_option(const char *value, bool fallback) {
    const std::string token = normalize_option_token(value);
    if (token == "enabled" || token == "enable" || token == "true" || token == "on" || token == "1" || token == "yes")
        return true;
    if (token == "disabled" || token == "disable" || token == "false" || token == "off" || token == "0" || token == "no")
        return false;
    return fallback;
}

static std::string canonical_memory_mapping_option(const char *value) {
    std::string token = normalize_option_token(value);
    std::replace(token.begin(), token.end(), '_', '-');
    std::replace(token.begin(), token.end(), ' ', '-');

    if (token == "doublebuffer")
        token = "double-buffer";
    if (token == "externalhost")
        token = "external-host";
    if (token == "pagetable")
        token = "page-table";

    if (token != "disabled" && token != "double-buffer" && token != "external-host"
        && token != "page-table")
        token = "double-buffer";
    return token;
}

// The options the game reads only as it starts, other than those checked one
// by one in apply_config_changes, as they were then: a change to one of them
// shows the restart notice too (#2, i30817). Each is taken from where the
// option is written (current_config or the config itself).
static std::vector<int> start_only_options(const Config &cfg) {
    const auto &cur = cfg.current_config;
    return { cur.pstv_mode, cur.ngs_enable, cur.file_loading_delay, cur.psn_signed_in,
        cfg.sys_lang, cfg.sys_date_format, cfg.sys_time_format, cfg.sys_button,
        cfg.http_enable, cfg.http_timeout_attempts, cfg.http_timeout_sleep_ms,
        cfg.http_read_end_attempts, cfg.http_read_end_sleep_ms };
}
static std::vector<int> s_start_options;

// The same for the options kept as their values: Backend Renderer, read for
// the context at load (the renderer follows the context, so backend_renderer
// never differs from it), Run Mode and Include Subdirectories, read when the
// content is opened, and Disable Mask Bit, when the OpenGL renderer starts
static std::vector<std::string> start_only_values() {
    std::vector<std::string> values;
    for (const char *key : { "vita3k_backend_renderer", "vita3k_pkg_mode", "vita3k_content_subdirs", "vita3k_disable_mask_bit", "vita3k_storage_location" })
        values.emplace_back(get_core_option_value(key, ""));
    return values;
}
static std::vector<std::string> s_start_values;

// Memory Mapping the GPU can't do: the renderer takes the best one it can
// (late_init), as upstream does, but upstream says so only in its log. The
// option stays as set, as it may come from another device (sco8487).
static void notify_memory_mapping(EmuEnvState &emuenv) {
    static const char *const names[] = { "Disabled", "Double Buffer", "External Host", "Page Table", "Native Buffer" };
    static const char *const tokens[] = { "disabled", "double-buffer", "external-host", "page-table", "native-buffer" };
    const std::string &requested = emuenv.cfg.current_config.memory_mapping;
    const int used = static_cast<int>(emuenv.renderer->mapping_method);
    if (used < 0 || used >= static_cast<int>(std::size(names)) || requested == tokens[used])
        return;
    const char *requested_name = requested.c_str();
    for (size_t i = 0; i < std::size(tokens); i++)
        if (requested == tokens[i])
            requested_name = names[i];
    const std::string msg = lr_textf("msg_no_memory_mapping", requested_name, names[used]);
    lr_log(RETRO_LOG_WARN, "%s\n", msg.c_str());
    lr_message(msg);
}

static void libretro_log_init() {
    struct retro_log_callback log;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_LOG_INTERFACE, &log))
        libretro.log_cb = log.log;
}

void lr_log(enum retro_log_level level, const char *fmt, ...) {
    if (!libretro.log_cb)
        return;
    va_list ap;
    va_start(ap, fmt);
    char buf[4096];
    vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    libretro.log_cb(level, "[Vita3K] %s", buf);
}

static std::atomic<uint64_t> g_lr_trace_seq{ 0 };

#ifdef _WIN32
static PVOID g_lr_vectored_exception_handler_handle = nullptr;
#endif

static void lr_trace(const char *tag, const char *fmt = nullptr, ...) {
    char details[3072] = {};
    if (fmt && fmt[0]) {
        va_list ap;
        va_start(ap, fmt);
        vsnprintf(details, sizeof(details), fmt, ap);
        va_end(ap);
    }

    const uint64_t seq = g_lr_trace_seq.fetch_add(1, std::memory_order_relaxed) + 1;
    const char *safe_tag = tag ? tag : "(null)";

    if (details[0])
        lr_log(RETRO_LOG_INFO, "[TRACE %llu] %s | %s\n", static_cast<unsigned long long>(seq), safe_tag, details);
    else
        lr_log(RETRO_LOG_INFO, "[TRACE %llu] %s\n", static_cast<unsigned long long>(seq), safe_tag);

}

#ifdef _WIN32
/* ★ 在 VEH 里绝对不能调加载器 API（GetModuleHandleEx 要拿加载器锁，异常上下文里会死锁/崩溃）。
   所以模块基址在安装处理函数时就解析好，处理函数里只做纯算术。 */
static uintptr_t g_lr_dll_base = 0;
static constexpr uintptr_t LR_DLL_WINDOW = 96ull << 20; /* 诊断用的粗窗口：~96 MB */

static LONG CALLBACK lr_vectored_exception_handler(EXCEPTION_POINTERS *ep) {
    if (!ep || !ep->ExceptionRecord)
        return EXCEPTION_CONTINUE_SEARCH;

    const EXCEPTION_RECORD *record = ep->ExceptionRecord;
    const CONTEXT *ctx = ep->ContextRecord;

    const unsigned long code = static_cast<unsigned long>(record->ExceptionCode);
    const unsigned long flags = static_cast<unsigned long>(record->ExceptionFlags);
    const unsigned long param_count = static_cast<unsigned long>(record->NumberParameters);
    const unsigned long long p0 = (param_count > 0) ? static_cast<unsigned long long>(record->ExceptionInformation[0]) : 0ULL;
    const unsigned long long p1 = (param_count > 1) ? static_cast<unsigned long long>(record->ExceptionInformation[1]) : 0ULL;

#if defined(_M_X64) || defined(__x86_64__)
    const unsigned long long rip = ctx ? static_cast<unsigned long long>(ctx->Rip) : 0ULL;
    const unsigned long long rsp = ctx ? static_cast<unsigned long long>(ctx->Rsp) : 0ULL;
#else
    const unsigned long long rip = ctx ? static_cast<unsigned long long>(ctx->Eip) : 0ULL;
    const unsigned long long rsp = ctx ? static_cast<unsigned long long>(ctx->Esp) : 0ULL;
#endif

    lr_trace("veh.exception",
        "code=0x%08lX flags=0x%08lX addr=%p rip=0x%llX rsp=0x%llX param_count=%lu p0=0x%llX p1=0x%llX",
        code,
        flags,
        record->ExceptionAddress,
        rip,
        rsp,
        param_count,
        p0,
        p1);

    /* 只对真正致命的异常补充诊断（0x40010006 是调试输出，量很大，跳过）。
       回答三个问题：① 故障地址是否落在 guest 4 GiB 块内；② 出错模块内的偏移；
       ③ 一个"穷人版调用栈"（扫描栈上落在本 DLL 窗口内的返回地址）。
       只打前 3 次，避免异常风暴刷日志。 */
    if (code == 0xC0000005 || code == 0xC00000FD || code == 0xC0000409) {
        static int s_fatal_logged = 0;
        if (s_fatal_logged >= 3)
            return EXCEPTION_CONTINUE_SEARCH;
        s_fatal_logged++;

        const unsigned long tid = static_cast<unsigned long>(GetCurrentThreadId());

        const char *fault_kind = "outside";
        unsigned long long fault_guest = 0;
        unsigned long long page_state = 0, page_protect = 0;
        uint8_t *gbase = (libretro.emuenv && libretro.emuenv->mem.memory)
            ? libretro.emuenv->mem.memory.get()
            : nullptr;
        if (gbase && p1 >= reinterpret_cast<unsigned long long>(gbase)
            && p1 < reinterpret_cast<unsigned long long>(gbase) + (4ull << 30)) {
            fault_kind = "guest";
            fault_guest = p1 - reinterpret_cast<unsigned long long>(gbase);
            MEMORY_BASIC_INFORMATION mbi{};
            if (VirtualQuery(reinterpret_cast<const void *>(p1), &mbi, sizeof(mbi)))
                page_state = mbi.State, page_protect = mbi.Protect;
        }

        const unsigned long long mod_rva = (g_lr_dll_base && rip >= g_lr_dll_base) ? rip - g_lr_dll_base : 0;
        lr_log(RETRO_LOG_WARN,
            "veh.fatal: tid=%lu code=0x%08lX addr=%s+0x%llX state=0x%llX protect=0x%llX dll_rva=0x%llX p0=%llu\n",
            tid, code, fault_kind, fault_guest, page_state, page_protect, mod_rva, p0);

        /* 穷人版调用栈：栈上落在本 DLL 窗口内的值，当候选返回地址 */
        if (rsp && g_lr_dll_base) {
            char frames[640] = {};
            size_t used = 0;
            int shown = 0;
            for (int i = 0; i < 200 && shown < 10; i++) {
                const unsigned long long slot = rsp + static_cast<unsigned long long>(i) * 8;
                MEMORY_BASIC_INFORMATION mbi{};
                if (!VirtualQuery(reinterpret_cast<const void *>(slot), &mbi, sizeof(mbi))
                    || mbi.State != MEM_COMMIT)
                    continue;
                unsigned long long val = 0;
                memcpy(&val, reinterpret_cast<const void *>(slot), sizeof(val));
                if (val < g_lr_dll_base || val >= g_lr_dll_base + LR_DLL_WINDOW)
                    continue;
                const int n = snprintf(frames + used, sizeof(frames) - used, "%s0x%llx",
                    shown ? " " : "", val - g_lr_dll_base);
                if (n <= 0 || used + static_cast<size_t>(n) + 1 >= sizeof(frames))
                    break;
                used += static_cast<size_t>(n);
                shown++;
            }
            lr_log(RETRO_LOG_WARN, "veh.fatal: stack_candidates=%s\n", frames[0] ? frames : "(none)");
        }
    }

    return EXCEPTION_CONTINUE_SEARCH;
}

static void lr_install_vectored_exception_handler() {
    if (g_lr_vectored_exception_handler_handle)
        return;

    /* 在自己的代码地址上解析自身模块基址（此时不在异常上下文里，安全） */
    HMODULE self = nullptr;
    if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS
                               | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
            reinterpret_cast<LPCWSTR>(&lr_vectored_exception_handler), &self)
        && self) {
        g_lr_dll_base = reinterpret_cast<uintptr_t>(self);
    }

    g_lr_vectored_exception_handler_handle = AddVectoredExceptionHandler(1, lr_vectored_exception_handler);
    lr_trace("veh.install", "handle=%p dll_base=%p", g_lr_vectored_exception_handler_handle,
        reinterpret_cast<void *>(g_lr_dll_base));
}

/* RETROTOOL 诊断：0xC0000409（ucrtbase abort）不经过 VEH，只能靠 terminate 处理器
   拿到"是什么异常导致 abort"。装了之后 `veh.fatal` 抓不到的崩溃也能定位。 */
namespace {
void lr_dump_stack_candidates(const char *tag) {
    unsigned long long rsp = 0;
#if defined(_M_X64) || defined(__x86_64__)
    rsp = reinterpret_cast<unsigned long long>(_AddressOfReturnAddress());
#endif
    if (!rsp || !g_lr_dll_base) {
        lr_log(RETRO_LOG_WARN, "%s: no stack to scan\n", tag);
        return;
    }
    char frames[640] = {};
    size_t used = 0;
    int shown = 0;
    for (int i = 0; i < 200 && shown < 12; i++) {
        const unsigned long long slot = rsp + static_cast<unsigned long long>(i) * 8;
        MEMORY_BASIC_INFORMATION mbi{};
        if (!VirtualQuery(reinterpret_cast<const void *>(slot), &mbi, sizeof(mbi))
            || mbi.State != MEM_COMMIT)
            continue;
        unsigned long long val = 0;
        memcpy(&val, reinterpret_cast<const void *>(slot), sizeof(val));
        if (val < g_lr_dll_base || val >= g_lr_dll_base + LR_DLL_WINDOW)
            continue;
        const int n = snprintf(frames + used, sizeof(frames) - used, "%s0x%llx",
            shown ? " " : "", val - g_lr_dll_base);
        if (n <= 0 || used + static_cast<size_t>(n) + 1 >= sizeof(frames))
            break;
        used += static_cast<size_t>(n);
        shown++;
    }
    lr_log(RETRO_LOG_WARN, "%s: stack_candidates=%s\n", tag, frames[0] ? frames : "(none)");
}

void lr_terminate_handler() {
    lr_log(RETRO_LOG_WARN, "terminate: tid=%lu\n", static_cast<unsigned long>(GetCurrentThreadId()));
    if (auto e = std::current_exception()) {
        try {
            std::rethrow_exception(e);
        } catch (const std::exception &ex) {
            lr_log(RETRO_LOG_WARN, "terminate: what=%s\n", ex.what());
        } catch (...) {
            lr_log(RETRO_LOG_WARN, "terminate: non-std exception\n");
        }
    } else {
        lr_log(RETRO_LOG_WARN, "terminate: no active exception (noexcept violation or joinable thread destroyed)\n");
    }
    lr_dump_stack_candidates("terminate");
    std::abort();
}

void lr_invalid_parameter_handler(const wchar_t *expr, const wchar_t *func, const wchar_t *file,
    unsigned int line, uintptr_t) {
    char eb[256] = {}, fb[256] = {};
    if (expr) WideCharToMultiByte(CP_UTF8, 0, expr, -1, eb, sizeof(eb), nullptr, nullptr);
    if (func) WideCharToMultiByte(CP_UTF8, 0, func, -1, fb, sizeof(fb), nullptr, nullptr);
    lr_log(RETRO_LOG_WARN, "invalid_parameter: func=%s expr=%s line=%u\n", fb, eb, line);
    lr_dump_stack_candidates("invalid_parameter");
    std::abort();
}
} // namespace

static void lr_install_crash_diagnostics() {
    std::set_terminate(lr_terminate_handler);
#ifndef NDEBUG
#else
    _set_invalid_parameter_handler(lr_invalid_parameter_handler);
#endif
    lr_trace("crashdiag.install", "terminate handler installed");
}


static void lr_remove_vectored_exception_handler() {
    if (!g_lr_vectored_exception_handler_handle)
        return;

    RemoveVectoredExceptionHandler(g_lr_vectored_exception_handler_handle);
    lr_trace("veh.remove", "handle=%p", g_lr_vectored_exception_handler_handle);
    g_lr_vectored_exception_handler_handle = nullptr;
}
#else
static void lr_install_crash_diagnostics() {}
#endif

static void libretro_init_paths() {
    const char *sys = nullptr;

    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_SYSTEM_DIRECTORY, &sys) && sys)
        libretro.system_dir = std::string(sys) + "/vita3k";
    else
        libretro.system_dir = ".";

}

static struct {
    PFN_vkGetPhysicalDeviceMemoryProperties GetPhysicalDeviceMemoryProperties;
    PFN_vkCreateImage CreateImage;
    PFN_vkDestroyImage DestroyImage;
    PFN_vkGetImageMemoryRequirements GetImageMemoryRequirements;
    PFN_vkAllocateMemory AllocateMemory;
    PFN_vkFreeMemory FreeMemory;
    PFN_vkBindImageMemory BindImageMemory;
    PFN_vkCreateImageView CreateImageView;
    PFN_vkDestroyImageView DestroyImageView;
    PFN_vkCreateCommandPool CreateCommandPool;
    PFN_vkDestroyCommandPool DestroyCommandPool;
    PFN_vkAllocateCommandBuffers AllocateCommandBuffers;
    PFN_vkFreeCommandBuffers FreeCommandBuffers;
    PFN_vkBeginCommandBuffer BeginCommandBuffer;
    PFN_vkEndCommandBuffer EndCommandBuffer;
    PFN_vkResetCommandBuffer ResetCommandBuffer;
    PFN_vkCmdPipelineBarrier CmdPipelineBarrier;
    PFN_vkCmdClearColorImage CmdClearColorImage;
    PFN_vkCmdBlitImage CmdBlitImage;
    PFN_vkDeviceWaitIdle DeviceWaitIdle;
    PFN_vkCreateFence CreateFence;
    PFN_vkDestroyFence DestroyFence;
    PFN_vkWaitForFences WaitForFences;
    PFN_vkResetFences ResetFences;
    PFN_vkQueueSubmit QueueSubmit;
} vkfn = {};

static void libretro_vk_load_functions(const struct retro_hw_render_interface_vulkan *vulkan) {
    auto dpa = vulkan->get_device_proc_addr;
    auto ipa = vulkan->get_instance_proc_addr;
    VkDevice dev = vulkan->device;
    VkInstance inst = vulkan->instance;
#define LOAD_VK_DEV(fn) vkfn.fn = reinterpret_cast<PFN_vk##fn>(dpa(dev, "vk" #fn))
#define LOAD_VK_INST(fn) vkfn.fn = reinterpret_cast<PFN_vk##fn>(ipa(inst, "vk" #fn))
    LOAD_VK_INST(GetPhysicalDeviceMemoryProperties);
    LOAD_VK_DEV(CreateImage);
    LOAD_VK_DEV(DestroyImage);
    LOAD_VK_DEV(GetImageMemoryRequirements);
    LOAD_VK_DEV(AllocateMemory);
    LOAD_VK_DEV(FreeMemory);
    LOAD_VK_DEV(BindImageMemory);
    LOAD_VK_DEV(CreateImageView);
    LOAD_VK_DEV(DestroyImageView);
    LOAD_VK_DEV(CreateCommandPool);
    LOAD_VK_DEV(DestroyCommandPool);
    LOAD_VK_DEV(AllocateCommandBuffers);
    LOAD_VK_DEV(FreeCommandBuffers);
    LOAD_VK_DEV(BeginCommandBuffer);
    LOAD_VK_DEV(EndCommandBuffer);
    LOAD_VK_DEV(ResetCommandBuffer);
    LOAD_VK_DEV(CmdPipelineBarrier);
    LOAD_VK_DEV(CmdClearColorImage);
    LOAD_VK_DEV(CmdBlitImage);
    LOAD_VK_DEV(DeviceWaitIdle);
    LOAD_VK_DEV(CreateFence);
    LOAD_VK_DEV(DestroyFence);
    LOAD_VK_DEV(WaitForFences);
    LOAD_VK_DEV(ResetFences);
    LOAD_VK_DEV(QueueSubmit);
#undef LOAD_VK_DEV
#undef LOAD_VK_INST
}

static bool libretro_vk_validate_functions() {
    bool ok = true;
    auto check_fn = [&](const void *fn, const char *name) {
        if (!fn) {
            ok = false;
            lr_log(RETRO_LOG_ERROR, "Missing required Vulkan function pointer: %s\n", name);
            lr_trace("vk.fn_missing", "name=%s", name);
        }
    };

    check_fn(reinterpret_cast<const void *>(vkfn.GetPhysicalDeviceMemoryProperties), "vkGetPhysicalDeviceMemoryProperties");
    check_fn(reinterpret_cast<const void *>(vkfn.CreateImage), "vkCreateImage");
    check_fn(reinterpret_cast<const void *>(vkfn.DestroyImage), "vkDestroyImage");
    check_fn(reinterpret_cast<const void *>(vkfn.GetImageMemoryRequirements), "vkGetImageMemoryRequirements");
    check_fn(reinterpret_cast<const void *>(vkfn.AllocateMemory), "vkAllocateMemory");
    check_fn(reinterpret_cast<const void *>(vkfn.FreeMemory), "vkFreeMemory");
    check_fn(reinterpret_cast<const void *>(vkfn.BindImageMemory), "vkBindImageMemory");
    check_fn(reinterpret_cast<const void *>(vkfn.CreateImageView), "vkCreateImageView");
    check_fn(reinterpret_cast<const void *>(vkfn.DestroyImageView), "vkDestroyImageView");
    check_fn(reinterpret_cast<const void *>(vkfn.CreateCommandPool), "vkCreateCommandPool");
    check_fn(reinterpret_cast<const void *>(vkfn.DestroyCommandPool), "vkDestroyCommandPool");
    check_fn(reinterpret_cast<const void *>(vkfn.AllocateCommandBuffers), "vkAllocateCommandBuffers");
    check_fn(reinterpret_cast<const void *>(vkfn.FreeCommandBuffers), "vkFreeCommandBuffers");
    check_fn(reinterpret_cast<const void *>(vkfn.BeginCommandBuffer), "vkBeginCommandBuffer");
    check_fn(reinterpret_cast<const void *>(vkfn.EndCommandBuffer), "vkEndCommandBuffer");
    check_fn(reinterpret_cast<const void *>(vkfn.ResetCommandBuffer), "vkResetCommandBuffer");
    check_fn(reinterpret_cast<const void *>(vkfn.CmdPipelineBarrier), "vkCmdPipelineBarrier");
    check_fn(reinterpret_cast<const void *>(vkfn.CmdClearColorImage), "vkCmdClearColorImage");
    check_fn(reinterpret_cast<const void *>(vkfn.CmdBlitImage), "vkCmdBlitImage");
    check_fn(reinterpret_cast<const void *>(vkfn.DeviceWaitIdle), "vkDeviceWaitIdle");
    return ok;
}

static uint32_t libretro_vk_find_memory_type(VkPhysicalDevice gpu, uint32_t type_bits, VkMemoryPropertyFlags flags) {
    VkPhysicalDeviceMemoryProperties mem_props;
    vkfn.GetPhysicalDeviceMemoryProperties(gpu, &mem_props);
    for (uint32_t i = 0; i < mem_props.memoryTypeCount; i++) {
        if ((type_bits & (1u << i)) && (mem_props.memoryTypes[i].propertyFlags & flags) == flags)
            return i;
    }
    return 0;
}

static void libretro_vk_create_presentation_resources() {
    auto &vkp = libretro.vk_presentation;
    const auto *vulkan = vkp.vulkan;
    if (!vulkan)
        return;

    VkDevice device = vulkan->device;
    VkPhysicalDevice gpu = vulkan->gpu;
    const uint32_t w = vkp.width;
    const uint32_t h = vkp.height;

    uint32_t mask = vulkan->get_sync_index_mask(vulkan->handle);
    vkp.num_images = 0;
    for (uint32_t i = 0; i < 32; i++)
        if (mask & (1u << i))
            vkp.num_images = i + 1;
    if (vkp.num_images > LIBRETRO_MAX_SWAPCHAIN)
        vkp.num_images = LIBRETRO_MAX_SWAPCHAIN;
    if (vkp.num_images == 0)
        vkp.num_images = 3;

    lr_log(RETRO_LOG_INFO, "Creating %u presentation images (%ux%u)\n", vkp.num_images, w, h);
    for (uint32_t i = 0; i < vkp.num_images; i++) {
        VkImageCreateInfo img_info = { VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO };
        img_info.imageType = VK_IMAGE_TYPE_2D;
        img_info.format = VK_FORMAT_R8G8B8A8_UNORM;
        img_info.flags = VK_IMAGE_CREATE_MUTABLE_FORMAT_BIT;
        img_info.extent = { w, h, 1 };
        img_info.mipLevels = 1;
        img_info.arrayLayers = 1;
        img_info.samples = VK_SAMPLE_COUNT_1_BIT;
        img_info.tiling = VK_IMAGE_TILING_OPTIMAL;
        img_info.usage = VK_IMAGE_USAGE_SAMPLED_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT | VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;
        img_info.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;

        vkfn.CreateImage(device, &img_info, nullptr, &vkp.vk_images[i]);

        VkMemoryRequirements mem_reqs;
        vkfn.GetImageMemoryRequirements(device, vkp.vk_images[i], &mem_reqs);

        VkMemoryAllocateInfo alloc_info = { VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO };
        alloc_info.allocationSize = mem_reqs.size;
        alloc_info.memoryTypeIndex = libretro_vk_find_memory_type(gpu, mem_reqs.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
        vkfn.AllocateMemory(device, &alloc_info, nullptr, &vkp.vk_memory[i]);
        vkfn.BindImageMemory(device, vkp.vk_images[i], vkp.vk_memory[i], 0);

        VkImageViewCreateInfo view_info = { VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO };
        view_info.image = vkp.vk_images[i];
        view_info.viewType = VK_IMAGE_VIEW_TYPE_2D;
        view_info.format = VK_FORMAT_R8G8B8A8_UNORM;
        view_info.subresourceRange.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
        view_info.subresourceRange.levelCount = 1;
        view_info.subresourceRange.layerCount = 1;
        view_info.components = { VK_COMPONENT_SWIZZLE_R, VK_COMPONENT_SWIZZLE_G, VK_COMPONENT_SWIZZLE_B, VK_COMPONENT_SWIZZLE_A };

        vkfn.CreateImageView(device, &view_info, nullptr, &vkp.vk_views[i]);

        vkp.images[i].image_view = vkp.vk_views[i];
        vkp.images[i].image_layout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        vkp.images[i].create_info = view_info;
    }

    VkCommandPoolCreateInfo pool_info = { VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO };
    pool_info.queueFamilyIndex = vulkan->queue_index;
    pool_info.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
    vkfn.CreateCommandPool(device, &pool_info, nullptr, &vkp.cmd_pool);

    VkCommandBufferAllocateInfo cmd_alloc = { VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO };
    cmd_alloc.commandPool = vkp.cmd_pool;
    cmd_alloc.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY;
    cmd_alloc.commandBufferCount = vkp.num_images;
    vkfn.AllocateCommandBuffers(device, &cmd_alloc, vkp.cmd_buffers);

    VkFenceCreateInfo fence_info = { VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
    for (uint32_t i = 0; i < vkp.num_images; i++) {
        vkfn.CreateFence(device, &fence_info, nullptr, &vkp.fences[i]);
        vkp.fence_pending[i] = false;
    }

}

static void libretro_vk_destroy_presentation_resources() {
    auto &vkp = libretro.vk_presentation;
    const auto *vulkan = vkp.vulkan;
    if (!vulkan || !vulkan->device)
        return;

    VkDevice device = vulkan->device;
    vkfn.DeviceWaitIdle(device);

    for (uint32_t i = 0; i < vkp.num_images; i++) {
        if (vkp.fences[i])
            vkfn.DestroyFence(device, vkp.fences[i], nullptr);
        vkp.fences[i] = VK_NULL_HANDLE;
        vkp.fence_pending[i] = false;
    }

    if (vkp.cmd_pool) {
        vkfn.FreeCommandBuffers(device, vkp.cmd_pool, vkp.num_images, vkp.cmd_buffers);
        vkfn.DestroyCommandPool(device, vkp.cmd_pool, nullptr);
        vkp.cmd_pool = VK_NULL_HANDLE;
    }

    for (uint32_t i = 0; i < vkp.num_images; i++) {
        if (vkp.vk_views[i]) vkfn.DestroyImageView(device, vkp.vk_views[i], nullptr);
        if (vkp.vk_images[i]) vkfn.DestroyImage(device, vkp.vk_images[i], nullptr);
        if (vkp.vk_memory[i]) vkfn.FreeMemory(device, vkp.vk_memory[i], nullptr);
        vkp.vk_views[i] = VK_NULL_HANDLE;
        vkp.vk_images[i] = VK_NULL_HANDLE;
        vkp.vk_memory[i] = VK_NULL_HANDLE;
    }
    vkp.num_images = 0;

}

// What the renderer asks of the window it draws to (renderer/frame_host.h).
// The core has none: frames go to RetroArch through the core's own
// presentation (retro_run), so there is no display handle and no swapchain.
// For OpenGL the frontend's context is current on the thread RetroArch calls
// the core on, and its functions come from the frontend.
// The on-screen keyboard's visibility, which the Android app's Java side
// implements (android/jni/ime.cpp, not in this repository) and the IME and
// common dialog modules call on Android. The core has no keyboard of its own
// to show: RetroArch's input reaches the guest's IME as key presses.
namespace ime {
void set_keyboard_active(bool) {}
} // namespace ime

class LibretroFrameHost final : public renderer::FrameHost {
public:
    renderer::DisplayHandle handle() const override {
        return std::monostate{};
    }

    int drawable_width() const override {
        return 960;
    }

    int drawable_height() const override {
        return 544;
    }

    std::vector<std::string> font_dirs() const override {
        return {};
    }

    void *get_proc_address(const char *name) const override {
        return libretro.hw_render.get_proc_address ? reinterpret_cast<void *>(libretro.hw_render.get_proc_address(name)) : nullptr;
    }

    // RetroArch owns the vsync; nothing for the core to turn on or off
    bool set_vsync(bool) override {
        return true;
    }
    unsigned int default_fbo() const override {
        return libretro.hw_render.get_current_framebuffer ? static_cast<unsigned int>(libretro.hw_render.get_current_framebuffer()) : 0;
    }

    bool make_current() override {
        return true;
    }
};

static renderer::FrameHost &libretro_frame_host() {
    static LibretroFrameHost host;
    return host;
}

// Upstream's apply_renderer_config, which also adds the trophy notification's
// unlock callback each time. Upstream calls it once per title, the core at
// every context reset, so the one added before is dropped first: otherwise a
// trophy earned after RetroArch reset the context was shown once per reset.
static void apply_renderer_config(EmuEnvState &emuenv) {
    emuenv.np.trophy_state.clear_trophy_unlock_callbacks();
    app::apply_renderer_config(emuenv);
}

// The renderer made ready for the emulator: upstream's late_init and app
// start (the renderer just made, or the load progress' one handed over)
static void attach_renderer(EmuEnvState &emuenv) {
    emuenv.renderer->late_init(emuenv.cfg, emuenv.io.app_path, emuenv.mem);
    notify_memory_mapping(emuenv);
    // Resolution multiplier, filters and the rest, as upstream's
    // app start applies them: without it res_multiplier stayed
    // unset and the first render target was zero-sized
    apply_renderer_config(emuenv);
    if (!emuenv.io.title_id.empty()) {
        emuenv.renderer->set_app(emuenv.io.title_id.c_str(), emuenv.self_name.c_str());
        // The shader cache is the title's; its hash list says which renderer
        // features its shaders were built for, and reading it drops a cache
        // built for others. Upstream reads it when it starts a title (the
        // precompile, which the core does not run); without it the core took
        // shaders built without memory mapping into pipelines with it.
        renderer::get_shaders_cache_hashs(*emuenv.renderer);
    }
}

static void context_reset_vulkan() {
    lr_trace("context_reset_vulkan.enter", "renderer_ready=%d emuenv=%d", libretro.renderer_ready ? 1 : 0, libretro.emuenv ? 1 : 0);

    const struct retro_hw_render_interface_vulkan *vulkan = nullptr;
    if (!libretro.environ_cb(RETRO_ENVIRONMENT_GET_HW_RENDER_INTERFACE, (void **)&vulkan) || !vulkan) {
        lr_log(RETRO_LOG_ERROR, "Failed to get Vulkan HW render interface!\n");
        lr_trace("context_reset_vulkan.error", "RETRO_ENVIRONMENT_GET_HW_RENDER_INTERFACE failed");
        return;
    }

    if (vulkan->interface_type != RETRO_HW_RENDER_INTERFACE_VULKAN) {
        lr_log(RETRO_LOG_ERROR, "HW render interface is not Vulkan (got %u)!\n", vulkan->interface_type);
        lr_trace("context_reset_vulkan.error", "interface_type=%u", vulkan->interface_type);
        return;
    }

    lr_trace("context_reset_vulkan.interface",
        "instance=%p device=%p gpu=%p queue=%p queue_index=%u handle=%p",
        vulkan->instance,
        vulkan->device,
        vulkan->gpu,
        vulkan->queue,
        vulkan->queue_index,
        vulkan->handle);

    libretro.vk_presentation.vulkan = vulkan;
    libretro_vk_load_functions(vulkan);
    if (!libretro_vk_validate_functions()) {
        lr_trace("context_reset_vulkan.error", "required Vulkan functions missing");
        return;
    }

    LibretroVulkanHandles handles;
    handles.instance = vulkan->instance;
    handles.gpu = vulkan->gpu;
    handles.device = vulkan->device;
    handles.queue = vulkan->queue;
    handles.queue_family_index = vulkan->queue_index;
    handles.get_instance_proc_addr = vulkan->get_instance_proc_addr;
    handles.get_device_proc_addr = vulkan->get_device_proc_addr;
    set_libretro_vulkan_handles(handles);

    if (libretro.emuenv) {
        EmuEnvState &emuenv = *libretro.emuenv;
        if (!emuenv.renderer) {
            if (!renderer::init(libretro_frame_host(), emuenv.renderer, renderer::Backend::Vulkan, emuenv.cfg, *libretro.root_paths)) {
                lr_log(RETRO_LOG_ERROR, "Failed to create Vulkan renderer!\n");
                return;
            }
            set_libretro_queue_lock(emuenv.renderer.get(), vulkan->handle,
                vulkan->lock_queue, vulkan->unlock_queue);
            attach_renderer(emuenv);
        }
    } else if (load_job_active() && libretro.cfg && libretro.root_paths && !s_boot_renderer) {
        // the content is still prepared: a renderer for the load progress
        if (renderer::init(libretro_frame_host(), s_boot_renderer, renderer::Backend::Vulkan, *libretro.cfg, *libretro.root_paths)) {
            set_libretro_queue_lock(s_boot_renderer.get(), vulkan->handle, vulkan->lock_queue, vulkan->unlock_queue);
            s_boot_overlays = std::make_unique<overlay::display_manager>();
            s_boot_renderer->overlay_manager = s_boot_overlays.get();
            lr_log(RETRO_LOG_INFO, "Vulkan renderer made for the load progress\n");
        } else {
            lr_log(RETRO_LOG_WARN, "No renderer for the load progress: RetroArch's message shows it\n");
            s_boot_renderer.reset();
        }
    }

    libretro_vk_create_presentation_resources();
    libretro.renderer_ready = true;
    lr_log(RETRO_LOG_INFO, "Vulkan context reset complete\n");
}

static void context_reset_opengl() {
    lr_trace("context_reset_opengl.enter", "starting");
    
    auto get_proc = libretro.hw_render.get_proc_address;
    if (!get_proc) {
        lr_log(RETRO_LOG_ERROR, "No get_proc_address callback from frontend!\n");
        lr_trace("context_reset_opengl.error", "no get_proc_address");
        return;
    }
    lr_trace("context_reset_opengl.have_get_proc", "get_proc=%p", (void*)get_proc);

    lr_trace("context_reset_opengl.loading_glad", "calling gladLoadGLLoader");
    if (!gladLoadGLLoader((GLADloadproc)get_proc)) {
        lr_log(RETRO_LOG_ERROR, "Failed to load OpenGL functions via glad!\n");
        lr_trace("context_reset_opengl.error", "gladLoadGLLoader failed");
        return;
    }
    lr_trace("context_reset_opengl.glad_loaded", "OpenGL functions loaded successfully");

    // Log OpenGL version and renderer info for Mesa debugging
    const char* version = (const char*)glGetString(GL_VERSION);
    const char* vendor = (const char*)glGetString(GL_VENDOR);
    const char* renderer = (const char*)glGetString(GL_RENDERER);
    lr_log(RETRO_LOG_INFO, "OpenGL - Version: %s, Vendor: %s, Renderer: %s\n", 
        version ? version : "NULL", 
        vendor ? vendor : "NULL", 
        renderer ? renderer : "NULL");
    lr_trace("context_reset_opengl.gl_info", "version=%s vendor=%s renderer=%s",
        version ? version : "NULL",
        vendor ? vendor : "NULL", 
        renderer ? renderer : "NULL");

    // Check for Mesa specifically
    bool is_mesa = (vendor && strstr(vendor, "Mesa") != nullptr) ||
                   (renderer && strstr(renderer, "Mesa") != nullptr);
    lr_trace("context_reset_opengl.mesa_check", "is_mesa=%d", is_mesa ? 1 : 0);

    if (libretro.emuenv) {
        EmuEnvState &emuenv = *libretro.emuenv;
        if (!emuenv.renderer) {
            lr_trace("context_reset_opengl.creating_renderer", "backend=OpenGL");
            if (!renderer::init(libretro_frame_host(), emuenv.renderer, renderer::Backend::OpenGL, emuenv.cfg, *libretro.root_paths)) {
                lr_log(RETRO_LOG_ERROR, "Failed to create OpenGL renderer!\n");
                lr_trace("context_reset_opengl.error", "renderer::init failed");
                return;
            }
            lr_trace("context_reset_opengl.renderer_created", "success");
            
            lr_trace("context_reset_opengl.late_init", "calling renderer late_init");
            emuenv.renderer->late_init(emuenv.cfg, emuenv.io.app_path, emuenv.mem);
            apply_renderer_config(emuenv);
            lr_trace("context_reset_opengl.late_init_complete", "success");
            
            if (!emuenv.io.title_id.empty()) {
                lr_trace("context_reset_opengl.set_app", "title_id=%s", emuenv.io.title_id.c_str());
                emuenv.renderer->set_app(emuenv.io.title_id.c_str(), emuenv.self_name.c_str());
                // The shader cache is the title's; its hash list says which renderer
                // features its shaders were built for, and reading it drops a cache
                // built for others. Upstream reads it when it starts a title (the
                // precompile, which the core does not run); without it the core took
                // shaders built without memory mapping into pipelines with it.
                renderer::get_shaders_cache_hashs(*emuenv.renderer);
            }
        } else {
            lr_trace("context_reset_opengl.renderer_exists", "skipping creation");
        }
    } else {
        lr_trace("context_reset_opengl.error", "emuenv is null");
        return;
    }

    lr_trace("context_reset_opengl.creating_screen_texture", "size=960x544");
    if (libretro.gl_screen_texture == 0) {
        glGenTextures(1, &libretro.gl_screen_texture);
        glBindTexture(GL_TEXTURE_2D, libretro.gl_screen_texture);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, 960, 544, 0, GL_RGBA, GL_UNSIGNED_BYTE, nullptr);
        glBindTexture(GL_TEXTURE_2D, 0);
        lr_trace("context_reset_opengl.screen_texture_created", "texture_id=%u", libretro.gl_screen_texture);
    } else {
        lr_trace("context_reset_opengl.screen_texture_exists", "texture_id=%u", libretro.gl_screen_texture);
    }

    libretro.renderer_ready = true;
    lr_log(RETRO_LOG_INFO, "OpenGL context reset complete\n");
    lr_trace("context_reset_opengl.complete", "success renderer_ready=1");
}

static void libretro_copy_frame_for_presentation(renderer::vulkan::VKState &vk_state, vk::Image surface,
    vk::Format surface_format, const void *pixels, uint32_t pitch, uint32_t ox, uint32_t oy, uint32_t w, uint32_t h);

// counts failed frames and asks the frontend to restart once the device is gone
static void note_presentation_failure(const char *what);

// The game's start image (sce_sys/pic0.png), as upstream's
// prepare_game_launch_overlay sets it up: the render thread shows it until the
// game's first frame. Vulkan only, the only renderer the core draws Vita3K's
// overlays with.
static void show_start_image(EmuEnvState &emuenv) {
    auto *vk_state = dynamic_cast<renderer::vulkan::VKState *>(emuenv.renderer.get());
    if (!vk_state || !vk_state->overlay_manager)
        return;
    vfs::FileBuffer png;
    if (!vfs::read_app_file(png, emuenv.vita_fs_path, emuenv.io.app_path, "sce_sys/pic0.png"))
        return;
    auto image = std::make_unique<overlay::image_info>(png);
    if (!image->get_data())
        return;
    auto start = vk_state->overlay_manager->create<overlay::shader_precompile_progress>();
    start->set_background_image(std::move(image));
    start->set_background_only();
}

static void context_reset_finalize() {
    lr_trace("context_reset_finalize.enter",
        "app_started=%d pending_main_module_id=%d active_context=%d renderer_ready=%d",
        libretro.app_started ? 1 : 0,
        libretro.pending_main_module_id,
        static_cast<int>(libretro.active_context),
        libretro.renderer_ready ? 1 : 0);

    lr_trace("context_reset_finalize.check_conditions",
        "emuenv=%d app_started=%d pending_main_module_id=%d",
        libretro.emuenv ? 1 : 0,
        libretro.app_started ? 1 : 0,
        libretro.pending_main_module_id);

    if (libretro.emuenv && !libretro.app_started && libretro.pending_main_module_id >= 0) {
        EmuEnvState &emuenv = *libretro.emuenv;
        lr_log(RETRO_LOG_INFO,
            "context_reset_finalize: starting app (pending_main_module_id=%d)\n",
            libretro.pending_main_module_id);
        
        lr_trace("context_reset_finalize.before_libretro_run_app", "calling libretro_run_app");
        ExitCode run_err = libretro_run_app(emuenv, libretro.pending_main_module_id);
        lr_trace("context_reset_finalize.after_libretro_run_app", "run_err=%d", static_cast<int>(run_err));
        
        if (run_err != Success) {
            lr_log(RETRO_LOG_ERROR, "Failed to start game (error %d)!\n", (int)run_err);
            lr_trace("context_reset_finalize.app_start_failed", "error=%d", static_cast<int>(run_err));
        } else {
            libretro.app_started = true;
            s_start_options = start_only_options(*libretro.cfg);
            s_start_values = start_only_values();
            libretro.pending_main_module_id = -1;
            show_start_image(emuenv);
            lr_log(RETRO_LOG_INFO, "context_reset_finalize: app start complete\n");
            lr_trace("context_reset_finalize.app_start_success");
        }
    } else {
        lr_trace("context_reset_finalize.skip_app_start", "conditions not met");
    }

    lr_trace("context_reset_finalize.before_render_thread", "active_context=%d renderer=%p render_thread=%p",
        static_cast<int>(libretro.active_context),
        libretro.emuenv && libretro.emuenv->renderer ? static_cast<void*>(libretro.emuenv->renderer.get()) : nullptr,
        static_cast<void*>(libretro.render_thread.get()));

    if (libretro.active_context == RETRO_HW_CONTEXT_VULKAN
        && libretro.emuenv && libretro.emuenv->renderer && !libretro.render_thread) {
        lr_trace("context_reset_finalize.starting_render_thread");
        libretro.render_thread_running = true;
        libretro.render_thread = std::make_unique<std::thread>([]() {
            EmuEnvState &emuenv = *libretro.emuenv;
            // the start image, shown at once and kept until the game's first
            // frame, as upstream's render_loop does
            if (auto *vk_state = dynamic_cast<renderer::vulkan::VKState *>(emuenv.renderer.get());
                vk_state && vk_state->overlay_manager && vk_state->overlay_manager->get<overlay::shader_precompile_progress>()) {
                const auto w = static_cast<uint32_t>(DEFAULT_RES_WIDTH * vk_state->res_multiplier);
                const auto h = static_cast<uint32_t>(DEFAULT_RES_HEIGHT * vk_state->res_multiplier);
                libretro_copy_frame_for_presentation(*vk_state, nullptr, vk::Format::eUndefined, nullptr, 0, 0, 0, w, h);
            }
            while (libretro.render_thread_running.load()) {
                if (!emuenv.renderer)
                    break;
                /* A Vulkan or VMA failure in one frame used to unwind out of
                   this thread, where nobody catches it: std::terminate and the
                   whole process as 0xC0000409 (the VEH sees 0xE06D7363). The
                   message is what we need; the crash is not. */
                try {
                emuenv.renderer->should_display = false;
                renderer::process_batches(*emuenv.renderer, emuenv.renderer->features, emuenv.mem, emuenv.cfg);

                // An overlay asking to be drawn again (a dialog's animation,
                // its next state) ends process_batches like a frame to show
                // does, and upstream's loop presents after either. Left set,
                // the request ended every later call at once: this loop spun,
                // cleared should_display each time round, and nothing was
                // shown any more - a dialog froze halfway into its fade
                // (lim2222).
                const bool overlay_flip = emuenv.renderer->async_flip_requested.exchange(false, std::memory_order_relaxed);
                if (emuenv.renderer->should_display || overlay_flip) {
                    DisplayFrameInfo frame;
                    {
                        std::lock_guard<std::mutex> guard(emuenv.display.display_info_mutex);
                        frame = emuenv.display.next_rendered_frame;
                    }

                    auto *vk_state = dynamic_cast<renderer::vulkan::VKState *>(emuenv.renderer.get());
                    if (vk_state && frame.base) {
                        if (vk_state->overlay_manager && vk_state->overlay_manager->get<overlay::shader_precompile_progress>())
                            vk_state->overlay_manager->remove<overlay::shader_precompile_progress>();
                        renderer::vulkan::Viewport viewport;
                        viewport.width = static_cast<uint32_t>(frame.image_size.x * vk_state->res_multiplier);
                        viewport.height = static_cast<uint32_t>(frame.image_size.y * vk_state->res_multiplier);

                        vk::Image surface_image;
                        vk::Format surface_format = vk::Format::eUndefined;
                        vk::ImageView surface_view = vk_state->surface_cache.sourcing_color_surface_for_presentation(
                            frame.base, frame.pitch, viewport, &surface_image, &surface_format);

                        if (surface_view && surface_image && viewport.width && viewport.height)
                            libretro_copy_frame_for_presentation(*vk_state, surface_image, surface_format, nullptr, 0,
                                viewport.offset_x, viewport.offset_y, viewport.width, viewport.height);
                        else if (!surface_view && frame.image_size.x > 0 && frame.image_size.y > 0 && frame.pitch >= static_cast<uint32_t>(frame.image_size.x))
                            // a frame no surface was rendered into (the game
                            // wrote it with the CPU, as some do for their
                            // first screen): from memory, as upstream's
                            // render_frame does
                            libretro_copy_frame_for_presentation(*vk_state, nullptr, vk::Format::eUndefined,
                                frame.base.get(emuenv.mem), frame.pitch, 0, 0,
                                static_cast<uint32_t>(frame.image_size.x), static_cast<uint32_t>(frame.image_size.y));
                    }
                }
                } catch (const std::exception &e) {
                    // a lost device lands here every frame; note_ asks for a
                    // restart once it has seen a few of them
                    note_presentation_failure(e.what());
                    std::this_thread::sleep_for(std::chrono::milliseconds(4));
                } catch (...) {
                    note_presentation_failure("render thread: unknown exception");
                    std::this_thread::sleep_for(std::chrono::milliseconds(4));
                }
            }
        });
    }
    
    lr_trace("context_reset_finalize.complete", "finished");
}

static void context_reset() {
    lr_log(RETRO_LOG_INFO, "context_reset: active_context=%d\n", (int)libretro.active_context);

    if (libretro.active_context == RETRO_HW_CONTEXT_VULKAN) {
        context_reset_vulkan();
    } else if (libretro.active_context == RETRO_HW_CONTEXT_OPENGL_CORE
            || libretro.active_context == RETRO_HW_CONTEXT_OPENGL) {
        context_reset_opengl();
    } else {
        lr_log(RETRO_LOG_ERROR, "context_reset: unknown active_context %d\n", (int)libretro.active_context);
        return;
    }

    if (libretro.renderer_ready)
        context_reset_finalize();
}

static void context_destroy() {
    libretro.renderer_ready = false;

    stop_render_thread();
    drop_boot_renderer();

    if (libretro.active_context == RETRO_HW_CONTEXT_VULKAN) {
        libretro_vk_destroy_presentation_resources();
        libretro.vk_presentation.vulkan = nullptr;
    } else if (libretro.active_context == RETRO_HW_CONTEXT_OPENGL_CORE
            || libretro.active_context == RETRO_HW_CONTEXT_OPENGL) {
        if (libretro.gl_screen_texture) {
            glDeleteTextures(1, &libretro.gl_screen_texture);
            libretro.gl_screen_texture = 0;
        }
        if (libretro.gl_memory_texture) {
            glDeleteTextures(1, &libretro.gl_memory_texture);
            libretro.gl_memory_texture = 0;
        }
        if (libretro.gl_read_fbo) {
            glDeleteFramebuffers(1, &libretro.gl_read_fbo);
            libretro.gl_read_fbo = 0;
        }
    }

    lr_log(RETRO_LOG_INFO, "context_destroy\n");
}

// The frame the core hands RetroArch, in images of the core's own. The game's
// surface is copied into one on the render thread, right where the surface
// cache gives it out - as upstream's render_frame draws from it there - and
// retro_run blits from that copy. Handing over the surface's own VkImage, as
// before, left retro_run blitting from a surface the render thread may have
// destroyed meanwhile, and from the last one handed over on every later
// frame: with memory mapping, which recycles surfaces far more, that ended in
// a lost device. Three images: the one retro_run reads, the newest one
// published to it, and one to write the next frame into.
static struct {
    std::array<vkutil::Image, 3> images;
    vk::CommandPool pool;
    vk::CommandBuffer cmd;
    vk::Fence fence;
    // a frame in memory goes to the image through this
    vkutil::Buffer staging;
    int published = -1; // under rendered_frame_mutex
    int reading = -1; // under rendered_frame_mutex
    // For Vita3K's overlays, drawn over the copy: a pass that keeps what is
    // in the image, and a framebuffer for each image
    vk::RenderPass overlay_pass;
    std::array<vk::Framebuffer, 3> overlay_framebuffers;
} s_present;

// Debug frames (VITA3K_DUMP_SURFACE=<frame index>): the game's surface as
// the game left it, and the image this hands to retro_run, written out side
// by side. Their own buffers on purpose: the presentation's staging buffer
// is reused for CPU frames of any size, which is what crashed the first
// version of this, and these are mapped for the whole dump frame.
static struct {
    vkutil::Buffer surface;
    vkutil::Buffer presented;
} s_dump;

// Render thread: the surface's [offset, offset + size) into a free image of
// s_present (or, without a surface, the RGBA8 frame at pixels, pitch in
// pixels), Vita3K's overlays over it when any is shown (the system dialogs,
// trophy and shader notices: upstream's render_frame draws them over the frame
// in the same place), and that published to retro_run. Without a surface
// (before the game's first frame) the overlays are drawn over black.
static void libretro_copy_frame_for_presentation_impl(renderer::vulkan::VKState &vk_state, vk::Image surface,
    vk::Format surface_format, const void *pixels, uint32_t pitch, uint32_t ox, uint32_t oy, uint32_t w, uint32_t h) {
    lr_log(RETRO_LOG_INFO, "present-src: fmt=%d w=%u h=%u ox=%u oy=%u pixels=%d\n", (int)surface_format, w, h, ox, oy, pixels ? 1 : 0);
    vk_state.update_overlays();
    static int s_frame_count = 0;
    static int s_dump_at = -1;
    static int s_dump_every = 0;
    static int s_dump_count = 1;
    static int s_dumped = 0;
    ++s_frame_count;
    if (s_dump_at < 0) {
        const char *env = std::getenv("VITA3K_DUMP_SURFACE");
        const char *every = std::getenv("VITA3K_DUMP_EVERY");
        const char *count = std::getenv("VITA3K_DUMP_COUNT");
        s_dump_at = env ? std::atoi(env) : 0;
        s_dump_every = every ? std::atoi(every) : 0;
        s_dump_count = count ? std::atoi(count) : 1;
        lr_log(RETRO_LOG_INFO, "dump: VITA3K_DUMP_SURFACE=%d every=%d count=%d present=%d\n", s_dump_at,
            s_dump_every, s_dump_count, std::getenv("VITA3K_DUMP_PRESENT") ? 1 : 0);
    }
    const bool dump_due = s_dump_at > 0 && s_dumped < s_dump_count
        && s_frame_count >= s_dump_at
        && (s_dump_every <= 0 ? s_frame_count == s_dump_at
                              : (s_frame_count - s_dump_at) % s_dump_every == 0);
    const bool dump_surface = dump_due && surface && w > 0 && h > 0 && w <= 4096 && h <= 4096;
    const bool dump_present = dump_surface && std::getenv("VITA3K_DUMP_PRESENT");
    if (dump_surface) {
        const vk::DeviceSize dump_size = static_cast<vk::DeviceSize>(w) * h * 4;
        const auto ensure = [&](vkutil::Buffer &buffer) {
            if (buffer.buffer && buffer.size >= dump_size)
                return;
            // its move assignment does not free the buffer it replaces
            buffer.destroy();
            buffer = vkutil::Buffer(dump_size);
            buffer.init_buffer(vk::BufferUsageFlagBits::eTransferDst, vkutil::vma_mapped_alloc);
        };
        ensure(s_dump.surface);
        if (dump_present)
            ensure(s_dump.presented);
    }
    bool has_overlays = false;
    if (vk_state.overlay_manager) {
        vk_state.overlay_manager->lock_shared();
        has_overlays = vk_state.overlay_manager->has_visible();
        vk_state.overlay_manager->unlock_shared();
    }

    if (!s_present.pool) {
        s_present.pool = vk_state.device.createCommandPool({ .flags = vk::CommandPoolCreateFlagBits::eResetCommandBuffer,
            .queueFamilyIndex = vk_state.general_family_index });
        s_present.cmd = vk_state.device.allocateCommandBuffers({ .commandPool = s_present.pool,
            .level = vk::CommandBufferLevel::ePrimary, .commandBufferCount = 1 })[0];
        s_present.fence = vk_state.device.createFence({});
    }

    int target = 0;
    {
        std::lock_guard<std::mutex> lock(libretro.rendered_frame_mutex);
        while (target == s_present.published || target == s_present.reading)
            target++;
    }
    vkutil::Image &image = s_present.images[target];
    if (!image.image || image.width != w || image.height != h) {
        // free, so retro_run's last read of it has been submitted; waiting for
        // the device covers it having run
        if (image.image)
            vk_state.device.waitIdle();
        if (s_present.overlay_framebuffers[target]) {
            vk_state.device.destroyFramebuffer(s_present.overlay_framebuffers[target]);
            s_present.overlay_framebuffers[target] = nullptr;
        }
        image = vkutil::Image(w, h, vk::Format::eR8G8B8A8Unorm);
        image.init_image(vk::ImageUsageFlagBits::eTransferSrc | vk::ImageUsageFlagBits::eTransferDst | vk::ImageUsageFlagBits::eColorAttachment);
    }

    if (has_overlays && !s_present.overlay_pass) {
        const vk::AttachmentDescription attachment{
            .format = vk::Format::eR8G8B8A8Unorm,
            .samples = vk::SampleCountFlagBits::e1,
            .loadOp = vk::AttachmentLoadOp::eLoad,
            .storeOp = vk::AttachmentStoreOp::eStore,
            .stencilLoadOp = vk::AttachmentLoadOp::eDontCare,
            .stencilStoreOp = vk::AttachmentStoreOp::eDontCare,
            .initialLayout = vk::ImageLayout::eGeneral,
            .finalLayout = vk::ImageLayout::eGeneral,
        };
        const vk::AttachmentReference color_ref{ .attachment = 0, .layout = vk::ImageLayout::eGeneral };
        vk::SubpassDescription subpass{ .pipelineBindPoint = vk::PipelineBindPoint::eGraphics };
        subpass.setColorAttachments(color_ref);
        vk::RenderPassCreateInfo pass_info{};
        pass_info.setAttachments(attachment);
        pass_info.setSubpasses(subpass);
        s_present.overlay_pass = vk_state.device.createRenderPass(pass_info);
    }
    if (has_overlays && !s_present.overlay_framebuffers[target]) {
        vk::FramebufferCreateInfo fb_info{
            .renderPass = s_present.overlay_pass,
            .width = w,
            .height = h,
            .layers = 1,
        };
        fb_info.setAttachments(image.view);
        s_present.overlay_framebuffers[target] = vk_state.device.createFramebuffer(fb_info);
    }

    vk::CommandBuffer cmd = s_present.cmd;
    cmd.reset();
    cmd.begin({ .flags = vk::CommandBufferUsageFlagBits::eOneTimeSubmit });
    const vk::ImageSubresourceRange range{ vk::ImageAspectFlagBits::eColor, 0, 1, 0, 1 };
    // the target, after any earlier read of it on the queue; the surface,
    // after the game's rendering into it
    const std::array<vk::ImageMemoryBarrier, 2> before_all{
        vk::ImageMemoryBarrier{ .srcAccessMask = vk::AccessFlagBits::eTransferRead, .dstAccessMask = vk::AccessFlagBits::eTransferWrite,
            .oldLayout = vk::ImageLayout::eUndefined, .newLayout = vk::ImageLayout::eGeneral,
            .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
            .image = image.image, .subresourceRange = range },
        vk::ImageMemoryBarrier{ .srcAccessMask = vk::AccessFlagBits::eColorAttachmentWrite | vk::AccessFlagBits::eTransferWrite | vk::AccessFlagBits::eShaderWrite,
            .dstAccessMask = vk::AccessFlagBits::eTransferRead,
            .oldLayout = vk::ImageLayout::eGeneral, .newLayout = vk::ImageLayout::eGeneral,
            .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
            .image = surface, .subresourceRange = range }
    };
    const vk::ArrayProxy<const vk::ImageMemoryBarrier> before = surface
        ? vk::ArrayProxy<const vk::ImageMemoryBarrier>(before_all)
        : vk::ArrayProxy<const vk::ImageMemoryBarrier>(before_all[0]);
    cmd.pipelineBarrier(vk::PipelineStageFlagBits::eAllCommands, vk::PipelineStageFlagBits::eTransfer, {}, {}, {}, before);
    if (dump_surface) {
        const vk::BufferImageCopy dump_region{
            .bufferOffset = 0, .bufferRowLength = 0, .bufferImageHeight = 0,
            .imageSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
            .imageOffset = { static_cast<int32_t>(ox), static_cast<int32_t>(oy), 0 },
            .imageExtent = { w, h, 1 },
        };
        cmd.copyImageToBuffer(surface, vk::ImageLayout::eGeneral, s_dump.surface.buffer, dump_region);
    }
    if (surface && surface_format == vk::Format::eR8G8B8A8Srgb) {
        // a game drawing with gamma correction has an sRGB surface. Upstream
        // shows it through a UNORM view, its bytes as they are; a blit would
        // turn them to linear on the way, and the picture came out darker
        // than upstream's (Shoegzer)
        vk::ImageCopy region{
            .srcSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
            .srcOffset = { static_cast<int32_t>(ox), static_cast<int32_t>(oy), 0 },
            .dstSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
            .dstOffset = { 0, 0, 0 },
            .extent = { w, h, 1 },
        };
        cmd.copyImage(surface, vk::ImageLayout::eGeneral, image.image, vk::ImageLayout::eGeneral, region);
    } else if (surface) {
        // a blit, not a copy: the surface may be in another format than RGBA8
        vk::ImageBlit region{
            .srcSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
            .dstSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
        };
        region.srcOffsets[0] = vk::Offset3D{ static_cast<int32_t>(ox), static_cast<int32_t>(oy), 0 };
        region.srcOffsets[1] = vk::Offset3D{ static_cast<int32_t>(ox + w), static_cast<int32_t>(oy + h), 1 };
        region.dstOffsets[0] = vk::Offset3D{ 0, 0, 0 };
        region.dstOffsets[1] = vk::Offset3D{ static_cast<int32_t>(w), static_cast<int32_t>(h), 1 };
        cmd.blitImage(surface, vk::ImageLayout::eGeneral, image.image, vk::ImageLayout::eGeneral, region, vk::Filter::eNearest);
    } else if (pixels) {
        const vk::DeviceSize size = static_cast<vk::DeviceSize>(pitch) * h * 4;
        if (s_present.staging.size < size) {
            // its move assignment does not free the buffer it replaces
            s_present.staging.destroy();
            s_present.staging = vkutil::Buffer(size);
            s_present.staging.init_buffer(vk::BufferUsageFlagBits::eTransferSrc, vkutil::vma_mapped_alloc);
        }
        memcpy(s_present.staging.mapped_data, pixels, size);
        const vk::BufferImageCopy region{
            .bufferOffset = 0,
            .bufferRowLength = pitch,
            .bufferImageHeight = h,
            .imageSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
            .imageOffset = { 0, 0, 0 },
            .imageExtent = { w, h, 1 },
        };
        cmd.copyBufferToImage(s_present.staging.buffer, image.image, vk::ImageLayout::eGeneral, region);
    } else {
        const vk::ClearColorValue black{ std::array<float, 4>{ 0.0f, 0.0f, 0.0f, 1.0f } };
        cmd.clearColorImage(image.image, vk::ImageLayout::eGeneral, black, range);
    }
    if (has_overlays) {
        // their textures and vertices first: uploads cannot be recorded
        // inside the pass
        vk_state.overlay_renderer.prepare(cmd, *vk_state.overlay_manager, static_cast<float>(w), static_cast<float>(h), target);

        const vk::ImageMemoryBarrier to_draw{ .srcAccessMask = vk::AccessFlagBits::eTransferWrite,
            .dstAccessMask = vk::AccessFlagBits::eColorAttachmentRead | vk::AccessFlagBits::eColorAttachmentWrite,
            .oldLayout = vk::ImageLayout::eGeneral, .newLayout = vk::ImageLayout::eGeneral,
            .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
            .image = image.image, .subresourceRange = range };
        cmd.pipelineBarrier(vk::PipelineStageFlagBits::eTransfer, vk::PipelineStageFlagBits::eColorAttachmentOutput, {}, {}, {}, to_draw);

        const vk::RenderPassBeginInfo pass_begin{
            .renderPass = s_present.overlay_pass,
            .framebuffer = s_present.overlay_framebuffers[target],
            .renderArea = { { 0, 0 }, { w, h } },
        };
        cmd.beginRenderPass(pass_begin, vk::SubpassContents::eInline);
        vk_state.overlay_renderer.render(cmd, s_present.overlay_pass, vk::Extent2D{ w, h },
            0.0f, 0.0f, static_cast<float>(w), static_cast<float>(h));
        cmd.endRenderPass();
    }
    const vk::ImageMemoryBarrier after{ .srcAccessMask = has_overlays ? vk::AccessFlagBits::eColorAttachmentWrite : vk::AccessFlagBits::eTransferWrite,
        .dstAccessMask = vk::AccessFlagBits::eTransferRead,
        .oldLayout = vk::ImageLayout::eGeneral, .newLayout = vk::ImageLayout::eGeneral,
        .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .image = image.image, .subresourceRange = range };
    cmd.pipelineBarrier(has_overlays ? vk::PipelineStageFlagBits::eColorAttachmentOutput : vk::PipelineStageFlagBits::eTransfer,
        vk::PipelineStageFlagBits::eTransfer, {}, {}, {}, after);
    if (dump_present) {
        const vk::BufferImageCopy present_region{
            .bufferOffset = 0, .bufferRowLength = 0, .bufferImageHeight = 0,
            .imageSubresource = { vk::ImageAspectFlagBits::eColor, 0, 0, 1 },
            .imageOffset = { 0, 0, 0 },
            .imageExtent = { w, h, 1 },
        };
        cmd.copyImageToBuffer(image.image, vk::ImageLayout::eGeneral, s_dump.presented.buffer, present_region);
    }
    cmd.end();

    vk::SubmitInfo submit{};
    submit.setCommandBuffers(cmd);
    vk_state.locked_queue_submit(vk_state.general_queue, submit, s_present.fence);
    // the copy is done before the surface may change again, and before the
    // command buffer is recorded anew
    (void)vk_state.device.waitForFences(s_present.fence, VK_TRUE, std::numeric_limits<uint64_t>::max());
    vk_state.device.resetFences(s_present.fence);
    if (dump_surface) {
        try {
            const vk::DeviceSize bytes = static_cast<vk::DeviceSize>(w) * h * 4;
            const auto write_out = [&](vkutil::Buffer &buffer, const char *what) {
                const vma::AllocationInfo info = vk_state.allocator.getAllocationInfo(buffer.allocation);
                const vk::MappedMemoryRange mapped{ .memory = info.deviceMemory, .offset = info.offset,
                    .size = VK_WHOLE_SIZE };
                vk_state.device.invalidateMappedMemoryRanges(mapped);
                const std::string path = std::string(what) + "_dump_" + std::to_string(s_frame_count) + ".raw";
                std::ofstream out(path, std::ios::binary);
                out.write(static_cast<const char *>(buffer.mapped_data), static_cast<std::streamsize>(bytes));
            };
            write_out(s_dump.surface, "surface");
            if (dump_present)
                write_out(s_dump.presented, "present");
            // the whole frame's colours, and what its alpha is: an alpha of 0
            // or 1 all over would make a compositing bug show as a white veil
            const auto stats = [&](const void *data, const char *what) {
                const auto *px = static_cast<const uint8_t *>(data);
                std::array<int, 4> lo{ 255, 255, 255, 255 }, hi{ 0, 0, 0, 0 };
                std::array<int64_t, 4> sum{ 0, 0, 0, 0 };
                int64_t zero_alpha = 0, opaque = 0;
                const int64_t pixels = static_cast<int64_t>(w) * h;
                for (int64_t i = 0; i < pixels; ++i) {
                    for (int c = 0; c < 4; ++c) {
                        const int v = px[i * 4 + c];
                        lo[c] = std::min(lo[c], v);
                        hi[c] = std::max(hi[c], v);
                        sum[c] += v;
                    }
                    zero_alpha += px[i * 4 + 3] == 0;
                    opaque += px[i * 4 + 3] == 255;
                }
                lr_log(RETRO_LOG_INFO, "dump: %s frame=%d r=%d..%d/%lld g=%d..%d/%lld b=%d..%d/%lld a=%d..%d/%lld zero_a=%lld opaque=%lld\n",
                    what, s_frame_count, lo[0], hi[0], (long long)(sum[0] / pixels), lo[1], hi[1], (long long)(sum[1] / pixels),
                    lo[2], hi[2], (long long)(sum[2] / pixels), lo[3], hi[3], (long long)(sum[3] / pixels),
                    (long long)zero_alpha, (long long)opaque);
                for (int k = 0; k < 4; ++k) {
                    const int64_t at = (static_cast<int64_t>(h) * (k + 1) / 5) * w + (w * (k + 1) / 5);
                    const auto *p = px + at * 4;
                    lr_log(RETRO_LOG_INFO, "dump: %s frame=%d [%d,%d]=(%u,%u,%u,%u)\n", what, s_frame_count,
                        static_cast<int>(at % w), static_cast<int>(at / w), p[0], p[1], p[2], p[3]);
                }
            };
            stats(s_dump.surface.mapped_data, "surface");
            if (dump_present)
                stats(s_dump.presented.mapped_data, "present");
            std::ofstream meta("surface_dump.txt", std::ios::app);
            meta << w << " " << h << " fmt=" << static_cast<int>(surface_format) << " ox=" << ox << " oy=" << oy
                 << " frame=" << s_frame_count << "\n";
            ++s_dumped;
        } catch (...) {
        }
    }

    std::lock_guard<std::mutex> lock(libretro.rendered_frame_mutex);
    s_present.published = target;
    libretro.vk_surface_image = static_cast<VkImage>(image.image);
    libretro.vk_surface_width = w;
    libretro.vk_surface_height = h;
    libretro.vk_surface_offset_x = 0;
    libretro.vk_surface_offset_y = 0;
    libretro.has_new_frame = true;
}

// A lost device (a driver error, a GPU fault) makes every later Vulkan call
// fail, so the render thread can only spin and the picture freezes. Three
// failed frames in a row are worth a restart request: the frontend then saves
// and reopens the content, on OpenGL.
static std::atomic<int> s_presentation_failures{ 0 };
static std::atomic<bool> s_shutdown_requested{ false };

static void note_presentation_failure(const char *what) {
    static std::atomic<int> logged{ 0 };
    if (logged++ < 16)
        lr_log(RETRO_LOG_ERROR, "present: %s\n", what);
    if (++s_presentation_failures < 3 || s_shutdown_requested.exchange(true))
        return;
    lr_log(RETRO_LOG_ERROR, "present: the device is gone after %d failed frames, asking the frontend to restart\n",
        s_presentation_failures.load());
    // what the GPU tripped on, from VK_EXT_device_fault (fault type, address, shader PC)
    libretro_log_device_fault();
    if (libretro.environ_cb)
        libretro.environ_cb(RETRO_ENVIRONMENT_SHUTDOWN, nullptr);
}

// One frame's presentation. Its work happens on the render thread, where a
// Vulkan/VMA failure would otherwise reach nobody and end the process as
// 0xC0000409 (the VEH in this file saw an uncaught 0xE06D7363 there); the
// message is worth keeping, the crash is not.
static void libretro_copy_frame_for_presentation(renderer::vulkan::VKState &vk_state, vk::Image surface,
    vk::Format surface_format, const void *pixels, uint32_t pitch, uint32_t ox, uint32_t oy, uint32_t w, uint32_t h) {
    try {
        // VITA3K_FORCE_SHUTDOWN_AFTER=<seconds>: test hook for the recovery
        // path below (a real device loss cannot be timed on purpose)
        if (const char *force = std::getenv("VITA3K_FORCE_SHUTDOWN_AFTER")) {
            static const auto started = std::chrono::steady_clock::now();
            static const double after = std::atof(force);
            if (after > 0 && std::chrono::duration<double>(std::chrono::steady_clock::now() - started).count() > after
                && s_presentation_failures.load() < 3) {
                note_presentation_failure("forced by VITA3K_FORCE_SHUTDOWN_AFTER");
                return;
            }
        }
        libretro_copy_frame_for_presentation_impl(vk_state, surface, surface_format, pixels, pitch, ox, oy, w, h);
        s_presentation_failures = 0;
    } catch (const std::exception &e) {
        note_presentation_failure(e.what());
    } catch (...) {
        note_presentation_failure("unknown exception in the frame copy");
    }
}

static void libretro_free_presentation_images(renderer::vulkan::VKState *vk_state) {
    if (vk_state)
        vk_state->device.waitIdle();
    {
        std::lock_guard<std::mutex> lock(libretro.rendered_frame_mutex);
        libretro.vk_surface_image = VK_NULL_HANDLE;
        libretro.has_new_frame = false;
        s_present.published = s_present.reading = -1;
    }
    for (auto &framebuffer : s_present.overlay_framebuffers) {
        if (vk_state && framebuffer)
            vk_state->device.destroyFramebuffer(framebuffer);
        framebuffer = nullptr;
    }
    if (vk_state && s_present.overlay_pass)
        vk_state->device.destroyRenderPass(s_present.overlay_pass);
    s_present.overlay_pass = nullptr;
    for (auto &image : s_present.images)
        image = vkutil::Image();
    s_present.staging.destroy();
    s_present.staging = vkutil::Buffer();
    s_dump.surface.destroy();
    s_dump.surface = vkutil::Buffer();
    s_dump.presented.destroy();
    s_dump.presented = vkutil::Buffer();
    if (vk_state && s_present.pool) {
        vk_state->device.destroyFence(s_present.fence);
        vk_state->device.destroyCommandPool(s_present.pool);
    }
    s_present.pool = nullptr;
    s_present.cmd = nullptr;
    s_present.fence = nullptr;
}

// The load progress' renderer given up (the content closed, or the context
// lost, while it was prepared): its images first, then the renderer
static void drop_boot_renderer() {
    s_load_overlay.reset();
    if (s_boot_renderer) {
        auto *vk_state = dynamic_cast<renderer::vulkan::VKState *>(s_boot_renderer.get());
        libretro_free_presentation_images(vk_state);
        s_boot_renderer->cleanup();
        s_boot_renderer.reset();
    }
    s_boot_overlays.reset();
}

static void stop_render_thread() {
    if (!libretro.render_thread)
        return;

    lr_log(RETRO_LOG_INFO,
        "Stopping libretro render thread: running=%d, joinable=%d\n",
        libretro.render_thread_running.load() ? 1 : 0,
        libretro.render_thread->joinable() ? 1 : 0);

    libretro.render_thread_running = false;
    if (libretro.render_thread->joinable())
        libretro.render_thread->join();

    libretro.render_thread.reset();
    if (libretro.emuenv && libretro.emuenv->renderer)
        libretro_free_presentation_images(dynamic_cast<renderer::vulkan::VKState *>(libretro.emuenv->renderer.get()));
    lr_log(RETRO_LOG_INFO, "Libretro render thread stopped\n");
}

// The renderer as upstream's shutdown leaves it (shutdown_app_runtime, and
// AppSession for a renderer without a runtime): cleaned up - which stops and
// joins the pipeline compiler threads, among the rest - before it is freed.
// Freed without that, the threads were still joinable and std::thread's
// destructor ended RetroArch at close (sco).
static void release_renderer(EmuEnvState &emuenv) {
    if (!emuenv.renderer)
        return;
    emuenv.renderer->cleanup();
    emuenv.renderer.reset();
}

static void request_guest_shutdown(EmuEnvState &emuenv, const char *reason) {
    const char *shutdown_reason = reason ? reason : "unknown";

    std::size_t guest_thread_count_before = 0;
    {
        std::lock_guard<std::mutex> lock(emuenv.kernel.mutex);
        guest_thread_count_before = emuenv.kernel.threads.size();
    }

    lr_log(RETRO_LOG_INFO,
        "Guest shutdown begin (%s): app_started=%d renderer=%d display_abort=%d guest_threads=%zu\n",
        shutdown_reason,
        libretro.app_started ? 1 : 0,
        emuenv.renderer ? 1 : 0,
        emuenv.display.abort.load() ? 1 : 0,
        guest_thread_count_before);

    if (emuenv.renderer) {
        lr_log(RETRO_LOG_INFO, "Guest shutdown (%s): renderer preclose_action begin\n", shutdown_reason);
        emuenv.renderer->preclose_action();
        lr_log(RETRO_LOG_INFO, "Guest shutdown (%s): renderer preclose_action complete\n", shutdown_reason);
    } else {
        lr_log(RETRO_LOG_INFO, "Guest shutdown (%s): renderer already null before preclose\n", shutdown_reason);
    }

    // A guest audio thread waiting for room in its port leaves only when the
    // ports are stopped, which upstream's shutdown_app_runtime does first too
    emuenv.audio.stop_all_ports();

    // GXM stopped before the guest threads, in upstream's order
    // (shutdown_app_runtime: gxm::shutdown, then process_exit): it wakes the
    // display thread and everything waiting on GXM sync objects
    if (emuenv.renderer) {
        emuenv.renderer->should_display = true;
        gxm::shutdown(emuenv);
    } else {
        emuenv.display.abort = true;
        emuenv.gxm.display_queue.abort();
    }

    emuenv.kernel.exit_delete_all_threads();
    lr_log(RETRO_LOG_INFO, "Guest shutdown (%s): exit_delete_all_threads issued\n", shutdown_reason);

    if (!emuenv.kernel.wait_for_all_threads_exit(5000)) {
        lr_log(RETRO_LOG_WARN,
            "Guest shutdown (%s): timed out waiting for guest thread drain\n",
            shutdown_reason);
        
        // Force-terminate remaining threads
        std::size_t forced_count = 0;
        {
            std::lock_guard<std::mutex> lock(emuenv.kernel.mutex);
            for (auto &[id, thread] : emuenv.kernel.threads) {
                lr_log(RETRO_LOG_WARN, "Guest shutdown (%s): force-terminating stuck thread '%s' (id=%d)\n",
                    shutdown_reason, thread->name.c_str(), id);
                thread->exit_delete(false);
                forced_count++;
            }
        }
        lr_log(RETRO_LOG_WARN, "Guest shutdown (%s): force-terminated %zu stuck threads\n",
            shutdown_reason, forced_count);
        
        // Give them a final chance to exit
        emuenv.kernel.wait_for_all_threads_exit(1000);
    } else {
        lr_log(RETRO_LOG_INFO,
            "Guest shutdown (%s): guest threads drained\n",
            shutdown_reason);
    }

    std::size_t guest_thread_count_after = 0;
    {
        std::lock_guard<std::mutex> lock(emuenv.kernel.mutex);
        guest_thread_count_after = emuenv.kernel.threads.size();
    }
    lr_log(RETRO_LOG_INFO,
        "Guest shutdown (%s): guest thread count after wait=%zu\n",
        shutdown_reason,
        guest_thread_count_after);

    // GXM's display thread joined, as GxmState::deinit does at the end of
    // upstream's shutdown_app_runtime: only aborted, it was still joinable
    // when EmuEnvState was freed and std::thread's destructor ended RetroArch
    // at close (sco, tombstone_13)
    if (emuenv.gxm.display_host_thread.joinable())
        emuenv.gxm.display_host_thread.join();
    lr_log(RETRO_LOG_INFO, "Guest shutdown (%s): gxm display thread joined\n", shutdown_reason);

    {
        std::lock_guard<std::mutex> lock(libretro.rendered_frame_mutex);
        libretro.vk_surface_image = VK_NULL_HANDLE;
        libretro.vk_surface_width = 0;
        libretro.vk_surface_height = 0;
        libretro.vk_surface_offset_x = 0;
        libretro.vk_surface_offset_y = 0;
        libretro.has_new_frame = false;
    }
    lr_log(RETRO_LOG_INFO, "Guest shutdown (%s): cached presented frame cleared\n", shutdown_reason);
}

// The content prepared for a run: the game's entries in Content declared, and
// its PKG installed or mounted as Run Mode and those entries say
static GameInstallResult open_content() {
    const fs::path pref_path = fs_utils::utf8_to_path(libretro.vita_dir);
    remove_dead_runs(pref_path);
    // A game loaded before may have left its own options declared
    options_us.definitions = option_defs_us;
    s_kept_content_options.clear();
    s_kept_account_options.clear();
    s_kept_module_options.clear();
    s_kept_network_options.clear();
    s_kept_trophy_options.clear();
    s_trophy_entries.clear();
    set_content_options_handler(declare_content_options);
    s_holes_supported = lazy_pkg::holes_supported(pref_path / "ux0");
    if (!s_holes_supported) {
        lr_log(RETRO_LOG_INFO, "Run Mode: %s has no sparse files, games are installed\n", (pref_path / "ux0").string().c_str());
        declare_content_options({});
        // A Persistent Cache from when the folder was on a file system with them
        // (copied over since) has no use any more (sco8487); what a run without
        // installing left is gone already (remove_dead_runs)
        std::error_code ec;
        if (fs::exists(pref_path / "cache" / "pkg", ec)) {
            fs::remove_all(pref_path / "cache" / "pkg", ec);
            lr_log(RETRO_LOG_INFO, "Run Mode: Persistent Cache removed\n");
        }
    }
    const std::string pkg_mode_name = s_holes_supported ? get_core_option_value("vita3k_pkg_mode", "run") : "install";
    lazy_pkg::set_cache_root(pkg_mode_name == "cache" ? pref_path / "cache" / "pkg" : fs::path());
    set_content_option_accessors(
        [](const std::string &key) { return std::string(get_core_option_value(key.c_str(), "")); },
        [](const std::string &key, const std::string &value) {
            if (!libretro.environ_cb)
                return;
            retro_variable set{};
            set.key = key.c_str();
            set.value = value.c_str();
            libretro.environ_cb(RETRO_ENVIRONMENT_SET_VARIABLE, &set);
        });
    set_account_option_callbacks(declare_account_options,
        [](const std::string &key) { return std::string(get_core_option_value(key.c_str(), "")); },
        [](const std::string &key, const std::string &value) {
            if (!libretro.environ_cb)
                return;
            retro_variable set{};
            set.key = key.c_str();
            set.value = value.c_str();
            libretro.environ_cb(RETRO_ENVIRONMENT_SET_VARIABLE, &set);
        });
    // the game's title and details in the System Language
    const int sys_lang = std::clamp(parse_int_option(get_core_option_value("vita3k_sys_lang", "1"), SCE_SYSTEM_PARAM_LANG_ENGLISH_US), 0, static_cast<int>(SCE_SYSTEM_PARAM_LANG_TURKISH));
    finish_pending_removals(pref_path);
    begin_install_steps();
    const GameInstallResult result = ensure_game_installed(fs_utils::utf8_to_path(libretro.game_path), pref_path, sys_lang, pkg_mode_name == "run" || pkg_mode_name == "cache");
    if (result.success)
        // an update or DLC loaded on its own has its kind added to the name
        record_started_title(pref_path, result.title_id, result.category.find("gd") != std::string::npos ? result.title : std::string(),
            lazy_pkg::mounted() ? (lazy_pkg::has_cache_root() ? "cache" : "run") : "install");

    // An installed game's update stays in ux0/patch/<title>, never merged into
    // the game's folder: its files are read in place of the game's here, where
    // a file of the update exists. A game run from its PKG has the update laid
    // over it by lazy_pkg instead.
    vfs::host_path_hook = nullptr;
    vfs::host_dir_hook = nullptr;
    const fs::path app = (pref_path / "ux0" / "app" / result.title_id).lexically_normal();
    const fs::path patch = (pref_path / "ux0" / "patch" / result.title_id).lexically_normal();
    if (result.success && !lazy_pkg::mounted() && fs::is_directory(patch)) {
        // The path below the game's folder, or empty for one outside it
        const auto inside_game = [app](const fs::path &host) {
            fs::path relative = host.lexically_normal().lexically_relative(app);
            if (!relative.empty() && relative.filename() == ".")
                relative = relative.parent_path();
            return (relative.empty() || *relative.begin() == "..") ? fs::path() : relative;
        };
        // A file the update has is read from it; so is a folder only it has
        vfs::host_path_hook = [inside_game, patch](const fs::path &host) -> fs::path {
            const fs::path relative = inside_game(host);
            if (relative.empty())
                return host;
            const fs::path over = patch / relative;
            std::error_code ec;
            if (fs::is_regular_file(over, ec) || (fs::is_directory(over, ec) && !fs::exists(host, ec)))
                return over;
            return host;
        };
        // A folder of the game lists what only the update has after its own
        vfs::host_dir_hook = [inside_game, app, patch](const fs::path &dir) {
            std::vector<std::string> names;
            const fs::path relative = inside_game(dir);
            if (relative.empty() && dir.lexically_normal() != app && dir.lexically_normal() != app / ".")
                return names;
            std::error_code ec;
            for (fs::directory_iterator it(patch / relative, ec), end; !ec && it != end; it.increment(ec)) {
                if (!fs::exists(app / relative / it->path().filename(), ec))
                    names.push_back(it->path().filename().string());
            }
            return names;
        };
        lr_log(RETRO_LOG_INFO, "The update in %s is laid over the installed game\n", patch.generic_string().c_str());
    }
    // what was to install is installed: the rest of the start is preparing
    // again (sco8487)
    lr_load_progress(lr_text("msg_preparing_title"));
    return result;
}

// The other end of open_content, once the guest has stopped: a game run
// without installing is laid out no more (its marker goes with it), and what
// was turned off in Content is deleted
static void close_content() {
    vfs::host_path_hook = nullptr;
    vfs::host_dir_hook = nullptr;
    if (lazy_pkg::mounted()) {
        lazy_pkg::unmount();
        std::error_code ec;
        fs::remove(fs_utils::utf8_to_path(libretro.vita_dir) / "ux0" / "libretro_pkg" / ("lazy_" + libretro.installed_title_id), ec);
    }
    content_closed();
    enforce_storage_limit(fs_utils::utf8_to_path(libretro.vita_dir), libretro.installed_title_id);
}

// The emulator goes, its memory with it; that memory's fault handler (mem.cpp)
// goes first, as RetroArch's process (and any later crash in it) outlives the game
static void drop_emuenv() {
    if (libretro.emuenv)
        unregister_access_violation_handler();
    libretro.emuenv.reset();
}

static bool perform_core_reset() {
    lr_log(RETRO_LOG_INFO,
        "perform_core_reset: begin (game_loaded=%d, emuenv=%d, cfg=%d, root=%d, context=%d)\n",
        libretro.game_loaded ? 1 : 0,
        libretro.emuenv ? 1 : 0,
        libretro.cfg ? 1 : 0,
        libretro.root_paths ? 1 : 0,
        static_cast<int>(libretro.active_context));

    if (!libretro.game_loaded || !libretro.emuenv || !libretro.cfg || !libretro.root_paths) {
        lr_log(RETRO_LOG_WARN, "perform_core_reset: prerequisites missing, skipping reset\n");
        return false;
    }

    stop_render_thread();
    request_guest_shutdown(*libretro.emuenv, "retro_reset");
    // A reset is a close and a load: the renderer goes the same way
    release_renderer(*libretro.emuenv);
    context_destroy();

    drop_emuenv();
    libretro.renderer_ready = false;
    libretro.app_started = false;
    libretro.pending_main_module_id = -1;

    // The content goes the same way too, so that what was chosen in Content
    // is applied and nothing of the run before is kept: closed and prepared
    // again on the preparation's thread (so that what the close removes shows
    // in the load progress, sco8487), after which the rest of the load runs as
    // at a load (finish_load)
    libretro.game_loaded = false;
    start_load_job(true);
    // RetroArch's context stays: the renderer for the load progress is made
    // now, as context_reset makes it at a load
    if (libretro.active_context == RETRO_HW_CONTEXT_VULKAN)
        context_reset();

    lr_log(RETRO_LOG_INFO, "perform_core_reset: the content is prepared again while RetroArch runs\n");
    return true;
}

static const VkApplicationInfo *libretro_vk_get_application_info() {
    static const VkApplicationInfo info = {
        VK_STRUCTURE_TYPE_APPLICATION_INFO,
        nullptr,
        "Vita3K",
        0,
        "Vita3K",
        0,
        VK_MAKE_API_VERSION(0, 1, 1, 0),
    };
    return &info;
}

// RetroArch's device made by the core, with what memory mapping and the
// renderer's optional paths need (VK_KHR_buffer_device_address and the rest).
// A device RetroArch makes itself has none of them, and memory mapping on it
// called a null vkGetBufferDeviceAddress.
static bool libretro_vk_create_device(struct retro_vulkan_context *context, VkInstance instance, VkPhysicalDevice gpu,
    VkSurfaceKHR surface, PFN_vkGetInstanceProcAddr get_instance_proc_addr,
    const char **required_device_extensions, unsigned num_required_device_extensions,
    const char **required_device_layers, unsigned num_required_device_layers,
    const VkPhysicalDeviceFeatures *required_features) {
    LibretroVulkanDevice made;
    if (!libretro_create_vulkan_device(made, instance, gpu, surface, get_instance_proc_addr,
            required_device_extensions, num_required_device_extensions, required_features))
        return false;
    context->gpu = made.gpu;
    context->device = made.device;
    context->queue = made.queue;
    context->queue_family_index = made.queue_family_index;
    context->presentation_queue = made.queue;
    context->presentation_queue_family_index = made.queue_family_index;
    return true;
}

static bool try_set_hw_vulkan() {
    memset(&libretro.hw_render, 0, sizeof(libretro.hw_render));
    libretro.hw_render.context_type = RETRO_HW_CONTEXT_VULKAN;
    libretro.hw_render.version_major = VK_MAKE_API_VERSION(0, 1, 1, 0);
    libretro.hw_render.version_minor = 0;
    libretro.hw_render.context_reset = context_reset;
    libretro.hw_render.context_destroy = context_destroy;
    libretro.hw_render.cache_context = true;
    libretro.hw_render.bottom_left_origin = false;

    if (!libretro.environ_cb(RETRO_ENVIRONMENT_SET_HW_RENDER, &libretro.hw_render)) {
        lr_log(RETRO_LOG_WARN, "Frontend rejected Vulkan HW context\n");
        return false;
    }

    static const struct retro_hw_render_context_negotiation_interface_vulkan negotiation = {
        RETRO_HW_RENDER_CONTEXT_NEGOTIATION_INTERFACE_VULKAN,
        RETRO_HW_RENDER_CONTEXT_NEGOTIATION_INTERFACE_VULKAN_VERSION,
        libretro_vk_get_application_info,
        libretro_vk_create_device,
        nullptr,
    };
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_HW_RENDER_CONTEXT_NEGOTIATION_INTERFACE, (void *)&negotiation);

    libretro.active_context = RETRO_HW_CONTEXT_VULKAN;
    return true;
}

static bool try_set_hw_opengl() {
    lr_trace("try_set_hw_opengl.enter", "requesting OpenGL Core 4.4");
    
    memset(&libretro.hw_render, 0, sizeof(libretro.hw_render));
    libretro.hw_render.context_type = RETRO_HW_CONTEXT_OPENGL_CORE;
    libretro.hw_render.version_major = 4;
    libretro.hw_render.version_minor = 4;
    libretro.hw_render.context_reset = context_reset;
    libretro.hw_render.context_destroy = context_destroy;
    libretro.hw_render.cache_context = true;
    libretro.hw_render.bottom_left_origin = true;
    libretro.hw_render.depth = false;
    libretro.hw_render.stencil = false;

    lr_trace("try_set_hw_opengl.setting_hw_render", "calling RETRO_ENVIRONMENT_SET_HW_RENDER");
    if (!libretro.environ_cb(RETRO_ENVIRONMENT_SET_HW_RENDER, &libretro.hw_render)) {
        lr_log(RETRO_LOG_WARN, "Frontend rejected OpenGL Core 4.4 HW context\n");
        lr_trace("try_set_hw_opengl.rejected", "OpenGL Core 4.4 rejected by frontend");
        return false;
    }

    libretro.active_context = RETRO_HW_CONTEXT_OPENGL_CORE;
    lr_trace("try_set_hw_opengl.success", "OpenGL Core 4.4 context accepted");
    return true;
}

// macOS has no OpenGL 4.4, so this build has no OpenGL renderer to offer
// there (upstream offers Vulkan only on macOS too)
#ifdef __APPLE__
static constexpr bool k_opengl_available = false;
#else
static constexpr bool k_opengl_available = true;
#endif

// The context the core runs on: the renderer Backend Renderer names, or with
// Automatic the one of RetroArch's video driver. When RetroArch cannot give that
// one (its driver is another and it may not switch drivers for a core), the
// other is taken with a notice saying so; with neither, the load fails with a
// message saying what to set, before the core has set anything up (#2, i30817)
static bool libretro_init_hw_render() {
    const char *backend_option = get_core_option_value("vita3k_backend_renderer", "auto");
    const bool force_opengl = k_opengl_available && strcmp(backend_option, "OpenGL") == 0;
    const bool force_vulkan = strcmp(backend_option, "Vulkan") == 0;

    bool want_opengl = force_opengl;
    if (!force_opengl && !force_vulkan) {
        unsigned preferred = RETRO_HW_CONTEXT_NONE;
        if (!libretro.environ_cb(RETRO_ENVIRONMENT_GET_PREFERRED_HW_RENDER, &preferred))
            preferred = RETRO_HW_CONTEXT_VULKAN;
        want_opengl = k_opengl_available
            && (preferred == RETRO_HW_CONTEXT_OPENGL_CORE
                || preferred == RETRO_HW_CONTEXT_OPENGL
                || preferred == RETRO_HW_CONTEXT_OPENGLES2
                || preferred == RETRO_HW_CONTEXT_OPENGLES3
                || preferred == RETRO_HW_CONTEXT_OPENGLES_VERSION);
    }

    if (want_opengl ? try_set_hw_opengl() : try_set_hw_vulkan())
        return true;

    const char *wanted = want_opengl ? "OpenGL" : "Vulkan";
    if (want_opengl ? try_set_hw_vulkan() : (k_opengl_available && try_set_hw_opengl())) {
        const std::string msg = lr_textf((force_opengl || force_vulkan) ? "msg_backend_option_unavailable" : "msg_video_driver_unavailable",
            wanted, want_opengl ? "Vulkan" : "OpenGL");
        lr_log(RETRO_LOG_WARN, "%s\n", msg.c_str());
        lr_message(msg);
        return true;
    }

    const std::string msg = k_opengl_available
        ? std::string(lr_text("msg_no_vulkan_or_opengl"))
        : std::string(lr_text("msg_no_vulkan"));
    lr_log(RETRO_LOG_ERROR, "%s\n", msg.c_str());
    lr_message(msg);
    return false;
}

// ─── The content's preparation, on a thread of its own ─────────────────────
//
// The firmware's install, the content's install and what a Run Mode change
// deletes and lays out take from seconds to minutes. Done inside
// retro_load_game, RetroArch showed nothing until they were over, a message
// only after them, and could not close the content meanwhile (sco8487). They
// run on a thread instead (start_load_job): retro_load_game returns at once,
// retro_run shows what is being done (a card drawn with Vita3K's overlays on
// Vulkan, RetroArch's progress message otherwise), and
// once the thread is done the rest of the load (the emulator, the game's
// modules, the renderer) runs in retro_run, as a reset does. Closing the
// content meanwhile stops a PKG install between files; anything else is left
// to finish first. What a stop leaves is safe either way: an install or a
// deletion cut short is redone at the next start (install notes, trash).
//
// That code calls the frontend (options, messages) as it did inside
// retro_load_game. The frontend takes those calls on its own thread only, so
// on the preparation's thread they are handed to retro_run, which makes them
// and gives back the answer (job_environ); every other thread calls the
// frontend as before.
static retro_environment_t s_frontend_environ = nullptr;
static thread_local bool t_load_job = false;

static struct {
    std::thread thread;
    bool active = false; // started, and the rest of the load not run yet
    std::atomic<bool> done{ false };
    std::atomic<bool> cancel{ false };
    // a firmware package loaded as content: installed, no game to start
    bool firmware_content = false;
    // a reset: the content closed first, on the thread too, so that what that
    // removes (Remove Content, Run Mode changes) shows in the progress
    bool close_first = false;
    GameInstallResult result;
    // one call to the frontend handed over at a time
    std::mutex mutex;
    std::condition_variable cv;
    bool asked = false, answered = false, answer = false;
    unsigned cmd = 0;
    void *data = nullptr;
    // what is being done, under mutex
    std::string what;
    bool progress_changed = false;
} s_job;

static bool RETRO_CALLCONV job_environ(unsigned cmd, void *data) {
    if (!t_load_job)
        return s_frontend_environ(cmd, data);
    std::unique_lock lock(s_job.mutex);
    if (s_job.cancel)
        return false;
    s_job.cmd = cmd;
    s_job.data = data;
    s_job.asked = true;
    s_job.answered = false;
    s_job.cv.wait(lock, [] { return s_job.answered || s_job.cancel.load(); });
    const bool answer = s_job.answered && s_job.answer;
    s_job.asked = s_job.answered = false;
    return answer;
}

// retro_run's side: the call the preparation's thread waits on, made
static void serve_job_environ() {
    std::lock_guard lock(s_job.mutex);
    if (!s_job.asked || s_job.answered)
        return;
    s_job.answer = s_frontend_environ(s_job.cmd, s_job.data);
    s_job.answered = true;
    s_job.cv.notify_all();
}

void lr_load_progress(const std::string &what) {
    if (!t_load_job)
        return;
    std::lock_guard lock(s_job.mutex);
    if (s_job.what == what)
        return;
    s_job.what = what;
    s_job.progress_changed = true;
}

static bool load_job_active() {
    return s_job.active && !s_job.done;
}

bool lr_load_cancelled() {
    return t_load_job && s_job.cancel.load();
}

static bool s_job_active_elsewhere() {
    return s_job.active && !s_job.done && !t_load_job;
}

// The first step's name, set before the thread starts
static void lr_load_progress_main(const std::string &what) {
    std::lock_guard lock(s_job.mutex);
    s_job.what = what;
    s_job.progress_changed = true;
}

// RetroArch's progress message (no load card: OpenGL, or no renderer for it)
static void lr_load_progress_show(const std::string &what) {
    if (what.empty())
        return;
    const std::string text = what + "...";
    unsigned version = 0;
    if (!libretro.environ_cb(RETRO_ENVIRONMENT_GET_MESSAGE_INTERFACE_VERSION, &version) || version < 1) {
        retro_message msg{ text.c_str(), 120 };
        libretro.environ_cb(RETRO_ENVIRONMENT_SET_MESSAGE, &msg);
        return;
    }
    retro_message_ext msg{};
    msg.msg = text.c_str();
    msg.duration = 2000;
    msg.priority = 3;
    msg.level = RETRO_LOG_INFO;
    msg.target = RETRO_MESSAGE_TARGET_OSD;
    msg.type = RETRO_MESSAGE_TYPE_PROGRESS;
    msg.progress = -1;
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_MESSAGE_EXT, &msg);
}

// The preparation given up and its thread joined: the content closed or the
// core unloaded while it ran
static void stop_load_job() {
    if (!s_job.thread.joinable())
        return;
    {
        std::lock_guard lock(s_job.mutex);
        s_job.cancel = true;
        s_job.cv.notify_all();
    }
    lr_log(RETRO_LOG_INFO, "Content closed while it was being prepared: waiting for the current step to end\n");
    s_job.thread.join();
    s_job.active = false;
    // prepared before the stop came: closed as a loaded content is
    // (close_content goes by the title's ID)
    if (s_job.result.success && libretro.installed_title_id.empty())
        libretro.installed_title_id = s_job.result.title_id;
}

RETRO_API void retro_set_environment(retro_environment_t cb) {
    s_frontend_environ = cb;
    libretro.environ_cb = job_environ;

    // Content behind a URI (saf://, the Play Store build) through the
    // frontend's VFS
    lr_vfs_init(cb);

    bool no_game = false;
    cb(RETRO_ENVIRONMENT_SET_SUPPORT_NO_GAME, &no_game);

    bool categories_supported = false;
    libretro_set_core_options(libretro.environ_cb, &categories_supported);
    retro_core_options_update_display_callback update_display{ update_option_display };
    cb(RETRO_ENVIRONMENT_SET_CORE_OPTIONS_UPDATE_DISPLAY_CALLBACK, &update_display);
    libretro_log_init();
}

RETRO_API void retro_set_video_refresh(retro_video_refresh_t cb) {
    libretro.video_cb = cb;
}

RETRO_API void retro_set_audio_sample(retro_audio_sample_t cb) {
    libretro.audio_sample_cb = cb;
}

RETRO_API void retro_set_audio_sample_batch(retro_audio_sample_batch_t cb) {
    libretro.audio_batch_cb = cb;
}

RETRO_API void retro_set_input_poll(retro_input_poll_t cb) {
    libretro.input_poll_cb = cb;
}

RETRO_API void retro_set_input_state(retro_input_state_t cb) {
    libretro.input_state_cb = cb;
}

RETRO_API unsigned retro_api_version(void) {
    return RETRO_API_VERSION;
}

RETRO_API void retro_get_system_info(struct retro_system_info *info) {
    memset(info, 0, sizeof(*info));
    info->library_name = "Vita3K";
    // Upstream Vita3K's version and build number, as its builds are named
    // ("v0.2.1 4123"), and the upstream commit (upstream.version)
    static const std::string version = fmt::format("{} {} {}-ttver1-20261216", app_version, app_number, app_hash);
    info->library_version = version.c_str();
    info->valid_extensions = "vpk|zip|pkg|bin|pup";
    info->need_fullpath = true;
    info->block_extract = true;
}

// The size of the frame handed over follows Internal Resolution Multiplier
// (1920x1088 at 2x), and the frontend has to be told: its integer scaling,
// screenshots and shaders read the size from the geometry, not from the
// frame (the bug NNshi found in cemu with resolution packs).
static unsigned s_reported_width = 0, s_reported_height = 0;

static void report_frame_size(unsigned width, unsigned height) {
    if (width == s_reported_width && height == s_reported_height)
        return;
    s_reported_width = width;
    s_reported_height = height;
    retro_game_geometry geometry{};
    geometry.base_width = width;
    geometry.base_height = height;
    geometry.max_width = 960 * 4;
    geometry.max_height = 544 * 4;
    geometry.aspect_ratio = 960.0f / 544.0f;
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_GEOMETRY, &geometry);
    lr_log(RETRO_LOG_INFO, "output is now %ux%u\n", width, height);
}

RETRO_API void retro_get_system_av_info(struct retro_system_av_info *info) {
    memset(info, 0, sizeof(*info));
    float multiplier = libretro.cfg ? libretro.cfg->current_config.resolution_multiplier : 1.0f;
    if (multiplier < 1.0f || multiplier > 4.0f)
        multiplier = 1.0f;
    info->geometry.base_width = s_reported_width = static_cast<unsigned>(960 * multiplier);
    info->geometry.base_height = s_reported_height = static_cast<unsigned>(544 * multiplier);
    info->geometry.max_width = 960 * 4;
    info->geometry.max_height = 544 * 4;
    info->geometry.aspect_ratio = 960.0f / 544.0f;

    info->timing.fps = 60.0;
    info->timing.sample_rate = 48000.0;
}

#ifndef _WIN32
// The JIT (dynarmic's fault handler) gives the thread that first makes one -
// RetroArch's own - an alternate signal stack, and frees it when the core is
// unloaded without taking it off the thread. The next signal there was then
// delivered onto unmapped memory, and the kernel ended RetroArch with no
// crash report: the second game in the same process (sco8487). The thread's
// own stack is put back when the core closes.
static stack_t frontend_signal_stack;
static bool frontend_signal_stack_saved = false;
#endif

RETRO_API void retro_init(void) {
    /* 询问一次前端麦克风接口：可用性写日志，便于确认 SceAudioIn 的桥接通路 */
    LibretroMic::Available();

#ifndef _WIN32
    frontend_signal_stack_saved = sigaltstack(nullptr, &frontend_signal_stack) == 0;
#endif
    libretro_log_init();
    libretro_logging_init();
    lr_log(RETRO_LOG_INFO, "Vita3K libretro core %s %d (upstream %s), built from commit %s\n",
        app_version, app_number, app_hash, VITA3K_LIBRETRO_COMMIT);

    // SDL looks up the app's name when it makes its first thread, the guest's
    // main thread here. Without a name it asks for the executable's, which on
    // Android is the package name, read through Java: SDL's Java side is not
    // set up in a core, and that read crashed every game at start. A name
    // given as a hint is taken without asking.
    SDL_SetHint(SDL_HINT_APP_NAME, "Vita3K");

    libretro_init_paths();
#ifdef _WIN32
    lr_install_vectored_exception_handler();
    /* 0xC0000409（abort）不经过 VEH，靠 terminate 处理器定位 */
    lr_install_crash_diagnostics();
#endif
    libretro_init_input_descriptors();
    libretro_setup_controller_info();

    lr_trace("retro_init", "system_dir=%s", libretro.system_dir.c_str());

    libretro.initialized = true;
}

RETRO_API void retro_deinit(void) {
    lr_log(RETRO_LOG_INFO, "retro_deinit()\n");
    stop_load_job();
    lr_trace("retro_deinit.enter",
        "initialized=%d game_loaded=%d emuenv=%d app_started=%d",
        libretro.initialized ? 1 : 0,
        libretro.game_loaded ? 1 : 0,
        libretro.emuenv ? 1 : 0,
        libretro.app_started ? 1 : 0);

    if (libretro.emuenv) {
        stop_render_thread();
        request_guest_shutdown(*libretro.emuenv, "retro_deinit");
    }

    drop_emuenv();
    libretro.cfg.reset();
    libretro.root_paths.reset();
    libretro.initialized = false;
    libretro.game_loaded = false;
    libretro.app_started = false;
    libretro.pending_main_module_id = -1;
    libretro.reset_requested = false;

#ifdef _WIN32
    lr_remove_vectored_exception_handler();
#else
    if (frontend_signal_stack_saved) {
        stack_t current;
        if (sigaltstack(nullptr, &current) == 0 && current.ss_sp != frontend_signal_stack.ss_sp) {
            // sigaltstack refuses a stack marked as in use or disabled with
            // a size; only these fields are given back
            stack_t restore = {};
            restore.ss_sp = frontend_signal_stack.ss_sp;
            restore.ss_size = frontend_signal_stack.ss_size;
            restore.ss_flags = frontend_signal_stack.ss_flags & SS_DISABLE;
            if (sigaltstack(&restore, nullptr) != 0)
                lr_log(RETRO_LOG_WARN, "retro_deinit: the thread's signal stack could not be put back\n");
        }
        frontend_signal_stack_saved = false;
    }
#endif
}

static void RETRO_CALLCONV libretro_keyboard_event(bool down, unsigned keycode, uint32_t character, uint16_t modifiers);

// The paths and the configuration, made when the load starts: before the
// content is prepared, so that the renderer for the load progress has them
// (sco8487); finish_load goes on with them. Kept while an emulator uses them.
// The paths pointed at a folder: set on the objects in place, so that a
// renderer made with them keeps them (a move refused on the preparation's
// thread points them back at the folder the data stays in)
static void point_root_and_config(const fs::path &pref_path) {
    Root &root = *libretro.root_paths;
    root.set_vita_fs_path(pref_path);
    root.set_log_path(pref_path / "log");
    root.set_config_path(pref_path / "config");
    root.set_cache_path(pref_path / "cache");
    root.set_shared_path(pref_path);
    root.set_patch_path(pref_path / "patch");

    install_bundled_files(pref_path);
    root.set_static_assets_path(pref_path);

    app::init_paths(root);
    fs::create_directories(pref_path / "ux0" / "app");
    fs::create_directories(pref_path / "ux0" / "data");
    fs::create_directories(pref_path / "ux0" / "user" / "00" / "savedata");
    fs::create_directories(pref_path / "ux0" / "addcont");
    fs::create_directories(pref_path / "ux0" / "patch");
    libretro.cfg->set_vita_fs_path(root.get_vita_fs_path());
}

static void make_root_and_config(const fs::path &pref_path) {
    if (libretro.emuenv)
        return;
    libretro.root_paths = std::make_unique<Root>();
    libretro.cfg = std::make_unique<Config>();
    point_root_and_config(pref_path);
    Config &cfg = *libretro.cfg;
    cfg.backend_renderer = (libretro.active_context == RETRO_HW_CONTEXT_VULKAN) ? "Vulkan" : "OpenGL";
    show_renderer_options();
    cfg.audio_backend = "Libretro";
    cfg.console = false;
    cfg.overwrite_config = false;
    read_core_options();
}

// Storage Location (#6, nanitaro, sco8487): the core's folder in RetroArch's
// system directory or in its download directory (the core assets directory),
// which the user can point anywhere. Not the save directory, which holds
// small files that get uploaded to cloud storage, nor the cache directory,
// which RetroArch empties and users put on RAM drives (#7, i30817).
static std::string storage_dir_for(std::string_view location) {
    if (location == "downloads") {
        const char *downloads = nullptr;
        if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_CORE_ASSETS_DIRECTORY, &downloads) && downloads && *downloads)
            return std::string(downloads) + "/vita3k";
        lr_log(RETRO_LOG_WARN, "Storage Location: RetroArch gave no download directory, the storage stays in %s\n", libretro.system_dir.c_str());
    }
    return libretro.system_dir;
}
// vita3k in RetroArch's save directory: where the user data (accounts, saves,
// trophies, photo album, registry) is kept, and where the other Storage
// Location was before the download directory (#7, i30817)
static std::string save_dir_vita3k() {
    const char *save = nullptr;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_SAVE_DIRECTORY, &save) && save && *save)
        return std::string(save) + "/vita3k";
    return {};
}
static std::string selected_storage_dir() {
    return storage_dir_for(get_core_option_value("vita3k_storage_location", "system"));
}
// The folder the core last used, in system/vita3k whatever the location:
// where a Storage Location change moves the data from at the next start
static fs::path storage_note() {
    return fs_utils::utf8_to_path(libretro.system_dir) / "storage_location.txt";
}

// Storage Location offers the other location only where all the data fits
// (one file system: a rename, always): otherwise that value is left out and
// the description says why (sco8487). Set on the preparation's thread before
// the options are declared again.
static std::string s_storage_info;
// The option's definition in one language's list (the English one, and the
// language RetroArch shows, whose own texts it takes when it has them)
static retro_core_option_v2_definition *storage_location_def(retro_core_option_v2_definition *defs) {
    for (retro_core_option_v2_definition *d = defs; d && d->key; ++d)
        if (!std::strcmp(d->key, "vita3k_storage_location"))
            return d;
    return nullptr;
}

static void offer_storage_locations(const fs::path &system_dir) {
    retro_core_option_v2_definition *def = storage_location_def(option_defs_us);
    const unsigned language = s_text_language;
    retro_core_option_v2_definition *local = language != RETRO_LANGUAGE_ENGLISH && options_intl[language]
        ? storage_location_def(options_intl[language]->definitions)
        : nullptr;
    if (!def)
        return;
    static const retro_core_option_v2_definition original = *def;
    static const retro_core_option_v2_definition original_local = local ? *local : retro_core_option_v2_definition{};
    *def = original;
    if (local)
        *local = original_local;
    const bool in_downloads = libretro.vita_dir != libretro.system_dir;
    const std::string other = storage_dir_for(in_downloads ? "system" : "downloads");
    if (other == libretro.vita_dir || same_file_system(fs_utils::utf8_to_path(libretro.vita_dir), fs_utils::utf8_to_path(other)))
        return;
    // at least what moves to a location without sparse files (whether it has
    // them is known only once the move tries it; a move that does not fit
    // then is refused with a message)
    const std::uint64_t need = storage_usage(fs_utils::utf8_to_path(libretro.vita_dir), system_dir, true);
    if (need <= free_space(fs_utils::utf8_to_path(other)))
        return;
    // only the location in use left in the list, and the description saying
    // why, in both lists
    const char *kept = in_downloads ? "downloads" : "system";
    for (retro_core_option_v2_definition *d : { def, local }) {
        if (!d)
            continue;
        size_t n = 0;
        retro_core_option_value values[RETRO_NUM_CORE_OPTION_VALUES_MAX] = {};
        for (const retro_core_option_value *v = d->values; v->value; ++v)
            if (!std::strcmp(v->value, kept))
                values[n++] = *v;
        std::copy(std::begin(values), std::end(values), d->values);
        d->default_value = kept;
    }
    s_storage_info = lr_textf("msg_storage_no_space_info", lr_text(in_downloads ? "msg_storage_system_dir" : "msg_storage_download_dir"));
    def->info = s_storage_info.c_str();
    if (local)
        local->info = s_storage_info.c_str();
    lr_log(RETRO_LOG_INFO, "Storage Location: %s has not the space for the data (%.1f GB needed), not offered\n", other.c_str(), need / 1e9);
}

// The content prepared on the preparation's thread (see job_environ): at a
// load, and at a reset, which is a close and a load. The Storage Location set
// is taken at both; when it is not the one last used, the data is moved there
// on the thread first, if there is the space for it (sco8487).
static void start_load_job(bool close_first) {
    const std::string from = close_first ? libretro.vita_dir : [] {
        std::string last;
        std::ifstream in(storage_note());
        std::getline(in, last);
        return last;
    }();
    std::string target_dir = selected_storage_dir();
    // a storage still in the save directory, where builds before #7 put the
    // other location, moves to the download directory, and the option, which
    // RetroArch set back to System Directory as it no longer knows the old
    // value, is set to Download Directory
    if (!from.empty() && from == save_dir_vita3k() && from != libretro.system_dir) {
        const std::string downloads = storage_dir_for("downloads");
        if (downloads != libretro.system_dir) {
            target_dir = downloads;
            retro_variable set{ "vita3k_storage_location", "downloads" };
            libretro.environ_cb(RETRO_ENVIRONMENT_SET_VARIABLE, &set);
            lr_log(RETRO_LOG_INFO, "Storage Location: the save directory is no longer one, the data moves to the download directory\n");
        }
    }
    bool move = !from.empty() && from != target_dir;
    // what the user makes (vfs::user_data_paths: the accounts with their saves
    // and trophies, the photo album, the registry) is kept in RetroArch's save
    // directory, which can be synced to cloud storage, in its vita3k folder
    // (#7, i30817); asked for here, on the main thread
    const std::string save_root = save_dir_vita3k();
    if (!close_first)
        libretro.vita_dir = target_dir;
    lr_log(RETRO_LOG_INFO, "Storage: %s%s\n", target_dir.c_str(), move ? (" (data moved from " + from + ")").c_str() : "");
    const fs::path pref_path = fs_utils::utf8_to_path(target_dir);
    const fs::path system_dir = fs_utils::utf8_to_path(libretro.system_dir);
    const fs::path game_path = fs_utils::utf8_to_path(libretro.game_path);
    fs::create_directories(pref_path);

    // A firmware package loaded as content is installed, and there is no game
    // to start: once it is, the content is closed again (finish_load), after
    // the core's own message saying what was installed
    std::string extension = game_path.extension().string();
    std::transform(extension.begin(), extension.end(), extension.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });

    make_root_and_config(pref_path);

    s_job.done = false;
    s_job.cancel = false;
    s_job.firmware_content = extension == ".pup";
    s_job.close_first = close_first;
    s_job.result = {};
    s_job.what.clear();
    s_job.progress_changed = false;
    s_job.active = true;
    lr_load_progress_main(lr_text(s_job.firmware_content ? "msg_preparing_firmware" : "msg_preparing_title"));
    s_job.thread = std::thread([pref_path, system_dir, game_path, target_dir, from, move, save_root]() {
        t_load_job = true;
        try {
            if (s_job.close_first) {
                lr_load_progress(lr_text("msg_closing_title"));
                close_content();
                libretro.installed_title_id.clear();
                libretro.installed_title.clear();
            }
            // the space checked after the close, whose Remove Content removals
            // leave less to move (sco8487); filled meanwhile by something else,
            // nothing is moved and the storage stays where it is
            std::string storage = target_dir;
            bool to_has_holes = true;
            if (move && !same_file_system(fs_utils::utf8_to_path(from), pref_path)) {
                // a location without sparse files (FAT32, exFAT) takes no
                // Persistent Cache: it is left out of the move and the count
                to_has_holes = lazy_pkg::holes_supported(pref_path / "ux0");
                const std::uint64_t need = storage_usage(fs_utils::utf8_to_path(from), system_dir, !to_has_holes);
                if (need > free_space(pref_path)) {
                    const auto dir_text = [&](const std::string &dir) {
                        return lr_text(dir == libretro.system_dir ? "msg_storage_system_dir" : "msg_storage_download_dir");
                    };
                    const std::string msg = lr_textf("msg_storage_no_space_move", dir_text(target_dir), dir_text(from));
                    lr_log(RETRO_LOG_ERROR, "%s (%.1f GB needed)\n", msg.c_str(), need / 1e9);
                    lr_message(msg);
                    storage = from;
                    point_root_and_config(fs_utils::utf8_to_path(from));
                }
            }
            libretro.vita_dir = storage;
            const fs::path storage_path = fs_utils::utf8_to_path(storage);
            // the move, or one cut short going on (its journal in the target)
            if (storage != from && (move || fs::exists(storage_path / "libretro_move.txt")))
                move_storage(move ? fs_utils::utf8_to_path(from) : fs::path(), storage_path, system_dir,
                    lazy_pkg::holes_supported(storage_path / "ux0"));
            {
                std::ofstream note(storage_note(), std::ios::trunc);
                note << libretro.vita_dir << '\n';
            }
            offer_storage_locations(system_dir);
            // There unless the storage itself is still that folder (a
            // Storage Location move to the download directory refused for
            // lack of space): then they stay in it until that move is done.
            // What the storage holds (from builds before, or a standalone
            // Vita3K folder copied in) is moved there at every start.
            if (!save_root.empty() && save_root != storage) {
                vfs::user_data_root = fs_utils::utf8_to_path(save_root);
                if (has_user_data_to_move(storage_path)) {
                    lr_load_progress(lr_text("msg_moving_data"));
                    move_user_data(storage_path, vfs::user_data_root);
                }
            } else {
                vfs::user_data_root.clear();
            }
            if (s_job.firmware_content) {
                install_firmware_content(storage_path, game_path);
            } else {
                // the firmware checked without a step of its own, a file check
                // (sco8487); a part installed shows "Preparing the firmware"
                lr_load_progress(lr_text("msg_preparing_title"));
                if (!check_firmware_installed(storage_path, system_dir)) {
                    lr_log(RETRO_LOG_WARN, "Firmware not found — expect errors\n");
                    lr_trace("retro_load_game.firmware", "firmware not found at %s", system_dir.generic_string().c_str());
                }
                lr_load_progress(lr_text("msg_preparing_title"));
                s_job.result = open_content();
            }
        } catch (const std::exception &e) {
            lr_log(RETRO_LOG_ERROR, "Preparing the content failed: %s\n", e.what());
            s_job.result.success = false;
        }
        s_job.done = true;
    });
}

RETRO_API bool retro_load_game(const struct retro_game_info *game) {
    if (!game || !game->path) {
        lr_log(RETRO_LOG_ERROR, "No game path provided\n");
        return false;
    }

    lr_log(RETRO_LOG_INFO, "retro_load_game: %s\n", game->path);
    {
        unsigned language = RETRO_LANGUAGE_ENGLISH;
        if (!libretro.environ_cb(RETRO_ENVIRONMENT_GET_LANGUAGE, &language))
            language = RETRO_LANGUAGE_ENGLISH;
        lr_text_set_language(language);
    }

    // Keys for the name entry of Rename Active Account
    {
        retro_keyboard_callback keyboard{ libretro_keyboard_event };
        libretro.environ_cb(RETRO_ENVIRONMENT_SET_KEYBOARD_CALLBACK, &keyboard);
    }
    lr_trace("retro_load_game.begin", "path=%s", game->path);
    libretro.game_path = game->path;

    enum retro_pixel_format fmt = RETRO_PIXEL_FORMAT_XRGB8888;
    if (!libretro.environ_cb(RETRO_ENVIRONMENT_SET_PIXEL_FORMAT, &fmt)) {
        lr_log(RETRO_LOG_ERROR, "XRGB8888 pixel format not supported\n");
        return false;
    }

    if (!libretro_init_hw_render()) {
        lr_log(RETRO_LOG_ERROR, "retro_load_game: failed to initialize HW render context\n");
        lr_trace("retro_load_game.error", "libretro_init_hw_render failed");
        return false;
    }
    lr_trace("retro_load_game.hw_context", "active_context=%d", static_cast<int>(libretro.active_context));

    start_load_job();
    lr_log(RETRO_LOG_INFO, "retro_load_game: the content is prepared while RetroArch runs\n");
    return true;
}

// The rest of the load, once the content is prepared: in retro_run, as a
// reset loads the content again there
static bool finish_load() {
    const fs::path pref_path = fs_utils::utf8_to_path(libretro.vita_dir);
    const fs::path game_path = fs_utils::utf8_to_path(libretro.game_path);
    if (s_job.firmware_content)
        return false;
    const GameInstallResult install_result = s_job.result;

    if (!install_result.success) {
        lr_log(RETRO_LOG_ERROR, "Game installation/verification failed.\n");
        lr_trace("retro_load_game.error", "ensure_game_installed failed for %s", game_path.generic_string().c_str());
        return false;
    }

    lr_trace("retro_load_game.install",
        "title_id=%s title=%s",
        install_result.title_id.c_str(),
        install_result.title.c_str());

    libretro.installed_title_id = install_result.title_id;
    libretro.installed_title = install_result.title;

    make_root_and_config(pref_path);
    Root &root = *libretro.root_paths;
    Config &cfg = *libretro.cfg;
    cfg.run_app_path = libretro.installed_title_id;

    declare_module_options(pref_path);
    declare_adhoc_address_option();

    // Prime config from libretro core options before EmuEnv initialization so
    // restart-sensitive settings (CPU/modules/renderer/memory mapping) are
    // used during app::init/app::late_init and module loading.
    read_core_options();
    apply_config_changes();
    request_host_camera();

    libretro.emuenv = std::make_unique<EmuEnvState>();
    EmuEnvState &emuenv = *libretro.emuenv;

    if (!libretro_init_emuenv(emuenv, root)) {
        lr_log(RETRO_LOG_ERROR, "Failed to initialize emulator environment!\n");
        lr_trace("retro_load_game.error", "libretro_init_emuenv failed");
        drop_emuenv();
        return false;
    }

    // Apply live-changeable settings on initialized subsystems.
    apply_config_changes();

    int32_t main_module_id = -1;
    ExitCode load_err = libretro_load_app(main_module_id, emuenv);
    if (load_err != Success) {
        lr_log(RETRO_LOG_ERROR, "Failed to load game (error %d)!\n", (int)load_err);
        lr_trace("retro_load_game.error", "libretro_load_app failed code=%d", static_cast<int>(load_err));
        drop_emuenv();
        return false;
    }

    libretro.pending_main_module_id = main_module_id;
    libretro.app_started = false;
    libretro.reset_requested = false;
    
    libretro.game_loaded = true;

    update_option_display();

    // The renderer and the game's start, as at a reset: RetroArch set the
    // context up when the load returned, before there was an emulator to
    // give it a renderer
    if (s_boot_renderer) {
        // the load progress' renderer becomes the emulator's, with its
        // overlays: it is not made again (sco8487)
        if (s_boot_overlays)
            s_boot_overlays->remove<overlay::libretro_load_progress>();
        s_load_overlay.reset();
        emuenv.overlay_manager = std::move(s_boot_overlays);
        emuenv.renderer = std::move(s_boot_renderer);
        attach_renderer(emuenv);
        if (libretro.renderer_ready)
            context_reset_finalize();
    } else {
        if (libretro.renderer_ready)
            context_destroy();
        context_reset();
    }

    lr_trace("retro_load_game.complete",
        "game_loaded=%d app_started=%d pending_main_module_id=%d",
        libretro.game_loaded ? 1 : 0,
        libretro.app_started ? 1 : 0,
        libretro.pending_main_module_id);

    return true;
}

// retro_run while the content is prepared: the call the thread waits on
// made, what it is doing shown, and the rest of the load run once it is done.
// A load that failed closes the content again, with the message saying why.
static void run_load_job() {
    serve_job_environ();
    if (libretro.input_poll_cb)
        libretro.input_poll_cb();
    std::string what;
    bool changed = false;
    {
        std::lock_guard lock(s_job.mutex);
        changed = s_job.progress_changed;
        s_job.progress_changed = false;
        what = s_job.what;
    }
    auto *boot_vk = dynamic_cast<renderer::vulkan::VKState *>(s_boot_renderer.get());
    if (boot_vk && s_boot_overlays && libretro.renderer_ready) {
        // Vita3K's overlay with the step, drawn over black and handed over as
        // the game's frames are (sco8487)
        if (!s_load_overlay) {
            s_load_overlay = s_boot_overlays->create<overlay::libretro_load_progress>();
            changed = true;
        }
        if (changed)
            s_load_overlay->set_step(what);
        libretro_copy_frame_for_presentation(*boot_vk, nullptr, vk::Format::eUndefined, nullptr, 0, 0, 0,
            DEFAULT_RES_WIDTH, DEFAULT_RES_HEIGHT);
        present_vulkan_frame(0, false);
    } else {
        static unsigned frames_since_shown = 0;
        // shown again now and then, so that it stays up while a step is long
        if (changed || ++frames_since_shown >= 60) {
            frames_since_shown = 0;
            lr_load_progress_show(what);
        }
        // nothing to show yet: the frontend keeps drawing its message over black
        if (libretro.video_cb)
            libretro.video_cb(nullptr, s_reported_width ? s_reported_width : 960, s_reported_height ? s_reported_height : 544, 0);
    }

    if (!s_job.done)
        return;
    s_job.thread.join();
    s_job.active = false;
    serve_job_environ();
    if (!finish_load()) {
        lr_log(RETRO_LOG_INFO, "The content is closed again: %s\n", s_job.firmware_content ? "a firmware package has no game to start" : "it could not be prepared");
        libretro.environ_cb(RETRO_ENVIRONMENT_SHUTDOWN, nullptr);
    }
}

RETRO_API bool retro_load_game_special(unsigned game_type, const struct retro_game_info *info, size_t num_info) {
    (void)game_type;
    (void)info;
    (void)num_info;
    return false;
}

RETRO_API void retro_unload_game(void) {
    lr_log(RETRO_LOG_INFO, "retro_unload_game()\n");
    stop_load_job();
    drop_boot_renderer();
    lr_trace("retro_unload_game.enter", "game_loaded=%d emuenv=%d", libretro.game_loaded ? 1 : 0, libretro.emuenv ? 1 : 0);

    if (libretro.emuenv) {
        stop_render_thread();
        request_guest_shutdown(*libretro.emuenv, "retro_unload_game");
        release_renderer(*libretro.emuenv);
    }

    drop_emuenv();
    close_content();
    libretro.game_loaded = false;
    libretro.app_started = false;
    libretro.pending_main_module_id = -1;
    libretro.reset_requested = false;
    libretro.installed_title_id.clear();
    libretro.installed_title.clear();
}

// Rename Active Account: a name typed inside the core, since a core option
// cannot hold free text, as in the Cemu core (Shoegzer, #1). The name so far is
// shown as the frontend's status line. A pad picks it a character at a time;
// a keyboard types it, through the frontend's keyboard callback. The game gets
// no input while the entry is open.
static struct {
    bool active = false;
    std::string id;
    std::u32string text;
    std::recursive_mutex mutex; // the keyboard callback may come from another thread
    bool accept = false, cancel = false, changed = false;
    bool held[16]{};
    int repeat = 0, shown = 0;
} s_name_entry;

static constexpr size_t NAME_ENTRY_MAX = 16;
static const std::u32string NAME_ENTRY_CHARACTERS = U"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 -_.!?&+";

static std::string utf32_to_utf8(const std::u32string &text) {
    std::string out;
    for (const char32_t c : text) {
        if (c < 0x80)
            out += static_cast<char>(c);
        else if (c < 0x800) {
            out += static_cast<char>(0xC0 | (c >> 6));
            out += static_cast<char>(0x80 | (c & 0x3F));
        } else if (c < 0x10000) {
            out += static_cast<char>(0xE0 | (c >> 12));
            out += static_cast<char>(0x80 | ((c >> 6) & 0x3F));
            out += static_cast<char>(0x80 | (c & 0x3F));
        } else {
            out += static_cast<char>(0xF0 | (c >> 18));
            out += static_cast<char>(0x80 | ((c >> 12) & 0x3F));
            out += static_cast<char>(0x80 | ((c >> 6) & 0x3F));
            out += static_cast<char>(0x80 | (c & 0x3F));
        }
    }
    return out;
}

static std::u32string utf8_to_utf32(const std::string &text) {
    std::u32string out;
    for (size_t i = 0; i < text.size();) {
        const unsigned char c = static_cast<unsigned char>(text[i]);
        const int extra = c < 0x80 ? 0 : c < 0xE0 ? 1 : c < 0xF0 ? 2 : 3;
        char32_t code = extra == 0 ? c : extra == 1 ? (c & 0x1F) : extra == 2 ? (c & 0x0F) : (c & 0x07);
        for (int k = 1; k <= extra && i + k < text.size(); k++)
            code = (code << 6) | (static_cast<unsigned char>(text[i + k]) & 0x3F);
        out += code;
        i += extra + 1;
    }
    return out;
}

// A line that replaces the one before it: the frontend's status message, which
// has one place on screen, where notifications would pile up
static void lr_status(const std::string &text, unsigned duration_ms) {
    unsigned version = 0;
    if (!libretro.environ_cb || !libretro.environ_cb(RETRO_ENVIRONMENT_GET_MESSAGE_INTERFACE_VERSION, &version) || version < 1) {
        lr_message(text, duration_ms * 60 / 1000);
        return;
    }
    retro_message_ext msg{};
    msg.msg = text.c_str();
    msg.duration = duration_ms;
    msg.priority = 3;
    msg.level = RETRO_LOG_INFO;
    msg.target = RETRO_MESSAGE_TARGET_OSD;
    msg.type = RETRO_MESSAGE_TYPE_STATUS;
    msg.progress = -1;
    libretro.environ_cb(RETRO_ENVIRONMENT_SET_MESSAGE_EXT, &msg);
}

static void RETRO_CALLCONV libretro_keyboard_event(bool down, unsigned keycode, uint32_t character, uint16_t /*modifiers*/) {
    if (!down)
        return;
    std::lock_guard lock(s_name_entry.mutex);
    if (!s_name_entry.active)
        return;
    if (keycode == RETROK_BACKSPACE) {
        if (!s_name_entry.text.empty())
            s_name_entry.text.pop_back();
    } else if (keycode == RETROK_RETURN || keycode == RETROK_KP_ENTER)
        s_name_entry.accept = true;
    else if (keycode == RETROK_ESCAPE)
        s_name_entry.cancel = true;
    else if (character >= 32 && character != 127 && s_name_entry.text.size() < NAME_ENTRY_MAX)
        s_name_entry.text.push_back(static_cast<char32_t>(character));
    else
        return;
    s_name_entry.changed = true;
}

// Called after the input is polled: true while the entry is open, and then
// nothing of the input reaches the game
static bool libretro_update_name_entry(EmuEnvState &emuenv) {
    std::lock_guard lock(s_name_entry.mutex);
    const auto raw = [](unsigned id) {
        return libretro.input_state_cb && libretro.input_state_cb(0, RETRO_DEVICE_JOYPAD, 0, id) != 0;
    };
    std::string id, name;
    if (!s_name_entry.active && libretro_accounts_take_rename_request(emuenv, id, name)) {
        s_name_entry.active = true;
        s_name_entry.id = id;
        s_name_entry.text = utf8_to_utf32(name);
        s_name_entry.accept = s_name_entry.cancel = false;
        s_name_entry.changed = true;
        s_name_entry.repeat = 0;
        // what is held as the menu closes is not a press
        for (unsigned i = 0; i < 16; i++)
            s_name_entry.held[i] = raw(i);
    }
    if (!s_name_entry.active)
        return false;

    bool pressed[16];
    for (unsigned i = 0; i < 16; i++) {
        const bool down = raw(i);
        pressed[i] = down && !s_name_entry.held[i];
        s_name_entry.held[i] = down;
    }
    // Up and Down repeat while held, after a third of a second
    const bool up = s_name_entry.held[RETRO_DEVICE_ID_JOYPAD_UP];
    const bool down = s_name_entry.held[RETRO_DEVICE_ID_JOYPAD_DOWN];
    bool step = pressed[RETRO_DEVICE_ID_JOYPAD_UP] || pressed[RETRO_DEVICE_ID_JOYPAD_DOWN];
    if (up != down) {
        if (++s_name_entry.repeat > 20 && s_name_entry.repeat % 4 == 0)
            step = true;
    } else
        s_name_entry.repeat = 0;
    if (step && up != down) {
        if (s_name_entry.text.empty())
            s_name_entry.text.push_back(NAME_ENTRY_CHARACTERS[0]);
        else {
            const size_t count = NAME_ENTRY_CHARACTERS.size();
            size_t at = NAME_ENTRY_CHARACTERS.find(s_name_entry.text.back());
            if (at == std::u32string::npos)
                at = 0;
            else
                at = (at + (down ? 1 : count - 1)) % count;
            s_name_entry.text.back() = NAME_ENTRY_CHARACTERS[at];
        }
        s_name_entry.changed = true;
    }
    if (pressed[RETRO_DEVICE_ID_JOYPAD_RIGHT] && s_name_entry.text.size() < NAME_ENTRY_MAX) {
        s_name_entry.text.push_back(s_name_entry.text.empty() ? NAME_ENTRY_CHARACTERS[0] : s_name_entry.text.back());
        s_name_entry.changed = true;
    }
    if (pressed[RETRO_DEVICE_ID_JOYPAD_LEFT] && !s_name_entry.text.empty()) {
        s_name_entry.text.pop_back();
        s_name_entry.changed = true;
    }
    if (pressed[RETRO_DEVICE_ID_JOYPAD_START])
        s_name_entry.accept = true;
    if (pressed[RETRO_DEVICE_ID_JOYPAD_SELECT])
        s_name_entry.cancel = true;

    if (s_name_entry.cancel) {
        s_name_entry.active = false;
        lr_status(lr_text("msg_account_not_renamed"), 3000);
        return true;
    }
    if (s_name_entry.accept) {
        s_name_entry.accept = false;
        std::u32string text = s_name_entry.text;
        while (!text.empty() && text.back() == U' ')
            text.pop_back();
        if (text.empty()) {
            lr_status(lr_text("msg_account_name_empty"), 3000);
            return true;
        }
        s_name_entry.active = false;
        const std::string new_name = utf32_to_utf8(text);
        if (libretro_accounts_rename(emuenv, s_name_entry.id, new_name))
            lr_status(lr_textf("msg_account_renamed", s_name_entry.id, new_name), 5000);
        else
            lr_status(lr_text("msg_account_not_found"), 4000);
        return true;
    }
    // Shown again before it runs out, so it stays up while the entry is open
    if (s_name_entry.changed || ++s_name_entry.shown >= 120) {
        s_name_entry.changed = false;
        s_name_entry.shown = 0;
        lr_status(lr_textf("msg_account_name_entry", utf32_to_utf8(s_name_entry.text)), 3000);
    }
    return true;
}

// The image retro_run hands RetroArch (Vulkan): the newest frame published
// by the render thread or, while the content is prepared, by run_load_job
static bool present_vulkan_frame(uint64_t run_index, bool trace_this_tick) {
    auto &vkp = libretro.vk_presentation;
    const auto *vulkan = vkp.vulkan;
    if (!libretro_vk_validate_functions()) {
        lr_trace("retro_run.vk_abort", "missing required Vulkan functions at tick=%llu", static_cast<unsigned long long>(run_index));
        return false;
    }

    uint32_t new_mask = vulkan->get_sync_index_mask(vulkan->handle);
    uint32_t new_count = 0;
    for (uint32_t i = 0; i < 32; i++)
        if (new_mask & (1u << i))
            new_count = i + 1;
    if (new_count != vkp.num_images && new_count > 0) {
        lr_trace("retro_run.vk_swapchain_resize", "old_num_images=%u new_num_images=%u", vkp.num_images, new_count);
        libretro_vk_destroy_presentation_resources();
        libretro_vk_create_presentation_resources();
    }

    // The images handed over take the size of the game's rendered
    // surface, which Internal Resolution Multiplier scales. They were
    // fixed at 960x544, so a 2x-4x render was shrunk back to 960x544 on
    // its way to the frontend and the multiplier showed nothing.
    {
        uint32_t surface_w, surface_h;
        {
            std::lock_guard<std::mutex> lock(libretro.rendered_frame_mutex);
            surface_w = libretro.vk_surface_width;
            surface_h = libretro.vk_surface_height;
        }
        if (surface_w && surface_h && surface_w <= 960 * 4 && surface_h <= 544 * 4
            && (surface_w != vkp.width || surface_h != vkp.height)) {
            lr_log(RETRO_LOG_INFO, "presentation images %ux%u -> %ux%u\n", vkp.width, vkp.height, surface_w, surface_h);
            libretro_vk_destroy_presentation_resources();
            vkp.width = surface_w;
            vkp.height = surface_h;
            libretro_vk_create_presentation_resources();
        }
    }

    vulkan->wait_sync_index(vulkan->handle);
    uint32_t index = vulkan->get_sync_index(vulkan->handle);
    if (index >= vkp.num_images)
        index = 0;

    if (trace_this_tick) {
        lr_trace("retro_run.vk_sync",
            "tick=%llu sync_index=%u num_images=%u width=%u height=%u",
            static_cast<unsigned long long>(run_index),
            index,
            vkp.num_images,
            vkp.width,
            vkp.height);
    }

    VkCommandBuffer cmd = vkp.cmd_buffers[index];
    // RetroArch's sync index does not tell when the core's own work for
    // it is done (the validation layer: the command buffer still in use
    // when reset); the core's fence for that index does
    if (vkp.fence_pending[index]) {
        vkfn.WaitForFences(vulkan->device, 1, &vkp.fences[index], VK_TRUE, UINT64_MAX);
        vkfn.ResetFences(vulkan->device, 1, &vkp.fences[index]);
        vkp.fence_pending[index] = false;
    }

    VkCommandBufferBeginInfo begin_info = { VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO };
    begin_info.flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
    vkfn.ResetCommandBuffer(cmd, 0);
    vkfn.BeginCommandBuffer(cmd, &begin_info);

    VkImage src_image = VK_NULL_HANDLE;
    uint32_t src_w = 0, src_h = 0, src_ox = 0, src_oy = 0;
    {
        std::lock_guard<std::mutex> lock(libretro.rendered_frame_mutex);
        if (libretro.has_new_frame && libretro.vk_surface_image != VK_NULL_HANDLE) {
            // the render thread does not write this one while it is ours
            s_present.reading = s_present.published;
            src_image = libretro.vk_surface_image;
            src_w = libretro.vk_surface_width;
            src_h = libretro.vk_surface_height;
            src_ox = libretro.vk_surface_offset_x;
            src_oy = libretro.vk_surface_offset_y;
        }
    }

    VkImageMemoryBarrier barrier = { VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER };
    barrier.srcAccessMask = 0;
    barrier.dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
    barrier.oldLayout = VK_IMAGE_LAYOUT_UNDEFINED;
    barrier.newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
    barrier.image = vkp.vk_images[index];
    barrier.subresourceRange = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };
    barrier.srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
    barrier.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
    // after RetroArch's reads of this image from its last use
    vkfn.CmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT,
        0, 0, nullptr, 0, nullptr, 1, &barrier);

    if (src_image != VK_NULL_HANDLE && src_w > 0 && src_h > 0) {
        if (trace_this_tick) {
            lr_trace("retro_run.vk_blit",
                "tick=%llu src_image=%p src_w=%u src_h=%u src_ox=%u src_oy=%u",
                static_cast<unsigned long long>(run_index),
                src_image,
                src_w,
                src_h,
                src_ox,
                src_oy);
        }

        VkImageMemoryBarrier src_barrier = { VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER };
        src_barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        src_barrier.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
        src_barrier.oldLayout = VK_IMAGE_LAYOUT_GENERAL;
        src_barrier.newLayout = VK_IMAGE_LAYOUT_GENERAL;
        src_barrier.image = src_image;
        src_barrier.subresourceRange = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };
        src_barrier.srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        src_barrier.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        vkfn.CmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT,
            0, 0, nullptr, 0, nullptr, 1, &src_barrier);

        VkImageBlit blit_region = {};
        blit_region.srcSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 };
        blit_region.srcOffsets[0] = { (int32_t)src_ox, (int32_t)src_oy, 0 };
        blit_region.srcOffsets[1] = { (int32_t)(src_ox + src_w), (int32_t)(src_oy + src_h), 1 };
        blit_region.dstSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 };
        blit_region.dstOffsets[0] = { 0, 0, 0 };
        blit_region.dstOffsets[1] = { (int32_t)vkp.width, (int32_t)vkp.height, 1 };

        vkfn.CmdBlitImage(cmd, src_image, VK_IMAGE_LAYOUT_GENERAL,
            vkp.vk_images[index], VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
            1, &blit_region, VK_FILTER_LINEAR);

    } else {
        VkClearColorValue black = { { 0.0f, 0.0f, 0.0f, 1.0f } };
        VkImageSubresourceRange range = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };
        vkfn.CmdClearColorImage(cmd, vkp.vk_images[index], VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, &black, 1, &range);
    }

    barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
    barrier.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
    barrier.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
    barrier.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
    vkfn.CmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT,
        0, 0, nullptr, 0, nullptr, 1, &barrier);

    vkfn.EndCommandBuffer(cmd);

    // Submitted here, ahead of RetroArch's frame on the same queue, whose
    // read of the image the barrier above orders after the blit
    VkSubmitInfo submit = { VK_STRUCTURE_TYPE_SUBMIT_INFO };
    submit.commandBufferCount = 1;
    submit.pCommandBuffers = &cmd;
    vulkan->lock_queue(vulkan->handle);
    vkfn.QueueSubmit(vulkan->queue, 1, &submit, vkp.fences[index]);
    vulkan->unlock_queue(vulkan->handle);
    vkp.fence_pending[index] = true;

    vkp.images[index].image_layout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
    vulkan->set_image(vulkan->handle, &vkp.images[index], 0, nullptr, VK_QUEUE_FAMILY_IGNORED);
    report_frame_size(vkp.width, vkp.height);
    libretro.video_cb(RETRO_HW_FRAME_BUFFER_VALID, vkp.width, vkp.height, 0);
    return true;
}

/* 读前端核心选项：用于"前端→核心"传参。环境变量不可靠——MSVC 运行时会缓存环境副本，
   核心 DLL 载入后再 SetEnvironmentVariable 就看不到了。 */
static std::string lr_get_var(const char *key) {
    if (!libretro.environ_cb || !key)
        return {};
    retro_variable var{};
    var.key = key;
    var.value = nullptr;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &var) && var.value)
        return std::string(var.value);
    return {};
}
// 内核状态探针的帧级钩子（恢复后延时对比），定义见下方「内核状态探针」一节
static void lr_kstate_tick();
static bool lr_kstate_enabled();

RETRO_API void retro_run(void) {
    if (s_job.active) {
        run_load_job();
        return;
    }
    if (!libretro.game_loaded || !libretro.emuenv)
        return;

    static std::atomic<uint64_t> run_counter{ 0 };
    const uint64_t run_index = run_counter.fetch_add(1, std::memory_order_relaxed) + 1;
    const bool trace_this_tick = (run_index <= 240) || ((run_index % 300) == 0);
    if (trace_this_tick) {
        lr_trace("retro_run.tick",
            "tick=%llu app_started=%d renderer_ready=%d active_context=%d render_thread=%d",
            static_cast<unsigned long long>(run_index),
            libretro.app_started ? 1 : 0,
            libretro.renderer_ready ? 1 : 0,
            static_cast<int>(libretro.active_context),
            libretro.render_thread ? 1 : 0);
    }

    /* 存档可行性探针（RETROTOOL_MEM_PROBE=1）：每 5 秒统计"已提交页数"，估算快照体积。
       4 GiB 只是地址空间；真正的存档只需已提交页。 */
    lr_kstate_tick();
    /* RETROTOOL 2026-12-03 21:xx：读档把显示回调截断在中间后，guest 侧 SceGxmDisplayQueue 线程
       会在 1–3 秒内 dormant/退出；宿主显示线程虽然活着，但在等一个没人再消费的队列 →
       画面永久冻结（20:24 实测；m1a 三轮同现象）。每 30 帧查一次，死了就重建 guest 线程。
       只在队列没被 abort（游戏没在关 GXM）时做，避免和 sceGxmTerminate 抢。 */
    static const bool revive_loop = [] {
        const char *v = std::getenv("RETROTOOL_STATE_REVIVE_DISPLAY");
        return v && v[0] == '1';
    }();
    if (revive_loop && (run_index % 30) == 0) {
        auto &gxm_rt = libretro.emuenv->gxm;
        if (gxm_rt.display_queue_thread > 0 && !gxm_rt.display_queue.is_aborted()) {
            if (retrotoollive::revive_display_queue(*libretro.emuenv, nullptr) == 1)
                lr_log(RETRO_LOG_INFO, "RETROTOOL display revive: revived from retro_run at run=%llu\n",
                    static_cast<unsigned long long>(run_index));
        }
    }
    /* 音频诊断（读档后 BGM 消失排查）：每秒打一次"输出调用次数 + RMS"。
       calls/s 掉到 0 = 游戏不再送音频；calls/s 正常但 rms≈0 = 送的是静音。 */
    if (lr_kstate_enabled() && (run_index % 60) == 0) {
        const uint64_t ac = retrotoollive::audioout_take_calls();
        lr_log(RETRO_LOG_INFO, "audiostat: calls/s=%llu rms=%u/1000\n",
            static_cast<unsigned long long>(ac), retrotoollive::audioout_last_rms_milli());
    }
    /* 注意（2026-12-03 00:10 实测）：这里曾经做过"读档后 4 秒内每 250ms 补完成 GPU 通知等待"
       的兜底，结果主线程在 +1.4s 被放行后 abort、随后宿主 0xC0000005。原因是它把
       "渲染器还没写"的通知值直接写成目标值，主线程以为这一帧已完成就往下走。
       已回退：通知等待只在**恢复那一刻**补完成（unserialize 里的 complete_notification_waits），
       不在恢复之后反复插手。 */
    if (run_index % 300 == 0 && getenv("RETROTOOL_MEM_PROBE")) {
        auto &mem_state = libretro.emuenv->mem;
        size_t set_bits = 0;
        for (uint32_t w : mem_state.allocator.words)
            set_bits += static_cast<size_t>(__popcnt(w));
        /* 位图只是"预留/已分配"，真正要写盘的是**已提交**的页：
           直接问系统这块 4 GiB 预留区里哪些页是 MEM_COMMIT。 */
        uint64_t committed_bytes = 0;
        uint8_t *base = mem_state.memory.get();
        uint8_t *cur = base;
        uint8_t *end = base + (4ull << 30);
        while (cur < end) {
            MEMORY_BASIC_INFORMATION mbi;
            if (VirtualQuery(cur, &mbi, sizeof(mbi)) == 0)
                break;
            uint8_t *region_end = static_cast<uint8_t *>(mbi.BaseAddress) + mbi.RegionSize;
            if (mbi.State == MEM_COMMIT)
                committed_bytes += mbi.RegionSize;
            cur = region_end > cur ? region_end : cur + 0x1000;
        }
        lr_log(RETRO_LOG_INFO, "memprobe: bitmap_pages=%zu(%.0f MB) committed=%.1f MB\n",
            set_bits, (set_bits * 4096.0) / (1024.0 * 1024.0), committed_bytes / (1024.0 * 1024.0));
    }
    /* 存档压缩率探针（RETROTOOL_MEM_COMPRESS=1）：抽样统计零页比例与压缩率。
       抽样步长 1/64 页，避免把整个 535 MB 全扫全压（会拖慢/撑爆内存）。 */
    if (run_index % 300 == 0 && getenv("RETROTOOL_MEM_COMPRESS")) {
        auto &mem_state = libretro.emuenv->mem;
        uint8_t *base = mem_state.memory.get();
        uint8_t *end = base + (4ull << 30);
        const size_t STRIDE = 64;
        size_t committed_pages = 0, sampled = 0, zero_sampled = 0;
        std::vector<uint8_t> sample;
        sample.reserve((640u << 20) / STRIDE);

        uint8_t *cur = base;
        while (cur < end) {
            MEMORY_BASIC_INFORMATION mbi;
            if (VirtualQuery(cur, &mbi, sizeof(mbi)) == 0)
                break;
            uint8_t *region_end = static_cast<uint8_t *>(mbi.BaseAddress) + mbi.RegionSize;
            if (mbi.State == MEM_COMMIT) {
                for (uint8_t *p = cur; p + 0x1000 <= region_end; p += 0x1000) {
                    committed_pages++;
                    if ((committed_pages % STRIDE) != 0)
                        continue;
                    sampled++;
                    bool all_zero = true;
                    for (size_t i = 0; i < 0x1000; i += 8) {
                        if (*reinterpret_cast<uint64_t *>(p + i) != 0) { all_zero = false; break; }
                    }
                    if (all_zero) { zero_sampled++; continue; }   // 零页不用进样本
                    sample.insert(sample.end(), p, p + 0x1000);
                }
            }
            cur = region_end > cur ? region_end : cur + 0x1000;
        }

        const double raw_mb = committed_pages * 4096.0 / 1048576.0;
        const double zero_pct = sampled ? (100.0 * zero_sampled / sampled) : 0.0;
        lr_log(RETRO_LOG_INFO, "memcompress: committed=%.0f MB  zero=%.1f%%  sample=%.1f MB\n",
            raw_mb, zero_pct, sample.size() / 1048576.0);
        if (!sample.empty()) {
            mz_ulong src_len = static_cast<mz_ulong>(sample.size());
            mz_ulong dst_len = mz_compressBound(src_len);
            std::vector<uint8_t> out(dst_len);
            const auto t0 = std::chrono::steady_clock::now();
            int rc = mz_compress2(out.data(), &dst_len, sample.data(), src_len, 1);
            const double ms = std::chrono::duration<double, std::milli>(
                std::chrono::steady_clock::now() - t0).count();
            if (rc == MZ_OK && dst_len) {
                const double ratio = static_cast<double>(src_len) / dst_len;
                /* 非零页总量 = committed × (1 - zero%)；按该比例估算整份压缩后体积 */
                const double nonzero_mb = raw_mb * (1.0 - zero_pct / 100.0);
                lr_log(RETRO_LOG_INFO,
                    "memcompress: level1 %0.1f MB -> %.1f MB (x%.2f) in %.0f ms; est_full=%.0f MB (nonzero %.0f MB / %.2f)\n",
                    src_len / 1048576.0, dst_len / 1048576.0, ratio, ms,
                    nonzero_mb / ratio, nonzero_mb, ratio);
            }
        }
    }
    /* ---- 倒带可行性标定（分帧扫描版） ----
       目的：给出"这个游戏能不能开倒带"的实测判据，并避免卡顿。
       做法：每帧只扫 4 MB（约 1–2 ms），累积约 1 秒完成一次"样本"；
             样本之间隔 5 秒，相邻样本比较页校验和得到**稳态脏页率**；
             关键帧体积 = 非零内容按抽样压缩比折算。
       判定：预估 10 秒倒带窗口 = 关键帧 + 2 个增量；<= 阈值则可用。
       结果同时写 notes\rewind-calib.txt（路径可用 RETROTOOL_CALIB_OUT 覆盖）供前端读取。 */
    {
        struct CalibState {
            bool active = false;
            bool scanning = false;
            uint8_t *cursor = nullptr;
            size_t busy_frames = 0;
            uint64_t last_finish = 0;
            int samples = 0;
            size_t committed = 0, nonzero = 0, zero = 0;
            std::vector<uint32_t> hashes;
            std::vector<uint32_t> prev_hash;
            std::vector<uint8_t> used;
            std::vector<uint8_t> prev_used;
            std::vector<uint8_t> sample;
            double ratio = 2.0;
        };
        static CalibState calib;
        /* 每帧重新判断：前端是在"载入过程中"才把环境变量设上的，
           如果只判断一次（载入期已经跑过帧），就会永远认为标定关闭。 */
        if ((run_index % 300) == 0) {
            static int logged = 0;
            if (logged < 3) {
                logged++;
                std::string v = lr_get_var("retrotoollive_rewind_calib");
                std::string o = lr_get_var("retrotoollive_calib_out");
                lr_log(RETRO_LOG_INFO, "calibvar: flag=%s out=%s\n",
                    v.empty() ? "(empty)" : v.c_str(), o.empty() ? "(empty)" : o.c_str());
            }
        }
        calib.active = !lr_get_var("retrotoollive_rewind_calib").empty();

        if (calib.active && libretro.emuenv && run_index > 120) {
            const size_t MAX_SAMPLE_BYTES = 2u << 20;   // 压缩抽样上限 2 MB
            if (!calib.scanning && (calib.last_finish == 0 || run_index - calib.last_finish >= 300)) {
                calib.scanning = true;
                calib.cursor = libretro.emuenv->mem.memory.get();
                calib.committed = calib.nonzero = calib.zero = 0;
                calib.hashes.clear();
                calib.used.clear();
                calib.sample.clear();
                calib.busy_frames = 0;
            }
            if (calib.scanning) {
                uint8_t *base = libretro.emuenv->mem.memory.get();
                uint8_t *end = base + (4ull << 30);
                size_t budget = 4u << 20;   // 每帧最多扫 4 MB
                calib.busy_frames++;
                while (calib.cursor < end) {
                    MEMORY_BASIC_INFORMATION mbi;
                    if (VirtualQuery(calib.cursor, &mbi, sizeof(mbi)) == 0) { calib.cursor = end; break; }
                    uint8_t *region_end = static_cast<uint8_t *>(mbi.BaseAddress) + mbi.RegionSize;
                    const DWORD prot = mbi.Protect & 0xFF;
                    const bool readable = (prot == PAGE_READONLY) || (prot == PAGE_READWRITE) ||
                                          (prot == PAGE_EXECUTE_READ) || (prot == PAGE_EXECUTE_READWRITE) ||
                                          (prot == PAGE_WRITECOPY) || (prot == PAGE_EXECUTE_WRITECOPY);
                    if (mbi.State != MEM_COMMIT || !readable) {
                        /* 未映射/不可读的页不属于快照内容，直接跳过，不占预算 */
                        calib.cursor = region_end > calib.cursor ? region_end : calib.cursor + 0x1000;
                        continue;
                    }
                    uint8_t *p = calib.cursor;
                    while (p + 0x1000 <= region_end && budget >= 0x1000) {
                        budget -= 0x1000;
                        calib.committed++;
                        bool all_zero = true;
                        for (size_t i = 0; i < 0x1000; i += 8) {
                            if (*reinterpret_cast<uint64_t *>(p + i) != 0) { all_zero = false; break; }
                        }
                        if (all_zero) {
                            calib.zero++;
                            calib.hashes.push_back(0);
                            calib.used.push_back(0);
                        } else {
                            calib.nonzero++;
                            calib.used.push_back(1);
                            calib.hashes.push_back(static_cast<uint32_t>(mz_crc32(0, p, 0x1000)));
                            if (calib.sample.size() < MAX_SAMPLE_BYTES && (calib.nonzero % 64) == 0)
                                calib.sample.insert(calib.sample.end(), p, p + 0x1000);
                        }
                        p += 0x1000;
                    }
                    calib.cursor = p;   // 预算用完就停在页边界，下一帧接着扫（不能跳到区域末尾）
                    if (budget < 0x1000) break;
                }

                if (calib.cursor >= end) {
                    /* 一次样本扫完：算脏页、压缩比、10 秒预估 */
                    size_t changed = 0;
                    if (!calib.prev_hash.empty() && calib.prev_hash.size() == calib.hashes.size()) {
                        for (size_t i = 0; i < calib.hashes.size(); i++) {
                            if (calib.used[i] && calib.prev_used[i] && calib.hashes[i] != calib.prev_hash[i])
                                changed++;
                        }
                    }
                    if (!calib.sample.empty()) {
                        mz_ulong src_len = static_cast<mz_ulong>(calib.sample.size());
                        mz_ulong dst_len = mz_compressBound(src_len);
                        std::vector<uint8_t> out(dst_len);
                        if (mz_compress2(out.data(), &dst_len, calib.sample.data(), src_len, 1) == MZ_OK && dst_len)
                            calib.ratio = static_cast<double>(src_len) / dst_len;
                    }
                    const double nonzero_mb = calib.nonzero * 4096.0 / 1048576.0;
                    const double changed_mb = changed * 4096.0 / 1048576.0;
                    const double keyframe_mb = nonzero_mb / (calib.ratio > 0.1 ? calib.ratio : 2.0);
                    const double delta5_mb = changed_mb / (calib.ratio > 0.1 ? calib.ratio : 2.0);
                    const double est10 = keyframe_mb + 2.0 * delta5_mb;
                    const double threshold = 256.0;
                    lr_log(RETRO_LOG_INFO,
                        "rewindcalib: #%d committed=%.0fMB nonzero=%.0fMB zero=%.1f%% changed=%zu(%.1fMB) ratio=%.2f frames=%zu => keyframe=%.0fMB delta5=%.1fMB est10=%.0fMB %s\n",
                        calib.samples, calib.committed * 4096.0 / 1048576.0, nonzero_mb,
                        calib.committed ? 100.0 * calib.zero / calib.committed : 0.0,
                        changed, changed_mb, calib.ratio, calib.busy_frames,
                        keyframe_mb, delta5_mb, est10, est10 <= threshold ? "ENABLE" : "DISABLE");

                    /* 结果落盘：前端读这个文件决定是否给用户开倒带 */
                    {
                        std::string path = lr_get_var("retrotoollive_calib_out");
                        if (path.empty()) {
                            const char *env_out = getenv("RETROTOOL_CALIB_OUT");
                            path = env_out ? env_out : "rewind-calib.txt";
                        }
                        std::ofstream f(path, std::ios::trunc);
                        if (f.is_open()) {
                            f << "samples=" << calib.samples << "\n"
                              << "committed_mb=" << (calib.committed * 4096.0 / 1048576.0) << "\n"
                              << "nonzero_mb=" << nonzero_mb << "\n"
                              << "zero_pct=" << (calib.committed ? 100.0 * calib.zero / calib.committed : 0.0) << "\n"
                              << "changed_pages=" << changed << "\n"
                              << "changed_mb=" << changed_mb << "\n"
                              << "ratio=" << calib.ratio << "\n"
                              << "keyframe_mb=" << keyframe_mb << "\n"
                              << "delta5_mb=" << delta5_mb << "\n"
                              << "est10s_mb=" << est10 << "\n"
                              << "threshold_mb=" << threshold << "\n"
                              << "rewind=" << (est10 <= threshold ? "enable" : "disable") << "\n";
                        }
                    }

                    calib.prev_hash.swap(calib.hashes);
                    calib.prev_used.swap(calib.used);
                    calib.samples++;
                    calib.last_finish = run_index;
                    calib.scanning = false;
                }
            }
        }
    }
    // the trophy list, every few seconds of play
    if (libretro.app_started && run_index % 180 == 0)
        refresh_trophy_options(*libretro.emuenv);

    if (libretro.reset_requested.exchange(false)) {
        lr_log(RETRO_LOG_INFO, "retro_run: processing deferred reset request\n");
        if (!perform_core_reset()) {
            lr_log(RETRO_LOG_WARN, "retro_run: deferred reset failed\n");
            return;
        }
        if (!libretro.game_loaded || !libretro.emuenv)
            return;
    }

    // Check for core options updates
    bool updated = false;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE_UPDATE, &updated) && updated) {
        read_core_options();
        apply_config_changes();
        libretro_accounts_options_changed(*libretro.emuenv);
    }

    EmuEnvState &emuenv = *libretro.emuenv;

    if (libretro.input_poll_cb)
        libretro.input_poll_cb();
    libretro_poll_input();
    if (libretro_update_name_entry(emuenv)) {
        auto &input = libretro_input_state();
        std::lock_guard lock(input.mutex);
        for (auto &port : input.ports)
            port = {};
        input.front_touch_count = 0;
        input.back_touch_count = 0;
        for (auto &point : input.front_touch)
            point.active = false;
        for (auto &point : input.back_touch)
            point.active = false;
    }

    if (libretro.app_started)
        libretro_vblank_tick(emuenv);

    static double s_pb_ms = 0.0, s_pres_ms = 0.0;
    static int s_timing_frames = 0;
    auto t_pb0 = std::chrono::steady_clock::now();
    if (libretro.active_context != RETRO_HW_CONTEXT_VULKAN
        && libretro.renderer_ready && emuenv.renderer) {
        emuenv.renderer->should_display = false;
        renderer::process_batches(*emuenv.renderer, emuenv.renderer->features, emuenv.mem, emuenv.cfg);
    }
    auto t_pb1 = std::chrono::steady_clock::now();
    s_pb_ms += std::chrono::duration<double, std::milli>(t_pb1 - t_pb0).count();

    auto &vkp = libretro.vk_presentation;
    const auto *vulkan = vkp.vulkan;

    if (libretro.renderer_ready && libretro.active_context == RETRO_HW_CONTEXT_VULKAN
        && vulkan && vkp.num_images > 0) {
        if (!present_vulkan_frame(run_index, trace_this_tick))
            return;
    } else if (libretro.renderer_ready
            && (libretro.active_context == RETRO_HW_CONTEXT_OPENGL_CORE
             || libretro.active_context == RETRO_HW_CONTEXT_OPENGL)) {
        GLuint fbo = (GLuint)libretro.hw_render.get_current_framebuffer();
        DisplayFrameInfo frame;
        {
            std::lock_guard<std::mutex> guard(emuenv.display.display_info_mutex);
            frame = emuenv.display.next_rendered_frame;
        }

        uint32_t width = frame.image_size.x > 0 ? static_cast<uint32_t>(frame.image_size.x) : 960;
        uint32_t height = frame.image_size.y > 0 ? static_cast<uint32_t>(frame.image_size.y) : 544;
        GLuint surface_tex = 0;
        float uvs[4] = { 0.0f, 0.0f, 1.0f, 1.0f };

        auto *gl_state = dynamic_cast<renderer::gl::GLState *>(emuenv.renderer.get());
        if (gl_state && frame.base) {
            SceFVector2 tex_size;
            surface_tex = gl_state->surface_cache.sourcing_color_surface_for_presentation(
                frame.base, frame.image_size.x, frame.image_size.y, frame.pitch,
                uvs, gl_state->res_multiplier, tex_size);
            if (surface_tex) {
                width = static_cast<uint32_t>(frame.image_size.x * gl_state->res_multiplier);
                height = static_cast<uint32_t>(frame.image_size.y * gl_state->res_multiplier);

                const GLint standard_swizzle[4] = { GL_RED, GL_GREEN, GL_BLUE, GL_ALPHA };
                glBindTexture(GL_TEXTURE_2D, surface_tex);
                glTexParameteriv(GL_TEXTURE_2D, GL_TEXTURE_SWIZZLE_RGBA, standard_swizzle);
                glBindTexture(GL_TEXTURE_2D, 0);
            }
        }

        // A frame no surface was rendered into (the game wrote it with the
        // CPU, as some do for their first screen): uploaded from memory into a
        // texture of the core's and shown like a surface, as upstream's
        // render_frame does; it used to be shown as black
        if (!surface_tex && frame.base && frame.image_size.x > 0 && frame.image_size.y > 0
            && frame.pitch >= static_cast<uint32_t>(frame.image_size.x)) {
            GLuint &memory_tex = libretro.gl_memory_texture;
            if (!memory_tex)
                glGenTextures(1, &memory_tex);
            width = static_cast<uint32_t>(frame.image_size.x);
            height = static_cast<uint32_t>(frame.image_size.y);
            glBindTexture(GL_TEXTURE_2D, memory_tex);
            glPixelStorei(GL_UNPACK_ROW_LENGTH, static_cast<GLint>(frame.pitch));
            glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
            // ABGR8888 in memory: the bytes in R, G, B, A order
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, width, height, 0, GL_RGBA, GL_UNSIGNED_BYTE, frame.base.get(emuenv.mem));
            glPixelStorei(GL_UNPACK_ROW_LENGTH, 0);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            glBindTexture(GL_TEXTURE_2D, 0);
            surface_tex = memory_tex;
            // memory is top-down, as the blit below takes it from the
            // surface's (0, 0); the whole texture is the frame
            uvs[0] = 0.0f;
            uvs[1] = 0.0f;
            uvs[2] = 1.0f;
            uvs[3] = 1.0f;
        }

        glBindFramebuffer(GL_FRAMEBUFFER, fbo);
        glViewport(0, 0, width, height);

        if (surface_tex) {
            glDisable(GL_DEPTH_TEST);
            glDisable(GL_BLEND);
            glDisable(GL_CULL_FACE);
            glDisable(GL_SCISSOR_TEST);
            glColorMask(GL_TRUE, GL_TRUE, GL_TRUE, GL_TRUE);

            GLuint &read_fbo = libretro.gl_read_fbo;
            if (!read_fbo)
                glGenFramebuffers(1, &read_fbo);

            glBindFramebuffer(GL_READ_FRAMEBUFFER, read_fbo);
            glFramebufferTexture2D(GL_READ_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, surface_tex, 0);
            glBindFramebuffer(GL_DRAW_FRAMEBUFFER, fbo);

            GLint src_y0 = static_cast<GLint>(uvs[1] * height / uvs[3]);
            GLint src_y1 = static_cast<GLint>(height);
            GLint src_x1 = static_cast<GLint>(width);

            glBlitFramebuffer(0, src_y0, src_x1, src_y1,
                              0, height, width, 0,
                              GL_COLOR_BUFFER_BIT, GL_LINEAR);

            glBindFramebuffer(GL_FRAMEBUFFER, 0);
        } else {
            glClearColor(0.0f, 0.0f, 0.0f, 1.0f);
            glClear(GL_COLOR_BUFFER_BIT);
            glBindFramebuffer(GL_FRAMEBUFFER, 0);
        }

        // Vita3K's overlays (the system dialogs, the trophy and shader
        // notices) over the frame, as upstream's render_frame draws them
        if (gl_state) {
            gl_state->update_overlays();
            if (gl_state->overlay_manager && gl_state->overlay_manager->has_visible())
                gl_state->overlay_renderer.render(*gl_state->overlay_manager, 0.0f, 0.0f,
                    static_cast<float>(width), static_cast<float>(height),
                    static_cast<float>(width), static_cast<float>(height), fbo);
        }

        auto t_pr1 = std::chrono::steady_clock::now();
        s_pres_ms += std::chrono::duration<double, std::milli>(t_pr1 - t_pb1).count();
        if (++s_timing_frames % 120 == 0)
            lr_log(RETRO_LOG_INFO, "timing: process_batches=%.2fms present=%.2fms\n", s_pb_ms / 120.0, s_pres_ms / 120.0), s_pb_ms = 0.0, s_pres_ms = 0.0;
        report_frame_size(width, height);
        libretro.video_cb(RETRO_HW_FRAME_BUFFER_VALID, width, height, 0);
    } else {
        const int width = 960;
        const int height = 544;

        DisplayFrameInfo frame;
        {
            std::lock_guard<std::mutex> guard(emuenv.display.display_info_mutex);
            frame = emuenv.display.next_rendered_frame;
        }

        if (frame.base && frame.image_size.x > 0 && frame.image_size.y > 0) {
            const int fw = frame.image_size.x;
            const int fh = frame.image_size.y;
            const int pitch = frame.pitch > 0 ? frame.pitch : fw;
            const uint32_t *src = reinterpret_cast<const uint32_t *>(frame.base.get(emuenv.mem));

            if (src) {
                if (libretro.frame_buffer.size() != static_cast<size_t>(fw * fh))
                    libretro.frame_buffer.resize(fw * fh);

                // Convert ABGR8888 -> XRGB8888
                for (int y = 0; y < fh; y++) {
                    for (int x = 0; x < fw; x++) {
                        const uint32_t pixel = src[y * pitch + x];
                        const uint32_t r = (pixel >> 0) & 0xFF;
                        const uint32_t g = (pixel >> 8) & 0xFF;
                        const uint32_t b = (pixel >> 16) & 0xFF;
                        libretro.frame_buffer[y * fw + x] = (0xFF << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                libretro.video_cb(libretro.frame_buffer.data(), fw, fh, fw * sizeof(uint32_t));
            } else {
                libretro.video_cb(nullptr, width, height, width * sizeof(uint32_t));
            }
        } else {
            if (libretro.frame_buffer.size() != static_cast<size_t>(width * height))
                libretro.frame_buffer.resize(width * height, 0);
            libretro.video_cb(libretro.frame_buffer.data(), width, height, width * sizeof(uint32_t));
        }
    }

    {
        static std::vector<int16_t> audio_buf;
        int num_frames = libretro_audio_drain(emuenv.audio, audio_buf);
        // Only what the game played: silence made up for a frame without
        // audio is time the game's audio did not take, heard as gaps and a
        // tempo that wanders (sco)
        if (num_frames > 0 && libretro.audio_batch_cb)
            libretro.audio_batch_cb(audio_buf.data(), num_frames);
    }
}

static void read_core_option(const char *key, const char *default_value, std::function<void(const char *)> apply_func) {
    if (!libretro.environ_cb || !apply_func)
        return;
    
    retro_variable variable = {};
    variable.key = key;
    if (libretro.environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &variable) && variable.value) {
        lr_log(RETRO_LOG_INFO, "Core option read: %s='%s'\n", key, variable.value);
        apply_func(variable.value);
    } else {
        // Use default value if variable not found
        lr_log(RETRO_LOG_INFO, "Core option read: %s missing, using default='%s'\n", key, default_value);
        apply_func(default_value);
    }
}

static void apply_config_changes() {
    if (!libretro.cfg)
        return;

    Config &cfg = *libretro.cfg;
    const bool have_emuenv = (libretro.emuenv != nullptr);
    EmuEnvState *emuenv = have_emuenv ? libretro.emuenv.get() : nullptr;

    const bool backend_changed = (cfg.backend_renderer != cfg.current_config.backend_renderer);
    const float resolution_delta = std::fabs(cfg.resolution_multiplier - cfg.current_config.resolution_multiplier);
    const bool resolution_changed = (resolution_delta > 0.001f);
    const bool memory_mapping_changed = (cfg.memory_mapping != cfg.current_config.memory_mapping);
    const bool high_accuracy_changed = (cfg.high_accuracy != cfg.current_config.high_accuracy);
    const bool modules_mode_changed = (cfg.modules_mode != cfg.current_config.modules_mode)
        || (cfg.lle_modules != cfg.current_config.lle_modules);
    const bool cpu_opt_changed = (cfg.cpu_opt != cfg.current_config.cpu_opt);

    // The Content options (game, update, DLC) apply when the content is started again
    bool removal_changed = false;
    const bool content_changed = content_options_changed(&removal_changed);
    const bool start_options_changed = (!s_start_options.empty() && start_only_options(cfg) != s_start_options)
        || (!s_start_values.empty() && start_only_values() != s_start_values);
    const bool restart_required = backend_changed || resolution_changed || memory_mapping_changed
        || high_accuracy_changed || modules_mode_changed || cpu_opt_changed || content_changed
        || start_options_changed;

    if (restart_required && libretro.app_started) {
        lr_log(RETRO_LOG_INFO,
            "Restart check details: backend('%s'->'%s') res(%.3f->%.3f, delta=%.6f) mem_map('%s'->'%s') high_acc(%d->%d) modules(%d->%d) cpu_opt(%d->%d)\n",
            cfg.backend_renderer.c_str(),
            cfg.current_config.backend_renderer.c_str(),
            cfg.resolution_multiplier,
            cfg.current_config.resolution_multiplier,
            resolution_delta,
            cfg.memory_mapping.c_str(),
            cfg.current_config.memory_mapping.c_str(),
            cfg.high_accuracy ? 1 : 0,
            cfg.current_config.high_accuracy ? 1 : 0,
            cfg.modules_mode,
            cfg.current_config.modules_mode,
            cfg.cpu_opt ? 1 : 0,
            cfg.current_config.cpu_opt ? 1 : 0);
        lr_message(lr_text("msg_restart_needed"));
        lr_log(RETRO_LOG_WARN,
            "Core option change requires restart (backend=%d, res=%d, mem_map=%d, high_acc=%d, modules=%d, cpu_opt=%d, other=%d)\n",
            backend_changed ? 1 : 0,
            resolution_changed ? 1 : 0,
            memory_mapping_changed ? 1 : 0,
            high_accuracy_changed ? 1 : 0,
            modules_mode_changed ? 1 : 0,
            cpu_opt_changed ? 1 : 0,
            start_options_changed ? 1 : 0);
    }
    
    // Remove Content deletes when the content is closed or reset (i30817)
    if (removal_changed && libretro.app_started && !restart_required)
        lr_message(lr_text("msg_remove_content_applies_later"));

    // Copy current_config values to main config
    cfg.cpu_opt = cfg.current_config.cpu_opt;
    cfg.modules_mode = cfg.current_config.modules_mode;
    cfg.lle_modules = cfg.current_config.lle_modules;
    cfg.audio_volume = cfg.current_config.audio_volume;
    cfg.ngs_enable = cfg.current_config.ngs_enable;
    cfg.pstv_mode = cfg.current_config.pstv_mode;
    cfg.fps_hack = cfg.current_config.fps_hack;
    cfg.file_loading_delay = cfg.current_config.file_loading_delay;
    cfg.psn_signed_in = cfg.current_config.psn_signed_in;
    
    // Renderer-specific config
    cfg.backend_renderer = cfg.current_config.backend_renderer;
    cfg.high_accuracy = cfg.current_config.high_accuracy;
    cfg.resolution_multiplier = cfg.current_config.resolution_multiplier;
    cfg.disable_surface_sync = cfg.current_config.disable_surface_sync;
    cfg.screen_filter = cfg.current_config.screen_filter;
    cfg.v_sync = cfg.current_config.v_sync;
    cfg.anisotropic_filtering = cfg.current_config.anisotropic_filtering;
    cfg.async_pipeline_compilation = cfg.current_config.async_pipeline_compilation;
    cfg.memory_mapping = cfg.current_config.memory_mapping;

    // Apply settings that can safely change while content is running.
    if (have_emuenv && emuenv->renderer) {
        emuenv->renderer->set_surface_sync_state(cfg.current_config.disable_surface_sync);
        emuenv->renderer->set_screen_filter(cfg.current_config.screen_filter);
        emuenv->renderer->set_anisotropic_filtering(cfg.current_config.anisotropic_filtering);
        emuenv->renderer->set_async_compilation(cfg.current_config.async_pipeline_compilation);
        emuenv->renderer->show_compile_shaders = cfg.show_compile_shaders;
        // update_overlays leaves the notice alone while the option is off, so
        // one on screen when it is turned off would stay there
        if (!cfg.show_compile_shaders && emuenv->renderer->overlay_manager)
            emuenv->renderer->overlay_manager->remove<overlay::shader_compile_notice>();

        // Resolution changes are restart-sensitive while ingame; apply immediately only before app start.
        if (!libretro.app_started)
            emuenv->renderer->res_multiplier = cfg.current_config.resolution_multiplier;
    }

    if (have_emuenv) {
        emuenv->display.fps_hack = cfg.current_config.fps_hack;
        emuenv->audio.set_global_volume(cfg.current_config.audio_volume / 100.0f);
    }
    
    // Log changes for debugging
    lr_log(RETRO_LOG_INFO, "Applied core options changes:\n");
    lr_log(RETRO_LOG_INFO, "  Backend: %s\n", cfg.backend_renderer.c_str());
    lr_log(RETRO_LOG_INFO, "  Resolution: %.1fx\n", cfg.resolution_multiplier);
    lr_log(RETRO_LOG_INFO, "  Disable Surface Sync: %s\n", cfg.disable_surface_sync ? "on" : "off");
    lr_log(RETRO_LOG_INFO, "  Disable Mask Bit: %s\n", cfg.current_config.disable_mask_bit ? "on" : "off");
    lr_log(RETRO_LOG_INFO, "  FPS Hack: %s\n", cfg.fps_hack ? "enabled" : "disabled");
    lr_log(RETRO_LOG_INFO, "  Memory Mapping: %s\n", cfg.memory_mapping.c_str());
    lr_log(RETRO_LOG_INFO, "  CPU Opt: %s\n", cfg.cpu_opt ? "enabled" : "disabled");
    lr_log(RETRO_LOG_INFO, "  Audio Volume: %d%%\n", cfg.audio_volume);
}

static void read_core_options() {
    if (!libretro.cfg) return;
    
    // GPU Options
    // Backend Renderer is read once, for the context (libretro_init_hw_render);
    // the renderer is the one of the context the core got, which is the one
    // asked for unless RetroArch could not give it: a forced OpenGL that fell
    // back to Vulkan must not run the OpenGL renderer on it
    libretro.cfg->current_config.backend_renderer = libretro.active_context == RETRO_HW_CONTEXT_VULKAN ? "Vulkan" : "OpenGL";
    
    read_core_option("vita3k_resolution_multiplier", "1", [](const char *value) {
        libretro.cfg->current_config.resolution_multiplier = parse_float_option(value, 1.0f);
    });
    
    // No Screen Filter option: on Vulkan the core's screen renderer has no
    // swapchain of its own and ignores the filter, so RetroArch's filtering
    // and shaders are the one place for it on both (#2, i30817). The filter
    // stays at standalone's default.

    read_core_option("vita3k_anisotropic_filtering", "1", [](const char *value) {
        libretro.cfg->current_config.anisotropic_filtering = parse_int_option(value, 1);
    });
    
    // No V-Sync option: RetroArch syncs the display. v_sync stays at
    // standalone's default (on), where it only makes the OpenGL renderer wait
    // for the frame before. If upstream turns that default off or removes
    // v_sync, follow it: off is what the core should then use (#2, i30817).

    read_core_option("vita3k_async_pipeline", "enabled", [](const char *value) {
        libretro.cfg->current_config.async_pipeline_compilation = parse_enabled_option(value, true);
    });
    
    // The notice of shaders being compiled in the lower left corner (sco8487)
    read_core_option("vita3k_compile_overlay", "enabled", [](const char *value) {
        libretro.cfg->show_compile_shaders = parse_enabled_option(value, true);
    });

    read_core_option("vita3k_disable_surface_sync", "disabled", [](const char *value) {
        libretro.cfg->current_config.disable_surface_sync = parse_enabled_option(value, false);
    });

    read_core_option("vita3k_disable_mask_bit", "disabled", [](const char *value) {
        libretro.cfg->current_config.disable_mask_bit = parse_enabled_option(value, false);
    });
    
    read_core_option("vita3k_high_accuracy", "disabled", [](const char *value) {
        libretro.cfg->current_config.high_accuracy = parse_enabled_option(value, false);
    });
    
    read_core_option("vita3k_memory_mapping", "double-buffer", [](const char *value) {
        libretro.cfg->current_config.memory_mapping = canonical_memory_mapping_option(value);
    });
    
    // System Options
    read_core_option("vita3k_pstv_mode", "disabled", [](const char *value) {
        libretro.cfg->current_config.pstv_mode = parse_enabled_option(value, false);
    });
    
    read_core_option("vita3k_sys_lang", "1", [](const char *value) {
        const int lang = std::clamp(parse_int_option(value, SCE_SYSTEM_PARAM_LANG_ENGLISH_US), 0, static_cast<int>(SCE_SYSTEM_PARAM_LANG_TURKISH));
        libretro.cfg->sys_lang = lang;
        libretro.cfg->current_config.sys_lang = lang;
    });

    read_core_option("vita3k_sys_date_format", "2", [](const char *value) {
        const int format = std::clamp(parse_int_option(value, SCE_SYSTEM_PARAM_DATE_FORMAT_MMDDYYYY), 0, static_cast<int>(SCE_SYSTEM_PARAM_DATE_FORMAT_MMDDYYYY));
        libretro.cfg->sys_date_format = format;
        libretro.cfg->current_config.sys_date_format = format;
    });

    read_core_option("vita3k_sys_time_format", "0", [](const char *value) {
        const int format = std::clamp(parse_int_option(value, SCE_SYSTEM_PARAM_TIME_FORMAT_12HOUR), 0, static_cast<int>(SCE_SYSTEM_PARAM_TIME_FORMAT_24HOUR));
        libretro.cfg->sys_time_format = format;
        libretro.cfg->current_config.sys_time_format = format;
    });

    read_core_option("vita3k_sys_button", "1", [](const char *value) {
        libretro.cfg->sys_button = parse_int_option(value, 1);
    });
    
    read_core_option("vita3k_modules_mode", "0", [](const char *value) {
        int mode = parse_int_option(value, 0);
        if (mode < ModulesMode::AUTOMATIC)
            mode = ModulesMode::AUTOMATIC;
        if (mode > ModulesMode::MANUAL)
            mode = ModulesMode::MANUAL;
        libretro.cfg->current_config.modules_mode = mode;
    });

    // The modules turned on under Modules, shown there only when they are used
    auto &lle_modules = libretro.cfg->current_config.lle_modules;
    lle_modules.clear();
    for (const std::string &name : s_module_names) {
        const std::string key = MODULE_KEY_PREFIX + name;
        if (std::string_view(get_core_option_value(key.c_str(), "disabled")) == "enabled")
            lle_modules.push_back(name);
    }
    show_module_options();
    
    read_core_option("vita3k_fps_hack", "disabled", [](const char *value) {
        libretro.cfg->current_config.fps_hack = parse_enabled_option(value, false);
    });
    
    read_core_option("vita3k_file_loading_delay", "0", [](const char *value) {
        int delay = parse_int_option(value, 0);
        if (delay < 0)
            delay = 0;
        if (delay > 30)
            delay = 30;
        libretro.cfg->current_config.file_loading_delay = delay;
    });
    
    // Audio Options
    read_core_option("vita3k_audio_volume", "100", [](const char *value) {
        int volume = parse_int_option(value, 100);
        if (volume < 0)
            volume = 0;
        if (volume > 100)
            volume = 100;
        libretro.cfg->current_config.audio_volume = volume;
    });
    
    read_core_option("vita3k_ngs_enable", "enabled", [](const char *value) {
        libretro.cfg->current_config.ngs_enable = parse_enabled_option(value, true);
    });
    
    // CPU Options
    read_core_option("vita3k_cpu_opt", "enabled", [](const char *value) {
        libretro.cfg->current_config.cpu_opt = parse_enabled_option(value, true);
    });
    
    // Network Options
    read_core_option("vita3k_http_enable", "enabled", [](const char *value) {
        libretro.cfg->http_enable = parse_enabled_option(value, true);
    });
    read_core_option("vita3k_http_timeout_attempts", "50", [](const char *value) {
        libretro.cfg->http_timeout_attempts = std::clamp(parse_int_option(value, 50), 0, 100);
    });
    read_core_option("vita3k_http_timeout_sleep", "100", [](const char *value) {
        libretro.cfg->http_timeout_sleep_ms = std::clamp(parse_int_option(value, 100), 50, 3000);
    });
    read_core_option("vita3k_http_read_end_attempts", "10", [](const char *value) {
        libretro.cfg->http_read_end_attempts = std::clamp(parse_int_option(value, 10), 0, 100);
    });
    read_core_option("vita3k_http_read_end_sleep", "250", [](const char *value) {
        libretro.cfg->http_read_end_sleep_ms = std::clamp(parse_int_option(value, 250), 50, 3000);
    });
    read_core_option("vita3k_adhoc_addr", "0", [](const char *value) {
        libretro.cfg->adhoc_addr = std::max(parse_int_option(value, 0), 0);
    });

    // The cameras, for the next time the game opens one (SceCamera reads them
    // from the running emulator's config then)
    for (const bool front : { true, false }) {
        const char *side = front ? "front" : "back";
        const std::string source = get_core_option_value(fmt::format("vita3k_{}_camera", side).c_str(), "host");
        const int type = source == "color" ? CameraType::SolidColor : source == "image" ? CameraType::Image : CameraType::WebCamera;
        const uint32_t color = static_cast<uint32_t>(std::strtoul(get_core_option_value(fmt::format("vita3k_{}_camera_color", side).c_str(), "0"), nullptr, 10));
        std::string image;
        for (const char *extension : { ".png", ".jpg", ".jpeg" }) {
            const fs::path path = fs::path(libretro.system_dir) / "camera" / (std::string(side) + extension);
            std::error_code ec;
            if (fs::exists(path, ec)) {
                image = fs_utils::path_to_utf8(path);
                break;
            }
        }
        for (Config *cfg : { libretro.cfg.get(), libretro.emuenv ? &libretro.emuenv->cfg : nullptr }) {
            if (!cfg)
                continue;
            (front ? cfg->front_camera_type : cfg->back_camera_type) = type;
            (front ? cfg->front_camera_color : cfg->back_camera_color) = color;
            (front ? cfg->front_camera_image : cfg->back_camera_image) = image;
        }
    }

    read_core_option("vita3k_psn_signed_in", "disabled", [](const char *value) {
        libretro.cfg->current_config.psn_signed_in = parse_enabled_option(value, false);
    });
}

/* ================= 即时存档（实验版 v2：页清单 + 位图 + 非零页数据） =================
   只覆盖"客户机内存"，不含 CPU 上下文/内核对象/GPU 状态——实测只靠它恢复会导致画面冻结或死锁
   （见 handover/3.26）。v2 相比 v1 的改进：
     · 记录**全部已提交页的地址**（页清单），恢复时能把这些页正确处理；
     · 位图标记哪些页有数据（非零页），其余页恢复时**清 0**——v1 漏了这一步，会残留"未来"内容。
   格式：Header + N×uint32(addr) + bitmap[(N+7)/8] + M×4096(非零页数据)
*/
/* RETROTOOL 即时存档：读档后重置"设备侧"的宿主状态。
   定义在 modules/SceAudiodec/SceAudiodecUser.cpp 里（那边能拿到 AudiodecState；
   libretro 层没有 modules 的头文件搜索路径，所以这里只做声明）。 */
namespace retrotoollive {
void reset_audio_decoders(EmuEnvState &emuenv);
int restart_display_queue(EmuEnvState &emuenv, int *pending = nullptr);
int complete_notification_waits(EmuEnvState &emuenv);int force_complete_sync_objects(EmuEnvState &emuenv);
/* 2026-12-03 22:50：读档后清掉 context 缓存的 program 绑定（实现在 SceGxm.cpp）。 */
int clear_context_programs(EmuEnvState &emuenv);
/* 2026-12-03 21:xx：显示回调运行标志 / 读档后复活显示队列（实现在 SceGxm.cpp）。 */
std::atomic<bool> &display_callback_busy();
int revive_display_queue(EmuEnvState &emuenv, int *recreated);
}

struct LrStateHeader {
    uint32_t magic;
    uint32_t version;
    uint32_t page_count;     /* 已提交页总数 */
    uint32_t data_count;     /* 其中带数据的页数 */
    uint32_t context_count;  /* guest 线程上下文数 */
    uint32_t reserved;
};
/* 每个 guest 线程一份 CPU 上下文（寄存器组）。只恢复内存不恢复上下文时，
   实测画面会冻结（paint→0.4/s）或直接死锁。 */
struct LrContextEntry {
    uint32_t thread_id;
    uint32_t status;
    CPUContext ctx;
};
static constexpr uint32_t LR_STATE_MAGIC = 0x52544C33; // 'RT' 'L' '3'
static constexpr uint32_t LR_STATE_VERSION = 3;

/* 内核对象数值段（v3 的追加段，对象数存在 header->reserved 里，老存档读出来是 0 → 不恢复）。
   为什么需要：读档把线程送回"存档时"的位置，但信号量计数还是"现在"的值，双方会永久互锁
   （实测重力眩晕 DrawThread 卡在信号量 105、主线程卡在 106，画面就此冻结）。
   第一版只恢复"快照里存在、现场也存在"的对象数值，不做增删——增删会让等待队列里的线程悬空。 */
struct LrObjectEntry {
    int32_t uid;
    uint32_t kind;  /* 1=信号量 2=事件标志 */
    uint32_t value; /* 信号量：计数；事件标志：标志位 */
    uint32_t pad;
};
static constexpr uint32_t LR_OBJ_SEMAPHORE = 1;
static constexpr uint32_t LR_OBJ_EVENT_FLAG = 2;

/* 文件位置段（v3 的尾部追加段，带 magic；老存档没有这一段就跳过）。
   为什么需要：BGM/视频是流式读取，**读位置在宿主 FILE\* 里**，不在 guest 内存里。
   读档把 guest 状态退回存档点，但文件还停在"现在"的位置 → 流对不上 → 实测 BGM 彻底消失。
   做法：存档时记下每个打开文件的 tell()，读档时 seek 回去。
   放在数据末端而不是 header 里，是为了不破坏 v3 存档的兼容性。 */
struct LrFileTrailer {
    uint32_t magic;
    uint32_t count;
};
struct LrFileEntry {
    int32_t fd;
    uint32_t pad;
    int64_t offset;
};
static constexpr uint32_t LR_FILE_MAGIC = 0x52544631; // 'RTF1'

static void lr_state_collect_objects(std::vector<LrObjectEntry> &out) {
    auto &objects = libretro.emuenv->kernel.objects;
    objects.for_each<Semaphore>([&out](Semaphore &sem) {
        out.push_back({ static_cast<int32_t>(sem.uid), LR_OBJ_SEMAPHORE,
            static_cast<uint32_t>(sem.savestate_get_val()), 0 });
    });
    objects.for_each<EventFlag>([&out](EventFlag &ef) {
        out.push_back({ static_cast<int32_t>(ef.uid), LR_OBJ_EVENT_FLAG, ef.savestate_get_flags(), 0 });
    });
}

static size_t lr_state_apply_objects(const LrObjectEntry *entries, size_t count,
    size_t &sem_count, size_t &ef_count, size_t &missing) {
    auto &objects = libretro.emuenv->kernel.objects;
    sem_count = ef_count = missing = 0;
    for (size_t i = 0; i < count; i++) {
        if (entries[i].kind == LR_OBJ_SEMAPHORE) {
            if (auto sem = objects.find<Semaphore>(static_cast<SceUID>(entries[i].uid))) {
                sem->savestate_set_val(static_cast<SceInt32>(entries[i].value));
                sem_count++;
            } else {
                missing++;
            }
        } else if (entries[i].kind == LR_OBJ_EVENT_FLAG) {
            if (auto ef = objects.find<EventFlag>(static_cast<SceUID>(entries[i].uid))) {
                ef->savestate_set_flags(entries[i].value);
                ef_count++;
            } else {
                missing++;
            }
        }
    }
    return sem_count + ef_count;
}

static bool lr_state_pages_available() {
    if (!libretro.emuenv)
        return false;
    /* 恢复（读档）在 guest 线程运行时必然死锁——尚未实现"暂停→恢复→继续"。
       所以默认**对外不暴露即时存档**，避免用户存了档却读不回来。
       开发者可用核心选项 retrotoollive_state_experiment=1 打开实验。 */
    if (lr_get_var("retrotoollive_state_experiment").empty())
        return false;
    /* 恢复要靠"分配名字"把设备/渲染相关的页排除掉（见 lr_keep_list）。名字表为空说明
       PAGE_NAME_TRACKING 没开，此时恢复会把 GPU 内存一起回滚 → 读档必然冻结。
       宁可对外不支持，也不要交付一个必然冻结的即时存档。 */
    if (libretro.emuenv->mem.page_name_map.empty()) {
        static std::atomic<bool> warned{ false };
        if (!warned.exchange(true))
            lr_log(RETRO_LOG_WARN,
                "state: page_name_map is empty (PAGE_NAME_TRACKING off) -> save states disabled\n");
        return false;
    }
    return !libretro.emuenv->mem.use_page_table;
}

template <typename Fn>
static void lr_state_for_each_page(Fn &&fn) {
    auto &mem_state = libretro.emuenv->mem;
    uint8_t *base = mem_state.memory.get();
    uint8_t *end = base + (4ull << 30);
    uint8_t *cur = base;
    while (cur < end) {
        MEMORY_BASIC_INFORMATION mbi;
        if (VirtualQuery(cur, &mbi, sizeof(mbi)) == 0)
            break;
        uint8_t *region_end = static_cast<uint8_t *>(mbi.BaseAddress) + mbi.RegionSize;
        const DWORD prot = mbi.Protect & 0xFF;
        const bool readable = (prot == PAGE_READONLY) || (prot == PAGE_READWRITE) ||
                              (prot == PAGE_EXECUTE_READ) || (prot == PAGE_EXECUTE_READWRITE) ||
                              (prot == PAGE_WRITECOPY) || (prot == PAGE_EXECUTE_WRITECOPY);
        if (mbi.State == MEM_COMMIT && readable) {
            for (uint8_t *p = cur; p + 0x1000 <= region_end; p += 0x1000) {
                const uint32_t addr = static_cast<uint32_t>(p - base);
                if (!fn(addr, p))
                    return;
            }
        }
        cur = region_end > cur ? region_end : cur + 0x1000;
    }
}

static bool lr_page_is_zero(const uint8_t *p) {
    for (size_t i = 0; i < 0x1000; i += 8) {
        if (*reinterpret_cast<const uint64_t *>(p + i) != 0)
            return false;
    }
    return true;
}

/* ===== 内核状态探针（诊断用：设环境变量 RETROTOOL_KSTATE=1 打开） =====
   3.26 的结论是「恢复只写回 guest RAM + CPU 上下文不够，内核对象状态没进快照」。
   在动手做内核对象序列化之前，先把「到底要对齐什么」量出来：dump 每个 guest 线程的
   id / status / waitType / waitId / pc，保存时留一份，恢复时和现场逐线程对比。
   对比结果里的 waitChanged 就是「同一个线程等待的内核对象变了」的数量——这正是恢复
   必须对账（而不是简单写寄存器）的部分。 */
struct LrThreadSnap {
    SceUID id;
    uint32_t status;
    uint32_t wait_type;
    SceUID wait_id;
    uint32_t pc;
    uint32_t lr;
    uint32_t sp;
    int priority;
    uint32_t exit_status;
    char name[32];
};

/* 诊断开关：环境变量 RETROTOOL_KSTATE=1 或核心选项 retrotoollive_kstate
   （前端菜单"PSV 即时存档（实验）"会下发）。每秒最多查一次，避免热路径里反复分配字符串。 */
static bool lr_kstate_enabled() {
    static std::atomic<bool> cached{ false };
    static std::atomic<uint64_t> checked_at{ 0 };
    const uint64_t now = GetTickCount64();
    if (now - checked_at.load(std::memory_order_relaxed) > 1000) {
        checked_at.store(now, std::memory_order_relaxed);
        const bool on = std::getenv("RETROTOOL_KSTATE") != nullptr
            || !lr_get_var("retrotoollive_kstate").empty();
        if (cached.exchange(on, std::memory_order_relaxed) != on)
            retrotoollive::set_import_trace(on);
    }
    return cached.load(std::memory_order_relaxed);
}

/* 控制实验开关：恢复时只统计、不真正写 guest 内存 */
static bool lr_state_nowrite() {
    static const bool on = std::getenv("RETROTOOL_STATE_NOWRITE") != nullptr;
    return on;
}

/* 实验开关：恢复时不把"存档时为全零"的页清 0（只写回有数据的页） */
static bool lr_state_noclear() {
    static const bool on = std::getenv("RETROTOOL_STATE_NOCLEAR") != nullptr;
    return on;
}

/* 取某个页的分配名字（诊断用）。
   注意：alloc() 只在**分配的首页**记名字，所以对没有名字的页向上找最近的有名页，
   近似表示"它属于哪块分配"。mem_name() 内部不判空，这里自己查表。 */
static const char *lr_page_name(uint32_t addr) {
    if (!libretro.emuenv)
        return "?";
    auto &m = libretro.emuenv->mem.page_name_map;
    if (m.empty())
        return "?";
    auto it = m.upper_bound(static_cast<int>(addr / 0x1000));
    if (it == m.begin())
        return "?";
    --it;
    return it->second.c_str();
}

/* 实验开关：按分配名字过滤"哪些页参与恢复"。
   RETROTOOL_STATE_KEEP=a,b,c  → 名字命中任一项的页**不恢复**（保持"现在"的内容）
   RETROTOOL_STATE_ONLY=a,b,c  → **只有**名字命中任一项的页才恢复
   例：KEEP=gpu_mem,fragment_usse,sceGxm —— 不把渲染管线状态回滚到存档时刻。 */
static std::vector<std::string> lr_parse_name_list(const char *v) {
    std::vector<std::string> out;
    if (!v)
        return out;
    const std::string s(v);
    size_t pos = 0;
    while (pos <= s.size()) {
        const size_t comma = s.find(',', pos);
        const std::string item = s.substr(pos, comma == std::string::npos ? std::string::npos : comma - pos);
        if (!item.empty())
            out.push_back(item);
        if (comma == std::string::npos)
            break;
        pos = comma + 1;
    }
    return out;
}

/* 设备/渲染相关的分配名：这些页**默认不参与回滚**。
   理由：GPU 内存（gpu_mem）、着色器微码（fragment_usse）、Gxm 同步对象与显示队列 entry
   都属于"设备状态"；宿主侧的渲染器/显示线程永远是"现在"的，把这些页回滚到存档时刻会让
   guest 与渲染器对不上账——实测 VitaPong 读档后画面冻结（6 次里 4 次），
   保留它们之后 6/6 正常，且球轨迹逐秒吻合存档点。

   `SceLibcMalloc` 同理但原因不同：guest 的 libc 堆里放着**解码器的输出缓冲**，
   宿主侧的 FFmpeg 上下文持有指向这些缓冲的指针。把堆回滚掉，解码器就拿着
   "已经不存在"的缓冲去解码——实测重力眩晕读档后 abort（崩溃点 aac_decode_frame_int）。
   加进来之后不再崩（进程能跑完整轮）。
   代价：游戏自己 malloc 出来的数据不会被回滚（实测这部分只占差异页的少数）。

   RETROTOOL_STATE_KEEP 可覆盖这份默认值，RETROTOOL_STATE_ONLY 可反过来说"只恢复这些"。 */
static const std::vector<std::string> &lr_keep_list() {
    static const std::vector<std::string> v = [] {
        if (const char *env = std::getenv("RETROTOOL_STATE_KEEP"))
            return lr_parse_name_list(env);
        /* 2026-12-02 23:50 补：重力眩晕读档后 8ms abort，定位到只是 449 页被回滚，
           其中 421 页是设备页——名字是 `Sgx::CDevice VDM Ring Buffer`、`Sgx::RenderTarget`、
           `Sgx::CDevice Fragment Ring Buffer`、`Sgx::CDevice Context Memory`、
           `SceGxmNotificationRegion`，跟旧名单里的 `gpu_mem`/`fragment_usse`/`sceGxm`（小写）
           一个都对不上。这些是渲染管线的命令环/渲染目标/通知区，宿主渲染器的读写指针
           永远是"现在"的，回滚它们等于把命令流退回去 → 游戏下一帧就 abort。
           所以按分配名前缀补全：`Sgx::`（索尼图形子系统的全部设备分配）、`SceGxm`（大写）。

           2026-12-03 00:35：**`SceLibcMalloc` 不在名单里**（heap 一起回滚）。
           只回滚 globals 而 keep 住 heap 时，主线程读档后 2ms 就 abort——游戏的帧账本在 heap、
           帧计数器在 globals，半截状态必然对不上（region 的 now 0xe27 vs 存档 0xbfc）。
           heap 一起回滚 + 解码器冲刷（默认开，见 flush_decoders）之后读档才能继续玩。
           同时 `SceGxmNotificationRegion`（大写）不回滚，让通知计数器与游戏计数器在存档点对齐。

           2026-12-03 06:50（用户手动测试反馈）：
           - 第一点：读档后画面出现**横向黄色条纹**（随镜头角度、动态时频繁）→ 定位到
             `Sgx Buffer Allocator Memory`（注意是 "Sgx " 带空格，不是 "Sgx::"）**没被旧名单命中**、
             被回滚了。它是 GXM 缓冲分配器的账本（每个 buffer 的地址/大小/owner），
             回滚它 = 顶点/纹理缓冲的大小和偏移与渲染器对不上 → 渲染出条纹；
             第二次读档后上半屏变蓝 + 0.3s 后崩溃（RVA 0x77F354 =
             `export_sceGxmReserveVertexDefaultUniformBuffer`，读到 null 的 program）。
           - 修法：keep 前缀 `Sgx::` 放宽成 `Sgx`，把 `Sgx Buffer Allocator Memory` 一起保住；
             VRAM/RenderTarget/命令环/上下文内存本来就已经被 `Sgx::` 覆盖。
           2026-12-03 22:10：**`Sgx Buffer Allocator Memory` 必须回滚**（keep 前缀回到 `Sgx::`）。
           今天用同一套自动化（同会话 save@100 / load@112、@124）做了三组对照：
           - 默认（`Sgx`，保住 ABM）：r0 +11 s 宿主崩在 `gxmSetUniformBuffers+0x61`；
             r1 +2.3 s 崩在同一函数；新局直接读旧档 11 ms 后就开始 Invalid read 并崩。
           - `RETROTOOL_STATE_UNKEEP="Sgx Buffer Allocator Memory"`（回滚 ABM）：2/2 轮跑满 151 s、
             exit=0、读档后画面在动、audiostat rms 14–42；没有任何 veh.fatal。
           解释：ABM 是 GXM 缓冲分配器的账本（地址/大小/owner）。保住它 = 账本说"现在"、
           缓冲内容却回到存档点 → guest 拿到的 buffer 描述与内容不一致 → 设置 uniform 时读越界。
           回滚它 = guest 侧自洽，代价是渲染器缓存的 buffer 尺寸仍是"现在"的 → 贴图异常
           （这正是用户 01:08 版看到"不冻不崩、只有贴图异常"的原因）。
           下一步（贴图异常）：读档后失效渲染器 surface/texture 缓存，让它按恢复后的 guest 内存重建。 */
        return lr_parse_name_list("gpu_mem,fragment_usse,sceGxm,Sgx::");
    }();
    return v;
}

static const std::vector<std::string> &lr_only_list() {
    static const std::vector<std::string> v = lr_parse_name_list(std::getenv("RETROTOOL_STATE_ONLY"));
    return v;
}

/* 实验开关：命中 keep 名单但这些名字的页仍然回滚（用来验证"某块设备内存到底该不该 keep"）。
   例：RETROTOOL_STATE_UNKEEP="Sgx::CDevice Host Buffer Memory"。 */
static const std::vector<std::string> &lr_unkeep_list() {
    static const std::vector<std::string> v = lr_parse_name_list(std::getenv("RETROTOOL_STATE_UNKEEP"));
    return v;
}

static bool lr_name_hits(uint32_t addr, const std::vector<std::string> &list) {
    if (list.empty())
        return false;
    const char *name = lr_page_name(addr);
    if (!name || !*name)
        return false;
    for (auto &item : list) {
        if (std::strstr(name, item.c_str()))
            return true;
    }
    return false;
}

/* RETROTOOL 诊断：把 guest 地址归属的分配名暴露给其他模块（SceGxm 的崩溃守卫用）。 */
const char *page_name_for_addr(uint32_t addr) {
    return lr_page_name(addr);
}

/* RETROTOOL 诊断：按分配名汇总"存档里各分配占多少页 / 其中多少会被 keep 保护"。
   用来检查有没有设备/渲染相关的分配漏在回滚范围里（条纹/崩溃排查）。
   只在 kstate 打开时调用，按页数从大到小最多打 40 行。 */
static void lr_dump_alloc_summary() {
    if (!lr_kstate_enabled() || !libretro.emuenv)
        return;
    std::map<std::string, std::pair<size_t, size_t>> stats; // name -> (total, kept)
    const auto &keep = lr_keep_list();
    lr_state_for_each_page([&](uint32_t addr, uint8_t *) {
        const char *name = lr_page_name(addr);
        auto &s = stats[name ? std::string(name) : std::string("?")];
        s.first++;
        if (lr_name_hits(addr, keep))
            s.second++;
        return true;
    });
    std::vector<std::pair<std::string, std::pair<size_t, size_t>>> rows(stats.begin(), stats.end());
    std::sort(rows.begin(), rows.end(), [](const auto &a, const auto &b) {
        return a.second.first > b.second.first;
    });
    lr_log(RETRO_LOG_INFO, "kstate[save]: alloc summary (%zu names)\n", rows.size());
    for (size_t i = 0; i < rows.size() && i < 120; i++)
        lr_log(RETRO_LOG_INFO, "kstate[save]:   alloc pages=%-6zu kept=%-6zu %s\n",
            rows[i].second.first, rows[i].second.second, rows[i].first.c_str());
}

/* 实验开关：只跳过 [LO,HI) 地址段里的页（十六进制），用来二分定位冻结来源。
   两个都未设置时为 0，不影响正常恢复。 */static bool lr_state_skip_range(uint32_t addr) {
    static const uint32_t lo = [] {
        const char *s = std::getenv("RETROTOOL_STATE_SKIP_LO");
        return s ? static_cast<uint32_t>(std::strtoul(s, nullptr, 16)) : 0u;
    }();
    static const uint32_t hi = [] {
        const char *s = std::getenv("RETROTOOL_STATE_SKIP_HI");
        return s ? static_cast<uint32_t>(std::strtoul(s, nullptr, 16)) : 0u;
    }();
    return hi > lo && addr >= lo && addr < hi;
}

static const char *lr_status_name(uint32_t status) {
    switch (status) {
    case SCE_KERNEL_THREAD_STATUS_RUNNING: return "running";
    case SCE_KERNEL_THREAD_STATUS_READY: return "ready";
    case SCE_KERNEL_THREAD_STATUS_WAITING: return "waiting";
    case SCE_KERNEL_THREAD_STATUS_DORMANT: return "dormant";
    case SCE_KERNEL_THREAD_STATUS_SUSPENDED: return "suspended";
    case SCE_KERNEL_THREAD_STATUS_DELETED: return "deleted";
    default: return "?";
    }
}

static std::vector<LrThreadSnap> lr_capture_thread_snaps() {
    std::vector<LrThreadSnap> out;
    if (!libretro.emuenv)
        return out;
    /* 先只拷贝 shared_ptr，出了 kernel.mutex 再逐个问 info()——info() 要拿线程自己的锁，
       在线程被暂停时不会互相等；但避免 kernel.mutex → thread.mutex 的顺序争议。 */
    std::vector<ThreadStatePtr> list;
    {
        auto &kernel = libretro.emuenv->kernel;
        const std::lock_guard<std::mutex> lock(kernel.mutex);
        list.reserve(kernel.threads.size());
        for (auto &kv : kernel.threads)
            if (kv.second)
                list.push_back(kv.second);
    }
    out.reserve(list.size());
    for (auto &th : list) {
        if (!th->cpu || !th->cpu->cpu)
            continue;
        const SceKernelThreadInfo info = th->info();
        LrThreadSnap s{};
        s.id = th->id;
        s.status = info.status;
        s.wait_type = info.waitType;
        s.wait_id = info.waitId;
        s.pc = th->cpu->cpu->get_pc();
        s.lr = read_lr(*th->cpu);
        s.sp = read_sp(*th->cpu);        s.priority = info.currentPriority;
        s.exit_status = static_cast<uint32_t>(info.exitStatus);
        strncpy(s.name, info.name, sizeof(s.name) - 1);
        out.push_back(s);
    }
    return out;
}

static void lr_dump_thread_snaps(const char *tag, const std::vector<LrThreadSnap> &snaps) {
    if (!lr_kstate_enabled())
        return;
    int running = 0, waiting = 0, dormant = 0, other = 0;
    for (auto &s : snaps) {
        switch (s.status) {
        case SCE_KERNEL_THREAD_STATUS_RUNNING: running++; break;
        case SCE_KERNEL_THREAD_STATUS_READY: running++; break;
        case SCE_KERNEL_THREAD_STATUS_WAITING: waiting++; break;
        case SCE_KERNEL_THREAD_STATUS_DORMANT: dormant++; break;
        default: other++; break;
        }
    }
    lr_log(RETRO_LOG_INFO,
        "kstate[%s]: threads=%zu running=%d waiting=%d dormant=%d other=%d\n",
        tag, snaps.size(), running, waiting, dormant, other);
    for (auto &s : snaps) {
        lr_log(RETRO_LOG_INFO,
            "kstate[%s]:   id=%d name=%s status=%s(0x%x) wait=0x%x/id=%d pc=0x%08x lr=0x%08x sp=0x%08x prio=%d exit=0x%08x\n",
            tag, static_cast<int>(s.id), s.name, lr_status_name(s.status), s.status,
            s.wait_type, static_cast<int>(s.wait_id), s.pc, s.lr, s.sp, s.priority, s.exit_status);
        const std::string recent = retrotoollive::import_recent(s.id);
        if (!recent.empty())
            lr_log(RETRO_LOG_INFO, "kstate[%s]:     recent[%d]=%s\n", tag, static_cast<int>(s.id), recent.c_str());
    }
}

/* 把「保存时」和「现在」两份线程状态逐 id 对比，只打差异。 */
static void lr_diff_thread_snaps(const char *tag, const std::vector<LrThreadSnap> &saved) {
    if (!lr_kstate_enabled())
        return;
    const auto now = lr_capture_thread_snaps();
    int same = 0, status_changed = 0, wait_changed = 0, added = 0, gone = 0;
    for (auto &n : now) {
        const LrThreadSnap *match = nullptr;
        for (auto &s : saved) {
            if (s.id == n.id) {
                match = &s;
                break;
            }
        }
        if (!match) {
            added++;
            lr_log(RETRO_LOG_WARN,
                "kstate[%s]: + id=%d status=%s wait=0x%x/id=%d pc=0x%08x (not in snapshot)\n",
                tag, static_cast<int>(n.id), lr_status_name(n.status), n.wait_type,
                static_cast<int>(n.wait_id), n.pc);
            continue;
        }
        const bool status_same = match->status == n.status;
        const bool wait_same = (match->wait_type == n.wait_type) && (match->wait_id == n.wait_id);
        if (status_same && wait_same) {
            same++;
            continue;
        }
        if (!status_same)
            status_changed++;
        if (!wait_same)
            wait_changed++;
        lr_log(RETRO_LOG_WARN,
            "kstate[%s]: * id=%d name=%s saved{%s wait=0x%x/id=%d pc=0x%08x lr=0x%08x sp=0x%08x} now{%s wait=0x%x/id=%d pc=0x%08x lr=0x%08x sp=0x%08x exit=0x%08x}\n",
            tag, static_cast<int>(n.id), n.name,
            lr_status_name(match->status), match->wait_type, static_cast<int>(match->wait_id), match->pc,
            match->lr, match->sp,
            lr_status_name(n.status), n.wait_type, static_cast<int>(n.wait_id), n.pc, n.lr, n.sp, n.exit_status);
        const std::string recent = retrotoollive::import_recent(n.id);
        if (!recent.empty())
            lr_log(RETRO_LOG_INFO, "kstate[%s]:     recent[%d]=%s\n", tag, static_cast<int>(n.id), recent.c_str());
    }
    for (auto &s : saved) {
        bool found = false;
        for (auto &n : now) {
            if (n.id == s.id) {
                found = true;
                break;
            }
        }
        if (!found) {
            gone++;
            lr_log(RETRO_LOG_WARN, "kstate[%s]: - id=%d status=%s (gone since snapshot)\n",
                tag, static_cast<int>(s.id), lr_status_name(s.status));
        }
    }
    lr_log(RETRO_LOG_INFO,
        "kstate[%s]: same=%d statusChanged=%d waitChanged=%d added=%d gone=%d total=%zu\n",
        tag, same, status_changed, wait_changed, added, gone, now.size());
}

/* 保存时刻的线程状态快照，供恢复时对比 */
static std::vector<LrThreadSnap> g_kstate_saved;
/* 恢复完成后延迟若干帧再对比一次（看看线程有没有真的继续跑） */
static std::atomic<int> g_kstate_diff_countdown{ 0 };

/* RETROTOOL 即时存档诊断：内核同步对象的"数值 + 等待队列"。
   存档时打一份、读档前后各打一份，用来判断"握手断在哪条边"：
   - 存档时谁在等哪个信号量、计数是多少；
   - 读档后同一批对象变成什么样（谁不在了、谁多出来了）。
   for_each 持对象表锁，describe() 持对象锁（和 find_if 同序，不会反向）。 */
static void lr_dump_objects(const char *tag) {
    if (!lr_kstate_enabled() || !libretro.emuenv)
        return;
    auto &objects = libretro.emuenv->kernel.objects;
    objects.for_each<Semaphore>([&](Semaphore &sem) {
        lr_log(RETRO_LOG_INFO, "kstate[%s]: obj sem id=%d name=%s %s\n",
            tag, static_cast<int>(sem.uid), sem.name.c_str(), sem.savestate_describe().c_str());
    });
    objects.for_each<EventFlag>([&](EventFlag &ef) {
        lr_log(RETRO_LOG_INFO, "kstate[%s]: obj evf id=%d name=%s %s\n",
            tag, static_cast<int>(ef.uid), ef.name.c_str(), ef.savestate_describe().c_str());
    });
}

/* ===== 信号量 wait/signal 追踪（读档后短窗口） =====
   读档后画面冻结的最后一层是"游戏自己的信号量握手断了"（见 3.26 §23:00）。
   光看线程状态只能知道"DrawThread 在等 105"，看不到"谁该发、发没发"。
   这里在恢复后 1.5 秒内记录每个信号量的 wait 返回与 signal，帧内攒在内存里、
   之后每帧刷几行，避免在关键窗口里做磁盘 I/O。 */
namespace retrotoollive {
static std::mutex g_sem_trace_mutex;
static std::vector<std::string> g_sem_trace_lines;
static std::atomic<bool> g_sem_trace_collect{ false };
static std::chrono::steady_clock::time_point g_sem_trace_deadline;
static std::chrono::steady_clock::time_point g_sem_trace_start;
static size_t g_sem_trace_cursor = 0;
static constexpr size_t LR_SEM_TRACE_MAX = 600;

void sem_trace_begin(int window_ms) {
    {
        const std::lock_guard<std::mutex> lock(g_sem_trace_mutex);
        g_sem_trace_lines.clear();
        g_sem_trace_cursor = 0;
    }
    g_sem_trace_start = std::chrono::steady_clock::now();
    g_sem_trace_deadline = g_sem_trace_start + std::chrono::milliseconds(window_ms);
    g_sem_trace_collect.store(true, std::memory_order_relaxed);
}

void sem_op_trace(SceUID uid, int op, SceInt32 val_after, SceInt32 arg, SceUID thread_id) {
    if (!g_sem_trace_collect.load(std::memory_order_relaxed))
        return;
    const auto now = std::chrono::steady_clock::now();
    if (now > g_sem_trace_deadline) {
        g_sem_trace_collect.store(false, std::memory_order_relaxed);
        return;
    }
    const int ms = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(
        now - g_sem_trace_start).count());
    const std::lock_guard<std::mutex> lock(g_sem_trace_mutex);
    if (g_sem_trace_lines.size() < LR_SEM_TRACE_MAX) {
        g_sem_trace_lines.push_back(fmt::format("semtrace: +{}ms {} id={} val={} arg={} tid={}",
            ms, op == 2 ? "SIGNAL" : "WAITRET", static_cast<int>(uid), val_after, arg,
            static_cast<int>(thread_id)));
    }
}

/* 由 retro_run 每帧调用：收集窗口结束后把攒下的行慢慢刷进日志。 */
void sem_trace_pump() {
    /* 窗口到点后主动停止收集：如果之后没有新的信号量操作，收集标志会一直是 true，
       下面的 flush 就永远不会执行（第一版踩过，日志里一行 semtrace 都没有）。 */
    if (g_sem_trace_collect.load(std::memory_order_relaxed)
        && std::chrono::steady_clock::now() > g_sem_trace_deadline)
        g_sem_trace_collect.store(false, std::memory_order_relaxed);
    if (g_sem_trace_collect.load(std::memory_order_relaxed))
        return;
    std::lock_guard<std::mutex> lock(g_sem_trace_mutex);
    int lines = 0;
    while (g_sem_trace_cursor < g_sem_trace_lines.size() && lines < 8) {
        lr_log(RETRO_LOG_INFO, "%s\n", g_sem_trace_lines[g_sem_trace_cursor++].c_str());
        lines++;
    }
}
} // namespace retrotoollive

static void lr_kstate_tick() {
    if (!lr_kstate_enabled())
        return;
    retrotoollive::sem_trace_pump();
    const int left = g_kstate_diff_countdown.load(std::memory_order_relaxed);
    if (left <= 0)
        return;
    g_kstate_diff_countdown.store(left - 1, std::memory_order_relaxed);
    if (left == 1) {
        lr_diff_thread_snaps("after-1s", g_kstate_saved);
        lr_dump_objects("after-1s");
    }
}

/* ===== 暂停所有 guest 线程 =====
   Vita3K 里每个 guest 线程都是独立 host 线程，跑在 ThreadState::run_loop 的 JIT 循环里。
   kernel.pause_threads() 给每个线程置 holds.pause 并 stop(cpu)，线程在下一个块边界自己
   走进 wait_while_held() 停住（status 从 running 变成 suspended），此时寄存器和 PC 才稳定。
   不暂停就直接 save_context()，等于和运行中的线程抢同一个 CPUState：实测保存会卡死
   （见 handover/3.26 §12:32）。
   返回 parked 的线程数；超时返回 false（调用方负责 resume）。 */
static bool lr_wait_guests_parked(int timeout_ms, int &total, int &parked, int &waited_ms) {
    auto &kernel = libretro.emuenv->kernel;
    const auto start = std::chrono::steady_clock::now();
    const auto deadline = start + std::chrono::milliseconds(timeout_ms);
    for (;;) {
        total = 0;
        parked = 0;
        {
            const std::lock_guard<std::mutex> lock(kernel.mutex);
            for (auto &kv : kernel.threads) {
                auto &th = kv.second;
                if (!th)
                    continue;
                total++;
                if (th->get_status() != ThreadStatus::running)
                    parked++;
            }
        }
        const auto now = std::chrono::steady_clock::now();
        if (parked == total) {
            waited_ms = static_cast<int>(
                std::chrono::duration_cast<std::chrono::milliseconds>(now - start).count());
            return true;
        }
        if (now >= deadline) {
            waited_ms = static_cast<int>(
                std::chrono::duration_cast<std::chrono::milliseconds>(now - start).count());
            return false;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
}

/* 暂停 guest 线程；already 为 true 表示此前就是暂停状态（不是我们暂停的，不要替别人恢复）。
   注意：Vita3K 的 holds.pause 故意不让 status 变成 suspended（Holds::shown() 只看 debugger/vm），
   所以"status != running"只能等到本来就在 wait/dormant 的线程。等不满不再中止——继续快照，
   把停住比例写进日志；真正卡死的线程（在 host 侧内核调用里阻塞）寄存器本来就是静止的。 */
static bool lr_pause_guests(bool &already, int &total, int &parked, int &waited_ms) {
    auto &kernel = libretro.emuenv->kernel;
    already = kernel.is_threads_paused();
    if (!already)
        kernel.pause_threads();
    /* 2026-12-03 01:15：超时 1000ms → 300ms。
       实测重力眩晕每次都卡在 20/22（SoundTick / DrawThread 在 HLE 调用里，永远不会变成
       "not running"），等满 1 秒纯属浪费——存档/读档各白等 1 秒。300ms 足够让其余线程
       走到块边界；等不到也照样继续（早先的实测已经证明不等满也能正确快照）。 */
    return lr_wait_guests_parked(300, total, parked, waited_ms);
}

static void lr_resume_guests(bool already) {
    if (!already && libretro.emuenv)
        libretro.emuenv->kernel.resume_threads();
}

RETRO_API size_t retro_serialize_size(void) {
    if (!lr_state_pages_available())
        return 0;
    size_t pages = 0, data_pages = 0;
    lr_state_for_each_page([&](uint32_t, uint8_t *host) {
        pages++;
        if (!lr_page_is_zero(host))
            data_pages++;
        return true;
    });
    size_t ctx = 0;
    for (auto &kv : libretro.emuenv->kernel.threads) {
        if (kv.second && kv.second->cpu && kv.second->cpu->cpu)
            ctx++;
    }
    std::vector<LrObjectEntry> objects;
    lr_state_collect_objects(objects);
    return sizeof(LrStateHeader) + ctx * sizeof(LrContextEntry)
        + objects.size() * sizeof(LrObjectEntry) + pages * sizeof(uint32_t)
        + (pages + 7) / 8 + data_pages * 0x1000
        + sizeof(LrFileTrailer) + libretro.emuenv->io.std_files.size() * sizeof(LrFileEntry);
}

RETRO_API bool retro_serialize(void *data, size_t size) {
    if (!lr_state_pages_available() || !data || size < sizeof(LrStateHeader))
        return false;

    /* ★ 挑一个"显示队列空闲"的时刻再存档。
       Vita3K 的显示回调是通过 display_thread->run_guest_function() 从**宿主线程**进入 guest
       runloop 的（PPSSPP 作者把这条列为 savestate 的头号雷区）。如果存档正好落在这段嵌套
       runloop 里，回滚内存后回调返回垃圾，SceGxmDisplayQueue 线程会异常退出（实测
       now{dormant exit=0x04da9739}）→ 显示管线断掉 → DrawThread 永远等信号 → 画面永久冻结。
       这个线程只在跑回调时才是 running，所以"等到它不是 running"就等价于"回调已结束"。 */
    {
        auto &kernel = libretro.emuenv->kernel;
        auto &gxm = libretro.emuenv->gxm;
        const auto wait_start = std::chrono::steady_clock::now();
        int waited_ms = 0;
        if (gxm.display_queue_thread > 0) {
            auto dq = kernel.get_thread(gxm.display_queue_thread);
            if (dq) {
                while (dq->get_status() == ThreadStatus::running) {
                    if (std::chrono::duration_cast<std::chrono::milliseconds>(
                            std::chrono::steady_clock::now() - wait_start).count() > 300)
                        break;
                    std::this_thread::sleep_for(std::chrono::milliseconds(1));
                }
                waited_ms = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(
                    std::chrono::steady_clock::now() - wait_start).count());
            }
        }
        /* 一律记录（含 0ms）：用来确认 display_queue_thread 到底有没有取到，
           以及这次存档是不是恰好落在显示回调里。 */
        if (lr_kstate_enabled())
            lr_log(RETRO_LOG_INFO, "serialize: display_queue_thread=%d idle_wait=%dms dispQueueLen=%zu hostAlive=%d\n",
                static_cast<int>(gxm.display_queue_thread), waited_ms,
                gxm.display_queue.size(), gxm.display_host_thread_alive.load() ? 1 : 0);

        /* ★ 2026-12-03 21:xx：上面那个判据不够——回调阻塞在 vsync 的 HLE 等待里时线程状态是
           waiting，不是 running，于是 idle_wait=0ms 被当成"空闲"，存档点其实还在回调内部。
           读档后回调返回垃圾、线程 41 退出、画面永久冻结（20:24 实测）。
           这里用显式标志再等一次，最多 300ms；等不到就记录 busy=1 并照常存档。
           RETROTOOL_STATE_CBWAIT=0 可关掉。 */
        static const bool wait_cb = [] {
            const char *v = std::getenv("RETROTOOL_STATE_CBWAIT");
            return v && v[0] == '1';
        }();
        int cb_waited_ms = 0;
        bool cb_busy = false;
        if (wait_cb) {
            auto &busy = retrotoollive::display_callback_busy();
            const auto t_cb = std::chrono::steady_clock::now();
            while (busy.load(std::memory_order_relaxed)) {
                if (std::chrono::duration_cast<std::chrono::milliseconds>(
                        std::chrono::steady_clock::now() - t_cb).count() > 300) {
                    cb_busy = true;
                    break;
                }
                std::this_thread::sleep_for(std::chrono::milliseconds(1));
            }
            cb_waited_ms = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(
                std::chrono::steady_clock::now() - t_cb).count());
        }
        if (lr_kstate_enabled())
            lr_log(RETRO_LOG_INFO, "serialize: display_callback idle_wait=%dms busy=%d\n",
                cb_waited_ms, cb_busy ? 1 : 0);

        /* ★ 再等"提交这一帧的线程"进入等待，让存档点落在帧与帧之间。
           实测存档点常常正好落在渲染线程正在画那一帧的中间（DrawThread=running）：
           读档后它从半帧处继续，guest 侧的环形缓冲/命令清单与宿主渲染器对不上，
           表现是渲染器 abort 或画面不动。等它交完这一帧去等下一帧（waiting）再拍快照，
           状态是闭合的。最多等 300ms，等不到就照常存档（并记录 waited）。
           可用 RETROTOOL_STATE_SAVEWAIT=0 关掉做对照。 */
        static const bool wait_add_thread = [] {
            const char *v = std::getenv("RETROTOOL_STATE_SAVEWAIT");
            return !(v && v[0] == '0');
        }();
        const int32_t add_tid = retrotoollive_last_display_add_thread().load(std::memory_order_relaxed);
        int add_waited_ms = 0;
        if (wait_add_thread && add_tid > 0) {
            if (auto at = kernel.get_thread(static_cast<SceUID>(add_tid))) {
                const auto t_add = std::chrono::steady_clock::now();
                while (at->get_status() == ThreadStatus::running) {
                    if (std::chrono::duration_cast<std::chrono::milliseconds>(
                            std::chrono::steady_clock::now() - t_add).count() > 300)
                        break;
                    std::this_thread::sleep_for(std::chrono::milliseconds(1));
                }
                add_waited_ms = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(
                    std::chrono::steady_clock::now() - t_add).count());
            }
        }
        if (lr_kstate_enabled())
            lr_log(RETRO_LOG_INFO, "serialize: display_add_thread=%d add_wait=%dms\n", add_tid, add_waited_ms);

        /* ★ 2026-12-03 10:20：再等"异步工作线程"空闲再拍快照。
           为什么：12-03 的复测里读档后 2–12 秒必崩，崩在 guest 的**模型流式加载线程**
           （CreateModelQueue0，pc 0x81155bf6，写 0x37b23146 这种野地址）。
           这说明存档点落在"宿主侧还有在飞的 I/O/音频操作"中间：FIOS/sndx 的宿主队列状态
           不进快照，读档后 guest 侧的 FIOS 账本（已回滚）和宿主队列（现在）对不上，
           读回来的模型数据是错的 → 野指针。
           做法：等到名字前缀是 SceFios / sndx，或名字是 SoundTick / SceGxmDisplayQueue
           的线程都不在 running，最多 800ms；等不到照常存档并记录。
           可用 RETROTOOL_STATE_QUIETWAIT=0 关闭。 */
        static const bool wait_quiet = [] {
            const char *v = std::getenv("RETROTOOL_STATE_QUIETWAIT");
            return !(v && v[0] == '0');
        }();
        int quiet_waited_ms = 0;
        bool quiet_ok = false;
        if (wait_quiet) {
            auto is_async_worker = [](const std::string &n) {
                return n.rfind("SceFios", 0) == 0 || n.rfind("sndx_", 0) == 0
                    || n == "SoundTick" || n == "SceGxmDisplayQueue" || n == "FIOS2Driver::UserCallback";
            };
            const auto t_q = std::chrono::steady_clock::now();
            for (;;) {
                bool busy = false;
                {
                    const std::lock_guard<std::mutex> lock(kernel.mutex);
                    for (auto &kv : kernel.threads) {
                        auto &th = kv.second;
                        if (!th || th->get_status() != ThreadStatus::running)
                            continue;
                        if (is_async_worker(th->name))
                            busy = true;
                    }
                }
                quiet_waited_ms = static_cast<int>(std::chrono::duration_cast<std::chrono::milliseconds>(
                    std::chrono::steady_clock::now() - t_q).count());
                if (!busy) {
                    quiet_ok = true;
                    break;
                }
                if (quiet_waited_ms > 800)
                    break;
                std::this_thread::sleep_for(std::chrono::milliseconds(1));
            }
        }
        if (lr_kstate_enabled())
            lr_log(RETRO_LOG_INFO, "serialize: quiet_wait=%dms quiet=%d\n", quiet_waited_ms, quiet_ok ? 1 : 0);
    }

    /* 保存也必须在 guest 线程静止时做：save_context() 读的是运行中的 JIT 寄存器组，
       与正在跑的线程并发会卡死（不暂停时实测无 SAVE 日志、进程还在出画面）。 */
    const auto t0 = std::chrono::steady_clock::now();
    bool already = false;
    int total = 0, parked = 0, wait_ms = 0;
    const bool all_parked = lr_pause_guests(already, total, parked, wait_ms);
    if (!all_parked)
        lr_log(RETRO_LOG_WARN, "serialize: only %d/%d guest threads stopped in %dms, saving anyway\n",
            parked, total, wait_ms);
    const auto t_parked = std::chrono::steady_clock::now();
    if (lr_kstate_enabled()) {
        g_kstate_saved = lr_capture_thread_snaps();
        lr_dump_thread_snaps("save", g_kstate_saved);
        lr_dump_objects("save");
        lr_dump_alloc_summary();
    }

    auto *out = static_cast<uint8_t *>(data);
    bool ok = false;
    size_t pages = 0, data_pages = 0, ctx_count = 0, need = 0;
    do {
        lr_state_for_each_page([&](uint32_t, uint8_t *host) {
            pages++;
            if (!lr_page_is_zero(host))
                data_pages++;
            return true;
        });
        for (auto &kv : libretro.emuenv->kernel.threads) {
            if (kv.second && kv.second->cpu && kv.second->cpu->cpu)
                ctx_count++;
        }
        const size_t bitmap_bytes = (pages + 7) / 8;
        /* 内核对象数值段：先用完整长度算；缓冲不够就把这一段丢掉（宁可少恢复对象，
           也不要在存档过程中失败——前端是按 retro_serialize_size() 一次分配的）。 */
        std::vector<LrObjectEntry> objects;
        lr_state_collect_objects(objects);
        const size_t files_now = libretro.emuenv->io.std_files.size();
        auto compute_need = [&](size_t obj_count, size_t file_count) {
            return sizeof(LrStateHeader) + ctx_count * sizeof(LrContextEntry)
                + obj_count * sizeof(LrObjectEntry) + pages * sizeof(uint32_t)
                + bitmap_bytes + data_pages * 0x1000
                + sizeof(LrFileTrailer) + file_count * sizeof(LrFileEntry);
        };
        need = compute_need(objects.size(), files_now);
        if (size < need) {
            objects.clear();
            need = compute_need(0, files_now);
        }
        if (size < need) {
            need = compute_need(0, 0);
        }
        if (size < need)
            break;

        auto *header = reinterpret_cast<LrStateHeader *>(out);
        header->magic = LR_STATE_MAGIC;
        header->version = LR_STATE_VERSION;
        header->page_count = static_cast<uint32_t>(pages);
        header->data_count = static_cast<uint32_t>(data_pages);
        header->context_count = static_cast<uint32_t>(ctx_count);
        header->reserved = static_cast<uint32_t>(objects.size());

        /* 先写各 guest 线程的 CPU 上下文 */
        auto *ctx_base = reinterpret_cast<LrContextEntry *>(out + sizeof(LrStateHeader));
        size_t ci = 0;
        for (auto &kv : libretro.emuenv->kernel.threads) {
            auto &th = kv.second;
            if (!th || !th->cpu || !th->cpu->cpu)
                continue;
            ctx_base[ci].thread_id = static_cast<uint32_t>(th->id);
            ctx_base[ci].status = static_cast<uint32_t>(th->get_status());
            ctx_base[ci].ctx = th->cpu->cpu->save_context();
            ci++;
        }

        /* 紧跟上下文之后写内核对象数值段 */
        auto *obj_base = reinterpret_cast<LrObjectEntry *>(
            out + sizeof(LrStateHeader) + ctx_count * sizeof(LrContextEntry));
        for (size_t i = 0; i < objects.size(); i++)
            obj_base[i] = objects[i];

        uint8_t *addr_base = out + sizeof(LrStateHeader) + ctx_count * sizeof(LrContextEntry)
            + objects.size() * sizeof(LrObjectEntry);
        uint8_t *bitmap = addr_base + pages * sizeof(uint32_t);
        memset(bitmap, 0, bitmap_bytes);
        uint8_t *data_base = bitmap + bitmap_bytes;
        size_t i = 0, di = 0;
        lr_state_for_each_page([&](uint32_t addr, uint8_t *host) {
            reinterpret_cast<uint32_t *>(addr_base)[i] = addr;
            if (!lr_page_is_zero(host)) {
                bitmap[i / 8] |= static_cast<uint8_t>(1u << (i % 8));
                memcpy(data_base + di * 0x1000, host, 0x1000);
                di++;
            }
            i++;
            return true;
        });
        ok = (i == pages && di == data_pages);

        /* 文件位置段（尾部）：每个打开文件的宿主侧读位置。缓冲不够就只写能放下的部分。 */
        uint8_t *files_base = data_base + data_pages * 0x1000;
        auto *trailer = reinterpret_cast<LrFileTrailer *>(files_base);
        trailer->magic = LR_FILE_MAGIC;
        trailer->count = 0;
        auto *file_entries = reinterpret_cast<LrFileEntry *>(files_base + sizeof(LrFileTrailer));
        size_t file_count = 0;
        for (auto &kv : libretro.emuenv->io.std_files) {
            if (reinterpret_cast<uint8_t *>(file_entries + file_count + 1) > out + size)
                break;
            const SceOff off = kv.second.tell();
            if (off < 0)
                continue;
            file_entries[file_count].fd = static_cast<int32_t>(kv.first);
            file_entries[file_count].pad = 0;
            file_entries[file_count].offset = static_cast<int64_t>(off);
            file_count++;
        }
        trailer->count = static_cast<uint32_t>(file_count);
    } while (false);

    /* M1a：存档成功才钉槽位（失败时不要把池子越钉越多）。此时 guest 线程仍在暂停闸门里。 */
    if (ok && libretro.emuenv)
        retrotoollive_pin_mark_epoch(*libretro.emuenv);

    const auto t_copied = std::chrono::steady_clock::now();
    lr_resume_guests(already);
    const int pause_ms = static_cast<int>(
        std::chrono::duration_cast<std::chrono::milliseconds>(t_parked - t0).count());
    const int save_ms = static_cast<int>(
        std::chrono::duration_cast<std::chrono::milliseconds>(t_copied - t_parked).count());
    const int total_ms = static_cast<int>(
        std::chrono::duration_cast<std::chrono::milliseconds>(
            std::chrono::steady_clock::now() - t0).count());
    lr_log(RETRO_LOG_INFO,
        "serialize: ok=%d parked=%d/%d park=%dms save=%dms total=%dms pages=%zu data=%zu ctx=%zu bytes=%zu\n",
        ok ? 1 : 0, parked, total, pause_ms, save_ms, total_ms, pages, data_pages, ctx_count, need);
    return ok;
}

RETRO_API bool retro_unserialize(const void *data, size_t size) {
    if (!lr_state_pages_available() || !data || size < sizeof(LrStateHeader))
        return false;
    const auto *in = static_cast<const uint8_t *>(data);
    const auto *header = reinterpret_cast<const LrStateHeader *>(in);
    if (header->magic != LR_STATE_MAGIC || header->version != LR_STATE_VERSION)
        return false;
    const size_t pages = header->page_count;
    const size_t data_pages = header->data_count;
    const size_t ctx_count = header->context_count;
    const size_t obj_count = header->reserved; /* 老存档为 0 */
    const size_t bitmap_bytes = (pages + 7) / 8;
    const size_t need = sizeof(LrStateHeader) + ctx_count * sizeof(LrContextEntry)
        + obj_count * sizeof(LrObjectEntry) + pages * sizeof(uint32_t)
        + bitmap_bytes + data_pages * 0x1000;
    if (size < need)
        return false;

    /* ★ 恢复必须在 guest 线程静止时进行。Vita3K 的 pause_threads() 会把线程停在安全点，
       但 holds.pause 不体现在 status 上（Holds::shown() 只看 debugger/vm），所以拿
       "status != running" 当停住判据永远等不满；等不到也继续——仍显示 running 的线程
       如果卡在 host 侧内核调用里，它本来就不执行 guest 代码。 */
    bool already = false;
    int total = 0, parked = 0, wait_ms = 0;
    const auto t0 = std::chrono::steady_clock::now();
    const bool all_parked = lr_pause_guests(already, total, parked, wait_ms);
    if (!all_parked) {
        lr_log(RETRO_LOG_WARN, "unserialize: only %d/%d guest threads stopped in %dms, restoring anyway\n",
            parked, total, wait_ms);
        {
            const std::lock_guard<std::mutex> lock(libretro.emuenv->kernel.mutex);
            for (auto &kv : libretro.emuenv->kernel.threads) {
                auto &th = kv.second;
                if (!th || th->get_status() != ThreadStatus::running)
                    continue;
                const uint32_t pc = (th->cpu && th->cpu->cpu) ? th->cpu->cpu->get_pc() : 0;
                lr_log(RETRO_LOG_WARN, "unserialize: thread still running id=%d pc=0x%08x\n",
                    static_cast<int>(th->id), pc);
            }
        }
    }
    if (libretro.emuenv->renderer)
        libretro.emuenv->renderer->paused.store(true, std::memory_order_relaxed);
    lr_diff_thread_snaps("load-before", g_kstate_saved);
    lr_dump_objects("load-before");

    const uint8_t *obj_base = in + sizeof(LrStateHeader) + ctx_count * sizeof(LrContextEntry);
    const uint8_t *addr_base = obj_base + obj_count * sizeof(LrObjectEntry);
    const uint8_t *bitmap = addr_base + pages * sizeof(uint32_t);
    const uint8_t *data_base = bitmap + bitmap_bytes;
    uint8_t *base = libretro.emuenv->mem.memory.get();
    size_t restored = 0, cleared = 0, skipped = 0, unchanged = 0, guarded = 0, kept = 0, di = 0;
    std::vector<uint32_t> changed_pages; /* 诊断：被回滚的页地址，用来定位冻结来源 */
    const bool kstate = lr_kstate_enabled();
    if (kstate)
        changed_pages.reserve(8192);

    /* ★ 保护区：活着的 guest 线程的栈 / TLS 属于"现在"的状态。
       把它们的页回滚到存档时刻，等于把正在使用中的栈帧清掉——实测后果是该线程当场退出
       （VitaPong：id=41 从 waiting 变 dormant，且 skipWait=3 说明一个寄存器都没写过，
       所以根因在"写内存"而不是"写寄存器"）。这些页一律不恢复。 */
    std::vector<std::pair<uint32_t, uint32_t>> guards;
    {
        const std::lock_guard<std::mutex> lock(libretro.emuenv->kernel.mutex);
        for (auto &kv : libretro.emuenv->kernel.threads) {
            auto &th = kv.second;
            if (!th)
                continue;
            const Address s = th->stack.get();
            if (s && th->stack_size > 0)
                guards.emplace_back(s, s + static_cast<uint32_t>(th->stack_size));
            const Address t = th->tls.get();
            if (t && libretro.emuenv->kernel.tls_msize)
                guards.emplace_back(t, t + libretro.emuenv->kernel.tls_msize);
        }
    }
    auto in_guard = [&guards](uint32_t addr) {
        for (auto &g : guards) {
            if (addr >= g.first && addr < g.second)
                return true;
        }
        return false;
    };

    /* 按 VirtualAlloc 区域批量改保护：逐页 VirtualProtect 会对 20+ 个线程做一次
       TLB shootdown，实测 13.6 万页要 18 秒。这里做成"每区域两次"，并且内容相同的
       页直接跳过（存档到现在没动过的页占绝大多数）。 */
    static const uint8_t zero_page[0x1000] = {};
    auto is_readable_prot = [](DWORD prot) {
        return prot == PAGE_READONLY || prot == PAGE_READWRITE ||
               prot == PAGE_EXECUTE_READ || prot == PAGE_EXECUTE_READWRITE ||
               prot == PAGE_WRITECOPY || prot == PAGE_EXECUTE_WRITECOPY;
    };
    uint8_t *region_begin = nullptr;
    uint8_t *region_end = nullptr;
    DWORD region_prot = 0;
    bool region_ok = false;
    uint8_t *run_begin = nullptr;
    uint8_t *run_end = nullptr;
    std::vector<std::pair<uint8_t *, const uint8_t *>> pending;
    pending.reserve(8192);
    auto flush_region = [&]() {
        if (!pending.empty() && VirtualProtect(run_begin, static_cast<SIZE_T>(run_end - run_begin),
                                               PAGE_READWRITE, &region_prot)) {
            for (auto &p : pending)
                memcpy(p.first, p.second, 0x1000);
            DWORD ignored = 0;
            VirtualProtect(run_begin, static_cast<SIZE_T>(run_end - run_begin), region_prot, &ignored);
        } else {
            skipped += pending.size();
        }
        pending.clear();
        run_begin = nullptr;
        run_end = nullptr;
    };
    /* ★ 写两遍。实测失败模式是"写内存期间某个 guest 线程从内核等待里醒来、跑了宿主代码并把
       '现在'的数据又写回来"，导致内存半新半旧、游戏冻结（4 次重复里 2 次）。第二遍只重写
       那些在第一遍之后又被改掉的页（memcmp 直接跳过其余页），成本很低，但把竞态窗口压小。 */
    for (size_t i = 0; i < pages; i++) {
        const uint32_t addr = reinterpret_cast<const uint32_t *>(addr_base)[i];
        const bool has_data = (bitmap[i / 8] >> (i % 8)) & 1u;
        const uint8_t *src = has_data ? (data_base + di * 0x1000) : zero_page;
        if (has_data)
            di++;
        if (addr > (4u << 30) - 0x1000) { skipped++; continue; }
        if (in_guard(addr)) { guarded++; continue; }
        uint8_t *host = base + addr;
        if (host < region_begin || host >= region_end) {
            flush_region();
            MEMORY_BASIC_INFORMATION mbi;
            if (VirtualQuery(host, &mbi, sizeof(mbi)) == 0) {
                region_begin = region_end = nullptr;
                region_ok = false;
                skipped++;
                continue;
            }
            region_begin = static_cast<uint8_t *>(mbi.BaseAddress);
            region_end = region_begin + mbi.RegionSize;
            region_prot = mbi.Protect & 0xFF;
            region_ok = (mbi.State == MEM_COMMIT) && is_readable_prot(region_prot);
        }
        if (!region_ok) { skipped++; continue; }
        if (!has_data && lr_state_noclear()) { skipped++; continue; }
        if (lr_state_skip_range(addr)) { skipped++; continue; }
        if (lr_name_hits(addr, lr_keep_list()) && !lr_name_hits(addr, lr_unkeep_list())) { kept++; continue; }
        if (!lr_only_list().empty() && !lr_name_hits(addr, lr_only_list())) { kept++; continue; }
        if (memcmp(host, src, 0x1000) == 0) { unchanged++; continue; }
        if (has_data) restored++; else cleared++;
        if (kstate)
            changed_pages.push_back(addr);
        /* 控制实验：RETROTOOL_STATE_NOWRITE=1 只统计不写页，用来区分
           "写内存导致线程死" 与 "暂停/渲染器开关导致线程死"。 */
        if (lr_state_nowrite())
            continue;
        if (!run_begin)
            run_begin = host;
        run_end = host + 0x1000;
        pending.emplace_back(host, src);
    }
    flush_region();
    /* 诊断：把被回滚的页按连续地址合并成区间打出来（带分配名字）。
       VitaPong 只有几百页，一眼能看出改动落在哪一块，是定位"哪一块导致冻结"的入口。 */
    if (lr_kstate_enabled() && !changed_pages.empty()) {
        std::sort(changed_pages.begin(), changed_pages.end());
        std::vector<std::pair<uint32_t, uint32_t>> ranges;
        uint32_t lo = changed_pages[0], hi = lo + 0x1000;
        for (size_t i = 1; i < changed_pages.size(); i++) {
            const uint32_t a = changed_pages[i];
            if (a == hi) {
                hi = a + 0x1000;
            } else {
                ranges.emplace_back(lo, hi);
                lo = a;
                hi = a + 0x1000;
            }
        }
        ranges.emplace_back(lo, hi);
        lr_log(RETRO_LOG_INFO, "kstate[restore-pages]: %zu pages in %zu ranges\n",
            changed_pages.size(), ranges.size());
        for (size_t i = 0; i < ranges.size() && i < 40; i++) {
            lr_log(RETRO_LOG_INFO, "kstate[restore-pages]:   %08x..%08x  (%zu pages)  name=%s\n",
                ranges[i].first, ranges[i].second,
                static_cast<size_t>((ranges[i].second - ranges[i].first) / 0x1000),
                lr_page_name(ranges[i].first));
        }
        if (ranges.size() > 40)
            lr_log(RETRO_LOG_INFO, "kstate[restore-pages]:   ... %zu more ranges\n", ranges.size() - 40);
    }
    /* 恢复 CPU 上下文（在内存写回之后，保证代码/栈和寄存器一致）。
       ★ 只恢复"停在 guest 代码安全点"的线程（status=running，实际是 pause 闸门停住的）。
       对**正在内核里阻塞**的线程（status=waiting：信号量/事件/延时/回调…）绝对不能写寄存器：
       它此刻的 host 栈帧不是快照那一刻的那个帧，硬塞进去的寄存器会让它从错误的栈位置返回，
       实测后果是该 guest 线程直接退出（VitaPong 的 id=41 从 waiting 变 dormant）并连带冻结。
       这类线程的正确恢复方式是"它等的对象状态被恢复"——见下一步的内核对象快照。 */
    size_t ctx_restored = 0, ctx_skip_wait = 0, ctx_skip_dormant = 0;
    const auto *ctx_in = reinterpret_cast<const LrContextEntry *>(in + sizeof(LrStateHeader));
    for (size_t i = 0; i < ctx_count; i++) {
        auto it = libretro.emuenv->kernel.threads.find(static_cast<SceUID>(ctx_in[i].thread_id));
        if (it == libretro.emuenv->kernel.threads.end())
            continue;
        auto &th = it->second;
        if (!th || !th->cpu || !th->cpu->cpu)
            continue;
        const ThreadStatus st = th->get_status();
        if (st == ThreadStatus::waiting) {
            ctx_skip_wait++;
            continue;
        }
        if (st == ThreadStatus::dormant || st == ThreadStatus::deleted) {
            ctx_skip_dormant++;
            continue;
        }
        th->cpu->cpu->load_context(ctx_in[i].ctx);
        ctx_restored++;
    }
    /* 内核对象数值：在内存与上下文之后、解除暂停之前应用。
       只改"快照里存在且现场也存在"的对象数值，不做增删（增删会让等待队列里的线程悬空）。 */
    size_t sem_applied = 0, ef_applied = 0, obj_missing = 0;
    if (obj_count > 0)
        lr_state_apply_objects(reinterpret_cast<const LrObjectEntry *>(obj_base), obj_count,
            sem_applied, ef_applied, obj_missing);
    /* M1a：把被 pin 的 patcher 槽位的 reference_count 恢复到存档值（≥1）。
       这些对象在 keep 住的 patcher buffer 里，页回滚不会动它们；不恢复的话，
       存档后游戏 Release 过的对象 refcount 已是 0，恢复后再次 Release 会下溢。 */
    if (libretro.emuenv)
        retrotoollive_pin_restore_refcounts(*libretro.emuenv);
    /* 文件位置段（尾部，可选）：把每个打开文件 seek 回存档时的位置。
       这是 BGM/视频流能续上的关键——文件的读位置在宿主 FILE* 里，不在 guest 内存里。
       2026-12-03 10:20：加 RETROTOOL_STATE_FILEPOS=0 可关掉，做"它到底帮了还是害了"的 A/B
       （FIOS 自己也在 guest 侧维护读位置，两边都改可能反而错位）。 */
    static const bool restore_filepos = [] {
        const char *v = std::getenv("RETROTOOL_STATE_FILEPOS");
        return !(v && v[0] == '0');
    }();
    size_t files_restored = 0, files_total = 0;
    if (restore_filepos) {
        const size_t base_need = sizeof(LrStateHeader) + ctx_count * sizeof(LrContextEntry)
            + obj_count * sizeof(LrObjectEntry) + pages * sizeof(uint32_t)
            + bitmap_bytes + data_pages * 0x1000;
        if (size >= base_need + sizeof(LrFileTrailer)) {
            const auto *trailer = reinterpret_cast<const LrFileTrailer *>(in + base_need);
            if (trailer->magic == LR_FILE_MAGIC) {
                const auto *entries = reinterpret_cast<const LrFileEntry *>(
                    in + base_need + sizeof(LrFileTrailer));
                for (uint32_t i = 0; i < trailer->count; i++) {
                    files_total++;
                    auto it = libretro.emuenv->io.std_files.find(static_cast<SceUID>(entries[i].fd));
                    if (it == libretro.emuenv->io.std_files.end())
                        continue;
                    if (entries[i].offset < 0)
                        continue;
                    if (it->second.seek(static_cast<SceOff>(entries[i].offset), SCE_SEEK_SET))
                        files_restored++;
                }
            }
        }
    }
    /* 显示队列重新开张：读档后它的宿主线程可能已经因为队列排空而永久退出了
       （display_entry_thread 遇空队列直接 break，全仓没有重启点）。 */
    /* ★ 先做平 GPU 同步记账：显示线程阻塞在 wishlist(obj, ts) 上，而我们回滚内存把
       timestamp_current 退回去了，那个 ts 永远达不到 → 线程活着但不动 → 画面冻结。
       必须在"重启队列"之前做，否则重启出来的线程照样立刻卡在同一个 wishlist 上。 */
    /* RETROTOOL 2026-12-03 22:50：context 内存是 keep 的（代表"现在"），它缓存的 program 绑定
       可能是存档之后才创建、随后被释放的对象（22:49 守卫日志：vp magic=0x0 rd=0）。清空，
       让游戏下一帧重新 sceGxmSetVertexProgram/FragmentProgram。RETROTOOL_STATE_CLEARCTX=0 可对照。 */
    static const bool clear_ctx_progs = [] {
        const char *v = std::getenv("RETROTOOL_STATE_CLEARCTX");
        return !(v && v[0] == '0');
    }();
    const int ctx_progs_cleared = clear_ctx_progs ? retrotoollive::clear_context_programs(*libretro.emuenv) : 0;
    const int syncs_done = retrotoollive::force_complete_sync_objects(*libretro.emuenv);
    /* 挂起的 sceGxmNotificationWait 也要补完成：读档后渲染队列是空的，没人会再写通知值。
       实测重力眩晕主线程读档后最后一条导入就是 sceGxmNotificationWait，随后永久阻塞。 */
    const int notif_done = retrotoollive::complete_notification_waits(*libretro.emuenv);
    int disp_pending = 0;
    /* RETROTOOL 2026-12-03 21:xx：guest 侧 SceGxmDisplayQueue 线程被截断后 dormant/deleted，
       宿主线程重启也没用（它捕获的是死线程）。REVIVE=1 时先重建 guest 线程再重启宿主线程。 */
    static const bool revive_display = [] {
        const char *v = std::getenv("RETROTOOL_STATE_REVIVE_DISPLAY");
        return v && v[0] == '1';
    }();
    int disp_recreated = 0;
    const int disp_revive = revive_display ? retrotoollive::revive_display_queue(*libretro.emuenv, &disp_recreated) : 0;
    const int queue_restart = retrotoollive::restart_display_queue(*libretro.emuenv, &disp_pending);
    if (libretro.emuenv->renderer)
        libretro.emuenv->renderer->paused.store(false, std::memory_order_relaxed);
    /* 设备侧宿主状态重置：解码器不回滚，让 guest 用恢复后的码流重新喂它。
       必须在解除暂停之前做（此时 guest 线程都还停着，不会有并发解码）。
       ★ 2026-12-03 00:35 起**默认打开**：heap 一起回滚后，宿主 FFmpeg 解码器持有指向 guest
       heap 的裸指针（输出缓冲），不冲刷会 `aac_decode_frame_int` abort（3.26 §21:15）。
       实测 heap 回滚 + 冲刷 = 重力眩晕读档后能继续操作。
       代价：BGM 可能从存档点重新开始/短暂静音（3.26 §22:50）。
       关掉用 RETROTOOL_STATE_FLUSH=0，做对照实验。 */
    static const bool flush_decoders = [] {
        const char *v = std::getenv("RETROTOOL_STATE_FLUSH");
        return !(v && v[0] == '0');
    }();
    if (flush_decoders && restored + cleared > 100)
        retrotoollive::reset_audio_decoders(*libretro.emuenv);
    /* ★ 恢复后 3 秒内，sceGxmNotificationWait 一律按"已完成"放行。
       这段窗口是从"恢复之后才进入"的通知等待里救人的：见 SceGxm.cpp 里 notif-catchup 的说明。
       在解除暂停之前设，保证第一个等待就被覆盖。 */
    {
        const int64_t now_ms = std::chrono::duration_cast<std::chrono::milliseconds>(
                                   std::chrono::steady_clock::now().time_since_epoch())
                                   .count();
        retrotoollive_notif_catchup_deadline_ms().store(now_ms + 3000, std::memory_order_relaxed);
    }
    lr_resume_guests(already);
    /* 恢复后延迟 60 帧（约 1 秒）再对比一次线程状态：线程如果都还活着并在跑，
       状态应该和「保存时」趋于一致；如果全卡在 waiting 就是 3.26 记的「画面冻结」。 */
    if (lr_kstate_enabled() && !g_kstate_saved.empty())
        g_kstate_diff_countdown.store(60);
    const int total_ms = static_cast<int>(
        std::chrono::duration_cast<std::chrono::milliseconds>(
            std::chrono::steady_clock::now() - t0).count());
    lr_log(RETRO_LOG_INFO,
        "unserialize: restored=%zu cleared=%zu skipped=%zu guarded=%zu keptByName=%zu unchanged=%zu ctx=%zu/%zu(skipWait=%zu skipDormant=%zu) objs=%zu/%zu(sem=%zu ef=%zu missing=%zu) files=%zu/%zu syncs=%d notif=%d dispQueue=%d(pending=%d hostAlive=%d) revive=%d(recreated=%d) ctxprog=%d parked=%d/%d total=%dms (paused restore)\n",
        restored, cleared, skipped, guarded, kept, unchanged,
        ctx_restored, ctx_count, ctx_skip_wait, ctx_skip_dormant,
        sem_applied + ef_applied, obj_count, sem_applied, ef_applied, obj_missing,
        files_restored, files_total,
        syncs_done, notif_done, queue_restart, disp_pending,
        libretro.emuenv->gxm.display_host_thread_alive.load() ? 1 : 0,
        disp_revive, disp_recreated, ctx_progs_cleared,
        parked, total, total_ms);
    /* 读档后的信号量握手追踪（3 秒窗口；只在 kstate 打开时记录）。 */
    if (lr_kstate_enabled())
        retrotoollive::sem_trace_begin(3000);
    return restored + cleared > 0;
}
RETRO_API void retro_reset(void) {
    // while the content is prepared there is nothing to reset yet
    if (s_job.active) {
        lr_log(RETRO_LOG_INFO, "retro_reset: the content is still being prepared, nothing to reset\n");
        return;
    }
    lr_log(RETRO_LOG_INFO,
        "retro_reset requested (game_loaded=%d, emuenv=%d) -> scheduling deferred reset\n",
        libretro.game_loaded ? 1 : 0,
        libretro.emuenv ? 1 : 0);
    libretro.reset_requested = true;
}

RETRO_API void retro_cheat_reset(void) {}

RETRO_API void retro_cheat_set(unsigned index, bool enabled, const char *code) {
    (void)index;
    (void)enabled;
    (void)code;
}

RETRO_API unsigned retro_get_region(void) {
    return RETRO_REGION_NTSC;
}

RETRO_API void *retro_get_memory_data(unsigned id) {
    (void)id;
    return nullptr;
}

RETRO_API size_t retro_get_memory_size(unsigned id) {
    (void)id;
    return 0;
}

RETRO_API void retro_set_controller_port_device(unsigned port, unsigned device) {
    const char *name = "Unknown";
    switch (device & RETRO_DEVICE_MASK) {
    case RETRO_DEVICE_NONE: name = "None"; break;
    case RETRO_DEVICE_JOYPAD: name = "Joypad"; break;
    case RETRO_DEVICE_ANALOG: name = "Analog"; break;
    case RETRO_DEVICE_POINTER: name = "Pointer"; break;
    }
    lr_log(RETRO_LOG_INFO, "Set controller port %u device %u (%s)\n", port, device, name);
}
