#include "cdrom_image.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>

static void path_dir(const char* path, char* out, size_t cap)
{
    const char* a = strrchr(path, '\\');
    const char* b = strrchr(path, '/');
    const char* p = a > b ? a : b;
    if (!p) { snprintf(out, cap, "."); return; }
    size_t n = (size_t)(p - path);
    if (n >= cap) n = cap - 1;
    memcpy(out, path, n);
    out[n] = 0;
}

long cdimg_msf_to_lba(int m, int s, int f)
{
    return (long)m * 60 * 75 + (long)s * 75 + f - 150;
}

void cdimg_lba_to_msf(long lba, int* m, int* s, int* f)
{
    long v = lba + 150;
    *m = (int)(v / (60 * 75));
    v %= 60 * 75;
    *s = (int)(v / 75);
    *f = (int)(v % 75);
}

static void parse_msf(const char* s, int* m, int* sec, int* f)
{
    *m = *sec = *f = 0;
    sscanf(s, "%d:%d:%d", m, sec, f);
}

int cdimg_open(CdImage* img, const char* cuePath)
{
    FILE* fp;
    char line[1024];
    int curFile = -1;
    CdTrack* trk = NULL;
    long nextLba = 0;

    memset(img, 0, sizeof(*img));
    snprintf(img->cuePath, sizeof(img->cuePath), "%s", cuePath);
    path_dir(cuePath, img->dir, sizeof(img->dir));

    fp = fopen(cuePath, "rb");
    if (!fp) return -1;

    while (fgets(line, sizeof(line), fp))
    {
        char* p = line;
        while (*p == ' ' || *p == '\t') p++;
        if (!strncmp(p, "FILE ", 5))
        {
            char name[512] = {0};
            char* q = strchr(p + 5, '"');
            if (q)
            {
                char* e = strchr(q + 1, '"');
                if (e) { size_t n = (size_t)(e - q - 1); if (n >= sizeof(name)) n = sizeof(name) - 1; memcpy(name, q + 1, n); }
            }
            else
            {
                sscanf(p + 5, "%511s", name);
            }
            if (img->trackCount >= 100) break;
            trk = &img->tracks[img->trackCount];
            memset(trk, 0, sizeof(*trk));
            snprintf(trk->file, sizeof(trk->file), "%s", name);
            trk->number = img->trackCount + 1;
            trk->sectorSize = 2352;
            trk->offset = 0;
            trk->startLba = nextLba;
            curFile = img->trackCount;
            img->trackCount++;
        }
        else if (!strncmp(p, "TRACK ", 6) && trk)
        {
            int num = 0;
            char mode[32] = {0};
            if (sscanf(p + 6, "%d %31s", &num, mode) == 2)
            {
                trk->number = num;
                if (!strcmp(mode, "MODE1/2048")) trk->sectorSize = 2048;
                else if (!strcmp(mode, "MODE1/2352")) trk->sectorSize = 2352;
                else if (!strcmp(mode, "MODE2/2352")) { trk->sectorSize = 2352; trk->mode2 = 1; }
                else if (!strcmp(mode, "AUDIO")) { trk->sectorSize = 2352; trk->audio = 1; }
            }
        }
        else if (!strncmp(p, "INDEX ", 6) && trk)
        {
            int idx = 0, m = 0, s = 0, f = 0;
            if (sscanf(p + 6, "%d %d:%d:%d", &idx, &m, &s, &f) == 4)
            {
                long lba = cdimg_msf_to_lba(m, s, f);
                if (idx == 1)
                {
                    /* 数据/音轨真正起点（单文件多轨与多文件 cue 都适用）；00:00:00 视为 0 */
                    if (lba < 0) lba = 0;
                    trk->offset = lba * trk->sectorSize;
                }
            }
        }
    }
    fclose(fp);

    /* 计算每轨扇区数与总 LBA */
    nextLba = 0;
    for (int i = 0; i < img->trackCount; i++)
    {
        CdTrack* t = &img->tracks[i];
        char full[1200];
        FILE* f;
        int64_t size = 0;
        snprintf(full, sizeof(full), "%s/%s", img->dir, t->file);
        f = fopen(full, "rb");
        if (f) { _fseeki64(f, 0, SEEK_END); size = _ftelli64(f); fclose(f); }
        /* 多 FILE 的 cue 每个文件从 0 开始；单文件多轨需要按 offset 计算 */
        int64_t avail = size - t->offset;
        if (avail < 0) avail = 0;
        t->sectors = avail / t->sectorSize;
        t->startLba = nextLba;
        nextLba += t->sectors;
    }
    img->totalSectors = nextLba;
    return 0;
}

void cdimg_close(CdImage* img)
{
    (void)img;
}

int cdimg_track_for_lba(CdImage* img, long lba)
{
    for (int i = 0; i < img->trackCount; i++)
    {
        CdTrack* t = &img->tracks[i];
        if (lba >= t->startLba && lba < t->startLba + t->sectors)
            return i;
    }
    return -1;
}

int cdimg_read_sector(CdImage* img, long lba, unsigned char* out, int outCap)
{
    int ti = cdimg_track_for_lba(img, lba);
    if (ti < 0) return -1;
    CdTrack* t = &img->tracks[ti];
    int64_t local = lba - t->startLba;
    int64_t off = t->offset + local * t->sectorSize;
    char full[1200];
    FILE* f;
    int want, got;
    snprintf(full, sizeof(full), "%s/%s", img->dir, t->file);
    f = fopen(full, "rb");
    if (!f) return -1;
    if (t->audio)
    {
        want = 2352;
        if (outCap < want) { fclose(f); return -1; }
        if (_fseeki64(f, off, SEEK_SET) != 0) { fclose(f); return -1; }
        got = (int)fread(out, 1, want, f);
        fclose(f);
        return got == want ? want : -1;
    }
    want = t->sectorSize;
    unsigned char raw[2352];
    if (want > (int)sizeof(raw)) { fclose(f); return -1; }
    if (fseek(f, off, SEEK_SET) != 0) { fclose(f); return -1; }
    got = (int)fread(raw, 1, want, f);
    fclose(f);
    if (got != want) return -1;
    if (t->sectorSize == 2352)
    {
        /* MODE1: 同步(12)+头(4)+数据(2048)；MODE2: +8 字节子头 */
        int dataOff = t->mode2 ? 24 : 16;
        if (outCap < 2048) return -1;
        memcpy(out, raw + dataOff, 2048);
        return 2048;
    }
    if (outCap < 2048) return -1;
    memcpy(out, raw, 2048);
    return 2048;
}
