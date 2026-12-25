/* SPDX-License-Identifier: MPL-2.0 */
#ifndef GBA_SIO_NETLINK_H
#define GBA_SIO_NETLINK_H

#include <mgba-util/common.h>

CXX_GUARD_START

#include <mgba/core/timing.h>
#include <mgba/internal/gba/sio.h>
#include <mgba-util/socket.h>
#define GBA_NETLINK_FRAME_SIZE 28
#define GBA_NETLINK_TX_CAPACITY 256
#define GBAS_NETLINK_RX_CAPACITY 64

enum GBASIONetlinkRole {
	GBA_NETLINK_HOST = 0,
	GBA_NETLINK_JOIN = 1,
};

enum GBASIONetlinkConnectionState {
	GBA_NETLINK_DISCONNECTED = 0,
	GBA_NETLINK_LISTENING,
	GBA_NETLINK_CONNECTING,
	GBA_NETLINK_HANDSHAKE,
	GBA_NETLINK_READY,
	GBA_NETLINK_ERROR,
};

enum GBASIONetlinkTransferState {
	GBA_NETLINK_IDLE = 0,
	GBA_NETLINK_HOST_WAIT_PEER,
	GBA_NETLINK_JOIN_WAIT_CLOCK,
	GBA_NETLINK_TRANSFER,
};

struct GBASIONetlinkTxFrame {
	uint8_t data[GBA_NETLINK_FRAME_SIZE];
};

struct GBASIONetlink;

/* 一根电缆上的一个对端。主机最多接 3 台子机（槽 1..3），子机只有 1 个对端
 * （槽 = 主机下发的 localSlot）。
 *
 * 以前 active/session/peerGp/peerMultiActive 以及收帧缓冲全挂在
 * GBASIONetlink 上，处理额外子机的帧时靠 handlingSlot 把“当前 peer”换进
 * 主结构。三台子机的 MODE/DATA/GP 交错到达时这些字段会互相覆盖：某台子机
 * 的一句 MODE(0)、一个迟到的 DATA 就能把整根电缆的会话状态清掉，主机跑几百
 * 次传输后自己退回 LISTENING 就是这个原因。现在每个 peer 自带一套状态，
 * _handle() 显式接收 peer 指针；只有本机侧（母机一份 / 子机每台一份）的
 * 传输状态留在 GBASIONetlink 里。 */
struct GBASIONetlinkPeer {
	Socket socket;
	bool attached;
	uint16_t slot;                                     /* 1..3，主机自己不算 peer */
	uint8_t rx[GBA_NETLINK_FRAME_SIZE];
	size_t rxSize;
	size_t txOffset;                                   /* 队首帧已发给它的字节数 */
	uint32_t gpSeq;
	uint16_t gp;                                       /* 它最近一次报的 GP 线位 */
	uint64_t seenAt;
	uint64_t txStallSince;                             /* 队首帧在它这儿卡住的起点 */
	uint32_t syncFrame;
	bool multiActive;                                  /* 它当前在 MULTI 里 */
	bool gone;                                         /* 它显式宣布离开 MULTI */
	/* 预载：子机在游戏写 SIOMLT_SEND 的那一刻就把字发过来，不等 START。
	 * 主机开传输时这份字通常已经在手，于是不需要在传输边界冻结等往返——
	 * 这一步等于真机的“移位寄存器在时钟来之前就装好数据”。 */
	uint16_t preloadWord;
	uint64_t preloadAt;                                /* 收到时刻（ms），太旧就不用 */
	bool preloadValid;
};

struct GBASIONetlinkRCNT {
	struct GBASIODriver d;
	struct GBASIONetlink* parent;
};

/* NORMAL8/32 用独立驱动实例：和 MULTI 共用同一个 GBASIODriver 会让
 * GBASIOSetDriver 对同一实例跑两次 init/deinit，把 timing 事件搅乱。 */
/* Joybus port with nothing attached: transfers complete immediately.
 * The game periodically probes it from the link page; leaving the bus busy
 * makes the probe wait for its timeout (~500ms) and retry forever. */
struct GBASIONetlinkJoybus {
	struct GBASIODriver d;
	struct GBASIONetlink* parent;
};

struct GBASIONetlinkNormal {
	struct GBASIODriver d;
	struct GBASIONetlink* parent;
};

struct GBASIONetlink {
	struct GBASIODriver d;
	struct GBASIONetlinkNormal normal;
	struct GBASIONetlinkJoybus joybus;
	struct GBASIONetlinkRCNT rcnt;
	/* NORMAL32/8 位串行（JP 探测、单卡 multiboot、无线适配器都走它） */
	bool normalActive;
	bool normalMaster;
	bool normalPeerReady;
	uint32_t normalSeq;
	uint64_t normalDeadline;
	/* 主机的 NORMAL 传输加一点“节拍”：子机是另一个进程，BIOS 处理一个字
	 * 需要时间；立刻回包会让主机跑在子机前面，multiboot 收尾时子机一直
	 * 回“没准备好”。这里把完成时刻推迟 1ms，等于真机的传输耗时。 */
	uint64_t normalReadyAt;
	uint32_t normalPendingData;
	bool normalPending;
	/* 帧锁步：所有机器共享同一条时间线，模式扫描才不会错开。
	 * 每个 peer 自己记一帧号（在 GBASIONetlinkPeer 里）。 */
	struct mTimingEvent event;
	Socket listener;
	Socket socket;
	struct Address remoteAddress;
	int remotePort;
	enum GBASIONetlinkRole role;
	enum GBASIONetlinkTransferState transferState;
	volatile int connectionState;
	uint32_t session;
	uint32_t sequence;
	uint32_t transferSequence;
	uint16_t received[4];
	uint8_t pendingStart[GBA_NETLINK_FRAME_SIZE];
	bool pendingStartEchoed;
	uint16_t pendingStartEchoWord;
	/* 后台 socket I/O 线程（Windows）：收帧入队，并对 START 立刻回 DATA，
	 * 让主机不用等从机的帧调度。 */
	bool rxEchoValid;
	uint16_t rxEchoWord;
	uint16_t gpLastSent;
	bool ioThreadStarted;
	volatile int ioStop;
	volatile int ioDead;
	void* ioThread;
	void* ioEvent;
	uint8_t ioBuf[GBA_NETLINK_FRAME_SIZE];
	size_t ioBufLen;
	struct GBASIONetlinkRxFrame {
		uint8_t frame[GBA_NETLINK_FRAME_SIZE];
		bool echoed;
		uint16_t echoWord;
	} rxQueue[GBAS_NETLINK_RX_CAPACITY];
	unsigned rxQueueHead;
	unsigned rxQueueCount;
	struct GBASIONetlinkTxFrame tx[GBA_NETLINK_TX_CAPACITY];
	size_t txHead;
	size_t txCount;
	uint64_t lastCycle;
	uint64_t aheadHoldAfterCycle;
	uint64_t nextConnectAttempt;
	uint64_t connectDeadline;
	int32_t linkTime;
	int32_t peerStartTime;
	int32_t transferCycles;
	/* ---- 传输级锁步（B 方案，对应 mGBA 的 GBASIOLockstepCoordinator）----
	 * 每一次 MULTI 传输在本机自己的时钟上正好占 transferCycles：
	 * xferStartCycle 是这次传输开始时的 masterCycles，xferDeadlineCycle 是
	 * 完成边界（= 开始 + transferCycles）。主机跑到边界时如果还没收到对端
	 * DATA 就冻结时钟等（mGBA 在 TRANSFER_FINISHED 里的 WaitOnPlayers），
	 * 子机跑到边界就提交（clear busy + IRQ）。两边都不允许在本次传输没
	 * 收尾时去数下一次，所以序号不会像以前那样各自跑飞。 */
	uint64_t xferStartCycle;
	uint64_t xferDeadlineCycle;
	uint64_t xferStallSince;      /* 墙钟：主机在边界上等对端的起点（0=没在等） */
	uint32_t xferSeq;             /* 本次传输的序号（= transferSequence） */
	bool xferSlotsGrace;          /* 子机：四槽广播没到，正在宽限里等 */
	/* 子机：游戏自上一笔传输之后写过 SIOMLT_SEND / start 位（真机的 SD）。
	 * 母机要等所有子机就绪才发时钟；我们靠“收到 START 先排队、字备好才接受”
	 * 实现同一个约束，不然会锁存到上一轮的字（实测从机发 0000 或同一个字）。 */
	bool joinArmed;
	bool joinEverArmed;                 /* 游戏写过字（开机后第一次就绪） */
	uint64_t joinAcceptFallbackCycle;   /* 游戏一直不写字时的兜底时刻（0=不兜底） */
	uint16_t localGp;
	/* ---- 4 人 hub：一根电缆上最多 4 台机器，主机占槽 0、子机占槽 1..3 ---- */
	struct GBASIONetlinkPeer peers[3];
	uint16_t localSlot;        /* 本机在这根电缆里的槽号：主机 0，子机 1..3 */
	uint16_t slotMask;         /* 本次传输已经收到哪些槽的 DATA */
	uint16_t slotExpect;       /* 本次传输期望哪些槽（含自己） */
	uint64_t slotDeadline;     /* 收不齐就按缺槽 FFFF 收尾的时刻 */
	/* 子机：等主机把四槽广播过来才收尾（真机 busy 要等整帧传完才落）；
	 * 对端不来就用 slotsDeadline 兜底。 */
	bool awaitingSlots;
	uint64_t slotsDeadline;
	/* 子机写 SIOCNT.busy 后的兜底时刻：母机一直不来时钟就自己放开，
	 * 免得游戏永远卡在“等待传输完成”。 */
	uint64_t slaveBusyDeadline;
	/* UART 模式下最近一次收到的字节（真机是异步收，比发出晚一拍） */
	uint16_t uartInbox;
	bool uartInboxValid;
	bool transportActive;
	bool connectingSocket;
	bool closing;
	bool transferActive;
	bool remoteDataReady;
	bool syntheticData;
	bool localDataSent;
	bool sessionLive;
	bool localMultiActive;
	bool gpPrevSi;
	bool gpPrevSiValid;
	bool gpModeActive;
	bool gpSentInitial;
	bool hasPendingStart;
	/* MULTI 的 unload 回调发生在 mGBA 真正切模式之前，那里看不到新模式；
	 * 切到 GPIO（仍是联机线）时不能对外宣布“对端走了”，所以把公告推迟到
	 * 下一次 _process 再按实际模式决定。 */
	bool cableAnnouncePending;
	char lastError[96];
};

void GBASIONetlinkCreate(struct GBASIONetlink*);
void GBASIONetlinkDestroy(struct GBASIONetlink*);
bool GBASIONetlinkHost(struct GBASIONetlink*, int port);
bool GBASIONetlinkJoin(struct GBASIONetlink*, const char* host, int port);
enum GBASIONetlinkConnectionState GBASIONetlinkGetState(const struct GBASIONetlink*);
const char* GBASIONetlinkGetError(const struct GBASIONetlink*);
/* 返回实际等待的毫秒数（调用方用它补 Sleep，避免等音频循环空转导致快进）。 */
int GBASIONetlinkPump(struct GBASIONetlink*, int timeoutMs);
/* 只推进 TCP 连接/握手，不推进模拟时钟：前端在开跑第一帧之前用它等 READY，
 * 让两台机器从第 0 帧同时开始。 */
enum GBASIONetlinkConnectionState GBASIONetlinkService(struct GBASIONetlink*, int timeoutMs);
/* 帧锁步：等到对端也到同一帧；返回实际等待的毫秒数。 */
int GBASIONetlinkSyncFrame(struct GBASIONetlink*, uint32_t frame, int timeoutMs);

CXX_GUARD_END

#endif
