; Kombine NASM Extension Example: assembles with one warning, on purpose

%include "regs.inc"

%warning "warn.asm warns here on purpose"

	section .text
	global warn_numbers

warn_numbers:
	mov rax, ARG0
	ret
