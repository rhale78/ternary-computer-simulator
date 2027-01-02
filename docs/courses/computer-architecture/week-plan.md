# Week plan: computer architecture

**Kind:** Week plan
**Level:** College.
**Time:** 14 weeks, one lecture of 90 minutes and one lab of 60 to 90 minutes in each

Slides are in [slides](slides/), lab sheets in [labs](labs/). "Read" names the chapters of the book to read before the lecture; they are not repeated in the slides.

| Week | Topic | Read | Do |
|---|---|---|---|
| 1 | Measuring a computer: the iron law, Amdahl, the first run | [Part 6, chapter 7](../../book/6-deep/07-pipeline-performance-model.md), first two sections | [Lesson 1](slides/01-measuring-a-computer.md), [Lab 1](labs/01-first-measurements.md) |
| 2 | The instruction set: registers, forms, flags | [Instruction set](../../hardware/instruction-set.md), [the contract](../../spec/01-isa.md) | [Lesson 2](slides/02-the-instruction-set.md), [Lab 2](labs/02-encode-and-decode.md), [Quiz 1](quizzes/quiz-1.md) |
| 3 | Memory, control flow, the stack, compiled code | [Part 4, chapter 8](../../book/4-machine/08-instructions-compute.md), [Part 4, chapter 9](../../book/4-machine/09-instructions-flow-memory-ports.md) | [Lesson 3](slides/03-memory-flow-and-compiled-code.md), [Lab 3](labs/03-flow-and-compiled-code.md) |
| 4 | Datapath and control: one at a time against a pipeline | [Part 4, chapter 5](../../book/4-machine/05-registers-and-alu.md), [Part 4, chapter 6](../../book/4-machine/06-the-t18-step-by-step.md), [Datapath](../../hardware/datapath.md) | [Lesson 4](slides/04-datapath-and-control.md), [Lab 4](labs/04-one-at-a-time.md), [Quiz 2](quizzes/quiz-2.md) |
| 5 | The pipeline, switch by switch | [Part 4, chapter 7](../../book/4-machine/07-hazards-caches-guard-traps.md), the section "The CFG switches" | [Lesson 5](slides/05-the-pipeline.md), [Lab 5](labs/05-switch-by-switch.md) |
| 6 | Hazards and forwarding | [Part 4, chapter 7](../../book/4-machine/07-hazards-caches-guard-traps.md), "Data hazards and forwarding" | [Lesson 6](slides/06-hazards-and-forwarding.md), [Lab 6](labs/06-hazards.md), [Quiz 3](quizzes/quiz-3.md) |
| 7 | Control hazards and branch prediction | [Processor](../../hardware/processor.md), "Branch prediction" | [Lesson 7](slides/07-branch-prediction.md), [Lab 7](labs/07-branch-prediction.md) |
| 8 | Review and a method for performance questions; **midterm exam** | Summaries of lessons 1 to 7 | [Lesson 8](slides/08-review-and-method.md), [Lab 8](labs/08-performance-detective.md), [Midterm](exams/midterm.md); the project is announced |
| 9 | Caches | [Part 6, chapter 8](../../book/6-deep/08-cache-model.md) | [Lesson 9](slides/09-caches.md), [Lab 9](labs/09-caches.md), [Quiz 4](quizzes/quiz-4.md) |
| 10 | The bus, ports and DMA | [Part 4, chapter 11](../../book/4-machine/11-bus-interrupts-dma.md), [Block mover](../../hardware/block-mover.md) | [Lesson 10](slides/10-bus-and-dma.md), [Lab 10](labs/10-bus-and-dma.md) |
| 11 | Interrupts, traps and I/O | [Part 4, chapter 7](../../book/4-machine/07-hazards-caches-guard-traps.md), "Traps and interrupts" | [Lesson 11](slides/11-interrupts-and-traps.md), [Lab 11](labs/11-interrupts.md), [Quiz 5](quizzes/quiz-5.md) |
| 12 | Protection and virtual memory | [Virtual memory](../../hardware/virtual-memory.md) | [Lesson 12](slides/12-virtual-memory.md), [Lab 12](labs/12-the-page-guard.md) |
| 13 | Floating point and counters | [Part 6, chapter 6](../../book/6-deep/06-floating-point.md), [Pins and counters](../../hardware/pins-and-counters.md) | [Lesson 13](slides/13-floating-point-and-counters.md), [Lab 13](labs/13-floats-and-counters.md), [Quiz 6](quizzes/quiz-6.md) |
| 14 | Security of the guard, the T18 next to real processors, review; project demo | [Part 6, chapter 9](../../book/6-deep/09-memory-guard-security.md) | [Lesson 14](slides/14-security-and-real-processors.md), [Lab 14](labs/14-attempts-and-leaks.md), [Final](exams/final.md) after the week |

## Notes for the teacher

- **An extra lab.** [One sum, two worlds](labs/15-two-worlds.md) puts binary and ternary circuits side by side: the same product and quotient in 18 trits and in 32 bits. It fits anywhere after week 10.
- **Another one.** [81 pages in memory cells](labs/16-81-pages.md) compares two page guards: traps, transistors, whole programs. It fits after week 12. The large guard is an option of the processor and off everywhere else in this course.
- **Week 8 is the midterm.** The review lesson is short; the midterm takes the second hour.
- **The project** is announced in week 8, topics are agreed in week 9, and the demos are in week 14. Plan 12 to 20 hours per student or pair.
- **Where to cut.** If a week is lost, skip lesson 13 (floating point) and the second half of lesson 10 (the overlap measurement); the quiz of week 13 then covers the guard only.
- **The programs.** All programs are in the [code folder](code/). The slides quote the output of each; run them before the lecture to be safe (each takes under a second, except `FLOATS /T`, which takes about half a minute).
