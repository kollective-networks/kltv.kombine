// Standard input: reads to the end of its input and says how much it read
int readall(string[] args){
	string s = System.Console.In.ReadToEnd();
	System.Console.WriteLine("read " + s.Length);
	return 0;
}
