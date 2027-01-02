# Courses

**Level:** College.

Seven university courses and one path for homeschooling, all made with the TernarySim machine. Each university course has a syllabus, a plan for every week, slides with notes for the speaker, lab sheets, quizzes, a final exam and a project with a rubric; the two long ones also have a midterm. The texts link to the book instead of repeating it.

## Which course for whom

| Course | Weeks | For | Level | Starts from |
|---|---|---|---|---|
| [Digital logic, from the voltage to the register](digital-logic/README.md) | 14 | a first course in digital logic or logic design | first or second year | nothing but algebra |
| [Computer architecture, with a ternary machine you can measure](computer-architecture/README.md) | 14 | a computer organisation or architecture course | second or third year | some programming and gates and registers |
| [Assembly language](assembly/README.md) | 8 | a course on assembly or systems programming | first or second year | one programming language |
| [Operating systems](operating-systems/README.md) | 10 | a first course on operating systems | second or third year | assembly up to traps; C is best |
| [Compilers](compilers/README.md) | 10 | a first course on compilers | second or third year | C, and assembly |
| [Networking](networking/README.md) | 8 | a first course on networks | second or third year | one programming language |
| [Making programs fast](optimization/README.md) | 8 | a course on performance, from the first measurement down to a chip | first to third year, beginners can start | some programming; a little assembly from week 4 |
| [Homeschool path](homeschool/README.md) | 48 units | children from 8 to 18 and the grown-up who teaches them, at home | school | no knowledge of computers |

They fit together: digital logic, then computer architecture, is the way down into the machine; assembly, then operating systems, compilers or networking, is the way up. Making programs fast goes through all levels once, with one example. The architecture course builds on the adder, ALU and register lessons of the logic course, and its week 4 repeats what it uses. Each course can also be taught alone if the students know what the last column says.

> This table is shared. A course that is added to the series adds one row here and keeps the same layout of folders: a `README.md` (the syllabus), `week-plan.md`, `slides/`, `labs/`, `quizzes/`, `exams/`, `project/` and, if the course has programs, `code/`.

## What a course folder holds

| Folder | Holds | In the public book? |
|---|---|---|
| `slides/` | one deck of 8 to 12 slides per week, with notes for the speaker, and the hidden answers of the ordinary exercises | yes |
| `labs/` | one worksheet per week, 30 to 180 minutes on the machine, with what to hand in | yes |
| `quizzes/` | four short quizzes, six in the courses of 14 weeks, written as exams with points | yes, **without answers** |
| `exams/` | a final exam; the courses of 14 weeks also a midterm | yes, **without answers** |
| `project/` | the task and the rubric | yes (the rubric samples are not) |
| `code/` | programs that the labs run (MIT) | yes |

## All pages

One row for each page, so that nobody has to guess a file name. A course that is added to the series adds its own table here, in the same form.

### Digital logic

| Page | Kind | Week |
|---|---|---|
| [Week plan: digital logic](digital-logic/week-plan.md) | Week plan | 1 to 14 |
| [Lesson 1: a wire, a voltage and a decision](digital-logic/slides/01-signals-and-levels.md) | Slides | 1 |
| [Lesson 2: numbers in two systems](digital-logic/slides/02-numbers-and-codes.md) | Slides | 2 |
| [Lesson 3: Boolean algebra](digital-logic/slides/03-boolean-algebra.md) | Slides | 3 |
| [Lesson 4: logic with three values](digital-logic/slides/04-three-valued-logic.md) | Slides | 4 |
| [Lesson 5: making a circuit small](digital-logic/slides/05-simplifying-logic.md) | Slides | 5 |
| [Lesson 6: from a table to transistors](digital-logic/slides/06-gates-from-transistors.md) | Slides | 6 |
| [Lesson 7: decoders, selectors, comparators and the half adder](digital-logic/slides/07-decoders-selectors-adders.md) | Slides | 7 |
| [Lesson 8: review, and a way to design](digital-logic/slides/08-review-and-design-routine.md) | Slides | 8 |
| [Lesson 9: adders, subtraction and the arithmetic unit](digital-logic/slides/09-adders-and-the-alu.md) | Slides | 9 |
| [Lesson 10: latches and flip-flops](digital-logic/slides/10-latches-and-flip-flops.md) | Slides | 10 |
| [Lesson 11: registers, counters and shift registers](digital-logic/slides/11-registers-counters-shifters.md) | Slides | 11 |
| [Lesson 12: state machines](digital-logic/slides/12-state-machines.md) | Slides | 12 |
| [Lesson 13: timing, or how fast can the clock go](digital-logic/slides/13-timing.md) | Slides | 13 |
| [Lesson 14: describing circuits, Verilog, and review](digital-logic/slides/14-describing-circuits-and-review.md) | Slides | 14 |
| [Lab 1: three levels in the Lab](digital-logic/labs/01-three-levels-in-the-lab.md) | Lab | 1 |
| [Lab 2: numbers on the machine](digital-logic/labs/02-numbers-on-the-machine.md) | Lab | 2 |
| [Lab 3: exclusive or from NAND](digital-logic/labs/03-xor-from-nand.md) | Lab | 3 |
| [Lab 4: three-valued logic in the Lab](digital-logic/labs/04-three-valued-lab.md) | Lab | 4 |
| [Lab 5: small circuits](digital-logic/labs/05-small-circuits.md) | Lab | 5 |
| [Lab 6: look inside the gates](digital-logic/labs/06-look-inside.md) | Lab | 6 |
| [Lab 7: small blocks](digital-logic/labs/07-small-blocks.md) | Lab | 7 |
| [Lab 8: find the fault, and two quick designs](digital-logic/labs/08-find-the-fault.md) | Lab | 8 |
| [Lab 9: adders in the Lab, and their timing](digital-logic/labs/09-adders-in-the-lab.md) | Lab | 9 |
| [Lab 10: a latch you build yourself](digital-logic/labs/10-latches-in-the-lab.md) | Lab | 10 |
| [Lab 11: registers, counters and shift registers](digital-logic/labs/11-registers-and-counters.md) | Lab | 11 |
| [Lab 12: a traffic light](digital-logic/labs/12-traffic-light.md) | Lab | 12 |
| [Lab 13: the critical path and the fan-out](digital-logic/labs/13-critical-path.md) | Lab | 13 |
| [Lab 14: from C# to Verilog](digital-logic/labs/14-from-c-sharp-to-verilog.md) | Lab | 14 |
| [Quiz 1: levels and numbers](digital-logic/quizzes/quiz-1.md) | Quiz (exam, no answers) | 2 |
| [Quiz 2: Boolean and three-valued logic](digital-logic/quizzes/quiz-2.md) | Quiz (exam, no answers) | 4 |
| [Quiz 3: small circuits and transistors](digital-logic/quizzes/quiz-3.md) | Quiz (exam, no answers) | 6 |
| [Quiz 4: blocks and adders](digital-logic/quizzes/quiz-4.md) | Quiz (exam, no answers) | 9 |
| [Quiz 5: memory and registers](digital-logic/quizzes/quiz-5.md) | Quiz (exam, no answers) | 11 |
| [Quiz 6: state machines and timing](digital-logic/quizzes/quiz-6.md) | Quiz (exam, no answers) | 13 |
| [Midterm exam: digital logic](digital-logic/exams/midterm.md) | Midterm (no answers) | 8 |
| [Final exam: digital logic](digital-logic/exams/final.md) | Final exam (no answers) | after 14 |
| [Project: one circuit, in both worlds](digital-logic/project/project.md) | Project | 8 to 14 |
| [Rubric: the project](digital-logic/project/rubric.md) | Rubric | 14 |

### Computer architecture

| Page | Kind | Week |
|---|---|---|
| [Week plan: computer architecture](computer-architecture/week-plan.md) | Week plan | 1 to 14 |
| [Lesson 1: how to measure a computer](computer-architecture/slides/01-measuring-a-computer.md) | Slides | 1 |
| [Lesson 2: the instruction set](computer-architecture/slides/02-the-instruction-set.md) | Slides | 2 |
| [Lesson 3: memory, control flow and compiled code](computer-architecture/slides/03-memory-flow-and-compiled-code.md) | Slides | 3 |
| [Lesson 4: datapath and control](computer-architecture/slides/04-datapath-and-control.md) | Slides | 4 |
| [Lesson 5: the pipeline, switch by switch](computer-architecture/slides/05-the-pipeline.md) | Slides | 5 |
| [Lesson 6: hazards and forwarding](computer-architecture/slides/06-hazards-and-forwarding.md) | Slides | 6 |
| [Lesson 7: control hazards and branch prediction](computer-architecture/slides/07-branch-prediction.md) | Slides | 7 |
| [Lesson 8: review, and a method for performance questions](computer-architecture/slides/08-review-and-method.md) | Slides | 8 |
| [Lesson 9: caches](computer-architecture/slides/09-caches.md) | Slides | 9 |
| [Lesson 10: the bus, ports and DMA](computer-architecture/slides/10-bus-and-dma.md) | Slides | 10 |
| [Lesson 11: interrupts, traps and I/O](computer-architecture/slides/11-interrupts-and-traps.md) | Slides | 11 |
| [Lesson 12: protection and virtual memory](computer-architecture/slides/12-virtual-memory.md) | Slides | 12 |
| [Lesson 13: floating point and measuring with counters](computer-architecture/slides/13-floating-point-and-counters.md) | Slides | 13 |
| [Lesson 14: what the guard promises, and how the T18 compares](computer-architecture/slides/14-security-and-real-processors.md) | Slides | 14 |
| [Lab 1: first measurements](computer-architecture/labs/01-first-measurements.md) | Lab | 1 |
| [Lab 2: encode and decode](computer-architecture/labs/02-encode-and-decode.md) | Lab | 2 |
| [Lab 3: flow, the stack and compiled code](computer-architecture/labs/03-flow-and-compiled-code.md) | Lab | 3 |
| [Lab 4: one at a time, then overlapped](computer-architecture/labs/04-one-at-a-time.md) | Lab | 4 |
| [Lab 5: switch by switch](computer-architecture/labs/05-switch-by-switch.md) | Lab | 5 |
| [Lab 6: hazards](computer-architecture/labs/06-hazards.md) | Lab | 6 |
| [Lab 7: branch prediction](computer-architecture/labs/07-branch-prediction.md) | Lab | 7 |
| [Lab 8: performance detective](computer-architecture/labs/08-performance-detective.md) | Lab | 8 |
| [Lab 9: caches](computer-architecture/labs/09-caches.md) | Lab | 9 |
| [Lab 10: the bus and the block mover](computer-architecture/labs/10-bus-and-dma.md) | Lab | 10 |
| [Lab 11: traps and interrupts](computer-architecture/labs/11-interrupts.md) | Lab | 11 |
| [Lab 12: the page guard](computer-architecture/labs/12-the-page-guard.md) | Lab | 12 |
| [Lab 13: floats, and time with counters](computer-architecture/labs/13-floats-and-counters.md) | Lab | 13 |
| [Lab 14: attempts and leaks](computer-architecture/labs/14-attempts-and-leaks.md) | Lab | 14 |
| [Extra lab: one sum, two worlds](computer-architecture/labs/15-two-worlds.md) | Lab | after 10 |
| [Extra lab: 81 pages in memory cells](computer-architecture/labs/16-81-pages.md) | Lab | after 12 |
| [Quiz 1: measuring and the instruction set](computer-architecture/quizzes/quiz-1.md) | Quiz (exam, no answers) | 2 |
| [Quiz 2: control flow, compiled code and the datapath](computer-architecture/quizzes/quiz-2.md) | Quiz (exam, no answers) | 4 |
| [Quiz 3: the switches and hazards](computer-architecture/quizzes/quiz-3.md) | Quiz (exam, no answers) | 6 |
| [Quiz 4: prediction and caches](computer-architecture/quizzes/quiz-4.md) | Quiz (exam, no answers) | 9 |
| [Quiz 5: bus, DMA and interrupts](computer-architecture/quizzes/quiz-5.md) | Quiz (exam, no answers) | 11 |
| [Quiz 6: the page guard, floats and counters](computer-architecture/quizzes/quiz-6.md) | Quiz (exam, no answers) | 13 |
| [Midterm exam: computer architecture](computer-architecture/exams/midterm.md) | Midterm (no answers) | 8 |
| [Final exam: computer architecture](computer-architecture/exams/final.md) | Final exam (no answers) | after 14 |
| [Project: measure it, explain it, improve it](computer-architecture/project/project.md) | Project | 8 to 14 |
| [Rubric: the project](computer-architecture/project/rubric.md) | Rubric | 14 |

### Assembly language

| Page | Kind | Week |
|---|---|---|
| [Week plan: assembly](assembly/week-plan.md) | Week plan | 1 to 8 |
| [Week 1: The first instructions](assembly/slides/01-first-instructions.md) | Slides | 1 |
| [Week 2: Choosing and looping](assembly/slides/02-choosing-and-looping.md) | Slides | 2 |
| [Week 3: Memory and text](assembly/slides/03-memory-and-text.md) | Slides | 3 |
| [Week 4: The stack and calls](assembly/slides/04-the-stack-and-calls.md) | Slides | 4 |
| [Week 5: Arithmetic and what it costs](assembly/slides/05-arithmetic-and-its-cost.md) | Slides | 5 |
| [Week 6: Talking to the operating system](assembly/slides/06-talking-to-the-system.md) | Slides | 6 |
| [Week 7: Traps and interrupts](assembly/slides/07-traps-and-interrupts.md) | Slides | 7 |
| [Week 8: A program without an operating system](assembly/slides/08-no-operating-system.md) | Slides | 8 |
| [Lab 1: your first programs](assembly/labs/01-first-instructions.md) | Lab | 1 |
| [Lab 2: decisions](assembly/labs/02-choosing-and-looping.md) | Lab | 2 |
| [Lab 3: tables and letters](assembly/labs/03-memory-and-text.md) | Lab | 3 |
| [Lab 4: follow the stack](assembly/labs/04-the-stack-and-calls.md) | Lab | 4 |
| [Lab 5: what does it cost?](assembly/labs/05-arithmetic-and-its-cost.md) | Lab | 5 |
| [Lab 6: a guest on TernDOS](assembly/labs/06-talking-to-the-system.md) | Lab | 6 |
| [Lab 7: your own handlers](assembly/labs/07-traps-and-interrupts.md) | Lab | 7 |
| [Lab 8: the first program of the machine](assembly/labs/08-no-operating-system.md) | Lab | 8 |
| [Quiz 1: weeks 1 and 2](assembly/quizzes/quiz-1.md) | Quiz (no answers) | 2 |
| [Quiz 2: weeks 3 and 4](assembly/quizzes/quiz-2.md) | Quiz (no answers) | 4 |
| [Quiz 3: weeks 5 and 6](assembly/quizzes/quiz-3.md) | Quiz (no answers) | 6 |
| [Quiz 4: week 7, traps and interrupts](assembly/quizzes/quiz-4.md) | Quiz (no answers) | 7 |
| [Final exam: assembly](assembly/exams/final-exam.md) | Final exam (no answers) | after 8 |
| [Project: a program that owns the machine](assembly/project/project.md) | Project | 8 |
| [Rubric: the assembly project](assembly/project/rubric.md) | Rubric | 8 |

### Operating systems

| Page | Kind | Week |
|---|---|---|
| [Week plan: operating systems](operating-systems/week-plan.md) | Week plan | 1 to 10 |
| [Week 1: From power-on to the prompt](operating-systems/slides/01-from-power-on-to-the-prompt.md) | Slides | 1 |
| [Week 2: Processes](operating-systems/slides/02-processes.md) | Slides | 2 |
| [Week 3: Scheduling](operating-systems/slides/03-scheduling.md) | Slides | 3 |
| [Week 4: Traps and system calls](operating-systems/slides/04-traps-and-system-calls.md) | Slides | 4 |
| [Week 5: Memory and protection](operating-systems/slides/05-memory-and-protection.md) | Slides | 5 |
| [Week 6: Virtual memory](operating-systems/slides/06-virtual-memory.md) | Slides | 6 |
| [Week 7: Threads and locks](operating-systems/slides/07-threads-and-locks.md) | Slides | 7 |
| [Week 8: Files and crash safety](operating-systems/slides/08-files-and-crash-safety.md) | Slides | 8 |
| [Week 9: Devices, drivers and DMA](operating-systems/slides/09-devices-and-dma.md) | Slides | 9 |
| [Week 10: Changing the kernel](operating-systems/slides/10-changing-the-kernel.md) | Slides | 10 |
| [Lab 1: From power-on to the prompt](operating-systems/labs/01-from-power-on-to-the-prompt.md) | Lab | 1 |
| [Lab 2: Processes](operating-systems/labs/02-processes.md) | Lab | 2 |
| [Lab 3: Scheduling](operating-systems/labs/03-scheduling.md) | Lab | 3 |
| [Lab 4: Traps and system calls](operating-systems/labs/04-traps-and-system-calls.md) | Lab | 4 |
| [Lab 5: Memory and protection](operating-systems/labs/05-memory-and-protection.md) | Lab | 5 |
| [Lab 6: Virtual memory](operating-systems/labs/06-virtual-memory.md) | Lab | 6 |
| [Lab 7: Threads and locks](operating-systems/labs/07-threads-and-locks.md) | Lab | 7 |
| [Lab 8: Files and crash safety](operating-systems/labs/08-files-and-crash-safety.md) | Lab | 8 |
| [Lab 9: Devices, drivers and DMA](operating-systems/labs/09-devices-and-dma.md) | Lab | 9 |
| [Lab 10: Changing the kernel](operating-systems/labs/10-changing-the-kernel.md) | Lab | 10 |
| [Quiz 1: weeks 1 to 3](operating-systems/quizzes/quiz-1.md) | Quiz (no answers) | 3 |
| [Quiz 2: weeks 4 to 6](operating-systems/quizzes/quiz-2.md) | Quiz (no answers) | 6 |
| [Quiz 3: weeks 7 and 8](operating-systems/quizzes/quiz-3.md) | Quiz (no answers) | 8 |
| [Quiz 4: weeks 9 and 10](operating-systems/quizzes/quiz-4.md) | Quiz (no answers) | 10 |
| [Final exam: operating systems](operating-systems/exams/final-exam.md) | Final exam (no answers) | after 10 |
| [Project: change the kernel and show it](operating-systems/project/project.md) | Project | 8 |
| [Rubric: the operating-systems project](operating-systems/project/rubric.md) | Rubric | 8 |

### Compilers

| Page | Kind | Week |
|---|---|---|
| [Week plan: compilers](compilers/week-plan.md) | Week plan | 1 to 10 |
| [Week 1: What a compiler does](compilers/slides/01-what-a-compiler-does.md) | Slides | 1 |
| [Week 2: The scanner](compilers/slides/02-the-scanner.md) | Slides | 2 |
| [Week 3: The parser](compilers/slides/03-the-parser.md) | Slides | 3 |
| [Week 4: Names and kinds](compilers/slides/04-names-and-kinds.md) | Slides | 4 |
| [Week 5: Code through the stack](compilers/slides/05-code-through-the-stack.md) | Slides | 5 |
| [Week 6: Registers](compilers/slides/06-registers.md) | Slides | 6 |
| [Week 7: Decisions and loops](compilers/slides/07-decisions-and-loops.md) | Slides | 7 |
| [Week 8: Making the code faster](compilers/slides/08-making-code-faster.md) | Slides | 8 |
| [Week 9: Checks at run time](compilers/slides/09-checks-at-run-time.md) | Slides | 9 |
| [Week 10: The real compilers](compilers/slides/10-the-real-compilers.md) | Slides | 10 |
| [Lab 1: What a compiler does](compilers/labs/01-what-a-compiler-does.md) | Lab | 1 |
| [Lab 2: The scanner](compilers/labs/02-the-scanner.md) | Lab | 2 |
| [Lab 3: The parser](compilers/labs/03-the-parser.md) | Lab | 3 |
| [Lab 4: Names and kinds](compilers/labs/04-names-and-kinds.md) | Lab | 4 |
| [Lab 5: Code through the stack](compilers/labs/05-code-through-the-stack.md) | Lab | 5 |
| [Lab 6: Registers](compilers/labs/06-registers.md) | Lab | 6 |
| [Lab 7: Decisions and loops](compilers/labs/07-decisions-and-loops.md) | Lab | 7 |
| [Lab 8: Making the code faster](compilers/labs/08-making-code-faster.md) | Lab | 8 |
| [Lab 9: Checks at run time](compilers/labs/09-checks-at-run-time.md) | Lab | 9 |
| [Lab 10: The real compilers](compilers/labs/10-the-real-compilers.md) | Lab | 10 |
| [Quiz 1: weeks 1 to 3](compilers/quizzes/quiz-1.md) | Quiz (no answers) | 3 |
| [Quiz 2: weeks 4 to 6](compilers/quizzes/quiz-2.md) | Quiz (no answers) | 6 |
| [Quiz 3: weeks 7 and 8](compilers/quizzes/quiz-3.md) | Quiz (no answers) | 8 |
| [Quiz 4: weeks 9 and 10](compilers/quizzes/quiz-4.md) | Quiz (no answers) | 10 |
| [Final exam: compilers](compilers/exams/final-exam.md) | Final exam (no answers) | after 10 |
| [Project: add something to Mini](compilers/project/project.md) | Project | 7 |
| [Rubric: the compilers project](compilers/project/rubric.md) | Rubric | 7 |

### Networking

| Page | Kind | Week |
|---|---|---|
| [Week plan: networking](networking/week-plan.md) | Week plan | 1 to 8 |
| [Week 1: Two computers and a wire](networking/slides/01-two-computers-and-a-wire.md) | Slides | 1 |
| [Week 2: Frames and datagrams](networking/slides/02-frames-and-datagrams.md) | Slides | 2 |
| [Week 3: Addresses and IP](networking/slides/03-addresses-and-ip.md) | Slides | 3 |
| [Week 4: UDP, ICMP and names](networking/slides/04-udp-icmp-and-names.md) | Slides | 4 |
| [Week 5: TCP, a telephone call](networking/slides/05-tcp-a-call.md) | Slides | 5 |
| [Week 6: Sockets, a server of your own](networking/slides/06-sockets-a-server-of-your-own.md) | Slides | 6 |
| [Week 7: HTTP, the web by hand](networking/slides/07-http-the-web-by-hand.md) | Slides | 7 |
| [Week 8: Clear text and strangers](networking/slides/08-clear-text-and-strangers.md) | Slides | 8 |
| [Lab 1: Two computers and a wire](networking/labs/01-two-computers-and-a-wire.md) | Lab | 1 |
| [Lab 2: Frames and datagrams](networking/labs/02-frames-and-datagrams.md) | Lab | 2 |
| [Lab 3: Addresses and IP](networking/labs/03-addresses-and-ip.md) | Lab | 3 |
| [Lab 4: UDP, ICMP and names](networking/labs/04-udp-icmp-and-names.md) | Lab | 4 |
| [Lab 5: TCP, a telephone call](networking/labs/05-tcp-a-call.md) | Lab | 5 |
| [Lab 6: A server of your own](networking/labs/06-a-server-of-your-own.md) | Lab | 6 |
| [Lab 7: HTTP, the web by hand](networking/labs/07-http-the-web-by-hand.md) | Lab | 7 |
| [Lab 8: Clear text and strangers](networking/labs/08-clear-text-and-strangers.md) | Lab | 8 |
| [Quiz 1: weeks 1 and 2](networking/quizzes/quiz-1.md) | Quiz (no answers) | 2 |
| [Quiz 2: weeks 3 and 4](networking/quizzes/quiz-2.md) | Quiz (no answers) | 4 |
| [Quiz 3: weeks 5 and 6](networking/quizzes/quiz-3.md) | Quiz (no answers) | 6 |
| [Quiz 4: weeks 7 and 8](networking/quizzes/quiz-4.md) | Quiz (no answers) | 8 |
| [Final exam: networking](networking/exams/final-exam.md) | Final exam (no answers) | after 8 |
| [Project: a protocol of your own](networking/project/project.md) | Project | 5 |
| [Rubric: the networking project](networking/project/rubric.md) | Rubric | 5 |

### Making programs fast

| Page | Kind | Week |
|---|---|---|
| [Week plan: making programs fast](optimization/week-plan.md) | Week plan | 1 to 8 |
| [Week 1: Measure first](optimization/slides/01-measure-first.md) | Slides | 1 |
| [Week 2: The way to do it first](optimization/slides/02-the-way-to-do-it.md) | Slides | 2 |
| [Week 3: The form of the data](optimization/slides/03-the-form-of-the-data.md) | Slides | 3 |
| [Week 4: What the compiler does for you](optimization/slides/04-what-the-compiler-does.md) | Slides | 4 |
| [Week 5: The way costs more than the work](optimization/slides/05-the-way-costs-more.md) | Slides | 5 |
| [Week 6: Memory and caches](optimization/slides/06-memory-and-caches.md) | Slides | 6 |
| [Week 7: Down to assembly, and when](optimization/slides/07-down-to-assembly.md) | Slides | 7 |
| [Week 8: Down to the gates, and when not](optimization/slides/08-down-to-the-gates.md) | Slides | 8 |
| [Lab 1: Measure first](optimization/labs/01-measure-first.md) | Lab | 1 |
| [Lab 2: The way to do it first](optimization/labs/02-the-way-to-do-it.md) | Lab | 2 |
| [Lab 3: The form of the data](optimization/labs/03-the-form-of-the-data.md) | Lab | 3 |
| [Lab 4: What the compiler does for you](optimization/labs/04-what-the-compiler-does.md) | Lab | 4 |
| [Lab 5: The way costs more than the work](optimization/labs/05-the-way-costs-more.md) | Lab | 5 |
| [Lab 6: Memory and caches](optimization/labs/06-memory-and-caches.md) | Lab | 6 |
| [Lab 7: Down to assembly](optimization/labs/07-down-to-assembly.md) | Lab | 7 |
| [Lab 8: Down to the gates, and when not](optimization/labs/08-down-to-the-gates.md) | Lab | 8 |
| [Extra lab: more pages](optimization/labs/09-more-pages.md) | Lab | after 6 |
| [Quiz 1: weeks 1 and 2](optimization/quizzes/quiz-1.md) | Quiz (no answers) | 2 |
| [Quiz 2: weeks 3 to 5](optimization/quizzes/quiz-2.md) | Quiz (no answers) | 5 |
| [Quiz 3: weeks 6 and 7](optimization/quizzes/quiz-3.md) | Quiz (no answers) | 7 |
| [Final exam: making programs fast](optimization/exams/final-exam.md) | Final exam (no answers) | after 8 |
| [Project: make a slow program faster](optimization/project/project.md) | Project | 5 |
| [Rubric: the project](optimization/project/rubric.md) | Rubric | 5 |

### Homeschool path

The three-stage path for children and the grown-up who teaches them: see the [homeschool README](homeschool/README.md) for the plan. Every page, by stage:

#### Stage: discover

| Page | Kind |
|---|---|
| [Worksheet 1: Weigh the apples](homeschool/discover/01-three-places-worksheet.md) | Worksheet |
| [Unit 1: Three places for a weight](homeschool/discover/01-three-places.md) | Unit |
| [Worksheet 2: Read it, write it](homeschool/discover/02-reading-and-writing-worksheet.md) | Worksheet |
| [Unit 2: Reading and writing with three signs](homeschool/discover/02-reading-and-writing.md) | Unit |
| [Worksheet 3: The mirror](homeschool/discover/03-counting-and-the-mirror-worksheet.md) | Worksheet |
| [Unit 3: Counting, and the mirror that makes minus](homeschool/discover/03-counting-and-the-mirror.md) | Unit |
| [Test 1: Three places](homeschool/discover/04-review-1-test.md) | Exam |
| [Unit 4: Review of units 1 to 3](homeschool/discover/04-review-1.md) | Unit |
| [Worksheet 5: Adding](homeschool/discover/05-adding-worksheet.md) | Worksheet |
| [Unit 5: Adding on paper](homeschool/discover/05-adding.md) | Unit |
| [Worksheet 6: Yes, maybe, no](homeschool/discover/06-yes-maybe-no-worksheet.md) | Worksheet |
| [Unit 6: Yes, maybe, no](homeschool/discover/06-yes-maybe-no.md) | Unit |
| [Worksheet 7: Be the computer](homeschool/discover/07-be-the-computer-worksheet.md) | Worksheet |
| [Unit 7: Be the computer](homeschool/discover/07-be-the-computer.md) | Unit |
| [Test 2: Adding, answers and the paper machine](homeschool/discover/08-review-2-test.md) | Exam |
| [Unit 8: Review of units 5 to 7](homeschool/discover/08-review-2.md) | Unit |
| [Worksheet 9: Ask the machine](homeschool/discover/09-meet-the-machine-worksheet.md) | Worksheet |
| [Unit 9: Meet the machine](homeschool/discover/09-meet-the-machine.md) | Unit |
| [Worksheet 10: What does the program say?](homeschool/discover/10-first-program-worksheet.md) | Worksheet |
| [Unit 10: A first program in BASIC](homeschool/discover/10-first-program.md) | Unit |
| [Worksheet 11: Guess it](homeschool/discover/11-guessing-game-worksheet.md) | Worksheet |
| [Unit 11: A guessing game](homeschool/discover/11-guessing-game.md) | Unit |
| [Unit 12: Review of units 9 to 11, and the project](homeschool/discover/12-review-3-and-project.md) | Unit |
| [Test 3: The machine and the first program](homeschool/discover/12-review-3-test.md) | Exam |
| [Stage 1: Discover](homeschool/discover/README.md) | Unit |
| [Diploma: Discover](homeschool/discover/diploma.md) | Worksheet |
| [Rubric: My three-answer game](homeschool/discover/project-rubric.md) | Rubric |
| [Week plan: Discover in 36 weeks](homeschool/discover/week-plan.md) | Week plan |

#### Stage: build

| Page | Kind |
|---|---|
| [Worksheet 1: Levels and noise](homeschool/build/01-three-levels-worksheet.md) | Worksheet |
| [Unit 1: Three levels on a wire](homeschool/build/01-three-levels.md) | Unit |
| [Worksheet 2: Five gates](homeschool/build/02-gates-on-paper-worksheet.md) | Worksheet |
| [Unit 2: Gates on paper](homeschool/build/02-gates-on-paper.md) | Unit |
| [Worksheet 3: Half adders](homeschool/build/03-half-adder-worksheet.md) | Worksheet |
| [Unit 3: The half adder](homeschool/build/03-half-adder.md) | Unit |
| [Test 1: Levels, gates and the half adder](homeschool/build/04-review-1-test.md) | Exam |
| [Unit 4: Review of units 1 to 3](homeschool/build/04-review-1.md) | Unit |
| [Worksheet 5: Ripple](homeschool/build/05-full-adder-worksheet.md) | Worksheet |
| [Unit 5: The full adder and the ripple](homeschool/build/05-full-adder.md) | Unit |
| [Worksheet 6: A circuit that remembers](homeschool/build/06-keeping-a-trit-worksheet.md) | Worksheet |
| [Unit 6: Keeping a trit](homeschool/build/06-keeping-a-trit.md) | Unit |
| [Worksheet 7: Count with the clock](homeschool/build/07-clock-and-counting-worksheet.md) | Worksheet |
| [Unit 7: The clock, and a counter](homeschool/build/07-clock-and-counting.md) | Unit |
| [Test 2: Adder, memory and clock](homeschool/build/08-review-2-test.md) | Exam |
| [Unit 8: Review of units 5 to 7](homeschool/build/08-review-2.md) | Unit |
| [Worksheet 9: Boxes and loops](homeschool/build/09-basic-variables-and-loops-worksheet.md) | Worksheet |
| [Unit 9: BASIC for builders, 1: boxes and loops](homeschool/build/09-basic-variables-and-loops.md) | Unit |
| [Worksheet 10: Three ways](homeschool/build/10-basic-three-ways-worksheet.md) | Worksheet |
| [Unit 10: BASIC for builders, 2: three ways](homeschool/build/10-basic-three-ways.md) | Unit |
| [Worksheet 11: Be the adder program](homeschool/build/11-basic-an-adder-worksheet.md) | Worksheet |
| [Unit 11: BASIC for builders, 3: an adder in software](homeschool/build/11-basic-an-adder.md) | Unit |
| [Test 3: Programs in BASIC](homeschool/build/12-review-3-test.md) | Exam |
| [Unit 12: Review of units 9 to 11](homeschool/build/12-review-3.md) | Unit |
| [Worksheet 13: The board](homeschool/build/13-a-walk-over-the-board-worksheet.md) | Worksheet |
| [Unit 13: A walk over the board](homeschool/build/13-a-walk-over-the-board.md) | Unit |
| [Worksheet 14: Instructions](homeschool/build/14-one-instruction-at-a-time-worksheet.md) | Worksheet |
| [Unit 14: One instruction at a time](homeschool/build/14-one-instruction-at-a-time.md) | Unit |
| [Worksheet 15: Files](homeschool/build/15-files-and-batches-worksheet.md) | Worksheet |
| [Unit 15: Files, folders and batch files](homeschool/build/15-files-and-batches.md) | Unit |
| [Unit 16: Review of units 13 to 15, and the project](homeschool/build/16-review-4-and-project.md) | Unit |
| [Test 4: The board, instructions and files](homeschool/build/16-review-4-test.md) | Exam |
| [Stage 2: Build](homeschool/build/README.md) | Unit |
| [Diploma: Build](homeschool/build/diploma.md) | Worksheet |
| [Rubric: An adder, twice](homeschool/build/project-rubric.md) | Rubric |
| [Week plan: Build in 36 weeks](homeschool/build/week-plan.md) | Week plan |

#### Stage: understand

| Page | Kind |
|---|---|
| [Worksheet 1: What does a number cost?](homeschool/understand/01-why-three-worksheet.md) | Worksheet |
| [Unit 1: Why three? An honest comparison](homeschool/understand/01-why-three.md) | Unit |
| [Worksheet 2: Multiplying, counting and rounding](homeschool/understand/02-balanced-arithmetic-worksheet.md) | Worksheet |
| [Unit 2: Balanced arithmetic, and why it works](homeschool/understand/02-balanced-arithmetic.md) | Unit |
| [Worksheet 3: Yes, maybe, no](homeschool/understand/03-three-valued-logic-worksheet.md) | Worksheet |
| [Unit 3: Three-valued logic](homeschool/understand/03-three-valued-logic.md) | Unit |
| [Test 1: Cost, arithmetic and logic](homeschool/understand/04-review-1-test.md) | Exam |
| [Unit 4: Review of units 1 to 3](homeschool/understand/04-review-1.md) | Unit |
| [Worksheet 5: Adders](homeschool/understand/05-from-gates-to-adder-worksheet.md) | Worksheet |
| [Unit 5: From gates to an adder](homeschool/understand/05-from-gates-to-adder.md) | Unit |
| [Worksheet 6: The datapath](homeschool/understand/06-memory-clock-and-alu-worksheet.md) | Worksheet |
| [Unit 6: Memory, the clock and the registers](homeschool/understand/06-memory-clock-and-alu.md) | Unit |
| [Worksheet 7: The pipeline](homeschool/understand/07-the-pipeline-worksheet.md) | Worksheet |
| [Unit 7: The pipeline, and what speeds a processor up](homeschool/understand/07-the-pipeline.md) | Unit |
| [Test 2: Adders, datapath and pipeline](homeschool/understand/08-review-2-test.md) | Exam |
| [Unit 8: Review of units 5 to 7](homeschool/understand/08-review-2.md) | Unit |
| [Worksheet 9: First programs](homeschool/understand/09-assembly-first-programs-worksheet.md) | Worksheet |
| [Unit 9: Assembly 1: the first programs](homeschool/understand/09-assembly-first-programs.md) | Unit |
| [Worksheet 10: Loops](homeschool/understand/10-assembly-loops-and-memory-worksheet.md) | Worksheet |
| [Unit 10: Assembly 2: loops, memory and the three-way jump](homeschool/understand/10-assembly-loops-and-memory.md) | Unit |
| [Worksheet 11: Tern C](homeschool/understand/11-tern-c-worksheet.md) | Worksheet |
| [Unit 11: Tern C, and what the compiler makes of it](homeschool/understand/11-tern-c.md) | Unit |
| [Test 3: Assembly and Tern C](homeschool/understand/12-review-3-test.md) | Exam |
| [Unit 12: Review of units 9 to 11](homeschool/understand/12-review-3.md) | Unit |
| [Worksheet 13: Tercet](homeschool/understand/13-tercet-worksheet.md) | Worksheet |
| [Unit 13: Tercet, a language made for three values](homeschool/understand/13-tercet.md) | Unit |
| [Worksheet 14: Processes](homeschool/understand/14-processes-and-locks-worksheet.md) | Worksheet |
| [Unit 14: Processes, sharing, and locks](homeschool/understand/14-processes-and-locks.md) | Unit |
| [Worksheet 15: Protection](homeschool/understand/15-protection-worksheet.md) | Worksheet |
| [Unit 15: Protection: what a program may touch](homeschool/understand/15-protection.md) | Unit |
| [Test 4: Tercet, processes and protection](homeschool/understand/16-review-4-test.md) | Exam |
| [Unit 16: Review of units 13 to 15, and the project plan](homeschool/understand/16-review-4.md) | Unit |
| [Worksheet 17: The disk](homeschool/understand/17-the-disk-worksheet.md) | Worksheet |
| [Unit 17: The disk: sectors, files and who carries the data](homeschool/understand/17-the-disk.md) | Unit |
| [Worksheet 18: What a line costs](homeschool/understand/18-compilers-worksheet.md) | Worksheet |
| [Unit 18: Compilers, and the cost of a line](homeschool/understand/18-compilers.md) | Unit |
| [Unit 19: Project work](homeschool/understand/19-project-work.md) | Unit |
| [Final test: Understand](homeschool/understand/20-final-test.md) | Exam |
| [Unit 20: Final review, and the honest answer](homeschool/understand/20-review-5-and-final.md) | Unit |
| [Stage 3: Understand](homeschool/understand/README.md) | Unit |
| [Diploma: Understand](homeschool/understand/diploma.md) | Worksheet |
| [Rubric: the project of Understand](homeschool/understand/project-rubric.md) | Rubric |
| [Week plan: Understand in 36 weeks](homeschool/understand/week-plan.md) | Week plan |

## How a teacher gets the keys

The keys are the answers to the quizzes, tests and exams, the lab worksheets and the samples for the rubric. They are in this repository, in [answer-keys.zip](answer-keys.zip), but the file opens only with a password, because anything here can be read by students. (It is a simple lock, not a strong one. For an exam that counts, change the numbers.)

1. Open the issue form **"I teach with this"** in the repository (the file is `.github/ISSUE_TEMPLATE/teacher-access.yml`). Say which course, at which institute or school, and which GitHub account should get the keys.
2. You then get an **invitation on GitHub** to a small private repository with the password and the keys, to that account. Do not put private contact details in the issue.
3. A password is never written in this repository, in an issue or in a commit.

Keys of an exam are used for the exam and not shown to the students; the quizzes are written so that you can change the numbers and keep the idea.

## Licences

| Part | Licence |
|---|---|
| Texts and pictures (slides, labs, exams, plans) | CC BY-SA 4.0 |
| Code (the programs in the `code/` folders and in the labs) | MIT |

You may copy, change and share both, with the usual credit; texts you change must be shared under the same licence. The [main page](../../README.md) has the licence texts. Nothing in the courses is copied from other books or courses; where a figure comes from a source, the page says so.

## What every course promises

- Every program and number was **run on the machine** and the output is quoted as it was printed; what was not tried is listed in the course's README ("Tried and not tried").
- Where ternary is worse than binary, the course says so with a number.
- No tracking and no external scripts: the pages are the pages of the book.
