// Vitabench layer, way in without the sources: a taiHEN plugin that Vita3K loads
// before the program and that redirects the program's own calls to __wrap_...
// SPDX-License-Identifier: MIT
#include "layer.h"
#include <psp2/kernel/modulemgr.h>
#include <taihen.h>

// Function identifiers, as listed by VitaSDK. A program that does not import a
// function is not redirected for it.
#define HOOKS(H) \
    H(0xB9D5EBDE, sceKernelAllocMemBlock) H(0xA91E15EE, sceKernelFreeMemBlock) H(0x7595D9AA, sceKernelExitProcess) \
    H(0xC5C11EE7, sceKernelCreateThread) H(0x1D17DECF, sceKernelExitDeleteThread) H(0x1BBDE3D9, sceKernelDeleteThread) \
    H(0x6C60AC61, sceIoOpen) H(0xFDB32293, sceIoRead) H(0x52315AD7, sceIoPread) H(0x34EFD876, sceIoWrite) H(0x8FFFF5A8, sceIoPwrite) \
    H(0x3B9E301A, sceClibMspaceCreate) H(0x86EF7680, sceClibMspaceMalloc) H(0x678374AD, sceClibMspaceCalloc) \
    H(0x3C847D57, sceClibMspaceMemalign) H(0x774891D6, sceClibMspaceRealloc) H(0x9C56B4D1, sceClibMspaceFree) H(0x8CC1D38E, sceClibMspaceMallocStats) \
    H(0xBC059AFC, sceGxmDraw) H(0x14C4E7D3, sceGxmDrawInstanced) H(0xED3F78B8, sceGxmDrawPrecomputed) H(0x8734FF4E, sceGxmBeginScene) \
    H(0x31FF8ABD, sceGxmSetVertexProgram) H(0xAD2F48D9, sceGxmSetFragmentProgram) \
    H(0x29C34DF5, sceGxmSetFragmentTexture) H(0x9EB4380F, sceGxmSetVertexTexture) H(0x895DF2E9, sceGxmSetVertexStream) \
    H(0xC68015E4, sceGxmSetVertexUniformBuffer) H(0xEA0FC310, sceGxmSetFragmentUniformBuffer) \
    H(0x97118913, sceGxmReserveVertexDefaultUniformBuffer) H(0x7B1FABB6, sceGxmReserveFragmentDefaultUniformBuffer) \
    H(0x7A410B64, sceDisplaySetFrameBuf) \
    H(0x2EF7C290, kuKernelAllocMemBlock) H(0x38B70744, kuKernelFlushCaches) H(0x566D2AF1, kuKernelMemProtect) \
    H(0x91D9CABC, kuKernelCpuUnrestrictedMemcpy) H(0x232F0EEE, _vshKernelSearchModuleByName)

// The console's SceLibc, see scelibc.c.
#define LIBC(H) \
    H(0xFFFBE239, fopen) H(0xB2F318FE, fdopen) H(0x715C4395, freopen) H(0xEC97321C, fclose) H(0xB31C73A9, fread) H(0x8BCDCC4E, fwrite) \
    H(0xC3A7CDE1, fseek) H(0x41C2AF95, ftell) H(0x3CDA3118, fgetpos) H(0xDC1BDBD7, fsetpos) H(0xBF96AD71, feof) H(0xB724BFC1, ferror) \
    H(0x5AAD2996, fflush) H(0xFEC1502E, fileno) H(0x2CA980A0, setvbuf) H(0x672C58E0, fgetc) H(0x4BD5212E, getc) H(0x2BCB3F01, ungetc) \
    H(0xBA14322F, fgets) H(0xC8FF13E5, fputs) H(0x7E6A6108, fputc) H(0x995708A6, putc) H(0x7CDAC89C, putchar) H(0x59C3E171, puts) \
    H(0xA77327D2, fwide) H(0x23E0F442, getwc) H(0x247C71A6, putwc) H(0x39334D9C, ungetwc) H(0xF7915685, vfprintf) H(0xE0C79764, fprintf) \
    H(0x505601C6, fscanf) H(0xEC585241, sscanf) H(0xC0883865, rand) H(0x3AAD41B0, srand) H(0xA7CBE4A6, qsort)

#define DECLARE(nid, name) int hook_##name(void) __asm__("__wrap_" #name);
#define DECLARE_LIBC(nid, name) int hook_libc_##name(void) __asm__("sceLibcBridge_" #name);
#define ENTRY(nid, name) { nid, hook_##name },
#define ENTRY_LIBC(nid, name) { nid, hook_libc_##name },
HOOKS(DECLARE)
LIBC(DECLARE_LIBC)
static const struct { unsigned nid; int (*to)(void); } hooks[] = { HOOKS(ENTRY) }, libc[] = { LIBC(ENTRY_LIBC) };
#define COUNT(a) (sizeof(a) / sizeof(*a))

static int selftest(SceSize n, void *p) { bench_settle(); bench_selftest(); return 0; }

// The program's module name. Vita3K 0.2.1 crashes on TAI_MAIN_MODULE.
static SceKernelModuleInfo info;
static const char *program(void) {
    SceUID id[64];
    SceSize n = 64;
    if (sceKernelGetModuleList(0xff, id, &n) < 0) return 0;
    for (SceSize i = 0; i < n; i++) {
        info.size = sizeof(info);
        if (sceKernelGetModuleInfo(id[i], &info) >= 0 && !sceClibStrncmp(info.path, "app0:", 5)) return info.module_name;
    }
    return 0;
}

static int linked(void) { // was the program built with the layer already?
    static const char mark[] = LINKED;
    for (int s = 0; s < 2; s++) {
        const char *p = info.segments[s].vaddr, *end = p + info.segments[s].memsz - sizeof(mark);
        for (; p && p < end; p++) if (*p == 'L' && !sceClibMemcmp(p, mark, sizeof(mark))) return 1;
    }
    return 0;
}

int module_start(SceSize size, const void *args) {
    static tai_hook_ref_t ref[COUNT(hooks) + COUNT(libc)];
    const char *main = program();
    int done = 0, files = 0;
    bench_say("LAYER mode=plugin name=%s", main ? main : "?");
    if (!main) return SCE_KERNEL_START_SUCCESS;
    if (linked()) { bench_say("ALREADY_LINKED the plugin steps aside"); return SCE_KERNEL_START_SUCCESS; }
    for (unsigned i = 0; i < COUNT(hooks); i++) done += taiHookFunctionImport(&ref[i], main, TAI_ANY_LIBRARY, hooks[i].nid, hooks[i].to) >= 0;
    for (unsigned i = 0; i < COUNT(libc); i++) files += taiHookFunctionImport(&ref[COUNT(hooks) + i], main, TAI_ANY_LIBRARY, libc[i].nid, libc[i].to) >= 0;
    if (files) bench_files();
    bench_say("REDIRECTED functions=%d scelibc=%d", done, files);
    bench_start();
    if (bench_cfg.selftest) { // the program itself does not matter then
        SceUID t = sceKernelCreateThread("vitabench selftest", selftest, 64, 16 * 1024, 0, 0, 0);
        if (t >= 0) sceKernelStartThread(t, 0, 0);
    }
    return SCE_KERNEL_START_SUCCESS;
}
int module_stop(SceSize size, const void *args) { return SCE_KERNEL_STOP_SUCCESS; }
int _start(SceSize, const void *) __attribute__((weak, alias("module_start")));
void *memset(void *p, int c, size_t n) { return sceClibMemset(p, c, n); } // no C library here
