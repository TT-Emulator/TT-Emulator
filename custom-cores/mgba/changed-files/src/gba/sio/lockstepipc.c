/* Copyright (c) 2013-2015 Jeffrey Pfau
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */
#include <mgba/internal/gba/sio/lockstepipc.h>

#include <mgba/internal/gba/gba.h>
#include <mgba/internal/gba/io.h>
#include <mgba-util/socket.h>

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifdef _WIN32
#include <windows.h>
#else
#include <pthread.h>
#include <time.h>
#endif

#define LOCKSTEP_INCREMENT 5000
#define LOCKSTEP_TRANSFER 512

static void _lock(struct GBASILContext*);
static void _unlock(struct GBASILContext*);
static void _refresh(struct GBASILContext*);
static void _flush(struct GBASILContext*);
static uint16_t _driverWrite(struct GBASIODriver*, uint32_t, uint16_t);
static bool _remoteJoin(struct GBASILContext*, const char* address, int port);

/* ------------------------------------------------------------------ */
/* 时间 / 日志                                                         */
/* ------------------------------------------------------------------ */

static uint64_t _nowMs(void) {
#ifdef _WIN32
	return GetTickCount64();
#else
	struct timespec ts;
	clock_gettime(CLOCK_MONOTONIC, &ts);
	return (uint64_t) ts.tv_sec * 1000u + (uint64_t) (ts.tv_nsec / 1000000);
#endif
}

static bool _pidAlive(int32_t pid) {
#ifdef _WIN32
	if (pid <= 0) {
		return false;
	}
	HANDLE h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, (DWORD) pid);
	if (!h) {
		return false;
	}
	DWORD code = 0;
	bool alive = GetExitCodeProcess(h, &code) && code == STILL_ACTIVE;
	CloseHandle(h);
	return alive;
#else
	return pid > 0;
#endif
}

static bool _traceEnabled(void) {
	static int enabled = -1;
	if (enabled < 0) {
		enabled = getenv("RETROTOOL_LS_TRACE") ? 1 : 0;
	}
	return enabled != 0;
}

/* 默认严格：保留周期级锁步（真实游戏需要）。
 * RETROTOOL_LS_FAST=1 改成只做相位/预载、不按周期停等的快速模式。 */
static bool _strictMode(void) {
	static int strict = -1;
	if (strict < 0) {
		strict = getenv("RETROTOOL_LS_FAST") ? 0 : 1;
	}
	return strict != 0;
}

/* 相位机空闲/收尾的固定增量。mGBA 用 2000；这里默认沿用 5000。
 * 关键实验：增量越大，一拍的仿真时间越长，guest 会在同一拍里多跑一圈
 * 轮询、多写一次 SIOMLT_SEND；写在 FINISHED 相位里的那次会被丢掉，
 * 对端看到的就是隔拍的乱序 token（2026-11-12 街霸实测 472/1061 次
 * SIOCNT 写在 ta=4 被丢弃）。RETROTOOL_LS_INCREMENT 可覆盖。 */
static int32_t _increment(void) {
	static int32_t inc = -1;
	if (inc < 0) {
		const char* v = getenv("RETROTOOL_LS_INCREMENT");
		inc = v ? atoi(v) : LOCKSTEP_INCREMENT;
		if (inc < 100) {
			inc = 100;
		}
		if (inc > 100000) {
			inc = 100000;
		}
	}
	return inc;
}

/* 严格模式下把一拍周期数翻倍（旧调度补偿）。RETROTOOL_LS_XFER_X2=0 关闭。 */
static bool _xferDouble(void) {
	static int d = -1;
	if (d < 0) {
		const char* v = getenv("RETROTOOL_LS_XFER_X2");
		d = (v && v[0] == '0') ? 0 : 1;
	}
	return d != 0;
}

#define LST_LOG(...) do { \
	if (_traceEnabled()) { \
		fprintf(stderr, "[lspi] t=%llu ", (unsigned long long) _nowMs()); \
		fprintf(stderr, __VA_ARGS__); \
		fputc('\n', stderr); \
		fflush(stderr); \
	} \
} while (0)

/* 原子模式切换开关：默认关（2026-11-02 实测：打开后马车准备页按 A 会白屏/断线，
 * 与 3.8 的“模式栅栏”负结果一致），RETROTOOL_LS_ATOMIC_MODE=1 可开启做实验。
 * 机制本身保留：sio.c 的 modeSwitchHook + 这里的两边“模式意图”会合。 */
static bool _atomicModeEnabled(void) {
	static int enabled = -1;
	if (enabled < 0) {
		const char* v = getenv("RETROTOOL_LS_ATOMIC_MODE");
		enabled = (v && v[0] == '1') ? 1 : 0;
	}
	return enabled != 0;
}

static int _modeBarrierMs(void) {
	static int ms = -1;
	if (ms < 0) {
		const char* v = getenv("RETROTOOL_LS_MODE_BARRIER_MS");
		ms = v ? atoi(v) : 8;
		if (ms < 0) {
			ms = 0;
		}
		if (ms > 200) {
			ms = 200;
		}
	}
	return ms;
}

/* 帧锁：每帧等对端的模拟帧追到本机 len 帧以内（默认 1），把两进程的模拟时间
 * 差从 3~5 帧压到 ≤1 帧。RETROTOOL_LS_FRAMELOCK=1 开启做 A/B。 */
static bool _frameLockEnabled(void) {
	static int enabled = -1;
	if (enabled < 0) {
		const char* v = getenv("RETROTOOL_LS_FRAMELOCK");
		enabled = (v && v[0] == '1') ? 1 : 0;
	}
	return enabled != 0;
}

static int _frameLockMs(void) {
	static int ms = -1;
	if (ms < 0) {
		const char* v = getenv("RETROTOOL_LS_FRAMELOCK_MS");
		ms = v ? atoi(v) : 40;
		if (ms < 0) {
			ms = 0;
		}
		if (ms > 500) {
			ms = 500;
		}
	}
	return ms;
}

static uint64_t _statAt;
static int _statFrames;
static int _statWaitMs;
static int _statWaitFrames;
static int _statMax;
static int _statBlockCount;
static int _statBlockMs;
static int _statBlockMax;

static void _frameStat(int waited) {	++_statFrames;
	if (waited > 0) {
		_statWaitMs += waited;
		++_statWaitFrames;
		if (waited > _statMax) {
			_statMax = waited;
		}
	}
	uint64_t now = _nowMs();
	if (!_statAt) {
		_statAt = now;
	}
	if (now - _statAt >= 1000) {
		LST_LOG("stats fps=%d wait_frames=%d wait_ms=%d max=%d block_n=%d block_ms=%d block_max=%d",
			_statFrames, _statWaitFrames, _statWaitMs, _statMax,
			_statBlockCount, _statBlockMs, _statBlockMax);
		_statAt = now;
		_statFrames = 0;
		_statWaitMs = 0;
		_statWaitFrames = 0;
		_statMax = 0;
		_statBlockCount = 0;
		_statBlockMs = 0;
		_statBlockMax = 0;
	}
}

/* 轻量状态日志：每秒一行，联机准备页用来判断 attached/模式/传输是否抖动。 */
static void _statusLog(struct GBASILContext* ctx) {
	if (!ctx->sh) {
		return;
	}
	uint64_t now = _nowMs();
	if (ctx->statusAt && now - ctx->statusAt < 1000) {
		return;
	}
	ctx->statusAt = now;
	const char* home = getenv("RETROTOOL_HOME");
	if (!home || !home[0]) {
		home = ".";
	}
	char path[640];
	snprintf(path, sizeof(path), "%s\\notes\\lockstep-%s-%u.txt", home,
		ctx->id ? "join" : "host", (unsigned) (uintptr_t) GetCurrentProcessId());
	FILE* f = fopen(path, "a");
	if (!f) {
		return;
	}
	_lock(ctx);
	int peer = ctx->id ? 0 : 1;
	fprintf(f, "t=%llu att=%d am=%d an=%d self=%d peer=%d ta=%d seq=%d frm=%d ack=%d wm=%X awake=%d loads=%u unloads=%u starts=%u fin=%u to=%u sw=%u swto=%u swfast=%u swskip=%u swmax=%d mf=%d pf=%d\n",
		(unsigned long long) now,
		(int) ctx->sh->attached, (int) ctx->sh->attachedMulti, (int) ctx->sh->attachedNormal,
		(int) ctx->sh->node[ctx->id].mode, (int) ctx->sh->node[peer].mode,
		(int) ctx->sh->transferActive, (int) ctx->sh->transferSeq,
		(int) ctx->sh->frameSeq, (int) ctx->sh->node[ctx->id].frameAck,
		(unsigned) ctx->sh->node[0].waitMask, (int) ctx->sh->node[ctx->id].awake,
		ctx->statLoads, ctx->statUnloads, ctx->statStarts, ctx->statFinishes, ctx->statTimeouts,
		ctx->statSwitchWait, ctx->statSwitchTimeout, ctx->statSwitchFast, ctx->statSwitchSkip,
		(int) ctx->statSwitchMaxMs,
		(int) ctx->sh->node[ctx->id].frame, (int) ctx->sh->node[peer].frame);
	fprintf(f, "  framelock fl=%u flto=%u flmax=%d\n",
		ctx->statFrameLockWait, ctx->statFrameLockTimeout, (int) ctx->statFrameLockMaxMs);
	fprintf(f, "  result fin=%d applied=%d backlog=%d\n",
		(int) ctx->sh->finishSeq, (int) ctx->appliedSeq,
		(int) (ctx->sh->finishSeq - ctx->appliedSeq));
	_unlock(ctx);
	fclose(f);
}

/* ------------------------------------------------------------------ */
/* 共享内存 / 命名内核对象                                             */
/* ------------------------------------------------------------------ */

static void _baseName(struct GBASILContext* ctx, char* out, size_t size) {
	snprintf(out, size, "Local\\RetroToolLS3_%d", ctx->port);
}

static void _mutexName(struct GBASILContext* ctx, char* out, size_t size) {
	snprintf(out, size, "Local\\RetroToolLS3_%d_mtx", ctx->port);
}

static void _eventName(struct GBASILContext* ctx, int id, char* out, size_t size) {
	snprintf(out, size, "Local\\RetroToolLS3_%d_evt%d", ctx->port, id);
}

#ifdef _WIN32
static void* _openEvent(struct GBASILContext* ctx, int id) {
	char name[128];
	_eventName(ctx, id, name, sizeof(name));
	HANDLE h = CreateEventA(NULL, FALSE, FALSE, name);
	return h ? (void*) h : NULL;
}

static void _closeHandle(void** handle) {
	if (*handle) {
		CloseHandle((HANDLE) *handle);
		*handle = NULL;
	}
}

static void _lock(struct GBASILContext* ctx) {
	if (ctx->mutex) {
		WaitForSingleObject((HANDLE) ctx->mutex, INFINITE);
	}
	_refresh(ctx);
	if (ctx->sh && ctx->id == 0) {
		ctx->sh->hostSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
	}
}

static void _unlock(struct GBASILContext* ctx) {
	_flush(ctx);
	if (ctx->remote) {
		ctx->dirty = 1;
		if (ctx->bridgeWake) {
#ifdef _WIN32
			SetEvent((HANDLE) ctx->bridgeWake);
#endif
		}
	}
	if (ctx->mutex) {
		ReleaseMutex((HANDLE) ctx->mutex);
	}
}
#else
static void* _openEvent(struct GBASILContext* ctx, int id) {
	(void) ctx;
	(void) id;
	return NULL;
}

static void _closeHandle(void** handle) {
	*handle = NULL;
}

static void _lock(struct GBASILContext* ctx) {
	(void) ctx;
	_refresh(ctx);
}

static void _unlock(struct GBASILContext* ctx) {
	_flush(ctx);
}
#endif

/* ------------------------------------------------------------------ */
/* 状态读写                                                            */
/* ------------------------------------------------------------------ */

static inline struct GBASILShared* _sh(struct GBASILContext* ctx) {
	return ctx->sh;
}

static inline struct GBASILNodeShared* _nodeShared(struct GBASILContext* ctx, int id) {
	return &ctx->sh->node[id];
}

static enum GBASIOMode _peerMode(struct GBASILContext* ctx, int id) {
	if (!ctx->sh->node[id].present) {
		return SIO_GPIO;
	}
	return (enum GBASIOMode) ctx->sh->node[id].mode;
}

static uint16_t _peerSiocnt(struct GBASILContext* ctx, int id) {
	if (!ctx->sh->node[id].present) {
		return 0xFFFF;
	}
	return (uint16_t) ctx->sh->node[id].siocnt;
}

static uint16_t _peerRcnt(struct GBASILContext* ctx, int id) {
	if (!ctx->sh->node[id].present) {
		return 0xFFFF;
	}
	return (uint16_t) ctx->sh->node[id].rcnt;
}

static uint16_t _peerMultiSend(struct GBASILContext* ctx, int id) {
	if (!ctx->sh->node[id].present) {
		return 0xFFFF;
	}
	return (uint16_t) ctx->sh->node[id].multiSend;
}

static struct GBASILNode* _nodeForMode(struct GBASILContext* ctx, enum GBASIOMode mode) {
	if (mode == SIO_NORMAL_8 || mode == SIO_NORMAL_32) {
		return &ctx->normal;
	}
	return &ctx->multi;
}

/* 本机节点 -> 共享内存。调用者持有锁。 */
static void _flushNode(struct GBASILContext* ctx, struct GBASILNode* node) {
	if (!ctx->sh || !node || !node->d.p) {
		return;
	}
	struct GBASILNodeShared* n = _nodeShared(ctx, ctx->id);
	n->id = ctx->id;
	n->present = 1;
	n->mode = (int32_t) node->mode;
	n->siocnt = node->d.p->siocnt;
	n->rcnt = node->d.p->rcnt;
	n->multiSend = node->multiSend;
	n->data32 = node->data32;
	n->data8 = node->data8;
	n->lastSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
}

/* 共享内存 -> 本机节点。对端可能在 NORMAL 链表里改过本机 siocnt。 */
static void _refreshNode(struct GBASILContext* ctx, struct GBASILNode* node) {
	if (!ctx->sh || !node || !node->d.p) {
		return;
	}
	struct GBASILNodeShared* n = _nodeShared(ctx, ctx->id);
	if (!n->present) {
		return;
	}
	/* 只回灌对端可能改过的只读位；bit0-1 是波特率，bit12-13 是模式选择，
	 * 这两个必须保留本机刚写进去的值，否则 _switchMode 会被旧值拽回去。 */
	uint16_t sim = (uint16_t) n->siocnt;
	node->d.p->siocnt = (node->d.p->siocnt & 0x3003u) | (sim & ~0x3003u);
	/* RCNT 是本地线态，不能从共享内存回灌（否则会把 RCNT=0 写成 0x8000）。 */
	node->multiSend = (uint16_t) n->multiSend;
	node->data32 = (uint32_t) n->data32;
	node->data8 = (uint16_t) n->data8;
}

static void _refresh(struct GBASILContext* ctx) {
	if (!ctx->sh) {
		return;
	}
	if (ctx->active) {
		_refreshNode(ctx, ctx->active);
	}
}

static void _flush(struct GBASILContext* ctx) {
	if (!ctx->sh) {
		return;
	}
	if (ctx->active) {
		_flushNode(ctx, ctx->active);
	}
}

static void _attachNodeShared(struct GBASILContext* ctx) {	struct GBASILNodeShared* n = _nodeShared(ctx, ctx->id);
	n->present = 1;
	n->id = ctx->id;
	n->mode = SIO_GPIO;
	n->siocnt = 0;
	n->rcnt = 0;
	n->multiSend = 0;
	n->data32 = 0;
	n->data8 = 0;
	n->cyclesPosted = 0;
	n->waitMask = 0;
	n->awake = 1;
	n->wantWait = 0;
	n->lastSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
}

/* 清掉已经退出的进程留下的节点，避免重载 ROM 后新 join 占不到槽/attached 虚高。 */
static void _reapStale(struct GBASILContext* ctx) {
	if (!ctx->sh) {
		return;
	}
	uint64_t now = _nowMs();
	int32_t nowMask = (int32_t) (now & 0x7FFFFFFF);
	_lock(ctx);
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		if (i == ctx->id || !ctx->sh->node[i].present || !ctx->sh->node[i].lastSeen) {
			continue;
		}
		if ((uint32_t) (nowMask - ctx->sh->node[i].lastSeen) <= 30000) {
			continue;
		}
		int mode = ctx->sh->node[i].mode;
		if (mode == SIO_MULTI) {
			if (ctx->sh->attachedMulti > 0) ctx->sh->attachedMulti--;
		} else if (mode == SIO_NORMAL_8 || mode == SIO_NORMAL_32) {
			if (ctx->sh->attachedNormal > 0) ctx->sh->attachedNormal--;
		}
		ctx->sh->node[i].present = 0;
		ctx->sh->node[i].remote = 0;
		ctx->sh->node[i].mode = SIO_GPIO;
		ctx->sh->node[i].lastSeen = 0;
		ctx->sh->node[i].frameAck = 0;
		LST_LOG("reap stale node=%d", i);
	}
	/* 按 present/mode 重算，别用 --/++ 累加（否则误杀一次就再也对不上）。 */
	int present = 0, am = 0, an = 0;
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		if (!ctx->sh->node[i].present) {
			continue;
		}
		++present;
		if (ctx->sh->node[i].mode == SIO_MULTI) {
			++am;
		} else if (ctx->sh->node[i].mode == SIO_NORMAL_8
				|| ctx->sh->node[i].mode == SIO_NORMAL_32) {
			++an;
		}
	}
	ctx->sh->attached = present;
	ctx->sh->attachedMulti = am;
	ctx->sh->attachedNormal = an;
	if (!ctx->id && !present) {
		ctx->sh->transferActive = TRANSFER_IDLE;
	}
	_unlock(ctx);
}

/* ------------------------------------------------------------------ */
/* 锁步回调（对应 mGBA MultiplayerController 的 mLockstep 回调）        */
/* ------------------------------------------------------------------ */

static void _wake(struct GBASILContext* ctx, int id) {
	if (id < 0 || id >= GBASIL_MAX_PLAYERS) {
		return;
	}
	if (ctx->peerEvents[id]) {
#ifdef _WIN32
		SetEvent((HANDLE) ctx->peerEvents[id]);
#endif
	}
}

static bool _waitOnPlayers(struct GBASILNode* node, unsigned mask) {
	struct GBASILContext* ctx = node->ctx;
	struct GBASILNodeShared* master = _nodeShared(ctx, 0);
	master->waitMask |= (int32_t) mask;
	master->wantWait = 1;
	master->awake = 0;
	LST_LOG("wait mask=%X (node %d)", mask, node->id);
	return true;
}

static bool _signalPlayers(struct GBASILNode* node, unsigned mask) {
	struct GBASILContext* ctx = node->ctx;
	struct GBASILNodeShared* master = _nodeShared(ctx, 0);
	int32_t wm = master->waitMask & ~(int32_t) mask;
	master->waitMask = wm;
	if (!wm && master->wantWait) {
		master->wantWait = 0;
		master->awake = 1;
		_wake(ctx, 0);
	}
	return wm == 0;
}

static void _addCycles(struct GBASILNode* node, int id, int32_t cycles) {
	struct GBASILContext* ctx = node->ctx;
	if (cycles < 0) {
		LST_LOG("addCycles negative! id=%d cycles=%d", id, cycles);
		return;
	}
	if (!id) {
		for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
			if (!ctx->sh->node[i].present) {
				continue;
			}
			if (ctx->sh->node[i].remote) {
				/* 局域网节点不参加周期锁步（它自己跑 60fps）。 */
				continue;
			}
			if (ctx->sh->node[i].mode > SIO_MULTI) {
				continue;
			}
			ctx->sh->node[i].cyclesPosted += cycles;
			ctx->sh->node[i].awake = 1;
			_wake(ctx, i);
		}
	} else {
		ctx->sh->node[id].cyclesPosted += cycles;
	}
}

static int32_t _useCycles(struct GBASILNode* node, int32_t cycles) {
	struct GBASILContext* ctx = node->ctx;
	if (ctx->remote) {
		/* 局域网：不做周期预算，远端按自己的帧率跑。 */
		return 1 << 20;
	}
	int32_t posted = ctx->sh->node[node->id].cyclesPosted - cycles;
	ctx->sh->node[node->id].cyclesPosted = posted;
	if (posted <= 0) {
		ctx->sh->node[node->id].awake = 0;
	}
	return posted;
}

static int32_t _unusedCycles(struct GBASILNode* node) {
	if (node->ctx->remote) {
		return 1 << 20;
	}
	return node->ctx->sh->node[node->id].cyclesPosted;
}

/* ------------------------------------------------------------------ */
/* 逐拍抓包（默认关，RETROTOOL_LS_SIOTAP=1 打开）                      */
/* ------------------------------------------------------------------ */
/*
 * 联机失败最后都落在“某一拍的数据不对”。开这个开关会把每一拍的
 *   preload/finish/apply  SIOMLT_SEND + SIOMULTI0-3 + SIOCNT
 * 写进 notes\siotap-<role>-<pid>.txt，用来对拍两边到底谁发了什么。
 */
static struct GBASILContext* _hookCtx;

static bool _tapEnabled(void) {
	static int e = -1;
	if (e < 0) {
		e = getenv("RETROTOOL_LS_SIOTAP") ? 1 : 0;
	}
	return e != 0;
}

static FILE* _tapFile(struct GBASILContext* ctx) {
	static FILE* f;
	static int opened;
	if (!opened) {
		opened = 1;
		const char* home = getenv("RETROTOOL_HOME");
		if (!home || !home[0]) {
			home = ".";
		}
		char path[640];
		snprintf(path, sizeof(path), "%s\\notes\\siotap-%s-%u.txt", home,
			ctx->id ? "join" : "host", (unsigned) (uintptr_t) GetCurrentProcessId());
		f = fopen(path, "a");
	}
	return f;
}

static void _tap(struct GBASILContext* ctx, struct GBASILNode* node, const char* tag, int seq) {
	if (!_tapEnabled() || !ctx || !ctx->sh) {
		return;
	}
	FILE* f = _tapFile(ctx);
	if (!f) {
		return;
	}
	fprintf(f, "%s seq=%d node=%d mode=%d send=%04X recv=%04X,%04X,%04X,%04X siocnt=%04X\n",
		tag, seq, node->id, (int) node->mode, node->multiSend,
		(unsigned) (ctx->sh->multiRecv[0] & 0xFFFF), (unsigned) (ctx->sh->multiRecv[1] & 0xFFFF),
		(unsigned) (ctx->sh->multiRecv[2] & 0xFFFF), (unsigned) (ctx->sh->multiRecv[3] & 0xFFFF),
		node->d.p ? node->d.p->siocnt : 0);
	fflush(f);
}

static void _tapApplied(struct GBASILContext* ctx, struct GBASILNode* node, int seq, const struct GBASILResult* r) {	if (!_tapEnabled() || !ctx || !ctx->sh) {
		return;
	}
	FILE* f = _tapFile(ctx);
	if (!f) {
		return;
	}
	fprintf(f, "apply seq=%d node=%d mode=%d send=%04X got=%04X,%04X,%04X,%04X rsiocnt=%04X\n",
		seq, node->id, (int) node->mode, node->multiSend,
		(unsigned) r->multi[0], (unsigned) r->multi[1],
		(unsigned) r->multi[2], (unsigned) r->multi[3], (unsigned) r->siocnt);
	fflush(f);
}

/* guest 读 SIO 寄存器时调用（GBAIORead 出口）。只在抓包开启且寄存器在 SIO 区间时记录。 */
void GBASILTapRead(struct GBA* gba, uint32_t address, uint16_t value) {
	(void) gba;
	if (!_tapEnabled() || !_hookCtx || !_hookCtx->sh) {
		return;
	}
	if (address < REG_SIOMULTI0 || address > REG_SIODATA32_HI) {
		return;
	}
	FILE* f = _tapFile(_hookCtx);
	if (!f) {
		return;
	}
	fprintf(f, "read node=%d addr=%03X value=%04X mode=%d ta=%d siocnt=%04X\n",
		_hookCtx->id, address, value,
		(int) _hookCtx->sh->node[_hookCtx->id].mode,
		(int) _hookCtx->sh->transferActive,
		(unsigned) (_hookCtx->sh->node[_hookCtx->id].siocnt & 0xFFFF));
	fflush(f);
}

static void _pushResult(struct GBASILNode* node) {
	struct GBASILContext* ctx = node->ctx;
	if (node->id != 0 || !ctx->sh) {
		return;
	}
	uint32_t seq = (uint32_t) (ctx->sh->finishSeq + 1);
	struct GBASILResult* r = &ctx->sh->results[seq % GBASIL_RESULT_RING];
	r->seq = seq;
	r->multi[0] = (uint16_t) ctx->sh->multiRecv[0];
	r->multi[1] = (uint16_t) ctx->sh->multiRecv[1];
	r->multi[2] = (uint16_t) ctx->sh->multiRecv[2];
	r->multi[3] = (uint16_t) ctx->sh->multiRecv[3];
	r->siocnt = node->d.p ? node->d.p->siocnt : 0;
	r->mode = (uint16_t) node->mode;
	ctx->sh->finishSeq = (int32_t) seq;
	_tap(ctx, node, "master", (int) seq);
}

/* 记录寄存器写入（只记 SIOCNT / SIOMLT_SEND，用于和 mGBA 的 0x2089 逐拍写入对齐）。 */static void _tapWrite(struct GBASILContext* ctx, struct GBASILNode* node, uint32_t address, uint16_t value) {
	if (!_tapEnabled() || !ctx || !ctx->sh) {
		return;
	}
	if (address != REG_SIOCNT && address != REG_SIOMLT_SEND) {
		return;
	}
	FILE* f = _tapFile(ctx);
	if (!f) {
		return;
	}
	const char* name = address == REG_SIOCNT ? "SIOCNT" : "SIOMLT_SEND";
	fprintf(f, "write node=%d reg=%s value=%04X old=%04X mode=%d ta=%d\n",
		node->id, name, value, node->d.p ? node->d.p->siocnt : 0,
		(int) node->mode, (int) (ctx->sh->transferActive));
	fflush(f);
}

/* 子机补收：即使睡过了几拍，也把 host 已经完成的每一拍按序落下来。 */
static void _drainResults(struct GBASILNode* node) {
	struct GBASILContext* ctx = node->ctx;
	if (!ctx->sh || node->id == 0) {
		return;
	}
	int32_t fin = ctx->sh->finishSeq;
	if (fin <= ctx->appliedSeq) {
		return;
	}
	int32_t start = ctx->appliedSeq;
	if (fin - start > GBASIL_RESULT_RING) {
		start = fin - GBASIL_RESULT_RING;
	}
	struct GBASIO* sio = node->d.p;
	if (!sio) {
		ctx->appliedSeq = fin;
		return;
	}
	for (int32_t s = start + 1; s <= fin; ++s) {
		struct GBASILResult* r = &ctx->sh->results[(uint32_t) s % GBASIL_RESULT_RING];
		if (r->seq != (uint32_t) s || (enum GBASIOMode) r->mode != SIO_MULTI) {
			continue;
		}
		sio->p->memory.io[REG_SIOMULTI0 >> 1] = r->multi[0];
		sio->p->memory.io[REG_SIOMULTI1 >> 1] = r->multi[1];
		sio->p->memory.io[REG_SIOMULTI2 >> 1] = r->multi[2];
		sio->p->memory.io[REG_SIOMULTI3 >> 1] = r->multi[3];
		sio->rcnt |= 1;
		sio->siocnt = GBASIOMultiplayerSetId(GBASIOMultiplayerClearBusy(sio->siocnt), node->id);
		if (GBASIOMultiplayerIsIrq(sio->siocnt)) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
		_tapApplied(ctx, node, (int) s, r);
	}
	ctx->appliedSeq = fin;
	node->transferFinished = true;
}

static void _finishTransfer(struct GBASILNode* node) {
	if (node->transferFinished) {
		return;
	}
	struct GBASILContext* ctx = node->ctx;
	struct GBASIO* sio = node->d.p;
	if (!sio) {
		return;
	}
	switch (node->mode) {
	case SIO_MULTI:
		sio->p->memory.io[REG_SIOMULTI0 >> 1] = (uint16_t) ctx->sh->multiRecv[0];
		sio->p->memory.io[REG_SIOMULTI1 >> 1] = (uint16_t) ctx->sh->multiRecv[1];
		sio->p->memory.io[REG_SIOMULTI2 >> 1] = (uint16_t) ctx->sh->multiRecv[2];
		sio->p->memory.io[REG_SIOMULTI3 >> 1] = (uint16_t) ctx->sh->multiRecv[3];
		sio->rcnt |= 1;
		sio->siocnt = GBASIOMultiplayerClearBusy(sio->siocnt);
		sio->siocnt = GBASIOMultiplayerSetId(sio->siocnt, node->id);
		if (GBASIOMultiplayerIsIrq(sio->siocnt)) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
		break;
	case SIO_NORMAL_8:
		sio->siocnt = GBASIONormalClearStart(sio->siocnt);
		if (node->id) {
			sio->siocnt = GBASIONormalSetSi(sio->siocnt,
				GBASIONormalGetIdleSo(_peerSiocnt(ctx, node->id - 1)));
			sio->p->memory.io[REG_SIODATA8 >> 1] = (uint16_t) (ctx->sh->normalRecv[node->id - 1] & 0xFF);
		} else {
			sio->p->memory.io[REG_SIODATA8 >> 1] = 0xFFFF;
		}
		if (GBASIONormalIsIrq(sio->siocnt)) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
		break;
	case SIO_NORMAL_32:
		sio->siocnt = GBASIONormalClearStart(sio->siocnt);
		if (node->id) {
			sio->siocnt = GBASIONormalSetSi(sio->siocnt,
				GBASIONormalGetIdleSo(_peerSiocnt(ctx, node->id - 1)));
			sio->p->memory.io[REG_SIODATA32_LO >> 1] = (uint16_t) (ctx->sh->normalRecv[node->id - 1] & 0xFFFF);
			sio->p->memory.io[REG_SIODATA32_HI >> 1] = (uint16_t) (ctx->sh->normalRecv[node->id - 1] >> 16);
		} else {
			sio->p->memory.io[REG_SIODATA32_LO >> 1] = 0xFFFF;
			sio->p->memory.io[REG_SIODATA32_HI >> 1] = 0xFFFF;
		}
		if (GBASIONormalIsIrq(sio->siocnt)) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
		break;
	default:
		break;
	}
	node->transferFinished = true;
	ctx->statFinishes++;
	if (node->mode == SIO_MULTI) {
		_tap(ctx, node, "finish", (int) ctx->sh->finishSeq);
	}
	if (node->id == 0 && node->mode == SIO_MULTI) {
		_pushResult(node);
	}
	LST_LOG("finish node=%d mode=%d siocnt=%04X m=%04X,%04X,%04X,%04X", node->id, node->mode,
		sio->siocnt, ctx->sh->multiRecv[0], ctx->sh->multiRecv[1], ctx->sh->multiRecv[2], ctx->sh->multiRecv[3]);
}

static int32_t _masterUpdate(struct GBASILNode* node) {
	struct GBASILContext* ctx = node->ctx;
	struct GBASIO* sio = node->d.p;
	bool needsToWait = false;
	unsigned remoteMask = 0;
	int attached = ctx->sh->attached;
	int attachedMulti = ctx->sh->attachedMulti;

	switch ((enum mLockstepPhase) ctx->sh->transferActive) {
	case TRANSFER_IDLE:
		node->nextEvent += _increment();
		if (node->mode == SIO_MULTI) {
			sio->siocnt = GBASIOMultiplayerSetReady(sio->siocnt, attachedMulti == attached);
		}
		break;
	case TRANSFER_STARTING:
		node->transferFinished = false;
		ctx->sh->transferSeq++;
		ctx->statStarts++;
		switch (node->mode) {
		case SIO_MULTI:
			ctx->sh->multiRecv[0] = node->multiSend;
			/* 不在这里清 0xFFFF：guest 会在 STARTING→FINISHED 之间读 SIOMULTI，
			 * 清掉会让它读到空数据（实测街霸因此一直判“没对端”）。
			 * 预载数据在下面填好后立刻写进寄存器，等 FINISHED 再写一次也无害。 */
			for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
				if (ctx->sh->node[i].present) {
					/* 预载：游戏写 SIOMLT_SEND 的那一刻就已经同步到共享内存。
					 * 母机在 STARTING 直接采这个值，不再等子机跑到位。 */
					ctx->sh->multiRecv[i] = ctx->sh->node[i].multiSend;
				} else {
					ctx->sh->multiRecv[i] = 0xFFFF;
				}
			}
			_tap(ctx, node, "preload", (int) ctx->sh->transferSeq);
			/* 立刻把预载值暴露给 guest：STARTING→FINISHED 之间它就会读 SIOMULTI。 */
			sio->p->memory.io[REG_SIOMULTI0 >> 1] = (uint16_t) ctx->sh->multiRecv[0];
			sio->p->memory.io[REG_SIOMULTI1 >> 1] = (uint16_t) ctx->sh->multiRecv[1];
			sio->p->memory.io[REG_SIOMULTI2 >> 1] = (uint16_t) ctx->sh->multiRecv[2];
			sio->p->memory.io[REG_SIOMULTI3 >> 1] = (uint16_t) ctx->sh->multiRecv[3];
			if (_strictMode()) {
				for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
					if (ctx->sh->node[i].present && !ctx->sh->node[i].remote) {
						remoteMask |= 1u << i;
					}				}
			}
			break;
		case SIO_NORMAL_8:
			ctx->sh->multiRecv[0] = 0xFFFF;
			ctx->sh->normalRecv[0] = sio->p->memory.io[REG_SIODATA8 >> 1] & 0xFF;
			break;
		case SIO_NORMAL_32:
			ctx->sh->multiRecv[0] = 0xFFFF;
			ctx->sh->normalRecv[0] = (uint32_t) sio->p->memory.io[REG_SIODATA32_LO >> 1]
				| ((uint32_t) sio->p->memory.io[REG_SIODATA32_HI >> 1] << 16);
			break;
		default:
			ctx->sh->multiRecv[0] = 0xFFFF;
			break;
		}
		needsToWait = _strictMode();
		ctx->sh->transferActive = TRANSFER_STARTED;
		node->nextEvent += LOCKSTEP_TRANSFER;
		break;
	case TRANSFER_STARTED:
		node->nextEvent += LOCKSTEP_TRANSFER;
		ctx->sh->transferActive = TRANSFER_FINISHING;
		break;
	case TRANSFER_FINISHING:
		node->nextEvent += ctx->sh->transferCycles - 1024;
		/* 收尾等子机：子机必须在 FINISHED 相位里把 SIOMULTI/busy 落下来，
		 * 否则漏拍积累到几十次，游戏就会退回“连接联机线”页。 */
		needsToWait = _strictMode();
		ctx->sh->transferActive = TRANSFER_FINISHED;
		break;
	case TRANSFER_FINISHED:
		_finishTransfer(node);
		node->nextEvent += _increment();
		ctx->sh->transferActive = TRANSFER_IDLE;
		break;
	}

	unsigned mask = remoteMask;
	if (_strictMode()) {
		for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
			if (ctx->sh->node[i].remote) {
				continue;
			}
			if (_peerMode(ctx, i) == node->mode) {
				mask |= 1u << i;
			}
		}
	}
	if (mask) {
		if (needsToWait) {
			_waitOnPlayers(node, mask);
		} else {
			_signalPlayers(node, mask);
		}
	}
	_addCycles(node, 0, node->eventDiff);

	return needsToWait ? 0 : node->nextEvent;
}

static uint32_t _slaveUpdate(struct GBASILNode* node) {
	struct GBASILContext* ctx = node->ctx;
	struct GBASIO* sio = node->d.p;
	int attached = ctx->sh->attached;
	int attachedMode;
	bool signal = false;

	if (node->mode == SIO_MULTI) {
		attachedMode = ctx->sh->attachedMulti;
		sio->siocnt = GBASIOMultiplayerSetReady(sio->siocnt, attachedMode == attached);
	} else {
		attachedMode = ctx->sh->attachedNormal;
	}

	switch ((enum mLockstepPhase) ctx->sh->transferActive) {
	case TRANSFER_IDLE:
		if (attachedMode != attached) {
			_addCycles(node, node->id, _increment());
		}
		break;
	case TRANSFER_STARTING:
	case TRANSFER_FINISHING:
		if (ctx->remote) {
			node->transferFinished = false;
		}
		break;
	case TRANSFER_STARTED:
		if (ctx->remote) {
			node->transferFinished = false;
		}
		if (_unusedCycles(node) > node->eventDiff) {
			break;
		}
		node->transferFinished = false;
		switch (node->mode) {
		case SIO_MULTI:
			sio->rcnt &= ~1;
			/* 不再由子机写 multiRecv（母机在 STARTING 已填好）；但也**不能清成 FFFF**：
			 * guest 会在 STARTED→FINISHED 之间读 SIOMULTI，清掉就到手空数据
			 * （和母机侧同一个坑，实测街霸因此判“没对端”）。直接暴露预载值。 */
			sio->p->memory.io[REG_SIOMULTI0 >> 1] = (uint16_t) ctx->sh->multiRecv[0];
			sio->p->memory.io[REG_SIOMULTI1 >> 1] = (uint16_t) ctx->sh->multiRecv[1];
			sio->p->memory.io[REG_SIOMULTI2 >> 1] = (uint16_t) ctx->sh->multiRecv[2];
			sio->p->memory.io[REG_SIOMULTI3 >> 1] = (uint16_t) ctx->sh->multiRecv[3];
			sio->siocnt = GBASIOMultiplayerFillBusy(sio->siocnt);
			break;
		case SIO_NORMAL_8:
			ctx->sh->multiRecv[node->id] = 0xFFFF;
			ctx->sh->normalRecv[node->id] = sio->p->memory.io[REG_SIODATA8 >> 1] & 0xFF;
			break;
		case SIO_NORMAL_32:
			ctx->sh->multiRecv[node->id] = 0xFFFF;
			ctx->sh->normalRecv[node->id] = (uint32_t) sio->p->memory.io[REG_SIODATA32_LO >> 1]
				| ((uint32_t) sio->p->memory.io[REG_SIODATA32_HI >> 1] << 16);
			break;
		default:
			ctx->sh->multiRecv[node->id] = 0xFFFF;
			break;
		}
		signal = true;
		break;
	case TRANSFER_FINISHED:
		if (_unusedCycles(node) > node->eventDiff) {
			break;
		}
		_finishTransfer(node);
		signal = true;
		break;
	}

	if (signal) {
		_signalPlayers(node, 1u << node->id);
	}
	return 0;
}

static void _processEvents(struct mTiming* timing, void* user, uint32_t cyclesLate) {
	struct GBASILNode* node = user;
	struct GBASILContext* ctx = node->ctx;

	_lock(ctx);
	_drainResults(node);

	int32_t cycles = node->nextEvent;
	node->nextEvent -= cyclesLate;
	node->eventDiff += cyclesLate;
	int attached = ctx->sh->attached;

	if (attached < 2) {
		switch (node->mode) {
		case SIO_MULTI:
			cycles = GBASIOCyclesPerTransfer[GBASIOMultiplayerGetBaud(node->d.p->siocnt)][0];
			break;
		case SIO_NORMAL_8:
		case SIO_NORMAL_32:
			if (node->nextEvent <= 0) {
				cycles = _masterUpdate(node);
				node->eventDiff = 0;
			}
			break;
		default:
			break;
		}
	} else if (node->nextEvent <= 0) {
		if (!node->id) {
			cycles = _masterUpdate(node);
		} else {
			cycles = _slaveUpdate(node);
			cycles += _useCycles(node, node->eventDiff);
		}
		node->eventDiff = 0;
	}

	if (ctx->remote && cycles <= 0) {
		/* 局域网节点不靠母机的周期预算；下一个事件按固定增量排。 */
		cycles = LOCKSTEP_INCREMENT;
	}

	if (cycles > 0) {
		node->nextEvent = 0;
		node->eventDiff += cycles;
		mTimingDeschedule(timing, &node->event);
		mTimingSchedule(timing, &node->event, cycles);
		_unlock(ctx);
		return;
	}

	/* 只有真正在传输相位里才需要周期级阻塞。空闲时（菜单/启动）每 2000
	 * 周期就阻塞等母机，会把两个进程变成高频唤醒；这里空闲直接按
	 * LOCKSTEP_INCREMENT 继续跑。 */
	if (ctx->sh->transferActive == TRANSFER_IDLE) {
		node->nextEvent = 0;
		node->eventDiff += _increment();
		mTimingDeschedule(timing, &node->event);
		mTimingSchedule(timing, &node->event, _increment());
		_unlock(ctx);
		return;
	}

	/* 非严格模式：不再为了等周期而停线程，只按固定增量继续跑；
	 * 数据的正确性由 STARTING 预载 + 相位裁决保证。 */
	if (!_strictMode()) {
		node->nextEvent = 0;
		node->eventDiff += _increment();
		mTimingDeschedule(timing, &node->event);
		mTimingSchedule(timing, &node->event, _increment());
		_unlock(ctx);
		return;
	}

	/* 本节点已经用完母机给的周期（或母机在等子机）。mGBA 里这一步只是
	 * 给核心线程发一个 WAIT 请求，帧末才真正停；跨进程时如果也拖到帧末，
	 * 子机会跑出整整一帧，把 multiRecv 覆写成下一拍的值。这里改成
	 * 立即在命名事件上阻塞，周期级对齐。 */
	node->d.p->p->earlyExit = true;
	node->eventDiff += 1;
	mTimingSchedule(timing, &node->event, 1);
	_unlock(ctx);
	uint64_t blockStart = _nowMs();

	uint64_t deadline = _nowMs() + 2;
	for (;;) {
		_lock(ctx);
		bool mustWait;
		if (!node->id) {
			struct GBASILNodeShared* master = _nodeShared(ctx, 0);
			mustWait = master->waitMask != 0 && master->wantWait;
		} else {
			mustWait = _nodeShared(ctx, node->id)->awake == 0;
		}
		_unlock(ctx);
		if (!mustWait) {
			break;
		}
		if (_nowMs() >= deadline) {
			_lock(ctx);
			if (!node->id) {
				struct GBASILNodeShared* master = _nodeShared(ctx, 0);
				master->waitMask = 0;
				master->wantWait = 0;
				master->awake = 1;
			} else {
				_nodeShared(ctx, node->id)->awake = 1;
			}
			_unlock(ctx);
			LST_LOG("cycle wait timeout node=%d", node->id);
			ctx->statTimeouts++;
			break;
		}
#ifdef _WIN32
		if (ctx->wakeEvent) {
			WaitForSingleObject((HANDLE) ctx->wakeEvent, 5);
		} else {
			Sleep(1);
		}
#endif
	}
	int blockMs = (int) (_nowMs() - blockStart);
	++_statBlockCount;
	_statBlockMs += blockMs;
	if (blockMs > _statBlockMax) {
		_statBlockMax = blockMs;
	}
}

/* ------------------------------------------------------------------ */
/* 原子模式切换（跨进程“模式意图”栅栏）                                 */
/* ------------------------------------------------------------------ */

/*
 * 问题：两个进程各自在 guest 写 RCNT/SIOCNT 的那一刻切模式。一旦一边已经
 * 切走、另一边还停在旧模式，两边会互相等：MULTI 那边读 SD=0 等对端回来，
 * GPIO 那边在等 SI 线电平而对端根本没在驱动它。两边都不再写 RCNT，
 * loads/unloads 不再增长（22:03 日志 loads=18 恒定），约 12 秒判连接失败。
 *
 * 做法：_switchMode 在真正 unload/load 之前调用本钩子，把“我要切到 X”写进
 * 共享块；先到的一边等后到的一边（最多 _modeBarrierMs()），后到的放行并让
 * switchGen++，两边就几乎同时 unload/load。
 *
 * 死锁保护（3.8 的模式栅栏就是缺这些才把探测拖死）：
 *   1. 只在共享相位机 IDLE 时栅栏——传输中一方等另一方会双向死锁；
 *   2. 对端已经切走（mode != oldMode）就直接切，不空等；
 *   3. 必须超时；超时撤销自己的到达并单方面切换；
 *   4. 等待期间不持锁（否则对端写不进 switchArrived）。
 */

static int _presentCount(struct GBASILContext* ctx) {
	int n = 0;
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		if (ctx->sh->node[i].present) {
			++n;
		}
	}
	return n;
}

static int _peersInMode(struct GBASILContext* ctx, enum GBASIOMode mode) {
	int n = 0;
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		if (i == ctx->id || !ctx->sh->node[i].present) {
			continue;
		}
		if ((enum GBASIOMode) ctx->sh->node[i].mode == mode) {
			++n;
		}
	}
	return n;
}

void GBASILModeSwitchHook(struct GBASIO* sio, enum GBASIOMode oldMode, enum GBASIOMode newMode) {
	if (!sio || !_hookCtx || !_atomicModeEnabled() || _modeBarrierMs() <= 0) {
		return;
	}
	struct GBASILContext* ctx = _hookCtx;
	if (!ctx->sh || !ctx->attached || !ctx->ready || ctx->remote) {
		return;
	}

	int32_t gen;
	uint64_t start = _nowMs();
	_lock(ctx);
	if (ctx->sh->transferActive != TRANSFER_IDLE) {
		++ctx->statSwitchSkip;
		_unlock(ctx);
		LST_LOG("switch skip mid-transfer node=%d %d->%d ta=%d", ctx->id, (int) oldMode,
			(int) newMode, (int) ctx->sh->transferActive);
		return;
	}
	int participants = _presentCount(ctx);
	if (participants < 2) {
		_unlock(ctx);
		return;
	}
	if (_peersInMode(ctx, oldMode) == 0) {
		/* 对端已经不在旧模式：它先切了，再等只会把两边拖得更错位。 */
		++ctx->statSwitchSkip;
		_unlock(ctx);
		LST_LOG("switch skip peer-ahead node=%d %d->%d", ctx->id, (int) oldMode, (int) newMode);
		return;
	}

	int32_t myFrame = ctx->sh->node[ctx->id].frame;
	gen = ctx->sh->switchGen;
	ctx->sh->switchMode[ctx->id] = (int32_t) newMode;
	ctx->sh->switchCycle[ctx->id] = (int32_t) mTimingCurrentTime(&sio->p->timing);
	ctx->sh->switchArrived++;
	bool release = ctx->sh->switchArrived >= participants;
	int32_t arrived = ctx->sh->switchArrived;
	if (release) {
		ctx->sh->switchArrived = 0;
		ctx->sh->switchGen++;
	}
	_unlock(ctx);

	if (release) {
		/* 最后一个到达：其它进程已经在等了，我们直接切。 */
		++ctx->statSwitchFast;
		LST_LOG("switch release node=%d %d->%d arrived=%d participants=%d cyc=%u",
			ctx->id, (int) oldMode, (int) newMode, (int) arrived, participants,
			(unsigned) mTimingCurrentTime(&sio->p->timing));
		return;
	}

	/* 等两种放行条件之一：
	 *   a) 对端也到达同一次切换（switchGen 变化）；
	 *   b) 对端的模拟帧追上本机（同帧提交——不依赖对端也来切模式）。
	 * (b) 是为“两边帧差 1~2 帧但游戏只在一边切模式”的情况准备的：
	 *     对端跑到同一帧时会自己做同样的切换，等效于同刻切换。 */
	uint64_t deadline = start + (uint64_t) _modeBarrierMs();
	bool timedOut = false;
	bool framesCaught = false;
	for (;;) {
		_lock(ctx);
		bool done = ctx->sh->switchGen != gen;
		bool caught = true;
		if (!done) {
			for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
				if (i == ctx->id || !ctx->sh->node[i].present || ctx->sh->node[i].remote) {
					continue;
				}
				if (ctx->sh->node[i].frame < myFrame) {
					caught = false;
					break;
				}
			}
		}
		_unlock(ctx);
		if (done) {
			break;
		}
		if (caught) {
			framesCaught = true;
			break;
		}
		uint64_t now = _nowMs();
		if (now >= deadline) {
			timedOut = true;
			break;
		}
#ifdef _WIN32
		DWORD waitMs = (DWORD) (deadline - now);
		if (ctx->wakeEvent) {
			WaitForSingleObject((HANDLE) ctx->wakeEvent, waitMs > 2 ? 2 : waitMs);
		} else {
			Sleep(1);
		}
#endif
	}

	int waited = (int) (_nowMs() - start);
	if (timedOut || framesCaught) {
		/* 没被 switchGen 放行：撤销自己的到达，别把下一次栅栏的计数搞乱。 */
		_lock(ctx);
		if (ctx->sh->switchGen == gen && ctx->sh->switchArrived > 0) {
			ctx->sh->switchArrived--;
		}
		_unlock(ctx);
		if (timedOut) {
			++ctx->statSwitchTimeout;
			LST_LOG("switch timeout node=%d %d->%d waited=%dms gen=%d arrived=%d participants=%d frame=%d",
				ctx->id, (int) oldMode, (int) newMode, waited, (int) gen,
				(int) ctx->sh->switchArrived, participants, (int) myFrame);
		} else {
			++ctx->statSwitchWait;
			LST_LOG("switch same-frame node=%d %d->%d waited=%dms frame=%d cyc=%u", ctx->id,
				(int) oldMode, (int) newMode, waited, (int) myFrame,
				(unsigned) mTimingCurrentTime(&sio->p->timing));
		}
	} else {
		++ctx->statSwitchWait;
		LST_LOG("switch sync node=%d %d->%d waited=%dms cyc=%u", ctx->id, (int) oldMode,
			(int) newMode, waited, (unsigned) mTimingCurrentTime(&sio->p->timing));
	}
	if (waited > ctx->statSwitchMaxMs) {
		ctx->statSwitchMaxMs = waited;
	}
}

/* ------------------------------------------------------------------ */
/* 驱动回调                                                            */
/* ------------------------------------------------------------------ */

static void _resetNodeEvent(struct GBASILNode* node) {
	node->event.context = node;
	node->event.name = node->normalKind ? "GBA SIO Lockstep NORMAL" : "GBA SIO Lockstep MULTI";
	node->event.callback = _processEvents;
	node->event.priority = 0x80;
}

static bool _driverInit(struct GBASIODriver* driver) {
	struct GBASILNode* node = (struct GBASILNode*) driver;
	UNUSED(node);
	return true;
}

/* ------------------------------------------------------------------ */
/* JOYBUS：无设备驱动（从 netlink 引擎原样搬回）                        */
/* ------------------------------------------------------------------ */
/*
 * 游戏在联机页会用 RCNT=0xC000 扫 JOYBUS 端口。没有驱动时 sio.c 的 dummy
 * 分支对 JOYBUS 是 TODO：start 位不落、busy 不消，每次探测都要等 ~500ms
 * 超时（旧 netlink 日志里 516ms 的间隔就是它），几次探测失败游戏就判
 * “没插线”。netlink 版用“立即以 0xFFFF 完成”解决过，锁步版丢了，这里补回。
 */
static bool _joybusInit(struct GBASIODriver* driver) { UNUSED(driver); return true; }
static void _joybusDeinit(struct GBASIODriver* driver) { UNUSED(driver); }
static bool _joybusLoad(struct GBASIODriver* driver) { UNUSED(driver); return true; }
static bool _joybusUnload(struct GBASIODriver* driver) { UNUSED(driver); return true; }
static uint16_t _joybusWrite(struct GBASIODriver* driver, uint32_t address, uint16_t value) {
	struct GBASIO* sio = driver->p;
	if (!sio || address != REG_SIOCNT) {
		return value;
	}
	if (value & 0x0080) {
		sio->p->memory.io[REG_SIODATA32_LO >> 1] = 0xFFFF;
		sio->p->memory.io[REG_SIODATA32_HI >> 1] = 0xFFFF;
		value = (uint16_t) (value & ~0x0080u);
		if (value & 0x4000) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
	}
	return value;
}

static void _driverDeinit(struct GBASIODriver* driver) {
	UNUSED(driver);
}

static bool _driverLoad(struct GBASIODriver* driver) {
	struct GBASILNode* node = (struct GBASILNode*) driver;
	struct GBASILContext* ctx = node->ctx;
	struct GBASIO* sio = driver->p;
	if (!sio || !ctx) {
		return false;
	}
	LST_LOG("driverLoad kind=%s sio->mode=%d nodeId=%d", node->normalKind ? "normal" : "multi",
		(int) sio->mode, node->id);
	node->mode = sio->mode;
	node->id = ctx->id;
	node->nextEvent = 0;
	node->eventDiff = 0;
	node->transferFinished = true;
	node->d.p = sio;
	ctx->active = node;

	_lock(ctx);
	ctx->statLoads++;
	struct GBASILNodeShared* self = _nodeShared(ctx, ctx->id);
	self->present = 1;
	self->mode = node->mode;
	switch (node->mode) {
	case SIO_MULTI:
		node->d.writeRegister = _driverWrite;
		if (!ctx->remote) {
			ctx->sh->attachedMulti++;
		}
		sio->siocnt = GBASIOMultiplayerSetSlave(sio->siocnt, node->id > 0);
		sio->siocnt = GBASIOMultiplayerSetReady(sio->siocnt,
			ctx->sh->attachedMulti >= ctx->sh->attached);
		if (node->id) {
			sio->rcnt |= 4;
			sio->siocnt = GBASIOMultiplayerFillSlave(sio->siocnt);
			/* 子机接入：清掉母机的 slave 位 */
			ctx->sh->node[0].siocnt &= ~4;
		} else {
			sio->rcnt &= ~4;
			sio->siocnt = GBASIOMultiplayerClearSlave(sio->siocnt);
		}
		break;
	case SIO_NORMAL_8:
	case SIO_NORMAL_32:
		node->d.writeRegister = _driverWrite;
		if (!ctx->remote) {
			ctx->sh->attachedNormal++;
		}
		if (ctx->sh->attachedNormal > node->id + 1 && node->id > 0) {
			sio->siocnt = GBASIONormalSetSi(sio->siocnt,
				GBASIONormalGetIdleSo(_peerSiocnt(ctx, node->id - 1)));
		} else {
			sio->siocnt = GBASIONormalClearSi(sio->siocnt);
		}
		break;
	default:
		node->d.writeRegister = NULL;
		break;
	}
	_flushNode(ctx, node);
	_unlock(ctx);

	/* GPIO/UART/JOYBUS 不是锁步模式：绝不能挂一个每 1 周期触发的事件，
	 * 否则模拟器会被自己的 timing 回调拖死（表现为开机白屏）。 */
	if (node->mode != SIO_MULTI && node->mode != SIO_NORMAL_8 && node->mode != SIO_NORMAL_32) {
		LST_LOG("load node=%d mode=%d (not link mode; idle)", node->id, node->mode);
		return true;
	}

	mTimingSchedule(&sio->p->timing, &node->event, 0);
	LST_LOG("load node=%d mode=%d wr=%p siocnt=%04X attached=%d am=%d an=%d",
		node->id, node->mode, (void*) node->d.writeRegister, sio->siocnt, ctx->sh->attached,
		ctx->sh->attachedMulti, ctx->sh->attachedNormal);
	return true;
}

static bool _driverUnload(struct GBASIODriver* driver) {
	struct GBASILNode* node = (struct GBASILNode*) driver;
	struct GBASILContext* ctx = node->ctx;
	struct GBASIO* sio = driver->p;
	if (!ctx) {
		return true;
	}
	node->mode = sio ? sio->mode : node->mode;

	_lock(ctx);
	ctx->statUnloads++;
	switch (node->mode) {
	case SIO_MULTI:
		if (!ctx->remote && ctx->sh->attachedMulti > 0) {
			ctx->sh->attachedMulti--;
		}
		break;
	case SIO_NORMAL_8:
	case SIO_NORMAL_32:
		if (!ctx->remote && ctx->sh->attachedNormal > 0) {
			ctx->sh->attachedNormal--;
		}
		break;
	default:
		break;
	}

	if (mTimingIsScheduled(&sio->p->timing, &node->event)) {
		node->eventDiff -= node->event.when - mTimingCurrentTime(&sio->p->timing);
		mTimingDeschedule(&sio->p->timing, &node->event);
	}

	_finishTransfer(node);

	if (!node->id) {
		ctx->sh->transferActive = TRANSFER_IDLE;
	} else {
		struct GBASILNodeShared* master = _nodeShared(ctx, 0);
		master->waitMask &= ~(1 << node->id);
		if (!master->waitMask && master->wantWait) {
			master->wantWait = 0;
			master->awake = 1;
			_wake(ctx, 0);
		}
	}

	node->mode = SIO_GPIO;
	ctx->sh->node[ctx->id].mode = SIO_GPIO;
	_flushNode(ctx, node);
	if (ctx->active == node) {
		ctx->active = NULL;
	}
	_unlock(ctx);

	LST_LOG("unload node=%d attached=%d am=%d an=%d", node->id, ctx->sh->attached,
		ctx->sh->attachedMulti, ctx->sh->attachedNormal);
	return true;
}

static void _rescheduleNow(struct GBASILNode* node) {
	struct mTiming* timing = &node->d.p->p->timing;
	if (mTimingIsScheduled(timing, &node->event)) {
		node->eventDiff -= node->event.when - mTimingCurrentTime(timing);
		mTimingDeschedule(timing, &node->event);
	}
	mTimingSchedule(timing, &node->event, 0);
}

static uint16_t _driverWrite(struct GBASIODriver* driver, uint32_t address, uint16_t value) {
	struct GBASILNode* node = (struct GBASILNode*) driver;
	struct GBASILContext* ctx = node->ctx;
	struct GBASIO* sio = driver->p;
	if (!ctx || !sio) {
		return value;
	}
	LST_LOG("write reg=%03X node=%d kind=%s mode=%d value=%04X old=%04X", address, node->id,
		node->normalKind ? "normal" : "multi", node->mode, value, sio->siocnt);
	_tapWrite(ctx, node, address, value);

	_lock(ctx);

	if (address == REG_SIOCNT) {
		LST_LOG("write SIOCNT node=%d kind=%s mode=%d value=%04X old=%04X", node->id,
			node->normalKind ? "normal" : "multi", node->mode, value, sio->siocnt);
		if (node->mode == SIO_MULTI) {
			int attached = ctx->sh->attached;
			sio->siocnt = GBASIOMultiplayerSetSlave(sio->siocnt, node->id || attached < 2);
			if ((value & 0x0080) && ctx->sh->transferActive == TRANSFER_IDLE) {
				if (!node->id && attached > 1 && GBASIOMultiplayerIsReady(sio->siocnt)) {
					LST_LOG("start node=%d siocnt=%04X attached=%d", node->id, sio->siocnt, attached);
					ctx->sh->transferActive = TRANSFER_STARTING;
					ctx->sh->transferCycles = GBASIOCyclesPerTransfer[
						GBASIOMultiplayerGetBaud(sio->siocnt)][attached - 1];
					if (_strictMode() && _xferDouble()) {
						/* 跨进程时子机可能正好在两帧之间；把一拍拉长，保证
						 * 每个相位它都有机会收尾（真机不需要，这是调度补偿）。 */
						ctx->sh->transferCycles *= 2;
					}
					_rescheduleNow(node);
				}
			}
			value &= 0xFF83;
			value |= sio->siocnt & 0x00FC;
			sio->siocnt = value;
			if (ctx->remote && node->id && (value & 0x0080)) {
				/* 局域网子机：真机的 busy 由母机时钟落下；这里先挂住，
				 * 等 host 快照里的 FINISHED 再到 _slaveUpdate 里清。 */
				sio->siocnt = GBASIOMultiplayerFillBusy(sio->siocnt);
				node->transferFinished = false;
			}
		} else if (node->mode == SIO_NORMAL_8 || node->mode == SIO_NORMAL_32) {
			int attached = ctx->sh->attachedNormal;
			value &= 0xFF8B;
			if (node->id > 0) {
				value = GBASIONormalSetSi(value,
					GBASIONormalGetIdleSo(_peerSiocnt(ctx, node->id - 1)));
			} else {
				value = GBASIONormalClearSi(value);
			}
			/* NORMAL 是菊花链：把 SO 传给下一台 */
			if (node->id < 3 && attached > node->id + 1
					&& ctx->sh->transferActive == TRANSFER_IDLE) {
				struct GBASILNodeShared* next = _nodeShared(ctx, node->id + 1);
				next->siocnt = GBASIONormalSetSi((uint16_t) next->siocnt,
					GBASIONormalGetIdleSo(value));
			}
			if ((value & 0x0081) == 0x0081 && !node->id) {
				int32_t cycles;
				if (value & 2) {
					cycles = 8 * 8;
				} else {
					cycles = 64 * 8;
				}
				if (value & 0x1000) {
					cycles *= 4;
				}
				if (ctx->sh->transferActive == TRANSFER_IDLE) {
					ctx->sh->transferActive = TRANSFER_STARTING;
					ctx->sh->transferCycles = cycles;
					_rescheduleNow(node);
				} else {
					value &= ~0x0080;
				}
			}
			sio->siocnt = value;
		} else {
			/* UART / JOYBUS / GPIO：不参与锁步 */
			return value;
		}
	} else if (address == REG_SIOMLT_SEND) {
		node->multiSend = value;
		ctx->sh->node[ctx->id].multiSend = value;
	} else if (address == REG_SIODATA32_LO) {
		node->data32 = (node->data32 & 0xFFFF0000u) | value;
		ctx->sh->node[ctx->id].data32 = node->data32;
	} else if (address == REG_SIODATA32_HI) {
		node->data32 = (node->data32 & 0xFFFFu) | ((uint32_t) value << 16);
		ctx->sh->node[ctx->id].data32 = node->data32;
	} else if (address == REG_SIODATA8) {
		node->data8 = value & 0xFF;
		ctx->sh->node[ctx->id].data8 = node->data8;
	}

	_flushNode(ctx, node);
	_unlock(ctx);
	return value;
}

/* ------------------------------------------------------------------ */
/* 会话生命周期                                                        */
/* ------------------------------------------------------------------ */

static void _setError(struct GBASILContext* ctx, const char* msg) {
	snprintf(ctx->error, sizeof(ctx->error), "%s", msg ? msg : "unknown");
	LST_LOG("error: %s", ctx->error);
}

static bool _ensureHostObjects(struct GBASILContext* ctx) {
#ifdef _WIN32
	char name[128];
	_baseName(ctx, name, sizeof(name));
	ctx->mapping = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0,
		sizeof(struct GBASILShared), name);
	if (!ctx->mapping) {
		_setError(ctx, "CreateFileMapping failed");
		return false;
	}
	DWORD err = GetLastError();
	bool existing = err == ERROR_ALREADY_EXISTS;
	ctx->sh = (struct GBASILShared*) MapViewOfFile((HANDLE) ctx->mapping,
		FILE_MAP_ALL_ACCESS, 0, 0, sizeof(struct GBASILShared));
	if (!ctx->sh) {
		_setError(ctx, "MapViewOfFile failed");
		return false;
	}
	if (existing && ctx->sh->magic == GBASIL_MAGIC && ctx->sh->hostPid > 0
			&& ctx->sh->hostPid != (int32_t) GetCurrentProcessId()) {
		int32_t seen = ctx->sh->hostSeen;
		int32_t nowMask = (int32_t) (_nowMs() & 0x7FFFFFFF);
		if (_pidAlive(ctx->sh->hostPid)
				&& (uint32_t) (nowMask - seen) < 30000) {
			_setError(ctx, "another live host is using this port");
			return false;
		}
		/* 旧 host 已经退出：直接接管并清空会话，允许重载/重开。 */
		LST_LOG("take over stale session pid=%d", (int) ctx->sh->hostPid);
	}
	memset((void*) ctx->sh, 0, sizeof(struct GBASILShared));
	ctx->sh->magic = GBASIL_MAGIC;
	ctx->sh->version = GBASIL_VERSION;
	ctx->sh->attached = 0;
	ctx->sh->nextId = 1;
	ctx->sh->transferActive = TRANSFER_IDLE;
	ctx->sh->hostPid = (int32_t) GetCurrentProcessId();
	ctx->sh->hostSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);

	_mutexName(ctx, name, sizeof(name));
	ctx->mutex = CreateMutexA(NULL, FALSE, name);
	if (!ctx->mutex) {
		_setError(ctx, "CreateMutex failed");
		return false;
	}
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		ctx->peerEvents[i] = _openEvent(ctx, i);
	}
	ctx->wakeEvent = ctx->peerEvents[0];

	ctx->id = 0;
	ctx->host = true;
	ctx->attached = true;
	_lock(ctx);
	_attachNodeShared(ctx);
	ctx->sh->attached++;
	_unlock(ctx);
	return true;
#else
	(void) ctx;
	return false;
#endif
}

static bool _joinOpen(struct GBASILContext* ctx, int timeoutMs) {
#ifdef _WIN32
	char name[128];
	uint64_t deadline = _nowMs() + (uint64_t) timeoutMs;
	for (;;) {
		_baseName(ctx, name, sizeof(name));
		ctx->mapping = OpenFileMappingA(FILE_MAP_ALL_ACCESS, FALSE, name);
		if (ctx->mapping) {
			break;
		}
		if (_nowMs() >= deadline) {
			_setError(ctx, "link host not found (shared memory)");
			return false;
		}
		Sleep(10);
	}
	ctx->sh = (struct GBASILShared*) MapViewOfFile((HANDLE) ctx->mapping,
		FILE_MAP_ALL_ACCESS, 0, 0, sizeof(struct GBASILShared));
	if (!ctx->sh) {
		_setError(ctx, "MapViewOfFile failed");
		return false;
	}
	while (ctx->sh->magic != GBASIL_MAGIC || ctx->sh->version != GBASIL_VERSION) {
		if (_nowMs() >= deadline) {
			_setError(ctx, "link session is not initialized");
			return false;
		}
		Sleep(5);
	}
	if (ctx->sh->hostPid > 0 && !_pidAlive(ctx->sh->hostPid)) {
		_setError(ctx, "host process is gone; start a new host");
		return false;
	}

	_mutexName(ctx, name, sizeof(name));
	ctx->mutex = CreateMutexA(NULL, FALSE, name);
	if (!ctx->mutex) {
		_setError(ctx, "CreateMutex failed");
		return false;
	}
	WaitForSingleObject((HANDLE) ctx->mutex, INFINITE);
	/* 清掉上一次失败/崩溃留下的子机节点，否则新 join 会占不到槽。 */
	int32_t nowMask = (int32_t) (_nowMs() & 0x7FFFFFFF);
	for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
		if (!ctx->sh->node[i].present || !ctx->sh->node[i].lastSeen) {
			continue;
		}
		if ((uint32_t) (nowMask - ctx->sh->node[i].lastSeen) <= 30000) {
			continue;
		}
		int mode = ctx->sh->node[i].mode;
		if (mode == SIO_MULTI) {
			if (ctx->sh->attachedMulti > 0) ctx->sh->attachedMulti--;
		} else if (mode == SIO_NORMAL_8 || mode == SIO_NORMAL_32) {
			if (ctx->sh->attachedNormal > 0) ctx->sh->attachedNormal--;
		}
		ctx->sh->node[i].present = 0;
		ctx->sh->node[i].remote = 0;
		ctx->sh->node[i].mode = SIO_GPIO;
		ctx->sh->node[i].lastSeen = 0;
	}
	int present = 1;
	for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
		if (ctx->sh->node[i].present) {
			++present;
		}
	}
	ctx->sh->attached = present;
	int id = -1;
	for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
		if (!ctx->sh->node[i].present) {
			id = i;
			break;
		}
	}
	if (id < 0) {
		ReleaseMutex((HANDLE) ctx->mutex);
		_setError(ctx, "link session is full (4 players)");
		return false;
	}
	ctx->id = id;
	ctx->host = false;
	ctx->attached = true;
	_attachNodeShared(ctx);
	ctx->localFrame = ctx->sh->frameSeq;
	ctx->sh->node[ctx->id].frameAck = ctx->localFrame;
	ctx->appliedSeq = ctx->sh->finishSeq;
	ctx->sh->attached++;
	ReleaseMutex((HANDLE) ctx->mutex);

	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		ctx->peerEvents[i] = _openEvent(ctx, i);
	}
	ctx->wakeEvent = ctx->peerEvents[ctx->id];
	return true;
#else
	(void) ctx;
	(void) timeoutMs;
	return false;
#endif
}

bool GBASILCreate(struct GBASILContext* ctx, int port, bool host, const char* address) {
	memset(ctx, 0, sizeof(*ctx));
	ctx->port = port > 0 && port <= 65535 ? port : 12345;
	if (address) {
		snprintf(ctx->address, sizeof(ctx->address), "%s", address);
	} else {
		snprintf(ctx->address, sizeof(ctx->address), "127.0.0.1");
	}
	ctx->multi.ctx = ctx;
	ctx->multi.normalKind = false;
	ctx->multi.mode = SIO_GPIO;
	ctx->normal.ctx = ctx;
	ctx->normal.normalKind = true;
	ctx->normal.mode = SIO_GPIO;
	ctx->active = NULL;
	ctx->multi.d.init = _driverInit;
	ctx->multi.d.deinit = _driverDeinit;
	ctx->multi.d.load = _driverLoad;
	ctx->multi.d.unload = _driverUnload;
	ctx->multi.d.writeRegister = _driverWrite;
	ctx->normal.d = ctx->multi.d;
	_resetNodeEvent(&ctx->multi);
	_resetNodeEvent(&ctx->normal);
	/* JOYBUS 无设备驱动（不参与锁步，只让探测立刻返回） */
	ctx->joybus.init = _joybusInit;
	ctx->joybus.deinit = _joybusDeinit;
	ctx->joybus.load = _joybusLoad;
	ctx->joybus.unload = _joybusUnload;
	ctx->joybus.writeRegister = _joybusWrite;

	bool ok;
	if (host) {
		ok = _ensureHostObjects(ctx);
		if (ok) {
			/* 本机共享内存已经建好；同时开 TCP 监听，让局域网设备也能加入。 */
			GBASILRemoteHost(ctx, ctx->port);
		}
	} else {
		ok = GBASILRemoteJoin(ctx, ctx->address, ctx->port);
	}
	if (!ok) {
		GBASILDestroy(ctx);
		return false;
	}
	ctx->ready = true;
	LST_LOG("session ready host=%d id=%d port=%d", (int) host, ctx->id, ctx->port);
	return true;
}

void GBASILDestroy(struct GBASILContext* ctx) {
	if (!ctx) {
		return;
	}
	if (_hookCtx == ctx) {
		_hookCtx = NULL;
	}
	GBASILRemoteStop(ctx);
	if (ctx->sh) {
		_lock(ctx);
		struct GBASILNodeShared* self = _nodeShared(ctx, ctx->id);
		if (self->present) {
			self->present = 0;
			if (ctx->sh->attached > 0) {
				ctx->sh->attached--;
			}
			if (!ctx->id) {
				ctx->sh->transferActive = TRANSFER_IDLE;
				ctx->sh->hostPid = 0;
				ctx->sh->hostSeen = 0;
			}
			ctx->sh->epoch++;
		}
		_unlock(ctx);
	}
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		_closeHandle(&ctx->peerEvents[i]);
	}
	_closeHandle(&ctx->wakeEvent);
	_closeHandle(&ctx->mutex);
#ifdef _WIN32
	if (ctx->remote && ctx->sh) {
		free(ctx->sh);
		ctx->sh = NULL;
	}
	if (ctx->sh) {
		UnmapViewOfFile((void*) ctx->sh);
	}
	if (ctx->mapping) {
		CloseHandle((HANDLE) ctx->mapping);
	}
#endif
	ctx->sh = NULL;
	ctx->mapping = NULL;
	ctx->ready = false;
	ctx->attached = false;
}

bool GBASILAttach(struct GBASILContext* ctx, struct GBASIO* sio) {
	if (!ctx || !ctx->sh || !sio) {
		return false;
	}
	ctx->multi.d.p = sio;
	ctx->normal.d.p = sio;
	/* 原子模式切换：让 sio.c 在每次 unload/load 之前先和本进程的锁步上下文
	 * 对一次表（等对端也到同一次切换）。 */
	_hookCtx = ctx;
	sio->modeSwitchHook = GBASILModeSwitchHook;
	GBASIOSetDriver(sio, &ctx->multi.d, SIO_MULTI);
	GBASIOSetDriver(sio, &ctx->normal.d, SIO_NORMAL_8);
	/* JOYBUS 放在 MULTI/NORMAL 之后挂：此时 activeDriver 已是 multi，
	 * 不会因为 “activeDriver == 空槽位” 这个等价判断把 JOYBUS 变成活动驱动。 */
	ctx->joybus.p = sio;
	GBASIOSetDriver(sio, &ctx->joybus, SIO_JOYBUS);
	return true;
}

int GBASILService(struct GBASILContext* ctx, int timeoutMs) {
	if (!ctx || !ctx->sh) {
		return 0;
	}
	uint64_t deadline = _nowMs() + (uint64_t) timeoutMs;
	for (;;) {
		_lock(ctx);
		int attached = ctx->sh->attached;
		int state;
		if (attached >= 2) {
			state = 4; /* READY */
		} else if (ctx->host) {
			state = 1; /* LISTENING */
		} else {
			state = 3; /* HANDSHAKE */
		}
		_unlock(ctx);
		if (state == 4 || _nowMs() >= deadline) {
			return state;
		}
		if (!ctx->host) {
			/* join 已经 attach 上了，等别的玩家 */
		}
#ifdef _WIN32
		Sleep(2);
#endif
	}
}

int GBASILFrame(struct GBASILContext* ctx, int frame, int timeoutMs) {
	(void) frame;
	if (!ctx || !ctx->sh || !ctx->ready) {
		return 0;
	}
	if (!ctx->reapAt || _nowMs() - ctx->reapAt >= 1000) {
		ctx->reapAt = _nowMs();
		_reapStale(ctx);
	}
	_statusLog(ctx);
	uint64_t start = _nowMs();
	if (ctx->remote) {
		/* 局域网节点跟随 host 的帧号；本机 join 只做周期锁步，不参与帧号。 */
		uint64_t deadline = start + 250;
		static int _dbgRemote;
		if (_dbgRemote < 5) {
			++_dbgRemote;
			_lock(ctx);
			LST_LOG("remote GBASILFrame host=%d local=%d", (int) ctx->sh->frameSeq, (int) ctx->localFrame);
			_unlock(ctx);
		}
		for (;;) {
			_lock(ctx);
			int32_t hostFrame = ctx->sh->frameSeq;
			if (hostFrame > ctx->localFrame) {
				ctx->localFrame = hostFrame;
				ctx->sh->node[ctx->id].frameAck = hostFrame;
				_unlock(ctx);
				LST_LOG("remote frame=%d", hostFrame);
				int waited = (int) (_nowMs() - start);
				_frameStat(waited);
				return waited;
			}
			_unlock(ctx);
			if (_nowMs() >= deadline) {
				int waited = (int) (_nowMs() - start);
				_frameStat(waited);
				return waited;
			}
#ifdef _WIN32
			if (ctx->wakeEvent) {
				WaitForSingleObject((HANDLE) ctx->wakeEvent, 3);
			} else {
				Sleep(1);
			}
#else
			break;
#endif
		}
	}

	/* 本机节点沿用原来的等待路径（host/join 都推进帧号）。 */
	int32_t fs;
	_lock(ctx);
	fs = ++ctx->sh->frameSeq;
	/* 心跳：游戏在标题/菜单里可能几十秒不碰 SIO，这时 _flushNode 不跑，
	 * 对端的 lastSeen 会变旧，30 秒看门狗就会把还活着的对端当死节点清掉
	 * （实测标题页停留 36 秒 att 2→1→0，前端报连接断开）。每帧戳一次。 */
	ctx->sh->node[ctx->id].lastSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
	/* 帧号：诊断两进程的模拟时间差（联机准备页掉对端就是先从这里看）。 */
	ctx->sh->node[ctx->id].frame = frame;
	if (!ctx->id) {
		ctx->sh->hostSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
	}
	_unlock(ctx);

	/* 帧锁：等对端的模拟帧追到本机 1 帧以内。没有它，两边各按 60fps 自己跑，
	 * 时间差会累积到 3~5 帧（实测 50~80ms），游戏握手对不齐 → 掉对端。
	 * 超时/对端在切模式时让开，绝不死等。 */
	if (_frameLockEnabled() && _frameLockMs() > 0) {
		uint64_t flStart = _nowMs();
		uint64_t flDeadline = flStart + (uint64_t) _frameLockMs();
		for (;;) {
			bool ok = true;
			_lock(ctx);
			if (ctx->sh->switchArrived > 0) {
				/* 有节点正在切模式：让开，别和它抢时序。 */
				ok = true;
			} else {
				for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
					if (i == ctx->id || !ctx->sh->node[i].present || ctx->sh->node[i].remote) {
						continue;
					}
					if (ctx->sh->node[i].frame < frame - 1) {
						ok = false;
						break;
					}
				}
			}
			_unlock(ctx);
			if (ok) {
				break;
			}
			uint64_t now = _nowMs();
			if (now >= flDeadline) {
				++ctx->statFrameLockTimeout;
				break;
			}
#ifdef _WIN32
			DWORD waitMs = (DWORD) (flDeadline - now);
			if (ctx->wakeEvent) {
				WaitForSingleObject((HANDLE) ctx->wakeEvent, waitMs > 2 ? 2 : waitMs);
			} else {
				Sleep(1);
			}
#endif
		}
		int flWait = (int) (_nowMs() - flStart);
		if (flWait > 0) {
			++ctx->statFrameLockWait;
			if (flWait > ctx->statFrameLockMaxMs) {
				ctx->statFrameLockMaxMs = flWait;
			}
		}
	}

	static int32_t _lastLoggedFrame;
	if (fs != _lastLoggedFrame && (fs & 63) == 0) {
		_lastLoggedFrame = fs;
		_lock(ctx);
		LST_LOG("host frame=%d remote=%d ack=%d", fs, (int) ctx->sh->node[1].present,
			(int) ctx->sh->node[1].frameAck);
		_unlock(ctx);
	}
	uint64_t deadline = start + (uint64_t) (timeoutMs > 0 ? timeoutMs : 25);
	for (;;) {
		bool ok = true;
		_lock(ctx);
		for (int i = 1; i < GBASIL_MAX_PLAYERS; ++i) {
			if (ctx->sh->node[i].present && ctx->sh->node[i].remote
					&& ctx->sh->node[i].lastSeen
					&& ctx->sh->node[i].frameAck < fs) {
				ok = false;
				break;
			}
		}
		_unlock(ctx);
		if (ok || _nowMs() >= deadline) {
			break;
		}
#ifdef _WIN32
		Sleep(1);
#endif
	}

	uint64_t startWait = start;
	uint64_t deadline2 = start + (uint64_t) (timeoutMs > 2 ? 2 : timeoutMs);
	for (;;) {
		_lock(ctx);
		struct GBASILNodeShared* master = _nodeShared(ctx, 0);
		struct GBASILNodeShared* self = _nodeShared(ctx, ctx->id);
		bool active = _strictMode() && ctx->sh->transferActive != TRANSFER_IDLE;
		if (!active) {
			/* 空闲帧不应该等：残留的 waitMask/awake 会让每帧白等 25ms。 */
			master->waitMask = 0;
			master->wantWait = 0;
			master->awake = 1;
			self->awake = 1;
		}
		bool isMaster = ctx->id == 0;
		bool mustWait = active && ((isMaster && master->waitMask != 0 && master->wantWait)
			|| (self->awake == 0));
		int32_t wm = master->waitMask;
		_unlock(ctx);
		if (!mustWait) {
			break;
		}
		uint64_t now = _nowMs();
		if (now >= deadline2) {
			_lock(ctx);
			if (master->waitMask != 0) {
				master->waitMask = 0;
				master->wantWait = 0;
				master->awake = 1;
			}
			self->awake = 1;
			_unlock(ctx);
			LST_LOG("frame timeout node=%d wm=%X", ctx->id, wm);
			ctx->statTimeouts++;
			break;
		}
#ifdef _WIN32
		DWORD waitMs = (DWORD) (deadline2 - now);
		if (ctx->wakeEvent) {
			WaitForSingleObject((HANDLE) ctx->wakeEvent, waitMs > 50 ? 50 : waitMs);
		} else {
			Sleep(waitMs > 2 ? 2 : waitMs);
		}
#endif
	}
	int waited = (int) (_nowMs() - startWait);
	_frameStat(waited);
	return waited;
}

const char* GBASILGetError(struct GBASILContext* ctx) {
	return ctx ? ctx->error : "no context";
}

/* ------------------------------------------------------------------ */
/* 局域网桥接：把共享块按帧镜像到对端（下一阶段实现）                  */
/* ------------------------------------------------------------------ */

#define GBASIL_NET_MAGIC "RTLK"
#define GBASIL_NET_VERSION GBASIL_VERSION
enum {
	GBASIL_PKT_HELLO = 1,
	GBASIL_PKT_WELCOME = 2,
	GBASIL_PKT_SNAPSHOT = 3,
	GBASIL_PKT_NODE = 4,
	GBASIL_PKT_BYE = 5,
};

struct GBASILNetHeader {
	char magic[4];
	uint8_t version;
	uint8_t type;
	uint8_t node;
	uint8_t flags;
	uint32_t seq;
};

struct GBASILNetSnapshot {
	struct GBASILNetHeader h;
	struct GBASILShared sh;
};

struct GBASILNetNode {
	struct GBASILNetHeader h;
	struct GBASILNodeShared node;
	int32_t multiRecv;
	int32_t normalRecv;
	int32_t signalMask;
};

static Socket _ctxClient(struct GBASILContext* ctx, int slot) {
	return (Socket) (uintptr_t) ctx->clients[slot];
}

static void _setClient(struct GBASILContext* ctx, int slot, Socket s) {
	ctx->clients[slot] = (void*) (uintptr_t) s;
}

static bool _sendAll(Socket s, const void* data, size_t size) {
	const uint8_t* p = data;
	size_t off = 0;
	uint64_t deadline = _nowMs() + 1000;
	while (off < size) {
		ssize_t sent = SocketSend(s, p + off, size - off);
		if (sent > 0) {
			off += (size_t) sent;
			continue;
		}
		if (!SocketWouldBlock()) {
			return false;
		}
		if (_nowMs() >= deadline) {
			return false;
		}
#ifdef _WIN32
		Sleep(1);
#endif
	}
	return true;
}

static bool _recvAll(Socket s, void* data, size_t size, int timeoutMs) {
	uint8_t* p = data;
	size_t off = 0;
	uint64_t deadline = _nowMs() + (uint64_t) timeoutMs;
	while (off < size) {
		ssize_t got = SocketRecv(s, p + off, size - off);
		if (got > 0) {
			off += (size_t) got;
			continue;
		}
		if (got == 0) {
			return false;
		}
		if (!SocketWouldBlock()) {
			return false;
		}
		if (_nowMs() >= deadline) {
			return false;
		}
#ifdef _WIN32
		Sleep(1);
#endif
	}
	return true;
}

static void _hostAdjustMode(struct GBASILContext* ctx, int oldMode, int newMode) {
	struct GBASILShared* sh = ctx->sh;
	if (oldMode == newMode) {
		return;
	}
	switch (oldMode) {
	case SIO_MULTI:
		if (sh->attachedMulti > 0) {
			sh->attachedMulti--;
		}
		break;
	case SIO_NORMAL_8:
	case SIO_NORMAL_32:
		if (sh->attachedNormal > 0) {
			sh->attachedNormal--;
		}
		break;
	default:
		break;
	}
	switch (newMode) {
	case SIO_MULTI:
		sh->attachedMulti++;
		break;
	case SIO_NORMAL_8:
	case SIO_NORMAL_32:
		sh->attachedNormal++;
		break;
	default:
		break;
	}
}

static void _hostApplyNode(struct GBASILContext* ctx, const struct GBASILNetNode* msg) {
	int id = msg->h.node;
	if (id < 1 || id >= GBASIL_MAX_PLAYERS) {
		return;
	}
	_lock(ctx);
	struct GBASILNodeShared* n = &ctx->sh->node[id];
	int oldMode = n->mode;
	n->present = 1;
	n->remote = 1;
	n->id = id;
	n->mode = msg->node.mode;
	n->siocnt = msg->node.siocnt;
	n->rcnt = msg->node.rcnt;
	n->multiSend = msg->node.multiSend;
	n->data32 = msg->node.data32;
	n->data8 = msg->node.data8;
	n->frameAck = msg->node.frameAck;
	n->lastSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
	_hostAdjustMode(ctx, oldMode, n->mode);
	if (ctx->sh->transferActive == TRANSFER_STARTING
			|| ctx->sh->transferActive == TRANSFER_STARTED) {
		ctx->sh->multiRecv[id] = msg->multiRecv;
		ctx->sh->normalRecv[id] = (uint32_t) msg->normalRecv;
		struct GBASILNodeShared* master = &ctx->sh->node[0];
		master->waitMask &= ~(1 << id);
		if (!master->waitMask && master->wantWait) {
			master->wantWait = 0;
			master->awake = 1;
			_wake(ctx, 0);
		}
	}
	if (msg->signalMask) {
		struct GBASILNodeShared* master = &ctx->sh->node[0];
		master->waitMask &= ~msg->signalMask;
		if (!master->waitMask && master->wantWait) {
			master->wantWait = 0;
			master->awake = 1;
			_wake(ctx, 0);
		}
	}
	_unlock(ctx);
}

static void _hostDropClient(struct GBASILContext* ctx, int slot) {
	Socket s = _ctxClient(ctx, slot);
	if (!SOCKET_FAILED(s)) {
		SocketClose(s);
	}
	_setClient(ctx, slot, INVALID_SOCKET);
	ctx->netLen[slot] = 0;
	int id = slot + 1;
	_lock(ctx);
	struct GBASILNodeShared* n = &ctx->sh->node[id];
	if (n->present) {
		_hostAdjustMode(ctx, n->mode, SIO_GPIO);
		n->present = 0;
		n->remote = 0;
		n->mode = SIO_GPIO;
		if (ctx->sh->attached > 0) {
			ctx->sh->attached--;
		}
		if (!ctx->id && ctx->sh->transferActive != TRANSFER_IDLE) {
			ctx->sh->transferActive = TRANSFER_IDLE;
		}
	}
	_unlock(ctx);
}

static void _hostSendSnapshot(struct GBASILContext* ctx) {
	struct GBASILNetSnapshot snap;
	_lock(ctx);
	memcpy(&snap.sh, (const void*) ctx->sh, sizeof(struct GBASILShared));
	_unlock(ctx);
	memcpy(snap.h.magic, GBASIL_NET_MAGIC, 4);
	snap.h.version = GBASIL_NET_VERSION;
	snap.h.type = GBASIL_PKT_SNAPSHOT;
	snap.h.node = 0;
	snap.h.flags = 0;
	snap.h.seq = (uint32_t) _nowMs();
	for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
		Socket s = _ctxClient(ctx, i);
		if (SOCKET_FAILED(s)) {
			continue;
		}
		if (!_sendAll(s, &snap, sizeof(snap))) {
			_hostDropClient(ctx, i);
		}
	}
}

static void _hostHandlePacket(struct GBASILContext* ctx, int slot, const uint8_t* data, size_t size) {
	if (size < sizeof(struct GBASILNetHeader)) {
		return;
	}
	const struct GBASILNetHeader* h = (const struct GBASILNetHeader*) data;
	if (memcmp(h->magic, GBASIL_NET_MAGIC, 4) || h->version != GBASIL_NET_VERSION) {
		return;
	}
	if (h->type == GBASIL_PKT_NODE && size >= sizeof(struct GBASILNetNode)) {
		_hostApplyNode(ctx, (const struct GBASILNetNode*) data);
	} else if (h->type == GBASIL_PKT_BYE) {
		_hostDropClient(ctx, slot);
	}
}

#ifdef _WIN32
static DWORD WINAPI _hostThread(LPVOID arg) {
	struct GBASILContext* ctx = arg;
	uint64_t nextSnapshot = 0;
	int32_t lastFrame = -1;
	while (!ctx->bridgeStop) {
		Socket reads[GBASIL_MAX_PLAYERS];
		int n = 0;
		Socket listener = (Socket) (uintptr_t) ctx->listener;
		if (!SOCKET_FAILED(listener)) {
			reads[n++] = listener;
		}
		for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
			Socket s = _ctxClient(ctx, i);
			if (!SOCKET_FAILED(s)) {
				reads[n++] = s;
			}
		}
		int ready = n ? SocketPoll((size_t) n, reads, NULL, NULL, 5) : 0;
		if (ready > 0) {
			for (int r = 0; r < ready; ++r) {
				Socket s = reads[r];
				if (s == listener) {
					struct Address addr;
					Socket client = SocketAccept(listener, &addr);
					if (SOCKET_FAILED(client)) {
						continue;
					}
					int slot = -1;
					for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
						if (SOCKET_FAILED(_ctxClient(ctx, i))) {
							slot = i;
							break;
						}
					}
					if (slot < 0) {
						SocketClose(client);
						continue;
					}
					SocketSetBlocking(client, false);
					_setClient(ctx, slot, client);
					ctx->netLen[slot] = 0;
					int id = slot + 1;
					_lock(ctx);
					struct GBASILNodeShared* node = &ctx->sh->node[id];
					if (!node->present) {
						node->present = 1;
						node->remote = 1;
						node->id = id;
						node->mode = SIO_GPIO;
						node->siocnt = 0;
						node->rcnt = 0;
						node->multiSend = 0;
						node->awake = 1;
						node->lastSeen = (int32_t) (_nowMs() & 0x7FFFFFFF);
						ctx->sh->attached++;
					}
					_unlock(ctx);
					struct GBASILNetSnapshot snap;
					_lock(ctx);
					memcpy(&snap.sh, (const void*) ctx->sh, sizeof(struct GBASILShared));
					_unlock(ctx);
					memcpy(snap.h.magic, GBASIL_NET_MAGIC, 4);
					snap.h.version = GBASIL_NET_VERSION;
					snap.h.type = GBASIL_PKT_WELCOME;
					snap.h.node = (uint8_t) id;
					snap.h.flags = 0;
					snap.h.seq = 0;
					_sendAll(client, &snap, sizeof(snap));
					LST_LOG("lan accept slot=%d id=%d", slot, id);
					continue;
				}
				for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
					if (_ctxClient(ctx, i) != s) {
						continue;
					}
					for (;;) {
						int room = (int) sizeof(ctx->netBuf[i]) - ctx->netLen[i];
						if (room <= 0) {
							ctx->netLen[i] = 0;
							room = (int) sizeof(ctx->netBuf[i]);
						}
						ssize_t got = SocketRecv(s, ctx->netBuf[i] + ctx->netLen[i], room);
						if (got > 0) {
							ctx->netLen[i] += (int) got;
							for (;;) {
								int len = ctx->netLen[i];
								if (len < (int) sizeof(struct GBASILNetHeader)) {
									break;
								}
								struct GBASILNetHeader* h = (struct GBASILNetHeader*) ctx->netBuf[i];
								size_t need = h->type == GBASIL_PKT_NODE
									? sizeof(struct GBASILNetNode)
									: sizeof(struct GBASILNetHeader);
								if ((size_t) len < need) {
									break;
								}
								_hostHandlePacket(ctx, i, ctx->netBuf[i], need);
								memmove(ctx->netBuf[i], ctx->netBuf[i] + need, (size_t) (len - (int) need));
								ctx->netLen[i] = len - (int) need;
							}
							continue;
						}
						if (got == 0) {
							_hostDropClient(ctx, i);
						}
						break;
					}
				}
			}
		}
		uint64_t now = _nowMs();
		int32_t fs = ctx->sh->frameSeq;
		if (now >= nextSnapshot || fs != lastFrame) {
			nextSnapshot = now + 8;
			lastFrame = fs;
			_hostSendSnapshot(ctx);
		}
	}
	ctx->bridgeDead = 1;
	return 0;
}
#endif

bool GBASILRemoteHost(struct GBASILContext* ctx, int port) {
#ifdef _WIN32
	SocketSubsystemInit();
	Socket listener = SocketOpenTCP(port, NULL);
	if (SOCKET_FAILED(listener) || SOCKET_FAILED(SocketListen(listener, 4))) {
		_setError(ctx, "LAN listen failed");
		return false;
	}
	SocketSetBlocking(listener, false);
	ctx->listener = (void*) (uintptr_t) listener;
	for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
		_setClient(ctx, i, INVALID_SOCKET);
	}
	ctx->bridgeStop = 0;
	ctx->bridgeThread = CreateThread(NULL, 0, _hostThread, ctx, 0, NULL);
	if (!ctx->bridgeThread) {
		_setError(ctx, "LAN thread failed");
		return false;
	}
	LST_LOG("lan host listening port=%d", port);
	return true;
#else
	(void) ctx;
	(void) port;
	return false;
#endif
}

static void _remoteApplySnapshot(struct GBASILContext* ctx, const struct GBASILShared* snap) {
	_lock(ctx);
	bool newTransfer = snap->transferSeq != ctx->sh->transferSeq;
	ctx->sh->attached = snap->attached;
	ctx->sh->attachedMulti = snap->attachedMulti;
	ctx->sh->attachedNormal = snap->attachedNormal;
	ctx->sh->transferActive = snap->transferActive;
	ctx->sh->transferCycles = snap->transferCycles;
	ctx->sh->transferSeq = snap->transferSeq;
	ctx->sh->frameSeq = snap->frameSeq;
	memcpy((void*) ctx->sh->multiRecv, (const void*) snap->multiRecv, sizeof(ctx->sh->multiRecv));
	memcpy((void*) ctx->sh->normalRecv, (const void*) snap->normalRecv, sizeof(ctx->sh->normalRecv));
	for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
		if (i == ctx->id) {
			ctx->sh->node[i].present = snap->node[i].present;
			ctx->sh->node[i].remote = 1;
		} else {
			memcpy((void*) &ctx->sh->node[i], (const void*) &snap->node[i], sizeof(struct GBASILNodeShared));
		}
	}
	struct GBASILNodeShared* master = &ctx->sh->node[0];
	if (!master->waitMask && master->wantWait) {
		master->wantWait = 0;
		master->awake = 1;
	}
	if (newTransfer) {
		struct GBASILNode* node = _nodeForMode(ctx, (enum GBASIOMode) ctx->sh->node[ctx->id].mode);
		if (node->d.p && !node->transferFinished) {
			_finishTransfer(node);
		}
	}
	_unlock(ctx);
	if (ctx->wakeEvent) {
#ifdef _WIN32
		SetEvent((HANDLE) ctx->wakeEvent);
#endif
	}
}

#ifdef _WIN32
static DWORD WINAPI _remoteThread(LPVOID arg) {
	struct GBASILContext* ctx = arg;
	uint64_t nextSend = 0;
	while (!ctx->bridgeStop) {
		uint64_t now = _nowMs();
		if (now >= nextSend || ctx->dirty) {
			nextSend = now + 5;
			ctx->dirty = 0;
			struct GBASILNetNode msg;
			memcpy(msg.h.magic, GBASIL_NET_MAGIC, 4);
			msg.h.version = GBASIL_NET_VERSION;
			msg.h.type = GBASIL_PKT_NODE;
			msg.h.node = (uint8_t) ctx->id;
			msg.h.flags = 0;
			msg.h.seq = (uint32_t) now;
			_lock(ctx);
			memcpy(&msg.node, (const void*) &ctx->sh->node[ctx->id], sizeof(struct GBASILNodeShared));
			msg.node.present = 1;
			msg.node.remote = 1;
			msg.multiRecv = ctx->sh->multiRecv[ctx->id];
			msg.normalRecv = ctx->sh->normalRecv[ctx->id];
			msg.signalMask = 0;
			_unlock(ctx);
			Socket s = (Socket) (uintptr_t) ctx->clients[0];
			if (SOCKET_FAILED(s) || !_sendAll(s, &msg, sizeof(msg))) {
				ctx->bridgeDead = 1;
				break;
			}
		}
		Socket s = (Socket) (uintptr_t) ctx->clients[0];
		Socket reads[1] = { s };
		int ready = SOCKET_FAILED(s) ? 0 : SocketPoll(1, reads, NULL, NULL, 5);
		if (ready > 0 && reads[0] == s) {
			int room = (int) sizeof(ctx->netBuf[0]) - ctx->netLen[0];
			if (room <= 0) {
				ctx->netLen[0] = 0;
				room = (int) sizeof(ctx->netBuf[0]);
			}
			ssize_t got = SocketRecv(s, ctx->netBuf[0] + ctx->netLen[0], room);
			if (got > 0) {
				ctx->netLen[0] += (int) got;
				for (;;) {
					int len = ctx->netLen[0];
					if (len < (int) sizeof(struct GBASILNetHeader)) {
						break;
					}
					struct GBASILNetHeader* h = (struct GBASILNetHeader*) ctx->netBuf[0];
					if (h->type != GBASIL_PKT_SNAPSHOT
							|| (size_t) len < sizeof(struct GBASILNetSnapshot)) {
						break;
					}
					_remoteApplySnapshot(ctx, &((struct GBASILNetSnapshot*) ctx->netBuf[0])->sh);
					memmove(ctx->netBuf[0], ctx->netBuf[0] + sizeof(struct GBASILNetSnapshot),
						(size_t) (len - (int) sizeof(struct GBASILNetSnapshot)));
					ctx->netLen[0] = len - (int) sizeof(struct GBASILNetSnapshot);
				}
			} else if (got == 0) {
				ctx->bridgeDead = 1;
				break;
			}
		}
		if (ctx->bridgeWake) {
			WaitForSingleObject((HANDLE) ctx->bridgeWake, 2);
		}
	}
	ctx->bridgeDead = 1;
	return 0;
}
#endif

static bool _remoteJoin(struct GBASILContext* ctx, const char* address, int port) {
#ifdef _WIN32
	SocketSubsystemInit();
	struct Address addr;
	if (SocketResolveHost(address, &addr)) {
		_setError(ctx, "LAN resolve failed");
		return false;
	}
	Socket s = SocketConnectTCP(port, &addr);
	if (SOCKET_FAILED(s)) {
		_setError(ctx, "LAN connect failed");
		return false;
	}
	SocketSetBlocking(s, false);
	struct GBASILNetHeader hello;
	memcpy(hello.magic, GBASIL_NET_MAGIC, 4);
	hello.version = GBASIL_NET_VERSION;
	hello.type = GBASIL_PKT_HELLO;
	hello.node = 0;
	hello.flags = 0;
	hello.seq = 0;
	if (!_sendAll(s, &hello, sizeof(hello))) {
		SocketClose(s);
		_setError(ctx, "LAN hello failed");
		return false;
	}
	struct GBASILNetSnapshot snap;
	if (!_recvAll(s, &snap, sizeof(snap), 5000)
			|| memcmp(snap.h.magic, GBASIL_NET_MAGIC, 4)
			|| snap.h.type != GBASIL_PKT_WELCOME) {
		SocketClose(s);
		_setError(ctx, "LAN welcome failed");
		return false;
	}
	ctx->id = snap.h.node;
	if (ctx->id < 1 || ctx->id >= GBASIL_MAX_PLAYERS) {
		ctx->id = 1;
	}
	ctx->host = false;
	ctx->remote = true;
	ctx->attached = true;
	ctx->sh = (struct GBASILShared*) calloc(1, sizeof(struct GBASILShared));
	if (!ctx->sh) {
		SocketClose(s);
		_setError(ctx, "LAN out of memory");
		return false;
	}
	memcpy((void*) ctx->sh, &snap.sh, sizeof(struct GBASILShared));
	ctx->localFrame = snap.sh.frameSeq;
	ctx->sh->node[ctx->id].mode = SIO_GPIO;
	ctx->sh->node[ctx->id].siocnt = 0;
	ctx->sh->node[ctx->id].rcnt = 0;
	ctx->sh->node[ctx->id].present = 1;
	ctx->sh->node[ctx->id].remote = 1;
	ctx->sh->node[ctx->id].frameAck = ctx->localFrame;

	ctx->mutex = CreateMutexA(NULL, FALSE, NULL);
	ctx->wakeEvent = CreateEventA(NULL, FALSE, FALSE, NULL);
	ctx->bridgeWake = CreateEventA(NULL, FALSE, FALSE, NULL);
	for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
		_setClient(ctx, i, INVALID_SOCKET);
	}
	_setClient(ctx, 0, s);
	ctx->bridgeStop = 0;
	ctx->bridgeThread = CreateThread(NULL, 0, _remoteThread, ctx, 0, NULL);
	if (!ctx->bridgeThread) {
		SocketClose(s);
		_setError(ctx, "LAN thread failed");
		return false;
	}
	LST_LOG("lan join id=%d host=%s:%d", ctx->id, address, port);
	return true;
#else
	(void) ctx;
	(void) address;
	(void) port;
	return false;
#endif
}

bool GBASILRemoteJoin(struct GBASILContext* ctx, const char* address, int port) {
	bool forceTcp = getenv("RETROTOOL_LS_FORCE_TCP") != NULL;
	if (!forceTcp) {
		if (_joinOpen(ctx, 600)) {
			return true;
		}
#ifdef _WIN32
		if (ctx->sh) {
			UnmapViewOfFile((void*) ctx->sh);
			ctx->sh = NULL;
		}
		if (ctx->mapping) {
			CloseHandle((HANDLE) ctx->mapping);
			ctx->mapping = NULL;
		}
		if (ctx->mutex) {
			_closeHandle(&ctx->mutex);
		}
		if (ctx->wakeEvent) {
			_closeHandle(&ctx->wakeEvent);
		}
		for (int i = 0; i < GBASIL_MAX_PLAYERS; ++i) {
			_closeHandle(&ctx->peerEvents[i]);
		}
#endif
	}
	return _remoteJoin(ctx, address, port);
}

void GBASILRemoteStop(struct GBASILContext* ctx) {
	if (!ctx) {
		return;
	}
	ctx->bridgeStop = 1;
#ifdef _WIN32
	if (ctx->bridgeThread) {
		WaitForSingleObject((HANDLE) ctx->bridgeThread, 500);
		CloseHandle((HANDLE) ctx->bridgeThread);
		ctx->bridgeThread = NULL;
	}
	for (int i = 0; i < GBASIL_MAX_PLAYERS - 1; ++i) {
		Socket s = _ctxClient(ctx, i);
		if (!SOCKET_FAILED(s)) {
			SocketClose(s);
			_setClient(ctx, i, INVALID_SOCKET);
		}
	}
	if (ctx->listener) {
		SocketClose((Socket) (uintptr_t) ctx->listener);
		ctx->listener = NULL;
	}
	if (ctx->bridgeWake) {
		_closeHandle(&ctx->bridgeWake);
	}
#endif
}
