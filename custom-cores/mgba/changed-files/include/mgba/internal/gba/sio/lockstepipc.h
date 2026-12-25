/* Copyright (c) 2013-2015 Jeffrey Pfau
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */
#ifndef GBA_SIO_LOCKSTEPIPC_H
#define GBA_SIO_LOCKSTEPIPC_H

#include <mgba-util/common.h>

CXX_GUARD_START

#include <mgba/core/lockstep.h>
#include <mgba/core/timing.h>
#include <mgba/internal/gba/sio.h>

/*
 * RetroTool: mGBA 独立版的 GBA 联机是“单进程、多核、共享内存锁步”
 * （GBASIOLockstep + mLockstep，见 src/gba/sio/lockstep.c）。
 * RetroTool 的每个游戏窗口是独立进程，不能共享 C 指针，所以这里把
 * GBASIOLockstep 的共享状态放进一块命名共享内存，把 mLockstep 的
 * wait/signal 换成命名事件：
 *
 *   - attached / transferActive / transferCycles / multiRecv[] 在共享内存；
 *   - 每个节点自己的 siocnt / rcnt / mode / SIOMLT_SEND 在共享内存有一份；
 *   - 母机 addCycles() 写各子机的 cyclesPosted 并 SetEvent 唤醒；
 *   - 子机 useCycles() 减到 0 就把 awake 置 0，帧末由前端阻塞在命名事件上。
 *
 * 状态机的阶段（IDLE/STARTING/STARTED/FINISHING/FINISHED）与 mGBA 的
 * lockstep.c 逐条对应，只把“读对端寄存器”改成读共享内存。
 *
 * 本机联机用共享内存；局域网传输层在 lockstepipc.c 的远端模式里实现
 * （见 GBASILSetRemote / GBASILRemote*）。
 */

#define GBASIL_MAX_PLAYERS MAX_GBAS
#define GBASIL_VERSION 4
#define GBASIL_MAGIC 0x4C535049u /* 'LSPI' */
#define GBASIL_RESULT_RING 128

struct GBASILResult {
	uint32_t seq;
	uint16_t multi[GBASIL_MAX_PLAYERS];
	uint16_t siocnt;
	uint16_t mode;
	uint16_t pad;
};

enum GBASILNodeFlag {
	GBASIL_NODE_PRESENT = 1,
	GBASIL_NODE_READY = 2,
};

struct GBASILNodeShared {
	volatile int32_t present;
	volatile int32_t id;
	volatile int32_t mode;
	volatile int32_t siocnt;
	volatile int32_t rcnt;
	volatile int32_t multiSend;
	volatile int32_t data32;
	volatile int32_t data8;
	volatile int32_t cyclesPosted;
	volatile int32_t waitMask;
	volatile int32_t awake;
	volatile int32_t wantWait;
	volatile int32_t lastSeen;
	volatile int32_t remote;
	volatile int32_t frameAck;
	volatile int32_t frame;          /* 本进程的模拟帧号（诊断两进程帧差/漂移） */
};

struct GBASILShared {
	volatile int32_t magic;
	volatile int32_t version;
	volatile int32_t attached;
	volatile int32_t nextId;
	volatile int32_t transferActive;
	volatile int32_t transferCycles;
	volatile int32_t transferId;
	volatile int32_t transferSeq;
	volatile int32_t attachedMulti;
	volatile int32_t attachedNormal;
	volatile int32_t epoch;
	volatile int32_t frameSeq;
	volatile int32_t finishSeq;
	volatile int32_t hostPid;
	volatile int32_t hostSeen;
	struct GBASILResult results[GBASIL_RESULT_RING];
	volatile int32_t multiRecv[GBASIL_MAX_PLAYERS];
	volatile int32_t normalRecv[GBASIL_MAX_PLAYERS];
	struct GBASILNodeShared node[GBASIL_MAX_PLAYERS];

	/* 原子模式切换：所有节点“模式意图”的会合点（sio.c 的 _switchMode 之前）。
	 * 每个节点到达时把目标模式写进 switchMode[id] 并让 switchArrived++，
	 * 最后一个到达者把 switchArrived 清零、switchGen++ 放行，
	 * 其余节点等到 switchGen 变化再真正 unload/load——两边就在同一时刻切模式。 */
	volatile int32_t switchGen;
	volatile int32_t switchArrived;
	volatile int32_t switchMode[GBASIL_MAX_PLAYERS];
	volatile int32_t switchCycle[GBASIL_MAX_PLAYERS];
};

struct GBASILContext;

struct GBASILNode {
	struct GBASIODriver d;
	struct GBASILContext* ctx;
	struct mTimingEvent event;
	volatile int32_t nextEvent;
	int32_t eventDiff;
	int id;
	enum GBASIOMode mode;
	bool transferFinished;
	bool normalKind;
	uint16_t multiSend;
	uint32_t data32;
	uint16_t data8;
};

struct GBASILContext {
	struct GBASILShared* sh;
	void* mapping;
	void* mutex;
	void* wakeEvent;          /* local node 的唤醒事件 */
	void* peerEvents[GBASIL_MAX_PLAYERS];
	int id;
	bool host;
	bool attached;
	bool ready;
	bool remote;              /* 局域网：共享块由桥接线程维护 */
	int port;
	char error[128];
	char address[64];

	struct GBASILNode multi;
	struct GBASILNode normal;
	struct GBASILNode* active;
	/* JOYBUS 无设备驱动：只让 start/busy 立刻落下，避免每次探测等 ~500ms。 */
	struct GBASIODriver joybus;

	/* 局域网桥接（GBASILRemote*）使用 */
	void* bridgeThread;
	void* bridgeWake;
	void* listener;
	void* clients[GBASIL_MAX_PLAYERS];
	int clientCount;
	void* netMutex;
	uint8_t netBuf[GBASIL_MAX_PLAYERS][768];
	int netLen[GBASIL_MAX_PLAYERS];
	volatile int32_t bridgeStop;
	volatile int32_t bridgeDead;
	volatile int32_t dirty;
	volatile int32_t localFrame;
	uint32_t statLoads;
	uint32_t statUnloads;
	uint32_t statStarts;
	uint32_t statFinishes;
	uint32_t statTimeouts;
	/* 原子模式切换统计（诊断用，本进程视角） */
	uint32_t statSwitchWait;      /* 进入栅栏等待的次数 */
	uint32_t statSwitchFast;      /* 栅栏放行（到达时对端已在）的次数 */
	uint32_t statSwitchTimeout;   /* 栅栏超时、单方面切换的次数 */
	uint32_t statSwitchSkip;      /* 传输中/对端不在场，跳过栅栏的次数 */
	int32_t statSwitchMaxMs;      /* 单次栅栏最长等待（毫秒） */
	uint32_t statFrameLockWait;   /* 帧锁等待次数 */
	uint32_t statFrameLockTimeout;/* 帧锁超时次数（对端没追上来） */
	int32_t statFrameLockMaxMs;   /* 单次帧锁最长等待（毫秒） */
	uint64_t statusAt;
	uint64_t reapAt;
	int32_t appliedSeq;
};

/* 创建/销毁。host=true 时创建共享内存；否则先找本机共享内存，找不到再连局域网。 */
bool GBASILCreate(struct GBASILContext*, int port, bool host, const char* address);
void GBASILDestroy(struct GBASILContext*);

/* 把多路/普通模式的 SIO 驱动挂到某个节点上（内部调用 GBASIOSetDriver）。 */
bool GBASILAttach(struct GBASILContext*, struct GBASIO* sio);

/* 前端等连接：返回和 GBASIONetlinkConnectionState 相同的编号（4=READY）。 */
int GBASILService(struct GBASILContext*, int timeoutMs);

/* 帧末锁步：必要时阻塞，返回实际等待的毫秒数。 */
int GBASILFrame(struct GBASILContext*, int frame, int timeoutMs);

/* 局域网：把共享块镜像到远端主机。host 侧监听，join 侧连接。 */
bool GBASILRemoteHost(struct GBASILContext*, int port);
bool GBASILRemoteJoin(struct GBASILContext*, const char* address, int port);
void GBASILRemoteStop(struct GBASILContext*);

const char* GBASILGetError(struct GBASILContext*);

/* 原子模式切换：由 sio->modeSwitchHook 调用（GBASILAttach 装好）。
 * 在对端到达同一次模式切换前最多等 RETROTOOL_LS_MODE_BARRIER_MS（默认 8ms），
 * 然后单方面切换；RETROTOOL_LS_ATOMIC_MODE=0 可关掉做 A/B 对照。 */
void GBASILModeSwitchHook(struct GBASIO* sio, enum GBASIOMode oldMode, enum GBASIOMode newMode);

/* 逐拍抓包的“读”钩子（RETROTOOL_LS_SIOTAP=1 才写文件）：由 GBAIORead 调用，
 * 记录 guest 实际读到的 SIO 寄存器值。未开抓包时是空操作。 */
void GBASILTapRead(struct GBA* gba, uint32_t address, uint16_t value);

CXX_GUARD_END

#endif
