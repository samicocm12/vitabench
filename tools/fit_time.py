# Fits "time = fixed + per_unit x count" on times measured on a real console, and
# checks it on places left out of the fit. See docs/calibration.md.
#   python tools/fit_time.py measures.csv
# One line per measure: count,milliseconds,place      SPDX-License-Identifier: MIT
import csv, sys

def fit(rows):
    n = len(rows); mx = sum(r[0] for r in rows) / n; my = sum(r[1] for r in rows) / n
    spread = sum((r[0] - mx) ** 2 for r in rows)
    if not spread: sys.exit('Every measure has the same count: nothing can be fitted.')
    slope = sum((r[0] - mx) * (r[1] - my) for r in rows) / spread
    return my - slope * mx, slope

if len(sys.argv) != 2: sys.exit('usage: python fit_time.py measures.csv')
rows = []
with open(sys.argv[1], newline='', encoding='utf-8-sig') as f:
    for line, r in enumerate(csv.reader(f), 1):
        if not r or r[0].startswith('#'): continue
        try: rows.append((float(r[0]), float(r[1]), r[2].strip()))
        except (ValueError, IndexError):
            if line > 1: sys.exit('line %d: expected count,milliseconds,place' % line)
if any(r[1] <= 0 for r in rows): sys.exit('A time must be above zero.')
places = sorted({r[2] for r in rows})
if len(places) < 4: sys.exit('%d place(s): at least 4 are needed to check the formula honestly.' % len(places))

errors = []
for p in places:
    a, b = fit([r for r in rows if r[2] != p])
    errors += [abs((a + b * r[0]) / r[1] - 1) * 100 for r in rows if r[2] == p]
errors.sort()
nine = errors[min(len(errors) - 1, int(len(errors) * .9))]
a, b = fit(rows)
print('# %d measures, %d places. On places left out: median error %.1f %%, 9 in 10 under %.1f %%, worst %.1f %%.' % (len(rows), len(places), errors[len(errors) // 2], nine, errors[-1]))
if b <= 0: print('# WARNING: the time does not grow with this count. Do not use this formula.')
print('[time]\ncount = NAME_OF_THE_MEASURE\nfixed_ms = %.2f\nper_unit_ms = %.4f\nmin = %g\nmax = %g\nerror_percent = %.1f' % (a, b, min(r[0] for r in rows), max(r[0] for r in rows), nine))
