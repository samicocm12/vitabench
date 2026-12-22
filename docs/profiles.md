# Profiles

*[Version française](profiles.fr.md)*

A profile is a text file in `profiles`. A program can be tested without one: the profile adds what only you know. **Make a profile** in the window, or `--new-profile NAME PROGRAM`, writes a first one. [hello-bench.ini](../profiles/hello-bench.ini) is a short example that works; [example-profile.ini](example-profile.ini) shows every line, with invented numbers. Lines starting with `#` are comments. Patterns are .NET regular expressions, applied to each line of the program's log.

`${name}` is replaced by the value given under `[variables]` in your `settings.ini`: a profile can be shared without showing your folders. Files on the PC may also be relative to the profile. Files of the emulated card must be under `ux0:data/`; anything else is refused.

| Section | Content |
|---|---|
| `[game]` | `name`; `vpk`: the program, or a build folder, whose most recent `.vpk` is taken; `log`: the program's own log on the card (without it, Vita3K's output is read); `must_reach`: a step, or exit code 4; `pictures`: seconds between two pictures, 0 for none |
| `[need]` | files that must already be on the card, one per line |
| `[clean]` | files removed before each run |
| `[copy]` | `ux0:data/... = file on the PC` |
| `[write]` | `ux0:data/... = text`, for a program's switches |
| `[limits]` | `main_kb`: main memory free when `main()` starts, read on a console |
| `[card]` | `open_us`, `read_kbs`, `write_us`: cost of opening a file, reading speed, cost of a write. Default: 1500, 13800, 8000 |
| `[steps]` | `name = pattern`: time of the first line that matches |
| `[stops]` | `name = pattern`: the program gave up, exit code 3 |
| `[measures]` | `name = pattern` with one number between parentheses. The last one is kept, or the first with `first ` before the pattern |
| `[reference]` | `name = value` or `name = value +-margin`: value read **on a console** |
| `[journal]` | `name = pattern`: lines worth keeping in the report |
| `[crash]` | for so-loader ports: `module_base` (load address) and `symbols` (output of `arm-vita-eabi-nm -C`), to name the function |
| `[time]` | see [Estimating the speed](calibration.md) |

`[section@name]` adds to, or replaces, `[section]` when the run `name` is chosen.

## Read `main_kb` on a console

Write this in the program's log at the very start of `main`, and run the normal build on the Vita once:

```c
SceKernelFreeMemorySizeInfo m = { .size = sizeof(m) };
sceKernelGetFreeMemorySize(&m);
/* m.size_user / 1024 is main_kb */
```

## Reference values

They may name a measure of the profile, or a value of the layer: `start.main_kb`, `main_kb`, `cdram_kb`, `phycont_kb` (free memory), `heap_kb` (used, only when built with the layer), `threads`, `gpu_main_kb`, `gpu_cdram_kb` (free in vitaGL's pools), and per frame `scenes`, `draws`, `programs`, `textures`, `streams`, `uniforms`.

- Without `[reference]`, the report says "no comparison". Do not write a number that comes from the bench itself: it would prove nothing.
- Free main memory is shown in steps of 1024 KB, rounded down, on the console and here: give a margin of at least 1024. The same goes for `main_kb`: the real figure is up to 1023 KB higher than the one you read, and that alone can move later readings by one step. A multiple of 1024 is taken for such a reading, and the bench aims at the middle of its step; any other number is used as it is.
- Compare calls in a still scene, from the same saved game.
