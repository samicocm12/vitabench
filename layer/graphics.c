// Vitabench layer: counts what is sent to the graphics library, takes pictures.
// SPDX-License-Identifier: MIT
#include "layer.h"
#include <psp2/display.h>
#include <psp2/gxm.h>

enum { FRAMES, SCENES, DRAWS, INDICES, PROGRAMS, TEXTURES, STREAMS, UNIFORMS, KINDS };
static const char *kind[KINDS] = { "frames", "scenes", "draws", "indices", "programs", "textures", "streams", "uniforms" };
static unsigned count[KINDS];
#define COUNT(k, n) ADD(count[k], n)

// Per frame, averaged since the last call. Counted: calls to the library itself.
int bench_graphics(char *out, int size) {
    static unsigned before[KINDS];
    unsigned d[KINDS];
    for (int i = 0; i < KINDS; i++) { unsigned c = count[i]; d[i] = c - before[i]; before[i] = c; }
    int k = sceClibSnprintf(out, size, " frames=%u", before[FRAMES]);
    for (int i = SCENES; i < KINDS && d[FRAMES]; i++) k += sceClibSnprintf(out + k, size - k, " %s=%u", kind[i], (d[i] + d[FRAMES] / 2) / d[FRAMES]);
    return k;
}

#define ARGS(...) __VA_ARGS__
#define PASS(ret, name, k, params, args) REAL(ret, name, ARGS params); ret __wrap_##name params { COUNT(k, 1); return __real_##name args; }
PASS(void, sceGxmSetVertexProgram, PROGRAMS, (SceGxmContext *c, const SceGxmVertexProgram *p), (c, p))
PASS(void, sceGxmSetFragmentProgram, PROGRAMS, (SceGxmContext *c, const SceGxmFragmentProgram *p), (c, p))
PASS(int, sceGxmSetFragmentTexture, TEXTURES, (SceGxmContext *c, unsigned i, const SceGxmTexture *t), (c, i, t))
PASS(int, sceGxmSetVertexTexture, TEXTURES, (SceGxmContext *c, unsigned i, const SceGxmTexture *t), (c, i, t))
PASS(int, sceGxmSetVertexStream, STREAMS, (SceGxmContext *c, unsigned i, const void *d), (c, i, d))
PASS(int, sceGxmReserveVertexDefaultUniformBuffer, UNIFORMS, (SceGxmContext *c, void **b), (c, b))
PASS(int, sceGxmReserveFragmentDefaultUniformBuffer, UNIFORMS, (SceGxmContext *c, void **b), (c, b))
PASS(int, sceGxmSetVertexUniformBuffer, UNIFORMS, (SceGxmContext *c, unsigned i, const void *d), (c, i, d))
PASS(int, sceGxmSetFragmentUniformBuffer, UNIFORMS, (SceGxmContext *c, unsigned i, const void *d), (c, i, d))
PASS(int, sceGxmDrawPrecomputed, DRAWS, (SceGxmContext *c, const SceGxmPrecomputedDraw *d), (c, d))

REAL(int, sceGxmDraw, SceGxmContext *, SceGxmPrimitiveType, SceGxmIndexFormat, const void *, unsigned);
int __wrap_sceGxmDraw(SceGxmContext *c, SceGxmPrimitiveType p, SceGxmIndexFormat f, const void *i, unsigned n) {
    COUNT(DRAWS, 1); COUNT(INDICES, n);
    return __real_sceGxmDraw(c, p, f, i, n);
}
REAL(int, sceGxmDrawInstanced, SceGxmContext *, SceGxmPrimitiveType, SceGxmIndexFormat, const void *, unsigned, unsigned);
int __wrap_sceGxmDrawInstanced(SceGxmContext *c, SceGxmPrimitiveType p, SceGxmIndexFormat f, const void *i, unsigned n, unsigned w) {
    COUNT(DRAWS, 1); COUNT(INDICES, n);
    return __real_sceGxmDrawInstanced(c, p, f, i, n, w);
}
REAL(int, sceGxmBeginScene, SceGxmContext *, unsigned, const SceGxmRenderTarget *, const SceGxmValidRegion *, SceGxmSyncObject *, SceGxmSyncObject *, const SceGxmColorSurface *, const SceGxmDepthStencilSurface *);
int __wrap_sceGxmBeginScene(SceGxmContext *c, unsigned f, const SceGxmRenderTarget *t, const SceGxmValidRegion *v, SceGxmSyncObject *a, SceGxmSyncObject *b, const SceGxmColorSurface *s, const SceGxmDepthStencilSurface *z) {
    int r = __real_sceGxmBeginScene(c, f, t, v, a, b, s, z);
    COUNT(SCENES, 1);
    if (r < 0) bench_say("LIMIT scene code=0x%08x", r);
    return r;
}
// Every picture shown goes through here, drawn by the graphics chip or not. Some
// programs show one buffer once and keep writing in it: it is looked at again.
static SceDisplayFrameBuf shown;
void bench_still(void) {
    static unsigned before;
    unsigned now = count[FRAMES];
    if (now && now == before) bench_pictures(shown.base, shown.pitch, shown.height);
    before = now;
}
REAL(int, sceDisplaySetFrameBuf, const SceDisplayFrameBuf *, SceDisplaySetBufSync);
int __wrap_sceDisplaySetFrameBuf(const SceDisplayFrameBuf *f, SceDisplaySetBufSync s) {
    int r = __real_sceDisplaySetFrameBuf(f, s);
    if (r < 0) bench_say("LIMIT display code=0x%08x", r);
    else if (f && f->base) { shown = *f; COUNT(FRAMES, 1); bench_pictures(f->base, f->pitch, f->height); }
    return r;
}
