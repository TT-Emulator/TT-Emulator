#include "retrotool_wifi_service.h"
#include <windows.h>
#include <cstdio>
#include <cstring>

using namespace retrotool::wifi_service;

int main(int argc, char** argv) {
    if (argc < 2) {
        std::fprintf(stderr, "usage: core_rpc_test <map-name>\n");
        return 2;
    }
    SetEnvironmentVariableA("RETROTOOL_WIFI_SERVICE_MAP", argv[1]);
    int fails = 0;
    auto check = [&](const char* name, bool ok) {
        std::printf("[core-rpc] %s: %s\n", name, ok ? "PASS" : "FAIL");
        if (!ok) ++fails;
    };
    uint64_t aux = 0;
    uint32_t r = RetroToolWifiServiceRpc(kWifiOpPing, 0, 0, 0xCAFEBABE12345678ull, &aux);
    check("ping", r == kWifiEvtPong && aux == 0xCAFEBABE12345678ull);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x28, 0x0005, 0, &aux);
    check("write16", r == 0x0005);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x28, 0, 0, &aux);
    check("read16", r == 0x0005);
    r = RetroToolWifiServiceRpc(kWifiOpWrite32, 0x28, 0x00010005, 0, &aux);
    check("write32", r == 0x00010005);
    r = RetroToolWifiServiceRpc(kWifiOpRead32, 0x28, 0, 0, &aux);
    check("read32", r == 0x00010005);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x03, 0, 0, &aux);
    check("bad_address", r == 0xFFFFFFFEu);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x12, 0xFFFF, 0, &aux);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x21C, 0x0001, 0, &aux);
    check("take_irq", RetroToolWifiServiceTakeIrq());
    check("irq_ack_once", !RetroToolWifiServiceTakeIrq());
    for (int i = 0; i < 300; ++i) {
        uint32_t val = (((uint32_t)(i & 0x7FF)) << 16) | (uint32_t)(i & 0xF);
        r = RetroToolWifiServiceRpc(kWifiOpWrite32, 0x28, val, 0, &aux);
        if (r != val) { fails++; break; }
        r = RetroToolWifiServiceRpc(kWifiOpRead32, 0x28, 0, 0, &aux);
        if (r != val) { fails++; break; }
    }
    check("roundtrip300", fails == 0);
    // Full Wi-Fi window: the device owns 8 KiB of RAM at 0x4000-0x5FFF,
    // returns 0xFFFF for the 0x2000-0x3FFF hole, and mirrors I/O up to 0x7FFE.
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x4000, 0x1234, 0, &aux);
    check("ram_write16_4000", r == 0x1234);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x4000, 0, 0, &aux);
    check("ram_read16_4000", r == 0x1234);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x4002, 0x89AB, 0, &aux);
    check("ram_write16_4002", r == 0x89AB);
    r = RetroToolWifiServiceRpc(kWifiOpRead32, 0x4000, 0, 0, &aux);
    check("ram_read32_4000", r == 0x89AB1234u);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x5FFE, 0xA55A, 0, &aux);
    check("ram_write16_5FFE", r == 0xA55A);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x5FFE, 0, 0, &aux);
    check("ram_read16_5FFE", r == 0xA55A);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x2000, 0, 0, &aux);
    check("hole_read16_2000", r == 0xFFFF);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x7FFE, 0x1357, 0, &aux);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x7FFE, 0, 0, &aux);
    check("mirror_7FFE", r == 0x1357);
    r = RetroToolWifiServiceRpc(kWifiOpRead16, 0x8000, 0, 0, &aux);
    check("reject_read16_8000", r == 0xFFFFFFFEu);
    r = RetroToolWifiServiceRpc(kWifiOpWrite16, 0x4001, 0x1234, 0, &aux);
    check("reject_odd_4001", r == 0xFFFFFFFEu);
    r = RetroToolWifiServiceRpc(kWifiOpRead32, 0x4002, 0, 0, &aux);
    check("reject_unaligned32_4002", r == 0xFFFFFFFEu);
    std::printf("[core-rpc] result=%s\n", fails == 0 ? "PASS" : "FAIL");
    return fails == 0 ? 0 : 1;
}
