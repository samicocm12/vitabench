// Vitabench layer: what "so-loader" ports need from the kubridge plugin and that
// Vita3K 0.2.1 lacks. Blocks keep the fixed address the loader asks for, and are
// charged to main memory as on the console. Protections are accepted, not checked.
// SPDX-License-Identifier: MIT
#include "layer.h"
#include <kubridge.h>

SceUID __wrap_sceKernelAllocMemBlock(const char *, SceKernelMemBlockType, SceSize, SceKernelAllocMemBlockOpt *);
// Declared by some versions of kubridge.h only, hence our own names for them.
int mem_reserve(void **, SceSize, SceKernelMemBlockType) __asm__("kuKernelMemReserve");
int mem_commit(void *, SceSize, SceUInt32, void *) __asm__("kuKernelMemCommit");
REAL(int, _vshKernelSearchModuleByName, const char *, const void *);

SceUID __wrap_kuKernelAllocMemBlock(const char *n, SceKernelMemBlockType t, SceSize size, SceKernelAllocMemBlockKernelOpt *o) {
    if (!o || !(o->attr & 1)) return __wrap_sceKernelAllocMemBlock(n, SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, size, 0);
    int kb = bench_free_main_kb(); // 1: at the address in field_C
    if (size / 1024 > (unsigned)kb) {
        bench_say("LIMIT memory pool=main wanted_kb=%u free_kb=%d code=0x80024302 caller=0x%x name=%s", (unsigned)size / 1024, kb, CALLER, n);
        return 0x80024302;
    }
    void *at = (void *)o->field_C;
    int r = mem_reserve(&at, size, SCE_KERNEL_MEMBLOCK_TYPE_USER_RW), k = r < 0 ? r : mem_commit(at, size, 7, 0);
    SceUID id = k < 0 ? k : sceKernelFindMemBlockByAddr(at, 0);
    if (id < 0 || at != (void *)o->field_C) {
        bench_say("ERROR fixed_address wanted=0x%08x given=0x%08x kb=%u reserve=0x%08x commit=0x%08x block=0x%08x", (unsigned)o->field_C, (unsigned)at, (unsigned)size / 1024, r, k, id);
        return -1;
    }
    bench_say("MODULE at=0x%08x bytes=%u free_kb=%d name=%s", (unsigned)at, (unsigned)size, bench_free_main_kb(), n);
    return id;
}
// Code that was already run and is then changed: Vita3K keeps its translation
// until told, as the console keeps its instruction cache.
void __wrap_kuKernelFlushCaches(const void *p, SceSize n) {
    static int told;
    uintptr_t from = (uintptr_t)p & ~31, to = ((uintptr_t)p + n + 31) & ~31;
    int r = sceKernelSyncVMDomain(sceKernelFindMemBlockByAddr((void *)from, 0), (void *)from, to - from);
    if (r < 0 && !told++) bench_say("ERROR cache_flush code=0x%08x address=0x%08x bytes=%u", r, (unsigned)from, (unsigned)n);
}
int __wrap_kuKernelMemProtect(void *a, SceSize n, SceUInt32 p) { return 0; }
int __wrap_kuKernelCpuUnrestrictedMemcpy(void *d, const void *s, SceSize n) { sceClibMemcpy(d, s, n); return 0; }
int __wrap__vshKernelSearchModuleByName(const char *n, const void *b) {
    return n && !sceClibStrcmp(n, "kubridge") ? 1 : __real__vshKernelSearchModuleByName(n, b);
}
