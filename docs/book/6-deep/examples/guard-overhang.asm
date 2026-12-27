_start:  MOV SP, 1000
         MOV A, 2916
         MTS IVEC, A
         MOV Y, 29525          ; first tryte of the next page (page 40 covers 28796 .. 29524)
         MOV A, 777
         ST [Y], A            ; kernel: put a marker word there (trytes 29525, 29526)
         MOV A, 29161          ; entry: page 40, right + (read and write)
         MTS CAUSE, A
         MOV A, 364
         MTS CFG, A            ; all five features and GUARD
         MOV A, 27
         MTS FLAGS, A          ; mode + from here on
         MOV X, 29524          ; the LAST tryte of page 40
         LD C, [X]             ; word load: tryte 29524 (own page) and 29525 (next page)
         MOV B, 20000
         ST [X], B             ; word store: the same two trytes
         LDT D, [Y]            ; a tryte of the next page: must trap -4
         HLT
         .org 2880             ; vector -4: no entry for the page
         JMP h4
         .org 2889             ; vector -3: privileged instruction
         JMP h3
h4:      MFS D, CAUSE
         LDT E, [Y]            ; kernel mode: look at the marker tryte again
         HLT
h3:      MFS D, CAUSE
         LDT E, [Y]
         HLT
