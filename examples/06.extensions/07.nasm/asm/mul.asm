; Kombine NASM Extension Example: long long mul_numbers(long long a, long long b)

%include "regs.inc"

	section .text
	global mul_numbers

mul_numbers:
	mov rax, ARG0
	imul rax, ARG1
	ret
