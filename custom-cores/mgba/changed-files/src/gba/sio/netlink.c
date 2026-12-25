/* SPDX-License-Identifier: MPL-2.0 */
#include <mgba/internal/gba/sio/netlink.h>

#include <mgba/internal/gba/gba.h>
#include <mgba/internal/gba/io.h>

#include <time.h>
#include <stdio.h>

#ifdef _WIN32
#include <windows.h>
static uint64_t _diagNowMs(void) {
	return GetTickCount64();
}
/* 鍙湁涓€鍧?GBA锛岄┍鍔ㄦ槸鍗曚緥锛涚敤涓€涓叏灞€閿佷繚鎶?socket 鍙戦€佷笌鏀跺抚闃熷垪銆?*/
static CRITICAL_SECTION _ioLock;
static bool _ioLockReady;
static DWORD WINAPI _ioThreadProc(LPVOID arg);
#else
#include <sys/time.h>
static uint64_t _diagNowMs(void) {
	struct timeval tv;
	gettimeofday(&tv, NULL);
	return (uint64_t) tv.tv_sec * 1000 + tv.tv_usec / 1000;
}
#endif

/* 姣忕涓€琛岀殑鑱旀満閬ユ祴锛屽啓鍒?notes\link-diag-<role>.txt銆?
 * 鍙湪鑱旀満椹卞姩婵€娲绘椂鍐欙紝鐢ㄦ潵瀹氫綅鈥滀富鏈哄崱椤库€濊繖绫婚棶棰樸€?*/
static FILE* _diagFile;
static FILE* _rcntFile;
static FILE* _multiFile;
/* 鍥涙椂闂存埑鍩嬬偣鏂囦欢锛氬彧璁?START/DATA 涓ょ甯х殑瀹為檯鏀跺彂鏃跺埢锛圦PC 寰锛夈€?
 * 鍚屾満澶氳繘绋嬪叡鐢ㄤ竴鍙版満鍣ㄧ殑 QPC锛屽彲浠ョ洿鎺ョ浉鍑忥紝鎷嗗嚭鈥滅綉缁溾€濆拰鈥滆皟搴︹€濆悇鍗犲灏戙€?*/
static FILE* _timeFile;
static unsigned _timeLines;
/* MODE 鍏憡鐨勯噸鎾妭娴侊紙瑙?_process 閲岀殑璇存槑锛夈€?*/
static uint64_t _nextModePublish;
/* 宸插鐞嗙殑鍏ョ珯甯ц鏁帮細_waitForSocket 鐢ㄥ畠鍒ゆ柇鈥滆繖涓€杞湁娌℃湁鐪熺殑鏀跺埌涓滆タ鈥濄€?*/
static unsigned _rxHandled = 0;
static unsigned _rcntThisSecond;
static unsigned _multiThisSecond;
static uint64_t _diagNext;
static unsigned _diagWaits;
static unsigned _diagWaitMs;
static unsigned _diagWaitMax;
static unsigned _diagXfers;
static unsigned _diagHolds;
static unsigned _diagStarts;
static unsigned _diagLatMs;
static unsigned _diagTimeouts;
static unsigned _diagHostStarts;
static unsigned _diagAdvCalls;
static unsigned _diagAdvZero;
static unsigned _diagElapsedMax;
static unsigned _diagHostDataMs;
static unsigned _diagQueueDrops;
static unsigned _diagPreloadUsed;
static unsigned _diagPreloadStale;
static uint64_t _lastFinishAt;
static uint32_t _xferStartCycles;
static unsigned _diagWaitHit;
static unsigned _diagWaitZero;
static unsigned _diagGapMax;
static unsigned _diagNormal;
static uint32_t _diagNSend;
static uint32_t _diagNRecv;
static uint16_t _tapSend[8];
static uint16_t _tapRecv[8];
static unsigned _tapHead;
static uint64_t _diagLastCall;
static uint64_t _hostStartAt;
static uint64_t _diagStartAt;
static uint64_t _hostWaitSince;

/* 浜嬩欢鐜舰缂撳啿锛氳褰曟渶杩戠殑 SIOCNT/RCNT 鍐欏叆銆佸畬鎴愩€佹敹甯с€佺姸鎬佸彉鍖栵紝
 * 鏂紑/鍗歌浇鏃朵竴娆℃€у啓鍒?notes\link-trace-<role>.txt銆?*/
#define NETLINK_TRACE_CAP 512
struct NetlinkTraceEvent {
	uint8_t type;
	uint16_t a;
	uint16_t b;
};
static struct NetlinkTraceEvent _traceRing[NETLINK_TRACE_CAP];
static unsigned _traceHead;
static unsigned _traceCount;
static char _diagDir[520];

/* peer 鐘舵€佸湪涓嬮潰瀹氫箟锛岃瘖鏂?鏀跺抚瑕佺敤锛屽厛澹版槑銆?*/
static int _livePeers(const struct GBASIONetlink*);
static int _attachedPeers(const struct GBASIONetlink*);

#define NETLINK_PROTOCOL 6
/* 鍚庡彴 I/O 绾跨▼瀹為獙锛?026-10-30 鍌嶆櫄锛夛細浼氬湪 START 鍒拌揪鏃剁珛鍒诲洖 DATA銆?
 * 瀹炴祴涓绘満涓嶅啀绛変粠鏈猴紝浣嗕富鏈轰細鍐插埌浠庢満娓告垙鍓嶉潰锛堜粠鏈轰竴甯у彧鏉ュ緱鍙婂鐞?
 * 8 涓紶杈撻噷鐨?1~2 涓級锛屼紶杈撶巼浠?414/s 鎺夊埌 220/s锛岃€屼笖浠庢満娓告垙浼氭紡鎺?
 * 浼犺緭锛坰tarts 61 vs xfers 220锛夈€傛祦鎺у繀椤荤敱鈥滅瓑浠庢満娓告垙鈥濇潵淇濊瘉锛屾墍浠?
 * 榛樿鍏虫帀锛岀暀缁欎互鍚庡仛鈥滀粠鏈虹敱閾捐矾鏃堕挓椹卞姩鈥濇椂鍐嶅惎鐢ㄣ€?*/
#define NETLINK_IO_THREAD 0
#define NETLINK_ACTIVE_POLL_CYCLES 64
#define NETLINK_HANDSHAKE_POLL_CYCLES 1024
#define NETLINK_IDLE_POLL_CYCLES (GBA_ARM7TDMI_FREQUENCY / (60 * 64))
#define NETLINK_CONNECT_RETRY_CYCLES (GBA_ARM7TDMI_FREQUENCY / 2)
#define NETLINK_MAX_CLOCK_AHEAD ((int32_t) (3 * (GBA_ARM7TDMI_FREQUENCY / 60)))
#define NETLINK_AHEAD_GRACE_CYCLES (GBA_ARM7TDMI_FREQUENCY / 60)

/* 瀛愭満鏃ュ織鏂囦欢鍚嶅悗缂€锛? 鍙板瓙鏈哄悇寮€涓€涓繘绋嬶紝鍚屽悕鏂囦欢浼氫簰鐩歌鐩栵紝
 * 鎷垮埌 WELCOME 鐭ラ亾鑷繁鏄嚑鍙锋Ы浠ュ悗缁?2/3 鍙峰姞 -sN銆?*/
static char _diagSlotTag[16];

static void _diagOpen(const struct GBASIONetlink* net, const char* tag) {
	const char* role = net->role == GBA_NETLINK_HOST ? "host" : "join";
	char path[520];
#ifdef _WIN32
	/* 鐢?exe 鎵€鍦ㄧ洰褰曪紝鑰屼笉鏄?CWD / 鐜鍙橀噺锛氱幆澧冨彉閲忚法 CRT 涓嶅彲闈?*/
	char exePath[520];
	DWORD n = GetModuleFileNameA(NULL, exePath, sizeof(exePath));
	if (n > 0 && n < sizeof(exePath)) {
		char* slash = strrchr(exePath, '\\');
		if (slash) {
			*slash = '\0';
		}
		snprintf(_diagDir, sizeof(_diagDir), "%s\\notes", exePath);
		snprintf(path, sizeof(path), "%s\\notes\\link-diag-%s%s.txt", exePath, role, tag);
	} else {
		snprintf(_diagDir, sizeof(_diagDir), "notes");
		snprintf(path, sizeof(path), "notes\\link-diag-%s%s.txt", role, tag);
	}
#else
	const char* home = getenv("RETROTOOL_HOME");
	if (home && home[0]) {
		snprintf(_diagDir, sizeof(_diagDir), "%s\\notes", home);
		snprintf(path, sizeof(path), "%s\\notes\\link-diag-%s%s.txt", home, role, tag);
	} else {
		snprintf(path, sizeof(path), "notes\\link-diag-%s%s.txt", role, tag);
	}
#endif
	_diagFile = fopen(path, "w");
	_diagNext = _diagNowMs() + 1000;
	if (_diagFile) {
		fprintf(_diagFile, "# role=%s%s\n", role, tag);
		/* 涓€鐪肩湅鍑鸿窇鐨勬槸鍝鏋勫缓锛氭牳蹇冩崲浜嗘病鏈夈€佹槸涓嶆槸鏂扮紪鐨?*/
		fprintf(_diagFile, "# build=%s %s netlink-io-thread=%d\n", __DATE__, __TIME__, NETLINK_IO_THREAD);
		fflush(_diagFile);
	}
	/* 鍗曠嫭鐨?RCNT 鎶撳寘锛氶┈杞﹀湪 mode=12锛圧CNT=0xC000锛夐噷鐢?RCNT 鍋氶摼璺帰娴嬶紝
	 * 閭ｆ鎴戜滑鐨勯┍鍔ㄥ熀鏈槸娌夐粯鐨勶紝闇€瑕佺湅娓呭畠鍒板簳鍦ㄥ啓鍝嚑鏍圭嚎銆?*/
	char rpath[520];
#ifdef _WIN32
	if (n > 0 && n < sizeof(exePath)) {
		snprintf(rpath, sizeof(rpath), "%s\\notes\\link-rcnt-%s%s.txt", exePath, role, tag);
	} else {
		snprintf(rpath, sizeof(rpath), "notes\\link-rcnt-%s%s.txt", role, tag);
	}
#else
	snprintf(rpath, sizeof(rpath), "notes\\link-rcnt-%s%s.txt", role, tag);
#endif
	_rcntFile = fopen(rpath, "w");
	if (_rcntFile) {
		fprintf(_rcntFile, "# role=%s%s build=%s %s\n", role, tag, __DATE__, __TIME__);
		fflush(_rcntFile);
	}
	/* MULTI 閫愪紶杈撴姄鍖咃細涓绘満鍙戜粈涔堛€佷粠鏈哄彂浠€涔堛€佸悇鑷鍥炰粈涔堬紝涓€琛屼竴娆′紶杈撱€?
	 * 琛楅湼鐨?yes 鎻℃墜灏卞彂鐢熷湪杩欏眰锛屼袱杈规椂闂存埑瀵归綈鍚庡彲浠ョ洿鎺ュ鎷嶃€?*/
	char mpath[520];
#ifdef _WIN32
	if (n > 0 && n < sizeof(exePath)) {
		snprintf(mpath, sizeof(mpath), "%s\\notes\\link-multi-%s%s.txt", exePath, role, tag);
	} else {
		snprintf(mpath, sizeof(mpath), "notes\\link-multi-%s%s.txt", role, tag);
	}
#else
	snprintf(mpath, sizeof(mpath), "notes\\link-multi-%s%s.txt", role, tag);
#endif
	_multiFile = fopen(mpath, "w");
	if (_multiFile) {
		fprintf(_multiFile, "# role=%s%s build=%s %s\n", role, tag, __DATE__, __TIME__);
		fflush(_multiFile);
	}
	/* 鍥涙椂闂存埑锛氶粯璁や篃寮€锛屾枃浠跺緢灏忥紙鍙 START/DATA锛夛紝鐢ㄦ潵绠楀眬鍩熺綉棰勭畻銆?*/
	char tpath[520];
#ifdef _WIN32
	if (n > 0 && n < sizeof(exePath)) {
		snprintf(tpath, sizeof(tpath), "%s\\notes\\link-time-%s%s.txt", exePath, role, tag);
	} else {
		snprintf(tpath, sizeof(tpath), "notes\\link-time-%s%s.txt", role, tag);
	}
#else
	snprintf(tpath, sizeof(tpath), "notes\\link-time-%s%s.txt", role, tag);
#endif
	_timeFile = fopen(tpath, "w");
	if (_timeFile) {
		fprintf(_timeFile, "# role=%s%s build=%s %s\n", role, tag, __DATE__, __TIME__);
		fflush(_timeFile);
	}
}

static void _diagInit(const struct GBASIONetlink* net) {
	if (_diagFile) {
		return;
	}
	_diagOpen(net, "");
}

/* 瀛愭満鎷垮埌 WELCOME 閲岀殑妲藉彿浠ュ悗璋冪敤锛?/3 鍙锋妸鏃ュ織鎹㈡垚甯?-sN 鐨勬枃浠讹紝
 * 涓嶇劧 3 涓繘绋嬩細鍐欏悓涓€涓?link-diag-join.txt銆?*/
static void _diagUseSlot(struct GBASIONetlink* net) {
	if (net->role != GBA_NETLINK_JOIN || net->localSlot <= 1 || _diagSlotTag[0]) {
		return;
	}
	snprintf(_diagSlotTag, sizeof(_diagSlotTag), "-s%d", (int) net->localSlot);
	if (_diagFile) {
		fclose(_diagFile);
		_diagFile = NULL;
	}
	if (_rcntFile) {
		fclose(_rcntFile);
		_rcntFile = NULL;
	}
	if (_multiFile) {
		fclose(_multiFile);
		_multiFile = NULL;
	}
	if (_timeFile) {
		fflush(_timeFile);
		fclose(_timeFile);
		_timeFile = NULL;
	}
	_diagOpen(net, _diagSlotTag);
}

static void _diagTick(struct GBASIONetlink* net) {
	if (!_diagFile) {
		return;
	}
	uint64_t now = _diagNowMs();
	if (_diagLastCall) {
		uint64_t gap = now - _diagLastCall;
		if (gap > _diagGapMax) {
			_diagGapMax = (unsigned) gap;
		}
	}
	_diagLastCall = now;
	if (now < _diagNext) {
		return;
	}
	_diagNext = now + 1000;

	int mode = net->d.p ? net->d.p->mode : -1;
	unsigned siocnt = net->d.p ? net->d.p->siocnt : 0;
	int state;
	ATOMIC_LOAD(state, net->connectionState);
	fprintf(_diagFile, "t=%llu role=%s state=%d mode=%d siocnt=%04X waits=%u whit=%u wzero=%u wait_ms=%u max_ms=%u gap=%u xfers=%u holds=%u starts=%u lat_ms=%u timeouts=%u hstarts=%u hdata_ms=%u adv=%u adv0=%u elmax=%u lc=%llu gc=%llu mc=%u rc=%d ta=%d ps=%d live=%d pm=%d lm=%d st=%d lt=%d tc=%d nm=%u nact=%d ns=%u nsnd=%08X nrcv=%08X snd=%04X,%04X,%04X,%04X rcv=%04X,%04X,%04X,%04X\n",
		(unsigned long long) now, net->role == GBA_NETLINK_HOST ? "host" : "join",
		state, mode, siocnt, _diagWaits, _diagWaitHit, _diagWaitZero, _diagWaitMs, _diagWaitMax, _diagGapMax, _diagXfers, _diagHolds,
		_diagStarts, _diagLatMs, _diagTimeouts, _diagHostStarts, _diagHostDataMs, _diagAdvCalls, _diagAdvZero, _diagElapsedMax, (unsigned long long) net->lastCycle, (unsigned long long) (net->d.p ? net->d.p->p->timing.globalCycles : 0), (unsigned) (net->d.p ? net->d.p->p->timing.masterCycles : 0), (int) (net->d.p ? *net->d.p->p->timing.relativeCycles : 0),
		(int) net->transferActive, (int) net->hasPendingStart, (int) net->sessionLive,
		(int) _livePeers(net), (int) net->localMultiActive, (int) net->transferState,
		(int) net->linkTime, (int) net->transferCycles,
		_diagNormal, (int) net->normalActive, net->normalSeq, _diagNSend, _diagNRecv,
		_tapSend[(_tapHead + 4) & 7], _tapSend[(_tapHead + 5) & 7],
		_tapSend[(_tapHead + 6) & 7], _tapSend[(_tapHead + 7) & 7],
		_tapRecv[(_tapHead + 4) & 7], _tapRecv[(_tapHead + 5) & 7],
		_tapRecv[(_tapHead + 6) & 7], _tapRecv[(_tapHead + 7) & 7]);
	fflush(_diagFile);
	_diagWaits = 0;
	_diagWaitHit = 0;
	_diagWaitZero = 0;
	_diagGapMax = 0;
	_diagNormal = 0;
	_rcntThisSecond = 0;
	_multiThisSecond = 0;
	_diagWaitMs = 0;
	_diagWaitMax = 0;
	_diagXfers = 0;
	_diagHolds = 0;
	_diagStarts = 0;
	_diagLatMs = 0;
	_diagTimeouts = 0;
	_diagHostStarts = 0;
	_diagHostDataMs = 0;
	_diagAdvCalls = 0;
	_diagAdvZero = 0;
	_diagElapsedMax = 0;
}

static void _traceEvent(uint8_t type, uint16_t a, uint16_t b) {
	_traceRing[_traceHead].type = type;
	_traceRing[_traceHead].a = a;
	_traceRing[_traceHead].b = b;
	_traceHead = (_traceHead + 1) % NETLINK_TRACE_CAP;
	if (_traceCount < NETLINK_TRACE_CAP) {
		_traceCount++;
	}
}

static void _traceDump(const struct GBASIONetlink* net) {
	if (!_diagDir[0] || !_traceCount) {
		return;
	}
	char path[600];
	snprintf(path, sizeof(path), "%s\\link-trace-%s%s.txt", _diagDir,
		net->role == GBA_NETLINK_HOST ? "host" : "join", _diagSlotTag);
	FILE* f = fopen(path, "w");
	if (!f) {
		return;
	}
	fprintf(f, "# events=%u\n", _traceCount);
	unsigned start = _traceCount == NETLINK_TRACE_CAP ? _traceHead : 0;
	unsigned i;
	for (i = 0; i < _traceCount; ++i) {
		unsigned idx = (start + i) % NETLINK_TRACE_CAP;
		fprintf(f, "%u %u %u\n", _traceRing[idx].type, _traceRing[idx].a, _traceRing[idx].b);
	}
	fclose(f);
}

enum NetlinkFrameType {
	NETLINK_HELLO = 1,
	NETLINK_WELCOME,
	NETLINK_READY_FRAME,
	NETLINK_START,
	NETLINK_DATA,
	NETLINK_GP,
	NETLINK_CLOSE,
	NETLINK_MODE,
	/* NORMAL32/8 浣嶄覆琛屼紶杈擄紙JP 鎺㈡祴 / multiboot / RFU 閮借蛋杩欎竴灞傦級 */
	NETLINK_NSTART,
	NETLINK_NDATA,
	/* 浠庢満鈥滄垜鍑嗗濂芥敹鏃堕挓浜嗏€濓紙瀵瑰簲纭欢 SO 鎷変綆 鈫?涓绘満 SI 璇诲埌浣庯級 */
	NETLINK_NREADY,
	/* UART 妯″紡锛圫IOCNT 0x3000锛夌殑涓€涓瓧鑺傦紝鍙屽悜鐙珛鏀跺彂 */
	NETLINK_UART,
	/* 4 浜?MULTI锛氫富鏈烘妸鍥涗釜妲斤紙SIOMULTI0..3锛夋墦鍖呭箍鎾粰鎵€鏈夊瓙鏈猴紝
	 * 鐪熸満浼犲畬涔嬪悗鎵€鏈?GBA 鐨?SIOMULTI0-3 鍐呭鐩稿悓锛圙BATEK锛夈€?*/
	NETLINK_SLOTS,
	/* 甯ч攣姝ワ細姣忓抚鍚屾涓€娆★紝淇濊瘉涓ゅ彴鏈哄櫒鍦ㄥ悓涓€涓ā鎷熸椂鍒?*/
	NETLINK_SYNC,
	/* 棰勮浇锛氬瓙鏈烘父鎴忎竴鍐?SIOMLT_SEND 灏卞彂杩欎釜瀛楋紝涓绘満寮€浼犺緭鏃舵暟鎹凡缁忓湪鎵嬶紝
	 * 涓嶅繀鍦ㄤ紶杈撹竟鐣屽喕缁撶瓑涓€涓線杩旓紙鐪熸満鐨勭Щ浣嶅瘎瀛樺櫒灏辨槸杩欎箞棰勮鐨勶級銆?*/
	NETLINK_PRELOAD,
};

static bool _init(struct GBASIODriver*);
static void _deinit(struct GBASIODriver*);
static bool _load(struct GBASIODriver*);
static bool _unload(struct GBASIODriver*);
static uint16_t _nlWrite(struct GBASIODriver*, uint32_t, uint16_t);
static bool _rcntInit(struct GBASIODriver*);
static void _rcntDeinit(struct GBASIODriver*);
static uint16_t _rcntWrite(struct GBASIODriver*, uint32_t, uint16_t);
/* NORMAL8/32 鐨勭嫭绔嬮┍鍔ㄥ疄渚?*/
/* Joybus with no device: complete the transfer at once with 0xFFFF and clear
 * start. Games probe this port from the link page; leaving the bus busy makes
 * each probe wait for its timeout (~500ms) and retry forever, which is what
 * made the link page flicker every half second. */
static bool _joybusDrvInit(struct GBASIODriver* driver) { UNUSED(driver); return true; }
static void _joybusDrvDeinit(struct GBASIODriver* driver) { UNUSED(driver); }
static bool _joybusDrvLoad(struct GBASIODriver* driver) { UNUSED(driver); return true; }
static bool _joybusDrvUnload(struct GBASIODriver* driver) { UNUSED(driver); return true; }
static uint16_t _joybusDrvWrite(struct GBASIODriver* driver, uint32_t address, uint16_t value) {
	struct GBASIONetlinkJoybus* j = (struct GBASIONetlinkJoybus*) driver;
	if (address != REG_SIOCNT || !j->parent || !j->parent->d.p) {
		return value;
	}
	struct GBASIO* sio = j->parent->d.p;
	if (value & 0x0080) {
		sio->p->memory.io[REG_SIODATA32_LO >> 1] = 0xFFFF;
		sio->p->memory.io[REG_SIODATA32_HI >> 1] = 0xFFFF;
		value &= (uint16_t) ~0x0080u;
		if (value & 0x4000) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
	}
	return value;
}
static bool _normalDrvInit(struct GBASIODriver*);
static void _normalDrvDeinit(struct GBASIODriver*);
static bool _normalDrvLoad(struct GBASIODriver*);
static bool _normalDrvUnload(struct GBASIODriver*);
static uint16_t _normalDrvWrite(struct GBASIODriver*, uint32_t, uint16_t);
static void _queueNormal(struct GBASIONetlink*, enum NetlinkFrameType, uint32_t, uint32_t);
static void _normalComplete(struct GBASIONetlink*, uint32_t, bool);
static uint32_t _normalReadData(struct GBASIONetlink*);
static void _process(struct mTiming*, void*, uint32_t);
static int _livePeers(const struct GBASIONetlink*);
static int _attachedPeers(const struct GBASIONetlink*);
static void _handle(struct GBASIONetlink*, struct GBASIONetlinkPeer*);

static void _put16(uint8_t* p, uint16_t value) {
	p[0] = value >> 8;
	p[1] = value;
}

static void _put32(uint8_t* p, uint32_t value) {
	p[0] = value >> 24;
	p[1] = value >> 16;
	p[2] = value >> 8;
	p[3] = value;
}

static uint16_t _get16(const uint8_t* p) {
	return ((uint16_t) p[0] << 8) | p[1];
}

static uint32_t _get32(const uint8_t* p) {
	return ((uint32_t) p[0] << 24) | ((uint32_t) p[1] << 16) | ((uint32_t) p[2] << 8) | p[3];
}

static enum GBASIONetlinkConnectionState _connectionState(const struct GBASIONetlink* net) {
	int state;
	ATOMIC_LOAD(state, net->connectionState);
	return state;
}

static void _setConnectionState(struct GBASIONetlink* net, enum GBASIONetlinkConnectionState state) {
	ATOMIC_STORE(net->connectionState, state);
}

static const char* _roleName(const struct GBASIONetlink* net) {
	return net->role == GBA_NETLINK_HOST ? "host" : "join";
}

static uint64_t _currentCycle(const struct GBASIONetlink* net) {
	return net->d.p ? (uint64_t) net->d.p->p->timing.masterCycles : net->lastCycle;
}

static bool _isReady(const struct GBASIONetlink* net) {
	return _connectionState(net) == GBA_NETLINK_READY && !net->closing;
}

static int _attachedPeers(const struct GBASIONetlink* net) {
	int count = 0;
	for (int i = 0; i < 3; ++i) {
		if (net->peers[i].attached) {
			++count;
		}
	}
	return count;
}

/* 杩欎釜 peer 鐜板湪绠椾笉绠椻€滃湪绾夸笂鈥濓細鍦?MULTI 閲岋紝鎴栬€?1 绉掑唴璇磋繃璇濄€?
 * 涓や釜浜烘寜纭鏈潵灏卞樊鍑犵櫨姣锛屼笉鑳借姹傚悓涓€鐬棿澶勫湪鍚屼竴涓ā寮忋€?*/
static bool _peerLive(const struct GBASIONetlinkPeer* peer) {
	if (!peer->attached) {
		return false;
	}
	if (peer->multiActive) {
		return true;
	}
	return peer->seenAt && (_diagNowMs() - peer->seenAt) < 1000;
}

static int _livePeers(const struct GBASIONetlink* net) {
	int count = 0;
	for (int i = 0; i < 3; ++i) {
		if (_peerLive(&net->peers[i])) {
			++count;
		}
	}
	return count;
}

static int _livePeersExcept(const struct GBASIONetlink* net, const struct GBASIONetlinkPeer* except) {
	int count = 0;
	for (int i = 0; i < 3; ++i) {
		if (&net->peers[i] != except && _peerLive(&net->peers[i])) {
			++count;
		}
	}
	return count;
}

/* 甯ч攣姝ワ細鎵€鏈夊瓙鏈洪兘鍒拌繖涓€甯ф墠鑳芥斁琛岋紙涓绘満鍙栨渶灏忓€硷紱瀛愭満鍙湁涓€涓绔級銆?*/
static uint32_t _syncFloor(const struct GBASIONetlink* net) {
	uint32_t floor = 0;
	bool any = false;
	for (int i = 0; i < 3; ++i) {
		if (!net->peers[i].attached) {
			continue;
		}
		if (!any || (int32_t) (net->peers[i].syncFrame - floor) < 0) {
			floor = net->peers[i].syncFrame;
			any = true;
		}
	}
	return floor;
}

static bool _isCableReady(const struct GBASIONetlink* net) {
	if (!_isReady(net) || !net->localMultiActive) {
		return false;
	}
	/* 鍦ㄧ嚎涓婄殑浠讳綍涓€鍙板绔兘鍦?MULTI锛堟垨鍒氬垰璇磋繃璇濓級灏辩畻绾跨紗灏辩华銆?
	 * 缂轰竴鍙板瓙鏈烘椂瀹冮偅涓€妲芥寜 FFFF 鏀跺熬锛屼笉浼氬洜姝ゆ妸鏁存牴绾挎柇鎺夈€?*/
	for (int i = 0; i < 3; ++i) {
		if (net->peers[i].attached && net->peers[i].multiActive && !net->peers[i].gone) {
			return true;
		}
	}
	return false;
}

static int32_t _transferCyclesFor(uint16_t siocnt) {
	return GBASIOCyclesPerTransfer[GBASIOMultiplayerGetBaud(siocnt)][1];
}

static void _normaliseClock(struct GBASIONetlink* net) {
	if (net->linkTime == INT32_MAX) {
		net->linkTime = 0;
	}
}

static void _advanceLinkTime(struct GBASIONetlink* net, struct mTiming* timing) {
	uint64_t now = timing->masterCycles;
	_diagAdvCalls++;
	if (!net->lastCycle) {
		_diagAdvZero++;
		net->lastCycle = now;
		return;
	}
	uint32_t elapsed = (uint32_t) (now - net->lastCycle);
	if (elapsed > _diagElapsedMax) {
		_diagElapsedMax = (unsigned) elapsed;
	}
	/* 涓€娆″洖璋冩渶澶氬彧搴旇鎺ㄨ繘涓€甯х殑閾捐矾鏃堕棿銆傞暱鏃堕棿绌洪棽锛堜緥濡傚湪閫氫俊瀹ら噷绛変汉锛?
	 * 涔嬪悗 elapsed 鍙兘鏄嚑绉掔敋鑷虫洿澶氾紝鍘熸潵鐨勫啓娉曚細鎶?linkTime 椤跺埌
	 * INT32_MAX锛岄殢鍚?peerStartTime 鍙樻垚澶╂枃鏁板瓧锛屼袱杈规案杩滃涓嶄笂鈥斺€旇〃鐜颁负
	 * 涓绘満姣忕 100% 閮藉湪绛夋暟鎹€傝繖閲屾棦闄愬埗鍗曟澧為噺锛屾孩鍑轰篃褰掗浂鑰屼笉鏄崱鍦?MAX銆?*/
	if (elapsed > (uint32_t) GBA_ARM7TDMI_FREQUENCY) {
		elapsed = GBA_ARM7TDMI_FREQUENCY;
	}
	if (net->linkTime > INT32_MAX - (int32_t) elapsed) {
		net->linkTime = 0;
	} else {
		net->linkTime += (int32_t) elapsed;
	}
	net->lastCycle = now;
}

static void _setError(struct GBASIONetlink* net, const char* reason) {
	strncpy(net->lastError, reason, sizeof(net->lastError) - 1);
	net->lastError[sizeof(net->lastError) - 1] = '\0';
}

static void _netlinkClose(struct GBASIONetlink* net, const char* reason) {
	_traceDump(net);
	if (_diagFile) {
		fprintf(_diagFile, "# close t=%llu role=%s reason=%s state=%d xfers=%u\n",
			(unsigned long long) _diagNowMs(), _roleName(net), reason,
			(int) _connectionState(net), _diagXfers);
		fflush(_diagFile);
	}
	if (!net->closing) {
		mLOG(GBA_SIO, WARN, "NETLINK CLOSE role=%s reason=%s", _roleName(net), reason);
		_setError(net, reason);
	}
	net->closing = true;
}

static void _peerAttach(struct GBASIONetlink* net, int index, uint16_t slot, Socket s) {
	struct GBASIONetlinkPeer* peer = &net->peers[index];
	memset(peer, 0, sizeof(*peer));
	peer->socket = s;
	peer->slot = slot;
	peer->attached = true;
}

/* 鎶婁竴涓绔粠鐢电紗涓婃憳鎺夈€傜湡鏈轰笂鎷旀帀涓€鍙板瓙鏈轰笉浼氳鏁存牴绾垮け鏁堬細鍙杩樺墿
 * 鑷冲皯涓€鍙帮紝鐢电紗鍜屼細璇濋兘缁х画锛岀己鐨勯偅涓€妲芥寜 FFFF 鏀跺熬銆傛渶鍚庝竴鍙颁篃璧颁簡鎵嶇畻
 * 鐢电紗缁撴潫锛堜富鏈哄洖 LISTENING銆佸瓙鏈洪噸杩烇級銆?*/
static void _peerDetach(struct GBASIONetlink* net, struct GBASIONetlinkPeer* peer, const char* reason) {
	if (peer->attached && !SOCKET_FAILED(peer->socket) && _isReady(net)) {
		uint8_t bye[GBA_NETLINK_FRAME_SIZE];
		memset(bye, 0, sizeof(bye));
		memcpy(bye, "MGNL", 4);
		bye[4] = NETLINK_PROTOCOL;
		bye[5] = NETLINK_CLOSE;
		bye[6] = net->role;
		SocketSend(peer->socket, bye, sizeof(bye));
	}
	if (!peer->attached) {
		return;
	}
	uint16_t slot = peer->slot;
	bool last = _attachedPeers(net) <= 1;
	if (!SOCKET_FAILED(peer->socket)) {
		SocketClose(peer->socket);
	}
	memset(peer, 0, sizeof(*peer));
	peer->socket = INVALID_SOCKET;
	if (peer == &net->peers[0]) {
		net->socket = INVALID_SOCKET;
	}
	if (last) {
		_netlinkClose(net, reason);
		return;
	}
	mLOG(GBA_SIO, WARN, "NETLINK peer detached slot=%d reason=%s", (int) slot, reason);
}

static void _makeFrame(struct GBASIONetlink* net, uint8_t* frame, enum NetlinkFrameType type,
		uint32_t sequence, uint16_t value, uint16_t siocnt) {
	memset(frame, 0, GBA_NETLINK_FRAME_SIZE);
	memcpy(frame, "MGNL", 4);
	frame[4] = NETLINK_PROTOCOL;
	frame[5] = type;
	frame[6] = net->role;
	frame[7] = 2;
	_put32(&frame[8], type == NETLINK_HELLO ? 0 : net->session);
	_put32(&frame[12], sequence);
	_put16(&frame[16], value);
	_put16(&frame[18], siocnt);
	_put32(&frame[20], type == NETLINK_START ? (uint32_t) net->peerStartTime
		: type == NETLINK_WELCOME ? (uint32_t) net->linkTime : 0);
	_put16(&frame[24], net->received[0]);
	_put16(&frame[26], net->received[1]);
}

/* ---- 鍥涙椂闂存埑鍩嬬偣 ------------------------------------------------------
 * T0 = host 鎶?START 鍐欒繘 socket銆乀1 = join 浠?socket 璇诲嚭 START銆?
 * T2 = join 鎶?DATA 鍐欒繘 socket銆乀3 = host 璇诲嚭 DATA銆?
 * 涓変釜杩涚▼閮藉湪鍚屼竴鍙版満鍣ㄤ笂锛孮PC 鍚屾簮锛屾墍浠?T1-T0 鏄€渏oin 琚皟搴﹀埌鈥濈殑浠ｄ环锛?
 * T3-T1 鏄€渏oin 澶勭悊 + 鍥炵▼鈥濓紝T3-T0 灏辨槸涓绘満鍦ㄨ竟鐣屼笂瀹為檯琚喕浣忕殑澧欓挓銆?*/
static uint64_t _timeUs(void) {
#ifdef _WIN32
	static LARGE_INTEGER freq;
	static bool ready;
	LARGE_INTEGER now;
	if (!ready) {
		QueryPerformanceFrequency(&freq);
		ready = true;
	}
	QueryPerformanceCounter(&now);
	return (uint64_t) (now.QuadPart * 1000000ull / (uint64_t) freq.QuadPart);
#else
	return _diagNowMs() * 1000;
#endif
}

static void _logFrameTime(const char* dir, const uint8_t* frame) {
	if (!_timeFile || !frame) {
		return;
	}
	enum NetlinkFrameType type = (enum NetlinkFrameType) frame[5];
	if (type != NETLINK_START && type != NETLINK_DATA) {
		return;
	}
	fprintf(_timeFile, "t=%llu %s %s seq=%u\n", (unsigned long long) _timeUs(), dir,
		type == NETLINK_START ? "START" : "DATA", (unsigned) _get32(&frame[12]));
	if ((++_timeLines & 63) == 0) {
		fflush(_timeFile);
	}
}

static bool _queue(struct GBASIONetlink* net, enum NetlinkFrameType type,
		uint32_t sequence, uint16_t value, uint16_t siocnt) {
	if (net->txCount == GBA_NETLINK_TX_CAPACITY) {
		/* 闃熷垪婊″彧鍙兘鏄绔竴鐬棿娌℃妸 socket 璇诲共鍑€锛堝疄娴嬫父鎴?1ms 鍐呰窇 6 娆′紶杈擄級銆?
		 * 浠ュ墠杩欓噷鐩存帴 _netlinkClose锛屾妸涓€娆″嚑鐧惧井绉掔殑鎶栧姩鍙樻垚鏁存牴绾挎柇鎺夛紱
		 * 鐜板湪涓㈡帀杩欎竴甯э紙鎸夊簭鍙疯涔夛紝瀵圭浼氱瓑瓒呮椂/閫€鍥為杞斤級锛屽苟璁版暟锛?
		 * 缁濅笉鏂嚎銆備涪鐨勬槸鈥滄渶鏂扳€濈殑甯э紝涓嶇宸插彂鍑哄崐鎴殑闃熼锛岄伩鍏嶅瓧鑺傛祦閿欎綅銆?*/
		++_diagQueueDrops;
		if (getenv("RETROTOOL_MODE_TRACE")) {
			fprintf(stderr, "[queue] drop type=%d seq=%u count=%u\n", (int) type, sequence, _diagQueueDrops);
		}
		return false;
	}
	size_t tail = (net->txHead + net->txCount) % GBA_NETLINK_TX_CAPACITY;
	_makeFrame(net, net->tx[tail].data, type, sequence, value, siocnt);
	++net->txCount;
	return true;
}

/* 棰勮浇涓撶敤鍏ラ槦锛氭父鎴忓湪涓€娆′紶杈撻噷鍙兘杩炵潃鍐欏ソ鍑犳 SIOMLT_SEND锛堝疄娴?1ms 鍐?6 娆★級锛?
 * 姣忓啓涓€娆℃帓涓€甯т細鎶?16 鏍煎彂閫侀槦鍒楁墦鐖嗭紝浠ュ墠婊￠槦鍒楃洿鎺?_netlinkClose 鈥斺€?琛ㄧ幇涓?
 * 鈥滆仈鏈哄崄鍑犵鍚庣獊鐒舵柇寮€锛屾棩蹇楀啓 outbound queue full鈥濄€?
 * 杩欓噷鍋氫袱浠朵簨锛氣憼 闃熷垪閲屽凡鏈夋病寮€濮嬪彂鐨?PRELOAD 灏卞師鍦版敼鍊硷紙鍚堝苟锛夛紱
 * 鈶?鐪熺殑婊′簡灏变涪鎺夎繖娆￠杞斤紙棰勮浇鍙槸鍔犻€燂紝涓簡閫€鍥炲師鏉ョ殑绛?DATA锛夛紝缁濅笉鎺愮嚎銆?*/
static bool _queuePreload(struct GBASIONetlink* net, uint16_t value) {
	size_t i;
	for (i = 0; i < net->txCount; ++i) {
		size_t idx = (net->txHead + i) % GBA_NETLINK_TX_CAPACITY;
		uint8_t* data = net->tx[idx].data;
		if (data[5] != NETLINK_PRELOAD) {
			continue;
		}
		/* 宸茬粡鍙戝嚭鍘讳竴鍗婄殑甯т笉鑳芥敼鍐呭锛屽惁鍒欏绔細鏀跺埌鍗婃柊鍗婃棫鐨勫瓧 */
		int p;
		for (p = 0; p < 3; ++p) {
			if (net->peers[p].attached && net->peers[p].txOffset) {
				return false;
			}
		}
		_put16(&data[16], value);
		_put16(&data[18], net->d.p ? net->d.p->siocnt : 0);
		return true;
	}
	if (net->txCount == GBA_NETLINK_TX_CAPACITY) {
		return false;
	}
	return _queue(net, NETLINK_PRELOAD, net->sequence, value,
		net->d.p ? net->d.p->siocnt : 0);
}

static void _publishMultiMode(struct GBASIONetlink* net) {
	if (!_isReady(net)) {
		if (getenv("RETROTOOL_MODE_TRACE")) {
			fprintf(stderr, "[mode] skip publish (not ready) local=%d\n", net->localMultiActive ? 1 : 0);
		}
		return;
	}
	uint16_t siocnt = net->d.p ? net->d.p->siocnt : 0;
	if (getenv("RETROTOOL_MODE_TRACE")) {
		fprintf(stderr, "[mode] publish local=%d siocnt=%04X tx=%d\n",
			net->localMultiActive ? 1 : 0, siocnt, net->txCount);
	}
	_queue(net, NETLINK_MODE, net->transferSequence, net->localMultiActive ? 1 : 0, siocnt);
}

static void _flush(struct GBASIONetlink* net) {
#ifdef _WIN32
	if (_ioLockReady) {
		EnterCriticalSection(&_ioLock);
	}
#endif
	/* 4 浜?hub锛氬悓涓€涓槦棣栧抚瑕佸彂缁欐墍鏈夊湪绾跨殑 peer锛屾瘡涓?peer 鑷繁璁板彂閫佽繘搴︺€?
	 * 鍙湁鎵€鏈?peer 閮芥妸杩欎竴甯у彂瀹屾墠鍑洪槦锛屽惁鍒欐參鐨勯偅鍙颁細婕忓抚銆?*/
	while (net->txCount && !net->closing) {
		struct GBASIONetlinkTxFrame* frame = &net->tx[net->txHead];
		bool allDone = true;
		uint64_t now = _diagNowMs();
		for (int i = 0; i < 3 && !net->closing; ++i) {
			struct GBASIONetlinkPeer* peer = &net->peers[i];
			if (!peer->attached || peer->txOffset >= GBA_NETLINK_FRAME_SIZE) {
				continue;
			}
			ssize_t sent = SocketSend(peer->socket, frame->data + peer->txOffset,
				GBA_NETLINK_FRAME_SIZE - peer->txOffset);
			if (sent > 0) {
				peer->txOffset += (size_t) sent;
			} else if (!sent) {
				_peerDetach(net, peer, "send returned zero");
				continue;
			} else if (!SocketWouldBlock()) {
				_peerDetach(net, peer, "send failed");
				continue;
			}
			if (peer->txOffset < GBA_NETLINK_FRAME_SIZE) {
				allDone = false;
				if (!peer->txStallSince) {
					peer->txStallSince = now;
				} else if (_diagNowMs() && 0) {
					/* 杩欏彴瀛愭満涓ょ娌″悆鎺変竴甯э紙绐楀彛琚殏鍋?鍗℃锛夛細鎶婂畠鎽樻帀锛?
					 * 鍚﹀垯闃熼甯ф案杩滃彂涓嶅畬锛屾暣鏍圭數缂嗛兘浼氳瀹冩嫋浣忋€?*/
					_peerDetach(net, peer, "peer stopped consuming frames");
				}
			} else {
				peer->txStallSince = 0;
			}
		}
		if (!allDone || net->closing) {
			break;
		}
		_logFrameTime("out", frame->data);
		for (int i = 0; i < 3; ++i) {
			net->peers[i].txOffset = 0;
		}
		net->txHead = (net->txHead + 1) % GBA_NETLINK_TX_CAPACITY;
		--net->txCount;
	}
#ifdef _WIN32
	if (_ioLockReady) {
		LeaveCriticalSection(&_ioLock);
	}
#endif
}

static void _sendCloseBestEffort(struct GBASIONetlink* net) {
	if (!net->session) {
		return;
	}
	uint8_t frame[GBA_NETLINK_FRAME_SIZE];
	_makeFrame(net, frame, NETLINK_CLOSE, net->transferSequence, 0, 0);
	for (int i = 0; i < 3; ++i) {
		if (net->peers[i].attached) {
			SocketSend(net->peers[i].socket, frame, sizeof(frame));
		}
	}
}

#ifdef _WIN32
/* 浠庢満鐨?START 鐢辫繖涓嚎绋嬬珛鍒荤敤褰撳墠鐨?SIOMLT_SEND 鍥炰竴涓?DATA銆?
 * 涓绘満鍦ㄤ紶杈撹竟鐣屽彧闇€瑕佺瓑杩欎竴涓潵鍥烇紙鍑犲崄寰锛夛紝涓嶇敤绛変粠鏈虹殑妯℃嫙绾跨▼
 * 浠庨煶棰戠潯鐪犻噷閱掕繃鏉ワ紙瀹炴祴姣忔浼氬绛?1~2ms锛?00 娆?绉掑氨鏄?800ms/s锛夈€?
 * START 鏈韩浠嶇劧鎸夐『搴忚繘 rx 闃熷垪锛屼氦缁欐ā鎷熺嚎绋嬪鐞嗐€?*/
static void _ioThreadFrame(struct GBASIONetlink* net, const uint8_t* frame) {
	int echoed = 0;
	uint16_t echoWord = 0;
	if (frame[5] == NETLINK_START && net->role == GBA_NETLINK_JOIN
			&& _isReady(net) && net->d.p && net->d.p->mode == SIO_MULTI
			&& !net->transferActive && !net->hasPendingStart) {
		uint32_t sequence = _get32(&frame[12]);
		if (sequence == net->transferSequence + 1) {
			uint8_t out[GBA_NETLINK_FRAME_SIZE];
			echoWord = net->d.p->p->memory.io[REG_SIOMLT_SEND >> 1];
			_makeFrame(net, out, NETLINK_DATA, sequence, echoWord, net->d.p->siocnt);
			EnterCriticalSection(&_ioLock);
			ssize_t sent = SocketSend(net->socket, out, GBA_NETLINK_FRAME_SIZE);
			LeaveCriticalSection(&_ioLock);
			if (sent == GBA_NETLINK_FRAME_SIZE) {
				echoed = 1;
			}
		}
	}
	EnterCriticalSection(&_ioLock);
	if (net->rxQueueCount < GBAS_NETLINK_RX_CAPACITY) {
		unsigned slot = (net->rxQueueHead + net->rxQueueCount) % GBAS_NETLINK_RX_CAPACITY;
		memcpy(net->rxQueue[slot].frame, frame, GBA_NETLINK_FRAME_SIZE);
		net->rxQueue[slot].echoed = echoed != 0;
		net->rxQueue[slot].echoWord = echoWord;
		++net->rxQueueCount;
	} else {
		/* 闃熷垪婊′簡璇存槑浠庢満涓ラ噸钀藉悗锛屽畞鍙姤閿欎篃涓嶈闈欓粯涓㈠寘瀵艰嚧閿欎綅 */
		net->ioDead = 1;
	}
	LeaveCriticalSection(&_ioLock);
	if (net->ioEvent) {
		SetEvent((HANDLE) net->ioEvent);
	}
}

static DWORD WINAPI _ioThreadProc(LPVOID arg) {
	struct GBASIONetlink* net = (struct GBASIONetlink*) arg;
	while (!net->ioStop) {
		Socket s = net->socket;
		if (SOCKET_FAILED(s) || net->connectingSocket || net->closing) {
			Sleep(2);
			continue;
		}
		Socket rd[1];
		rd[0] = s;
		if (SocketPoll(1, rd, NULL, NULL, 1) <= 0) {
			continue;
		}
		for (;;) {
			ssize_t got = SocketRecv(s, net->ioBuf + net->ioBufLen,
				GBA_NETLINK_FRAME_SIZE - net->ioBufLen);
			if (got > 0) {
				net->ioBufLen += (size_t) got;
				if (net->ioBufLen == GBA_NETLINK_FRAME_SIZE) {
					_ioThreadFrame(net, net->ioBuf);
					net->ioBufLen = 0;
				}
				continue;
			}
			if (!got || !SocketWouldBlock()) {
				net->ioDead = 1;
			}
			break;
		}
	}
	return 0;
}

static void _ioThreadStart(struct GBASIONetlink* net) {
	if (!NETLINK_IO_THREAD) {
		return;
	}
	if (net->ioThreadStarted) {
		return;
	}
	if (!_ioLockReady) {
		InitializeCriticalSection(&_ioLock);
		_ioLockReady = true;
	}
	net->ioStop = 0;
	net->ioDead = 0;
	net->ioBufLen = 0;
	net->rxQueueHead = 0;
	net->rxQueueCount = 0;
	if (!net->ioEvent) {
		net->ioEvent = CreateEvent(NULL, FALSE, FALSE, NULL);
	}
	net->ioThread = CreateThread(NULL, 0, _ioThreadProc, net, 0, NULL);
	net->ioThreadStarted = net->ioThread != NULL;
}

static void _ioThreadStop(struct GBASIONetlink* net) {
	if (!net->ioThreadStarted) {
		return;
	}
	net->ioStop = 1;
	if (net->ioThread) {
		WaitForSingleObject((HANDLE) net->ioThread, 2000);
		CloseHandle((HANDLE) net->ioThread);
		net->ioThread = NULL;
	}
	net->ioThreadStarted = false;
	net->ioBufLen = 0;
	net->rxQueueHead = 0;
	net->rxQueueCount = 0;
	if (net->ioEvent) {
		CloseHandle((HANDLE) net->ioEvent);
		net->ioEvent = NULL;
	}
}
#endif

static void _setCableRegisters(struct GBASIONetlink* net, bool ready) {
	if (!net->d.p) {
		return;
	}
	struct GBASIO* sio = net->d.p;
	if (sio->mode != SIO_MULTI) {
		return;
	}
	// Model the cable line phases: SC is low during a transfer and high
	// while idle; SD identifies the slave. These four
	// RCNT data bits are hardware status in multiplayer mode.
	uint16_t pins;
	if (net->role == GBA_NETLINK_JOIN) {
		pins = net->transferActive ? 6 : 7;
	} else {
		pins = net->transferActive ? 2 : 3;
	}
	sio->rcnt = (sio->rcnt & ~0xF) | pins;
	if (net->role == GBA_NETLINK_JOIN) {
		sio->siocnt = GBASIOMultiplayerFillSlave(sio->siocnt);
	} else {
		sio->siocnt = GBASIOMultiplayerClearSlave(sio->siocnt);
	}
	sio->siocnt = GBASIOMultiplayerSetReady(sio->siocnt, ready);
	if (ready) {
		sio->siocnt = GBASIOMultiplayerClearError(sio->siocnt);
	}
}

static void _cancelTransfer(struct GBASIONetlink* net, bool error) {
	if (net->hasPendingStart) {
		uint32_t pendingSequence = _get32(&net->pendingStart[12]);
		if (pendingSequence > net->transferSequence) {
			net->transferSequence = pendingSequence;
		}
	}
	net->transferActive = false;
	net->remoteDataReady = false;
	net->syntheticData = false;
	net->localDataSent = false;
	net->awaitingSlots = false;
	net->hasPendingStart = false;
	net->transferState = GBA_NETLINK_IDLE;
	if (net->d.p) {
		net->d.p->siocnt = GBASIOMultiplayerClearBusy(net->d.p->siocnt);
		_setCableRegisters(net, _isCableReady(net));
		if (error) {
			net->d.p->siocnt = GBASIOMultiplayerFillError(net->d.p->siocnt);
		}
	}
}

static void _resetCableEpoch(struct GBASIONetlink* net) {
	_cancelTransfer(net, false);
	net->sessionLive = false;
	net->linkTime = 0;
	net->peerStartTime = 0;
	net->transferCycles = 0;
	net->aheadHoldAfterCycle = 0;
	net->received[0] = 0xFFFF;
	net->received[1] = 0xFFFF;
	net->received[2] = 0xFFFF;
	net->received[3] = 0xFFFF;
}

static void _resetPeerSession(struct GBASIONetlink* net) {
#ifdef _WIN32
	if (net->ioThreadStarted) {
		EnterCriticalSection(&_ioLock);
		net->rxQueueHead = 0;
		net->rxQueueCount = 0;
		LeaveCriticalSection(&_ioLock);
	}
	net->ioBufLen = 0;
#endif
	/* 鍙竻 peer 鐨勫崗璁姸鎬侊紝socket/slot 鐢辫皟鐢ㄦ柟鍐冲畾锛堥噸杩炴椂 peers[0] 鍒氭帴涓婏級銆?*/
	for (int i = 0; i < 3; ++i) {
		struct GBASIONetlinkPeer* peer = &net->peers[i];
		peer->rxSize = 0;
		peer->txOffset = 0;
		peer->txStallSince = 0;
		peer->multiActive = false;
		peer->gone = false;
		peer->gp = 0;
		peer->gpSeq = 0;
		peer->seenAt = 0;
		peer->syncFrame = 0;
	}
	_cancelTransfer(net, false);
	net->session = 0;
	net->sequence = 0;
	net->transferSequence = 0;
	net->linkTime = 0;
	net->lastCycle = 0;
	net->aheadHoldAfterCycle = 0;
	net->txHead = 0;
	net->txCount = 0;
	net->slotMask = 0;
	net->slotExpect = 0;
	net->slotDeadline = 0;
	net->sessionLive = false;
	net->normalPending = false;
	net->localSlot = net->role == GBA_NETLINK_HOST ? 0 : 1;
	net->gpPrevSiValid = false;
	net->gpSentInitial = false;
}

static uint32_t _newSession(struct GBASIONetlink* net) {
	uint64_t seed = (uintptr_t) net;
	if (net->d.p) {
		seed ^= net->d.p->p->timing.masterCycles;
	}
	seed ^= seed >> 33;
	seed *= UINT64_C(0xff51afd7ed558ccd);
	seed ^= seed >> 33;
	uint32_t session = seed ^ (seed >> 32);
	return session ? session : 1;
}

/* 鏂瑰悜浣嶆瀬鎬ц繕娌℃湁鐪熸満鐪熷€煎彲瀵广€傞粯璁ゆ寜 GBATEK锛歜it=1 = 杈撳嚭銆?
 * 璁?RETROTOOL_GP_INVERT_DIR=1 鍙妸璇箟鍙嶈繃鏉ワ紙bit=0 = 杈撳嚭锛夛紝
 * 鐢ㄦ潵鍋氣€滆闇稿湪 GP 閲屽埌搴曟湁娌℃湁椹卞姩绾库€濈殑瀵圭収瀹為獙銆?*/
static int _gpInvertDir = -1;

static bool _gpDrives(unsigned dirBit) {
	if (_gpInvertDir < 0) {
		const char* env = getenv("RETROTOOL_GP_INVERT_DIR");
		_gpInvertDir = (env && env[0] && env[0] != '0') ? 1 : 0;
	}
	return _gpInvertDir ? !dirBit : (dirBit != 0);
}

/* 澶氭満 GP锛氬洓鏍圭嚎鏄€荤嚎锛屼换浣曚竴鍙版媺浣庨兘璇诲埌浣庯紙绾夸笌锛夛紝娌′汉椹卞姩灏变笂鎷変负楂樸€?
 * 浠ュ墠鍙悎骞朵竴涓绔紱4 浜烘椂鍏朵綑瀛愭満鐨勭嚎浣嶈涓㈡帀锛屾父鎴忎細璇诲埌鈥滅嚎娌′簡鈥濄€?*/
static uint16_t _mergeGp(struct GBASIONetlink* net, uint16_t local) {
	if ((local >> 14) != 2) {
		return local;
	}
	static const uint8_t peerPin[4] = { 0, 1, 3, 2 };
	uint16_t merged = local;
	for (int pin = 0; pin < 4; ++pin) {
		if (_gpDrives((local >> (pin + 4)) & 1)) {
			continue;
		}
		int level = 1;
		for (int i = 0; i < 3; ++i) {
			const struct GBASIONetlinkPeer* peer = &net->peers[i];
			if (!peer->attached || (peer->gp >> 14) != 2) {
				continue;
			}
			int source = peerPin[pin];
			if (_gpDrives((peer->gp >> (source + 4)) & 1)) {
				level &= (peer->gp >> source) & 1;
			}
		}
		merged = (merged & ~(1 << pin)) | (level << pin);
	}
	return merged;
}

/* 璇婃柇鐢細鎶婃墍鏈夊湪绾?peer 鐨勭嚎浣嶅悎鎴愪竴涓瓧锛堣皝椹卞姩灏卞甫璋佺殑 dir/level锛夈€?*/
static uint16_t _peerLines(const struct GBASIONetlink* net) {
	uint16_t combined = 0x8000 | 0x000F;
	for (int i = 0; i < 3; ++i) {
		const struct GBASIONetlinkPeer* peer = &net->peers[i];
		if (!peer->attached || (peer->gp >> 14) != 2) {
			continue;
		}
		for (int pin = 0; pin < 4; ++pin) {
			if (!_gpDrives((peer->gp >> (pin + 4)) & 1)) {
				continue;
			}
			combined |= (uint16_t) (1 << (pin + 4));
			if ((peer->gp >> pin) & 1) {
				combined |= (uint16_t) (1 << pin);
			} else {
				combined &= (uint16_t) ~(1 << pin);
			}
		}
	}
	return combined;
}

/* GP 绾挎€佽瘖鏂細鎶婃瘡娆♀€滃彂鍑哄幓/鏀惰繘鏉モ€濈殑绾夸綅璁拌繘 link-rcnt-*.txt锛?
 * 鐢ㄦ潵瀵圭収娓告垙鍒板簳璇诲埌浜嗕粈涔堛€?*/
static void _logGp(struct GBASIONetlink* net, const char* tag, uint16_t value, uint16_t merged) {
	if (!_rcntFile) {
		return;
	}
	fprintf(_rcntFile, "G t=%llu %s rcnt=%04X peer=%04X merged=%04X mode=%d dir=%X\n",
		(unsigned long long) _diagNowMs(), tag, value, _peerLines(net), merged,
		net->d.p ? (int) net->d.p->mode : -1, (unsigned) ((value >> 4) & 0xF));
	fflush(_rcntFile);
}

/* MULTI 閫愪紶杈撴姄鍖咃細涓€琛屼竴娆″畬鎴?缂哄腑鏀跺熬锛屼袱杈规椂闂存埑鍙鎷嶃€?
 * a = received[0]锛堜富鏈轰晶=鑷繁鐨勫瓧锛屼粠鏈轰晶=涓绘満鐨勫瓧锛夛紝
 * b = received[1]锛堜富鏈轰晶=浠庢満鐨勫瓧锛屼粠鏈轰晶=鑷繁鐨勫瓧锛夈€?*/
static void _logMulti(struct GBASIONetlink* net, const char* tag, uint16_t a, uint16_t b) {
	if (!_multiFile || _multiThisSecond >= 4000) {
		return;
	}
	fprintf(_multiFile, "%s t=%llu seq=%u a=%04X b=%04X sc=%04X mode=%d seqn=%u\n",
		tag, (unsigned long long) _diagNowMs(), net->transferSequence, a, b,
		net->d.p ? net->d.p->siocnt : 0, net->d.p ? (int) net->d.p->mode : -1,
		net->sequence);
	if ((++_multiThisSecond & 63) == 0) {
		fflush(_multiFile);
	}
}

static void _commitGp(struct GBASIONetlink* net, bool allowIrq) {
	if (!net->d.p || !net->gpModeActive) {
		return;
	}
	uint16_t merged = _mergeGp(net, net->localGp);
	net->d.p->rcnt = merged;
	bool si = (merged >> 2) & 1;
	if (allowIrq && (merged & 0x0100) && !(merged & 0x0040)
			&& net->gpPrevSiValid && net->gpPrevSi && !si) {
		GBARaiseIRQ(net->d.p->p, GBA_IRQ_SIO, 0);
	}
	net->gpPrevSi = si;
	net->gpPrevSiValid = true;
}

static void _finish(struct GBASIONetlink* net) {
	struct GBASIO* sio = net->d.p;
	_logMulti(net, "T", net->received[0], net->received[1]);
	/* 4 浜洪獙鏀惰鐪嬪洓涓Ы鏄笉鏄悓鍊硷紝澶氳涓や釜妲?*/
	if (_multiFile && _multiThisSecond < 4000) {
		fprintf(_multiFile, "S t=%llu slot=%u m0=%04X m1=%04X m2=%04X m3=%04X mask=%X exp=%X\n",
			(unsigned long long) _diagNowMs(), (unsigned) net->localSlot,
			net->received[0], net->received[1], net->received[2], net->received[3],
			(unsigned) net->slotMask, (unsigned) net->slotExpect);
	}
	_traceEvent(3, net->received[0], net->received[1]);
	_diagXfers++;
	_lastFinishAt = _diagNowMs();
	{
		/* experiment: mask bit14 out of received words to see if the game echoes it back */
		uint16_t m = getenv("RETROTOOL_MASK_4K") ? (uint16_t) 0x3FFF : (uint16_t) 0xFFFF;
		/* only mask slots that actually carried data; absent slots must stay 0xFFFF */
		for (int ri = 0; ri < 4; ++ri) { if (net->slotMask & (1u << ri)) { net->received[ri] &= m; } }
	}
	sio->p->memory.io[REG_SIOMULTI0 >> 1] = net->received[0];
	sio->p->memory.io[REG_SIOMULTI1 >> 1] = net->received[1];
	sio->p->memory.io[REG_SIOMULTI2 >> 1] = net->received[2];
	sio->p->memory.io[REG_SIOMULTI3 >> 1] = net->received[3];
	sio->rcnt |= 1;
	sio->siocnt = GBASIOMultiplayerClearBusy(sio->siocnt);
	sio->siocnt = GBASIOMultiplayerSetId(sio->siocnt, net->localSlot & 0x3);
	if (_multiFile && _multiThisSecond < 4000) {
		fprintf(_multiFile, "F t=%llu slot=%u siocnt=%04X m0=%04X m1=%04X m2=%04X m3=%04X\n",
			(unsigned long long) _diagNowMs(), (unsigned) (sio->p->timing.masterCycles - net->lastCycle), (unsigned) net->localSlot, sio->siocnt,
			net->received[0], net->received[1], net->received[2], net->received[3]);
		++_multiThisSecond;
	}
	/* 涓绘満锛氭妸鍥涗釜妲芥墦鍖呭箍鎾粰鎵€鏈夊瓙鏈猴紙GBATEK锛氫紶瀹屽悗鎵€鏈変汉鐨?
	 * SIOMULTI0-3 鐩稿悓锛夈€傚瓙鏈烘病鏈夎繖涓€姝ワ紝瀹冭嚜宸辨槸鏀?SLOTS 鐨勪竴鏂广€?*/
	if (net->role == GBA_NETLINK_HOST && _isReady(net)) {
		_queue(net, NETLINK_SLOTS, net->transferSequence, net->received[2], net->received[3]);
	}
	net->transferActive = false;
	net->transferState = GBA_NETLINK_IDLE;
	net->remoteDataReady = false;
	net->syntheticData = false;
	net->localDataSent = false;
	net->sessionLive = _isCableReady(net);
	// A game may stop the master's transfer stream and then need a short
	// amount of CPU time to clear SIOCNT IRQ or change serial mode. Entering
	// the socket hold on the very next timing callback advances mGBA only one
	// emulated cycle per 1 ms wait, turning roughly 10,000 teardown cycles in
	// Pokemon into several seconds of apparent black-screen delay. One frame
	// is still well inside the game's quiet-vblank tolerance while giving its
	// teardown path time to declare that the stream has ended.
	net->aheadHoldAfterCycle = net->sessionLive
		? _currentCycle(net) + NETLINK_AHEAD_GRACE_CYCLES : 0;
	_setCableRegisters(net, _isCableReady(net));
	if (GBASIOMultiplayerIsIrq(sio->siocnt)) {
		GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		if (_multiFile && _multiThisSecond < 4000) {
			fprintf(_multiFile, "I t=%llu irq=1 siocnt=%04X ie=%04X if=%04X\n", (unsigned long long) _diagNowMs(), sio->siocnt, sio->p->memory.io[REG_IE >> 1], sio->p->memory.io[REG_IF >> 1]);
			++_multiThisSecond;
		}
	}
	/* 鍗忚鎶撳寘锛氭湰鏈哄彂鍑虹殑瀛?/ 鏀跺埌鐨勫瓧锛屽悇鐣欐渶杩?8 涓?*/
	_tapSend[_tapHead] = net->role == GBA_NETLINK_HOST ? net->received[0] : net->received[1];
	_tapRecv[_tapHead] = net->role == GBA_NETLINK_HOST ? net->received[1] : net->received[0];
	_tapHead = (_tapHead + 1) & 7;
}

static void _startJoinTransfer(struct GBASIONetlink* net, const uint8_t* frame) {
	uint32_t sequence = _get32(&frame[12]);
	if (sequence <= net->transferSequence) {
		return;
	}
	if (sequence != net->transferSequence + 1) {
		_netlinkClose(net, "future start sequence");
		return;
	}
	if (!net->d.p || net->d.p->mode != SIO_MULTI) {
		// The slave has already left this game-level MULTI epoch. A real
		// master's clock still completes with an absent slave slot (FFFF), so
		// consume the sequence and return terminal DATA without re-entering
		// MULTI or raising a local IRQ. Silently dropping this START leaves the
		// host frozen forever at its hardware transfer boundary.
		net->transferSequence = sequence;
		if (net->rxEchoValid) {
			// I/O 绾跨▼宸茬粡鏇挎垜浠洖杩?DATA 浜嗭紝杩欓噷涓嶈兘鍐嶅洖涓€娆°€?
			net->rxEchoValid = false;
			return;
		}
		_queue(net, NETLINK_DATA, sequence, 0xFFFF, net->d.p ? net->d.p->siocnt : 0);
		return;
	}
	if (net->transferActive) {
		/* 浼犺緭绾ч攣姝ワ細涓绘満鍙兘姣斿瓙鏈哄揩锛孲TART 浼氬爢绉€備互鍓嶇浜屼釜灏?close锛堟柇绾匡級锛?
		 * 鐜板湪鍙繚鐣?*鏈€鏂?*涓€涓緟澶勭悊 START鈥斺€旀彙鎵嬬湅鐨勬槸鏈€鏂扮姸鎬侊紝涓嶆槸閫愬抚鍥炴斁銆?*/
		memcpy(net->pendingStart, frame, GBA_NETLINK_FRAME_SIZE);
		net->pendingStartEchoed = net->rxEchoValid;
		net->pendingStartEchoWord = net->rxEchoWord;
		net->hasPendingStart = true;
		return;
	}
	net->transferSequence = sequence;
	net->transferActive = true;
	_diagStartAt = _diagNowMs();
	net->transferState = GBA_NETLINK_JOIN_WAIT_CLOCK;
	net->localDataSent = false;
	/* 鍥涙Ы骞挎挱锛堜富鏈?_finish 鏃跺彂锛夊埌浜嗘墠绠楄繖娆′紶杈撯€滀紶瀹屸€?*/
	net->awaitingSlots = true;
	net->slotsDeadline = _diagNowMs() + 20;
	net->peerStartTime = _get32(&frame[20]);
	if (net->peerStartTime > (int32_t) (2 * GBA_ARM7TDMI_FREQUENCY)) {
		/* 瀵圭鍙戞潵涓€涓槑鏄句笉鍚堢悊鐨勮捣鐐癸紙鏃堕挓婧㈠嚭鐨勬畫鐣欏€硷級锛屾寜 0 澶勭悊 */
		net->peerStartTime = 0;
	}
	net->transferCycles = _transferCyclesFor(_get16(&frame[18]));
	net->received[0] = _get16(&frame[16]);
	net->received[1] = 0xFFFF;
	if (net->rxEchoValid) {
		/* I/O 绾跨▼宸茬粡鐢ㄥ綋鏃剁殑 SIOMLT_SEND 鎶?DATA 鍙戝嚭鍘讳簡锛岃繖閲屽彧琛ユ湰鍦?
		 * 鐘舵€侊紝涓嶈兘鍐嶅彂涓€娆★紙鍚﹀垯涓绘満浼氱湅鍒伴噸澶嶅簭鍒楋級銆?*/
		net->received[1] = net->rxEchoWord;
		net->localDataSent = true;
		net->transferState = GBA_NETLINK_TRANSFER;
		net->rxEchoValid = false;
	}
	// The master's word is visible in SIOMULTI0 as soon as the serial clock
	// reaches the slave. Do not defer every receive register until completion:
	// games may poll SIOMULTI while Busy is still set.
	net->d.p->p->memory.io[REG_SIOMULTI0 >> 1] = net->received[0];
	net->d.p->p->memory.io[REG_SIOMULTI1 >> 1] = 0xFFFF;
	net->d.p->p->memory.io[REG_SIOMULTI2 >> 1] = 0xFFFF;
	net->d.p->p->memory.io[REG_SIOMULTI3 >> 1] = 0xFFFF;
	net->d.p->siocnt = GBASIOMultiplayerFillBusy(net->d.p->siocnt);
	_setCableRegisters(net, true);
}

static void _handlePeerMode(struct GBASIONetlink* net, struct GBASIONetlinkPeer* peer, const uint8_t* frame) {
	uint16_t value = _get16(&frame[16]);
	if (getenv("RETROTOOL_MODE_TRACE")) {
		fprintf(stderr, "[mode] recv value=%u role=%d\n", value, (int) net->role);
	}
	if (value > 1) {
		_netlinkClose(net, "invalid multi mode state");
		return;
	}
	bool active = value != 0;
	bool changed = peer->multiActive != active;
	int othersLive = _livePeersExcept(net, peer);
	peer->multiActive = active;
	peer->seenAt = _diagNowMs();

	if (!active) {
		// Keep an already clocked Host transfer alive long enough to receive
		// the terminal FFFF DATA sent for the crossed START. With no transfer
		// in flight, fully return the game-side cable state to its pre-room
		// epoch while preserving the TCP session.
		peer->gone = true;
		peer->gp = 0;   /* 绂诲紑 GP 鍚庡埆鍐嶆嬁鏃х嚎浣嶅悎骞讹紝鍚﹀垯绾夸細涓€鐩翠綆 */
		if (!othersLive) {
			if (!net->transferActive) {
				_resetCableEpoch(net);
			} else {
				net->sessionLive = false;
				net->aheadHoldAfterCycle = 0;
			}
			_setCableRegisters(net, false);
		}
		return;
	}
	peer->gone = false;

	if (changed && net->localMultiActive && !othersLive) {
		_resetCableEpoch(net);
		net->lastCycle = _currentCycle(net);
		// Reply once on a false->true transition. This makes re-entry a fresh
		// two-sided epoch even if one game reached MULTI before the other.
		_publishMultiMode(net);
	}
	_setCableRegisters(net, _isCableReady(net));
}

/* 缁欌€滄煇涓€鍙板垰杩炰笂鏉ョ殑瀛愭満鈥濆崟鐙洖涓€甯э紙娆㈣繋甯ц甯﹀畠鑷繁鐨勬Ы鍙凤紝
 * 骞挎挱闃熷垪鍋氫笉鍒拌繖鐐癸級銆傚彧鏈?28 瀛楄妭锛岄樆濉炲嚑寰鍙互鎺ュ彈銆?*/
static void _sendFrameDirect(struct GBASIONetlink* net, struct GBASIONetlinkPeer* peer,
		enum NetlinkFrameType type, uint32_t sequence, uint16_t value, uint16_t siocnt) {
	if (!peer->attached) {
		return;
	}
	Socket s = peer->socket;
	uint8_t frame[GBA_NETLINK_FRAME_SIZE];
	_makeFrame(net, frame, type, sequence, value, siocnt);
	size_t offset = 0;
	int spins = 0;
	while (offset < GBA_NETLINK_FRAME_SIZE && spins < 10000) {
		ssize_t sent = SocketSend(s, frame + offset, GBA_NETLINK_FRAME_SIZE - offset);
		if (sent > 0) {
			offset += sent;
			continue;
		}
		if (!sent || !SocketWouldBlock()) {
			return;
		}
		++spins;
	}
}

static void _handle(struct GBASIONetlink* net, struct GBASIONetlinkPeer* peer) {
	++_rxHandled;
	uint8_t* frame = peer->rx;
	uint8_t type = frame[5];
	uint8_t peerRole = frame[6];
	uint32_t session = _get32(&frame[8]);
	uint32_t sequence = _get32(&frame[12]);
	if (memcmp(frame, "MGNL", 4) || frame[4] != NETLINK_PROTOCOL) {
		_netlinkClose(net, "protocol mismatch");
		return;
	}
	if (frame[7] != 2 || peerRole == net->role || peerRole > GBA_NETLINK_JOIN) {
		_netlinkClose(net, "peer role mismatch");
		return;
	}
	if (type == NETLINK_HELLO) {
		if (net->role != GBA_NETLINK_HOST) {
			_netlinkClose(net, "unexpected hello");
			return;
		}
		_normaliseClock(net);
		if (!net->session) {
			net->session = _newSession(net);
		}
		/* 姣忎釜瀛愭満鍗曠嫭鍥?WELCOME锛屽甫涓婂畠鍦ㄨ繖鏍圭數缂嗛噷鐨勬Ы鍙凤紙1..3锛夈€?
		 * 妲藉彿鍦?accept 鏃跺氨鍒嗛厤濂斤紝鍜屾槸鍝潯 socket 鏃犲叧锛岀儹鎻掓嫈鍚庡彲浠ュ鐢ㄣ€?*/
		_sendFrameDirect(net, peer, NETLINK_WELCOME, 0, peer->slot, 0);
		mLOG(GBA_SIO, INFO, "NETLINK HANDSHAKE role=host slot=%d session=%08X",
			(int) peer->slot, net->session);
		return;
	}
	if (type == NETLINK_WELCOME) {
		if (net->role != GBA_NETLINK_JOIN || !session || _connectionState(net) != GBA_NETLINK_HANDSHAKE) {
			_netlinkClose(net, "unexpected welcome");
			return;
		}
		net->session = session;
		net->localSlot = _get16(&frame[16]);
		if (!net->localSlot || net->localSlot > 3) {
			net->localSlot = 1;
		}
		peer->slot = net->localSlot;
		_diagUseSlot(net);
		net->linkTime = _get32(&frame[20]);
		_queue(net, NETLINK_READY_FRAME, 0, 0, 0);
		_setConnectionState(net, GBA_NETLINK_READY);
		_setCableRegisters(net, _isCableReady(net));
		_publishMultiMode(net);
		mLOG(GBA_SIO, INFO, "NETLINK CONNECTED role=join session=%08X", net->session);
		return;
	}
	if (type == NETLINK_READY_FRAME) {
		/* 4 浜猴細姣忓彴瀛愭満閮戒細鍙戜竴娆?READY銆傚彧鏈夌涓€鍙版妸涓绘満鎺ㄨ繘 READY锛?
		 * 鍚庨潰鐨勪笉鑳藉啀褰撴垚鈥滄剰澶栤€濇妸鏁存潯閾捐矾鍏虫帀銆?*/
		if (net->role != GBA_NETLINK_HOST || !net->session || session != net->session) {
			_netlinkClose(net, "unexpected ready");
			return;
		}
		if (_connectionState(net) != GBA_NETLINK_READY) {
			_setConnectionState(net, GBA_NETLINK_READY);
			_setCableRegisters(net, _isCableReady(net));
			_publishMultiMode(net);
			mLOG(GBA_SIO, INFO, "NETLINK CONNECTED role=host session=%08X", net->session);
		}
		return;
	}
	if (!_isReady(net) || !net->session || session != net->session) {
		/* 4 浜?hub锛氬瓙鏈虹儹鎻掓嫈鏃朵細鏈夋棫 session 鐨勬畫甯э紝涓绘満鐩存帴涓㈠純锛?
		 * 涓嶈兘鍥犱负涓€鍙扮殑鏃у抚鎶婃暣鏍圭數缂嗘柇鎺夈€?*/
		if (net->role == GBA_NETLINK_HOST) {
			return;
		}
		_netlinkClose(net, "session mismatch");
		return;
	}
	/* 鏀跺埌浠讳綍涓€甯ч兘璇存槑瀵圭鍦ㄥ満锛氬彧鍒锋柊杩欎竴鍙扮殑鏃堕棿鎴筹紝鍒妸鍒彴鐨勭姸鎬佸甫杩涙潵銆?*/
	peer->seenAt = _diagNowMs();
	switch (type) {
	case NETLINK_START:
		if (net->role != GBA_NETLINK_JOIN) {
			_netlinkClose(net, "start sent to host");
			return;
		}
		_startJoinTransfer(net, frame);
		break;
	case NETLINK_PRELOAD:
		/* 瀛愭満鎻愬墠閫佹潵鐨勨€滆繖涓€鎷嶈鍙戠殑瀛椻€濄€備富鏈烘敹鍒板氨瀛樼潃锛屽紑浼犺緭鏃剁洿鎺ョ敤锛?
		 * 濡傛灉杩欎竴鎷嶅凡缁忓湪绛?DATA锛岄『鎵嬫妸瀹冭ˉ涓婏紝鐪佹帀涓€涓線杩斻€?*/
		if (net->role == GBA_NETLINK_HOST) {
			peer->preloadWord = _get16(&frame[16]);
			peer->preloadAt = _diagNowMs();
			peer->preloadValid = true;
			if (net->transferActive && !net->remoteDataReady
					&& peer->slot >= 1 && peer->slot <= 3) {
				net->received[peer->slot] = peer->preloadWord;
				net->slotMask |= (uint16_t) (1u << peer->slot);
				net->remoteDataReady = true;
			}
		}
		break;
	case NETLINK_DATA:
		if (net->role == GBA_NETLINK_HOST && !net->transferActive
				&& sequence <= net->transferSequence) {
			break;
		}
		if (net->role == GBA_NETLINK_HOST && net->syntheticData
				&& sequence == net->transferSequence) {
			/* 鎴戜滑宸茬粡鎸夆€滃绔己甯€濇妸杩欐浼犺緭鏀跺熬浜嗭紝瀵圭杩熷埌鐨?DATA
			 * 鐩存帴涓㈠純锛屼笉鑳藉啀褰撴垚搴忓垪閿欒鎶婅繛鎺ユ柇鎺夈€?*/
			break;
		}
		if (net->role != GBA_NETLINK_HOST) {
			_netlinkClose(net, "unexpected data sequence");
			return;
		}
		if (!net->transferActive || sequence != net->transferSequence) {
			/* 4 浜猴細鏌愬彴瀛愭満鎱竴鎷嶏紙杩樺湪涓婁竴杞?宸茬粡鍒颁笅涓€杞級鏃讹紝瀹冪殑 DATA
			 * 鐩存帴涓㈡帀鍗冲彲鈥斺€旂湡鏈轰笂缂烘Ы灏辨槸 FFFF锛屼笉浼氬洜姝ゆ柇寮€鏁存牴鐢电紗銆?*/
			break;
		}
		{
			/* 4 浜猴細姣忓彴瀛愭満鐨勫瓧鎸夎嚜宸辩殑妲藉彿钀戒綅锛屾敹榻?slotExpect 鎵嶇畻瀹屾垚銆?
			 * 妲藉彿鏉ヨ嚜 peer 鑷繁锛屼笉鍐嶉潬鍏ㄥ眬 handlingSlot銆?*/
			uint16_t slot = peer->slot;
			if (!slot || slot > 3) {
				break;
			}
			uint16_t bit = (uint16_t) (1u << slot);
			if (net->slotMask & bit) {
				break;
			}
			net->received[slot] = _get16(&frame[16]);
			net->slotMask |= bit;
			if ((net->slotMask & net->slotExpect) == net->slotExpect) {
				net->remoteDataReady = true;
			}
			_diagHostDataMs += (unsigned) (_diagNowMs() - _hostStartAt);
		}
		break;
	case NETLINK_GP:
		peer->gp = _get16(&frame[16]);
		++peer->gpSeq;
		_commitGp(net, true);
		_logGp(net, "rx", peer->gp, net->d.p ? net->d.p->rcnt : 0);
		/* 瀵圭鍒氭妸瀹冪殑绾夸綅鍛婅瘔鎴戯紝鎴戞妸鑷繁鐨勫洖缁欏畠锛堜笉閲嶅鍙戝悓涓€涓€硷紝
		 * 閬垮厤涓ょ鏃犻檺浜掔瓟锛夈€傝繖鏍封€滃啓涓€鏍圭嚎 鈫?璇诲洖瀵规柟鐢靛钩鈥濇墠鏄湡鏈烘椂搴忋€?*/
		if (net->localGp != net->gpLastSent) {
			_queue(net, NETLINK_GP, 0, net->localGp, 0);
			net->gpLastSent = net->localGp;
			_flush(net);
		}
		break;
	case NETLINK_MODE:
		_handlePeerMode(net, peer, frame);
		break;
	case NETLINK_NSTART:
		if (net->role != GBA_NETLINK_JOIN) {
			break;
		}
		{
			uint32_t seq = _get32(&frame[12]);
			uint32_t data = _get16(&frame[16]) | ((uint32_t) _get16(&frame[18]) << 16);
			uint32_t reply = 0xFFFFFFFF;
			if (net->normalActive) {
				reply = _normalReadData(net);
				_diagNSend = reply;
				_normalComplete(net, data, true);
			}
			_queueNormal(net, NETLINK_NDATA, seq, reply);
		}
		break;
	case NETLINK_NDATA:
		if (net->role != GBA_NETLINK_HOST) {
			break;
		}
		{
			uint32_t seq = _get32(&frame[12]);
			uint32_t data = _get16(&frame[16]) | ((uint32_t) _get16(&frame[18]) << 16);
			if (net->normalActive && net->normalMaster && seq == net->normalSeq) {
				if (_diagNowMs() >= net->normalReadyAt) {
					_normalComplete(net, data, true);
				} else {
					/* 杩樻病鍒拌妭鎷嶏細鍏堝瓨鐫€锛岀瓑 _process 閲屽啀瀹屾垚锛?
					 * 缁欏瓙鏈?CPU 鏃堕棿鍘诲噯澶囦笅涓€涓搷搴斻€?*/
					net->normalPending = true;
					net->normalPendingData = data;
				}
			}
		}
		break;
	case NETLINK_CLOSE:
		/* 4 浜猴細涓€鍙板瓙鏈烘甯搁€€鍑哄彧鎽樻帀瀹冭嚜宸憋紝鍓╀笅鐨勪汉缁х画鐜╋紱
		 * 鏈€鍚庝竴鍙拌蛋浜嗘墠缁撴潫鏁存牴鐢电紗銆?*/
		if (net->role == GBA_NETLINK_HOST && _attachedPeers(net) > 1) {
			_peerDetach(net, peer, "peer left the cable");
			break;
		}
		_netlinkClose(net, "peer requested close");
		break;
	case NETLINK_NREADY:
		net->normalPeerReady = _get16(&frame[16]) != 0;
		break;
	case NETLINK_UART:
		net->uartInbox = (uint16_t) (_get16(&frame[16]) & 0xFF);
		net->uartInboxValid = true;
		break;
	case NETLINK_SLOTS:
		/* 涓绘満鎶婂洓涓Ы鎵撳寘骞挎挱杩囨潵锛氱湡鏈轰笂浼犲畬涔嬪悗鎵€鏈?GBA 鐨?
		 * SIOMULTI0-3 鍐呭鐩稿悓锛屾墍浠ュ瓙鏈哄湪杩欓噷涓€娆℃€ф嬁鍒板叏閮ㄣ€?*/
		if (net->role != GBA_NETLINK_JOIN || !net->d.p) {
			break;
		}
		{
			/* 鍙杩欎竴娆′紶杈撶殑 SLOTS锛氳繜鍒扮殑涓婁竴杞箍鎾笉鑳借鐩栧綋鍓嶅瘎瀛樺櫒銆?*/
			uint32_t slotSeq = _get32(&frame[12]);
			if ((int32_t) (slotSeq - net->transferSequence) < 0) {
				break;
			}
			net->received[0] = _get16(&frame[24]);
			net->received[1] = _get16(&frame[26]);
			net->received[2] = _get16(&frame[16]);
			net->received[3] = _get16(&frame[18]);
			net->awaitingSlots = false;
			if (net->transferActive) {
				_finish(net);
			} else {
				/* 鏈満宸茬粡鎸夎嚜宸辩殑鏃堕挓鏀跺畬杩欎竴娆′簡锛堝瓙鏈轰笉鐭ラ亾鍒殑妲斤級锛?
				 * 鍥涙Ы骞挎挱鍒板緱鏅氫竴鐐癸細鐩存帴琛ュ啓杩涘瘎瀛樺櫒锛屽惁鍒欐父鎴忚鍒扮殑
				 * SIOMULTI2/3 姘歌繙鏄?FFFF銆?*/
				struct GBASIO* sio = net->d.p;
				{
		/* experiment: mask bit14 out of received words to see if the game echoes it back */
		uint16_t m = getenv("RETROTOOL_MASK_4K") ? (uint16_t) 0x3FFF : (uint16_t) 0xFFFF;
		/* only mask slots that actually carried data; absent slots must stay 0xFFFF */
		for (int ri = 0; ri < 4; ++ri) { if (net->slotMask & (1u << ri)) { net->received[ri] &= m; } }
	}
	sio->p->memory.io[REG_SIOMULTI0 >> 1] = net->received[0];
				sio->p->memory.io[REG_SIOMULTI1 >> 1] = net->received[1];
				sio->p->memory.io[REG_SIOMULTI2 >> 1] = net->received[2];
				sio->p->memory.io[REG_SIOMULTI3 >> 1] = net->received[3];
			}
		}
		break;
	case NETLINK_SYNC:
		peer->syncFrame = _get16(&frame[16]) | ((uint32_t) _get16(&frame[18]) << 16);
		break;
	default:
		_netlinkClose(net, "unexpected frame type");
		break;
	}
}

static void _receive(struct GBASIONetlink* net) {
#ifdef _WIN32
	if (net->ioThreadStarted) {
		uint8_t frame[GBA_NETLINK_FRAME_SIZE];
		bool have = false;
		net->rxEchoValid = false;
		EnterCriticalSection(&_ioLock);
		if (net->rxQueueCount) {
			unsigned slot = net->rxQueueHead;
			if (net->role == GBA_NETLINK_JOIN && net->rxQueue[slot].frame[5] == NETLINK_START
					&& (net->transferActive || net->hasPendingStart)
					&& net->d.p && net->d.p->mode == SIO_MULTI) {
				/* 涓婁竴涓紶杈撹繕娌℃敹灏撅細鎶?START 鐣欏湪闃熷垪閲屼繚鎸侀『搴忥紝
				 * 涓嶈濉炶繘 pendingStart 鍐嶆挒涓婄涓夊抚銆?*/
				LeaveCriticalSection(&_ioLock);
				return;
			}
			memcpy(frame, net->rxQueue[slot].frame, GBA_NETLINK_FRAME_SIZE);
			net->rxEchoValid = net->rxQueue[slot].echoed;
			net->rxEchoWord = net->rxQueue[slot].echoWord;
			net->rxQueueHead = (net->rxQueueHead + 1) % GBAS_NETLINK_RX_CAPACITY;
			--net->rxQueueCount;
			have = true;
		}
		LeaveCriticalSection(&_ioLock);
		if (!have || !net->peers[0].attached) {
			return;
		}
		memcpy(net->peers[0].rx, frame, GBA_NETLINK_FRAME_SIZE);
		_handle(net, &net->peers[0]);
		return;
	}
#endif
	/* 姣忎釜 peer 鏈夎嚜宸辩殑鏀跺抚缂撳啿锛氫笁鍙板瓙鏈虹殑鍗婂抚涓嶄細鎼呭湪涓€璧枫€?*/
	for (int i = 0; i < 3 && !net->closing; ++i) {
		struct GBASIONetlinkPeer* peer = &net->peers[i];
		if (!peer->attached) {
			continue;
		}
		for (;;) {
			ssize_t got = SocketRecv(peer->socket, peer->rx + peer->rxSize,
				GBA_NETLINK_FRAME_SIZE - peer->rxSize);
			if (got > 0) {
				peer->rxSize += (size_t) got;
				if (peer->rxSize == GBA_NETLINK_FRAME_SIZE) {
					peer->rxSize = 0;
					_logFrameTime("in", peer->rx);
					_handle(net, peer);
					if (net->closing) {
						break;
					}
				}
				continue;
			}
			if (!got) {
				_peerDetach(net, peer, "peer disconnected");
			} else if (!SocketWouldBlock()) {
				_peerDetach(net, peer, "receive failed");
			}
			break;
		}
	}
}

static void _tcpConnected(struct GBASIONetlink* net) {
	net->connectingSocket = false;
	SocketSetBlocking(net->socket, false);
	SocketSetTCPPush(net->socket, true);
	_setConnectionState(net, GBA_NETLINK_HANDSHAKE);
	if (net->role == GBA_NETLINK_JOIN) {
		/* 瀛愭満鍙湁涓€涓绔細杩炰笂灏辨槸妲?1锛岀湡姝ｇ殑妲藉彿绛?WELCOME 涓嬪彂銆?*/
		_peerAttach(net, 0, net->localSlot ? net->localSlot : 1, net->socket);
		_queue(net, NETLINK_HELLO, 0, 0, 0);
	}
	mLOG(GBA_SIO, INFO, "NETLINK TCP_CONNECTED role=%s", _roleName(net));
}

static void _beginConnect(struct GBASIONetlink* net, uint64_t now) {
	bool connected = false;
	net->socket = SocketConnectTCPNonBlocking(net->remotePort, &net->remoteAddress, &connected);
	if (getenv("RETROTOOL_LINK_TRACE")) {
		fprintf(stderr, "[netlink] connect attempt: ip=%08X port=%d sock=%d connected=%d err=%d now=%llu\n",
			(unsigned) net->remoteAddress.ipv4, net->remotePort,
			(int) net->socket, (int) connected, SocketError(),
			(unsigned long long) now);
	}
	if (SOCKET_FAILED(net->socket)) {
		net->nextConnectAttempt = now + NETLINK_CONNECT_RETRY_CYCLES;
		return;
	}
	net->connectingSocket = !connected;
	if (connected) {
		_tcpConnected(net);
	} else {
		/* Windows 涓婇潪闃诲 connect 鍒版病浜虹洃鍚殑绔彛鏃讹紝select 鍙兘涓€鐩翠笉鎶ラ敊
		 * 锛圫YN 琚涪寮?閲嶄紶锛夛紝浜庢槸鈥滃姞鍏ユ柟鍏堝惎鍔ㄣ€佷富鏈哄悗鍚姩鈥濅細姘歌繙鍗″湪 CONNECTING銆?
		 * 杩欓噷鐢ㄥ閽熻涓€涓埅姝㈡椂闂达紝瓒呮椂灏变涪鎺?socket 閲嶆潵銆?*/
		net->connectDeadline = (uint64_t) time(NULL) * 1000 + 750;
		if (getenv("RETROTOOL_LINK_TRACE")) {
			fprintf(stderr, "[netlink] connect pending, deadline=%llu\n",
				(unsigned long long) net->connectDeadline);
		}
	}
}

static void _pollConnect(struct GBASIONetlink* net, uint64_t now) {
	if (SOCKET_FAILED(net->socket)) {
		if (now >= net->nextConnectAttempt) {
			_beginConnect(net, now);
		}
		return;
	}
	if (!net->connectingSocket) {
		return;
	}
	if ((uint64_t) time(NULL) * 1000 >= net->connectDeadline) {
		/* 杩炴帴涓€鐩村浜?pending锛氫涪寮冨苟閲嶈瘯锛岄伩鍏嶆案涔呭崱浣?*/
		if (getenv("RETROTOOL_LINK_TRACE")) {
			fprintf(stderr, "[netlink] connect pending timeout, retrying\n");
		}
		SocketClose(net->socket);
		net->socket = INVALID_SOCKET;
		net->connectingSocket = false;
		net->nextConnectAttempt = now;
		return;
	}
	Socket writable[1] = { net->socket };
	Socket errors[1] = { net->socket };
	int polled = SocketPoll(1, NULL, writable, errors, 0);
	if (getenv("RETROTOOL_LINK_TRACE")) {
		fprintf(stderr, "[netlink] poll: r=%d err=%d\n", polled, SocketError());
	}
	if (polled <= 0) {
		return;
	}
	int error = SocketGetConnectionError(net->socket);
	if (!error) {
		_tcpConnected(net);
		return;
	}
	SocketClose(net->socket);
	net->socket = INVALID_SOCKET;
	net->connectingSocket = false;
	net->nextConnectAttempt = now + NETLINK_CONNECT_RETRY_CYCLES;
}

static void _accept(struct GBASIONetlink* net) {
	if (net->role != GBA_NETLINK_HOST || SOCKET_FAILED(net->listener)) {
		return;
	}
	/* 鍙湪鍙戦€侀槦鍒楃┖鐨勬椂鍊欐帴鏂版満锛氶槦棣栧抚姝ｅ湪骞挎挱鏃舵帴杩涙潵鐨勮瘽锛屽畠浼氭妸
	 * 鍗婂抚褰撴垚寮€澶淬€倀ransferActive 涓嶅奖鍝嶁€斺€旈偅鏃堕槦鍒楁槸绌虹殑锛屾帴杩涙潵瀹夊叏銆?*/
	if (net->txCount) {
		return;
	}
	for (;;) {
		if (_attachedPeers(net) >= 3) {
			return;
		}
		Socket accepted = SocketAccept(net->listener, NULL);
		if (SOCKET_FAILED(accepted)) {
			return;
		}
		SocketSetBlocking(accepted, false);
		SocketSetTCPPush(accepted, true);
		bool freshCable = _attachedPeers(net) == 0;
		int index = -1;
		for (int i = 0; i < 3; ++i) {
			if (!net->peers[i].attached) {
				index = i;
				break;
			}
		}
		if (index < 0) {
			SocketClose(accepted);
			return;
		}
		if (freshCable) {
			/* 鏂扮殑杩炴帴 = 涓€鏍规柊鐨勭數缂嗭細鏃?session 鍜屾畫甯у叏閮ㄤ綔搴熴€?*/
			_resetPeerSession(net);
		}
		/* 妲藉彿璺熻繛鎺ラ『搴忚蛋锛氱涓€涓槸 1 鍙峰瓙鏈猴紝鏂紑鍚庢Ы浣嶅彲澶嶇敤銆?*/
		_peerAttach(net, index, (uint16_t) (index + 1), accepted);
		if (index == 0) {
			net->socket = accepted;
		}
		if (freshCable) {
			_tcpConnected(net);
		} else {
			mLOG(GBA_SIO, INFO, "NETLINK extra peer attached slot=%d", index + 1);
		}
	}
}

/* 寰绾ф椂閽燂細鍙敤浜庘€滃凡缁忓埌绔欑殑鏁版嵁鍒啀澶氱瓑 1ms鈥濄€?*/
static uint64_t _nowUs(void) {
#ifdef _WIN32
	static LARGE_INTEGER freq;
	static bool freqInit;
	if (!freqInit) {
		QueryPerformanceFrequency(&freq);
		freqInit = true;
	}
	LARGE_INTEGER counter;
	QueryPerformanceCounter(&counter);
	if (!freq.QuadPart) {
		return _diagNowMs() * 1000;
	}
	return (uint64_t) ((counter.QuadPart * 1000000ULL) / (uint64_t) freq.QuadPart);
#else
	struct timespec ts;
	clock_gettime(CLOCK_MONOTONIC, &ts);
	return (uint64_t) ts.tv_sec * 1000000ULL + (uint64_t) (ts.tv_nsec / 1000);
#endif
}

static bool _waitForSocket(struct GBASIONetlink* net, int timeoutMs) {
	if (!_attachedPeers(net)) {
		return false;
	}
#ifdef _WIN32
	if (net->ioThreadStarted) {
		uint64_t t0 = _diagNowMs();
		bool have = net->rxQueueCount != 0;
		if (!have && net->ioEvent) {
			WaitForSingleObject((HANDLE) net->ioEvent, (DWORD) timeoutMs);
			have = net->rxQueueCount != 0;
		}
		if (_diagFile) {
			unsigned took = (unsigned) (_diagNowMs() - t0);
			_diagWaits++;
			_diagWaitMs += took;
			if (have) {
				_diagWaitHit++;
			} else {
				_diagWaitZero++;
			}
			if (took > _diagWaitMax) {
				_diagWaitMax = took;
			}
		}
		if (have) {
			_receive(net);
			return true;
		}
		return false;
	}
#endif
	uint64_t t0 = _diagNowMs();
	bool have = false;
	unsigned handledBefore = _rxHandled;
	if (timeoutMs > 0) {
		/* 浜ゆ帴鏂囨。閲屸€滀富鏈烘瘡绉?950ms 鍗″湪 select 涓娾€濈殑鏍瑰洜锛歐indows 鐨?
		 * select 绮掑害鏄?1ms锛岃€屽绔?DATA 鍦ㄦ湰鏈?灞€鍩熺綉閲岄€氬父鍑犲崄寰灏卞埌銆?
		 * 杩欓噷鍏堢敤闈為樆濉?recv 蹇€熻疆璇竴灏忔锛堟渶澶?200碌s锛夛紝鎹″埌灏辩珛鍒昏繑鍥烇紱
		 * 鎹′笉鍒板啀閫€鍥炴甯哥殑 1ms 绛夊緟銆侰PU 寮€閿€绾?10%锛屾崲鎺夊ぇ閮ㄥ垎绌虹瓑銆?*/
		uint64_t spinStart = _nowUs();
		for (;;) {
			_receive(net);
			if (_rxHandled != handledBefore) {
				have = true;
				break;
			}
			if ((int64_t) (_nowUs() - spinStart) >= 200) {
				break;
			}
		}
	}
	if (!have) {
		/* 4 浜?hub锛氱瓑 DATA 鏃惰鍚屾椂鐩潃鎵€鏈夊瓙鏈猴紝鍙?select 涓?socket 浼?
		 * 鍦ㄥ埆鐨勫瓙鏈哄凡缁忓埌鏁版嵁鏃剁櫧鐫℃弧 1ms銆?*/
		Socket readable[3];
		size_t count = 0;
		for (int i = 0; i < 3; ++i) {
			if (net->peers[i].attached) {
				readable[count++] = net->peers[i].socket;
			}
		}
		int result = SocketPoll(count, readable, NULL, NULL, timeoutMs);
		if (result > 0) {
			_receive(net);
			have = true;
		}
	}
	if (_diagFile) {
		unsigned took = (unsigned) (_diagNowMs() - t0);
		_diagWaits++;
		_diagWaitMs += took;
		if (have) {
			_diagWaitHit++;
		} else {
			_diagWaitZero++;
		}
		if (took > _diagWaitMax) {
			_diagWaitMax = took;
		}
	}
	return have;
}

void GBASIONetlinkCreate(struct GBASIONetlink* net) {
	memset(net, 0, sizeof(*net));
	net->listener = INVALID_SOCKET;
	net->socket = INVALID_SOCKET;
	net->d.init = _init;
	net->d.deinit = _deinit;
	net->d.load = _load;
	net->d.unload = _unload;
	net->d.writeRegister = _nlWrite;
	net->normal.parent = net;
	net->joybus.parent = net;
	net->joybus.d.init = _joybusDrvInit;
	net->joybus.d.deinit = _joybusDrvDeinit;
	net->joybus.d.load = _joybusDrvLoad;
	net->joybus.d.unload = _joybusDrvUnload;
	net->joybus.d.writeRegister = _joybusDrvWrite;
	net->normal.d.init = _normalDrvInit;
	net->normal.d.deinit = _normalDrvDeinit;
	net->normal.d.load = _normalDrvLoad;
	net->normal.d.unload = _normalDrvUnload;
	net->normal.d.writeRegister = _normalDrvWrite;
	net->rcnt.parent = net;
	net->rcnt.d.init = _rcntInit;
	net->rcnt.d.deinit = _rcntDeinit;
	net->rcnt.d.writeRegister = _rcntWrite;
	net->event.context = net;
	net->event.name = "GBA SIO Netlink";
	net->event.callback = _process;
	net->event.priority = 0x80;
	_setConnectionState(net, GBA_NETLINK_DISCONNECTED);
}

void GBASIONetlinkDestroy(struct GBASIONetlink* net) {
	_sendCloseBestEffort(net);
#ifdef _WIN32
	_ioThreadStop(net);
#endif
	if (net->d.p && mTimingIsScheduled(&net->d.p->p->timing, &net->event)) {
		mTimingDeschedule(&net->d.p->p->timing, &net->event);
	}
	for (int i = 0; i < 3; ++i) {
		if (net->peers[i].attached) {
			if (!SOCKET_FAILED(net->peers[i].socket)) {
				SocketClose(net->peers[i].socket);
			}
			memset(&net->peers[i], 0, sizeof(net->peers[i]));
			net->peers[i].socket = INVALID_SOCKET;
		}
	}
	if (!SOCKET_FAILED(net->socket)) {
		SocketClose(net->socket);
	}
	if (!SOCKET_FAILED(net->listener)) {
		SocketClose(net->listener);
	}
	net->socket = INVALID_SOCKET;
	net->listener = INVALID_SOCKET;
	net->transportActive = false;
	_setConnectionState(net, GBA_NETLINK_DISCONNECTED);
}

bool GBASIONetlinkHost(struct GBASIONetlink* net, int port) {
	net->role = GBA_NETLINK_HOST;
	net->listener = SocketOpenTCP(port, NULL);
	if (SOCKET_FAILED(net->listener) || SOCKET_FAILED(SocketListen(net->listener, 1))) {
		_setError(net, "could not listen on TCP port");
		GBASIONetlinkDestroy(net);
		_setConnectionState(net, GBA_NETLINK_ERROR);
		return false;
	}
	SocketSetBlocking(net->listener, false);
	_setConnectionState(net, GBA_NETLINK_LISTENING);
	return true;
}

bool GBASIONetlinkJoin(struct GBASIONetlink* net, const char* host, int port) {
	net->role = GBA_NETLINK_JOIN;
	if (SocketResolveHost(host, &net->remoteAddress)) {
		_setError(net, "could not resolve host");
		_setConnectionState(net, GBA_NETLINK_ERROR);
		return false;
	}
	net->remotePort = port;
	net->nextConnectAttempt = 0;
	_setConnectionState(net, GBA_NETLINK_CONNECTING);
	return true;
}

enum GBASIONetlinkConnectionState GBASIONetlinkGetState(const struct GBASIONetlink* net) {
	return _connectionState(net);
}

const char* GBASIONetlinkGetError(const struct GBASIONetlink* net) {
	return net->lastError;
}

static bool _init(struct GBASIODriver* driver) {
	struct GBASIONetlink* net = (struct GBASIONetlink*) driver;
	net->transportActive = true;
	_diagInit(net);
	if (_diagFile) {
		fprintf(_diagFile, "# init transportActive=%d\n", (int) net->transportActive);
		fflush(_diagFile);
	}
#ifdef _WIN32
	_ioThreadStart(net);
#endif
	net->lastCycle = driver->p->p->timing.masterCycles;
	_setCableRegisters(net, _isCableReady(net));
	if (!mTimingIsScheduled(&driver->p->p->timing, &net->event)) {
		mTimingSchedule(&driver->p->p->timing, &net->event, 0);
	}
	return true;
}

static void _deinit(struct GBASIODriver* driver) {
	struct GBASIONetlink* net = (struct GBASIONetlink*) driver;
	_traceDump(net);
	if (_rcntFile) {
		fflush(_rcntFile);
	}
	if (_multiFile) {
		fflush(_multiFile);
	}
	net->transportActive = false;
#ifdef _WIN32
	_ioThreadStop(net);
#endif
	if (mTimingIsScheduled(&driver->p->p->timing, &net->event)) {
		mTimingDeschedule(&driver->p->p->timing, &net->event);
	}
}

static bool _load(struct GBASIODriver* driver) {
	struct GBASIONetlink* net = (struct GBASIONetlink*) driver;
	// 杩欎釜椹卞姩鍚屾椂鎸傚湪 MULTI 鍜?NORMAL8/32 涓婏紱鍙湁 MULTI 鎵嶉渶瑕佺淮鎶ょ嚎缂?
	// 鏃堕挓绾厓锛孨ORMAL 妯″紡璧拌嚜宸辩殑 SPI 鐘舵€佹満銆?
	if (driver->p && driver->p->mode != SIO_MULTI) {
		return true;
	}
	// Returning to MULTI begins a new cable-clock epoch. Time spent in GP,
	// Normal or UART mode must not count as silence in the old transfer
	// stream or immediately trigger the join-side ahead hold.
	net->localMultiActive = true;
	for (int i = 0; i < 3; ++i) {
		net->peers[i].gone = false;
	}
	net->cableAnnouncePending = false;
	// 鍥炲埌 MULTI锛欸P 鐨勭嚎鎬佷細璇濈粨鏉燂紝涓嶈兘璁╁畠缁х画寰€ rcnt 閲屽悎骞躲€?
	net->gpModeActive = false;
	net->gpSentInitial = false;
	_resetCableEpoch(net);
	net->lastCycle = driver->p->p->timing.masterCycles;
	_setCableRegisters(net, _isCableReady(net));
	_publishMultiMode(net);
	return true;
}

static bool _unload(struct GBASIODriver* driver) {
	struct GBASIONetlink* net = (struct GBASIONetlink*) driver;
	// 鍙湁浠?MULTI 鍒囧嚭鍘绘墠闇€瑕佺粨鏉熺嚎缂嗕紶杈撴祦锛汵ORMAL 妯″紡鍒囪蛋鏃?
	// 涓嶈璇姤涓€娆?MODE(0)銆?
	if (driver->p && driver->p->mode != SIO_MULTI) {
		return true;
	}
	// Leaving MULTI ends the current transfer stream. The TCP session stays
	// connected for a later return, but no SIO pacing wait may survive into
	// another hardware mode (Pok鑼卪on leaves MULTI while exiting the room).
	net->localMultiActive = false;
	// Re-entering MULTI must require a fresh active announcement from every
	// peer, not the remembered state from the room that just ended.
	for (int i = 0; i < 3; ++i) {
		net->peers[i].multiActive = false;
	}
	_resetCableEpoch(net);
	net->lastCycle = driver->p->p->timing.masterCycles;
	// 杩欓噷杩樼湅涓嶅埌鏂版ā寮忥細GPIO 涔熸槸鑱旀満绾跨殑涓€绉嶅伐浣滄柟寮忥紙琛楅湼鐢?GP 鍋氱嚎缂?
	// 鎺㈡祴锛夛紝杩涘幓鏃跺甯?MODE(0) 浼氳瀵圭浠ヤ负浜鸿蛋浜嗐€佺嚎缂嗗け鏁堛€傛帹杩熷埌
	// _process 閲屾寜 sio->mode 鍐冲畾銆?
	net->cableAnnouncePending = true;
	return true;
}

static bool _rcntInit(struct GBASIODriver* driver) {
	UNUSED(driver);
	return true;
}

static void _rcntDeinit(struct GBASIODriver* driver) {
	UNUSED(driver);
}

static uint16_t _rcntWrite(struct GBASIODriver* driver, uint32_t address, uint16_t value) {
	struct GBASIONetlinkRCNT* observer = (struct GBASIONetlinkRCNT*) driver;
	struct GBASIONetlink* net = observer->parent;
	if (address != REG_RCNT) {
		return value;
	}
	bool wasGp = net->gpModeActive;
	bool nowGp = (value >> 14) == 2;
	uint16_t committed = net->d.p ? net->d.p->rcnt : value;
	if (nowGp) {
		// In GP mode the low nibble is the CPU's output latch/input request;
		// the generic mGBA RCNT path deliberately leaves it to the driver.
		committed = value & 0xC1FF;
		if (net->d.p) {
			net->d.p->rcnt = committed;
		}
	}
	uint16_t previous = net->localGp;
	net->localGp = committed;
	net->gpModeActive = nowGp;
	if (_rcntFile && _rcntThisSecond < 2000) {
		fprintf(_rcntFile, "t=%llu rcnt=%04X com=%04X mode=%d siocnt=%04X gp=%d dir=%X out=%X prev=%04X\n",
			(unsigned long long) _diagNowMs(), value, committed,
			net->d.p ? (int) net->d.p->mode : -1,
			net->d.p ? net->d.p->siocnt : 0, nowGp ? 1 : 0,
			(value >> 4) & 0xF, value & 0xF, previous);
		++_rcntThisSecond;
		if ((_rcntThisSecond & 31) == 0) {
			fflush(_rcntFile);
		}
	}
	if (nowGp && !wasGp) {
		net->gpPrevSiValid = false;
		_cancelTransfer(net, false);
	}
	if (_isReady(net) && (!net->gpSentInitial || previous != committed)) {
		_queue(net, NETLINK_GP, 0, committed, 0);
		net->gpLastSent = committed;
		net->gpSentInitial = true;
		_flush(net);
		if (nowGp) {
			/* GP 鏄湡路浣嶇炕杞細娓告垙鍐欏畬涓€鏍圭嚎浼氱珛鍒昏鍥炴潵銆傝繖閲岀瓑瀵圭鎶婂畠
			 * 鐨勭嚎浣嶉€佽繃鏉ワ紙鏈€澶?2ms锛夛紝鍐嶆妸缁撴灉鍚堝苟杩?RCNT锛岃€屼笉鏄瓑鍒?
			 * 涓嬩竴娆?_process 鎵嶆洿鏂扳€斺€斿惁鍒欒鍒扮殑姘歌繙鏄笂涓€鎷嶇殑鐢靛钩銆?*/
			uint32_t seq = net->peers[0].gpSeq + net->peers[1].gpSeq + net->peers[2].gpSeq;
			uint64_t t0 = _diagNowMs();
			while ((net->peers[0].gpSeq + net->peers[1].gpSeq + net->peers[2].gpSeq) == seq
					&& (_diagNowMs() - t0) < 2) {
				_waitForSocket(net, 1);
			}
		}
	}
	if (nowGp) {
		_commitGp(net, false);
		_logGp(net, "tx", committed, net->d.p ? net->d.p->rcnt : 0);
	}
	return value;
}

/* The master started a transfer after the peer left MULTI. Hardware still
 * clocks the transfer and reports 0xFFFF in the absent slot; without this the
 * write would be swallowed (busy never set, no IRQ) and the game would sit in
 * its link wait loop until its own timeout fired. */
static void _completeAbsentTransfer(struct GBASIONetlink* net, uint16_t siocntValue) {
	struct GBASIO* sio = net->d.p;
	if (!sio) {
		return;
	}
	uint16_t word = sio->p->memory.io[REG_SIOMLT_SEND >> 1];
	_logMulti(net, "ABS", word, 0xFFFF);
	sio->p->memory.io[REG_SIOMULTI0 >> 1] = word;
	sio->p->memory.io[REG_SIOMULTI1 >> 1] = 0xFFFF;
	sio->p->memory.io[REG_SIOMULTI2 >> 1] = 0xFFFF;
	sio->p->memory.io[REG_SIOMULTI3 >> 1] = 0xFFFF;
	sio->rcnt |= 1;
	sio->siocnt = GBASIOMultiplayerClearBusy(sio->siocnt);
	sio->siocnt = GBASIOMultiplayerSetId(sio->siocnt, net->localSlot & 0x3);
	if (_multiFile && _multiThisSecond < 4000) {
		fprintf(_multiFile, "F t=%llu slot=%u siocnt=%04X m0=%04X m1=%04X m2=%04X m3=%04X\n",
			(unsigned long long) _diagNowMs(), (unsigned) (sio->p->timing.masterCycles - net->lastCycle), (unsigned) net->localSlot, sio->siocnt,
			net->received[0], net->received[1], net->received[2], net->received[3]);
		++_multiThisSecond;
	}
	net->received[0] = word;
	net->received[1] = 0xFFFF;
	net->received[2] = 0xFFFF;
	net->received[3] = 0xFFFF;
	net->transferActive = false;
	net->transferState = GBA_NETLINK_IDLE;
	if (net->role == GBA_NETLINK_HOST && _isReady(net)) {
		_queue(net, NETLINK_SLOTS, net->transferSequence, 0xFFFF, 0xFFFF);
	}
	_setCableRegisters(net, false);
	if (siocntValue & 0x4000) {
		GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
	}
}

/* ---- NORMAL32 / NORMAL8 涓茶 ----------------------------------------
 * 椹溅/琛楅湼鐨勨€滃闈㈠湪涓嶅湪鈥濇帰娴嬨€佸崟鍗?multiboot銆佹棤绾块€傞厤鍣ㄧ殑 SPI 閮藉湪杩欎竴灞傘€?
 * 鍗忚锛氫富鏈哄啓 SIOCNT.start锛堝唴閮ㄦ椂閽燂級鈫?鍙?NSTART锛堝甫鑷繁鐨?32 浣嶆暟鎹級锛?
 * 浠庢満濡傛灉鍦ㄧ瓑鏃堕挓灏卞洖 NDATA锛堝甫瀹冪殑鏁版嵁锛夊苟瀹屾垚锛涗富鏈烘敹鍒板悗瀹屾垚銆?
 * 娌℃湁瀵圭鏃舵寜纭欢琛屼负浠?0xFFFFFFFF 瀹屾垚锛圫I 琚笂鎷変负楂橈級銆?*/

/* NORMAL8 璧?SIODATA8锛? 浣嶏級锛孨ORMAL32 璧?SIODATA32銆?
 * 浠ュ墠涓ょ妯″紡鍏辩敤涓€涓?32 浣嶅瘎瀛樺櫒锛? 浣嶆ā寮忥紙鏃犵嚎閫傞厤鍣?RFU 鐢ㄧ殑灏辨槸瀹冿級
 * 浼氬绔鍒伴敊璇殑楂樹綅瀛楄妭銆?*/
static bool _normalIs8Bit(const struct GBASIONetlink* net) {
	return net->d.p && net->d.p->mode == SIO_NORMAL_8;
}

static uint32_t _normalReadData(struct GBASIONetlink* net) {
	if (!net->d.p) {
		return 0xFFFFFFFF;
	}
	if (_normalIs8Bit(net)) {
		return net->d.p->p->memory.io[REG_SIODATA8 >> 1] & 0xFF;
	}
	return (uint32_t) net->d.p->p->memory.io[REG_SIODATA32_LO >> 1]
		| ((uint32_t) net->d.p->p->memory.io[REG_SIODATA32_HI >> 1] << 16);
}

static void _normalWriteData(struct GBASIONetlink* net, uint32_t data) {
	if (!net->d.p) {
		return;
	}
	if (_normalIs8Bit(net)) {
		net->d.p->p->memory.io[REG_SIODATA8 >> 1] = (uint16_t) (data & 0xFF);
		return;
	}
	net->d.p->p->memory.io[REG_SIODATA32_LO >> 1] = (uint16_t) data;
	net->d.p->p->memory.io[REG_SIODATA32_HI >> 1] = (uint16_t) (data >> 16);
}

static void _normalComplete(struct GBASIONetlink* net, uint32_t received, bool irq) {
	struct GBASIO* sio = net->d.p;
	_normalWriteData(net, received);
	/* NORMAL 妯″紡閫愪紶杈撴姄鍖咃細鍗曞崱 multiboot 鐨?payload 璧扮殑鏄?Normal 32bit锛?
	 * 涓绘満 BIOS 鍙戝姞瀵嗗瓧銆佸瓙鏈?BIOS 瑙ｅ瘑锛屽嚭闂鏃堕渶瑕佺湅娓呮瘡涓?32 浣嶅瓧銆?*/
	if (_multiFile && _multiThisSecond < 4000) {
		fprintf(_multiFile, "N t=%llu role=%s tx=%08X rx=%08X\n",
			(unsigned long long) _diagNowMs(), _roleName(net),
			_diagNSend, received);
		if ((++_multiThisSecond & 31) == 0) {
			fflush(_multiFile);
		}
	}
	if (sio) {
		sio->siocnt &= ~0x0080;
		sio->siocnt |= 0x0004; /* SI 楂?= 绌洪棽 */
		if (irq && (sio->siocnt & 0x4000)) {
			GBARaiseIRQ(sio->p, GBA_IRQ_SIO, 0);
		}
	}
	net->normalActive = false;
	net->normalMaster = false;
	_diagNRecv = received;
	++_diagNormal;
	if (net->role == GBA_NETLINK_JOIN) {
		_queueNormal(net, NETLINK_NREADY, 0, 0);
	}
}

static void _queueNormal(struct GBASIONetlink* net, enum NetlinkFrameType type, uint32_t seq, uint32_t data) {
	if (_queue(net, type, seq, (uint16_t) data, (uint16_t) (data >> 16))) {
		_flush(net);
	}
}

static uint16_t _nlNormalWrite(struct GBASIONetlink* net, uint16_t value) {
	if (!(value & 0x0080)) {
		return value;
	}
	if (value & 0x0001) {
		/* 鍐呴儴鏃堕挓 = 涓绘満锛氬彂璧蜂竴娆′紶杈?*/
		if (!net->normalActive) {
			net->normalActive = true;
			net->normalMaster = true;
			++net->normalSeq;
			net->normalDeadline = _diagNowMs() + 30;
			/* 缁欏瓙鏈轰竴鐐瑰鐞嗘椂闂达紙鐪熸満 256KHz 浼?32 浣嶇害 125碌s锛屽瓙鏈鸿繕瑕?
			 * 璺?BIOS 鎵嶈兘鍑嗗涓嬩竴涓瓧锛夈€?ms 鏄繚瀹堝€笺€?*/
			net->normalReadyAt = _diagNowMs() + 1;
			net->normalPending = false;
			_diagNSend = _normalReadData(net);
			_queueNormal(net, NETLINK_NSTART, net->normalSeq, _diagNSend);
		}
		value |= 0x0080; /* 瀹屾垚鍓嶄繚鎸?busy */
	} else if (!net->normalActive) {
		/* 澶栭儴鏃堕挓 = 浠庢満锛氱瓑涓绘満鐨勬椂閽?*/
		net->normalActive = true;
		net->normalMaster = false;
		net->normalDeadline = _diagNowMs() + 500;
		_queueNormal(net, NETLINK_NREADY, 0, 1);
	}
	return value;
}

/* UART 妯″紡锛圫IOCNT 0x3000锛夛細8 浣嶅紓姝ヤ覆鍙ｏ紝涓ゅ彴鏈哄櫒鍚勮嚜鏀跺彂銆佷簰涓嶆彁渚涙椂閽熴€?
 * 鐪熸満 9600bps 涓€涓瓧鑺傜害 1ms锛涜繖閲屾寜鈥滄湰鏈鸿繖涓€鎷嶇珛鍗冲畬鎴愨€濆鐞嗭細鎶婂瓧鑺傚彂鍑哄幓锛?
 * 鍚屾椂鍙栧洖涓婁竴娆℃敹鍒扮殑瀛楄妭锛堟病鏀跺埌灏辨槸 0xFF锛岀瓑浜庣嚎琚笂鎷変负楂橈級銆?*/
static uint16_t _nlUartWrite(struct GBASIONetlink* net, uint16_t value) {
	if (!(value & 0x0080) || !net->d.p) {
		return value;
	}
	uint8_t out = (uint8_t) (net->d.p->p->memory.io[REG_SIODATA8 >> 1] & 0xFF);
	++net->normalSeq;
	_diagNSend = out;
	_diagNormal++;
	if (_isReady(net)) {
		_queue(net, NETLINK_UART, net->normalSeq, out, net->d.p->siocnt);
		_flush(net);
	}
	uint8_t in = net->uartInboxValid ? (uint8_t) net->uartInbox : 0xFF;
	net->uartInboxValid = false;
	_diagNRecv = in;
	net->d.p->p->memory.io[REG_SIODATA8 >> 1] = in;
	net->d.p->siocnt &= (uint16_t) ~0x0080u;
	net->d.p->siocnt |= 0x0004; /* SI 楂?= 绌洪棽 */
	if (value & 0x4000) {
		GBARaiseIRQ(net->d.p->p, GBA_IRQ_SIO, 0);
	}
	return (uint16_t) (value & ~0x0080u);
}

static uint16_t _nlWrite(struct GBASIODriver* driver, uint32_t address, uint16_t value) {
	struct GBASIONetlink* net = (struct GBASIONetlink*) driver;
	if (address == REG_SIOMLT_SEND) {
		/* 棰勮浇锛氬瓙鏈烘父鎴忎竴鍐欏ソ鈥滆繖涓€鎷嶈鍙戝嚭鍘荤殑瀛椻€濓紝灏辩珛鍒诲彂缁欎富鏈恒€?
		 * 鐪熸満涓婅繖涓瓧鍦ㄦ椂閽熸潵涔嬪墠灏卞凡缁忚杩涚Щ浣嶅瘎瀛樺櫒浜嗭紱鎴戜滑鎻愬墠鍙戯紝
		 * 涓绘満寮€浼犺緭鏃舵暟鎹€氬父宸茬粡鍦ㄦ墜锛屼簬鏄笉闇€瑕佸湪杈圭晫鍐荤粨涓€涓線杩斻€?*/
		if (net->role == GBA_NETLINK_JOIN && _isReady(net)) {
			_queuePreload(net, value);
			_flush(net);
		}
		/* 璋冭瘯鐢細璁颁笅鈥滄父鎴忓啓鍙戦€佸瓧鐨勯偅涓€鍒伙紝SIOCNT 鏄粈涔堚€濄€?
		 * 鐢ㄦ潵鏌ユ父鎴忓彂鍑哄幓鐨?0x4000 浣嶆槸涓嶆槸浠?SIOCNT bit14 甯﹁繘鏉ョ殑銆?*/
		if (_multiFile && _multiThisSecond < 4000) {
			fprintf(_multiFile, "W t=%llu slot=%u send=%04X siocnt=%04X mode=%d\n",
				(unsigned long long) _diagNowMs(), (unsigned) net->localSlot, value,
				net->d.p ? net->d.p->siocnt : 0, net->d.p ? (int) net->d.p->mode : -1);
			++_multiThisSecond;
		}
		return value;
	}
	if (address != REG_SIOCNT) {
		return value;
	}
	if (_multiFile && _multiThisSecond < 4000) {
		fprintf(_multiFile, "C t=%llu role=%d wr=%04X mode=%d\n", (unsigned long long) _diagNowMs(), (int) net->role, value, net->d.p ? (int) net->d.p->mode : -1);
		++_multiThisSecond;
	}
	if (net->d.p && net->d.p->mode == SIO_UART) {
		return _nlUartWrite(net, value);
	}
	if (net->d.p && (net->d.p->mode == SIO_NORMAL_8 || net->d.p->mode == SIO_NORMAL_32)) {
		return _nlNormalWrite(net, value);
	}
	_traceEvent(1, value, (uint16_t) (net->d.p ? net->d.p->siocnt : 0));
	_setCableRegisters(net, _isCableReady(net));
	if ((value & 0x0080) && net->role == GBA_NETLINK_HOST
			&& _isCableReady(net) && !net->transferActive) {
		_normaliseClock(net);
		if (net->linkTime > (int32_t) (2 * GBA_ARM7TDMI_FREQUENCY)) {
			/* 绌洪棽澶箙鐣欎笅鐨勬椂闂存埑娌℃湁鎰忎箟锛屾寜 0 閲嶆柊璧风畻 */
			net->linkTime = 0;
		}
		net->transferActive = true;
		_diagHostStarts++;
		_hostStartAt = _diagNowMs();
		net->transferState = GBA_NETLINK_HOST_WAIT_PEER;
		net->remoteDataReady = false;
		net->syntheticData = false;
		net->localDataSent = true;
		net->transferSequence = ++net->sequence;
		net->received[0] = net->d.p->p->memory.io[REG_SIOMLT_SEND >> 1];
		net->received[1] = 0xFFFF;
		net->received[2] = 0xFFFF;
		net->received[3] = 0xFFFF;
		/* 鏈熸湜鐨勬Ы锛氳嚜宸憋紙妲?0锛? 姣忓彴鍦ㄧ嚎鐨勫瓙鏈哄悇鍗犺嚜宸辩殑妲姐€?
		 * 鍙瓑鈥滃湪绾夸笂鈥濈殑 peer锛氬凡鏄庣‘绂诲紑 MULTI 鐨勯偅鍙颁笉绛夛紝鐩存帴鎸?FFFF 鏀跺熬銆?*/
		net->slotMask = 0x0001;
		net->slotExpect = 0x0001;
		for (int i = 0; i < 3; ++i) {
			if (_peerLive(&net->peers[i]) && net->peers[i].slot >= 1
					&& net->peers[i].slot <= 3) {
				net->slotExpect |= (uint16_t) (1u << net->peers[i].slot);
			}
		}
		/* 鐪熸満涓娾€滀笅涓€鍙板瓙鏈轰笉鍑烘暟鎹氨瓒呮椂缁撴潫鈥濓紝杩欓噷缁欏悓涓€涓涔夛細
		 * 5ms 鏀朵笉榻愬氨鎸夌己妲?0xFFFF 鏀跺熬锛屼笉鑳戒竴鐩寸瓑銆?*/
		net->slotDeadline = _diagNowMs() + 5;
		// Match cable hardware visibility during an active transfer:
		// publish the master's slot immediately and leave absent/unreceived
		// slots high until the transfer commits.
		net->d.p->p->memory.io[REG_SIOMULTI0 >> 1] = net->received[0];
		net->d.p->p->memory.io[REG_SIOMULTI1 >> 1] = 0xFFFF;
		net->d.p->p->memory.io[REG_SIOMULTI2 >> 1] = 0xFFFF;
		net->d.p->p->memory.io[REG_SIOMULTI3 >> 1] = 0xFFFF;
		net->peerStartTime = net->linkTime;
		net->transferCycles = _transferCyclesFor(value);
		net->linkTime = 0;
		_xferStartCycles = net->d.p->p->timing.masterCycles;
		
		// A transfer may start between transport timing callbacks. Reset the
		// accumulator origin together with linkTime so the next callback does
		// not count pre-START idle cycles toward the hardware transfer time.
		net->lastCycle = net->d.p->p->timing.masterCycles;
		/* 棰勮浇宸茬粡鍦ㄦ墜锛氳繖涓€鎷嶆牴鏈笉闇€瑕佺瓑寰€杩斺€斺€旂湡鏈轰笂瀛愭満鐨勫瓧鍦ㄦ椂閽熸潵涔嬪墠
		 * 灏辫杩涗簡绉讳綅瀵勫瓨鍣ㄣ€傛湁棰勮浇灏辩洿鎺ユ妸瀹冨綋鎴愬凡鏀跺埌鐨?DATA锛屼富鏈哄湪
		 * transferCycles 鍒颁簡浠ュ悗绔嬪埢鏀跺熬锛岃竟鐣屼笂涓嶄細鍐荤粨銆?*/
		{
			struct GBASIONetlinkPeer* p = &net->peers[0];
			/* 鏂伴矞搴︼細鍙鈥滀笂涓€鎷嶆敹瀹屼箣鍚庢墠鍐欑殑鈥濋杞姐€俶GBA 鍦ㄤ紶杈撳紑濮嬮偅涓€鍒?
			 * 閲囨牱瀛愭満鐨?SIOMLT_SEND锛涙垜浠鏋滄嬁涓婁竴鎷嶇殑鍊兼潵椤惰繖涓€鎷嶏紝娓告垙鏀跺埌
			 * 鐨勫氨鏄棫鏁版嵁锛屾彙鎵嬩細涓€鐩村け璐ャ€佽鏁板櫒瓒婅窇瓒婂亸銆?
			 * 鏃т簡灏遍€€鍥炵瓑 DATA锛堥偅鏉¤矾寰勬嬁鍒扮殑鎵嶆槸瀛愭満瀵规湰娆?START 鐨勫洖搴旓級銆?*/
			bool fresh = !getenv("RETROTOOL_NO_PRELOAD") && p->preloadAt > _lastFinishAt;
			if (p->attached && p->preloadValid && fresh && p->slot >= 1 && p->slot <= 3
					&& (_diagNowMs() - p->preloadAt) < 500) {
				net->received[p->slot] = p->preloadWord;
				net->slotMask |= (uint16_t) (1u << p->slot);
				net->remoteDataReady = true;
				_diagPreloadUsed++;
			} else if (p->preloadValid) {
				_diagPreloadStale++;
			}
		}
		net->d.p->siocnt = GBASIOMultiplayerFillBusy(net->d.p->siocnt);
		_setCableRegisters(net, true);
		_queue(net, NETLINK_START, net->transferSequence, net->received[0], value);
	} else if ((value & 0x0080) && net->role == GBA_NETLINK_HOST && !net->transferActive
			&& !_isCableReady(net) && net->d.p && net->d.p->mode == SIO_MULTI) {
		/* 瀵圭涓嶅湪 MULTI锛堣繕娌¤繘鏉ワ紝鎴栬€呭凡缁忚蛋浜嗭級锛氱湡鏈轰笂涓绘満鐨?MULTI
		 * 浼犺緭浼氱珛鍒讳互 FFFF 瀹屾垚銆傝繖閲屼互鍓嶆槸鐩存帴鍚炴帀 START锛屽彲 SIOCNT 鐨?
		 * 绗?7 浣嶏紙busy锛夊張鏄粠鍐欏叆鍊奸噷甯﹀嚭鍘荤殑锛屼簬鏄?busy 姘歌繙鎸傜潃銆佹父鎴?
		 * 鍗℃鍦ㄧ瓑寰呴噷鈥斺€旈┈杞﹀緟鏈虹晫闈⑩€滆繛涓婂張鏂紑鈥濆氨鏄繖涔堟潵鐨勩€?*/
		_completeAbsentTransfer(net, value);
	}
	/* 涓绘満鍐?START 浣嗘病鐪熸寮€濮嬩紶杈撴椂锛堝绔笉鍦?MULTI锛夛紝涓嶈兘鎶婂啓鍏ュ€奸噷鐨?
	 * busy 浣嶏紙bit7锛夊師鏍峰甫鍥炲瘎瀛樺櫒鈥斺€旈偅浼氳娓告垙姘歌繙鍋滃湪鈥滅瓑寰呬紶杈撳畬鎴愨€濄€?
	 * 浠庢満淇濇寔鍘熸潵鐨勮涓猴細瀹冪殑 START 鐢变富鏈虹殑鏃堕挓椹卞姩锛孭okemon 浜ゆ崲宸查獙璇佽繃銆?*/
	if (getenv("RETROTOOL_FORCE_IRQ")) { value |= 0x4000; }
	if (getenv("RETROTOOL_NO_IRQ")) {
		value &= (uint16_t) ~0x4000u;
	}
	if (net->role == GBA_NETLINK_HOST) {
		value &= 0xFF03;
		value |= net->d.p->siocnt & 0x00FC;
	} else {
		/* 瀛愭満鐨?bit7 鏄彧璇荤殑锛氬啓浜?1 涔嬪悗蹇呴』涓€鐩?busy锛岀洿鍒版瘝鏈虹殑鏃堕挓
		 * 鐪熸鎶婅繖娆′紶杈撹蛋瀹岋紙mGBA 2024 鐨?issue #3110 淇殑灏辨槸杩欎釜锛夈€?
		 * 鏃у啓娉曠敤椹卞姩鐘舵€佽鐩?bit7锛屽瓙鏈轰細浠ヤ负浼犺緭绔嬪埢瀹屾垚銆佹彁鍓嶅幓璇?
		 * SIOMULTI锛屽洓浜烘椂搴忎細鏁翠綋閿欎綅銆?*/
		uint16_t driverBusy = net->d.p->siocnt & 0x0080;
		uint16_t writtenBusy = value & 0x0080;
		value &= 0xFF83;
		value |= net->d.p->siocnt & 0x007C;
		value = (uint16_t) ((value & ~0x0080u) | (driverBusy | writtenBusy));
		if (value & 0x0080) {
			net->slaveBusyDeadline = _diagNowMs() + 100;
		}
	}
	return value;
}

static void _serviceTransfer(struct GBASIONetlink* net) {
	if (net->role == GBA_NETLINK_JOIN && !net->transferActive && net->hasPendingStart
			&& net->d.p->mode == SIO_MULTI) {
		uint8_t frame[GBA_NETLINK_FRAME_SIZE];
		memcpy(frame, net->pendingStart, sizeof(frame));
		net->hasPendingStart = false;
		net->rxEchoValid = net->pendingStartEchoed;
		net->rxEchoWord = net->pendingStartEchoWord;
		_startJoinTransfer(net, frame);
	}
	if (net->role == GBA_NETLINK_JOIN && net->transferActive && !net->localDataSent) {
		int32_t clockLag = net->peerStartTime - net->linkTime;
		if (clockLag > net->transferCycles) {
			net->linkTime = net->peerStartTime;
		}
		if (net->linkTime >= net->peerStartTime || !getenv("RETROTOOL_JOIN_CLOCK")) {
			net->received[1] = net->d.p->p->memory.io[REG_SIOMLT_SEND >> 1];
			// Preserve time the join side has already run past the host's
			// published start boundary. Clearing the accumulator here loses
			// that overshoot on every packet, so the join core can gain many
			// frames while the between-transfer ahead limiter never sees it.
			net->linkTime -= net->peerStartTime;
			net->localDataSent = true;
			net->transferState = GBA_NETLINK_TRANSFER;
			_diagStarts++;
			_diagLatMs += (unsigned) (_diagNowMs() - _diagStartAt);
			_queue(net, NETLINK_DATA, net->transferSequence, net->received[1], net->d.p->siocnt);
		}
	}
	if (net->role == GBA_NETLINK_JOIN && net->transferActive && net->localDataSent
			&& net->linkTime >= net->transferCycles) {
		/* 鐪熸満涓婂瓙鏈鸿绛夋暣甯т紶瀹岋紙鎵€鏈夋Ы閮借杩?SIOMULTI0-3锛塨usy 鎵嶈惤銆?
		 * 2 浜烘椂瀛愭満鏈潵灏辩煡閬撲袱涓Ы锛屽厛鏀跺熬娌￠棶棰橈紱3~4 浜烘椂 2/3 妲借绛?
		 * 涓绘満鎶婂洓妲藉箍鎾繃鏉ワ紝鍚﹀垯娓告垙鍦?busy 鍒氳惤鏃惰鍒扮殑鏄?FFFF銆?
		 * 瀵圭涓嶆潵锛堜富鏈?2 浜哄疄鐜?琚殏鍋滐級灏辩敤 20ms 鍏滃簳锛屽埆鎶婃父鎴忓崱姝汇€?*/
		bool slotsReady = !net->awaitingSlots || _diagNowMs() >= net->slotsDeadline;
		if (slotsReady) {
			net->linkTime -= net->transferCycles;
			net->awaitingSlots = false;
			_finish(net);
		}
	}
	/* mGBA TRANSFER_FINISHED barrier: wait until every expected slot arrived */
	if (net->role == GBA_NETLINK_HOST && net->transferActive && net->remoteDataReady
			&& (net->slotMask & net->slotExpect) == net->slotExpect
			&& net->linkTime >= net->transferCycles
			&& (uint32_t) (net->d.p->p->timing.masterCycles - _xferStartCycles) >= (uint32_t) net->transferCycles) {
		
		net->linkTime -= net->transferCycles;
		_finish(net);
	}
}

int GBASIONetlinkPump(struct GBASIONetlink* net, int timeoutMs) {
	if (!net->transportActive || net->closing) {
		return 0;
	}
	if (!_attachedPeers(net) || net->connectingSocket) {
		return 0;
	}
	/* 鍓嶇鍦ㄤ袱甯т箣闂磋皟鐢細鍙敹甯с€佸繀瑕佹椂鍥炰竴涓?DATA锛屼笉鎺ㄨ繘妯℃嫙鏃堕挓銆?
	 * 涔熶笉鎺?timing 浜嬩欢锛屾墍浠ヤ笉浼氭墦涔遍攣姝ャ€?
	 * 蹇呴』鎶婃暣涓?timeout 鐢ㄥ畬锛氳皟鐢ㄦ柟鏄嬁瀹冩浛浠?Thread.Sleep(1) 鐨勶紝
	 * 濡傛灉鏁版嵁涓€鍒板氨杩斿洖锛屽墠绔殑鈥滅瓑闊抽鈥濆惊鐜細绌鸿浆銆佹暣涓ā鎷熷櫒蹇繘銆?
	 * 杩斿洖瀹為檯鑰楁椂锛岃皟鐢ㄦ柟琛ヨ冻鍓╀綑鐨?Sleep銆?*/
	uint64_t t0 = _diagNowMs();
	do {
		_waitForSocket(net, 1);
		_flush(net);
		if (_isReady(net)) {
			_serviceTransfer(net);
			_flush(net);
		}
	} while ((_diagNowMs() - t0) < (uint64_t) timeoutMs);
	return (int) (_diagNowMs() - t0);
}

/* 鍙帹杩?TCP 杩炴帴鍜?HELLO/WELCOME/READY 鎻℃墜锛屼笉璺戜换浣曟ā鎷熷抚銆?
 * 鍓嶇鍦ㄥ惎鍔ㄦā鎷熺嚎绋嬩箣鍓嶈皟鐢細涓よ竟閮藉埌 READY 鍚庢墠寮€濮嬬 0 甯э紝
 * 閬垮厤鈥滃厛寮€鐨勭獥鍙ｅ凡缁忚窇浜嗗嚑绉掆€濆鑷存父鎴忓唴閮ㄧ浉浣嶉敊寮€銆?*/
enum GBASIONetlinkConnectionState GBASIONetlinkService(struct GBASIONetlink* net, int timeoutMs) {
	if (!net->transportActive || net->closing) {
		return _connectionState(net);
	}
	uint64_t t0 = _diagNowMs();
	for (;;) {
		enum GBASIONetlinkConnectionState state = _connectionState(net);
		if (state == GBA_NETLINK_READY) {
			return state;
		}
		if (net->role == GBA_NETLINK_HOST) {
			if (state == GBA_NETLINK_LISTENING) {
				_accept(net);
			}
		} else if (state == GBA_NETLINK_CONNECTING) {
			_pollConnect(net, net->d.p ? net->d.p->p->timing.masterCycles : 0);
		}
		if (_attachedPeers(net)) {
			_flush(net);
			_receive(net);
			_flush(net);
		}
		state = _connectionState(net);
		if (state == GBA_NETLINK_READY) {
			return state;
		}
		if ((int64_t) (_diagNowMs() - t0) >= timeoutMs) {
			return state;
		}
		/* 1ms 鐨勮法骞冲彴绛夊緟锛涙病鏈夐檮鍔?socket 鏃?SocketPoll 涔熸帴鍙?n=0銆?*/
		SocketPoll(0, NULL, NULL, NULL, 1);
	}
}

static void _serviceClosing(struct GBASIONetlink* net, struct mTiming* timing) {
	for (int i = 0; i < 3; ++i) {
		struct GBASIONetlinkPeer* peer = &net->peers[i];
		if (!peer->attached) {
			continue;
		}
		if (!SOCKET_FAILED(peer->socket)) {
			SocketClose(peer->socket);
		}
		memset(peer, 0, sizeof(*peer));
		peer->socket = INVALID_SOCKET;
	}
	net->socket = INVALID_SOCKET;
	_cancelTransfer(net, true);
	net->txHead = 0;
	net->txCount = 0;
	net->session = 0;
	net->sessionLive = false;
	net->slotMask = 0;
	net->slotExpect = 0;
	net->slotDeadline = 0;
	net->normalPending = false;
	net->gpSentInitial = false;
	_setCableRegisters(net, false);
	if (_diagFile) {
		fprintf(_diagFile, "# closing role=%s transport=%d listener=%d\n",
			net->role == GBA_NETLINK_HOST ? "host" : "join",
			(int) net->transportActive, (int) !SOCKET_FAILED(net->listener));
		fflush(_diagFile);
	}
	if (net->role == GBA_NETLINK_HOST && !SOCKET_FAILED(net->listener)) {
		net->closing = false;
		_setConnectionState(net, GBA_NETLINK_LISTENING);
		mLOG(GBA_SIO, INFO, "NETLINK LISTENING role=host after peer disconnect");
		if (net->transportActive) {
			mTimingSchedule(timing, &net->event, NETLINK_IDLE_POLL_CYCLES);
		}
	} else {
		_setConnectionState(net, GBA_NETLINK_ERROR);
	}
}

/* MULTI -> 鍏跺畠妯″紡鐨?unload 鍦?mGBA 鍒囨ā寮忎箣鍓嶅氨璺戜簡锛岄偅鏃?sio->mode 杩樻槸
 * MULTI銆侴PIO 浠嶇劧鏄仈鏈虹嚎锛氳闇搞€侀儴鍒嗗鎴樻父鎴忎細鐢?GP 鍙ｅ仛鈥滅嚎鍦ㄤ笉鍦ㄢ€濈殑
 * 鐢靛钩鎺㈡祴锛屽鏋滆繖鏃剁粰瀵圭鍙?MODE(0)锛屽绔細鎶婃垜浠殑绾挎€佹竻鎺夈€佸綋鎴愭病浜猴紝
 * 浜庢槸涓よ竟鍚勮嚜鍦?GP 閲岃鍒板叏楂橈紙= 娌℃彃绾匡級鈫?鐩存帴鈥滆繛鎺ュけ璐モ€濄€?
 * 鎵€浠ユ帹杩熷埌涓嬩竴娆?_process锛屾鏃舵ā寮忓凡缁忕‘瀹氾細GPIO 鎸夆€滆繕鍦ㄧ嚎涓娾€濆叕鍛婏紝
 * 鐪熸绂诲紑鑱旀満绾匡紙NORMAL / UART / 鍏虫帀锛夋墠鍙?MODE(0)銆?*/
static void _resolveCableAnnounce(struct GBASIONetlink* net) {
	if (!net->cableAnnouncePending) {
		return;
	}
	net->cableAnnouncePending = false;
	/* JOYBUS 涔熸槸鈥滅嚎杩樻彃鐫€鈥濈殑涓€绉嶅舰鎬侊細椹溅杩涜仈鏈洪〉涔嬪悗浼氬懆鏈熸€у湴鎶?RCNT 鍒囧埌
	 * 0xC000 鍘绘帰娴嬶紙鐩稿綋浜庨棶鈥滄垜鐜板湪鏄彃鐫€ NGC 鎵嬫焺绾胯繕鏄仈鏈虹嚎鈥濓級锛屾帰瀹屽啀鍒囧洖
	 * MULTI銆備互鍓嶈繖閲屽彧鎶?GPIO 褰撴垚鈥滆繕鍦ㄧ嚎涓娾€濓紝浜庢槸姣忔 JOYBUS 鎺㈡祴閮戒細缁欏绔?
	 * 鍙戜竴甯?MODE(0)锛? 鎴戠寮€鑱旀満绾夸簡锛夛紝瀵圭绔嬪埢鍒ゆ柇寮€锛屽洖鍒?MULTI 鍙堝彂 MODE(1)
	 * 閲嶆柊杩炰笂鈥斺€旀父鎴忛噷灏辨槸鈥滆繛涓?2P銆侀┈涓婃柇寮€銆佸啀杩炰笂鈥濈殑鍙嶅闂€?
	 * 鍒ゆ嵁鏀规垚锛欸PIO 鍜?JOYBUS 閮界畻杩樺湪绾夸笂锛汫P 鐨勭嚎浣嶇翱璁板彧瀵?GPIO 鍋氥€?*/
	bool isGp = net->d.p && net->d.p->mode == SIO_GPIO;
	bool isJoybus = net->d.p && net->d.p->mode == SIO_JOYBUS;
	if (isGp || isJoybus) {
		/* GP / JOYBUS 鏄€滅嚎杩樻彃鐫€銆佷絾鎴戜笉鍦?MULTI鈥濄€俶GBA 閲岃繖绛変环浜?
		 * attachedMulti < attached 鈫?SD 浣嶄负 0锛屼富鏈烘父鎴忚嚜宸卞氨涓嶄細寮€鏃堕挓銆?
		 * 鎵€浠ヨ繖閲屽彧鍋氫袱浠朵簨锛氬埆鎶婂绔爣鎴愨€滆蛋浜嗏€濓紝浠ュ強鎸夊疄闄呯姸鎬侀噸绠?SD锛?
		 * 缁濅笉鍙?MODE(1)锛堥偅鏄皫鎶モ€滄垜鍦?MULTI鈥濓紝浼氳瀵圭姣忔媿寮€鏃堕挓銆佺瓑
		 * 涓€涓案杩滀笉鏉ョ殑 DATA锛岃繘鑰屽喕缁撳苟鎷栨鍙︿竴鍙帮級锛屼篃涓嶅彂 MODE(0)銆?*/
		for (int i = 0; i < 3; ++i) {
			net->peers[i].gone = false;
		}
		if (isGp) {
			net->localGp = net->d.p->rcnt;
			net->gpModeActive = true;
			net->gpSentInitial = false;
			net->gpPrevSiValid = false;
		}
		_setCableRegisters(net, _isCableReady(net));
		return;
	}
	_publishMultiMode(net);
}

static void _process(struct mTiming* timing, void* user, uint32_t cyclesLate) {
	UNUSED(cyclesLate);
	struct GBASIONetlink* net = user;
	_advanceLinkTime(net, timing);
	_diagTick(net);
	_resolveCableAnnounce(net);
	/* MODE 鍏憡鏄€滅姸鎬佲€濅笉鏄€滀簨浠垛€濄€傚鏋滄父鎴忓湪鏈満 READY 涔嬪墠灏辫繘浜?MULTI
	 * 锛圠inkProbe銆佹垨鑰呯敤鎴峰湪鈥滄鍦ㄨ繛鎺モ€濇椂灏辫繘浜嗚仈鏈鸿彍鍗曪級锛岄偅涓€娆″叕鍛婁細琚?
	 * _isReady()=false 涓㈡帀锛涜€屾父鎴忎笉浼氫负浜嗘垜浠啀鍐欎竴娆?SIOCNT锛屼簬鏄袱杈归兘
	 * lm=1銆乴ive=0锛屼富鏈轰竴鐩存寜缂烘Ы FFFF 鏀跺熬锛屽瓙鏈虹瓑涓嶅埌鏃堕挓鈥斺€斾簰鐩哥瓑姝汇€?
	 * 鍙瀵圭杩樻病琚垽瀹氬湪绾匡紝灏辨瘡 100ms 閲嶆挱涓€娆★紝椤轰究瑕嗙洊鐑姞鍏ャ€?*/
	if (_isReady(net) && net->localMultiActive && !_isCableReady(net)
			&& _diagNowMs() >= _nextModePublish) {
		_nextModePublish = _diagNowMs() + 100;
		_publishMultiMode(net);
		_flush(net);
	}
	/* 瀛愭満鍐欎簡 start/busy銆佷絾姣嶆満 100ms 鍐呮病鏉ユ椂閽燂細鑷繁鏀惧紑锛屽埆璁╂父鎴忔绛夈€?
	 * 鐪熸満鏄敱姣嶆満鐨勬椂閽熸敹灏剧殑锛岃繖鏉″彧鍦ㄩ摼璺绔病鍥炲簲鏃跺厹搴曘€?*/
	if (net->role == GBA_NETLINK_JOIN && net->d.p && net->slaveBusyDeadline
			&& (net->d.p->siocnt & 0x0080) && !net->transferActive
			&& _diagNowMs() > net->slaveBusyDeadline) {
		net->d.p->siocnt &= (uint16_t) ~0x0080u;
		net->slaveBusyDeadline = 0;
	}
	/* 4 浜猴細妲芥敹涓嶉綈锛堝瓙鏈烘病鍝嶅簲/鎺夌嚎锛夊氨鎸夌己妲?FFFF 鏀跺熬锛屽埆姝荤瓑 */
	if (net->role == GBA_NETLINK_HOST && net->transferActive
			&& net->slotMask != net->slotExpect && net->slotDeadline
			&& _diagNowMs() > net->slotDeadline) {
		for (int slot = 1; slot < 4; ++slot) {
			if ((net->slotExpect & (1u << slot)) && !(net->slotMask & (1u << slot))) {
				net->received[slot] = 0xFFFF;
				net->slotMask |= (uint16_t) (1u << slot);
			}
		}
		net->remoteDataReady = true;
		net->syntheticData = true;   /* 杩熷埌鐨?DATA 瑕佸綋鈥滃凡鎸夌己甯敹灏锯€濅涪鎺夛紝涓嶈兘鏂嚎 */
		net->slotDeadline = 0;
	}
	if (!net->closing && net->ioDead) {
		net->ioDead = 0;
		_netlinkClose(net, "peer disconnected");
	}
	/* NORMAL 妯″紡瓒呮椂锛氫富鏈烘病绛夊埌瀵圭灏辨寜 0xFFFFFFFF 瀹屾垚锛圫I 涓婃媺涓洪珮锛夛紝
	 * 浠庢満绛変笉鍒版椂閽熷氨鏀惧純杩欐绛夊緟銆傝繖鏍封€滄病鏈夊鎵嬧€濇椂娓告垙鑳界户缁蛋鑷繁鐨勬祦绋嬨€?*/
	if (net->normalPending && _diagNowMs() >= net->normalReadyAt) {
		/* 鍒拌妭鎷嶄簡锛氭妸鍒氭墠鏆傚瓨鐨勫绔暟鎹彁浜ょ粰涓绘満 */
		net->normalPending = false;
		_normalComplete(net, net->normalPendingData, true);
	}
	if (net->normalActive && _diagNowMs() >= net->normalDeadline) {
		net->normalPending = false;
		if (net->normalMaster) {
			_normalComplete(net, 0xFFFFFFFF, true);
		} else {
			net->normalActive = false;
		}
	}
	/* NORMAL 妯″紡锛氭妸瀵圭鈥滃噯澶囧ソ浜嗏€濓紙SO 鎷変綆锛夋槧灏勫埌鏈満 SI 浣嶏紙bit2锛夛紝
	 * 涓绘満鎸夌湡鏈烘祦绋嬩細鍏堢瓑 SI=0 鍐嶅彂鏃堕挓銆?*/
	if (net->d.p && (net->d.p->mode == SIO_NORMAL_8 || net->d.p->mode == SIO_NORMAL_32)) {
		if (net->normalPeerReady) {
			net->d.p->siocnt &= (uint16_t) ~0x0004u;
		} else {
			net->d.p->siocnt |= 0x0004;
		}
	}
	if (net->closing) {
		_serviceClosing(net, timing);
		return;
	}

	enum GBASIONetlinkConnectionState connection = _connectionState(net);
	if (connection == GBA_NETLINK_LISTENING) {
		_accept(net);
	} else if (connection == GBA_NETLINK_READY && net->role == GBA_NETLINK_HOST) {
		/* 宸茬粡鏈変竴鍙板湪鐜╀簡锛屽悗闈㈢殑瀛愭満闅忔椂鍙互鎻掕繘鏉ワ紙鐪熸満涔熸槸鐑彃锛?*/
		_accept(net);
	} else if (connection == GBA_NETLINK_CONNECTING) {
		_pollConnect(net, timing->masterCycles);
	}
	/* 鍙鐢电紗涓婅繕鏈?peer 灏辩户缁敹鍙戯細鎷旀帀 1 鍙峰瓙鏈轰笉鑳借鍒汉鍋滄憜銆?*/
	if (_attachedPeers(net) && !net->connectingSocket) {
		_flush(net);
		_receive(net);
		_flush(net);
	}
	if (net->closing) {
		_serviceClosing(net, timing);
		return;
	}

	if (_isReady(net)) {
		if (!net->gpSentInitial) {
			net->localGp = net->d.p ? net->d.p->rcnt : 0;
			_queue(net, NETLINK_GP, 0, net->localGp, 0);
			net->gpSentInitial = true;
		}
		_commitGp(net, true);
		_serviceTransfer(net);
		_flush(net);
	}
	if (net->closing) {
		_serviceClosing(net, timing);
		return;
	}

	bool waitAtBoundary = net->role == GBA_NETLINK_HOST && net->transferActive
		&& net->linkTime >= net->transferCycles && !net->remoteDataReady;
	/* 2026-10-30 鏅氾細杩欐鈥滀粠鏈鸿窇澶揩灏卞喕缁撴椂閽熲€濈殑 holdAhead 璇Е鍙戜簡銆?
	 * 瀹冪敤 linkTime锛堜粠鏈鸿嚜宸辩殑缁濆绱姞鍊硷紝鑱旀満閲屽凡缁忓埌鍑犵櫨涓囷級鍘诲拰
	 * 3 甯э紙83 涓囷級姣旇緝锛屾潯浠舵亽鐪燂紱鍙娓告垙鎶?SIOCNT 鐨?IRQ 浣嶆墦寮€
	 * 锛堥┈杞﹀ぇ鍘呮槸 0x601F锛夛紝浠庢満灏辨瘡绉掓湁涓や笁鐧炬琚喕缁擄紝娓告垙鏈韩鍑犱箮
	 * 涓嶆帹杩涳紝浜庢槸澶у巺閲屸€滆繛涓婂張鏂紑鈥濄€傛祦鎺у凡缁忕敱涓绘満绛?DATA 淇濊瘉锛?
	 * 杩欓噷涓嶅啀鍐荤粨浠庢満銆?*/
	bool holdAhead = false;
	UNUSED(holdAhead);
	if ((waitAtBoundary || holdAhead) && _isReady(net)) {
		_diagHolds++;
		/* 瀵圭宸茬粡绂诲紑 MULTI锛圡ODE=0锛夛細瀹冪殑 DATA 姘歌繙涓嶄細鏉ヤ簡銆傜瓑婊?100ms
		 * 灏辨寜鈥滄病鏈夋彃鍗♀€濈殑妲戒綅鎶婅繖娆′紶杈撴敹鎺夛紝鍒妸娓告垙姘镐箙鎸傚湪杈圭晫涓娿€?*/
		if (waitAtBoundary && !_isCableReady(net)) {
			net->received[1] = 0xFFFF;
			net->remoteDataReady = true;
			net->syntheticData = true;
			_diagHolds--;
			if (net->transportActive) {
				mTimingSchedule(timing, &net->event, NETLINK_ACTIVE_POLL_CYCLES);
			}
			return;
		}
		/* 杈圭晫涓婂繀椤昏妯℃嫙鏃堕挓鍋滀綇锛堢湡鏈虹瓑瀵圭鏃舵椂閽熶篃涓嶅墠杩涳級锛屽惁鍒欐父鎴忚嚜宸辩殑
		 * 绛夊緟寰幆浼氬湪鍑犳绉掑唴璺戞弧瓒呮椂鈥斺€斿疄娴嬮潪闃诲鐗堟妸 linktest 鐨勪紶杈撶巼浠?
		 * 414/s 鎵撳埌 127/s銆傝繖閲岀敤 1ms 鐨?select 鍐荤粨妯℃嫙锛孌ATA 涓€鍒扮珛鍒昏繑鍥炪€?*/
		_waitForSocket(net, 1);
		_flush(net);
		if (net->transportActive && !net->closing) {
			mTimingSchedule(timing, &net->event, 1);
		}
		return;
	}

	if (!net->transportActive) {
		return;
	}
	int32_t next = NETLINK_IDLE_POLL_CYCLES;
	connection = _connectionState(net);
	if (net->transferActive || net->hasPendingStart) {
		next = NETLINK_ACTIVE_POLL_CYCLES;
	} else if (connection == GBA_NETLINK_CONNECTING || connection == GBA_NETLINK_HANDSHAKE) {
		next = NETLINK_HANDSHAKE_POLL_CYCLES;
	}
	mTimingSchedule(timing, &net->event, next);
}

/* ---- NORMAL8/32 鐙珛椹卞姩鍏ュ彛 ----------------------------------------
 * 鍙礋璐ｆ妸瀵勫瓨鍣ㄥ啓杞彂缁?netlink 鐨?NORMAL 鐘舵€佹満锛涗笉鍋?diag/绾跨▼鍒濆鍖栵紝
 * 閬垮厤鍜?MULTI 椹卞姩鍏辩敤涓€涓疄渚嬫椂琚?GBASIOSetDriver 閲嶅 init/deinit銆?*/
static bool _normalDrvInit(struct GBASIODriver* driver) {
	UNUSED(driver);
	return true;
}

static void _normalDrvDeinit(struct GBASIODriver* driver) {
	UNUSED(driver);
}

static bool _normalDrvLoad(struct GBASIODriver* driver) {
	UNUSED(driver);
	return true;
}

static bool _normalDrvUnload(struct GBASIODriver* driver) {
	UNUSED(driver);
	return true;
}

static uint16_t _normalDrvWrite(struct GBASIODriver* driver, uint32_t address, uint16_t value) {
	struct GBASIONetlinkNormal* n = (struct GBASIONetlinkNormal*) driver;
	if (address != REG_SIOCNT || !n->parent) {
		return value;
	}
	/* UART 涔熸寕鍦ㄨ繖涓Ы涓婏紙mGBA 娌℃湁 UART 椹卞姩妲斤級锛屾寜瀹為檯妯″紡鍒嗘淳銆?*/
	if (n->parent->d.p && n->parent->d.p->mode == SIO_UART) {
		return _nlUartWrite(n->parent, value);
	}
	return _nlNormalWrite(n->parent, value);
}

/* 甯ч攣姝ワ細鎶娾€滄湰甯х紪鍙封€濆彂缁欐墍鏈夊绔紝骞剁瓑鍒版墍鏈夊绔篃鍒拌繖涓€甯?
 * 锛堜富鏈哄彇鏈€灏忓€硷紝鎱㈢殑閭ｅ彴鍐冲畾鏀捐锛涘瓙鏈哄彧鏈変竴涓绔級銆?
 * 杩斿洖瀹為檯绛夊緟姣鏁般€傛病杩炰笂鏃剁珛鍗宠繑鍥?0锛堝崟浜烘父鎴忛浂寮€閿€锛夈€?*/
int GBASIONetlinkSyncFrame(struct GBASIONetlink* net, uint32_t frame, int timeoutMs) {
	if (!net->transportActive || net->closing || !_isReady(net)) {
		return 0;
	}
	if (!_attachedPeers(net)) {
		return 0;
	}
	uint8_t f[GBA_NETLINK_FRAME_SIZE];
	_makeFrame(net, f, NETLINK_SYNC, frame, (uint16_t) frame, (uint16_t) (frame >> 16));
	for (int i = 0; i < 3; ++i) {
		if (net->peers[i].attached) {
			SocketSend(net->peers[i].socket, f, sizeof(f));
		}
	}
	uint64_t t0 = _diagNowMs();
	/* 浼犺緭绾ч攣姝ワ細甯ч攣姝ュ彧璐熻矗鈥滃钩鏃跺埆璺戞暎鈥濓紝缁濅笉鑳藉崱鍦ㄤ紶杈撲腑闂淬€?
	 * 涓绘満鍦ㄤ紶杈撹竟鐣屽喕缁撶瓑 DATA锛屽瓙鏈鸿嫢鍦ㄨ繖閲岀瓑涓绘満鐨勪笅涓€甯э紝灏辨槸浜掔浉绛夈€?
	 * 浣嗗瓙鏈哄凡缁忔妸鑷繁鐨?DATA 鍙戝嚭鍘讳箣鍚庡氨涓嶈兘鍏堣窇涓嬩竴甯р€斺€斿惁鍒欎富鏈虹殑
	 * timer/鎻℃墜鍊间細鍜屽瓙鏈哄樊鍑犲抚锛岀湡瀹炴父鎴忥紙琛楅湼 GAME LINK锛変細鐩存帴鍒ゅけ璐ャ€?
	 * 鎵€浠ワ細DATA 杩樻病鍙?鈫?绔嬪埢鍥炲幓璺戞ā鎷燂紱DATA 宸插彂 鈫?绛変富鏈鸿繖涓€甯с€?*/
	if (net->role == GBA_NETLINK_JOIN && (net->transferActive || net->hasPendingStart)
			&& !net->localDataSent) {
		return 0;
	}
	/* 甯ч攣姝ユ槸纭妭濂忥細涓绘満/瀛愭満鏈€澶氱瓑涓€甯э紙16.7ms锛夛紝鍒彧绛?4ms鈥斺€?
	 * 4ms 鍙兘璁╂參鐨勯偅鍙扳€滃皯鐫′竴鐐光€濓紝杩戒笉涓婂凡缁忛鍏堢殑涓€甯э紝瀹炴祴浼氬浐瀹氬樊 1 甯с€?*/
	if (timeoutMs > 25) {
		timeoutMs = 25;
	}
	while ((int32_t) (_syncFloor(net) - frame) < 0 && (_diagNowMs() - t0) < (uint64_t) timeoutMs) {
		_waitForSocket(net, 1);
		/* 绛夊緟杩囩▼涓潵浜?START/DATA锛氱珛鍒诲洖鍘昏窇妯℃嫙锛屽埆鍦ㄨ繖閲岃€椼€?
		 * 浣嗗瓙鏈哄凡缁忓彂瀹?DATA銆佹鍦ㄧ瓑涓绘満杩欎竴甯ф椂涓嶈兘鎻愬墠璧般€?*/
		if (net->transferActive || net->hasPendingStart) {
			if (net->role != GBA_NETLINK_JOIN || !net->localDataSent) {
				break;
			}
		}
	}
	return (int) (_diagNowMs() - t0);
}
