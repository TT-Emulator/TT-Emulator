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

#pragma once

#include <gxm/types.h>
#include <mem/ptr.h>
#include <threads/queue.h>

#include <map>
#include <mutex>
#include <thread>
#include <unordered_map>
#include <unordered_set>
#include <utility>
#include <vector>

struct EmuEnvState;
struct SceGxmContext;
struct SceGxmRenderTarget;

struct SceGxmInitializeParams {
    uint32_t flags = 0;
    uint32_t displayQueueMaxPendingCount = 0;
    Ptr<void> displayQueueCallback;
    uint32_t displayQueueCallbackDataSize = 0;
    uint32_t parameterBufferSize = 0;
};

struct DisplayCallback {
    Address data;
    Ptr<SceGxmSyncObject> old_sync;
    Ptr<SceGxmSyncObject> new_sync;
    uint32_t old_sync_timestamp;
    uint32_t new_sync_timestamp;
    bool frame_predicted;
};

struct MemoryMapInfo {
    Address offset;
    std::uint32_t size;
    std::uint32_t perm;
};

struct GxmState {
    SceGxmInitializeParams params;

    Queue<DisplayCallback> display_queue;
    SceUID display_queue_thread;
    std::thread display_host_thread;
    /* RETROTOOL 即时存档诊断：std::thread::joinable() 对一个已经跑完但没 join 的线程仍然为真，
       所以不能用它判断显示线程是否还活着（旧版 restart_display_queue 因此永远不会重启）。
       由线程入口置 true、退出置 false。 */
    std::atomic<bool> display_host_thread_alive{ false };

    // global timestamp used by sync objects
    std::atomic<uint32_t> global_timestamp{ 1 };
    // last display operation, as given by the global timestamp
    uint32_t last_display_global = 0;

    Ptr<uint32_t> notification_region;
    /* RETROTOOL 即时存档：正在 sceGxmNotificationWait 里阻塞的 guest 线程。
       读档后 GPU 命令队列是空的，没有人会再写这些通知值——不补完成的话线程会永远等下去
       （实测重力眩晕：主线程读档后最后一条导入是 sceGxmNotificationWait，随后画面冻结）。 */
    std::mutex notification_waiters_mutex;
    std::vector<std::pair<uint32_t *, uint32_t>> notification_waiters;

    std::mutex sync_objects_mutex;
    std::unordered_set<SceGxmSyncObject *> sync_objects;

    std::map<Address, MemoryMapInfo> memory_mapped_regions;
    std::mutex callback_lock;
    std::unordered_map<SceGxmContext *, Address> immediate_contexts;
    Address last_immediate_context = 0;
    std::unordered_map<SceGxmContext *, Address> deferred_contexts;
    std::unordered_map<SceGxmRenderTarget *, Address> render_targets;

    void deinit() {
        if (display_host_thread.joinable())
            display_host_thread.join();
        display_host_thread_alive.store(false, std::memory_order_relaxed);

        {
            const std::lock_guard<std::mutex> lock(sync_objects_mutex);
            sync_objects.clear();
        }

        memory_mapped_regions.clear();
        display_queue.reset();
        params = {};
        display_queue_thread = 0;
        global_timestamp = 1;
        last_display_global = 0;
        notification_region = Ptr<uint32_t>(0);
        {
            const std::lock_guard<std::mutex> lock(notification_waiters_mutex);
            notification_waiters.clear();
        }
        immediate_contexts.clear();
        last_immediate_context = 0;
        deferred_contexts.clear();
        render_targets.clear();
    }
};
