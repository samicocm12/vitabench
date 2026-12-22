// Vitabench layer: sits between a program and the system calls when the program
// runs in Vita3K. It enforces the console's memory budgets, slows the memory card
// down, and reports every limit reached. For the PC only: never ship it.
// Same code for the two ways in: plugin.c (finished program) and link.c (sources).
// SPDX-License-Identifier: MIT
//
// Settings, one "name=value" per line, in ux0:data/vitabench/layer.cfg:
//   main_kb   main memory free when main() starts, in KB. 0: whatever Vita3K gives
//   open_us   cost of opening a file              read_kbs  read speed, KB/s
//   write_us  cost of one write                   delays    0: do not slow down
//   shot_s    seconds between two pictures, 0: none
//   selftest  1: break every rule once, then quit
#include "layer.h"
#include <psp2/io/fcntl.h>
#include <stdarg.h>

REAL(SceUID, sceKernelAllocMemBlock, const char *, SceKernelMemBlockType, SceSize, SceKernelAllocMemBlockOpt *);
REAL(int, sceKernelFreeMemBlock, SceUID);
REAL(SceUID, sceKernelCreateThread, const char *, SceKernelThreadEntry, int, SceSize, SceUInt, int, const SceKernelThreadOptParam *);
REAL(int, sceKernelExitDeleteThread, int);
REAL(int, sceKernelDeleteThread, SceUID);
REAL(SceUID, sceIoOpen, const char *, int, int);
REAL(int, sceIoRead, SceUID, void *, SceSize);
REAL(int, sceIoPread, SceUID, void *, SceSize, SceOff);
REAL(int, sceIoWrite, SceUID, const void *, SceSize);
REAL(int, sceIoPwrite, SceUID, const void *, SceSize, SceOff);
REAL(SceClibMspace, sceClibMspaceCreate, void *, SceSize);
REAL(void *, sceClibMspaceMalloc, SceClibMspace, SceSize);
REAL(void *, sceClibMspaceCalloc, SceClibMspace, SceSize, SceSize);
REAL(void *, sceClibMspaceMemalign, SceClibMspace, SceSize, SceSize);
REAL(void *, sceClibMspaceRealloc, SceClibMspace, void *, SceSize);
REAL(void, sceClibMspaceFree, SceClibMspace, void *);

struct settings bench_cfg = { 0, 1500, 13800, 8000, 1, 0, 0 };
static unsigned opens, reads, writes, read_kb, written_kb, waited_ms;
static int threads = 1, started, settled;
unsigned (*bench_heap_kb)(void); // link.c only: the plugin cannot see the C heap
void *(*bench_heap_too_much)(void);

void bench_say(const char *fmt, ...) {
    char b[480];
    va_list ap;
    va_start(ap, fmt);
    sceClibVsnprintf(b, sizeof(b), fmt, ap);
    va_end(ap);
    sceClibPrintf("[BENCH] %u %s\n", (unsigned)(sceKernelGetProcessTimeWide() / 1000), b);
}
#define say bench_say

// ---- memory partitions
enum { MAIN, CDRAM, PHYCONT, CDIALOG, POOLS };
static const char *pool_name[POOLS] = { "main", "cdram", "phycont", "cdialog" };
static const unsigned pool_align[POOLS] = { 4096, 256 * 1024, 1024 * 1024, 4096 };

static int pool_of(unsigned type) {
    if ((type & 0x0ff00000) == 0x09400000) return CDRAM;
    if ((type & 0x0ff00000) == 0x0c800000 || (type & 0x0ff00000) == 0x0d800000) return PHYCONT;
    if ((type & 0x0ff00000) == 0x0ca00000 || (type & 0x0ff00000) == 0x0e200000) return CDIALOG;
    return MAIN;
}
static int free_kb(int pool) { // Vita3K lets main memory go below zero: never show that
    SceKernelFreeMemorySizeInfo i = { .size = sizeof(i) };
    sceKernelGetFreeMemorySize(&i);
    int b = pool == CDRAM ? i.size_cdram : pool == PHYCONT ? i.size_phycont : i.size_user;
    return b > 0 ? b / 1024 : 0;
}
int bench_free_main_kb(void) { return free_kb(MAIN); }

// main_kb is what is free when main() starts, after the C heap was taken. The rest
// of what Vita3K gives is put aside here, once.
static int exact_main_kb(void) { // the reading goes by steps of 1024 KB: how much is hidden below?
    int shown = free_kb(MAIN), hidden = 0;
    for (int k = 512; k >= 4; k /= 2) {
        SceUID b = __real_sceKernelAllocMemBlock("vitabench probe", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, (hidden + k) * 1024, 0);
        if (b < 0) break;
        if (free_kb(MAIN) == shown) hidden += k;
        __real_sceKernelFreeMemBlock(b);
    }
    return shown + hidden;
}
void bench_settle(void) {
    if (!started || settled++) return;
    // A whole number of steps is a reading: the real figure lies in the step above, aim at its middle.
    int wanted = bench_cfg.main_kb + (bench_cfg.main_kb % 1024 ? 0 : 512), given = exact_main_kb(), spare = bench_cfg.main_kb ? given - wanted : 0;
    if (spare > 0) __real_sceKernelAllocMemBlock("vitabench ballast", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, (spare * 1024 + 4095) & ~4095, 0);
    say("START main_kb=%u cdram_kb=%u phycont_kb=%u emulator_main_kb=%d open_us=%d read_kbs=%d write_us=%d delays=%d", free_kb(MAIN), free_kb(CDRAM), free_kb(PHYCONT), given,
        bench_cfg.open_us, bench_cfg.read_kbs, bench_cfg.write_us, bench_cfg.delays);
    if (spare < 0) say("ERROR budget: Vita3K gives %d KB less than asked", -spare);
}
SceUID __wrap_sceKernelAllocMemBlock(const char *n, SceKernelMemBlockType t, SceSize size, SceKernelAllocMemBlockOpt *o) {
    int p = pool_of(t);
    if (!size || size % pool_align[p]) {
        say("LIMIT alignment pool=%s bytes=%u multiple=%u caller=0x%x name=%s", pool_name[p], (unsigned)size, pool_align[p], CALLER, n);
        return 0x80020005; // refused; the exact code on the console was not checked
    }
    int heap = !settled && !sceClibStrcmp(n, "Newlib heap");
    if (!heap) bench_settle();
    int before = free_kb(p);
    // Vita3K hands out more main memory than there is: the refusal is made here.
    SceUID id = p == MAIN && size / 1024 > (unsigned)before ? (SceUID)0x80024302 : __real_sceKernelAllocMemBlock(n, t, size, o);
    if (id < 0) {
        say("LIMIT memory pool=%s wanted_kb=%u free_kb=%u code=0x%08x caller=0x%x name=%s", pool_name[p], (unsigned)size / 1024, before, id, CALLER, n);
        return id;
    }
    if (heap) bench_settle();
    if (size >= 1024 * 1024) say("BLOCK pool=%s kb=%u free_kb=%u name=%s", pool_name[p], (unsigned)size / 1024, free_kb(p), n);
    return id;
}
int __wrap_sceKernelFreeMemBlock(SceUID u) {
    int r = __real_sceKernelFreeMemBlock(u);
    if (r < 0) say("LIMIT free block=0x%08x code=0x%08x caller=0x%x", u, r, CALLER);
    return r;
}

// ---- pools made with sceClibMspace, as vitaGL does (Vita3K gives no statistics)
static struct { SceClibMspace m; unsigned size, used, max; const char *name; } space[4];
static int spaces;
static unsigned spills;
static int find_space(SceClibMspace m) { for (int i = 0; i < spaces; i++) if (space[i].m == m) return i; return -1; }
static unsigned real_size(void *p) { return p ? sceClibMspaceMallocUsableSize(p) + 8 : 0; }
static void *taken(SceClibMspace m, void *p, unsigned n, unsigned from) {
    int i = find_space(m);
    if (i < 0) return p;
    if (!p) { // vitaGL then tries its other pools: a fault only when none has room
        int room = 0;
        for (int k = 0; k < spaces; k++) room |= k != i && space[k].size - space[k].used > n + 65536;
        if (!room || ADD(spills, 1) <= 3)
            say("%s gpu_pool pool=%s wanted_kb=%u free_kb=%u caller=0x%x", room ? "SPILL" : "LIMIT", space[i].name, n / 1024, (space[i].size - space[i].used) / 1024, from);
    } else {
        unsigned u = ADD(space[i].used, real_size(p));
        if (u > space[i].max) space[i].max = u;
    }
    return p;
}
SceClibMspace __wrap_sceClibMspaceCreate(void *mem, SceSize size) {
    SceClibMspace m = __real_sceClibMspaceCreate(mem, size);
    if (!m) say("LIMIT gpu_pool_create kb=%u", (unsigned)size / 1024);
    else if (spaces < 4) {
        SceKernelMemBlockInfo b = { .size = sizeof(b) };
        sceKernelGetMemBlockInfoByAddr(mem, &b);
        space[spaces].m = m; space[spaces].size = size; space[spaces].name = pool_name[pool_of(b.type)];
        say("GPU_POOL pool=%s kb=%u", space[spaces].name, (unsigned)size / 1024);
        spaces++;
    }
    return m;
}
void *__wrap_sceClibMspaceMalloc(SceClibMspace m, SceSize n) { return taken(m, __real_sceClibMspaceMalloc(m, n), n, CALLER); }
void *__wrap_sceClibMspaceCalloc(SceClibMspace m, SceSize a, SceSize b) { return taken(m, __real_sceClibMspaceCalloc(m, a, b), a * b, CALLER); }
void *__wrap_sceClibMspaceMemalign(SceClibMspace m, SceSize a, SceSize n) { return taken(m, __real_sceClibMspaceMemalign(m, a, n), n, CALLER); }
void __wrap_sceClibMspaceFree(SceClibMspace m, void *p) {
    int i = find_space(m);
    if (i >= 0) ADD(space[i].used, -real_size(p));
    __real_sceClibMspaceFree(m, p);
}
void *__wrap_sceClibMspaceRealloc(SceClibMspace m, void *p, SceSize n) {
    unsigned old = real_size(p);
    void *r = taken(m, __real_sceClibMspaceRealloc(m, p, n), n, CALLER);
    int i = find_space(m);
    if (r && i >= 0) ADD(space[i].used, -old);
    return r;
}
void __wrap_sceClibMspaceMallocStats(SceClibMspace m, SceClibMspaceStats *s) {
    int i = find_space(m);
    sceClibMemset(s, 0, sizeof(*s));
    if (i >= 0) { s->capacity = space[i].size; s->current_in_use = space[i].used; s->peak_in_use = space[i].max; }
}

// ---- threads
SceUID __wrap_sceKernelCreateThread(const char *n, SceKernelThreadEntry e, int prio, SceSize stack, SceUInt attr, int cpu, const SceKernelThreadOptParam *o) {
    if (!(prio >= 64 && prio <= 191) && !(prio >= 0x10000100 - 32 && prio <= 0x10000100 + 31))
        say("LIMIT priority wanted=%d allowed=64..191 name=%s", prio, n);
    if (cpu & ~0x70000) say("LIMIT core mask=0x%x allowed=0x70000 name=%s", cpu, n);
    if (stack < 4096) say("LIMIT stack bytes=%u minimum=4096 name=%s", (unsigned)stack, n);
    SceUID t = stack / 1024 > (unsigned)free_kb(MAIN) ? (SceUID)0x80024302 : __real_sceKernelCreateThread(n, e, prio, stack, attr, cpu, o);
    if (t < 0) { say("LIMIT thread stack_kb=%u free_kb=%u code=0x%08x name=%s", (unsigned)stack / 1024, free_kb(MAIN), t, n); return t; }
    say("THREAD priority=0x%x stack_kb=%u cores=0x%x alive=%d name=%s", prio, (unsigned)stack / 1024, cpu, ADD(threads, 1), n);
    return t;
}
int __wrap_sceKernelExitDeleteThread(int r) { ADD(threads, -1); return __real_sceKernelExitDeleteThread(r); }
int __wrap_sceKernelDeleteThread(SceUID t) { int r = __real_sceKernelDeleteThread(t); if (r >= 0) ADD(threads, -1); return r; }

// ---- memory card: a call lasts at least what it lasts on the console
static void last(SceUInt64 t0, unsigned us) {
    if (!bench_cfg.delays) return;
    unsigned spent = sceKernelGetProcessTimeWide() - t0;
    if (spent < us) { sceKernelDelayThread(us - spent); ADD(waited_ms, (us - spent) / 1000); }
}
SceUID __wrap_sceIoOpen(const char *f, int flags, int mode) {
    SceUInt64 t = sceKernelGetProcessTimeWide();
    SceUID r = __real_sceIoOpen(f, flags, mode);
    ADD(opens, 1);
    last(t, bench_cfg.open_us);
    return r;
}
static int did_read(SceUInt64 t, int r) {
    ADD(reads, 1);
    if (r > 0) {
        ADD(read_kb, (r + 512) / 1024);
        if (bench_cfg.read_kbs) last(t, (uint64_t)r * 1000000 / 1024 / bench_cfg.read_kbs);
    }
    return r;
}
static int did_write(SceUInt64 t, int r) {
    ADD(writes, 1);
    if (r > 0) ADD(written_kb, (r + 512) / 1024);
    last(t, bench_cfg.write_us);
    return r;
}
#define NOW SceUInt64 t = sceKernelGetProcessTimeWide()
int __wrap_sceIoRead(SceUID f, void *b, SceSize n) { NOW; return did_read(t, __real_sceIoRead(f, b, n)); }
int __wrap_sceIoPread(SceUID f, void *b, SceSize n, SceOff o) { NOW; return did_read(t, __real_sceIoPread(f, b, n, o)); }
int __wrap_sceIoWrite(SceUID f, const void *b, SceSize n) { NOW; return did_write(t, __real_sceIoWrite(f, b, n)); }
int __wrap_sceIoPwrite(SceUID f, const void *b, SceSize n, SceOff o) { NOW; return did_write(t, __real_sceIoPwrite(f, b, n, o)); }

// ---- pictures, from the game's own video memory: image-N.raw
void bench_pictures(const void *frame, int pitch, int height) {
    static SceUInt64 next;
    static unsigned shots;
    static int busy;
    static uint8_t part[64 * 1024]; // Vita3K writes nothing when given video memory
    NOW;
    if (!bench_cfg.shot_s || t < next || __atomic_exchange_n(&busy, 1, __ATOMIC_ACQUIRE)) return;
    next = t + bench_cfg.shot_s * 1000000ull;
    char n[64];
    sceClibSnprintf(n, sizeof(n), DIR "image-%u.raw", ++shots);
    SceUID o = __real_sceIoOpen(n, SCE_O_WRONLY | SCE_O_CREAT | SCE_O_TRUNC, 0666);
    if (o < 0) { busy = 0; return; }
    int size = pitch * height * 4, k = 0;
    while (k < size) {
        int m = size - k < (int)sizeof(part) ? size - k : (int)sizeof(part);
        sceClibMemcpy(part, (const uint8_t *)frame + k, m);
        if (__real_sceIoWrite(o, part, m) != m) break;
        k += m;
    }
    sceIoClose(o);
    say("PICTURE n=%u pitch=%d height=%d bytes=%d", shots, pitch, height, k);
    __atomic_store_n(&busy, 0, __ATOMIC_RELEASE);
}

// ---- report, once a second
static int leaving;
static SceUID reporting = -1;
static int reporter(SceSize n, void *p) {
    while (1) {
        for (int i = 0; i < 20 && !leaving; i++) sceKernelDelayThread(50 * 1000);
        if (leaving) return 0;
        if (!settled) bench_settle();
        bench_still();
        char more[400];
        int k = bench_graphics(more, sizeof(more));
        if (bench_heap_kb) k += sceClibSnprintf(more + k, sizeof(more) - k, " heap_kb=%u", bench_heap_kb());
        for (int i = 0; i < spaces; i++)
            k += sceClibSnprintf(more + k, sizeof(more) - k, " gpu_%s_kb=%u/%u", space[i].name, (space[i].size - space[i].used) / 1024, space[i].size / 1024);
        say("STATE main_kb=%u cdram_kb=%u phycont_kb=%u threads=%d opens=%u reads=%u read_kb=%u writes=%u written_kb=%u waited_ms=%u spills=%u%s",
            free_kb(MAIN), free_kb(CDRAM), free_kb(PHYCONT), threads, opens, reads, read_kb, writes, written_kb, waited_ms, spills, more);
    }
    return 0;
}

// Vita3K may crash when a program leaves while a thread still talks: ours ends first.
REAL(int, sceKernelExitProcess, int);
int __wrap_sceKernelExitProcess(int code) {
    SceUInt most = 2000 * 1000;
    leaving = 1;
    if (reporting >= 0) sceKernelWaitThreadEnd(reporting, 0, &most);
    say("EXIT code=%d", code);
    return __real_sceKernelExitProcess(code);
}

// Every line below but the last must give one LIMIT line.
static int idle(SceSize n, void *p) { return 0; }
void bench_selftest(void) {
    __wrap_sceKernelAllocMemBlock("too much video", SCE_KERNEL_MEMBLOCK_TYPE_USER_CDRAM_RW, (free_kb(CDRAM) + 1024) * 1024, 0);
    __wrap_sceKernelAllocMemBlock("too much main", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, (free_kb(MAIN) + 1024) * 1024, 0);
    __wrap_sceKernelAllocMemBlock("too much contiguous", SCE_KERNEL_MEMBLOCK_TYPE_USER_MAIN_PHYCONT_RW, (free_kb(PHYCONT) + 1024) * 1024, 0);
    __wrap_sceKernelAllocMemBlock("badly aligned video", SCE_KERNEL_MEMBLOCK_TYPE_USER_CDRAM_RW, 300 * 1024, 0);
    __wrap_sceKernelCreateThread("bad priority", idle, 10, 16 * 1024, 0, 0, 0);
    __wrap_sceKernelCreateThread("system core", idle, 100, 16 * 1024, 0, 0x80000, 0);
    void *h = bench_heap_too_much ? bench_heap_too_much() : 0;
    SceUID b = __wrap_sceKernelAllocMemBlock("freed twice", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, 4096, 0);
    __wrap_sceKernelFreeMemBlock(b);
    __wrap_sceKernelFreeMemBlock(b);
    b = __wrap_sceKernelAllocMemBlock("all of the video memory", SCE_KERNEL_MEMBLOCK_TYPE_USER_CDRAM_RW, free_kb(CDRAM) * 1024, 0);
    say("SELFTEST rules=%d exact_video=%s heap=%s", bench_heap_too_much ? 8 : 7, b >= 0 ? "accepted" : "REFUSED", !bench_heap_too_much ? "not_seen" : h ? "ACCEPTED" : "refused");
    __wrap_sceKernelExitProcess(0);
}

void bench_start(void) { // settings, then one line a second
    char t[512] = { 0 };
    SceUID f = __real_sceIoOpen(DIR "layer.cfg", SCE_O_RDONLY, 0);
    if (f >= 0) { __real_sceIoRead(f, t, sizeof(t) - 1); sceIoClose(f); }
    static const struct { const char *n; int *v; } set[] = {
        { "main_kb=", &bench_cfg.main_kb }, { "open_us=", &bench_cfg.open_us }, { "read_kbs=", &bench_cfg.read_kbs }, { "write_us=", &bench_cfg.write_us },
        { "delays=", &bench_cfg.delays }, { "shot_s=", &bench_cfg.shot_s }, { "selftest=", &bench_cfg.selftest } };
    for (unsigned i = 0; i < sizeof(set) / sizeof(*set); i++)
        for (char *l = t; *l; l++) {
            int n = sceClibStrnlen(set[i].n, 32);
            if ((l != t && l[-1] != '\n') || sceClibStrncmp(l, set[i].n, n)) continue;
            *set[i].v = 0;
            for (l += n; *l >= '0' && *l <= '9'; l++) *set[i].v = *set[i].v * 10 + *l - '0';
            break;
        }
    started = 1;
    reporting = __real_sceKernelCreateThread("vitabench", reporter, 100, 16 * 1024, 0, 0, 0);
    if (reporting >= 0) sceKernelStartThread(reporting, 0, 0);
}
