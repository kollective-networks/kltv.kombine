; Kombine NASM Extension Example: fails on purpose, with two errors

	bits 64

	section .text
	global bad_numbers

bad_numbers:
	mov rax, [rbx
	mov rax, [rcx
	ret
