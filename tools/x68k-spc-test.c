#include "scsi_spc.h"
#include <stdio.h>
#include <string.h>
#include <stdint.h>

/* stubs for cdrom_x68k */
int cdrom_x68k_open(const char* p) { (void)p; return 1; }
void cdrom_x68k_close(void) {}
int cdrom_x68k_is_open(void) { return 1; }
long cdrom_x68k_total_sectors(void) { return 100; }
int cdrom_x68k_read_sector(long lba, unsigned char* out, int cap)
{
    if (cap < 2048) return -1;
    memset(out, 0xAA, 2048);
    out[0] = (unsigned char)lba;
    return 2048;
}
int cdrom_x68k_tracks(long* s, long* l, int* a, int n)
{
    if (n >= 1) { s[0] = 0; l[0] = 100; a[0] = 0; }
    return 1;
}

static void dump(const char* tag)
{
    printf("%s: SSTS=%02X PSNS=%02X\n", tag, scsi_spc_read(0x06 << 1), scsi_spc_read(0x05 << 1));
}

int main(void)
{
    uint8_t v;
    scsi_spc_write(0x01 << 1, 0x40); /* SCTL reset */
    scsi_spc_write(0x00 << 1, 0x06); /* BDID */
    dump("after reset");

    scsi_spc_write(0x02 << 1, 0x20); /* SELECT */
    dump("select");

    /* CDB: INQUIRY */
    {
        uint8_t cdb[6] = { 0x12, 0, 0, 0, 36, 0 };
        int i;
        for (i = 0; i < 6; i++) scsi_spc_write(0x0A << 1, cdb[i]);
    }
    dump("cdb written");

    scsi_spc_write(0x02 << 1, 0x80); /* TRANSFER */
    dump("after transfer");

    v = scsi_spc_read(0x0A << 1);
    printf("DREG[0]=%02X (expect 05)\n", v);
    v = scsi_spc_read(0x0A << 1);
    printf("DREG[1]=%02X\n", v);

    /* READ(10) */
    scsi_spc_write(0x02 << 1, 0x20);
    {
        uint8_t cdb[10] = { 0x28, 0, 0, 0, 0, 16, 0, 0, 1, 0 };
        int i;
        for (i = 0; i < 10; i++) scsi_spc_write(0x0A << 1, cdb[i]);
    }
    scsi_spc_write(0x02 << 1, 0x80);
    v = scsi_spc_read(0x0A << 1);
    printf("READ DREG[0]=%02X (expect 10h LBA)\n", v);
    printf("RESULT %s\n", v == 0x10 ? "PASS" : "FAIL");
    return 0;
}
