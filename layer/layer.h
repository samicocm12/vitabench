// Vitabench layer: shared by the files of this folder only.
// SPDX-License-Identifier: MIT
#pragma once
#include <psp2/kernel/clib.h>
#include <psp2/kernel/processmgr.h>
#include <psp2/kernel/sysmem.h>
#include <psp2/kernel/threadmgr.h>
#include <psp2/types.h>
#include <stdint.h>

#define DIR "ux0:data/vitabench/"
#ifdef VITABENCH_PLUGIN // only the program's calls are redirected: the plain name is the real function
#define REAL(ret, name, ...) ret __real_##name(__VA_ARGS__) __asm__(#name)
#else
#define REAL(ret, name, ...) ret __real_##name(__VA_ARGS__)
#endif
#define CALLER ((unsigned)__builtin_return_address(0))
#define ADD(v, n) __atomic_add_fetch(&(v), (n), __ATOMIC_RELAXED)

struct settings { int main_kb, open_us, read_kbs, write_us, delays, shot_s, selftest; };
extern struct settings bench_cfg;
extern unsigned (*bench_heap_kb)(void);
extern void *(*bench_heap_too_much)(void);

// One line for the Windows application: "[BENCH] <milliseconds> <KIND> key=value ..."
void bench_say(const char *fmt, ...) __attribute__((format(printf, 1, 2)));
void bench_start(void);
void bench_settle(void);
void bench_selftest(void);
void bench_files(void);
#define LINKED "LAYER mode=link" // the plugin looks for it, to step aside
int bench_graphics(char *out, int size); // counters since the last call, as text
void bench_pictures(const void *frame, int pitch, int height);
void bench_still(void);
int bench_free_main_kb(void);
