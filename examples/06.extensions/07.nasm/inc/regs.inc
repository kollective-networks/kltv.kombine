; Kombine NASM Extension Example: the argument registers of the calling convention
;
; The Microsoft x64 convention passes the first two integer arguments in rcx and rdx, the System V
; one (Linux, macOS) in rdi and rsi. The output format tells which one the object is for.

	bits 64
	default rel

%ifidn __?OUTPUT_FORMAT?__, win64
	%define ARG0 rcx
	%define ARG1 rdx
%else
	%define ARG0 rdi
	%define ARG1 rsi
%endif
