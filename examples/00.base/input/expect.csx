// Standard input: succeeds only when the first line read is x
int expect(string[] args){
	return System.Console.ReadLine() == "x" ? 0 : 3;
}
