; Kombine NASM Extension Example: long long add_numbers(long long a, long long b)

%include "regs.inc"
%include "bias.inc"

	section .text
	global add_numbers

add_numbers:
	mov rax, ARG0
	add rax, ARG1
	add rax, ADD_BIAS
	ret
