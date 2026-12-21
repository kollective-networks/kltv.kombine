// Standard input: echoes every line read, between brackets, and returns how many
int lines(string[] args){
	string? l;
	int n = 0;
	while ((l = System.Console.ReadLine()) != null) {
		System.Console.WriteLine("got [" + l + "]");
		n++;
	}
	return n;
}
