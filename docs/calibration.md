# Estimating the speed

*[Version française](calibration.fr.md)*

Vitabench does not imitate the speed of the console. Without a `[time]` section, the report says "no estimate", and that is the right answer for a new port.

An estimate is possible if you have your own console measurements. If the bench makes the same calls as the console, which you should check first, a formula fitted on the console can be applied to the counts of the bench.

1. Make the port write, about every 5 seconds, a count (draws per frame, for example) and the time of its render thread, in milliseconds.
2. Play on the console in **many different places**, light and heavy ones. Leave out loading times, and moments at the 60 frames/s ceiling: the thread waits for the screen, its time says nothing.
3. Write one line per measure in a file, `count,milliseconds,place`. Measures from one place, or from the same minute, must carry the same place name.
4. Run `python tools/fit_time.py measures.csv`. It fits `time = fixed + per_unit x count`, checks it on places left out of the fit, and prints the `[time]` section.
5. Paste it into the profile, and give `count` the name of the measure, or `state.draws` for the layer's own count.

If the error is large, do not use the formula.

## What it is worth

It was tried on one port only. On places left out of the fit, the error was 7 % nine times out of ten, and 18.5 % at worst.

- **It holds for one program, one version and one clock speed.** Another program's formula is worth nothing.
- **It does not see an optimisation of the code**: same count, same estimate. Counting processor instructions was tried as well, and failed: gains that were equal on the console were predicted twenty times apart.
- Outside the measured range, the report says so and gives no figure.
