# Vitabench

*[Version française](README.fr.md)*

**Test a PS Vita homebrew or port on a Windows PC, with the memory limits of the real console, before copying it to the Vita.**

[Download](../../releases) · [Tutorial](#tutorial) · [What it adds to Vita3K](#what-it-adds-to-vita3k) · [What it cannot tell](#what-it-cannot-tell)

![Vitabench during a run: memory gauges, events and picture of the program](docs/images/app-en.png)

You drop a finished `.vpk` on the window and press Start. No source code needed. [Vita3K](https://vita3k.org) runs the program, and Vitabench slips in between the program and the system. It refuses what the console would refuse, then writes a report that says what went wrong and what to try.

It is for people who write homebrew or port games, and want fewer round trips to the console.

## What it adds to Vita3K

Vita3K is an emulator: its aim is to make programs run. Vitabench is a test bench: its aim is to find what would fail on the console. **It does not replace Vita3K, it needs it**, and does not modify it.

| | Vita3K alone | With Vitabench |
|---|---|---|
| More main memory than there is | accepted: the counter goes below zero and the program carries on | **refused**, with the name of the block, the amounts and the address of the caller |
| Video or contiguous memory full | refused | refused, **and explained in the report** |
| Wrong block size, thread priority or core, block freed twice | no report | **reported** |
| Free memory during the run | no report | a curve, second by second |
| Crash | lines in a log | the address in your program, ready for `addr2line` |
| Memory card | speed of the PC | slowed down, roughly as on a console |
| Graphics calls | no report | counted per frame |
| Two versions of your program | up to you | compared side by side |
| Values you measured on a console | up to you | compared with the run |
| Scripts | up to you | command line, exit codes, `result.json` |
| Finished "so-loader" ports | part of `kubridge` and `SceLibc` is missing | the missing part is provided |
| Speed of the processor and graphics chip | not imitated | **not imitated either** |

*Seen with Vita3K 0.2.1, build 4713. Other versions may differ.*

This is what a report looks like, here for the example that asks for 400 MB on purpose:

![Report: main memory refused, explanation, what to try, memory curve and pictures](docs/images/report-en.png)

## What it cannot tell

- **The speed on the console.** The frame rate you see is the PC's.
- Caches, heat, firmware behaviour, memory protections, sound, real touch and buttons.
- A full C heap (`malloc`), unless you [build with the layer](#build-with-the-layer).
- Memory card speed is rough: it was measured on one card of one console.

"No limit reached" is not a proof. **Always finish with a test on a console.** Vita3K also has its own picture faults: check a doubtful picture on a console before changing the program. It may also crash while a program closes normally: the report mentions it apart, and does not blame the program.

## Tutorial

### 1. Get the two programs

You need Windows 10 or 11, 64 bits.

- Download [Vita3K](https://github.com/Vita3K/Vita3K) and unzip it. Vitabench was checked with **version 0.2.1, build 4713 (187b09ede)**.
- Download `vitabench.zip` from [Releases](../../releases) and unzip it in a folder of its own.

The programs are not signed, so Windows may show a warning. You can also [build them yourself](#build-vitabench).

### 2. First start

Start `Vitabench.exe`. The setup window looks for Vita3K and checks its settings. It offers:

- **a copy for tests** (recommended): it goes in the `vita3k` folder of Vitabench, and yours stays as it is;
- or to correct the Vita3K you have. The old settings are kept beside the new ones.

### 3. Try the example

1. Choose `hello-bench` in the first list, and `greedy` in the second.
2. Press **Start**. The program asks for 400 MB, which no Vita can give.
3. After about ten seconds, press **Stop**, then **Full report**.

You should see the report shown above: memory refused, with the reason and what to try.

### 4. Test your own program

1. Drop your `.vpk` on the window.
2. If it needs data files, put them in the emulated memory card first, as you would on the console: `ux0` is under `portable\fs` in the `vita3k` folder.
3. Press **Start**, use the program, then press **Stop**.

Vita3K opens its own window, which may stay black: the pictures are read from the program's video memory.

No Sony file comes with Vitabench, and most programs need none. Those that compile shaders while running, as many vitaGL ports do, need `libshacccg.suprx` from your own console, in `ur0\data` of Vita3K's folders.

### 5. Read the report, correct, compare

- **What to look at** lists every limit reached, with an explanation and something to try.
- Correct your program, run it again, then press **Compare...** to see what is gone and what is new.
- When nothing is left, copy the program to the console for the real test.

Each run leaves a folder in `reports`: `report.html`, `report.txt`, `result.json` for scripts, the pictures and the logs. To show a result to someone, send `report.txt` or `result.json`: `vita3k.log` contains the folder names of your PC, and `game.log` whatever your program writes.

## Command line
```powershell
.\vitabench-cli.exe my-port.vpk --seconds 60
```

```powershell
.\vitabench-cli.exe hello-bench --run greedy --seconds 15
```

```powershell
.\vitabench-cli.exe --compare
```

The last one sets the last two runs side by side: problems gone, problems new, and every number. `--help` lists the rest.

### Exit codes

| Code | Meaning |
|---|---|
| 0 | no limit reached |
| 1 | a limit was exceeded |
| 2 | setup problem: missing file, wrong option |
| 3 | the program crashed or stopped itself |
| 4 | Vitabench could not get in, or the expected step was not reached |
| 5 | differs from the console values of the profile |

## Get closer to the console: a profile

**Make a profile** writes a small text file for your program: where its log is, which lines prove that it got somewhere, what to compare. See [Profiles](docs/profiles.md).

One number matters more than the others: `main_kb`, the main memory free when the program starts **on a console**. Without it, the limit is Vita3K's own figure. On the one port where both were read, Vita3K gave about 8 MB too much.

## Build with the layer

Not needed, except to see a full C heap. The linker puts the same checks inside the program. No source file changes (CMake 3.19 or later):

```sh
cmake -S my-port -B build-bench -DCMAKE_PROJECT_INCLUDE=/path/to/vitabench/layer/vitabench.cmake -DVITABENCH_TARGET=my_program
cmake --build build-bench
```

`my_program` is the name given to `add_executable`. The top of [vitabench.cmake](layer/vitabench.cmake) shows how to do the same from a `CMakeLists.txt`. **Never copy such a build to a console.** Vitabench recognises it, and does not check it twice.

## Build Vitabench

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The two programs need nothing: the compiler comes with Windows. The plugin and the example need [VitaSDK](https://vitasdk.org) and CMake. `-Release` also makes `vitabench.zip`.

## How it works

Vita3K 0.2.1 loads the plugins listed in `tai/config.txt`, as a modified console does. For the time of a run, Vitabench writes a list that holds its plugin alone; your list, if any, is put aside and comes back afterwards. The plugin redirects the system calls of the program, and only those, to its checks. For "so-loader" ports it also provides what Vita3K lacks from `kubridge` and from the file functions of `SceLibc`.

## How far it was checked

On one PC (Windows 10, NVIDIA GTX 1070), with one console for the comparison:

- the example, with its 400 MB refused, its crash found, and the self-test;
- 12 samples of VitaSDK, one of them in C++, as finished `.vpk`. 11 run. `json` crashes: Vita3K does not provide the library it uses, and the report says so;
- the `rotating_cube` sample of vitaGL;
- a port of an Android game (so-loader, vitaGL), as a finished `.vpk`: same number of graphics calls per frame as the console in all 8 families counted, and free main memory within 2 MB at 4 moments, once the starting figure was adjusted inside its rounding.

Not checked: programs made with SDL or vita2d, programs with several modules, other graphics cards, other Vita3K versions, Windows 11.

## Going further

- [Profiles](docs/profiles.md), and [an example with every line](docs/example-profile.ini).
- [Estimating the speed](docs/calibration.md): possible, with your own console measurements.

## Licence

MIT, see [LICENSE](LICENSE). Vita3K (GPL v2) is started as a separate program; none of its code is here. Neither is any code from vitaGL, kubridge, taiHEN, the so-loader projects or Sony. Vitabench is not affiliated with Sony, Vita3K or any game publisher. Use it with programs and game files that are yours.
