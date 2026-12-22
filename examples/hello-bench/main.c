// Smallest program worth a test: allocates memory, writes and reads a file, and
// moves a square on the screen. It knows nothing of Vitabench.
// With a file ux0:data/hello-bench/greedy.txt it asks for more memory than there is;
// with crash.txt it writes at a wrong address. Each file works once: it is removed as
// soon as it is seen, so that the next run is a normal one.
// SPDX-License-Identifier: MIT
#include <psp2/display.h>
#include <psp2/io/fcntl.h>
#include <psp2/io/stat.h>
#include <psp2/kernel/processmgr.h>
#include <psp2/kernel/sysmem.h>
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>

#define DIR "ux0:data/hello-bench/"
#define PITCH 960
#define SIZE (2 * 1024 * 1024) // one 960 x 544 picture, rounded up to 256 KB

static void note(const char *fmt, ...) {
    static FILE *f;
    if (!f) f = fopen(DIR "log.txt", "w");
    if (!f) return;
    va_list a;
    va_start(a, fmt);
    vfprintf(f, fmt, a);
    va_end(a);
    fputc('\n', f);
    fflush(f);
}
static int asked(const char *name) {
    char path[64];
    snprintf(path, sizeof(path), DIR "%s", name);
    SceUID f = sceIoOpen(path, SCE_O_RDONLY, 0);
    if (f < 0) return 0;
    sceIoClose(f);
    sceIoRemove(path);
    return 1;
}
static void *block(const char *name, int type, int size) {
    void *p = NULL;
    SceUID id = sceKernelAllocMemBlock(name, type, size, NULL);
    if (id >= 0) sceKernelGetMemBlockBase(id, &p);
    note("block %s: %d KB, %s", name, size / 1024, id >= 0 ? "given" : "refused");
    return p;
}
static void fill(uint32_t *to, int x, int y, int w, int h, uint32_t color) {
    for (int j = y; j < y + h; j++)
        for (int i = x; i < x + w; i++) to[j * PITCH + i] = color;
}

int main(void) {
    sceIoMkdir("ux0:data", 0777);
    sceIoMkdir("ux0:data/hello-bench", 0777);
    SceKernelFreeMemorySizeInfo m = { .size = sizeof(m) };
    sceKernelGetFreeMemorySize(&m); // the number to write in the profile, once read on a console
    note("free at start: main %d KB, video %d KB", m.size_user / 1024, m.size_cdram / 1024);

    static char data[256 * 1024];
    FILE *f = fopen(DIR "data.bin", "wb");
    if (f) { fwrite(data, 1, sizeof(data), f); fclose(f); }
    f = fopen(DIR "data.bin", "rb");
    note("read back %u bytes", f ? (unsigned)fread(data, 1, sizeof(data), f) : 0);
    if (f) fclose(f);

    block("work", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, 16 * 1024 * 1024);
    if (asked("greedy.txt")) block("greedy", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, 400 * 1024 * 1024);
    if (asked("crash.txt")) *(volatile int *)0x10 = 1;

    uint32_t *screen[2] = { block("screen 0", SCE_KERNEL_MEMBLOCK_TYPE_USER_CDRAM_RW, SIZE), block("screen 1", SCE_KERNEL_MEMBLOCK_TYPE_USER_CDRAM_RW, SIZE) };
    if (!screen[0] || !screen[1]) return 1;
    note("drawing");
    for (int n = 0;; n++) {
        uint32_t *to = screen[n & 1];
        fill(to, 0, 0, 960, 544, 0xff402010);
        fill(to, n * 4 % 860, 222, 100, 100, 0xff30a0ff);
        SceDisplayFrameBuf b = { sizeof(b), to, PITCH, SCE_DISPLAY_PIXELFORMAT_A8B8G8R8, 960, 544 };
        sceDisplaySetFrameBuf(&b, SCE_DISPLAY_SETBUF_NEXTFRAME);
        sceDisplayWaitVblankStart();
        if (n % 300 == 299) note("%d pictures shown", n + 1);
    }
}
