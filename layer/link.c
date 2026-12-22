// Vitabench layer, way in with the sources: the linker sends the calls to __wrap_...
// (see vitabench.cmake). The only way that also sees the C heap (newlib).
// SPDX-License-Identifier: MIT
#include "layer.h"
#include <malloc.h>
#include <stdlib.h>

REAL(void *, malloc, size_t);
REAL(void *, calloc, size_t, size_t);
REAL(void *, realloc, void *, size_t);
REAL(void *, memalign, size_t, size_t);
REAL(int, main, int, char **);

static unsigned used_kb(void) { return (unsigned)mallinfo().uordblks / 1024; }
static void full(size_t n, unsigned from) {
    static unsigned told;
    if (ADD(told, 1) <= 20) bench_say("LIMIT heap wanted_kb=%u used_kb=%u caller=0x%x", (unsigned)n / 1024, used_kb(), from);
}
#define HEAP(call, bytes) do { void *r = call; if (!r && (bytes)) full(bytes, CALLER); return r; } while (0)
void *__wrap_malloc(size_t n) { HEAP(__real_malloc(n), n); }
void *__wrap_calloc(size_t a, size_t b) { HEAP(__real_calloc(a, b), a * b); }
void *__wrap_realloc(void *p, size_t n) { HEAP(__real_realloc(p, n), n); }
void *__wrap_memalign(size_t a, size_t n) { HEAP(__real_memalign(a, n), n); }

static void *too_much(void) { void *volatile p = __wrap_malloc(512 * 1024 * 1024); return p; }
int __wrap_main(int argc, char **argv) {
    bench_heap_kb = used_kb; bench_heap_too_much = too_much;
    bench_say(LINKED);
    bench_start(); bench_settle();
    if (bench_cfg.selftest) bench_selftest();
    return __real_main(argc, argv);
}
