#include "cdrom_image.h"
#include <stdio.h>
#include <string.h>

static unsigned int le32(const unsigned char* p) { return p[0] | (p[1] << 8) | (p[2] << 16) | ((unsigned)p[3] << 24); }

static void list_dir(CdImage* img, unsigned int lba, unsigned int size, int depth)
{
    unsigned char sec[2048];
    unsigned int off = 0;
    char name[256];
    while (off < size)
    {
        unsigned int s = off / 2048;
        unsigned int so = off % 2048;
        if (cdimg_read_sector(img, lba + s, sec, sizeof(sec)) != 2048) return;
        while (so < 2048)
        {
            unsigned int len = sec[so];
            unsigned int lba2 = 0, sz = 0;
            int nl;
            if (len == 0) { off = (lba + s + 1) * 2048 - lba * 2048; break; }
            nl = sec[so + 32];
            lba2 = le32(sec + so + 2);
            sz = le32(sec + so + 10);
            memcpy(name, sec + so + 33, nl);
            name[nl] = 0;
            if (name[0] != 0 && !(nl == 1 && (name[0] == 0 || name[0] == 1)))
            {
                printf("%*s%s  lba=%u size=%u%s\n", depth * 2, "", name, lba2, sz,
                       (sec[so + 25] & 2) ? "  [DIR]" : "");
            }
            if ((sec[so + 25] & 2) && nl > 1 && depth < 2)
                list_dir(img, lba2, sz, depth + 1);
            so += len;
            off += len;
        }
        if (off >= size) break;
    }
}

int main(int argc, char** argv)
{
    CdImage img;
    unsigned char pvd[2048];
    unsigned int rootLba, rootSize;
    if (argc < 2) { printf("usage: isotest <cue>\n"); return 1; }
    if (cdimg_open(&img, argv[1]) != 0) { printf("open fail\n"); return 2; }
    if (cdimg_read_sector(&img, 16, pvd, sizeof(pvd)) != 2048) { printf("no pvd\n"); return 3; }
    printf("volume='%.32s' root_record@156\n", (char*)pvd + 40);
    rootLba = le32(pvd + 156 + 2);
    rootSize = le32(pvd + 156 + 10);
    printf("root lba=%u size=%u\n", rootLba, rootSize);
    list_dir(&img, rootLba, rootSize, 0);
    return 0;
}
