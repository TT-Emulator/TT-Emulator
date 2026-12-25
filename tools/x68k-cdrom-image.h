#ifndef CDROM_IMAGE_H
#define CDROM_IMAGE_H

#include <stdint.h>

/* cue/bin CD 镜像读取层：供 X68000 CD 设备模拟使用。
   支持多 FILE、多音轨、MODE1/2048、MODE1/2352、MODE2/2352、AUDIO。 */

typedef struct {
    int number;
    char file[512];
    int64_t offset;     /* 轨道在文件中的字节偏移 */
    int sectorSize;     /* 2352 或 2048 */
    int audio;          /* 1 = 音轨 */
    int mode2;          /* MODE2/2352 */
    int64_t startLba;   /* 绝对 LBA（已减 150） */
    int64_t sectors;
} CdTrack;

typedef struct {
    char cuePath[512];
    char dir[512];
    int trackCount;
    CdTrack tracks[100];
    int64_t totalSectors;
} CdImage;

int cdimg_open(CdImage* img, const char* cuePath);
void cdimg_close(CdImage* img);
int cdimg_track_for_lba(CdImage* img, long lba);
/* 读一个扇区：data 轨输出 2048 字节用户数据，音轨输出 2352 字节；
   返回写入 out 的字节数，<0 失败。 */
int cdimg_read_sector(CdImage* img, long lba, unsigned char* out, int outCap);
long cdimg_msf_to_lba(int m, int s, int f);
void cdimg_lba_to_msf(long lba, int* m, int* s, int* f);

#endif
