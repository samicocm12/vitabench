// Vitabench layer: the file functions of the console's SceLibc, which "so-loader"
// ports use and which Vita3K only provides with Sony's own module. Written for
// Vitabench, over sceIo..., so that they are slowed down and counted like the rest.
// Not checked: the 4 MB heap of SceLibc. %f in fprintf depends on Vita3K.
// SPDX-License-Identifier: MIT
#include "layer.h"
#include <psp2/io/fcntl.h>
#include <stdarg.h>
#include <stddef.h>

SceUID __wrap_sceIoOpen(const char *, int, int);
int __wrap_sceIoRead(SceUID, void *, SceSize);
int __wrap_sceIoWrite(SceUID, const void *, SceSize);

#define ROOM (16 * 1024)
#define FILES 48
#define END (-1)
typedef struct {
    int used, lock, fd, eof, err, back, append, direct;
    unsigned pos, len, dirty; // reading: buf[pos..len) is next. Writing: buf[0..dirty) waits
    long at;                  // where the next sceIoRead or sceIoWrite happens
    char *buf;
} File;
static File files[FILES];
static char (*bufs)[ROOM];
REAL(SceUID, sceKernelAllocMemBlock, const char *, SceKernelMemBlockType, SceSize, SceKernelAllocMemBlockOpt *);
// Before the memory is counted: on the console, SceLibc's own memory is already gone too.
#ifndef VITABENCH_PLUGIN
__attribute__((constructor))
#endif
void bench_files(void) {
    SceUID b = __real_sceKernelAllocMemBlock("vitabench files", SCE_KERNEL_MEMBLOCK_TYPE_USER_RW, FILES * ROOM, 0);
    if (b >= 0) sceKernelGetMemBlockBase(b, (void **)&bufs);
}

static int ours(File *f) { return f >= files && f < files + FILES && f->used; }
static void lock(File *f) { while (__atomic_exchange_n(&f->lock, 1, __ATOMIC_ACQUIRE)) sceKernelDelayThread(20); }
static void unlock(File *f) { __atomic_store_n(&f->lock, 0, __ATOMIC_RELEASE); }
#define LOCKED(type, f, call) do { if (!ours(f)) return (type)END; lock(f); type r = call; unlock(f); return r; } while (0)

static int flush(File *f) {
    unsigned n = f->dirty;
    f->dirty = 0;
    if (!n) return 0;
    int r = __wrap_sceIoWrite(f->fd, f->buf, n);
    if (r > 0) f->at += r;
    if (r == (int)n) return 0;
    f->err = 1;
    return END;
}
static long tell(File *f) { return f->dirty ? f->at + f->dirty : f->at - (f->len - f->pos) - (f->back >= 0); }
static int seek(File *f, long to, int from) {
    if (flush(f)) return END;
    if (from == 1) { to += tell(f); from = 0; }
    f->back = END; f->eof = 0;
    if (!from && f->len && to >= f->at - (long)f->len && to <= f->at) { f->pos = to - (f->at - (long)f->len); return 0; }
    SceOff r = sceIoLseek(f->fd, to, from);
    if (r < 0) return END;
    f->pos = f->len = 0; f->at = r;
    return 0;
}
static size_t get(File *f, char *to, size_t n) {
    size_t done = 0;
    flush(f);
    if (n && f->back >= 0) { to[done++] = f->back; f->back = END; }
    while (done < n) {
        unsigned k = f->len - f->pos;
        if (k > n - done) k = n - done;
        if (k) { sceClibMemcpy(to + done, f->buf + f->pos, k); f->pos += k; done += k; continue; }
        int all = n - done >= ROOM, r = __wrap_sceIoRead(f->fd, all ? to + done : f->buf, all ? n - done : ROOM);
        f->pos = f->len = 0;
        if (r <= 0) { if (r < 0) f->err = 1; else f->eof = 1; break; }
        f->at += r;
        if (all) done += r; else f->len = r;
    }
    return done;
}
static size_t put(File *f, const char *from, size_t n) {
    if (f->append) { flush(f); f->at = sceIoLseek(f->fd, 0, SCE_SEEK_END); f->pos = f->len = 0; }
    else if (f->len || f->back >= 0) { long t = tell(f); f->back = END; f->at = sceIoLseek(f->fd, t, SCE_SEEK_SET); f->pos = f->len = 0; }
    if (f->dirty + n > ROOM && flush(f)) return 0;
    if (n >= ROOM || f->append || f->direct) {
        flush(f);
        int r = __wrap_sceIoWrite(f->fd, from, n);
        // Vita3K leaves the position before what was just added.
        if (f->append) f->at = sceIoLseek(f->fd, 0, SCE_SEEK_END); else if (r > 0) f->at += r;
        if (r != (int)n) f->err = 1;
        return r < 0 ? 0 : r;
    }
    sceClibMemcpy(f->buf + f->dirty, from, n);
    f->dirty += n;
    return n;
}
static int getch(File *f) { unsigned char c; return get(f, (char *)&c, 1) ? c : END; }

static File *start(File *f, int fd, const char *mode) {
    int i = f ? f - files : 0;
    for (; !f && i < FILES; i++) if (!__atomic_exchange_n(&files[i].used, 1, __ATOMIC_ACQ_REL)) { f = &files[i]; break; }
    if (!f || !bufs) { bench_say("LIMIT files open=%d", FILES); sceIoClose(fd); return 0; }
    f->fd = fd; f->eof = f->err = f->direct = 0; f->back = END; f->pos = f->len = f->dirty = 0; f->at = 0; f->buf = bufs[i];
    if ((f->append = mode[0] == 'a')) f->at = sceIoLseek(fd, 0, SCE_SEEK_END);
    return f;
}
static int open(const char *name, const char *mode) {
    int plus = mode[1] == '+' || (mode[1] && mode[2] == '+');
    int how = mode[0] == 'r' ? 0 : SCE_O_CREAT | (mode[0] == 'w' ? SCE_O_TRUNC : SCE_O_APPEND);
    return __wrap_sceIoOpen(name, how | (plus ? SCE_O_RDWR : mode[0] == 'r' ? SCE_O_RDONLY : SCE_O_WRONLY), 0666);
}
File *sceLibcBridge_fopen(const char *name, const char *mode) { int fd = open(name, mode); return fd < 0 ? 0 : start(0, fd, mode); }
File *sceLibcBridge_fdopen(int fd, const char *mode) { return start(0, fd, mode); }
int sceLibcBridge_fclose(File *f) {
    if (!ours(f)) return END;
    lock(f);
    int r = flush(f);
    if (sceIoClose(f->fd) < 0) r = END;
    unlock(f);
    __atomic_store_n(&f->used, 0, __ATOMIC_RELEASE);
    return r;
}
File *sceLibcBridge_freopen(const char *name, const char *mode, File *f) {
    if (!ours(f)) return sceLibcBridge_fopen(name, mode);
    lock(f);
    flush(f); sceIoClose(f->fd);
    int fd = open(name, mode);
    if (fd >= 0) start(f, fd, mode);
    unlock(f);
    if (fd >= 0) return f;
    f->used = 0;
    return 0;
}
size_t sceLibcBridge_fread(void *p, size_t size, size_t n, File *f) { if (!ours(f) || !size) return 0; lock(f); size_t r = get(f, p, size * n) / size; unlock(f); return r; }
size_t sceLibcBridge_fwrite(const void *p, size_t size, size_t n, File *f) {
    if (!size) return 0;
    if (!ours(f)) { sceClibPrintf("%.*s", (int)(size * n), (const char *)p); return n; } // stdout, stderr
    lock(f); size_t r = put(f, p, size * n) / size; unlock(f); return r;
}
int sceLibcBridge_fseek(File *f, long to, int from) { LOCKED(int, f, seek(f, to, from)); }
long sceLibcBridge_ftell(File *f) { LOCKED(long, f, tell(f)); }
int sceLibcBridge_fgetpos(File *f, long *p) { if (!ours(f)) return END; *p = tell(f); return 0; }
int sceLibcBridge_fsetpos(File *f, const long *p) { return sceLibcBridge_fseek(f, *p, 0); }
int sceLibcBridge_feof(File *f) { return ours(f) && f->eof; }
int sceLibcBridge_ferror(File *f) { return !ours(f) || f->err; }
int sceLibcBridge_fflush(File *f) {
    if (f) LOCKED(int, f, flush(f));
    for (int i = 0; i < FILES; i++) if (files[i].used) sceLibcBridge_fflush(&files[i]);
    return 0;
}
int sceLibcBridge_fileno(File *f) { return ours(f) ? f->fd : END; }
int sceLibcBridge_setvbuf(File *f, char *b, int mode, size_t n) { if (ours(f)) f->direct = mode == 2; return 0; } // 2: _IONBF
int sceLibcBridge_fgetc(File *f) { LOCKED(int, f, getch(f)); }
int sceLibcBridge_getc(File *f) { return sceLibcBridge_fgetc(f); }
int sceLibcBridge_ungetc(int c, File *f) { if (!ours(f) || c < 0 || f->back >= 0) return END; f->back = c & 255; f->eof = 0; return c; }
char *sceLibcBridge_fgets(char *s, int n, File *f) {
    int i = 0, c = 0;
    if (!ours(f)) return 0;
    lock(f);
    while (i < n - 1 && c != '\n' && (c = getch(f)) >= 0) s[i++] = c;
    unlock(f);
    if (n > 0) s[i] = 0;
    return i ? s : 0;
}
int sceLibcBridge_fputs(const char *s, File *f) { size_t n = 0; while (s[n]) n++; return sceLibcBridge_fwrite(s, 1, n, f) == n ? 0 : END; }
int sceLibcBridge_fputc(int c, File *f) { char b = c; return sceLibcBridge_fwrite(&b, 1, 1, f) ? c & 255 : END; }
int sceLibcBridge_putc(int c, File *f) { return sceLibcBridge_fputc(c, f); }
int sceLibcBridge_putchar(int c) { sceClibPrintf("%c", c); return c; }
int sceLibcBridge_puts(const char *s) { sceClibPrintf("%s\n", s); return 0; }
int sceLibcBridge_fwide(File *f, int mode) { return 0; }
int sceLibcBridge_getwc(File *f) { return sceLibcBridge_fgetc(f); }
int sceLibcBridge_putwc(int c, File *f) { return sceLibcBridge_fputc(c, f); }
int sceLibcBridge_ungetwc(int c, File *f) { return sceLibcBridge_ungetc(c, f); }
int sceLibcBridge_vfprintf(File *f, const char *fmt, va_list a) {
    char b[2048];
    int n = sceClibVsnprintf(b, sizeof(b), fmt, a);
    if (n >= (int)sizeof(b)) { bench_say("ERROR fprintf cut at %u bytes", (unsigned)sizeof(b)); n = sizeof(b) - 1; }
    return n < 0 ? n : (int)sceLibcBridge_fwrite(b, 1, n, f);
}
int sceLibcBridge_fprintf(File *f, const char *fmt, ...) { va_list a; va_start(a, fmt); int r = sceLibcBridge_vfprintf(f, fmt, a); va_end(a); return r; }

// ---- scanf: d i u x o c s f e g n [set], width, *, h, l, ll
typedef struct { File *f; const char *s; int n; } Source;
static int next(Source *q) { int c = q->f ? getch(q->f) : *q->s ? (unsigned char)*q->s++ : END; if (c >= 0) q->n++; return c; }
static void undo(Source *q, int c) { if (c < 0) return; q->n--; if (q->f) q->f->back = c; else q->s--; }
static int space(int c) { return c == ' ' || (c >= '\t' && c <= '\r'); }
static int digit(int c) { return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'z' ? c - 'a' + 10 : c >= 'A' && c <= 'Z' ? c - 'A' + 10 : 99; }
static int scan(Source q, const char *p, va_list a) {
    int found = 0, c;
    for (; *p; p++) {
        if (space(*p)) { while (space(c = next(&q))); undo(&q, c); continue; }
        if (*p != '%') { if ((c = next(&q)) != (unsigned char)*p) { undo(&q, c); return c < 0 && !found ? END : found; } continue; }
        int skip = *++p == '*', width = 0, big = 0, small = 0;
        if (skip) p++;
        while (digit(*p) < 10) width = width * 10 + *p++ - '0';
        for (; *p == 'l' || *p == 'h' || *p == 'z' || *p == 'L'; p++) if (*p == 'l' || *p == 'L') big++; else if (*p == 'h') small++;
        if (!width) width = *p == 'c' ? 1 : 0x7fffffff;
        if (*p == 'n') { *va_arg(a, int *) = q.n; continue; }
        if (*p != 'c' && *p != '[' && *p != '%') { while (space(c = next(&q))); undo(&q, c); }
        c = next(&q);
        if (c < 0) return found ? found : END;
        int n = 0;
        if (*p == '%') { if (c != '%') { undo(&q, c); return found; } continue; }
        if (*p == 'c' || *p == 's' || *p == '[') {
            char *to = skip ? 0 : va_arg(a, char *);
            const char *set = p + 1;
            int kind = *p, not = 0;
            if (kind == '[') { if (*set == '^') { not = 1; set++; } p = set; if (*p == ']') p++; while (*p && *p != ']') p++; if (!*p) return found; }
            for (; c >= 0 && n < width; c = next(&q), n++) {
                int in = kind == 'c' || (kind == 's' && !space(c));
                if (kind == '[') { for (const char *s = set; s < p; s++) if (s + 2 < p && s[1] == '-') { in |= c >= (unsigned char)s[0] && c <= (unsigned char)s[2]; s += 2; } else in |= c == (unsigned char)*s; in ^= not; }
                if (!in) break;
                if (to) *to++ = c;
            }
            undo(&q, c);
            if (!n) return found;
            if (to && kind != 'c') *to = 0;
            found += !skip;
            continue;
        }
        int minus = c == '-', base = *p == 'x' || *p == 'X' || *p == 'p' ? 16 : *p == 'o' ? 8 : *p == 'i' ? 0 : 10;
        if (c == '-' || c == '+') { c = next(&q); width--; }
        if (*p == 'f' || *p == 'e' || *p == 'g' || *p == 'E' || *p == 'G') {
            double v = 0, unit = 1;
            int e = 0, em = 0;
            for (; width > 0 && digit(c) < 10; c = next(&q), width--, n++) v = v * 10 + digit(c);
            if (width > 0 && c == '.') for (c = next(&q), width--; width > 0 && digit(c) < 10; c = next(&q), width--, n++) v += digit(c) * (unit /= 10);
            if (n && width > 0 && (c == 'e' || c == 'E')) { c = next(&q); if (c == '-' || c == '+') { em = c == '-'; c = next(&q); } for (; digit(c) < 10; c = next(&q)) e = e * 10 + digit(c); }
            while (e-- > 0) v = em ? v / 10 : v * 10;
            undo(&q, c);
            if (!n) return found;
            if (!skip) { if (big) *va_arg(a, double *) = minus ? -v : v; else *va_arg(a, float *) = minus ? -v : v; found++; }
            continue;
        }
        if (*p != 'd' && *p != 'u' && *p != 'i' && base == 10) { bench_say("ERROR scanf: %%%c is not known here", *p); return found; }
        uint64_t v = 0;
        if (c == '0' && (base == 16 || !base) && width > 1) { c = next(&q); width--; if (c == 'x' || c == 'X') { base = 16; c = next(&q); width--; } else { n = 1; if (!base) base = 8; } }
        if (!base) base = 10;
        for (; width > 0 && digit(c) < base; c = next(&q), width--, n++) v = v * base + digit(c);
        undo(&q, c);
        if (!n) return found;
        if (minus) v = -v;
        if (skip) continue;
        if (big > 1) *va_arg(a, uint64_t *) = v; else if (small > 1) *va_arg(a, uint8_t *) = v; else if (small) *va_arg(a, uint16_t *) = v; else *va_arg(a, uint32_t *) = v;
        found++;
    }
    return found;
}
int sceLibcBridge_fscanf(File *f, const char *fmt, ...) { va_list a; if (!ours(f)) return END; va_start(a, fmt); lock(f); int r = scan((Source){ f, 0, 0 }, fmt, a); unlock(f); va_end(a); return r; }
int sceLibcBridge_sscanf(const char *s, const char *fmt, ...) { va_list a; va_start(a, fmt); int r = scan((Source){ 0, s, 0 }, fmt, a); va_end(a); return r; }

static unsigned seed = 1;
int sceLibcBridge_rand(void) { seed = seed * 1103515245 + 12345; return seed >> 1 & 0x3fffffff; }
void sceLibcBridge_srand(unsigned s) { seed = s; }
void sceLibcBridge_qsort(void *b, size_t n, size_t size, int (*than)(const void *, const void *)) { // heap sort: no memory needed
    char *v = b;
    for (size_t i = n / 2, last = n; last > 1;) {
        if (i) i--; else { last--; for (size_t k = 0; k < size; k++) { char t = v[k]; v[k] = v[last * size + k]; v[last * size + k] = t; } }
        for (size_t p = i, c; (c = 2 * p + 1) < last; p = c) {
            if (c + 1 < last && than(v + c * size, v + (c + 1) * size) < 0) c++;
            if (than(v + p * size, v + c * size) >= 0) break;
            for (size_t k = 0; k < size; k++) { char t = v[p * size + k]; v[p * size + k] = v[c * size + k]; v[c * size + k] = t; }
        }
    }
}
