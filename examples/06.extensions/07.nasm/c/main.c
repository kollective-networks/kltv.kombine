/*
	Kombine NASM Extension Example: the C side, built with the clang extension and linked with the
	objects nasm assembled. Exits with add_numbers(2, 3) + mul_numbers(4, 5), 25.
*/

long long add_numbers(long long a, long long b);
long long mul_numbers(long long a, long long b);

int main(void) {
	return (int)(add_numbers(2, 3) + mul_numbers(4, 5));
}
